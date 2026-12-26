using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Game.ClientState.Fates;
using Dalamud.Game.Text.SeStringHandling.Payloads;
using Dalamud.Interface.ManagedFontAtlas;
using Dalamud.Interface.Textures;
using Dalamud.Interface.Utility;

namespace JolieAuras;

// Liste des ALÉA de la zone où se trouve le joueur : bonus, avancement et temps restant.
public sealed partial class Overlay
{
    private const float FateMinSize = 12, FateMaxSize = 40;

    // Police affichée, et celle de la nouvelle taille en préparation : l'ancienne reste à l'écran jusqu'à ce qu'elle soit prête.
    private IFontHandle? fateFont, fateNextFont;
    private float fateFontSize, fateNextSize;
    // Coin tiré : taille du texte et de la fenêtre au départ, et écart entre la souris et le coin.
    private (float Size, Vector2 Box, Vector2 Grab)? fatePull;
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
        PrepareFateFont();
        var ready = fateFont!.Available;
        using var pushed = ready ? fateFont.Push() : null;
        var wanted = Math.Clamp(Config.FateSize, FateMinSize, FateMaxSize);
        // Pendant qu'on tire le coin, la police est étirée pour suivre la souris en continu ; elle est refaite, nette, au relâchement.
        var font = ImGui.GetFont();
        var fontScale = font.Scale;
        if (ready)
        {
            font.Scale = fontScale * wanted / fateFontSize;
            ImGui.PushFont(font);
        }

