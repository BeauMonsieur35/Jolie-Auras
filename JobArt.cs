using System.Numerics;

namespace JolieAuras;

// Redessine une icône de job à partir du symbole du jeu, lu sur le PC : aucune image n'est livrée avec le plugin.
// Le style « Néon » s'inspire de Frost UI, de Sevii (github.com/Sevii77/frost_ui). Ce fichier est commun à Jolie-UI et à Jolie-Auras.
internal static class JobArt
{
    public static readonly string[] Styles = { "Néon", "Dorées", "Décalées", "En laiton" };
    public const int Side = 64;
    public const int Neon = 1;
    public const int Gilt = 2;
    public const int Split = 3; // « Cyber » : blanches, décalées dans les deux néons
    public const int Brass = 4; // « Vapeur » : en relief, éclairées d'en haut à gauche

    // La couleur du rôle.
    public static Vector4 Role(uint job) => job switch
    {
        1 or 3 or 19 or 21 or 32 or 37 => Hex(0x4468E6),
        6 or 24 or 28 or 33 or 40 => Hex(0x3FA83A),
        2 or 4 or 20 or 22 or 29 or 30 or 34 or 39 or 41 or 43 => Hex(0xC03838),
        5 or 16 or 17 or 18 or 23 or 31 or 38 => Hex(0xCF9E28),
        >= 7 and <= 15 or 25 or 26 or 27 or 35 or 36 or 42 => Hex(0x8A55E8),
        _ => Hex(0x9AA0AA),
    };

    private static Vector4 Hex(int c) => new((c >> 16 & 255) / 255f, (c >> 8 & 255) / 255f, (c & 255) / 255f, 1);

    // from : l'icône du jeu, en bleu, vert, rouge, opacité. Rend une image carrée de Side pixels, au même format.
    public static byte[] Paint(byte[] from, int wide, int high, int style, Vector4 role, Vector4 gold, Vector4 second)
    {
        var gilt = style is Gilt or Brass;
        var shape = Shape(from, wide, high, gilt ? 62 : 60, style == Neon ? 0.86f : 0.72f);
        var halo = Blur(shape, gilt ? 3.2f : 3);
        var dark = gilt ? Blur(shape, 1.2f) : null; // le doré est moins clair que le blanc : une ombre le détache du décor
        var relief = style == Brass ? Blur(shape, 1.1f) : null;
        var round = style == Neon ? Blur(shape, 1.6f) : null; // le néon : un blanc doux, à peine bombé, sur une lueur foncée ; blanc pur sur lueur claire, il éblouit
        var made = new byte[Side * Side * 4];
        for (var at = 0; at < shape.Length; at++)
        {
            var c = dark == null ? default : new Vector4(0, 0, 0, MathF.Min(1, dark[at] * 2.6f));
            c = Over(c, (round != null ? role * 0.8f : role) with { W = MathF.Min(1, halo[at] * (relief != null ? 2.1f : gilt ? 1.7f : style == Split ? 2.8f : 2.4f)) });
            if (dark != null) c = Over(c, new Vector4(0, 0, 0, MathF.Min(1, dark[at] * 1.3f) * 0.6f));
            if (style == Split)
            {
                float Near(int by) => at % Side + by is >= 0 and < Side ? shape[at + by] : 0;
                c = Over(c, second with { W = 0.9f * Near(2) });
                c = Over(c, gold with { W = 0.9f * Near(-2) });
            }

            var pen = gilt ? Vector4.Lerp(Vector4.Lerp(gold, Vector4.One, 0.45f), gold * 0.95f, Math.Clamp((at / Side - 12) / 40f, 0, 1)) : Vector4.One;
            if (relief != null)
            {
                float Near(int x, int y) => at % Side + x is >= 0 and < Side && at / Side + y is >= 0 and < Side ? relief[at + y * Side + x] : 0;
                var light = Math.Clamp(0.5f + (Near(1, 0) - Near(-1, 0) + Near(0, 1) - Near(0, -1)) * 1.1f, 0, 1);
                pen = light < 0.5f ? Vector4.Lerp(gold * 0.3f, gold * 0.85f, light * 2) : Vector4.Lerp(gold * 0.85f, Vector4.Lerp(gold, Vector4.One, 0.7f), light * 2 - 1);
            }

            if (round != null)
            {
                float Near(int x, int y) => at % Side + x is >= 0 and < Side && at / Side + y is >= 0 and < Side ? round[at + y * Side + x] : 0;
                var light = Math.Clamp(0.62f + (Near(1, 0) - Near(-1, 0) + Near(0, 1) - Near(0, -1)) * 0.9f, 0, 1);
                pen = Vector4.Lerp(Vector4.Lerp(role, new Vector4(0.8f, 0.79f, 0.8f, 1), 0.85f), new Vector4(0.97f, 0.96f, 0.94f, 1), light);
            }

            c = Over(c, pen with { W = shape[at] });
            (made[at * 4], made[at * 4 + 1], made[at * 4 + 2], made[at * 4 + 3]) = (Byte(c.Z), Byte(c.Y), Byte(c.X), Byte(c.W));
        }

        return made;
    }

