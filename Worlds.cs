using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility;

namespace JolieAuras;

// Les cadres des thèmes « voyage ». Toutes leurs fenêtres sont découpées dans une seule image, conte1 à conte7, dessinée à deux pixels par point :
// le grand cadre (132 points, 34 autour), le petit (64, 12 autour), le motif du sommet, puis trois cases d'icône. Ce fichier est commun aux trois plugins.
internal static partial class Theme
{
    public static int World { get; private set; }
    public static Realm Place => Realm.All[Math.Max(0, World - 1)];
    private static readonly Vector2 Atlas = new(960, 540);

    private static uint Paint(Vector4 color, float alpha) => ImGui.GetColorU32(color with { W = color.W * alpha });

    // Le cadre entier, vers l'intérieur à partir de a et b. clear : faux là où il ne faut rien dessiner.
    public static void Walls(ImDrawListPtr draw, Vector2 a, Vector2 b, float scale, float alpha, bool grand = true, Func<Vector2, bool>? clear = null)
    {
        if (Picture("conte" + World) is not { } image) return;
        var size = b - a;
        var least = MathF.Min(size.X, size.Y);
        var big = grand && size.X > 280 * scale && size.Y > 200 * scale;
        var (start, pad, inner, full) = big ? (0f, 34f, 46f, 200f) : (210f, 12f, 24f, 88f);
        var k = MathF.Min(scale, least / (inner * 2));
        if (k < 0.3f * scale) return;
        var tint = ImGui.GetColorU32(new Vector4(1, 1, 1, alpha));
        const float deep = 12; // un bord n'a rien au-delà
        float R(float v) => MathF.Round(v);
        void Draw(float x, float y, float x2, float y2, float u, float v, float u2, float v2)
        {
            if (clear != null && !clear(new(Math.Clamp((x + x2) / 2, a.X, b.X), Math.Clamp((y + y2) / 2, a.Y, b.Y)))) return;
            draw.AddImage(image, new(x, y), new(x2, y2), new Vector2((start + u) * 2, v * 2) / Atlas, new Vector2((start + u2) * 2, v2 * 2) / Atlas, tint);
        }

        var (x0, x1, x2, x3) = (R(a.X - pad * k), R(a.X + inner * k), R(b.X - inner * k), R(b.X + pad * k));
        var (y0, y1, y2, y3) = (R(a.Y - pad * k), R(a.Y + inner * k), R(b.Y - inner * k), R(b.Y + pad * k));
        var (near, far) = (pad + inner, full - pad - inner);
        Draw(x0, y0, x1, y1, 0, 0, near, near);
        Draw(x2, y0, x3, y1, far, 0, full, near);
        Draw(x0, y2, x1, y3, 0, far, near, full);
        Draw(x2, y2, x3, y3, far, far, full, full);
        // Les bords se répètent par morceaux entiers, pour que leurs motifs se suivent.
        var (wide, tall) = (Math.Max(1, (int)R((x2 - x1) / ((far - near) * k))), Math.Max(1, (int)R((y2 - y1) / ((far - near) * k))));
        var (up, down) = (R(a.Y + deep * k), R(b.Y - deep * k));
        if (x2 > x1) for (var i = 0; i < wide; i++)
        {
            var (from, to) = (R(x1 + (x2 - x1) * i / wide), R(x1 + (x2 - x1) * (i + 1) / wide));
            Draw(from, y0, to, up, near, 0, far, pad + deep);
            Draw(from, down, to, y3, near, full - pad - deep, far, full);
        }

        var (left, right) = (R(a.X + deep * k), R(b.X - deep * k));
        if (y2 > y1) for (var i = 0; i < tall; i++)
        {
            var (from, to) = (R(y1 + (y2 - y1) * i / tall), R(y1 + (y2 - y1) * (i + 1) / tall));
            Draw(x0, from, left, to, 0, near, pad + deep, far);
            Draw(right, from, x3, to, full - pad - deep, near, full, far);
        }

        // Le motif du sommet, au milieu des grandes fenêtres.
        if (!big || size.X < 320 * scale) return;
        var top = new Vector2(R((a.X + b.X) / 2), R(a.Y));
        if (clear != null && !clear(top)) return;
        draw.AddImage(image, top - new Vector2(80, 58) * k, top + new Vector2(90, 22) * k, new Vector2(620, 0) / Atlas, new Vector2(960, 160) / Atlas, tint);
    }

