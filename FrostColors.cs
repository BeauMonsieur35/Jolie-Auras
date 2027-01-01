using System.Numerics;

namespace JolieAuras;

// Couleurs de Frost UI, lues dans ses propres images : ses aplats sont unis. Les barres d'infos suivent donc l'accent choisi dans le mod.
public sealed record FrostColors(Vector4 Window, Vector4 WindowEdge, Vector4 Tab, Vector4 TabEdge, Vector4 Accent)
{
    // Celles de Frost UI d'origine, quand le mod n'est pas là.
    public static readonly FrostColors Usual = new(Grey(0x20), Grey(0x17), Grey(0x2F), Grey(0x21), new(0xAE / 255f, 0xB7 / 255f, 0x94 / 255f, 1));
    public static readonly Vector4 Text = Grey(0xE6);

    public static readonly string[] Files =
    {
        "ui/uld/windowa_bgnormal_h_hr1.tex", "ui/uld/tabbuttona_hr1.tex", "ui/uld/windowa_bgselected_corner_hr1.tex",
    };

    // Pixels BGRA des trois images, dans l'ordre de Files ; null : image absente.
    public static FrostColors From(byte[]? window, byte[]? tab, byte[]? active)
    {
        var (face, edge) = Two(window);
        var (tabFace, tabEdge) = Two(tab);
        // Fenêtre active : sa bordure, puis le trait d'accent.
        var (most, rim) = Two(active, true);
        return new(face ?? Usual.Window, edge ?? Usual.WindowEdge, tabFace ?? Usual.Tab, tabEdge ?? Usual.TabEdge, (rim == null ? null : most) ?? Usual.Accent);
    }

    // La couleur la plus présente, et celle du bord : le premier pixel opaque. other : la plus présente en dehors du bord.
    private static (Vector4? Most, Vector4? Edge) Two(byte[]? pixels, bool other = false)
    {
        if (pixels == null) return (null, null);
        var counts = new Dictionary<int, int>();
        int? edge = null;
        for (var i = 0; i + 3 < pixels.Length; i += 4)
        {
            if (pixels[i + 3] < 250) continue;
            var key = pixels[i] | pixels[i + 1] << 8 | pixels[i + 2] << 16;
            edge ??= key;
            counts[key] = counts.GetValueOrDefault(key) + 1;
        }

        if (other && edge is { } rim) counts.Remove(rim);
        return (counts.Count == 0 ? null : Of(counts.MaxBy(c => c.Value).Key), edge is { } e ? Of(e) : null);
    }

    private static Vector4 Of(int key) => new((key >> 16 & 255) / 255f, (key >> 8 & 255) / 255f, (key & 255) / 255f, 1);
    private static Vector4 Grey(int level) => new(level / 255f, level / 255f, level / 255f, 1);
}
