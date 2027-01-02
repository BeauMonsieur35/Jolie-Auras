using System.Numerics;

namespace JolieAuras;

// Les icônes des menus du jeu (1 à 97), réduites à leur dessin, avec un contour. Ce fichier est commun à Jolie-UI et à Jolie-Auras, à part son espace de noms.
internal static class MenuArt
{
    // Les quatre allures au choix, dans l'ordre de Config.Signs.
    public const int Theme = 0, Mono = 1, Outline = 2, Each = 3;

    private static readonly Vector4 Dark = Hex(0x0D0D0D);

    // Une couleur par catégorie du menu principal : personnage, missions, carnets, déplacements, équipe, communication, système ; puis compagnon, escouade, familier.
    private static readonly Vector4[] Hues = { Hex(0x8EC5FF), Hex(0xFFD75E), Hex(0xE8B27A), Hex(0xFF8F7A), Hex(0x8FE08F), Hex(0xFFB0D0), Hex(0xC9B3FF), Hex(0xFFD75E), Hex(0xE8B27A), Hex(0x8FE08F) };

    // La catégorie de chaque icône, lue dans le jeu (MainCommand). Les autres sont des réglages : système.
    private static readonly uint[][] Groups =
    {
        new uint[] { 1, 2, 4, 6, 16, 32, 49, 53, 58, 59, 62, 63, 74, 78, 86, 88, 90, 92, 96 },
        new uint[] { 3, 5, 25, 46, 47, 66, 69, 73, 79, 84, 85, 89, 91 },
        new uint[] { 21, 22, 23, 24, 50, 57, 61, 67 },
        new uint[] { 7, 64, 72, 81 },
        new uint[] { 10, 17, 54, 55, 56, 70, 76, 95 },
        new uint[] { 8, 9, 11, 18, 19, 20, 52, 71, 75, 77, 82, 83, 93, 94 },
    };

    // Celles qui ont une silhouette sombre derrière le dessin, à garder.
    private static bool Shaped(uint icon) => icon is 58 or 59 or 74 or 86;

    public static int GroupOf(uint icon) => Array.FindIndex(Groups, g => g.Contains(icon)) is >= 0 and var group ? group : 6;

    // sign : la couleur des symboles du thème. accent : celle de ses traits.
    public static (Vector4 Fill, Vector4 Line) Colors(int look, int group, Vector4 sign, Vector4 accent) => look switch
    {
        Mono => (Vector4.One, Dark),
        Outline => (Vector4.One, (accent * 0.7f) with { W = 1 }),
        Each => (Hues[Math.Clamp(group, 0, Hues.Length - 1)], Dark),
        _ => (sign with { W = 1 }, Dark),
    };

    // La recette de Frost UI, de Sevii (github.com/Sevii77/frost_ui, tools/preprocessor, Apache-2.0) : le dessin doré du jeu devient une forme d'une seule couleur,
    // adoucie, avec un contour autour. Sans sa plaque ici.
    // from : l'icône du jeu, sur fond rouge, bleu ou noir ; en bleu, vert, rouge, opacité.
    public static byte[] Draw(byte[] from, int side, uint icon, Vector4 fill, Vector4 line)
    {
        var (to, raw) = (new byte[side * side * 4], new float[side * side]);
        var edge = (int)(side * 0.09f); // le liseré de la plaque
        for (var y = edge; y < side - edge; y++)
            for (var x = edge; x < side - edge; x++)
            {
                var i = (y * side + x) * 4;
                raw[y * side + x] = Gold(from[i + 2] / 255f, from[i + 1] / 255f, from[i] / 255f) * from[i + 3] / 255f;
            }

        // Un léger flou, pour des bords doux.
        var parts = new float[raw.Length];
        for (var y = 1; y < side - 1; y++)
            for (var x = 1; x < side - 1; x++)
                for (var v = -1; v <= 1; v++)
                    for (var u = -1; u <= 1; u++)
                        parts[y * side + x] += raw[(y + v) * side + x + u] * (u == 0 ? 0.787f : 0.1065f) * (v == 0 ? 0.787f : 0.1065f);

        var thick = side * 0.025f;
        var reach = (int)MathF.Ceiling(thick);
        for (var y = 0; y < side; y++)
            for (var x = 0; x < side; x++)
            {
                var around = 0f;
                for (var v = Math.Max(0, y - reach); v <= Math.Min(side - 1, y + reach); v++)
                    for (var u = Math.Max(0, x - reach); u <= Math.Min(side - 1, x + reach); u++)
                        if (parts[v * side + u] is > 0 and var near) around = MathF.Max(around, near * Math.Clamp(thick + 1 - MathF.Sqrt((u - x) * (u - x) + (v - y) * (v - y)), 0, 1));
                var at = (y * side + x) * 4;
                var made = default(Vector4);
                if (Shaped(icon) && x >= edge && y >= edge && x < side - edge && y < side - edge) made = fill with { W = 0.42f * Math.Clamp((0.46f - from[at + 2] / 255f) / 0.1f, 0, 1) * from[at + 3] / 255f };
                made = Over(Over(made, line with { W = around }), fill with { W = parts[y * side + x] });
                (to[at], to[at + 1], to[at + 2], to[at + 3]) = (Byte(made.Z), Byte(made.Y), Byte(made.X), Byte(made.W));
            }

        return to;
    }

    // Ce qui est doré ou blanc : sa teinte, quelle que soit sa lumière. Le rouge, le bleu et le noir des plaques disparaissent.
    private static float Gold(float r, float g, float b)
    {
        var (top, low) = (MathF.Max(r, MathF.Max(g, b)), MathF.Min(r, MathF.Min(g, b)));
        var wide = top - low;
        var hue = wide == 0 ? 0 : top == r ? 60 * ((g - b) / wide) : top == g ? 60 * ((b - r) / wide + 2) : 60 * ((r - g) / wide + 4);
        if (hue < 0) hue += 360;
        if (hue >= 200) return 0;
        if (top >= 1) hue = 30;
        return Math.Clamp(1 - MathF.Pow(MathF.Max(0, 30 - hue) * 0.15f, 3), 0, 1);
    }

    private static Vector4 Over(Vector4 under, Vector4 top)
    {
        var a = top.W + under.W * (1 - top.W);
        return a <= 0 ? default : ((top * top.W + under * under.W * (1 - top.W)) / a) with { W = a };
    }

    private static byte Byte(float v) => (byte)Math.Clamp(MathF.Round(v * 255), 0, 255);
    private static Vector4 Hex(int c) => new((c >> 16 & 255) / 255f, (c >> 8 & 255) / 255f, (c & 255) / 255f, 1);
}
