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
        if (Config.FateBare)
            foreach (var part in new[] { ImGuiCol.WindowBg, ImGuiCol.Border, ImGuiCol.TitleBg, ImGuiCol.TitleBgActive }) ImGui.PushStyleColor(part, Vector4.Zero);
        var open = true;
        if (Config.FateHidden) DrawFateShow(zoom);
        else DrawFateWindow(fates, ref open);
        if (Config.FateBare) ImGui.PopStyleColor(4);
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

    private void DrawFateWindow(List<IFate> fates, ref bool open)
    {
        // Fenêtre bloquée, ou souris sur un bouton ou le coin : la fenêtre ne doit pas suivre la souris.
        var fixedPlace = Config.FateLocked || fatePull != null || Over(FateSlot(1)) || Over(FateSlot(2)) || Over(FateCorner());
        ImGuiHelpers.ForceNextWindowMainViewport();
        // Titre écrit par FateControls (ombré quand il n'y a pas de fond).
        if (ImGui.Begin("###jolieaurasfates", ref open, ImGuiWindowFlags.AlwaysAutoResize | ImGuiWindowFlags.NoCollapse | ImGuiWindowFlags.NoFocusOnAppearing | ImGuiWindowFlags.NoScrollbar | (fixedPlace ? ImGuiWindowFlags.NoMove : ImGuiWindowFlags.None)))
        {
            if (fates.Count == 0)
            {
                FateShadow(ImGui.GetCursorScreenPos(), "Aucun ALÉA dans cette zone");
                ImGui.TextColored(Ui.Muted, "Aucun ALÉA dans cette zone");
            }
            else if (ImGui.BeginTable("fates", 6, ImGuiTableFlags.SizingFixedFit | ImGuiTableFlags.NoHostExtendX))
            {
                foreach (var fate in fates) DrawFate(fate);
                ImGui.EndTable();
            }
        }

        fateBox = (ImGui.GetWindowPos(), ImGui.GetWindowPos() + ImGui.GetWindowSize());
        FateControls();
        ImGui.End();
    }

    // Liste repliée : seulement le bouton « + », là où était le « - » (comme le journal de combat).
    private void DrawFateShow(float zoom)
    {
        var square = ImGui.GetFrameHeight();
        var pad = new Vector2(8, 6) * zoom;
        ImGuiHelpers.ForceNextWindowMainViewport();
        ImGui.SetNextWindowPos(ImGui.GetMainViewport().Pos + Config.FateButtonPos - new Vector2(square / 2) - pad, ImGuiCond.Always);
        ImGui.SetNextWindowSize(new Vector2(square) + pad * 2, ImGuiCond.Always);
        ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, pad);
        if (ImGui.Begin("##jolieaurasfatesshow", ImGuiWindowFlags.NoDecoration | ImGuiWindowFlags.NoMove | ImGuiWindowFlags.NoSavedSettings | ImGuiWindowFlags.NoFocusOnAppearing)
            && ImGui.Button("+##fatesshow", new Vector2(square)))
        {
            Config.FateHidden = false;
            plugin.Save();
        }

        fateBox = (ImGui.GetWindowPos(), ImGui.GetWindowPos() + ImGui.GetWindowSize());
        ImGui.End();
        ImGui.PopStyleVar();
    }

    // Texte avec une ombre noire quand la fenêtre n'a pas de fond : lisible sur le décor.
    private void FateShadow(Vector2 at, string text)
    {
        if (!Config.FateBare) return;
        var draw = ImGui.GetWindowDrawList();
        var black = ImGui.GetColorU32(new Vector4(0, 0, 0, 0.9f));
        var step = MathF.Max(1, MathF.Round(ImGui.GetFontSize() / 19f));
        foreach (var (x, y) in new[] { (-1, 0), (1, 0), (0, -1), (0, 1), (1, 1) }) draw.AddText(at + new Vector2(x, y) * step, black, text);
    }

    private static bool Over((Vector2 Min, Vector2 Max) box)
    {
        var mouse = ImGui.GetMousePos();
        return mouse.X >= box.Min.X && mouse.X < box.Max.X && mouse.Y >= box.Min.Y && mouse.Y < box.Max.Y;
    }

    // Boutons de la barre de titre, à gauche de la croix : 1 pour le « - », 2 pour le cadenas.
    private (Vector2 Min, Vector2 Max) FateSlot(int place)
    {
        var text = ImGui.GetFontSize();
        var pad = ImGui.GetStyle().FramePadding;
        var min = new Vector2(fateBox.Max.X - (pad.X + text) * (place + 1), fateBox.Min.Y + pad.Y);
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

        var title = fateBox.Min + ImGui.GetStyle().FramePadding;
        FateShadow(title, "ALÉA");
        draw.AddText(title, ImGui.GetColorU32(ImGuiCol.Text), "ALÉA");

        var fold = FateSlot(1);
        var overFold = hovered && fatePull == null && Over(fold);
        var middle = (fold.Min + fold.Max) / 2;
        var half = new Vector2(0.26f, 0.05f) * (fold.Max.X - fold.Min.X);
        draw.AddRectFilled(middle - half, middle + half, ImGui.GetColorU32(overFold ? Vector4.One : Ui.Muted));
        if (overFold && ImGui.IsMouseClicked(ImGuiMouseButton.Left))
        {
            Config.FateHidden = true;
            Config.FateButtonPos = middle - ImGui.GetMainViewport().Pos;
            plugin.Save();
        }

        // Le cadenas est plus petit que sa zone de clic.
        var box = FateSlot(2);
        var overLock = hovered && fatePull == null && Over(box);
        var margin = (box.Max.X - box.Min.X) * 0.14f;
        box = (box.Min + new Vector2(margin), box.Max - new Vector2(margin));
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
        var line = ImGui.GetTextLineHeight();
        var size = new Vector2(MathF.Round(line * 1.6f));
        var down = (size.Y - line) / 2; // textes au milieu de la hauteur de l'icône
        if (fate.MapIconId != 0) ImGui.Image(Plugin.Textures.GetFromGameIcon(new GameIconLookup(fate.MapIconId)).GetWrapOrEmpty().Handle, size);
        else ImGui.Dummy(size);

        // Toute la ligne se clique : carte du jeu ouverte sur l'ALÉA, avec le drapeau dessus.
        ImGui.TableNextColumn();
        FateShadow(ImGui.GetCursorScreenPos() + new Vector2(0, down), fate.Name.TextValue);
        ImGui.PushStyleColor(ImGuiCol.Text, color);
        ImGui.PushStyleVar(ImGuiStyleVar.SelectableTextAlign, new Vector2(0, 0.5f));
        var clicked = ImGui.Selectable($"{fate.Name.TextValue}##fate{fate.FateId}", false, ImGuiSelectableFlags.SpanAllColumns, new Vector2(0, size.Y));
        ImGui.PopStyleVar();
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

        void Cell(string text, Vector4 color)
        {
            ImGui.TableNextColumn();
            ImGui.SetCursorPosY(ImGui.GetCursorPosY() + down);
            FateShadow(ImGui.GetCursorScreenPos(), text);
            ImGui.PushStyleColor(ImGuiCol.Text, color);
            ImGui.TextUnformatted(text);
            ImGui.PopStyleColor();
        }
    }
}
