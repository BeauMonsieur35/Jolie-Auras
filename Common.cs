using System.Collections;
using System.Numerics;
using System.Reflection;
using Dalamud.Bindings.ImGui;
using Dalamud.Game.ClientState.Conditions;

namespace JolieAuras;

// Ce que tous les modules ont en commun : place, moment d'affichage, opacité.
public sealed partial class Overlay
{
    // Vrai quand le module doit se taire : réglé « En combat » hors combat, ou « Hors combat » en combat.
    internal static bool Hushed(bool fightOnly, bool calmOnly)
    {
        if (!fightOnly && !calmOnly) return false;
        return Plugin.Condition[ConditionFlag.InCombat] ? calmOnly : fightOnly;
    }

    internal void MeterResized() => meter.Resized = true;

    // L'élément à l'écran ; sinon, pour les icônes et les jauges d'un autre job, là où elles seront.
    private Piece? Found(string id)
    {
        if (PieceOf(id) is { } piece) return piece;
        if (Config.Links?.ContainsKey(id) == true) return null;
        if (id.StartsWith("g:") && plugin.Placed.FirstOrDefault(g => IdOf(g) == id) is { } group)
            return new Piece(Whole(BlockBox(group, group.JobId)), group.Position, group.DelvAnchor != 0 || RootOf(group) != group ? null : p => (group.Position, group.AutoPlace) = (p, false));
        if (id.StartsWith("b:") && plugin.Bars.FirstOrDefault(b => IdOf(b) == id) is { } bar)
            return new Piece(Whole(SceneBar(bar, bar.JobId)), bar.Position, bar.FollowGroup != null || bar.FollowBar != null ? null : p => bar.Position = p);
        return null;
    }

    // Distance entre le point de fixation et le milieu de l'élément, et si on peut le déplacer. Nul : il n'est pas affiché.
    internal (Vector2 From, bool Free)? SpotOf(string id) =>
        Found(id) is { } piece ? (piece.Box.Pos + piece.Box.Size / 2 - (AnchorPlace ?? ImGui.GetMainViewport().Size / 2), piece.Move != null) : null;

    // Attaché, il le reste : son écart est mesuré de nouveau à l'image suivante.
    internal void Shift(string id, Vector2 way)
    {
        if (Found(id) is { Move: { } move } piece) move(piece.Place + way);
    }

    internal void Centre(string id, bool wide)
    {
        if (Found(id) is not { Move: { } move } piece) return;
        var way = ImGui.GetMainViewport().Size / 2 - piece.Box.Pos - piece.Box.Size / 2;
        move(piece.Place + new Vector2(wide ? Snap(way.X) : 0, wide ? 0 : Snap(way.Y)));
    }

    // Une jauge collée garde sa place quand on la détache.
    internal void Loosen(TrackerBar bar)
    {
        if (Found(IdOf(bar)) is { } piece) bar.Position = piece.Box.Pos;
        (bar.FollowGroup, bar.FollowBar, bar.FollowOffset) = (null, null, Vector2.Zero);
    }

    // Opacité d'un groupe ou d'une jauge, avec ses textes : ils sont écrits plus tard, dans leur propre fenêtre.
    internal static void Faded(int alpha, List<Action> texts, Action draw)
    {
        if (alpha >= 100) { draw(); return; }
        var part = Math.Clamp(alpha, 5, 100) / 100f;
        var from = texts.Count;
        ImGui.PushStyleVar(ImGuiStyleVar.Alpha, part);
        draw();
        ImGui.PopStyleVar();
        for (var i = from; i < texts.Count; i++)
        {
            var write = texts[i];
            texts[i] = () =>
            {
                ImGui.PushStyleVar(ImGuiStyleVar.Alpha, part);
                write();
                ImGui.PopStyleVar();
            };
        }
    }
}

public sealed partial class SettingsWindow
{
    private static readonly string[] VisibleNames = { "Toujours", "En combat", "Hors combat" };
    private static readonly string[] LinkSides = { "Au-dessus", "En dessous", "À gauche", "À droite" };

    // La même ligne pour tous les modules.
    private void VisibleRow(bool fight, bool calm, Action<bool, bool> set, string help = "") =>
        Seg("Visible", VisibleNames, fight ? 1 : calm ? 2 : 0, v => set(v == 1, v == 2), help);