    // Le symbole seul, en opacité : ce qui est plein dans l'image du jeu, sans son ombre. Recentré.
    private static float[] Shape(byte[] from, int wide, int high, float size, float full)
    {
        var solid = new float[wide * high];
        var (left, top, right, low) = (wide, high, 0, 0);
        for (var i = 0; i < solid.Length; i++)
        {
            solid[i] = Math.Clamp((from[i * 4 + 3] / 255f - full) * (full > 0.8f ? 8 : 4), 0, 1);
            if (solid[i] < 0.5f) continue;
            (left, top, right, low) = (Math.Min(left, i % wide), Math.Min(top, i / wide), Math.Max(right, i % wide + 1), Math.Max(low, i / wide + 1));
        }

        var made = new float[Side * Side];
        if (right <= left) return made;
        var (cx, cy, step) = ((left + right) / 2f, (top + low) / 2f, MathF.Max(wide, high) / size);
        float At(int x, int y) => x < 0 || y < 0 || x >= wide || y >= high ? 0 : solid[y * wide + x];
        for (var i = 0; i < made.Length; i++)
        {
            // Quatre prises par pixel, adoucies.
            for (var n = 0; n < 4; n++)
            {
                var (u, v) = ((i % Side + 0.25f + n % 2 * 0.5f - Side / 2f) * step + cx - 0.5f, (i / Side + 0.25f + n / 2 * 0.5f - Side / 2f) * step + cy - 0.5f);
                var (a, b) = ((int)MathF.Floor(u), (int)MathF.Floor(v));
                var (p, q) = (u - a, v - b);
                made[i] += ((At(a, b) * (1 - p) + At(a + 1, b) * p) * (1 - q) + (At(a, b + 1) * (1 - p) + At(a + 1, b + 1) * p) * q) / 4;
            }
        }

        return made;
    }

    private static float[] Blur(float[] from, float wide)
    {
        var reach = (int)MathF.Ceiling(wide * 2.5f);
        var weights = Enumerable.Range(-reach, reach * 2 + 1).Select(n => MathF.Exp(-n * n / (2 * wide * wide))).ToArray();
        var sum = weights.Sum();
        return Pass(Pass(from, 1), Side);

        float[] Pass(float[] image, int step)
        {
            var made = new float[image.Length];
            for (var i = 0; i < image.Length; i++)
                for (var n = -reach; n <= reach; n++)
                {
                    var place = (step == 1 ? i % Side : i / Side) + n;
                    if (place is >= 0 and < Side) made[i] += image[i + n * step] * weights[n + reach] / sum;
                }

            return made;
        }
    }

    private static Vector4 Over(Vector4 under, Vector4 top)
    {
        var a = top.W + under.W * (1 - top.W);
        return a <= 0 ? default : ((top * top.W + under * under.W * (1 - top.W)) / a) with { W = a };
    }

    private static byte Byte(float v) => (byte)Math.Clamp(MathF.Round(v * 255), 0, 255);
}