        var zoom = wanted / 19f;
        Ui.PushStyle();
        ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, new Vector2(14, 12) * zoom);
        ImGui.PushStyleVar(ImGuiStyleVar.FramePadding, new Vector2(8, 5) * zoom);
        ImGui.PushStyleVar(ImGuiStyleVar.CellPadding, new Vector2(5, 3) * zoom);
        // Fenêtre bloquée, ou souris sur le cadenas ou le coin : la fenêtre ne doit pas suivre la souris.
        var fixedPlace = Config.FateLocked || fatePull != null || Over(FateLock()) || Over(FateCorner());
        ImGuiHelpers.ForceNextWindowMainViewport();
        var open = true;
        if (ImGui.Begin("ALÉA###jolieaurasfates", ref open, ImGuiWindowFlags.AlwaysAutoResize | ImGuiWindowFlags.NoCollapse | ImGuiWindowFlags.NoFocusOnAppearing | ImGuiWindowFlags.NoScrollbar | (fixedPlace ? ImGuiWindowFlags.NoMove : ImGuiWindowFlags.None)))
        {
            if (fates.Count == 0) ImGui.TextColored(Ui.Muted, "Aucun ALÉA dans cette zone");
            else if (ImGui.BeginTable("fates", 6, ImGuiTableFlags.SizingFixedFit | ImGuiTableFlags.NoHostExtendX))
            {
                foreach (var fate in fates) DrawFate(fate);
                ImGui.EndTable();
            }
        }

        fateBox = (ImGui.GetWindowPos(), ImGui.GetWindowPos() + ImGui.GetWindowSize());
        FateControls();
        ImGui.End();
        ImGui.PopStyleVar(3);
        Ui.PopStyle();
        if (ready)
        {
            font.Scale = fontScale;
            ImGui.PopFont();
        }

        if (open) return;
        Config.FateList = false;
        plugin.Save();
    }

    private static bool Over((Vector2 Min, Vector2 Max) box)
    {
        var mouse = ImGui.GetMousePos();
        return mouse.X >= box.Min.X && mouse.X < box.Max.X && mouse.Y >= box.Min.Y && mouse.Y < box.Max.Y;
    }

    // Cadenas dans la barre de titre, à gauche de la croix ; coin à tirer en bas à droite.
    private (Vector2 Min, Vector2 Max) FateLock()
    {
        var text = ImGui.GetFontSize();
        var pad = ImGui.GetStyle().FramePadding;
        var min = new Vector2(fateBox.Max.X - pad.X * 2 - text * 2, fateBox.Min.Y + pad.Y);
        return (min, min + new Vector2(text));
    }

    private (Vector2 Min, Vector2 Max) FateCorner() => (fateBox.Max - new Vector2(ImGui.GetFontSize() * 0.9f), fateBox.Max);

    private void PrepareFateFont()
    {
        var wanted = Math.Clamp(Config.FateSize, FateMinSize, FateMaxSize);
        if (fateFont == null)
        {
            fateFont = SettingsWindow.MakeFont(wanted);
            fateFontSize = wanted;
        }

        if (fateNextFont is { Available: true })
        {
            fateFont.Dispose();
            (fateFont, fateFontSize, fateNextFont) = (fateNextFont, fateNextSize, null);
        }

        if (fatePull != null || fateNextFont != null || wanted == fateFontSize) return;
        fateNextFont = SettingsWindow.MakeFont(wanted);
        fateNextSize = wanted;
    }

    private void FateControls()
    {
        var draw = ImGui.GetWindowDrawList();
        var hovered = ImGui.IsWindowHovered();
        draw.PushClipRect(fateBox.Min, fateBox.Max, false);

        var box = FateLock();
        var overLock = hovered && fatePull == null && Over(box);
        var size = box.Max.X - box.Min.X;
        var color = ImGui.GetColorU32(overLock ? Vector4.One : Config.FateLocked ? Ui.Gold : Ui.Muted);
        var line = MathF.Max(1.5f, size * 0.11f);
        // Dessiné et non écrit : net à toutes les tailles. L'anse se décale quand le cadenas est ouvert.
        draw.AddRectFilled(box.Min + new Vector2(0.16f, 0.46f) * size, box.Min + new Vector2(0.84f, 0.94f) * size, color, size * 0.08f);
        var arch = box.Min + new Vector2(Config.FateLocked ? 0.5f : 0.74f, 0.3f) * size;
        var radius = size * 0.2f;
        draw.PathLineTo(arch + new Vector2(-radius, size * 0.18f));
        draw.PathArcTo(arch, radius, MathF.PI, MathF.PI * 2);
        if (Config.FateLocked) draw.PathLineTo(arch + new Vector2(radius, size * 0.18f));
        draw.PathStroke(color, ImDrawFlags.None, line);
        if (overLock && ImGui.IsMouseClicked(ImGuiMouseButton.Left))
        {
            Config.FateLocked = !Config.FateLocked;
            plugin.Save();
        }

        if (!Config.FateLocked)
        {
            var corner = FateCorner();
            var overCorner = hovered && Over(corner);
            draw.AddTriangleFilled(new Vector2(corner.Max.X, corner.Min.Y), corner.Max, new Vector2(corner.Min.X, corner.Max.Y),
                ImGui.GetColorU32(fatePull != null || overCorner ? Ui.Gold : Ui.Muted with { W = 0.6f }));
            if (overCorner || fatePull != null) ImGui.SetMouseCursor(ImGuiMouseCursor.ResizeNwse);
            if (overCorner && ImGui.IsMouseClicked(ImGuiMouseButton.Left)) fatePull = (Math.Clamp(Config.FateSize, FateMinSize, FateMaxSize), fateBox.Max - fateBox.Min, fateBox.Max - ImGui.GetMousePos());
        }

        draw.PopClipRect();

        // Tirer le coin change la taille du texte : la fenêtre suit, avec ses icônes et ses marges.
        if (fatePull is not { } pull) return;
        var wide = ImGui.GetMousePos() + pull.Grab - fateBox.Min;
        var ratio = (wide.X * pull.Box.X + wide.Y * pull.Box.Y) / pull.Box.LengthSquared();
        Config.FateSize = Math.Clamp(pull.Size * ratio, FateMinSize, FateMaxSize);
        if (ImGui.IsMouseDown(ImGuiMouseButton.Left)) return;
        fatePull = null;
        plugin.Save();
    }

    private void DrawFate(IFate fate)
    {
        var waiting = fate.State == FateState.Preparing;
        var bonus = fate.HasBonus && Config.FateBonusTint;
        var color = bonus ? Config.FateBonusColor : waiting ? Ui.Muted : ImGui.GetStyle().Colors[(int)ImGuiCol.Text];
        ImGui.TableNextRow();

        ImGui.TableNextColumn();
        var size = new Vector2(ImGui.GetTextLineHeight());
        if (fate.MapIconId != 0) ImGui.Image(Plugin.Textures.GetFromGameIcon(new GameIconLookup(fate.MapIconId)).GetWrapOrEmpty().Handle, size);
        else ImGui.Dummy(size);

        // Toute la ligne se clique : carte du jeu ouverte sur l'ALÉA, avec le drapeau dessus.
        ImGui.TableNextColumn();
        ImGui.PushStyleColor(ImGuiCol.Text, color);
        var clicked = ImGui.Selectable($"{fate.Name.TextValue}##fate{fate.FateId}", false, ImGuiSelectableFlags.SpanAllColumns);
        ImGui.PopStyleColor();
        if (clicked && (Config.FateLocked || !Over(FateCorner())))
            Plugin.GameGui.OpenMapWithMapLink(new MapLinkPayload(Plugin.ClientState.TerritoryType, Plugin.ClientState.MapId,
                (int)(fate.Position.X * 1000), (int)(fate.Position.Z * 1000)));
        Cell($"Niv. {fate.Level}", Ui.Muted);
        Cell($"{fate.Progress} %", color);
        // Pas encore lancé (un PNJ attend qu'on lui parle) : le jeu n'a pas de compte à rebours fiable à donner.
        var left = Math.Max(0, fate.TimeRemaining);
        Cell(waiting ? "À lancer" : $"{left / 60}:{left % 60:00}", color);
        Cell(fate.HasBonus ? "Bonus" : "-", fate.HasBonus ? color : Ui.Muted);

        static void Cell(string text, Vector4 color)
        {
            ImGui.TableNextColumn();
            ImGui.PushStyleColor(ImGuiCol.Text, color);
            ImGui.TextUnformatted(text);
            ImGui.PopStyleColor();
        }
    }
}
