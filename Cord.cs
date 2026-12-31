using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility;

namespace JolieAuras;

// Cordelette du point de fixation : on la tire depuis le carré, et on la lâche sur un élément pour l'y attacher.
public sealed partial class Overlay
{
    private bool cordPulled;
    private (string Id, double At) cordTied = (string.Empty, -10); // dernier élément lié : il s'allume un instant

    // Le carré lui-même. L'étiquette au-dessus, elle, déplace le point (DrawAnchor).
    private void AnchorCord(Vector2 at, Vector2 size)
    {
        var scale = ImGuiHelpers.GlobalScale;
        var over = ImGui.GetForegroundDrawList();
        var middle = at + size / 2;
        var mouse = ImGui.GetMousePos();

        ImGuiHelpers.ForceNextWindowMainViewport();
        ImGui.SetNextWindowPos(at, ImGuiCond.Always);
        ImGui.SetNextWindowSize(size, ImGuiCond.Always);
        ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, Vector2.Zero);
        ImGui.PushStyleVar(ImGuiStyleVar.WindowMinSize, Vector2.One);
        if (ImGui.Begin("##joliecorde", ImGuiWindowFlags.NoDecoration | ImGuiWindowFlags.NoBackground | ImGuiWindowFlags.NoMove | ImGuiWindowFlags.NoSavedSettings | ImGuiWindowFlags.NoFocusOnAppearing | ImGuiWindowFlags.NoNav))
        {
            ImGui.InvisibleButton("##corde", size);
            var (hot, held) = (ImGui.IsItemHovered(), ImGui.IsItemActive());
            if (held && ImGui.IsMouseDragging(ImGuiMouseButton.Left)) cordPulled = true;

            // Ce qui est déjà attaché : une fine cordelette vers chacun.
            if (hot || held) ShowTied(over, middle, scale);

            if (held && cordPulled)
            {
                ImGui.SetMouseCursor(ImGuiMouseCursor.Hand);
                var found = UnderCord(mouse);
                var end = mouse;
                if (found is { } aim)
                {
                    PlateBorder(aim.Min, aim.Max, 3, aim.Tint, over);
                    Tag(over, new Vector2((aim.Min.X + aim.Max.X) / 2, aim.Min.Y - 8 * scale), aim.Words, scale);
                }

                Rope(over, middle, end, found?.Tint ?? Ui.Gold, 1, scale);
            }
            else if (hot && !held)
            {
                ImGui.SetMouseCursor(ImGuiMouseCursor.Hand);
                ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, new Vector2(8, 6) * scale);
                ImGui.SetTooltip("Tire la cordelette jusqu'à un élément pour le lier.\nTire l'étiquette pour déplacer le point.\nClic droit : réglages");
                ImGui.PopStyleVar();
            }

