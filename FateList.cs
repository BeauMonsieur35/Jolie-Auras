using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Game.ClientState.Fates;
using Dalamud.Game.Text.SeStringHandling.Payloads;
using Dalamud.Interface.GameFonts;
using Dalamud.Interface.Textures;
using Dalamud.Interface.Utility;

namespace JolieAuras;

// Liste des ALÉA de la zone où se trouve le joueur : bonus, avancement et temps restant.
public sealed partial class Overlay
{
    private const string FateTitle = "ALÉA";

    // Place de la fenêtre à la dernière image : elle s'efface derrière les fenêtres du jeu, comme les groupes.
    private (Vector2 Min, Vector2 Max) fateBox;
    private bool fateFull; // la liste entière, pas le bouton « + »
    private Vector2? fateTo; // place demandée par les réglages ou par l'élément suivi, prise à la prochaine image

    private Piece? FatePiece()
    {
        if (!Config.FateList || Config.FateHidden || !fateFull) return null;
        var at = fateTo ?? fateBox.Min - ImGui.GetMainViewport().Pos;
        // Étirée ou tirée à la souris : elle ne bouge pas toute seule en même temps.
        var click = ImGui.GetIO().MouseClickedPos[0];
        var held = ImGui.IsMouseDown(ImGuiMouseButton.Left) && click.X >= fateBox.Min.X - 6 && click.X <= fateBox.Max.X + 6 && click.Y >= fateBox.Min.Y - 6 && click.Y <= fateBox.Max.Y + 6;
        return new Piece(Whole((at, fateBox.Max - fateBox.Min)), at, p => { if (!held) fateTo = p; });
    }

    private void DrawFates(List<(Vector2 Min, Vector2 Max)> covers)
    {
        if (!Config.FateList || (Config.Locked && Hushed(Config.FateCombatOnly, Config.FateCalmOnly))) return;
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

        var points = Math.Clamp(Config.FateText.Points, 10, 40);
        using var pushed = fonts.Push(Config.FateText.Font, GameFontFamily.Axis, points * ImGuiHelpers.GlobalScale, Config.ExpresswayPath);
        var zoom = points / 20f;
        Ui.PushStyle();
        ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, new Vector2(12, 8) * zoom);
        ImGui.PushStyleVar(ImGuiStyleVar.FramePadding, new Vector2(8, 5) * zoom);
        ImGui.PushStyleVar(ImGuiStyleVar.CellPadding, new Vector2(5, 3) * zoom);
        ImGui.PushStyleColor(ImGuiCol.ResizeGrip, Ui.Muted with { W = 0.6f });
        ImGui.PushStyleColor(ImGuiCol.ResizeGripHovered, Ui.Gold);
        ImGui.PushStyleColor(ImGuiCol.ResizeGripActive, Ui.Gold);
        // Relu une seule fois : autant de couleurs retirées que posées.
        var bare = Config.FateBare;
        if (bare)
            foreach (var part in new[] { ImGuiCol.WindowBg, ImGuiCol.Border, ImGuiCol.TitleBg, ImGuiCol.TitleBgActive }) ImGui.PushStyleColor(part, Vector4.Zero);
        var open = true;
        ImGui.PushStyleVar(ImGuiStyleVar.Alpha, Math.Clamp(Config.FateAlpha, 10, 100) / 100f);
        fateFull = !Config.FateHidden;
        if (Config.FateHidden) DrawFateShow(zoom);
        else DrawFateWindow(fates, ref open);
        ImGui.PopStyleVar();
        ImGui.PopStyleColor(bare ? 7 : 3);
        ImGui.PopStyleVar(3);
        Ui.PopStyle();

