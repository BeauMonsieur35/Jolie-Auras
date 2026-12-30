using System.Numerics;
using Dalamud.Bindings.ImGui;

namespace JolieAuras;

// Dessin de la barre de boss, sans ses textes : un par style.
public sealed partial class Overlay
{
    private const float CrownTop = 28; // du haut de la barre au sommet de la couronne

    // Les ornements sont dessinés pour une barre de 16 pixels, et suivent sa hauteur.
    private static float BossPart(BossLifeConfig c, float height) => height / 16 * Math.Clamp(c.TipSize, 30, 300) / 100f;

    private static void BossSkin(ImDrawListPtr draw, BossLifeConfig c, Vector2 min, Vector2 max, float life, float trail, float scale)
    {
        var part = BossPart(c, max.Y - min.Y);
        if (c.Style == BossStyle.Thread)
        {
            // Beaucoup plus fine, au milieu de sa place : les textes ne bougent pas.
            var half = MathF.Max(1, MathF.Round((max.Y - min.Y) * 0.2f));
            var center = MathF.Round((min.Y + max.Y) / 2);
            (min.Y, max.Y) = (center - half, center + half);
        }

        draw.AddRectFilled(min, max, ImGui.GetColorU32(c.BackColor));
        if (c.ShowTrail && trail > life) BossFill(c.Texture, c.Relief, min, max, trail, c.TrailColor);
        BossFill(c.Texture, c.Relief, min, max, life, c.Color);
        Bordered(c.Border, c.BorderWidth, c.BorderColor, ref min, ref max, scale);
        Vector2 left = new(min.X, (min.Y + max.Y) / 2), right = new(max.X, left.Y);
        switch (c.Style)
        {
            case BossStyle.Crown:
                if (c.Frame) CrownFrame(draw, min, max, c.FrameColor, scale);
                if (!c.Tips) return;
                CrownTip(draw, left, -1, part, c, scale);
                CrownTip(draw, right, 1, part, c, scale);
                Crown(draw, new Vector2(MathF.Round((min.X + max.X) / 2), min.Y), part, c, scale);
                return;
            case BossStyle.Thread:
                if (c.Frame) ThreadLines(draw, min, max, c.FrameColor, scale);
                if (!c.Tips) return;
                ThreadTip(draw, left, -1, part, c.FrameColor);
                ThreadTip(draw, right, 1, part, c.FrameColor);
                return;
            default:
                if (c.Frame) BossFrame(min, max, c.FrameColor, scale);
                if (!c.Tips) return;
                BossTip(draw, left, -1, part, c, scale);
                BossTip(draw, right, 1, part, c, scale);
                return;
        }
    }

    // Bordure autour de la barre, pas dessus : même très fine, elle garde sa hauteur. Les ornements s'écartent d'autant.
    private static void Bordered(bool on, int width, Vector4 color, ref Vector2 min, ref Vector2 max, float scale)
    {
        if (!on || width <= 0) return;
        var wide = new Vector2(MathF.Max(1, MathF.Round(width * scale)));
        (min, max) = (min - wide, max + wide);
        PlateBorder(min, max, wide.X, color);
    }

    // La couronne prend la place du nom : il monte au-dessus d'elle.
    private static float CrownLift(BossLifeConfig c, float height, float scale) =>
        c is { Style: BossStyle.Crown, Tips: true, NameAlign: Align.Center } && c.Name.Y < 0 ? MathF.Max(0, Snap(CrownTop * BossPart(c, height) - 6 * scale)) : 0;

    // Les deux cadres dorés ne doivent pas se toucher : l'incantation descend un peu.
    private static float CrownDrop(BossLifeConfig c, float scale) => c is { Style: BossStyle.Crown, ShowCast: true } && c.CastY >= 0 ? Snap(4 * scale) : 0;

    // L'incantation, dans le même style que la vie. min et max : la place des textes.
    private static void CastSkin(ImDrawListPtr draw, BossLifeConfig c, Vector2 min, Vector2 max, float part, Vector4 color, float scale)
    {
        var tall = max.Y - min.Y;
        if (c.Style == BossStyle.Thread)
        {
            // Très fine, sous ses textes.
            min.Y = max.Y + MathF.Max(1, MathF.Round(scale)) + (c.CastBorder ? MathF.Round(c.CastBorderWidth * scale) : 0);
            max.Y = min.Y + MathF.Max(2, MathF.Round(tall * 0.28f));
        }

        draw.AddRectFilled(min, max, ImGui.GetColorU32(c.BackColor));
        BossFill(c.CastTexture, c.Relief, min, max, part, color);
        Bordered(c.CastBorder, c.CastBorderWidth, c.CastBorderColor, ref min, ref max, scale);
        var tip = tall / 18 * Math.Clamp(c.TipSize, 30, 300) / 100f;
        Vector2 left = new(min.X, (min.Y + max.Y) / 2), right = new(max.X, left.Y);
        switch (c.Style)
        {
            case BossStyle.Crown:
                if (c.Frame) CrownFrame(draw, min, max, c.FrameColor, scale);
                if (!c.Tips) return;
                CrownTip(draw, left, -1, tip * 0.86f, c, scale);
                CrownTip(draw, right, 1, tip * 0.86f, c, scale);
                return;
            case BossStyle.Thread:
                if (c.Frame) ThreadLines(draw, min, max, c.FrameColor, scale);
                if (!c.Tips) return;
                ThreadTip(draw, left, -1, tip * 0.7f, c.FrameColor);
                ThreadTip(draw, right, 1, tip * 0.7f, c.FrameColor);
                return;
            default:
                if (c.Frame) BossFrame(min, max, c.FrameColor with { W = c.FrameColor.W * 0.6f }, scale, false);
                return;
        }
    }

