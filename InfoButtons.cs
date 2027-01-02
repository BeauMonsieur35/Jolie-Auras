using FFXIVClientStructs.FFXIV.Client.Game;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Game.ClientState.Objects.SubKinds;
using Dalamud.Interface.GameFonts;
using Dalamud.Interface.Textures;
using Dalamud.Interface.Utility;

namespace JolieAuras;

public enum ButtonLook { Icon, Both, Name }

// Les boutons de la mini-carte, en cases d'une barre d'info. Ceux de Jolie-Miroir passent par ses commandes.
public sealed partial class Overlay
{
    internal readonly record struct InfoButton(string Id, string Name, bool Mirror, string Click, string RightClick = "", uint Menu = 0, uint Icon = 0, uint Item = 0);

    private const string MirrorCommand = "/miroir";

    internal static readonly InfoButton[] InfoButtons =
    {
        new("b:reglages", "Réglages", false, "Ouvrir ou fermer les réglages"),
        new("b:journal", "Journal", false, "Afficher ou cacher le journal"),
        new("b:jobs", "Jobs", false, "Ouvrir ou fermer le panneau des jobs"),
        new("b:miroir", "Miroir", true, "Ouvrir ou fermer Jolie-Miroir"),
        new("b:skins", "Skins", true, "Ouvrir ou fermer le panneau des skins", "Retirer le skin porté"),
        new("b:surprise", "Surprise", true, "Un look au hasard, tout de suite", "Choisir ce qui est mélangé"),
        new("b:garderobe", "Garde-Robe", true, "Une de tes tenues enregistrées, au hasard", "Ses réglages"),
        new("b:piece", "Mille facettes", true, "L'apparence d'un PNJ au hasard, pour un temps", "Ses réglages"),
        // Menus du jeu : leur numéro dans son menu principal, et leur icône.
        new("b:menu1", "Dégainer/Rengainer", false, "Dégainer ou rengainer ton arme", Menu: 1, Icon: 16),
        new("b:menu3", "Actions et traits", false, "Ouvrir ou fermer ce menu du jeu", Menu: 3, Icon: 4),
        new("b:menu93", "Carte de personnage", false, "Ouvrir ou fermer ce menu du jeu", Menu: 93, Icon: 90),
        new("b:menu92", "Portraits", false, "Ouvrir ou fermer ce menu du jeu", Menu: 92, Icon: 88),
        new("b:menu66", "Devises", false, "Ouvrir ou fermer ce menu du jeu", Menu: 66, Icon: 63),
        new("b:perso", "Personnage", false, "Ouvrir ou fermer ce menu du jeu", Menu: 2, Icon: 1),
        new("b:menu25", "Arsenal", false, "Ouvrir ou fermer ce menu du jeu", Menu: 25, Icon: 32),
        new("b:menu10", "Inventaire", false, "Ouvrir ou fermer ce menu du jeu", Menu: 10, Icon: 2),
        new("b:menu11", "Objets-clefs", false, "Ouvrir ou fermer ce menu du jeu", Menu: 11, Icon: 3),
        new("b:menu60", "Carnet d'objectifs", false, "Ouvrir ou fermer ce menu du jeu", Menu: 60, Icon: 57),
        new("b:menu77", "Sacoche chocobo", false, "Ouvrir ou fermer ce menu du jeu", Menu: 77, Icon: 74),
        new("b:menu42", "Compagnon", false, "Ouvrir ou fermer ce menu du jeu", Menu: 42, Icon: 49),
        new("b:menu61", "Montures", false, "Ouvrir ou fermer ce menu du jeu", Menu: 61, Icon: 58),
        new("b:menu62", "Mascottes", false, "Ouvrir ou fermer ce menu du jeu", Menu: 62, Icon: 59),
        new("b:menu95", "Accessoires de visage", false, "Ouvrir ou fermer ce menu du jeu", Menu: 95, Icon: 92),
        new("b:menu89", "Accessoires de mode", false, "Ouvrir ou fermer ce menu du jeu", Menu: 89, Icon: 86),
        new("b:menu81", "Grimoire de magie bleue", false, "Ouvrir ou fermer ce menu du jeu", Menu: 81, Icon: 78),
        new("b:menu100", "Bestiaire de dresseur", false, "Ouvrir ou fermer ce menu du jeu", Menu: 100, Icon: 96),
        new("b:menu56", "Profil JcJ", false, "Ouvrir ou fermer ce menu du jeu", Menu: 56, Icon: 53),
        new("b:menu65", "Gold Saucer", false, "Ouvrir ou fermer ce menu du jeu", Menu: 65, Icon: 62),
        new("b:menu6", "Hauts faits", false, "Ouvrir ou fermer ce menu du jeu", Menu: 6, Icon: 6),
    };

