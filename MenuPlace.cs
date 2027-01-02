using System.Numerics;
using Dalamud.Bindings.ImGui;

namespace JolieAuras;

// Le menu principal du jeu, attaché à la mini-carte ou à un autre élément, comme une barre d'info. Détaché, il reprend sa place et sa taille.
public sealed partial class Overlay
{
    internal const string MenuId = "jeumenu", MapFrame = "cadrecarte";
    private const string MenuAddon = "_MainCommand";

    // Le cadre visible dans la mini-carte du jeu, en points : elle garde une grande marge vide autour.
    private static readonly Vector2 MapCorner = new(36, 33), MapSides = new(146, 146);
    // Les sept boutons du menu, sans la marge du haut.
    private static readonly Vector2 MenuCorner = new(0, 3), MenuSides = new(212, 26);

    // Place et taille d'avant, puis celles que nous avons données.
    private sealed record MenuMove(nint Addon, Vector2 Own, float OwnScale, Vector2 Set, float Asked, float Scale);
    private MenuMove? menuMove;

    private static unsafe Piece? GameBox(string addon, Vector2 corner, Vector2 sides)
    {
        var found = Addons.Find(addon);
        if (found == null || found->RootNode == null || !found->IsVisible) return null;
        var box = Whole((new Vector2(found->X, found->Y) + corner * found->Scale, sides * found->Scale));
        return new Piece(box, box.Pos, null);
    }

    // Une barre d'info qui prend la largeur de ce qu'elle suit, ou le menu : posés contre lui, l'un après l'autre.
    private bool Stacks(string id) => id == MenuId || Config.InfoBars.Bars.Any(b => b.MatchWidth && IdOf(b) == id);

    // Attacher à la carte : contre son cadre, du côté le plus proche où il y a la place. S'il y a déjà une barre de ce côté, à la suite d'elle.
    private Link Stack(string id, string to, Piece mine, Piece other)
    {
        const int gap = 4;
        var (high, screen) = (mine.Box.Size.Y, ImGui.GetMainViewport().Size.Y);
        var below = mine.Box.Pos.Y + high / 2 > other.Box.Pos.Y + other.Box.Size.Y / 2;
        if (below && other.Box.Pos.Y + other.Box.Size.Y + gap + high > screen) below = false;
        else if (!below && other.Box.Pos.Y - gap - high < 0) below = true;
        var side = below ? Side.Below : Side.Above;
        for (var turns = 0; turns < 20; turns++)
        {
            var next = Config.Links?.FirstOrDefault(l => l.Key != id && l.Value.To == to && l.Value.Side == side && Stacks(l.Key) && !Follows(l.Key, id) && PieceOf(l.Key) != null).Key;
            if (next == null) break;
            to = next;
        }

        return new Link { To = to, Side = side, Gap = gap, FromTop = true };
    }

    private unsafe void PlaceMenu(Link link, Piece to)
    {
        var menu = Addons.Find(MenuAddon);
        if (menu == null || menu->RootNode == null) { menuMove = null; return; }
        // Pendant la disposition de l'interface, le jeu doit retrouver sa vraie place.
        var layout = Addons.Find("_HudLayoutScreen");
        if (layout != null && layout->IsVisible) { RestoreMenu(); return; }
        var now = new Vector2(menu->X, menu->Y);
        var move = menuMove is { } known && known.Addon == (nint)menu ? known : new MenuMove((nint)menu, now, menu->Scale, now, menu->Scale, menu->Scale);
        // Le jeu l'a replacé lui-même : c'est sa nouvelle place d'origine.
        if (Vector2.Distance(now, move.Set) > 1) move = move with { Own = now };
        if (MathF.Abs(menu->Scale - move.Scale) > 0.001f) move = move with { OwnScale = menu->Scale, Asked = menu->Scale, Scale = menu->Scale };

        var wide = WidthFollows(MenuId);
        var box = BaseOf(link, to);
        if (wide) box = Seen(link.To, box);
        var asked = wide ? Math.Clamp(box.Size.X / MenuSides.X, 0.4f, 5) : move.OwnScale;
        if (MathF.Abs(asked - move.Asked) > 0.0005f)
        {
            Resize(menu, asked);
            move = move with { Asked = asked, Scale = menu->Scale };
        }

        var edge = Edge(link, box);
        var at = Beside(edge.Pos, edge.Size, MenuSides * menu->Scale, link.Side, link.Gap, wide ? 0 : link.Shift) - MenuCorner * menu->Scale;
        at = new Vector2(MathF.Round(at.X), MathF.Round(at.Y));
        if (at != new Vector2(menu->X, menu->Y)) menu->SetPosition((short)at.X, (short)at.Y);
        menuMove = move with { Set = at };
    }

    // Le jeu multiplie parfois la taille demandée par celle de toute l'interface : on vérifie ce qu'il a fait, et on corrige.
    private static unsafe void Resize(FFXIVClientStructs.FFXIV.Component.GUI.AtkUnitBase* menu, float wanted)
    {
        menu->SetScale(wanted, true);
        if (menu->Scale > 0.01f && MathF.Abs(menu->Scale - wanted) > 0.001f) menu->SetScale(wanted * wanted / menu->Scale, true);
    }

    internal unsafe void RestoreMenu()
    {
        if (menuMove is not { } move) return;
        menuMove = null;
        var menu = Addons.Find(MenuAddon);
        if (menu == null || (nint)menu != move.Addon || menu->RootNode == null) return;
        if (MathF.Abs(menu->Scale - move.Scale) < 0.001f && MathF.Abs(move.Scale - move.OwnScale) > 0.0005f) Resize(menu, move.OwnScale);
        if (Vector2.Distance(new Vector2(menu->X, menu->Y), move.Set) <= 1) menu->SetPosition((short)move.Own.X, (short)move.Own.Y);
    }
}
