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
    internal readonly record struct InfoButton(string Id, string Name, bool Mirror, string Click, string RightClick = "");

    private const string MirrorCommand = "/miroir";

    internal static readonly InfoButton[] InfoButtons =
    {
        new("b:reglages", "Réglages", false, "Ouvrir ou fermer les réglages"),
        new("b:journal", "Journal", false, "Afficher ou cacher le journal"),
        new("b:jobs", "Jobs", false, "Ouvrir ou fermer le panneau des jobs"),
        new("b:perso", "Personnage", false, "Ouvrir ou fermer la fiche de personnage du jeu"),
        new("b:miroir", "Miroir", true, "Ouvrir ou fermer Jolie-Miroir"),
        new("b:skins", "Skins", true, "Ouvrir ou fermer le panneau des skins", "Retirer le skin porté"),
        new("b:surprise", "Surprise", true, "Un look au hasard, tout de suite", "Choisir ce qui est mélangé"),
    };

    internal static bool IsButton(string id) => id.StartsWith("b:");

    // Jolie-Miroir en marche, ou journal activé : sinon le bouton ne servirait à rien, sa case s'efface.
    internal static bool MirrorHere => Plugin.Commands.Commands.ContainsKey(MirrorCommand);

    internal bool ButtonHere(InfoButton button) => button.Mirror ? MirrorHere : button.Id != "b:journal" || Config.MeterEnabled;

    private List<string> ShownSlots(InfoBar c) => c.Slots.Where(id => !IsButton(id) || InfoButtons.Any(b => b.Id == id && ButtonHere(b))).ToList();

    // Une barre faite seulement de boutons prend juste leur largeur.
    internal static bool OnlyButtons(InfoBar c) => c.Slots.Count > 0 && c.Slots.All(IsButton);

    private Vector2 InfoSize(InfoBar c)
    {
        var scale = ImGuiHelpers.GlobalScale;
        var high = MathF.Max(8, MathF.Round(c.Height * scale));
        if (c.Followed > 0) return new(c.Followed, high);
        if (!OnlyButtons(c)) return new(MathF.Round(c.Width * scale), high);
        var ids = ShownSlots(c);
        return new(MathF.Max(high, ids.Sum(id => ButtonWidth(c, id, high)) + InfoGap(c) * Math.Max(0, ids.Count - 1)), high);
    }

    private static float InfoGap(InfoBar c) => c.Style == InfoStyle.Pills ? MathF.Round(c.Gap * ImGuiHelpers.GlobalScale) : 0;

    private IDisposable InfoFont(InfoBar c) => fonts.Push(c.Text.Font, GameFontFamily.Axis, Math.Clamp(c.Text.Points * ImGuiHelpers.GlobalScale, 8, 120), Config.ExpresswayPath);

    private float ButtonWidth(InfoBar c, string id, float high)
    {
        if (c.Buttons == ButtonLook.Icon) return high;
        using var font = InfoFont(c);
        var text = MathF.Ceiling(ImGui.CalcTextSize(InfoName(id)).X);
        return MathF.Round(text + (c.Buttons == ButtonLook.Both ? high + 12 * ImGuiHelpers.GlobalScale : 20 * ImGuiHelpers.GlobalScale));
    }

    // Cases montrées, de gauche à droite : les boutons prennent leur largeur, les infos se partagent le reste.
    // Bords arrondis au pixel : les cases se touchent sans trou.
    private List<(string Id, Vector2 At, Vector2 Size)> InfoCells(InfoBar c, Vector2 at, Vector2 size)
    {
        var ids = ShownSlots(c);
        var cells = new List<(string, Vector2, Vector2)>(ids.Count);
        if (ids.Count == 0) return cells;
        var gap = InfoGap(c);
        var room = MathF.Max(1, size.X - gap * (ids.Count - 1));
        var widths = ids.Select(id => IsButton(id) ? ButtonWidth(c, id, size.Y) : 0).ToArray();
        var taken = widths.Sum();
        var infos = ids.Count(id => !IsButton(id));
        // Barre trop étroite : les boutons se serrent. Barre de boutons qui suit un élément : ils la remplissent.
        var fit = taken <= 0 ? 1 : infos == 0 ? room / taken : MathF.Min(1, room * 0.7f / taken);
        var each = infos == 0 ? 0 : MathF.Max(1, (room - taken * fit) / infos);
        var (before, passed) = (0f, 0);
        for (var i = 0; i < ids.Count; i++)
        {
            var button = IsButton(ids[i]);
            var from = before * fit + passed * each + i * gap;
            var wide = button ? widths[i] * fit : each;
            var left = Snap(from);
            cells.Add((ids[i], at with { X = at.X + left }, size with { X = Snap(from + wide) - left }));
            if (button) before += widths[i]; else passed++;
        }

        return cells;
    }

    private void DrawInfoButton(InfoBar c, string id, IPlayerCharacter player, Vector2 at, Vector2 box)
    {
        var scale = ImGuiHelpers.GlobalScale;
        var draw = ImGui.GetWindowDrawList();
        var side = MathF.Min(box.Y, box.X);
        if (c.Buttons == ButtonLook.Icon)
        {
            PaintButton(draw, id, player, at + new Vector2(Snap((box.X - side) / 2), Snap((box.Y - side) / 2)), side);
            return;
        }

        using var font = InfoFont(c);
        var icon = c.Buttons == ButtonLook.Both ? side : 0;
        var name = InfoName(id);
        var room = MathF.Max(0, box.X - icon - 6 * scale);
        if (ImGui.CalcTextSize(name).X > room) name = Shorten(name, room);
        var text = ImGui.CalcTextSize(name);
        var start = at.X + Snap((box.X - icon - text.X) / 2);
        if (icon > 0) PaintButton(draw, id, player, new Vector2(start - Snap(2 * scale), at.Y), side);
        Outlined(new Vector2(start + icon, at.Y + Snap((box.Y - text.Y) / 2 + c.Text.Y)), name, c.Text.OutlineColor, c.Text.Outline ? c.Text.OutlineWidth : 0, c.Text.Color);
    }

    // Les mêmes images que sur la mini-carte. Journal caché : son symbole pâlit.
    private void PaintButton(ImDrawListPtr draw, string id, IPlayerCharacter player, Vector2 at, float side)
    {
        var pad = new Vector2(MathF.Round(side * 0.14f));
        var (min, max) = (at + pad, at + new Vector2(side) - pad);
        var (grow, white) = (max - min, ImGui.GetColorU32(Vector4.One));
        switch (id)
        {
            case "b:reglages":
                Ui.Neon(draw, "mog", min - grow * 0.09f, max + grow * 0.09f, Vector4.One);
                break;
            case "b:jobs":
                var job = Plugin.Textures.GetFromGameIcon(new GameIconLookup(62100 + player.ClassJob.RowId)).GetWrapOrEmpty();
                draw.AddImage(job.Handle, min - grow * 0.2f, max + grow * 0.2f, Vector2.Zero, Vector2.One, white);
                break;
            case "b:perso":
                // Une tête et des épaules, sur la même teinte que le journal.
                var skin = ImGui.GetColorU32(Ui.Ink);
                var middle = min.X + grow.X / 2;
                draw.AddCircleFilled(new Vector2(middle, min.Y + grow.Y * 0.29f), grow.X * 0.21f, skin, 32);
                draw.AddRectFilled(new Vector2(middle - grow.X * 0.38f, min.Y + grow.Y * 0.57f), new Vector2(middle + grow.X * 0.38f, max.Y - grow.Y * 0.04f), skin, grow.X * 0.3f, ImDrawFlags.RoundCornersTop);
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
                var file = id switch { "b:miroir" => "miroir_fleur", "b:skins" => "miroir_masque", _ => "miroir_de" };
                if (SettingsWindow.Mog(file) is { } image) draw.AddImage(image, min - grow * 0.12f, max + grow * 0.12f, Vector2.Zero, Vector2.One, white);
                break;
        }
    }

    private void PressButton(string id, bool right)
    {
        switch (id)
        {
            case "b:reglages" when !right: plugin.Settings.IsOpen = !plugin.Settings.IsOpen; break;
            case "b:journal" when !right:
                Config.MeterHidden = !Config.MeterHidden;
                plugin.Save();
                break;
            case "b:jobs" when !right: plugin.ToggleJobPanel(); break;
            case "b:perso" when !right: OpenInfo("ilvl"); break;
            case "b:miroir" when !right: Plugin.Commands.ProcessCommand(MirrorCommand); break;
            case "b:skins": Plugin.Commands.ProcessCommand(MirrorCommand + (right ? " retirer" : " skins")); break;
            case "b:surprise": Plugin.Commands.ProcessCommand(MirrorCommand + (right ? " melange" : " surprise")); break;
        }
    }

    private static List<InfoLine> ButtonLines(string id)
    {
        var button = InfoButtons.First(b => b.Id == id);
        var lines = new List<InfoLine> { new("Clic", button.Click) };
        if (button.RightClick.Length > 0) lines.Add(new("Clic droit", button.RightClick));
        return lines;
    }
}