    internal static bool IsButton(string id) => id.StartsWith("b:");

    // Objets-clefs du jeu (« b:objet » et leur numéro) : un clic les utilise, comme dans son menu.
    private const string ItemMark = "b:objet";
    private const uint KhloeBook = 2002023;
    private static readonly Dictionary<string, InfoButton> itemButtons = new();

    internal static InfoButton ButtonOf(string id)
    {
        if (!id.StartsWith(ItemMark)) return InfoButtons.FirstOrDefault(b => b.Id == id);
        if (itemButtons.TryGetValue(id, out var known)) return known;
        var button = uint.TryParse(id[ItemMark.Length..], out var item) && Plugin.DataManager.GetExcelSheet<Lumina.Excel.Sheets.EventItem>().GetRowOrDefault(item) is { } row && row.Name.ExtractText() is { Length: > 0 } name
            ? new InfoButton(id, char.ToUpper(name[0]) + name[1..], false, "Utiliser cet objet", Icon: row.Icon, Item: item) : default;
        return itemButtons[id] = button;
    }

    // Le carnet de Khloe, toujours proposé, puis les objets-clefs utilisables que le personnage possède.
    internal static unsafe List<InfoButton> KeyItems()
    {
        var ids = new List<uint> { KhloeBook };
        var bag = InventoryManager.Instance() == null ? null : InventoryManager.Instance()->GetInventoryContainer(InventoryType.KeyItems);
        for (var i = 0; bag != null && i < bag->Size; i++)
            if (bag->GetInventorySlot(i) is var slot && slot != null && slot->ItemId != 0 && !ids.Contains(slot->ItemId)
                && Plugin.DataManager.GetExcelSheet<Lumina.Excel.Sheets.EventItem>().GetRowOrDefault(slot->ItemId) is { Action.RowId: > 0 }) ids.Add(slot->ItemId);
        return ids.Select(id => ButtonOf(ItemMark + id)).Where(b => b.Id != null).ToList();
    }

    // Sa case dans le sac des objets-clefs ; -1 : pas possédé.
    private static unsafe int KeySlot(uint item)
    {
        var bag = InventoryManager.Instance() == null ? null : InventoryManager.Instance()->GetInventoryContainer(InventoryType.KeyItems);
        for (var i = 0; bag != null && i < bag->Size; i++)
            if (bag->GetInventorySlot(i) is var slot && slot != null && slot->ItemId == item) return i;
        return -1;
    }

    private static unsafe void UseKeyItem(uint item)
    {
        var agent = FFXIVClientStructs.FFXIV.Client.UI.Agent.AgentInventoryContext.Instance();
        if (KeySlot(item) is >= 0 and var slot && agent != null) agent->UseItem(item, InventoryType.KeyItems, (uint)slot);
    }

    // Jolie-Miroir en marche, ou journal activé : sinon le bouton ne servirait à rien, sa case s'efface.
    internal static bool MirrorHere => Plugin.Commands.Commands.ContainsKey(MirrorCommand);

    internal bool ButtonHere(InfoButton button) => button.Mirror ? MirrorHere : button.Id != "b:journal" || Config.MeterEnabled;

    private List<string> ShownSlots(InfoBar c) => c.Slots.Where(id => !IsButton(id) || ButtonOf(id) is { Id: not null } button && ButtonHere(button)).ToList();

    // Une barre faite seulement de boutons prend juste leur largeur.
    internal static bool OnlyButtons(InfoBar c) => c.Slots.Count > 0 && c.Slots.All(IsButton);

    private Vector2 InfoSize(InfoBar c)
    {
        var scale = ImGuiHelpers.GlobalScale;
        var high = MathF.Max(8, MathF.Round(c.Height * scale));
        if (c.Column)
        {
            var count = Math.Max(1, ShownSlots(c).Count);
            return new(c.Followed > 0 ? c.Followed : c.ColumnWidth > 0 ? MathF.Round(c.ColumnWidth * scale) : ColumnWidest(c, high), FrostHead(c) + high * count + InfoGap(c) * (count - 1));
        }

        if (c.Followed > 0) return new(c.Followed, high);
        if (!OnlyButtons(c)) return new(MathF.Round(c.Width * scale), high);
        var ids = ShownSlots(c);
        return new(MathF.Max(high, ids.Sum(id => CellWidth(c, id, high)) + InfoGap(c) * Math.Max(0, ids.Count - 1)), high);
    }