        if (open) return;
        Config.FateList = false;
        plugin.Save();
    }

    private void DrawFateWindow(List<IFate> fates, ref bool open)
    {
        // Cadenas fermé : ni déplacement ni étirement. Souris sur un bouton du titre : la fenêtre ne doit pas la suivre.
        var flags = ImGuiWindowFlags.NoCollapse | ImGuiWindowFlags.NoFocusOnAppearing;
        if (Config.FateLocked) flags |= ImGuiWindowFlags.NoMove | ImGuiWindowFlags.NoResize;
        else if (Over(FateSlot(1)) || Over(FateSlot(2))) flags |= ImGuiWindowFlags.NoMove;

        ImGuiHelpers.ForceNextWindowMainViewport();
        // Largeur et hauteur libres ; au minimum, le titre, ses boutons et une ligne.
        var least = new Vector2(ImGui.CalcTextSize(FateTitle).X + (ImGui.GetFontSize() + ImGui.GetStyle().FramePadding.X) * 4, ImGui.GetFontSize() * 4.5f);
        if (fateTo is { } to) ImGui.SetNextWindowPos(ImGui.GetMainViewport().Pos + to, ImGuiCond.Always);
        fateTo = null;
        ImGui.SetNextWindowSizeConstraints(least, new Vector2(4000));
        ImGui.SetNextWindowSize(new Vector2(480, 220) * ImGuiHelpers.GlobalScale, ImGuiCond.FirstUseEver);
        // Titre écrit par FateControls, avec la police et le contour choisis.
        if (ImGui.Begin("###jolieaurasfates", ref open, flags))
        {
            Ui.Strip(Config.FateBare ? 0 : 1, plain: true);
            if (fates.Count == 0) FateHere("Aucun ALÉA dans cette zone", Ui.Muted);
            else if (ImGui.BeginTable("fates", 6, ImGuiTableFlags.SizingFixedFit))
            {
                // Le nom prend la place restante, les autres colonnes gardent leur largeur.
                for (var i = 0; i < 6; i++) ImGui.TableSetupColumn($"##c{i}", i == 1 ? ImGuiTableColumnFlags.WidthStretch : ImGuiTableColumnFlags.WidthFixed);
                foreach (var fate in fates) DrawFate(fate);
                ImGui.EndTable();
            }
        }

        fateBox = (ImGui.GetWindowPos(), ImGui.GetWindowPos() + ImGui.GetWindowSize());
        FateControls();
        if (!Config.Locked && ImGui.IsWindowHovered(ImGuiHoveredFlags.ChildWindows) && ImGui.IsMouseClicked(ImGuiMouseButton.Right)) plugin.Settings.Show("aleas");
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

    private void FateWrite(Vector2 at, string text, Vector4 color)
    {
        var style = Config.FateText;
        Outlined(new Vector2(MathF.Round(at.X), MathF.Round(at.Y)), text, style.OutlineColor, style.Outline ? style.OutlineWidth : 0, color);
    }

    // Même chose à la place du curseur, qui avance ensuite comme un texte normal.
    private void FateHere(string text, Vector4 color)
    {
        FateWrite(ImGui.GetCursorScreenPos(), text, color);
        ImGui.Dummy(ImGui.CalcTextSize(text));
    }

    // Texte trop long pour la place : coupé et terminé par des petits points.
    private static string Shorten(string text, float width)
    {
        if (ImGui.CalcTextSize(text).X <= width) return text;
        int low = 0, high = text.Length;
        while (low < high)
        {
            var middle = (low + high + 1) / 2;
            if (ImGui.CalcTextSize(text[..middle].TrimEnd() + "...").X <= width) low = middle;
            else high = middle - 1;
        }

        return text[..low].TrimEnd() + "...";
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

    private void FateControls()
    {
        var draw = ImGui.GetWindowDrawList();
        var hovered = ImGui.IsWindowHovered();
        draw.PushClipRect(fateBox.Min, fateBox.Max, false);
        FateWrite(fateBox.Min + ImGui.GetStyle().FramePadding, FateTitle, Theme.On ? Ui.Gold : Config.FateText.Color);

        var fold = FateSlot(1);
        var overFold = hovered && Over(fold);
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
        var overLock = hovered && Over(box);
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

        draw.PopClipRect();
    }

    private void DrawFate(IFate fate)
    {
        var waiting = fate.State == FateState.Preparing;
        var bonus = fate.HasBonus && Config.FateBonusTint;
        var color = bonus ? Config.FateBonusColor : waiting ? Ui.Muted : Config.FateText.Color;
        ImGui.TableNextRow();

        ImGui.TableNextColumn();
        var line = ImGui.GetTextLineHeight();
        var size = new Vector2(MathF.Round(line * 1.6f));
        var down = (size.Y - line) / 2; // textes au milieu de la hauteur de l'icône
        if (fate.MapIconId != 0) ImGui.Image(Plugin.Textures.GetFromGameIcon(new GameIconLookup(fate.MapIconId)).GetWrapOrEmpty().Handle, size);
        else ImGui.Dummy(size);

        // Toute la ligne se clique : carte du jeu ouverte sur l'ALÉA, avec le drapeau dessus.
        ImGui.TableNextColumn();
        var at = ImGui.GetCursorScreenPos();
        var room = ImGui.GetContentRegionAvail().X;
        if (ImGui.Selectable($"##fate{fate.FateId}", false, ImGuiSelectableFlags.SpanAllColumns, new Vector2(0, size.Y)))
            Plugin.GameGui.OpenMapWithMapLink(new MapLinkPayload(Plugin.ClientState.TerritoryType, Plugin.ClientState.MapId,
                (int)(fate.Position.X * 1000), (int)(fate.Position.Z * 1000)));
        FateWrite(at + new Vector2(0, down), Shorten(fate.Name.TextValue, room), color);

        Cell($"Niv. {fate.Level}", Ui.Muted);
        Cell($"{fate.Progress} %", color);
        // Pas encore lancé (un PNJ attend qu'on lui parle) : le jeu n'a pas de compte à rebours fiable à donner.
        var left = Math.Max(0, fate.TimeRemaining);
        Cell(waiting ? "À lancer" : $"{left / 60}:{left % 60:00}", color);
        Cell(fate.HasBonus ? "Bonus" : "-", fate.HasBonus ? color : Ui.Muted);

        void Cell(string text, Vector4 tint)
        {
            ImGui.TableNextColumn();
            ImGui.SetCursorPosY(ImGui.GetCursorPosY() + down);
            FateHere(text, tint);
        }
    }
}