    // Du métal éclairé par le haut : height va de 0 (en haut) à 1 (en bas).
    private static uint Metal(Vector4 color, float height)
    {
        var tone = height < 0.5f
            ? Vector4.Lerp(Vector4.Lerp(color, new Vector4(1, 0.93f, 0.7f, 1), 0.6f), color, height * 2)
            : Vector4.Lerp(color, new Vector4(color.X * 0.52f, color.Y * 0.45f, color.Z * 0.35f, 1), height * 2 - 1);
        return ImGui.GetColorU32(tone with { W = color.W });
    }

    private static uint Ink(Vector4 color) => ImGui.GetColorU32(new Vector4(0.16f, 0.1f, 0.03f, color.W));

    // Triangles unis, puis couleur selon la hauteur. Sans lissage : deux triangles voisins laisseraient un trait clair ; le contour lisse le bord.
    private static unsafe void MetalFill(ImDrawListPtr draw, Vector4 color, float top, float low, params (Vector2 A, Vector2 B, Vector2 C)[] parts)
    {
        var flags = draw.Flags;
        draw.Flags = flags & ~ImDrawListFlags.AntiAliasedFill;
        foreach (var (a, b, c) in parts)
        {
            var white = draw.VtxBuffer.Size;
            draw.AddTriangleFilled(a, b, c, 0xFFFFFFFF);
            for (var i = white; i < draw.VtxBuffer.Size; i++)
            {
                var point = draw.VtxBuffer.Data + i;
                point->Col = Metal(color, Math.Clamp((point->Pos.Y - top) / MathF.Max(1, low - top), 0, 1));
            }
        }

        draw.Flags = flags;
    }

    private static void Outline(ImDrawListPtr draw, IReadOnlyList<Vector2> points, uint color, float thick)
    {
        foreach (var point in points) draw.PathLineTo(point);
        draw.PathStroke(color, ImDrawFlags.Closed, thick);
    }

    private static void CrownFrame(ImDrawListPtr draw, Vector2 min, Vector2 max, Vector4 color, float scale)
    {
        var one = MathF.Max(1, MathF.Round(scale));
        var dark = new Vector4(0.1f, 0.06f, 0.02f, color.W);
        PlateBorder(min, max, one, dark);
        PlateBorder(min - new Vector2(4 * one), max + new Vector2(4 * one), one, dark);
        Vector2 from = min - new Vector2(3 * one), to = max + new Vector2(3 * one);
        uint high = Metal(color, 0), mid = Metal(color, 0.5f), low = Metal(color, 1);
        draw.AddRectFilled(from, new Vector2(to.X, min.Y), high);
        draw.AddRectFilled(new Vector2(from.X, max.Y), to, low);
        var half = MathF.Round((min.Y + max.Y) / 2);
        foreach (var x in new[] { from.X, max.X })
        {
            draw.AddRectFilledMultiColor(new Vector2(x, min.Y), new Vector2(x + 3 * one, half), high, high, mid, mid);
            draw.AddRectFilledMultiColor(new Vector2(x, half), new Vector2(x + 3 * one, max.Y), mid, mid, low, low);
        }
    }

    private static void Gem(ImDrawListPtr draw, Vector2 at, float radius, BossLifeConfig c, float edge)
    {
        draw.AddCircleFilled(at, radius + edge, Metal(c.FrameColor, 0));
        draw.AddCircleFilled(at, radius, ImGui.GetColorU32(c.GemColor));
        draw.AddCircleFilled(at - new Vector2(radius * 0.3f), radius * 0.3f, ImGui.GetColorU32(Vector4.Lerp(c.GemColor, Vector4.One, 0.55f) with { W = c.GemColor.W }));
    }