    private float ColumnWidest(InfoBar c, float high) => MathF.Max(high, ShownSlots(c).Select(id => MathF.Ceiling(CellWidth(c, id, high))).DefaultIfEmpty(0).Max());

    // Sa largeur automatique du moment, dans l'unité des réglages.
    internal int ColumnWide(InfoBar c) => Math.Clamp((int)MathF.Ceiling(ColumnWidest(c, MathF.Max(8, MathF.Round(c.Height * ImGuiHelpers.GlobalScale))) / ImGuiHelpers.GlobalScale), 10, 1000);

    private static float InfoGap(InfoBar c) => c.Style == InfoStyle.Pills ? MathF.Round(c.Gap * ImGuiHelpers.GlobalScale) : 0;

    private IDisposable InfoFont(InfoBar c) => fonts.Push(c.Text.Font, GameFontFamily.Axis, Math.Clamp(c.Text.Points * ImGuiHelpers.GlobalScale, 8, 120), Config.ExpresswayPath);

    private static float IconZoom(InfoBar c) => Math.Clamp(c.IconShare, 50, 200) / 100f;

    // Entre une icône et son texte : le même écart partout.
    private static float IconGap => MathF.Round(4 * ImGuiHelpers.GlobalScale);

    // Place d'une case : son icône, son texte, et la même marge de chaque côté pour toutes. Barre d'icônes seules : elles se touchent.
    private float CellWidth(InfoBar c, string id, float high)
    {
        var look = c.LookOf(id);
        var button = IsButton(id);
        var side = look != ButtonLook.Name && (button || InfoIcon(id) != 0) ? MathF.Round(high * IconZoom(c)) : 0;
        if (button && look == ButtonLook.Icon && c.Slots.All(s => IsButton(s) && c.LookOf(s) == ButtonLook.Icon)) return MathF.Max(high, side) + FrostStripe(c);
        var words = string.Empty;
        if (!button && Plugin.Objects.LocalPlayer is { } player)
        {
            var (before, value, after) = InfoWords(c, id, InfoOf(id, player));
            words = before + Roomy(id, value) + after;
        }
        else if (button && look != ButtonLook.Icon) words = InfoName(id);

        using var font = InfoFont(c);
        var text = words.Length == 0 ? 0 : MathF.Ceiling(ImGui.CalcTextSize(words).X);
        return side + (side > 0 && text > 0 ? IconGap : 0) + text + 2 * MathF.Round(6 * ImGuiHelpers.GlobalScale) + FrostStripe(c);
    }

    // Cases montrées, de gauche à droite : chacune a la place de ce qu'elle montre, et le reste de la barre est partagé également,
    // pour que l'écart soit le même entre toutes.
    // Bords arrondis au pixel : les cases se touchent sans trou.
    private List<(string Id, Vector2 At, Vector2 Size)> InfoCells(InfoBar c, Vector2 at, Vector2 size)
    {
        var ids = ShownSlots(c);
        var cells = new List<(string, Vector2, Vector2)>(ids.Count);
        if (ids.Count == 0) return cells;
        var gap = InfoGap(c);
        if (c.Column)
        {
            var high = MathF.Max(8, MathF.Round(c.Height * ImGuiHelpers.GlobalScale));
            for (var i = 0; i < ids.Count; i++) cells.Add((ids[i], at with { Y = at.Y + FrostHead(c) + i * (high + gap) }, size with { Y = high }));
            return cells;
        }

        var room = MathF.Max(1, size.X - gap * (ids.Count - 1));
        var widths = ids.Select(id => CellWidth(c, id, size.Y)).ToArray();
        var taken = widths.Sum();
        // Barre trop étroite : tout se serre.
        var fit = taken <= room ? 1 : room / taken;
        var each = MathF.Max(0, room - taken) / ids.Count;
        var before = 0f;
        for (var i = 0; i < ids.Count; i++)
        {
            var from = before * fit + i * (each + gap);
            var wide = widths[i] * fit + each;
            var left = Snap(from);
            cells.Add((ids[i], at with { X = at.X + left }, size with { X = Snap(from + wide) - left }));
            before += widths[i];
        }

        return cells;
    }

