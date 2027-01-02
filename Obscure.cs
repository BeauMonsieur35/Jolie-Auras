using System.Numerics;
using Dalamud.Bindings.ImGui;

namespace JolieAuras;

// « Obscure » : des chiffres dessinés pour le plugin, hauts et étroits, à la peinture usée. Une image et non une police : le grain fait partie du dessin.
internal static class Obscure
{
    public const string Name = "Obscure";
    public static readonly string[] Names = { "Police choisie", Name };
    // Pour « Encre obscure » : ces chiffres, puis toutes les polices.
    public static readonly (string Name, string Label)[] Fonts = JolieAuras.Fonts.Choices.Prepend((Name, Name)).ToArray();
    public static readonly Vector4 Gold = new(0.95f, 0.62f, 0.2f, 1);

    // L'image : deux rangées de signes, deux fois (deux usures, pour que deux chiffres voisins diffèrent), puis le tout à moitié et au quart de sa taille.
    private const float Wide = 1009, High = 1074, Cell = 179, Full = Cell * 4, Scale = 1.44f, Pad = 12, Gap = 5, Blank = 20;
    public const float Cap = 0.72f; // hauteur des chiffres, en part de la ligne
    private static readonly Dictionary<char, (int X, int Row, int Advance)> Signs = new()
    {
        ['0'] = (0, 0, 50), ['1'] = (0, 1, 28), ['2'] = (75, 1, 47), ['3'] = (107, 0, 46), ['4'] = (178, 1, 49), ['5'] = (208, 0, 46), ['6'] = (284, 1, 49), ['7'] = (309, 0, 42), ['8'] = (390, 1, 49), ['9'] = (405, 0, 49), ['k'] = (496, 1, 40), ['M'] = (511, 0, 60), ['.'] = (589, 1, 17), [','] = (632, 0, 17), ['!'] = (649, 1, 20), ['*'] = (692, 0, 34), ['+'] = (713, 1, 44), ['-'] = (776, 0, 36), ['('] = (811, 1, 27), [')'] = (863, 0, 27), ['%'] = (885, 1, 62),
    };

    // size : comme une police, hauteur de ligne comprise.
    public static Vector2 Measure(string text, float size) => new(MathF.Max(0, text.Sum(c => (Signs.TryGetValue(c, out var s) ? s.Advance : Blank - Gap) + Gap) - Gap) * size * Cap / 100, size);

    // Faux si l'image n'est pas encore chargée : la police prend le relais.
    public static bool Draw(ImDrawListPtr draw, Vector2 at, string text, float size, Vector4 color)
    {
        if (Plugin.Textures.GetFromManifestResource(typeof(Obscure).Assembly, "Encre.obscure.png").GetWrapOrDefault()?.Handle is not { } image) return false;
        var unit = size * Cap / 100;
        var tint = ImGui.GetColorU32(color);
        // La plus petite des trois images qui suffit à cette taille : réduite de trop, elle grésillerait.
        var (shrink, left, top) = unit * 100 >= 90 ? (1f, 0f, 0f) : unit * 100 >= 45 ? (2f, 0f, Full) : (4f, MathF.Floor(Wide / 2), Full);
        var (x, y, turn) = (at.X, at.Y + size * (1 - Cap) / 2, 0);
        foreach (var c in text)
        {
            if (!Signs.TryGetValue(c, out var sign)) { x += Blank * unit; continue; }
            var (wide, row) = (sign.Advance + 2 * Pad, turn++ % 2 * 2 + sign.Row);
            Vector2 from = new(left + sign.X / shrink, top + row * Cell / shrink), to = from + new Vector2(wide, 100 + 2 * Pad) * Scale / shrink;
            var corner = new Vector2(x - Pad * unit, y - Pad * unit);
            draw.AddImage(image, corner, corner + new Vector2(wide, 100 + 2 * Pad) * unit, from / new Vector2(Wide, High), to / new Vector2(Wide, High), tint);
            x += (sign.Advance + Gap) * unit;
        }

        return true;
    }
}
