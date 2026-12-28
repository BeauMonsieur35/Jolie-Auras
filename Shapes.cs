using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Textures.TextureWraps;

namespace JolieAuras;

// Formes simples des jauges : un contour dans un carré de 0 à 1, tournant dans le sens des aiguilles d'une montre.
public static class Shapes
{
    // Enregistré par numéro : n'ajouter qu'à la fin.
    public static readonly string[] Names = { "Losange", "Rond", "Carré", "Triangle", "Hexagone", "Goutte", "Étoile", "Cœur" };

    // Point d'où tout le contour est visible : le remplissage part de là.
    private static readonly Vector2 Middle = new(0.5f, 0.55f);
    private static readonly Vector2[][] Outlines = { Diamond(), Round(), Square(), Triangle(), Hexagon(), Drop(), Star(), Heart() };

    private static Vector2[] From24(params float[] xy)
    {
        var points = new Vector2[xy.Length / 2];
        for (var i = 0; i < points.Length; i++) points[i] = new Vector2(xy[i * 2], xy[i * 2 + 1]) / 24f;
        return points;
    }

    private static Vector2[] Diamond() => From24(12, 1, 23, 12, 12, 23, 1, 12);
    private static Vector2[] Square() => From24(2.5f, 2.5f, 21.5f, 2.5f, 21.5f, 21.5f, 2.5f, 21.5f);
    private static Vector2[] Triangle() => From24(12, 2, 23, 21.5f, 1, 21.5f);
    private static Vector2[] Hexagon() => From24(12, 1, 21.5f, 6.5f, 21.5f, 17.5f, 12, 23, 2.5f, 17.5f, 2.5f, 6.5f);
    private static Vector2[] Star() => From24(12, 1.5f, 15.1f, 8.4f, 22.6f, 9.2f, 17, 14.3f, 18.6f, 21.7f, 12, 17.9f, 5.4f, 21.7f, 7, 14.3f, 1.4f, 9.2f, 8.9f, 8.4f);
    private static Vector2[] Round() => Arc(new Vector2(12, 12), 10.5f, 0, 360, 48).Take(48).Select(p => p / 24f).ToArray();

    private static Vector2[] Drop()
    {
        var side = Curve(new(12, 1), new(15, 6.5f), new(19.8f, 10), new(19.8f, 15.2f), 12).ToList();
        var points = side.Concat(Arc(new Vector2(12, 15.2f), 7.8f, 0, 180, 24).Skip(1)).ToList();
        points.AddRange(side.Skip(1).SkipLast(1).Reverse().Select(p => p with { X = 24 - p.X }));
        return points.Select(p => p / 24f).ToArray();
    }

    private static Vector2[] Heart()
    {
        // Moitié droite, du creux du haut à la pointe du bas ; l'autre est son reflet.
        var right = Arc(new Vector2(17, 7.8f), 5.5f, 204.5f, 362.3f, 18).Concat(Curve(new(22.5f, 8), new(22.5f, 12), new(20, 15.5f), new(12, 21.8f), 12).Skip(1)).ToList();
        right[0] = right[0] with { X = 12 };
        return right.Concat(right.Skip(1).SkipLast(1).Reverse().Select(p => p with { X = 24 - p.X })).Select(p => p / 24f).ToArray();
    }

    private static IEnumerable<Vector2> Arc(Vector2 center, float radius, float from, float to, int steps) =>
        Enumerable.Range(0, steps + 1).Select(i => float.DegreesToRadians(from + (to - from) * i / steps)).Select(a => center + radius * new Vector2(MathF.Cos(a), MathF.Sin(a)));

    private static IEnumerable<Vector2> Curve(Vector2 a, Vector2 b, Vector2 c, Vector2 d, int steps) =>
        Enumerable.Range(0, steps + 1).Select(i => i / (float)steps).Select(t => (1 - t) * (1 - t) * (1 - t) * a + 3 * (1 - t) * (1 - t) * t * b + 3 * (1 - t) * t * t * c + t * t * t * d);

    private static Vector2[] Outline(int shape) => Outlines[Math.Clamp(shape, 0, Outlines.Length - 1)];