    private void DrawInfoButton(InfoBar c, string id, IPlayerCharacter player, Vector2 at, Vector2 box)
    {
        var scale = ImGuiHelpers.GlobalScale;
        var draw = ImGui.GetWindowDrawList();
        var side = MathF.Round(MathF.Min(box.Y * IconZoom(c), box.X));
        if (c.LookOf(id) == ButtonLook.Icon)
        {
            PaintButton(draw, id, player, at + new Vector2(Snap((box.X - side) / 2), Snap((box.Y - side) / 2)), side);
            return;
        }

        using var font = InfoFont(c);
        var icon = c.LookOf(id) == ButtonLook.Both ? side + IconGap : 0;
        var name = InfoName(id);
        var room = MathF.Max(0, box.X - icon - 6 * scale);
        if (ImGui.CalcTextSize(name).X > room) name = Shorten(name, room);
        var text = ImGui.CalcTextSize(name);
        var start = at.X + Snap((box.X - icon - text.X) / 2);
        if (icon > 0) PaintButton(draw, id, player, new Vector2(start, at.Y + Snap((box.Y - side) / 2)), side);
        Outlined(new Vector2(start + icon, at.Y + Snap((box.Y - text.Y) / 2 + c.Text.Y)), name, c.Text.OutlineColor, c.Text.Outline ? c.Text.OutlineWidth : 0, c.Text.Color);
    }

    // Les mêmes images que sur la mini-carte. Journal caché : son symbole pâlit.
    private const uint HourMark = uint.MaxValue; // pas une icône du jeu : un H dessiné, pour l'heure

    private void PaintGameIcon(ImDrawListPtr draw, uint icon, Vector2 at, float side, float alpha)
    {
        if (icon == HourMark)
        {
            PaintHour(draw, at, side, alpha);
            return;
        }

        // Avec Jolie-UI : le dessin seul, sans pastille.
        if (Theme.Led && Signs.Picture(icon, MenuArt.Colors(Extras.Signs, MenuArt.GroupOf(icon), Theme.LedColor, Theme.LedAccent)) is { } sign)
        {
            var room = new Vector2(side * 0.08f); // sans sa plaque, le dessin peut prendre sa place
            draw.AddImage(sign, at - room, at + new Vector2(side) + room, Vector2.Zero, Vector2.One, ImGui.GetColorU32(new Vector4(1, 1, 1, alpha)));
            return;
        }

        if (gray.Shape(icon) is { } shape)
        {
            draw.AddImage(shape.Handle, at, at + new Vector2(side), Vector2.Zero, Vector2.One, ImGui.GetColorU32(new Vector4(1, 1, 1, alpha)));
            return;
        }

        var edge = new Vector2(MathF.Round(side * 0.02f));
        draw.AddImageRounded(Plugin.Textures.GetFromGameIcon(new GameIconLookup(icon)).GetWrapOrEmpty().Handle, at + edge, at + new Vector2(side) - edge, Vector2.Zero, Vector2.One,
            ImGui.GetColorU32(new Vector4(1, 1, 1, alpha)), 3 * ImGuiHelpers.GlobalScale);
    }

    // Un H blanc, de la taille des dessins de Frost UI.
    private static void PaintHour(ImDrawListPtr draw, Vector2 at, float side, float alpha)
    {
        float Px(float share) => MathF.Round(side * share);
        var (left, right, top, low, leg) = (Px(0.27f), Px(0.73f), Px(0.23f), Px(0.77f), MathF.Max(2, Px(0.15f)));
        var bar = MathF.Max(2, Px(0.14f));
        var middle = MathF.Round((top + low - bar) / 2);
        var parts = new (Vector2 Min, Vector2 Max)[]
        {
            (new(left, top), new(left + leg, low)), (new(right - leg, top), new(right, low)), (new(left + leg, middle), new(right - leg, middle + bar)),
        };
        // Aux couleurs des autres icônes.
        var white = ImGui.GetColorU32((Theme.Led ? MenuArt.Colors(Extras.Signs, 6, Theme.LedColor, Theme.LedAccent).Fill : new Vector4(0.96f)) with { W = alpha });
        foreach (var (min, max) in parts) draw.AddRectFilled(at + min, at + max, white);
    }

    // Secondes de recharge de la surprise, de la pièce ou de la Garde-Robe, demandées à Jolie-Miroir.
    private static readonly Dalamud.Plugin.Ipc.ICallGateSubscriber<string, float> recharge = Plugin.PluginInterface.GetIpcSubscriber<string, float>("JolieMiroir.Recharge");

    private static float RechargeOf(string id)
    {
        if (id is not ("b:surprise" or "b:piece" or "b:garderobe") || !recharge.HasFunction) return 0;
        try { return recharge.InvokeFunc(id[2..]); }
        catch { return 0; } // en cours d'arrêt
    }

