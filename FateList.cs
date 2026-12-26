using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Game.ClientState.Fates;
using Dalamud.Interface.ManagedFontAtlas;
using Dalamud.Interface.Textures;
using Dalamud.Interface.Utility;

namespace JolieAuras;

// Liste des ALÉA de la zone où se trouve le joueur : bonus, avancement et temps restant.
public sealed partial class Overlay
{
    private IFontHandle? fateFont;
    // Place de la fenêtre à la dernière image : elle s'efface derrière les fenêtres du jeu, comme les groupes.
    private (Vector2 Min, Vector2 Max) fateBox;

    private void DrawFates(List<(Vector2 Min, Vector2 Max)> covers)
    {
        if (!Config.FateList) return;
        if (covers.Any(c => fateBox.Min.X < c.Max.X && fateBox.Max.X > c.Min.X && fateBox.Min.Y < c.Max.Y && fateBox.Max.Y > c.Min.Y)) return;

        // Bonus d'abord, puis ceux qui finissent le plus tôt ; ceux qui attendent d'être lancés en dernier.
        var fates = Plugin.Fates
            .Where(f => f.State is FateState.Preparing or FateState.Running or FateState.Ending)
            .OrderByDescending(f => f.HasBonus)
            .ThenBy(f => f.State == FateState.Preparing)
            .ThenBy(f => f.TimeRemaining)
            .ToList();
        // Rien dans la zone : la fenêtre ne reste visible que pendant les réglages, pour la placer.
        if (fates.Count == 0 && Config.Locked) return;

        // Même police, même taille et même habillage que le panneau des jobs.
        fateFont ??= SettingsWindow.MakeFont(19);
        using var pushed = fateFont.Available ? fateFont.Push() : null;
        Ui.PushStyle();
        ImGuiHelpers.ForceNextWindowMainViewport();
        var open = true;
        if (ImGui.Begin("ALÉA###jolieaurasfates", ref open, ImGuiWindowFlags.AlwaysAutoResize | ImGuiWindowFlags.NoCollapse | ImGuiWindowFlags.NoFocusOnAppearing | ImGuiWindowFlags.NoScrollbar))
        {
            if (fates.Count == 0) ImGui.TextColored(Ui.Muted, "Aucun ALÉA dans cette zone");
            else if (ImGui.BeginTable("fates", 6, ImGuiTableFlags.SizingFixedFit | ImGuiTableFlags.NoHostExtendX))
            {
                foreach (var fate in fates) DrawFate(fate);
                ImGui.EndTable();
            }
        }

        fateBox = (ImGui.GetWindowPos(), ImGui.GetWindowPos() + ImGui.GetWindowSize());
        ImGui.End();
        Ui.PopStyle();

        if (open) return;
        Config.FateList = false;
        plugin.Save();
    }

    private static void DrawFate(IFate fate)
    {
        var waiting = fate.State == FateState.Preparing;
        var color = fate.HasBonus ? Ui.Gold : waiting ? Ui.Muted : ImGui.GetStyle().Colors[(int)ImGuiCol.Text];
        ImGui.TableNextRow();

        ImGui.TableNextColumn();
        var size = new Vector2(ImGui.GetTextLineHeight());
        if (fate.MapIconId != 0) ImGui.Image(Plugin.Textures.GetFromGameIcon(new GameIconLookup(fate.MapIconId)).GetWrapOrEmpty().Handle, size);
        else ImGui.Dummy(size);

        Cell(fate.Name.TextValue, color);
        Cell($"Niv. {fate.Level}", Ui.Muted);
        Cell($"{fate.Progress} %", color);
        // Pas encore lancé (un PNJ attend qu'on lui parle) : le jeu n'a pas de compte à rebours fiable à donner.
        var left = Math.Max(0, fate.TimeRemaining);
        Cell(waiting ? "À lancer" : $"{left / 60}:{left % 60:00}", color);
        Cell(fate.HasBonus ? "Bonus" : "-", fate.HasBonus ? Ui.Gold : Ui.Muted);

        static void Cell(string text, Vector4 color)
        {
            ImGui.TableNextColumn();
            ImGui.PushStyleColor(ImGuiCol.Text, color);
            ImGui.TextUnformatted(text);
            ImGui.PopStyleColor();
        }
    }
}
