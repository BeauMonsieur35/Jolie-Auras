using System.Numerics;
using Dalamud.Interface.Textures;
using Dalamud.Interface.Textures.TextureWraps;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility;

namespace JolieAuras;

// Icônes d'effets à charges : le jeu y dessine leur nombre, une image par nombre. On l'efface pour l'écrire nous-mêmes.
public sealed class StackIcons : IDisposable
{
    internal const int Wide = 48, High = 64;
    private const int MaskX = 16, MaskRows = 34, Digits = 9;

    private readonly Dictionary<(uint, bool), IDalamudTextureWrap?> cache = new();
    // Pour chaque chiffre : les pixels qu'il couvre (contour compris), et ceux de son trait blanc.
    private static (bool[][] Cover, bool[][] White)? shapes;
    private int frame, made;

    // Nul : pas de chiffre reconnu sur cette icône, elle reste telle quelle. « icon » : l'image du jeu pour ce nombre de charges.
    public IDalamudTextureWrap? Get(uint icon, int count, int most, bool grey = false)
    {
        if (most < 2 || count < 1) return null;
        if (cache.TryGetValue((icon, grey), out var known)) return known;
        // Quelques-unes par image au plus : un combat qui commence ne fait pas saccader le jeu.
        if (frame != ImGui.GetFrameCount()) (frame, made) = (ImGui.GetFrameCount(), 0);
        if (made++ >= 3) return null;

        IDalamudTextureWrap? result = null;
        try
        {
            var first = icon - (uint)(count - 1);
            var images = new byte[]?[Math.Min(most, Digits)];
            for (var i = 0; i < images.Length; i++) images[i] = Pixels(first + (uint)i);
            if (Clean(images, count) is { } pixels)
            {
                if (grey)
                    for (var i = 0; i + 3 < pixels.Length; i += 4)
                        pixels[i] = pixels[i + 1] = pixels[i + 2] = (byte)(0.114f * pixels[i] + 0.587f * pixels[i + 1] + 0.299f * pixels[i + 2]);
                result = Plugin.Textures.CreateFromRaw(RawImageSpecification.Bgra32(Wide, High), pixels);
            }
        }
        catch (Exception e)
        {
            Plugin.Log.Warning(e, "Chiffre des charges impossible à effacer");
        }

        return cache[(icon, grey)] = result;
    }

    private static byte[]? Pixels(uint icon) =>
        GrayIcons.Read(GrayIcons.Modded(Plugin.Textures.GetIconPath(new GameIconLookup(icon)))) is { } file && file.Header.Width == Wide && file.Header.Height == High ? file.ImageData : null;

    // « images » : celles des charges 1, 2, 3... Un pixel caché par un chiffre se voit souvent sous un autre ; le reste se déduit des voisins.
    internal static byte[]? Clean(byte[]?[] images, int count)
    {
        var (cover, white) = shapes ??= Shapes();
        // Le même dessin pour toutes les charges : celui de la première suffit, même au-delà de 9.
        var own = images[0] != null && (count > images.Length || Same(images[0]!, images[count - 1])) ? 0 : count - 1;
        if (own >= images.Length || images[own] is not { } source || !Written(source, white[own])) return null;

        var result = (byte[])source.Clone();
        var hole = new bool[Wide * High];
        var others = Enumerable.Range(0, images.Length).Where(i => i != own && Same(source, images[i])).ToArray();
        for (var p = 0; p < hole.Length; p++)
        {
            if (!cover[own][p]) continue;
            hole[p] = true;
            foreach (var i in others)
            {
                if (cover[i][p]) continue;
                Array.Copy(images[i]!, p * 4, result, p * 4, 4);
                hole[p] = false;
                break;
            }
        }

        Fill(result, hole);
        return result;
    }