    // Le décor, sous le texte des fenêtres : toujours pâle.
    private static void Scenery(ImDrawListPtr draw, Vector2 min, Vector2 max, float scale, float alpha)
    {
        var (size, at) = (max - min, Place);
        draw.AddRectFilledMultiColor(min, max, Paint(at.Lift, 0.75f * alpha), Paint(at.Lift, 0.45f * alpha), Paint(at.Lift, 0), Paint(at.Lift, 0));
        if (size.X < 280 * scale || size.Y < 200 * scale) return;
        switch (World)
        {
            case Realm.Spires:
                // Des écailles de dragon, dans l'angle du bas.
                for (var row = 0; row < 6; row++)
                    for (var column = 0; column < 9 - row; column++)
                    {
                        var spot = max - new Vector2((column + (row % 2) * 0.5f) * 26, row * 15 - 4) * scale;
                        draw.PathArcTo(spot, 14 * scale, MathF.PI, MathF.Tau, 8);
                        draw.PathStroke(Paint(at.Accent, 0.13f * (1 - (row + column) / 10f) * alpha), ImDrawFlags.None, MathF.Max(1, scale));
                    }

                break;

            case Realm.Banner:
                // Deux rangs de vagues.
                for (var row = 0; row < 2; row++)
                    for (var x = min.X - row * 14 * scale; x < max.X + 14 * scale; x += 28 * scale)
                        for (var ring = 0; ring < 2; ring++)
                        {
                            draw.PathArcTo(new(x, max.Y - row * 9 * scale), (14 - ring * 6) * scale, MathF.PI, MathF.Tau, 8);
                            draw.PathStroke(Paint(at.Band, (0.42f - row * 0.16f) * alpha), ImDrawFlags.None, MathF.Max(1, 1.3f * scale));
                        }

                break;

            case Realm.Eclipse:
                // Du verre fendu : quelques droites qui partent toutes du même angle.
                Cracks(new(max.X, min.Y), new(-1, 1));
                Cracks(new(min.X, max.Y), new(1, -1));

                void Cracks(Vector2 corner, Vector2 way)
                {
                    Vector2 P(float x, float y) => corner + new Vector2(x, y) * way * scale;
                    var (strong, pale, pen) = (Paint(at.Line, 0.42f * alpha), Paint(at.Line, 0.22f * alpha), MathF.Max(1, scale));
                    var (one, two, three) = (P(44, 30), P(78, 62), P(30, 74));
                    draw.AddLine(P(0, 0), one, strong, pen);
                    draw.AddLine(one, two, strong, pen);
                    draw.AddLine(one, P(104, 34), pale, pen);
                    draw.AddLine(two, P(92, 104), pale, pen);
                    draw.AddLine(P(0, 0), three, strong, pen);
                    draw.AddLine(three, P(38, 116), pale, pen);
                    draw.AddLine(one, three, pale, pen);
                }

                break;

            case Realm.Stars:
                // Des étoiles fixes, et deux constellations.
                for (var i = 0; i < (int)Math.Min(160, size.X * size.Y / (5200 * scale * scale)); i++)
                {
                    var mix = (uint)((i + 1) * 73856093);
                    mix = (mix ^ mix >> 13) * 1274126177;
                    draw.AddCircleFilled(min + size * new Vector2((mix & 1023) / 1023f, (mix >> 10 & 1023) / 1023f), (0.5f + (mix >> 20 & 7) / 9f) * scale, Paint(Vector4.One, (0.12f + (mix >> 24 & 15) / 60f) * alpha), 6);
                }

                Sky(new(max.X - 150 * scale, min.Y + 70 * scale), new(0, 22), new(40, 0), new(74, 16), new(112, 4));
                Sky(new(min.X + 26 * scale, max.Y - 76 * scale), new(0, 0), new(26, 28), new(64, 22), new(92, 46));

                void Sky(Vector2 from, params Vector2[] stars)
                {
                    for (var i = 0; i < stars.Length; i++)
                    {
                        if (i > 0) draw.AddLine(from + stars[i - 1] * scale, from + stars[i] * scale, Paint(at.Second, 0.26f * alpha), MathF.Max(1, 0.8f * scale));
                        Twinkle(draw, from + stars[i] * scale, (i % 2 == 0 ? 4.5f : 3.2f) * scale, Paint(at.Line, 0.6f * alpha));
                    }
                }

                break;

            case Realm.Steps:
                // Une frise en escalier, en bas.
                for (var x = min.X; x < max.X; x += 30 * scale)
                    for (var step = 0; step < 3; step++)
                        draw.AddRectFilled(new(x + step * 5 * scale, max.Y - (step + 1) * 5 * scale), new(MathF.Min(max.X, x + (25 - step * 5) * scale), max.Y - step * 5 * scale), Paint(at.Band, 0.3f * alpha));
                break;

            case Realm.Oil:
                // La lueur du réservoir, sur la gauche.
                draw.AddRectFilledMultiColor(min, new(min.X + MathF.Min(90 * scale, size.X / 3), max.Y), Paint(at.Second, 0.1f * alpha), Paint(at.Second, 0), Paint(at.Second, 0), Paint(at.Second, 0.14f * alpha));
                break;
        }
    }

