using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Textures.TextureWraps;

namespace JolieAuras;

// Formes simples des jauges : un contour dans un carré de 0 à 1, tournant dans le sens des aiguilles d'une montre.
public static class Shapes
{
    // Enregistré par numéro : n'ajouter qu'à la fin.
    public static readonly string[] Names = { "Losange", "Rond", "Carré", "Triangle", "Hexagone", "Goutte", "Étoile", "Cœur" };

    // Choix « Symboles » : un dessin par case, pour les jauges qui en ont (GaugeDef.Symbols).
    public const int Symbols = 8;
    // Dessins proposés, par numéro : trois par case du Pictomancien.
    public static readonly int[][] Paintings = { new[] { 8, 11, 12 }, new[] { 9, 13, 14 }, new[] { 10, 15, 16 } };
    private static readonly string[] SymbolNames = { "Marteau penché", "Ailes", "Montagnes et soleil", "Marteau droit", "Marteau de guerre", "Mog", "Patte", "Tableau encadré", "Ciel étoilé" };

    public static string NameOf(int figure) => figure < Names.Length ? Names[figure] : SymbolNames[figure - Names.Length];

    // Un morceau de dessin : ses contours (le deuxième est un trou), et les triangles qui le remplissent.
    private sealed record Part(Vector2[][] Loops, int[] Triangles);

    // Point d'où tout le contour d'une forme simple est visible : le remplissage part de là.
    private static readonly Vector2 Middle = new(0.5f, 0.55f);
    private static readonly Part[][] Figures =
        new[] { Diamond(), Round(), Square(), Triangle(), Hexagon(), Drop(), Star(), Heart() }.Select(o => new[] { new Part(new[] { o }, Array.Empty<int>()) })
        .Concat(new[]
        {
            Draw("M12.2 1.8 22.2 11.8 17 17 13.4 13.4 5 21.8 Q3.6 23 2.3 21.7 1 20.4 2.2 19 L10.6 10.6 7 7"),
            Draw("M12 8 L13.5 9.5 C15.2 8.3 16.2 6.4 16.8 4 20.5 5.5 22.8 9.8 23 16 21.6 14.2 19.8 14 18.6 15.6 17.6 14.2 15.9 14.6 15.2 16.6 14.2 15.4 12.8 16 12 19 11.2 16 9.8 15.4 8.8 16.6 8.1 14.6 6.4 14.2 5.4 15.6 4.2 14 2.4 14.2 1 16 1.2 9.8 3.5 5.5 7.2 4 7.8 6.4 8.8 8.3 10.5 9.5"),
            Draw("M1 21.5 8.5 7.5 13.2 16 16 11.8 23 21.5").Append(Oval(18, 5.5f, 3, 3)).ToArray(),
            Draw("M3 3.5 Q3 2 4.5 2 L19.5 2 Q21 2 21 3.5 L21 9.5 Q21 11 19.5 11 L14 11 14 21 Q14 22.5 12 22.5 10 22.5 10 21 L10 11 4.5 11 Q3 11 3 9.5"),
            Draw("M9.5 2 L18.5 2 21 4.5 21 8.5 18.5 11 14 11 14 21 Q14 22.5 12 22.5 10 22.5 10 21 L10 11 9.5 11 1.5 6.5"),
            Draw("M12.9 8 Q14.8 8.3 16.2 9.2 L20.6 7 A12 12.2 8 0 180 L3.4 7 7.8 9.2 Q9.2 8.3 11.1 8 A12 3.9 2.66 109.8 430.2"),
            Draw("M12 11.5 C15 11.5 18.5 15.5 18.5 18.8 18.5 21 17 22.3 15 22.3 13.8 22.3 13 21.7 12 21.7 11 21.7 10.2 22.3 9 22.3 7 22.3 5.5 21 5.5 18.8 5.5 15.5 9 11.5 12 11.5")
                .Concat(new[] { Oval(8.6f, 5.2f, 2.3f, 3.2f), Oval(15.4f, 5.2f, 2.3f, 3.2f), Oval(3.6f, 10.9f, 2.1f, 2.9f), Oval(20.4f, 10.9f, 2.1f, 2.9f) }).ToArray(),
            new[] { Frame() }.Concat(Draw("M5.2 17.4 10 9 13.2 14.5 15 12 18.8 17.4")).Append(Oval(16.4f, 8.6f, 1.7f, 1.7f)).ToArray(),
            Draw("M14 1.5 16.3 6.7 22 7.3 17.7 11.1 19 16.7 14 13.8 9 16.7 10.3 11.1 6 7.3 11.7 6.7").Concat(Draw("M1 22.5 C5 17 9 18.5 12 20 15.5 21.5 19 20.5 23 18.5 L23 22.5")).ToArray(),
        }).ToArray();