    private void AlphaRow(int alpha, Action<int> set) => Num("Opacité", alpha, 10, 100, set, format: "%d %%");

    // Carte « Position », la même pour tous les modules et toujours à la même place : à gauche, sous « Apparence ».
    private void PositionCard(string id, Action? more = null)
    {
        Ui.Card("Position", "Déverrouille pour déplacer à la souris.\nX et Y : distance entre le point de fixation et le milieu de l'élément. Y monte quand le nombre grandit.");
        PlaceRows(id);
        more?.Invoke();
        AttachRows(id);
        Ui.EndCard();
    }

    private void PlaceRows(string id)
    {
        var spot = plugin.Display.SpotOf(id);
        if (spot == null && !Ui.Collecting) { Ui.Note("Pas affiché en ce moment : la place se règle quand il l'est."); return; }
        if (spot is { Free: false } && !Ui.Collecting) return;
        var from = spot?.From ?? Vector2.Zero;
        var (x, y) = ((int)MathF.Round(from.X), -(int)MathF.Round(from.Y));
        // Même largeur que l'élément suivi : les bords restent alignés.
        var wide = !plugin.Display.WidthFollows(id);
        if (wide) Num("Position X", x, -4000, 4000, v => plugin.Display.Shift(id, new Vector2(v - x, 0)));
        Num("Position Y", y, -3000, 3000, v => plugin.Display.Shift(id, new Vector2(0, y - v)));
        Ui.Row("Centrer", "Au milieu de l'écran.");
        if (Ui.PlaceButton("En hauteur")) { plugin.Display.Centre(id, false); touched = true; }
        if (wide && Ui.PlaceButton("En largeur")) { plugin.Display.Centre(id, true); touched = true; }
        Ui.EndRow();
    }

    private void AttachRows(string id)
    {
        var link = Config.Links?.GetValueOrDefault(id);
        var pieces = plugin.Display.Pieces();
        var name = link == null ? "Rien" : pieces.FirstOrDefault(p => p.Id == link.To).Name ?? "Élément absent";
        Ui.Row("Attacher à", "Suit cet élément quand il bouge, s'agrandit ou se réduit, avec un écart constant.\n« Point de fixation » : le carré avec une croix, visible quand c'est déverrouillé. Tu peux aussi faire un clic droit dessus, puis cliquer sur cet élément.\nLe déplacer déplace tout ce qui y est attaché, icônes comprises.");
        Ui.List(name, () =>
        {
            if (ImGui.Selectable("Rien", link == null)) { plugin.Display.Attach(id, null); touched = true; }
            LinkChoices(id, link, pieces);
        });
        Ui.EndRow();
        LinkRows(id, link);
    }

    private void LinkChoices(string id, Link? link, IEnumerable<(string Id, string Name)> pieces)
    {
        foreach (var (other, label) in pieces.Where(p => !plugin.Display.Follows(p.Id, id)).ToList())
            if (ImGui.Selectable($"{label}###{other}", other == link?.To)) { plugin.Display.Attach(id, other); touched = true; }
    }

    private void LinkRows(string id, Link? link)
    {
        if (link == null) return;
        var upright = link.Side is Side.Above or Side.Below;
        // Une barre d'info qui prend la largeur des icônes ne peut pas les ignorer.
        if (link.To == Overlay.JobIcons && !plugin.Display.WidthFollows(id))
            Tog("Même place sur tous les jobs", link.Same, v => plugin.Display.KeepSame(id, v), "Tient au point de fixation lui-même. La place de ton job actuel sert pour tous les autres.\nÉteint : l'élément suit le bord des icônes, qui change avec leur nombre de rangées.");
        Pick("Côté", LinkSides, (int)link.Side, v => { link.Side = (Side)v; link.Shift = 0; link.FromTop = false; link.Gap = Math.Clamp(link.Gap, 0, 100); });
        Num("Écart", link.Gap, -200, 1000, v => link.Gap = v);
        if (upright && Config.InfoBars.Bars.FirstOrDefault(b => Overlay.IdOf(b) == id) is { } info)
            Tog("Même largeur", info.MatchWidth, v => { if (v) plugin.Display.KeepSame(id, false); info.MatchWidth = v; }, "La barre prend la largeur de cet élément et la suit.");
        if (upright && id == Overlay.MenuId)
            Tog("Même largeur", Config.MenuMatchWidth, v => Config.MenuMatchWidth = v, "Le menu s'agrandit ou se réduit pour avoir la largeur de cet élément.");
        if (!plugin.Display.WidthFollows(id)) Num("Décalage", upright ? link.Shift : -link.Shift, -1000, 1000, v => link.Shift = upright ? v : -v, upright ? "Vers la droite." : "Vers le haut.");
    }

