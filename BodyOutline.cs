using System.Numerics;

namespace JolieAuras;

// Contour du personnage à partir de ses vrais modèles : ils sont projetés dans une petite image, dont on suit le bord.
// Tout se calcule à part, sans retenir le jeu.
public static class BodyOutline
{
    // Ce qu'il faut savoir à une image donnée. Depth : distance de ce que le jeu a dessiné,
    // une valeur pour un carré de DepthStep cases de côté.
    public sealed record Scene(List<(BodyMesh Mesh, Matrix4x4[] Bones, Matrix4x4 World, uint Shown)> Pieces, Matrix4x4 View, Matrix4x4 Projection,
        Vector2 Screen, Vector2 Corner, float Cell, int Columns, int Lines, float[] Depth, float Margin, int DepthStep = 1);

    // Résultat : les traits, et la place occupée par le personnage. Corner et les traits sont en pixels d'écran.
    public sealed record Shape(List<Vector2[]> Traces, float[] Field, int Columns, Vector2 Corner, float Cell)
    {
        public static readonly Shape None = new(new(), Array.Empty<float>(), 0, default, 1);

        // 1 dans la silhouette, 0 dehors, entre les deux sur son bord.
        public float Inside(Vector2 at)
        {
            if (Columns == 0) return 0;
            var (x, y) = ((int)MathF.Floor((at.X - Corner.X) / Cell), (int)MathF.Floor((at.Y - Corner.Y) / Cell));
            if (x < 0 || y < 0 || x >= Columns || y >= Field.Length / Columns) return 0;
            return Math.Clamp((Field[y * Columns + x] - 0.35f) / 0.3f, 0, 1);
        }
    }

    // Ce qu'on garde d'un calcul à l'autre : le contour ne tremble pas quand le personnage bouge à peine.
    public sealed class Memory
    {
        public float[] Field = Array.Empty<float>(), Covered = Array.Empty<float>(), Sharp = Array.Empty<float>();
        public double At = -10;
    }

    private const int Fine = 3; // chaque case est dessinée en 3 x 3, pour un bord précis
    private const float Catch = 35; // vitesse à laquelle le nouveau calcul remplace les précédents, par seconde
    private static readonly ParallelOptions Few = new() { MaxDegreeOfParallelism = 4 };

    // Traits à dessiner, en pixels d'écran : le bord de la silhouette là où elle est cachée (ou en entier).
    public static Shape Trace(Scene scene, bool all = false, Memory? memory = null, double now = 0)
    {
        var (columns, lines) = (scene.Columns, scene.Lines);
        // La grande image resservira au calcul suivant.
        var sharp = memory?.Sharp ?? Array.Empty<float>();
        if (sharp.Length != columns * lines * Fine * Fine) sharp = new float[columns * lines * Fine * Fine];
        else Array.Clear(sharp);
        if (memory != null) memory.Sharp = sharp;
        // Les points de chaque morceau sont placés en parallèle, puis les triangles dessinés l'un après l'autre.
        var flats = new Vector3[scene.Pieces.Count][];
        Parallel.For(0, flats.Length, Few, i => flats[i] = Flatten(scene, scene.Pieces[i]));
        for (var i = 0; i < flats.Length; i++) Fill(scene, scene.Pieces[i], flats[i], sharp);

        var body = new float[columns * lines]; // distance du personnage, 0 : pas là
        var field = new float[columns * lines]; // part de la case qu'il occupe
        Parallel.For(0, lines, Few, line =>
        {
            for (var y = line * Fine; y < line * Fine + Fine; y++)
            {
                var row = sharp.AsSpan(y * columns * Fine, columns * Fine);
                // Une ligne vide s'arrête tout de suite.
                for (var x = row.IndexOfAnyExcept(0f); x >= 0 && x < row.Length; x++)
                {
                    var far = row[x];
                    if (far <= 0) continue;
                    var i = line * columns + x / Fine;
                    field[i] += 1f / (Fine * Fine);
                    if (body[i] == 0 || far < body[i]) body[i] = far;
                }
            }
        });

        // Bord adouci : moyenne de chaque case avec ses voisines.
        field = Blur(Blur(field, columns, lines), columns, lines);

        // Part cachée de chaque case.
        var covered = new float[columns * lines];
        for (var i = 0; i < covered.Length; i++)
            if (body[i] > 0 && scene.Depth[i / columns / scene.DepthStep * (columns / scene.DepthStep) + i % columns / scene.DepthStep] < body[i] - scene.Margin) covered[i] = 1;

        if (memory != null)
        {
            var fresh = 1 - MathF.Exp(-Catch * (float)Math.Clamp(now - memory.At, 0, 1));
            if (memory.Field.Length == field.Length && now - memory.At < 0.15)
                for (var i = 0; i < field.Length; i++)
                {
                    field[i] = memory.Field[i] + (field[i] - memory.Field[i]) * fresh;
                    covered[i] = memory.Covered[i] + (covered[i] - memory.Covered[i]) * fresh;
                }

            (memory.Field, memory.Covered, memory.At) = (field, covered, now);
        }

        bool Hidden(int x, int y)
        {
            if (all) return true;
            for (var dy = -1; dy <= 2; dy++)
            for (var dx = -1; dx <= 2; dx++)
            {
                if (x + dx < 0 || y + dy < 0 || x + dx >= columns || y + dy >= lines) continue;
                var i = (y + dy) * columns + x + dx;
                if (covered[i] > 0.5f) return true;
            }

            return false;
        }

        var found = new List<Vector2[]>();
        foreach (var chain in Chains(field, columns, lines))
        {
            if (chain.Count < 10) continue;
            var closed = Vector2.Distance(chain[0], chain[^1]) < 2;
            var smooth = Smooth(Smooth(chain, closed), closed);
            var run = new List<Vector2>();
            foreach (var point in smooth)
            {
                if (Hidden((int)point.X, (int)point.Y)) { run.Add(scene.Corner + (point + new Vector2(0.5f)) * scene.Cell); continue; }
                Close();
            }

            Close();

            void Close()
            {
                if (run.Count >= 4) found.Add(run.ToArray());
                run.Clear();
            }
        }

        return new Shape(found, field, columns, scene.Corner, scene.Cell);
    }