    private static Part Oval(float x, float y, float wide, float high) =>
        Cut(Arc(Vector2.Zero, 1, 0, 360, 28).Take(28).Select(p => new Vector2(x, y) + p * new Vector2(wide, high)).ToList());

    // Cadre : un rectangle percé, son trou tourné dans l'autre sens.
    private static Part Frame() => new(
        new[] { From24(1.5f, 3, 22.5f, 3, 22.5f, 21, 1.5f, 21), From24(4, 5.5f, 4, 18.5f, 20, 18.5f, 20, 5.5f) },
        new[] { 0, 1, 7, 0, 7, 4, 1, 2, 6, 1, 6, 7, 2, 3, 5, 2, 5, 6, 3, 0, 4, 3, 4, 5 });

    // Tracé à la façon SVG : M et L (droites), Q et C (courbes), en coordonnées absolues sur 24 ; A : arc (centre, rayon, angles).
    private static Part[] Draw(string path)
    {
        var points = new List<Vector2>();
        foreach (System.Text.RegularExpressions.Match step in System.Text.RegularExpressions.Regex.Matches(path, "([MLQCA])([^MLQCA]+)"))
        {
            var numbers = step.Groups[2].Value.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(n => float.Parse(n, System.Globalization.CultureInfo.InvariantCulture)).ToArray();
            if (step.Groups[1].Value == "A")
            {
                points.AddRange(Arc(new Vector2(numbers[0], numbers[1]), numbers[2], numbers[3], numbers[4], 24));
                continue;
            }

            var at = numbers.Chunk(2).Select(n => new Vector2(n[0], n[1])).ToArray();
            switch (step.Groups[1].Value)
            {
                case "Q":
                    foreach (var q in at.Chunk(2)) points.AddRange(Curve(points[^1], Vector2.Lerp(points[^1], q[0], 2 / 3f), Vector2.Lerp(q[1], q[0], 2 / 3f), q[1], 5).Skip(1));
                    break;
                case "C":
                    foreach (var c in at.Chunk(3)) points.AddRange(Curve(points[^1], c[0], c[1], c[2], 7).Skip(1));
                    break;
                default: points.AddRange(at); break;
            }
        }

        return new[] { Cut(points) };
    }

    // Découpe un contour creux en triangles, une pointe après l'autre.
    private static Part Cut(List<Vector2> outline)
    {
        static float Turn(Vector2 a, Vector2 b, Vector2 c) => (b.X - a.X) * (c.Y - a.Y) - (b.Y - a.Y) * (c.X - a.X);
        // Deux points au même endroit n'ont pas de direction entre eux.
        var points = outline.Where((p, i) => Vector2.Distance(p, outline[(i + 1) % outline.Count]) > 0.01f).Select(p => p / 24f).ToArray();
        var left = Enumerable.Range(0, points.Length).ToList();
        var triangles = new List<int>();
        while (left.Count > 2)
        {
            var found = false;
            for (var i = 0; i < left.Count && !found; i++)
            {
                var (a, b, c) = (left[(i + left.Count - 1) % left.Count], left[i], left[(i + 1) % left.Count]);
                if (Turn(points[a], points[b], points[c]) <= 0) continue;
                if (left.Any(p => p != a && p != b && p != c && Turn(points[a], points[b], points[p]) >= 0 && Turn(points[b], points[c], points[p]) >= 0 && Turn(points[c], points[a], points[p]) >= 0)) continue;
                triangles.AddRange(new[] { a, b, c });
                left.RemoveAt(i);
                found = true;
            }

            if (!found) break;
        }

        return new Part(new[] { points }, triangles.ToArray());
    }

    // Dessin d'une case : le sien avec « Symboles », sinon la forme choisie.
    public static int Of(TrackerBar bar, GaugeDef? def, int cell) =>
        bar.Shape < Names.Length ? bar.Shape : def?.Symbols is { } symbols && cell >= 0 && cell < symbols.Length ? symbols[cell][Pick(bar, cell, symbols[cell].Length)] : 0;

    // Dessin choisi pour une case, parmi ceux proposés.
    public static int Pick(TrackerBar bar, int cell, int count) => bar.SymbolPicks is { } picks && cell < picks.Count ? Math.Clamp(picks[cell], 0, count - 1) : 0;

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

    private static Part[] Figure(int shape) => Figures[Math.Clamp(shape, 0, Figures.Length - 1)];