            if (ImGui.IsItemClicked(ImGuiMouseButton.Right)) plugin.Settings.Show(JobIcons);
            if (ImGui.IsItemDeactivated())
            {
                if (cordPulled && UnderCord(mouse) is { Id: { } id } dropped)
                {
                    Attach(id, dropped.Untie ? null : JobIcons);
                    if (!dropped.Untie) cordTied = (id, ImGui.GetTime());
                    plugin.Save();
                }

                cordPulled = false;
            }
        }

        ImGui.End();
        ImGui.PopStyleVar(2);

        // Lié : l'élément s'allume, puis s'éteint doucement.
        var since = (float)(ImGui.GetTime() - cordTied.At);
        if (since is < 0 or > 1.2f || PieceOf(cordTied.Id) is not { } tied) return;
        var (min, max) = Screen(tied);
        var fade = 1 - since / 1.2f;
        PlateBorder(min, max, 3, Ui.Green with { W = fade }, over);
        Rope(over, middle, (min + max) / 2, Ui.Green, fade, scale);
    }

    private static (Vector2 Min, Vector2 Max) Screen(Piece piece)
    {
        var min = ImGui.GetMainViewport().Pos + piece.Box.Pos;
        return (min, min + piece.Box.Size);
    }

    // L'élément sous la souris, le plus petit s'il y en a plusieurs, et ce qui arrivera si on lâche. Id nul : rien ne changera.
    private (string? Id, bool Untie, Vector2 Min, Vector2 Max, Vector4 Tint, string Words)? UnderCord(Vector2 mouse)
    {
        (string Id, string Name, Piece Piece, Vector2 Min, Vector2 Max)? best = null;
        var pieces = Pieces();
        foreach (var (id, name) in pieces)
        {
            if (id == JobIcons || PieceOf(id) is not { } piece) continue;
            var (min, max) = Screen(piece);
            if (mouse.X < min.X || mouse.X > max.X || mouse.Y < min.Y || mouse.Y > max.Y) continue;
            if (best is { } other && other.Piece.Box.Size.X * other.Piece.Box.Size.Y <= piece.Box.Size.X * piece.Box.Size.Y) continue;
            best = (id, name, piece, min, max);
        }

        if (best is not { } found) return null;
        var link = Config.Links?.GetValueOrDefault(found.Id);
        if (link?.To == JobIcons) return (found.Id, true, found.Min, found.Max, new Vector4(0.95f, 0.35f, 0.3f, 1), $"Détacher : {found.Name}");
        // Le point suit déjà ces icônes, ou l'élément ne se déplace pas avec le plugin.
        if (Follows(JobIcons, found.Id)) return (null, false, found.Min, found.Max, Ui.Muted, $"{found.Name} : déjà avec le point");
        if (link == null && found.Piece.Move == null) return (null, false, found.Min, found.Max, Ui.Muted, $"{found.Name} : ne peut pas être lié");
        var before = link == null ? string.Empty : $" (au lieu de {pieces.FirstOrDefault(p => p.Id == link.To).Name ?? "son ancien lien"})";
        return (found.Id, false, found.Min, found.Max, Ui.Green, $"Lier : {found.Name}{before}");
    }

    private void ShowTied(ImDrawListPtr draw, Vector2 from, float scale)
    {
        if (Config.Links == null) return;
        foreach (var (id, link) in Config.Links)
        {
            if (link.To != JobIcons || PieceOf(id) is not { } piece) continue;
            var (min, max) = Screen(piece);
            Rope(draw, from, (min + max) / 2, Ui.Gold, 0.45f, scale * 0.7f);
            PlateBorder(min, max, 1, Ui.Gold with { W = 0.6f }, draw);
        }
    }

    private static void Tag(ImDrawListPtr draw, Vector2 low, string words, float scale)
    {
        var size = ImGui.CalcTextSize(words);
        var pad = new Vector2(8, 4) * scale;
        var at = new Vector2(Snap(low.X - size.X / 2), Snap(low.Y - size.Y - pad.Y));
        draw.AddRectFilled(at - pad, at + size + pad, ImGui.GetColorU32(new Vector4(0.04f, 0.04f, 0.08f, 0.92f)), 4 * scale);
        draw.AddText(at, ImGui.GetColorU32(Ui.Cream), words);
    }

    // Une cordelette torsadée qui pend un peu : plus elle est tendue, moins elle pend.
    private static void Rope(ImDrawListPtr draw, Vector2 from, Vector2 to, Vector4 tint, float alpha, float scale)
    {
        var length = Vector2.Distance(from, to);
        if (length < 2) return;
        var sag = MathF.Min(70 * scale, length * 0.25f) * (1 - 0.6f * Math.Clamp(length / (900 * scale), 0, 1));
        var sway = MathF.Sin((float)ImGui.GetTime() * 2.4f) * 3 * scale;
        var pull = new Vector2(sway, sag * 1.33f);
        var (one, two) = (from + (to - from) * 0.33f + pull, from + (to - from) * 0.67f + pull);
        var dark = ImGui.GetColorU32(new Vector4(0.05f, 0.04f, 0.06f, 0.85f * alpha));
        var ink = ImGui.GetColorU32(tint with { W = alpha });
        var light = ImGui.GetColorU32(Vector4.Lerp(tint, Vector4.One, 0.55f) with { W = alpha });
        draw.AddBezierCubic(from, one, two, to, dark, 7 * scale);
        draw.AddBezierCubic(from, one, two, to, ink, 4 * scale);

        // Les torons, en travers.
        var turns = Math.Clamp((int)(length / (9 * scale)), 4, 260);
        for (var i = 1; i < turns; i++)
        {
            var t = (float)i / turns;
            var u = 1 - t;
            var at = u * u * u * from + 3 * u * u * t * one + 3 * u * t * t * two + t * t * t * to;
            var way = 3 * u * u * (one - from) + 6 * u * t * (two - one) + 3 * t * t * (to - two);
            if (way.LengthSquared() < 0.01f) continue;
            way = Vector2.Normalize(way);
            var across = new Vector2(-way.Y, way.X);
            draw.AddLine(at - (way * 1.8f + across * 1.7f) * scale, at + (way * 1.8f + across * 1.7f) * scale, light, 1.3f * scale);
        }

        draw.AddCircleFilled(from, 5 * scale, ink);
        draw.AddCircleFilled(to, 7 * scale, dark);
        draw.AddCircleFilled(to, 5 * scale, ink);
        draw.AddCircleFilled(to, 2 * scale, light);
    }
}