    // Points d'un morceau dans la petite image : place et distance.
    private static Vector3[] Flatten(Scene scene, (BodyMesh Mesh, Matrix4x4[] Bones, Matrix4x4 World, uint Shown) piece)
    {
        var bent = piece.Mesh.Bend(piece.Bones, piece.World);
        var flat = new Vector3[bent.Length];
        for (var i = 0; i < bent.Length; i++)
        {
            var seen = Vector3.Transform(bent[i], scene.View);
            var clip = Vector4.Transform(new Vector4(seen, 1), scene.Projection);
            if (clip.W <= 0.05f) { flat[i] = new Vector3(0, 0, -1); continue; }
            var at = new Vector2(0.5f + clip.X / clip.W / 2, 0.5f - clip.Y / clip.W / 2) * scene.Screen;
            at = (at - scene.Corner) / scene.Cell * Fine - new Vector2(0.5f);
            flat[i] = new Vector3(at.X, at.Y, MathF.Abs(seen.Z));
        }

        return flat;
    }

    private static void Fill(Scene scene, (BodyMesh Mesh, Matrix4x4[] Bones, Matrix4x4 World, uint Shown) piece, Vector3[] flat, float[] body)
    {
        var mesh = piece.Mesh;
        var (columns, lines) = (scene.Columns * Fine, scene.Lines * Fine);
        foreach (var (start, count, mask) in mesh.Parts)
        {
            if ((mask & piece.Shown) != mask) continue;
            for (var i = start; i + 2 < start + count; i += 3)
            {
                Vector3 a = flat[mesh.Corners[i]], b = flat[mesh.Corners[i + 1]], c = flat[mesh.Corners[i + 2]];
                if (a.Z <= 0 || b.Z <= 0 || c.Z <= 0) continue;
                var x0 = Math.Max(0, (int)MathF.Ceiling(MathF.Min(a.X, MathF.Min(b.X, c.X))));
                var x1 = Math.Min(columns - 1, (int)MathF.Floor(MathF.Max(a.X, MathF.Max(b.X, c.X))));
                var y0 = Math.Max(0, (int)MathF.Ceiling(MathF.Min(a.Y, MathF.Min(b.Y, c.Y))));
                var y1 = Math.Min(lines - 1, (int)MathF.Floor(MathF.Max(a.Y, MathF.Max(b.Y, c.Y))));
                if (x0 > x1 || y0 > y1) continue;
                var area = (b.X - a.X) * (c.Y - a.Y) - (b.Y - a.Y) * (c.X - a.X);
                if (MathF.Abs(area) < 1e-6f) continue;
                area = 1 / area;
                // D'une case à la suivante, u et v changent toujours d'autant.
                var (du, dv) = ((b.Y - c.Y) * area, (c.Y - a.Y) * area);
                for (var y = y0; y <= y1; y++)
                {
                    var u = ((b.X - x0) * (c.Y - y) - (b.Y - y) * (c.X - x0)) * area;
                    var v = ((c.X - x0) * (a.Y - y) - (c.Y - y) * (a.X - x0)) * area;
                    var row = body.AsSpan(y * columns + x0, x1 - x0 + 1);
                    for (var x = 0; x < row.Length; x++, u += du, v += dv)
                    {
                        if (u < 0 || v < 0 || u + v > 1) continue;
                        var far = a.Z * u + b.Z * v + c.Z * (1 - u - v);
                        if (row[x] == 0 || far < row[x]) row[x] = far;
                    }
                }
            }
        }
    }

