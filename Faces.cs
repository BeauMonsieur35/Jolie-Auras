using Dalamud.Bindings.ImGui;
using Dalamud.Interface.ManagedFontAtlas;

namespace JolieAuras;

// Les polices de « Belle Époque » : Palatino, celle de Windows, ou un jeu de polices libres (licence OFL) livré avec le plugin.
// Ce fichier est commun aux trois plugins, à part son espace de noms.
internal static class Faces
{
    // Taille : ce qu'il faut agrandir pour que toutes se lisent à la même hauteur.
    private sealed record Cut(string File, float Size);
    private sealed record Face(string Name, Cut? Title = null, Cut? Text = null, Cut? Digits = null, bool Bigger = false);

    private static readonly Cut Cinzel = new("Cinzel-Medium.ttf", 1.15f), Marcellus = new("Marcellus-Regular.ttf", 1.12f), Jost = new("Jost-Medium.ttf", 1.25f),
        Garamond = new("EBGaramond-SemiBold.ttf", 1.28f), Bebas = new("BebasNeue-Regular.ttf", 1.12f), Josefin = new("JosefinSans-SemiBold.ttf", 0.95f), Philosopher = new("Philosopher-Bold.ttf", 1.08f);

    private static readonly Face[] All =
    {
        new("Palatino"),
        new("Cinzel et Jost", Cinzel, Jost, Bebas, true), // un ou deux points de plus que les autres
        new("Cinzel et Garamond", Cinzel, Garamond, Bebas),
        new("Marcellus et Jost", Marcellus, Jost),
        new("Jost", Jost, Jost),
        new("Josefin Sans", Josefin, Josefin),
        new("Philosopher", Philosopher, Philosopher),
    };

    public static string[] Names { get; } = All.Select(f => f.Name).ToArray();

    // Celle choisie dans Jolie-UI ; 0 : Palatino.
    public static int Worn { get; private set; }

    // Vrai si elle a changé.
    public static bool Wear(int face)
    {
        face = face >= 0 && face < All.Length ? face : 0;
        if (face == Worn) return false;
        Worn = face;
        return true;
    }

    private static readonly ushort[] Figures = { 0x30, 0x39, 0 }, Blank = { 0xA6, 0xA6, 0 };

    private const string Plain = "Barlow-Medium.ttf";

    // La police choisie, à cette taille. Barlow ne donne que sa ligne d'écriture : les hauteurs de ligne ne bougent pas d'une police à l'autre.
    // line : la ligne d'écriture de « into », en part de sa taille.
    public static ImFontPtr Make(IFontAtlasBuildToolkitPreBuild tk, int face, bool title, float pixels, ushort[] signs, ImFontPtr into = default, float line = 0)
    {
        var (made, set) = (into, All[face]);
        var more = !set.Bigger ? 0 : pixels < 17 ? 1 : pixels < 40 ? 2 : pixels / 20;
        if (made.IsNull) (made, line) = Base(tk, pixels);
        // Le premier dessin d'un signe l'emporte : les chiffres passent avant les lettres.
        if (!title && set.Digits is { } digits) made = Load(tk, digits, pixels, Figures, made, title, line, more);
        return Load(tk, (title ? set.Title : set.Text)!, pixels, signs, made, title, line, more);
    }

    // Une police de Windows, posée à la même hauteur que les nôtres.
    public static ImFontPtr FromFile(IFontAtlasBuildToolkitPreBuild tk, string file, bool title, float pixels, ushort[] signs, ImFontPtr into = default, float line = 0)
    {
        if (into.IsNull) (into, line) = Base(tk, pixels);
        return tk.AddFontFromFile(file, new SafeFontConfig { SizePx = pixels, GlyphRanges = signs, MergeFont = into, GlyphOffset = Level(pixels, title, line, Measure(file).Cap * pixels) });
    }

    private static (ImFontPtr Font, float Line) Base(IFontAtlasBuildToolkitPreBuild tk, float pixels) =>
        (tk.AddFontFromStream(Own(Plain), new SafeFontConfig { SizePx = pixels, GlyphRanges = Blank }, false, Plain), Measure(Plain).Line);

    private static ImFontPtr Load(IFontAtlasBuildToolkitPreBuild tk, Cut cut, float pixels, ushort[] signs, ImFontPtr into, bool title, float line, float more)
    {
        var size = MathF.Round(pixels * cut.Size + more);
        return tk.AddFontFromStream(Own(cut.File), new SafeFontConfig { SizePx = size, GlyphRanges = signs, MergeFont = into, GlyphOffset = Level(pixels, title, line, Measure(cut.File).Cap * size) }, false, cut.File);
    }

    private static Stream Own(string file) => typeof(Faces).Assembly.GetManifestResourceStream(typeof(Faces).Namespace + ".Polices." + file)!;

    // De combien descendre les lettres pour que le milieu des majuscules tombe où l'ont Expressway et Barlow, ou Urbanist pour les titres.
    private static System.Numerics.Vector2 Level(float pixels, bool title, float line, float cap)
    {
        var middle = MathF.Ceiling((title ? 0.792f : 0.832f) * pixels) - (title ? 0.292f : 0.302f) * pixels;
        return new(0, MathF.Round(middle + cap / 2 - MathF.Ceiling(line * pixels)));
    }

    private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, (float Line, float Cap)> measured = new();

    // Lu dans la police : sa ligne d'écriture et la hauteur de ses majuscules, en part de sa taille.
    public static (float Line, float Cap) Measure(string file) => measured.GetOrAdd(file, f =>
    {
        try
        {
            byte[] all;
            if (Path.IsPathRooted(f)) all = File.ReadAllBytes(f);
            else
            {
                using var from = Own(f);
                all = new byte[from.Length];
                from.ReadExactly(all);
            }

            int U16(int at) => all[at] << 8 | all[at + 1];
            int S16(int at) => (short)U16(at);
            int U32(int at) => U16(at) << 16 | U16(at + 2);
            var start = U32(0) == 0x74746366 ? U32(12) : 0; // plusieurs polices dans un fichier : la première
            int Table(string name)
            {
                for (var i = 0; i < U16(start + 4); i++)
                    if (System.Text.Encoding.ASCII.GetString(all, start + 12 + i * 16, 4) == name) return U32(start + 12 + i * 16 + 8);
                throw new InvalidDataException(name);
            }

            var (head, os) = (Table("hhea"), Table("OS/2"));
            float tall = S16(head + 4) - S16(head + 6);
            var cap = U16(os) > 1 ? S16(os + 88) : 0;
            return (S16(head + 4) / tall, (cap > 0 ? cap : U16(Table("head") + 18) * 0.7f) / tall);
        }
        catch (Exception) { return (0.832f, 0.604f); }
    });
}
