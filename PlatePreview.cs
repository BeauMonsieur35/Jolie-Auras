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

    // Aperçu collé à la fenêtre des réglages : à droite, ou à gauche s'il n'y a pas la place.
    private void DrawPlatePanel(Vector2 windowAt, Vector2 windowSize)
    {
        var c = Config.Nameplates;
        c.Ready();
        var scale = ImGuiHelpers.GlobalScale;
        var zoom = MathF.Max(1, c.TargetScale / 100f);
        // Badges à gauche de la barre : la nameplate est décalée pour leur laisser la place.
        var badges = c.ShowMarker && c.MarkerPlace is FramePlace.Left or FramePlace.LeftTop or FramePlace.LeftBottom ? new[] { c.MarkerRank, c.MarkerFate, c.MarkerHunt }.Count(b => b) * (c.MarkerSize + 2) * zoom * scale : 0;
        var screen = ImGui.GetMainViewport();
        var size = new Vector2(Math.Clamp(c.Width * zoom * scale + badges + 80 * scale, 340 * scale, 720 * scale), MathF.Min(windowSize.Y, 400 * scale));
        var x = windowAt.X + windowSize.X + 4 * scale;
        var middle = windowAt + windowSize / 2;
        var inGame = middle.X > screen.Pos.X && middle.X < screen.Pos.X + screen.Size.X && middle.Y > screen.Pos.Y && middle.Y < screen.Pos.Y + screen.Size.Y;
        if (inGame && x + size.X > screen.Pos.X + screen.Size.X)
        {
            // À droite tant qu'il reste une place raisonnable, quitte à être plus étroit ; sinon du côté le plus large.
            var right = screen.Pos.X + screen.Size.X - x;
            var left = windowAt.X - 4 * scale - screen.Pos.X;
            var onRight = right >= 340 * scale || right >= left;
            size.X = MathF.Min(size.X, MathF.Max(280 * scale, onRight ? right : left));
            x = onRight ? screen.Pos.X + screen.Size.X - size.X : MathF.Max(screen.Pos.X, windowAt.X - 4 * scale - size.X);
        }

        ImGui.SetNextWindowPos(new Vector2(MathF.Round(x), windowAt.Y), ImGuiCond.Always);
        ImGui.SetNextWindowSize(size, ImGuiCond.Always);
        ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, new Vector2(14, 10) * scale);
        var shown = ImGui.Begin("Aperçu###jolieplateapercu", ImGuiWindowFlags.NoDecoration | ImGuiWindowFlags.NoMove | ImGuiWindowFlags.NoSavedSettings | ImGuiWindowFlags.NoFocusOnAppearing | ImGuiWindowFlags.NoNav);
        ImGui.PopStyleVar();
        if (shown)
        {
            Ui.Strip();
            var kept = Ui.Right;
            Ui.Right = ImGui.GetWindowPos().X + size.X - 14 * scale;
            Seg("Aperçu", new[] { "Ma cible", "Autre", "Au repos" }, platePreview, v => platePreview = v);
            var at = ImGui.GetCursorScreenPos();
            var area = new Vector2(Ui.Right - at.X, ImGui.GetWindowPos().Y + size.Y - 10 * scale - at.Y);
            var draw = ImGui.GetWindowDrawList();
            draw.AddRectFilled(at, at + area, ImGui.GetColorU32(new Vector4(0.36f, 0.39f, 0.33f, 1f)));
            draw.PushClipRect(at, at + area, true);
            // Panneau étroit : tout rétrécit pour rester visible en entier.
            var own = platePreview == 0 ? c.TargetScale / 100f : 1;
            var fit = MathF.Min(1, (area.X - 16 * scale) / MathF.Max(1, (c.Width * scale + badges / zoom) * own));
            var bar = plugin.PreviewPlate(new Vector2(MathF.Round(at.X + (area.X + badges / zoom * own * fit) / 2), MathF.Round(at.Y + area.Y * 0.62f)), platePreview == 0, platePreview != 2, fit);
            draw.PopClipRect();

            // Un clic sur une partie de la nameplate ouvre l'onglet qui la règle.
            if (ImGui.InvisibleButton("##partie", new Vector2(MathF.Max(1, area.X), MathF.Max(1, area.Y))) && Part() is { } chosen)
            {
                pageTabs["Nameplates"] = chosen.Tab;
                scrollTop = true;
            }

            if (ImGui.IsItemHovered() && Part() is { } over)
            {
                ImGui.SetMouseCursor(ImGuiMouseCursor.Hand);
                draw.AddRect(new Vector2(at.X + 2, over.Top), new Vector2(at.X + area.X - 2, over.Low), ImGui.GetColorU32(Ui.Gold with { W = 0.55f }), 3 * scale);
            }

            Ui.Right = kept;

            (int Tab, float Top, float Low)? Part()
            {
                var y = ImGui.GetMousePos().Y;
                return y < bar.Name ? (4, at.Y + 2, bar.Name) : y < bar.Min.Y ? (3, bar.Name, bar.Min.Y) : y <= bar.Max.Y ? (0, bar.Min.Y, bar.Max.Y) : (5, bar.Max.Y, at.Y + area.Y - 2);
            }
        }

        ImGui.End();
    }
}
