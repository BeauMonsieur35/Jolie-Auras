using Dalamud.Bindings.ImGui;
using Dalamud.Interface.ManagedFontAtlas;

namespace JolieAuras;

// Les polices de « Belle Époque » : Palatino, celle de Windows, ou un jeu de polices libres (licence OFL) livré avec le plugin.
// Ce fichier est commun aux trois plugins, à part son espace de noms.
internal static class Faces
{
    // Taille : ce qu'il faut agrandir pour que toutes se lisent à la même hauteur.
    private sealed record Cut(string File, float Size);
    private sealed record Face(string Name, Cut? Title = null, Cut? Text = null, Cut? Digits = null);

    private static readonly Cut Cinzel = new("Cinzel-Medium.ttf", 1.15f), Marcellus = new("Marcellus-Regular.ttf", 1.12f), Jost = new("Jost-Medium.ttf", 1.25f),
        Garamond = new("EBGaramond-SemiBold.ttf", 1.28f), Bebas = new("BebasNeue-Regular.ttf", 1.12f), Josefin = new("JosefinSans-SemiBold.ttf", 0.95f), Philosopher = new("Philosopher-Bold.ttf", 1.08f);

    private static readonly Face[] All =
    {
        new("Palatino"),
        new("Cinzel et Jost", Cinzel, Jost, Bebas),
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

    private static readonly ushort[] Figures = { 0x30, 0x39, 0 }, Blank = { 0x20, 0x20, 0 };

    // La police choisie, à cette taille. Barlow ne donne que son espace et sa ligne d'écriture : les hauteurs de ligne ne bougent pas d'une police à l'autre.
    public static ImFontPtr Make(IFontAtlasBuildToolkitPreBuild tk, int face, bool title, float pixels, ushort[] signs, ImFontPtr into = default)
    {
        var (made, set) = (into, All[face]);
        if (made.IsNull) made = Load(tk, new("Barlow-Medium.ttf", 1), pixels, Blank, default);
        // Le premier dessin d'un signe l'emporte : les chiffres passent avant les lettres.
        if (!title && set.Digits is { } digits) made = Load(tk, digits, pixels, Figures, made);
        return Load(tk, (title ? set.Title : set.Text)!, pixels, signs, made);
    }

    private static ImFontPtr Load(IFontAtlasBuildToolkitPreBuild tk, Cut cut, float pixels, ushort[] signs, ImFontPtr into) =>
        tk.AddFontFromStream(typeof(Faces).Assembly.GetManifestResourceStream(typeof(Faces).Namespace + ".Polices." + cut.File)!,
            new SafeFontConfig { SizePx = MathF.Round(pixels * cut.Size), GlyphRanges = signs, MergeFont = into }, false, cut.File);
}