    // Moyenne des voisins, de proche en proche.
    private static void Fill(byte[] pixels, bool[] hole)
    {
        for (var turn = 0; turn < High && hole.Contains(true); turn++)
        {
            var next = (bool[])hole.Clone();
            for (var p = 0; p < hole.Length; p++)
            {
                if (!hole[p]) continue;
                int blue = 0, green = 0, red = 0, alpha = 0, seen = 0;
                for (var y = Math.Max(0, p / Wide - 1); y <= Math.Min(High - 1, p / Wide + 1); y++)
                    for (var x = Math.Max(0, p % Wide - 1); x <= Math.Min(Wide - 1, p % Wide + 1); x++)
                    {
                        var near = y * Wide + x;
                        if (hole[near] || pixels[near * 4 + 3] == 0) continue;
                        blue += pixels[near * 4]; green += pixels[near * 4 + 1]; red += pixels[near * 4 + 2]; alpha += pixels[near * 4 + 3];
                        seen++;
                    }

                if (seen == 0) continue;
                (pixels[p * 4], pixels[p * 4 + 1], pixels[p * 4 + 2], pixels[p * 4 + 3]) = ((byte)(blue / seen), (byte)(green / seen), (byte)(red / seen), (byte)(alpha / seen));
                next[p] = false;
            }

            hole = next;
        }
    }

    // Même dessin sous le chiffre, d'après le bas de l'image.
    private static bool Same(byte[] one, byte[]? other)
    {
        if (other == null) return false;
        var gap = 0L;
        for (var i = MaskRows * Wide * 4; i < one.Length; i++) if (i % 4 != 3) gap += Math.Abs(one[i] - other[i]);
        return gap <= 6L * (High - MaskRows) * Wide * 3;
    }

    private static bool Written(byte[] pixels, bool[] white)
    {
        var (all, lit) = (0, 0);
        for (var p = 0; p < white.Length; p++)
        {
            if (!white[p]) continue;
            all++;
            if (pixels[p * 4] + pixels[p * 4 + 1] + pixels[p * 4 + 2] > 165 * 3) lit++;
        }

        return all > 20 && lit >= all * 0.85f;
    }

    private static (bool[][], bool[][]) Shapes()
    {
        using var stream = typeof(StackIcons).Assembly.GetManifestResourceStream("JolieAuras.TexturesCartes.chiffres.txt")!;
        using var reader = new StreamReader(stream);
        var lines = reader.ReadToEnd().Split('\n', StringSplitOptions.RemoveEmptyEntries);
        var (cover, white) = (new bool[Digits][], new bool[Digits][]);
        for (var digit = 0; digit < Digits; digit++)
        {
            (cover[digit], white[digit]) = (new bool[Wide * High], new bool[Wide * High]);
            for (var y = 0; y < MaskRows; y++)
                for (var x = MaskX; x < Wide; x++)
                {
                    var sign = lines[digit * MaskRows + y][x - MaskX];
                    cover[digit][y * Wide + x] = sign != '.';
                    white[digit][y * Wide + x] = sign == '#';
                }
        }

        return (cover, white);
    }

    public void Dispose()
    {
        foreach (var texture in cache.Values) texture?.Dispose();
        cache.Clear();
    }
}

public sealed partial class Overlay
{
    private readonly StackIcons stackIcons = new();

    // Taille du nombre de charges : celle choisie, sinon d'après l'icône.
    internal static int StackPoints(CdText style, int icon) => style.Points > 0 ? style.Points : Math.Clamp((int)MathF.Round(icon * 0.42f), 10, 60);

    // Image d'un effet, sans le chiffre du jeu ; « write » : le nombre est à écrire. most 0 : exemple, sans chiffre à effacer.
    private ImTextureID EffectPicture(uint icon, int count, int most, out bool write)
    {
        var clean = stackIcons.Get(icon, count, most);
        write = count > 0 && (most == 0 || clean != null);
        return (clean ?? Plugin.Textures.GetFromGameIcon(new GameIconLookup(icon)).GetWrapOrEmpty()).Handle;
    }

    // En haut de l'icône, là où le jeu écrit le sien. Le décalage suit la taille de l'icône, comme le texte.
    private void StackText(CdText style, Align align, int icon, int count, Vector2 at, Vector2 size, float zoom)
    {
        var points = StackPoints(style, icon);
        var sized = style.Copy();
        sized.Points = points;
        var shift = new Vector2(Snap(style.X * zoom), Snap(style.Y * zoom));
        PlateText(sized, count.ToString(), at + shift, new Vector2(size.X, Snap(points * zoom)), 2 * ImGuiHelpers.GlobalScale, align, zoom, style.Color);
    }
}