    // Remplit la forme ; la couleur dépend de la place à l'horizontale (dégradé). Les bords sont adoucis sur un pixel.
    public static void Fill(ImDrawListPtr draw, int shape, Vector2 min, float side, Func<float, Vector4> color, IDalamudTextureWrap? texture = null)
    {
        if (texture != null) draw.PushTextureID(texture.Handle);
        foreach (var part in Figure(shape)) FillPart(draw, part, min, side, color, texture);
        if (texture != null) draw.PopTextureID();
    }

    private static void FillPart(ImDrawListPtr draw, Part part, Vector2 min, float side, Func<float, Vector4> color, IDalamudTextureWrap? texture)
    {
        var n = part.Loops.Sum(l => l.Length);
        var simple = part.Triangles.Length == 0;
        var white = ImGui.GetFontTexUvWhitePixel();
        draw.PrimReserve(n * (simple ? 9 : 6) + part.Triangles.Length, n * 2 + (simple ? 1 : 0));
        var first = draw.VtxCurrentIdx;

        void Point(Vector2 at, float alpha)
        {
            var tint = color(at.X);
            draw.PrimWriteVtx(at, texture != null ? Vector2.Clamp((at - min) / side, Vector2.Zero, Vector2.One) : white, ImGui.GetColorU32(tint with { W = tint.W * alpha }));
        }

        foreach (var outline in part.Loops)
        for (var i = 0; i < outline.Length; i++)
        {
            var at = outline[i];
            var into = Vector2.Normalize(at - outline[(i + outline.Length - 1) % outline.Length]);
            var away = Vector2.Normalize(outline[(i + 1) % outline.Length] - at);
            var normal = new Vector2(into.Y + away.Y, -into.X - away.X);
            // Pointe : le bord adouci s'allonge un peu, jamais plus du double.
            normal /= MathF.Max(0.5f, normal.LengthSquared() / 2);
            Point(min + at * side - normal * 0.5f, 1);
            Point(min + at * side + normal * 0.5f, 0);
        }

        if (simple) Point(min + Middle * side, 1);
        foreach (var corner in part.Triangles) draw.PrimWriteIdx((ushort)(first + corner * 2));
        var before = 0;
        foreach (var outline in part.Loops)
        {
        for (var i = 0; i < outline.Length; i++)
        {
            var (a, b) = ((before + i) * 2, (before + (i + 1) % outline.Length) * 2);
            if (simple) foreach (var index in new[] { n * 2, a, b }) draw.PrimWriteIdx((ushort)(first + index));
            foreach (var index in new[] { a, a + 1, b + 1, a, b + 1, b }) draw.PrimWriteIdx((ushort)(first + index));
        }

        before += outline.Length;
        }
    }

    public static void Edge(ImDrawListPtr draw, int shape, Vector2 min, float side, Vector4 color, float width)
    {
        foreach (var loop in Figure(shape).SelectMany(p => p.Loops))
        {
            var points = loop.Select(p => min + p * side).ToArray();
            draw.AddPolyline(ref points[0], points.Length, ImGui.GetColorU32(color), ImDrawFlags.Closed, width);
        }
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
    public int? TimeSize { get; set; }
    public int NameAlign { get; set; }
    public int NameX { get; set; }
    public int NameY { get; set; }
    public int TimeAlign { get; set; }
    public int TimeX { get; set; }
    public int TimeY { get; set; }

    public static BarPlace Of(TrackerBar b) => new()
    {
        Position = b.Position, Scale = b.Scale, FollowGroup = b.FollowGroup, FollowAbove = b.FollowAbove, FollowGap = b.FollowGap, FollowBar = b.FollowBar, BarSide = b.BarSide, FollowOffset = b.FollowOffset,
        ShowName = b.ShowName, ShowTime = b.ShowTime, TextSize = b.TextSize, TimeSize = b.TimeSize, NameAlign = b.NameAlign, NameX = b.NameX, NameY = b.NameY, TimeAlign = b.TimeAlign, TimeX = b.TimeX, TimeY = b.TimeY,
    };

    public void Apply(TrackerBar b)
    {
        (b.Position, b.Scale, b.FollowGroup, b.FollowAbove, b.FollowGap, b.FollowBar, b.BarSide, b.FollowOffset) = (Position, Scale, FollowGroup, FollowAbove, FollowGap, FollowBar, BarSide, FollowOffset);
        (b.ShowName, b.ShowTime, b.TextSize, b.TimeSize, b.NameAlign, b.NameX, b.NameY, b.TimeAlign, b.TimeX, b.TimeY) = (ShowName, ShowTime, TextSize, TimeSize, NameAlign, NameX, NameY, TimeAlign, TimeX, TimeY);
    }
}