    // Remplit la forme ; la couleur dépend de la place à l'horizontale (dégradé). Les bords sont adoucis sur un pixel.
    public static void Fill(ImDrawListPtr draw, int shape, Vector2 min, float side, Func<float, Vector4> color, IDalamudTextureWrap? texture = null)
    {
        var outline = Outline(shape);
        var n = outline.Length;
        if (texture != null) draw.PushTextureID(texture.Handle);
        var white = ImGui.GetFontTexUvWhitePixel();
        draw.PrimReserve(n * 9, n * 2 + 1);
        var first = draw.VtxCurrentIdx;

        void Point(Vector2 at, float alpha)
        {
            var tint = color(at.X);
            draw.PrimWriteVtx(at, texture != null ? Vector2.Clamp((at - min) / side, Vector2.Zero, Vector2.One) : white, ImGui.GetColorU32(tint with { W = tint.W * alpha }));
        }

        for (var i = 0; i < n; i++)
        {
            var at = outline[i];
            var into = Vector2.Normalize(at - outline[(i + n - 1) % n]);
            var away = Vector2.Normalize(outline[(i + 1) % n] - at);
            var normal = new Vector2(into.Y + away.Y, -into.X - away.X);
            // Pointe : le bord adouci s'allonge un peu, jamais plus du double.
            normal /= MathF.Max(0.5f, normal.LengthSquared() / 2);
            Point(min + at * side - normal * 0.5f, 1);
            Point(min + at * side + normal * 0.5f, 0);
        }

        Point(min + Middle * side, 1);
        for (var i = 0; i < n; i++)
        {
            var (a, b) = (i * 2, (i + 1) % n * 2);
            foreach (var index in new[] { n * 2, a, b, a, a + 1, b + 1, a, b + 1, b }) draw.PrimWriteIdx((ushort)(first + index));
        }

        if (texture != null) draw.PopTextureID();
    }

    public static void Edge(ImDrawListPtr draw, int shape, Vector2 min, float side, Vector4 color, float width)
    {
        var points = Outline(shape).Select(p => min + p * side).ToArray();
        draw.AddPolyline(ref points[0], points.Length, ImGui.GetColorU32(color), ImDrawFlags.Closed, width);
    }
}

// Réglages propres à un affichage (barre ou formes) : place, échelle, textes. L'affichage caché garde les siens.
public sealed record BarPlace
{
    public Vector2 Position { get; set; }
    public int Scale { get; set; }
    public Guid? FollowGroup { get; set; }
    public bool FollowAbove { get; set; }
    public int FollowGap { get; set; }
    public Guid? FollowBar { get; set; }
    public int BarSide { get; set; }
    public Vector2 FollowOffset { get; set; }
    public bool ShowName { get; set; }
    public bool ShowTime { get; set; }
    public int TextSize { get; set; }
    public int NameAlign { get; set; }
    public int NameX { get; set; }
    public int NameY { get; set; }
    public int TimeAlign { get; set; }
    public int TimeX { get; set; }
    public int TimeY { get; set; }

    public static BarPlace Of(TrackerBar b) => new()
    {
        Position = b.Position, Scale = b.Scale, FollowGroup = b.FollowGroup, FollowAbove = b.FollowAbove, FollowGap = b.FollowGap, FollowBar = b.FollowBar, BarSide = b.BarSide, FollowOffset = b.FollowOffset,
        ShowName = b.ShowName, ShowTime = b.ShowTime, TextSize = b.TextSize, NameAlign = b.NameAlign, NameX = b.NameX, NameY = b.NameY, TimeAlign = b.TimeAlign, TimeX = b.TimeX, TimeY = b.TimeY,
    };

    public void Apply(TrackerBar b)
    {
        (b.Position, b.Scale, b.FollowGroup, b.FollowAbove, b.FollowGap, b.FollowBar, b.BarSide, b.FollowOffset) = (Position, Scale, FollowGroup, FollowAbove, FollowGap, FollowBar, BarSide, FollowOffset);
        (b.ShowName, b.ShowTime, b.TextSize, b.NameAlign, b.NameX, b.NameY, b.TimeAlign, b.TimeX, b.TimeY) = (ShowName, ShowTime, TextSize, NameAlign, NameX, NameY, TimeAlign, TimeX, TimeY);
    }
}
