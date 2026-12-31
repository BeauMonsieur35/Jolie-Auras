using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility;

namespace JolieAuras;

public sealed partial class Overlay
{
    // Exemple de nameplate dessiné dans la fenêtre en cours ; donne la place de sa barre et le haut de la ligne du nom.
    internal (Vector2 Min, Vector2 Max, float Name) PreviewPlate(Vector2 foot, bool target, bool fighting, float fit)
    {
        var config = Config.Nameplates;
        config.Ready();
        var plate = SamplePlate(config, 100, target, fighting);
        plate.Foot = foot;
        plate.Scale *= fit;
        var scale = ImGuiHelpers.GlobalScale;
        DrawPlate(config, plate, scale);
        var half = config.Width * scale * plate.Scale / 2;
        var top = foot.Y - config.Height * scale * plate.Scale;
        return (new Vector2(foot.X - half, top), new Vector2(foot.X + half, foot.Y), top - (config.Name.Points + 2 * scale) * plate.Scale);
    }
}

public sealed partial class SettingsWindow
{
    private int platePreview; // 0 : ma cible, 1 : un autre ennemi, 2 : pas en combat

    // Aperçu en bandeau, au-dessus des réglages : tout rétrécit pour rester visible en entier.
    private void DrawPlateBand()
    {
        var c = Config.Nameplates;
        c.Ready();
        var scale = ImGuiHelpers.GlobalScale;
        var at = ImGui.GetWindowPos();
        var area = ImGui.GetWindowSize();
        var draw = ImGui.GetWindowDrawList();
        Ui.Stage(draw, at, at + area);

        var own = platePreview == 0 ? c.TargetScale / 100f : 1;
        // Badges à gauche de la barre : la nameplate est décalée pour leur laisser la place.
        var badges = c.ShowMarker && c.MarkerPlace is FramePlace.Left or FramePlace.LeftTop or FramePlace.LeftBottom ? new[] { c.MarkerRank, c.MarkerFate, c.MarkerHunt }.Count(b => b) * (c.MarkerSize + 2) * scale : 0;
        var above = (c.Name.Points + 8 + (c.Debuffs is { Show: true } d ? d.Size + 14 : 0)) * own * scale;
        var below = (c.ShowCast ? 34 : 8) * own * scale;
        var body = c.Height * own * scale;
        var fit = MathF.Min(1, MathF.Min((area.X - 24 * scale) / MathF.Max(1, (c.Width * scale + badges) * own), (area.Y - 12 * scale) / (above + body + below)));
        var foot = new Vector2(MathF.Round(at.X + (area.X + badges * own * fit) / 2), MathF.Round(at.Y + (area.Y - (above + body + below) * fit) / 2 + (above + body) * fit));
        draw.PushClipRect(at, at + area, true);
        (Vector2 Min, Vector2 Max, float Name) bar = default;
        TextEdge.Sample(() => bar = plugin.PreviewPlate(foot, platePreview == 0, platePreview != 2, fit));
        draw.PopClipRect();

        // Un clic sur une partie de la nameplate ouvre l'onglet qui la règle.
        ImGui.SetCursorScreenPos(at);
        if (ImGui.InvisibleButton("##partie", area) && Part() is { } chosen) { pageTabs["Nameplates"] = chosen.Tab; scrollTop = true; }
        ImGui.SetItemAllowOverlap();
        if (ImGui.IsItemHovered() && Part() is { } over)
        {
            ImGui.SetMouseCursor(ImGuiMouseCursor.Hand);
            var reach = new Vector2(6 * scale, 0);
            draw.AddRect(new Vector2(bar.Min.X, over.Top) - reach, new Vector2(bar.Max.X, over.Low) + reach, ImGui.GetColorU32(Ui.Gold with { W = 0.6f }), 3 * scale);
        }

        ImGui.SetCursorScreenPos(at + new Vector2(20, 8) * scale);
        Ui.Right = at.X + area.X - 20 * scale;
        Ui.Row("##montrer");
        Ui.Segments(ref platePreview, new[] { "Ma cible", "Autre", "Au repos" }, ImGui.GetFontSize() * 13);
        ImGui.PopID();

        (int Tab, float Top, float Low)? Part()
        {
            var mouse = ImGui.GetMousePos();
            if (mouse.X < bar.Min.X - 40 * scale || mouse.X > bar.Max.X + 40 * scale) return null;
            var y = mouse.Y;
            return y < bar.Name ? (4, at.Y + 2, bar.Name) : y < bar.Min.Y ? (3, bar.Name, bar.Min.Y) : y <= bar.Max.Y ? (0, bar.Min.Y, bar.Max.Y) : (5, bar.Max.Y, at.Y + area.Y - 2);
        }
    }
}