    // Une étoile à quatre branches.
    private static void Twinkle(ImDrawListPtr draw, Vector2 at, float size, uint color)
    {
        var thin = size * 0.24f;
        draw.AddQuadFilled(at - new Vector2(0, size), at + new Vector2(thin, 0), at + new Vector2(0, size), at - new Vector2(thin, 0), color);
        draw.AddQuadFilled(at - new Vector2(size, 0), at - new Vector2(0, thin), at + new Vector2(size, 0), at + new Vector2(0, thin), color);
    }

    // Ligne choisie : un dégradé, le motif des barres en filigrane, deux filets, et un bout à la forme du thème.
    private static void Choose(ImDrawListPtr draw, Vector2 at, Vector2 size)
    {
        var (scale, place, max) = (ImGuiHelpers.GlobalScale, Place, at + size);
        var (from, to) = (ImGui.GetColorU32(place.Pick), ImGui.GetColorU32(place.PickEnd));
        draw.AddRectFilledMultiColor(at, max, from, to, to, from);
        var wide = size.Y * 8;
        if (size.X > 90 * scale && World != Realm.Eclipse && Picture("texture" + (13 + World)) is { } pattern)
            for (var x = at.X; x < max.X; x += wide)
            {
                var end = MathF.Min(max.X, x + wide);
                draw.AddImage(pattern, new(x, at.Y), new(end, max.Y), Vector2.Zero, new((end - x) / wide, 1), Paint(place.Pick, 0.34f));
            }

        var thin = MathF.Max(1, MathF.Round(scale));
        var (line, none) = (Paint(place.Line, 0.9f), Paint(place.Line, 0.12f));
        draw.AddRectFilledMultiColor(at, new(max.X, at.Y + thin), line, none, none, line);
        draw.AddRectFilledMultiColor(new(at.X, max.Y - thin), max, line, none, none, line);
        draw.AddRectFilled(at, new(at.X + MathF.Round(3 * scale), max.Y), line);
        if (size.X < 90 * scale) return;
        var gem = new Vector2(max.X - 12 * scale, (at.Y + max.Y) / 2);
        if (World is Realm.Stars or Realm.Spires) Twinkle(draw, gem, 6 * scale, Paint(place.Line, 0.9f));
        else Lozenge(draw, gem, 3.6f * scale, Paint(World == Realm.Steps ? place.Second : place.Line, 0.9f), World == Realm.Steps);
    }

    private static void Lozenge(ImDrawListPtr draw, Vector2 at, float size, uint color, bool square = false)
    {
        if (square) draw.AddRectFilled(at - new Vector2(size * 0.8f), at + new Vector2(size * 0.8f), color);
        else draw.AddQuadFilled(at - new Vector2(0, size), at + new Vector2(size, 0), at + new Vector2(0, size), at - new Vector2(size, 0), color);
    }

    // Le filet sous un titre : une bande tissée, ou deux traits autour d'un motif.
    public static void Thread(ImDrawListPtr draw, Vector2 at, float half, float scale, float alpha)
    {
        var place = Place;
        if (World == Realm.Steps && Picture("tisse") is { } woven)
        {
            var (high, tint) = (MathF.Round(6 * scale), ImGui.GetColorU32(new Vector4(1, 1, 1, alpha)));
            var (from, run) = (at - new Vector2(half, high / 2), high * 160 / 21);
            draw.AddRectFilled(from - new Vector2(1), from + new Vector2(half * 2, high) + new Vector2(1), Paint(place.Dark, alpha));
            for (var x = 0f; x < half * 2; x += run)
            {
                var wide = MathF.Min(run, half * 2 - x);
                draw.AddImage(woven, from + new Vector2(x, 0), from + new Vector2(x + wide, high), Vector2.Zero, new(wide / run, 1), tint);
            }

            return;
        }

        var (none, full, thin) = (Paint(place.Accent, 0), Paint(place.Accent, 0.85f * alpha), MathF.Max(1, 1.2f * scale) / 2);
        draw.AddRectFilledMultiColor(at - new Vector2(half, thin), at + new Vector2(-14 * scale, thin), none, full, full, none);
        draw.AddRectFilledMultiColor(at + new Vector2(14 * scale, -thin), at + new Vector2(half, thin), full, none, none, full);
        var color = Paint(World is Realm.Crystal or Realm.Oil ? place.Second : place.Line, alpha);
        if (World is Realm.Stars or Realm.Spires) Twinkle(draw, at, 7 * scale, color);
        else Lozenge(draw, at, 5 * scale, color);
    }
}