    // Le point de fixation lui-même, depuis le centre de l'écran.
    private void AnchorCard()
    {
        Ui.Card("Point de fixation", "Le carré avec une croix, visible quand c'est déverrouillé. Tout ce qui y est attaché bouge avec lui, avec les icônes de tous les jobs.\nClic gauche : le déplacer. Clic droit : sortir la corde, puis cliquer sur l'élément à lier. Clic droit sur une corde : retirer ce lien.\nX et Y : depuis le centre de l'écran.");
        if (plugin.Display.AnchorPlace is { } point)
        {
            var middle = ImGui.GetMainViewport().Size / 2;
            var (x, y) = ((int)MathF.Round(point.X - middle.X), -(int)MathF.Round(point.Y - middle.Y));
            Num("Position X", x, -4000, 4000, v => plugin.Display.MoveAnchor(point + new Vector2(v - x, 0)));
            Num("Position Y", y, -3000, 3000, v => plugin.Display.MoveAnchor(point + new Vector2(0, y - v)));
            Ui.Row("Centrer", "Au milieu de l'écran.");
            if (Ui.PlaceButton("En hauteur")) { plugin.Display.MoveAnchor(point with { Y = middle.Y }); touched = true; }
            if (Ui.PlaceButton("En largeur")) { plugin.Display.MoveAnchor(point with { X = middle.X }); touched = true; }
            Ui.EndRow();
        }

        Ui.EndCard();
    }

    // --- Style de départ d'un texte : le même texte, au même endroit d'une configuration toute neuve.
    private (CdText Style, Align? Align)? DefaultOf(CdText text)
    {
        var fresh = new Config();
        fresh.Nameplates.Ready();
        // Textes du tracker, calculés d'après la taille de ses icônes.
        (fresh.Cooldowns.IconSize, fresh.Cooldowns.ActiveSize) = (Config.Cooldowns.IconSize, Config.Cooldowns.ActiveSize);
        (fresh.Cooldowns.Anchored, fresh.Cooldowns.ActiveOnBar) = (Config.Cooldowns.Anchored, Config.Cooldowns.ActiveOnBar);
        fresh.Cooldowns.Effect(fresh);
        fresh.Cooldowns.ChargeText();
        fresh.Cooldowns.Names();
        return Twin(Config, fresh, text, 0);
    }

    private static (CdText, Align?)? Twin(object mine, object? fresh, CdText wanted, int depth)
    {
        if (depth > 6) return null;
        foreach (var property in mine.GetType().GetProperties(BindingFlags.Public | BindingFlags.Instance))
        {
            if (property.GetIndexParameters().Length > 0 || !property.CanWrite || property.PropertyType.IsValueType || property.PropertyType == typeof(string)) continue;
            if (property.GetValue(mine) is not { } value) continue;
            if (ReferenceEquals(value, wanted))
            {
                if (fresh == null || property.GetValue(fresh) is not CdText { Points: > 0 } known) return null;
                var align = fresh.GetType().GetProperty(property.Name + "Align") ?? fresh.GetType().GetProperty(property.Name + "NameAlign");
                return (known, align?.GetValue(fresh) as Align?);
            }

            if (value is CdText) continue;
            if (value is IDictionary) continue;
            if (value is IList list)
            {
                foreach (var item in list)
                    if (item != null && Ours(item.GetType()) && Twin(item, New(item.GetType()), wanted, depth + 1) is { } inside) return inside;
                continue;
            }

            if (Ours(value.GetType()) && Twin(value, (fresh == null ? null : property.GetValue(fresh)) ?? New(value.GetType()), wanted, depth + 1) is { } found) return found;
        }

        return null;

        static bool Ours(Type type) => type.IsClass && type.Namespace == nameof(JolieAuras);
        static object? New(Type type) => type.GetConstructor(Type.EmptyTypes) == null ? null : Activator.CreateInstance(type);
    }
}