    // Bout de la barre : une pointe avec sa pierre, puis un croissant.
    private static void CrownTip(ImDrawListPtr draw, Vector2 at, int side, float part, BossLifeConfig c, float scale)
    {
        Vector2 P(float away, float down) => at + new Vector2(side * away, down) * part;
        var ink = Ink(c.FrameColor);
        var thick = MathF.Max(1, 1.2f * scale);

        // Deux cornes autour d'un creux ; bord extérieur et bord intérieur avancent ensemble.
        Vector2 Curve(Vector2 from, Vector2 pull, Vector2 to, float t)
        {
            var on = from * (1 - t) * (1 - t) + pull * 2 * t * (1 - t) + to * t * t;
            return P(on.X, on.Y);
        }

        const int steps = 10;
        var moon = new List<Vector2>();
        var fill = new List<(Vector2, Vector2, Vector2)>();
        foreach (var way in new[] { -1, 1 })
        {
            var outer = Enumerable.Range(0, steps + 1).Select(i => Curve(new(29, 0), new(43, 14 * way), new(52, 4 * way), i / (float)steps)).ToArray();
            var inner = Enumerable.Range(0, steps + 1).Select(i => Curve(new(29, 0), new(41, -1 * way), new(52, 4 * way), i / (float)steps)).ToArray();
            for (var i = 0; i < steps; i++)
            {
                fill.Add((outer[i], outer[i + 1], inner[i]));
                fill.Add((inner[i], outer[i + 1], inner[i + 1]));
            }

            // Le contour ne suit pas l'intérieur avant le creux : les deux cornes s'y touchent.
            var open = inner.Where(p => MathF.Abs(p.X - at.X) >= 30 * part && (p.Y - at.Y) * way >= 0);
            moon.AddRange(way < 0 ? outer.Concat(open.Reverse().Skip(1)) : open.Concat(outer.Reverse()));
        }

        MetalFill(draw, c.FrameColor, P(0, -9).Y, P(0, 9).Y, fill.ToArray());
        Outline(draw, moon, ink, thick);

        Vector2[] tip = [P(1, -16), P(16, -8.5f), P(30, 0), P(16, 8.5f), P(1, 16)];
        MetalFill(draw, c.FrameColor, tip[0].Y, tip[4].Y, (tip[0], tip[1], P(1, 0)), (tip[1], tip[2], P(1, 0)), (tip[2], tip[3], P(1, 0)), (tip[3], tip[4], P(1, 0)));
        Outline(draw, tip, ink, thick);
        Gem(draw, P(11.5f, 0), 4.4f * part, c, thick);
    }

    private static void Crown(ImDrawListPtr draw, Vector2 at, float part, BossLifeConfig c, float scale)
    {
        Vector2 P(float x, float y) => at + new Vector2(x, y) * part;
        var ink = Ink(c.FrameColor);
        var thick = MathF.Max(1, 1.2f * scale);
        Vector2[] edge = [P(-22, 0), P(-29, -18), P(-12, -9), P(0, -24), P(12, -9), P(29, -18), P(22, 0)];
        MetalFill(draw, c.FrameColor, edge[3].Y, at.Y, (edge[0], edge[1], edge[2]), (edge[2], edge[3], edge[4]), (edge[4], edge[5], edge[6]), (edge[0], edge[2], edge[4]), (edge[0], edge[4], edge[6]));
        Outline(draw, edge, ink, thick);
        foreach (var top in new[] { P(-29, -19), P(0, -25), P(29, -19) })
        {
            draw.AddCircleFilled(top, 2.7f * part + thick * 0.7f, ink);
            draw.AddCircleFilled(top, 2.7f * part, Metal(c.FrameColor, 0));
        }

        Gem(draw, P(0, -7.5f), 3.4f * part, c, thick * 0.8f);
    }

    // Deux filets qui s'effacent aux bouts, au-dessus et au-dessous de la barre.
    private static void ThreadLines(ImDrawListPtr draw, Vector2 min, Vector2 max, Vector4 color, float scale)
    {
        var one = MathF.Max(1, MathF.Round(scale));
        var wide = MathF.Round(40 * scale);
        var fade = MathF.Min((max.X - min.X) / 3, 90 * scale);
        uint full = ImGui.GetColorU32(color), none = ImGui.GetColorU32(color with { W = 0 }), shade = ImGui.GetColorU32(new Vector4(0, 0, 0, color.W * 0.55f)), clear = ImGui.GetColorU32(Vector4.Zero);
        foreach (var y in new[] { min.Y - 3 * one, max.Y + 2 * one })
        {
            Line(y + one, shade, clear);
            Line(y, full, none);
        }

        void Line(float y, uint on, uint off)
        {
            float a = min.X - wide, b = max.X + wide;
            draw.AddRectFilledMultiColor(new Vector2(a, y), new Vector2(a + fade, y + one), off, on, on, off);
            draw.AddRectFilled(new Vector2(a + fade, y), new Vector2(b - fade, y + one), on);
            draw.AddRectFilledMultiColor(new Vector2(b - fade, y), new Vector2(b, y + one), on, off, off, on);
        }
    }

    // Deux losanges au bout de la barre, le plus petit dehors.
    private static void ThreadTip(ImDrawListPtr draw, Vector2 at, int side, float part, Vector4 color)
    {
        void Diamond(float away, float half)
        {
            var center = at + new Vector2(side * away * part, 0);
            void Fill(float r, uint tint) => draw.AddQuadFilled(center - new Vector2(r, 0), center - new Vector2(0, r * 1.15f), center + new Vector2(r, 0), center + new Vector2(0, r * 1.15f), tint);
            Fill(half * part + 1.5f, ImGui.GetColorU32(new Vector4(0, 0, 0, color.W * 0.7f)));
            Fill(half * part, ImGui.GetColorU32(color));
        }

        Diamond(11, 6.5f);
        Diamond(24, 3.6f);
    }
}