    // « 5m », puis « 45 » dans la dernière minute, au milieu de l'icône.
    private void WriteRecharge(Vector2 at, float side, float left)
    {
        var words = left > 60 ? $"{MathF.Ceiling(left / 60):0}m" : $"{MathF.Ceiling(left):0}";
        using var font = fonts.Push(Fonts.Expressway, GameFontFamily.Axis, MathF.Max(11, MathF.Round(side * 0.5f)), Config.ExpresswayPath);
        var box = ImGui.CalcTextSize(words);
        Outlined(new Vector2(MathF.Round(at.X + (side - box.X) / 2), MathF.Round(at.Y + (side - box.Y) / 2)), words, new Vector4(0, 0, 0, 1), 1, Vector4.One);
    }

    private void PaintButton(ImDrawListPtr draw, string id, IPlayerCharacter player, Vector2 at, float side)
    {
        var pad = new Vector2(MathF.Round(side * 0.07f));
        var (min, max) = (at + pad, at + new Vector2(side) - pad);
        var (grow, white) = (max - min, ImGui.GetColorU32(Vector4.One));
        if (ButtonOf(id) is { Icon: not 0 } menu)
        {
            // Pas encore débloqué : pâle, comme dans le menu du jeu.
            PaintGameIcon(draw, menu.Icon, at, side, (menu.Item != 0 ? KeySlot(menu.Item) >= 0 : MenuOpen(menu.Menu)) ? 1 : 0.4f);
            return;
        }

        switch (id)
        {
            case "b:reglages":
                Ui.Mog(draw, min - grow * 0.09f, max + grow * 0.09f, Vector4.One, Config.StripColor);
                break;
            case "b:jobs":
                var job = Jobs.Picture(player.ClassJob.RowId);
                draw.AddImage(job, min - grow * 0.2f, max + grow * 0.2f, Vector2.Zero, Vector2.One, white);
                break;
            case "b:journal":
                var ink = ImGui.GetColorU32(Ui.Ink with { W = Config.MeterHidden ? 0.4f : 1 });
                for (var i = 0; i < 3; i++)
                {
                    var left = min.X + grow.X * (0.1f + i * 0.3f);
                    draw.AddRectFilled(new Vector2(MathF.Round(left), MathF.Round(max.Y - grow.Y * (0.4f + i * 0.25f))), new Vector2(MathF.Round(left + grow.X * 0.2f), MathF.Round(max.Y - grow.Y * 0.05f)), ink);
                }

                break;
            default:
                var file = id switch { "b:miroir" => "miroir_fleur", "b:skins" => "miroir_masque", "b:piece" => "miroir_piece", "b:garderobe" => "miroir_cintre", _ => "miroir_de" };
                var wait = RechargeOf(id);
                if (SettingsWindow.Mog(file) is { } image) draw.AddImage(image, min - grow * 0.12f, max + grow * 0.12f, Vector2.Zero, Vector2.One, wait > 0 ? ImGui.GetColorU32(new Vector4(1, 1, 1, 0.4f)) : white);
                if (wait > 0) WriteRecharge(at, side, wait);
                break;
        }
    }

    private void PressButton(string id, bool right)
    {
        if (ButtonOf(id) is { Item: not 0 } key)
        {
            if (!right) UseKeyItem(key.Item);
            return;
        }

        if (ButtonOf(id) is { Menu: not 0 } menu)
        {
            if (!right) OpenMenu(menu.Menu);
            return;
        }

        switch (id)
        {
            case "b:reglages" when !right: plugin.Settings.IsOpen = !plugin.Settings.IsOpen; break;
            case "b:journal" when !right:
                Config.MeterHidden = !Config.MeterHidden;
                plugin.Save();
                break;
            case "b:jobs" when !right: plugin.ToggleJobPanel(); break;
            case "b:miroir" when !right: Plugin.Commands.ProcessCommand(MirrorCommand); break;
            case "b:skins": Plugin.Commands.ProcessCommand(MirrorCommand + (right ? " retirer" : " skins")); break;
            case "b:surprise": Plugin.Commands.ProcessCommand(MirrorCommand + (right ? " melange" : " surprise")); break;
            case "b:garderobe": Plugin.Commands.ProcessCommand(MirrorCommand + (right ? " melange" : " garderobe")); break;
            case "b:piece": Plugin.Commands.ProcessCommand(MirrorCommand + (right ? " facettes" : " piece")); break;
        }
    }

    private static List<InfoLine> ButtonLines(string id)
    {
        var button = ButtonOf(id);
        if (button.Item != 0 && KeySlot(button.Item) < 0) return new() { new("Tu n'as pas cet objet sur toi", string.Empty) };
        var lines = new List<InfoLine> { new("Clic", button.Click) };
        if (button.Menu != 0 && !MenuOpen(button.Menu)) lines.Add(new("Pas encore débloqué", string.Empty));
        if (button.RightClick.Length > 0) lines.Add(new("Clic droit", button.RightClick));
        return lines;
    }
}