    private static float[] Blur(float[] from, int columns, int lines)
    {
        // Une ligne de trois, puis une colonne de trois.
        var (row, to) = (new float[from.Length], new float[from.Length]);
        for (var i = 1; i < from.Length - 1; i++) row[i] = from[i - 1] + from[i] + from[i + 1];
        for (var y = 1; y < lines - 1; y++)
        for (var i = y * columns + 1; i < (y + 1) * columns - 1; i++) to[i] = (row[i - columns] + row[i] + row[i + columns]) / 9;

        return to;
    }

    // Lignes où l'image passe de « dehors » à « dedans », mises bout à bout.
    private static List<List<Vector2>> Chains(float[] field, int columns, int lines)
    {
        // Un point par côté de case traversé : clé paire pour un côté horizontal, impaire pour un vertical.
        var links = new Dictionary<int, (int A, int B)>();
        var places = new Dictionary<int, Vector2>();
        void Link(int from, int to)
        {
            links[from] = links.TryGetValue(from, out var l) ? (l.A, to) : (to, -1);
            links[to] = links.TryGetValue(to, out var m) ? (m.A, from) : (from, -1);
        }

        for (var y = 0; y < lines - 1; y++)
        for (var x = 0; x < columns - 1; x++)
        {
            var i = y * columns + x;
            float a = field[i], b = field[i + 1], c = field[i + columns + 1], d = field[i + columns];
            var kind = (a > 0.5f ? 1 : 0) | (b > 0.5f ? 2 : 0) | (c > 0.5f ? 4 : 0) | (d > 0.5f ? 8 : 0);
            if (kind is 0 or 15) continue;
            int Top() => Put(i * 2, new Vector2(x + Part(a, b), y));
            int Low() => Put((i + columns) * 2, new Vector2(x + Part(d, c), y + 1));
            int Left() => Put(i * 2 + 1, new Vector2(x, y + Part(a, d)));
            int Right() => Put((i + 1) * 2 + 1, new Vector2(x + 1, y + Part(b, c)));
            switch (kind)
            {
                case 1 or 14: Link(Left(), Top()); break;
                case 2 or 13: Link(Top(), Right()); break;
                case 3 or 12: Link(Left(), Right()); break;
                case 4 or 11: Link(Right(), Low()); break;
                case 6 or 9: Link(Top(), Low()); break;
                case 7 or 8: Link(Left(), Low()); break;
                case 5: Link(Left(), Top()); Link(Right(), Low()); break;
                case 10: Link(Top(), Right()); Link(Left(), Low()); break;
            }
        }

        var found = new List<List<Vector2>>();
        var done = new HashSet<int>();
        // D'abord les lignes ouvertes (coupées par le bord de l'image), depuis un bout ; puis les boucles.
        foreach (var start in links.Where(l => l.Value.B < 0).Select(l => l.Key).Concat(links.Keys))
        {
            if (!done.Add(start)) continue;
            var chain = new List<Vector2> { places[start] };
            var here = start;
            while (true)
            {
                var (one, two) = links[here];
                var next = one >= 0 && !done.Contains(one) ? one : two >= 0 && !done.Contains(two) ? two : -1;
                if (next < 0) break;
                done.Add(next);
                chain.Add(places[next]);
                here = next;
            }

            if (links[start].B >= 0) chain.Add(chain[0]);
            found.Add(chain);
        }

        return found;

        static float Part(float from, float to) => Math.Clamp((0.5f - from) / (to - from), 0, 1);
        int Put(int key, Vector2 at)
        {
            places[key] = at;
            return key;
        }
    }

    private static List<Vector2> Smooth(List<Vector2> chain, bool closed)
    {
        var to = new List<Vector2>(chain.Count);
        var last = chain.Count - 1;
        for (var i = 0; i <= last; i++)
        {
            if (!closed && (i == 0 || i == last)) { to.Add(chain[i]); continue; }
            var before = i == 0 ? chain[last - 1] : chain[i - 1];
            var after = i == last ? chain[1] : chain[i + 1];
            to.Add((before + chain[i] * 2 + after) / 4);
        }

        return to;
    }
}
