using Dalamud.Interface.Textures;
using Dalamud.Interface.Textures.TextureWraps;

namespace JolieAuras;

// Versions sans couleur des icônes, créées une seule fois puis gardées en mémoire.
public sealed class GrayIcons : IDisposable
{
    private readonly Dictionary<uint, IDalamudTextureWrap?> cache = new();

    public IDalamudTextureWrap? Get(uint iconId)
    {
        if (cache.TryGetValue(iconId, out var known)) return known;

        IDalamudTextureWrap? result = null;
        try
        {
            var path = Plugin.Textures.GetIconPath(new GameIconLookup(iconId));
            var file = Read(Modded(path));
            if (file != null)
            {
                // Pixels au format B, G, R, A ; on travaille sur une copie.
                var pixels = (byte[])file.ImageData.Clone();
                for (var i = 0; i + 3 < pixels.Length; i += 4)
                {
                    var gray = (byte)(0.114f * pixels[i] + 0.587f * pixels[i + 1] + 0.299f * pixels[i + 2]);
                    pixels[i] = pixels[i + 1] = pixels[i + 2] = gray;
                }

                result = Plugin.Textures.CreateFromRaw(RawImageSpecification.Bgra32(file.Header.Width, file.Header.Height), pixels);
            }
        }
        catch (Exception e)
        {
            Plugin.Log.Warning(e, "Icône en niveaux de gris impossible");
        }

        cache[iconId] = result;
        return result;
    }

    // Autre job : les icônes du précédent ne servent plus. À appeler avant le premier dessin de l'image.
    public void Clear()
    {
        foreach (var texture in cache.Values) texture?.Dispose();
        cache.Clear();
    }

    // Cadres du jeu blanchis : l'original est orange, une couleur posée dessus serait faussée (du bleu donnerait du vert sombre).
    private IDalamudTextureWrap? whiteFrame;
    private readonly List<IDalamudTextureWrap> oldFrames = new();
    private string whiteFrom = string.Empty;
    private DateTime whiteAt;

    // Fichier du mod d'interface (FrostUI par exemple) quand il en remplace un, sinon celui du jeu.
    internal static string Modded(string path)
    {
        try { return Plugin.Substitutions.GetSubstitutedPath(path) is { Length: > 0 } other ? other : path; }
        catch { return path; }
    }

    internal static Lumina.Data.Files.TexFile? Read(string path) =>
        Path.IsPathRooted(path) ? Plugin.DataManager.GameData.GetFileFromDisk<Lumina.Data.Files.TexFile>(path) : Plugin.DataManager.GetFile<Lumina.Data.Files.TexFile>(path);

    // Icônes de menu d'un mod d'interface (Frost UI) : un dessin blanc sur un carré sombre. On ne garde que le dessin.
    // null : une icône en couleur, à montrer telle quelle.
    private readonly Dictionary<uint, (string Path, DateTime At, IDalamudTextureWrap? Image)> shapes = new();

    public IDalamudTextureWrap? Shape(uint icon)
    {
        // Relu de temps en temps, comme le cadre : le mod peut être chargé après nous, ou changé en cours de jeu.
        if (shapes.TryGetValue(icon, out var known) && (DateTime.UtcNow - known.At).TotalSeconds < 3) return known.Image;
        var path = string.Empty;
        IDalamudTextureWrap? image = null;
        try
        {
            path = Modded(Plugin.Textures.GetIconPath(new GameIconLookup(icon)));
            if (path == known.Path)
            {
                shapes[icon] = known with { At = DateTime.UtcNow };
                return known.Image;
            }

            if (Read(path) is { } file && White(file.ImageData, file.Header.Width, file.Header.Height, icon is 58 or 59 or 74 or 86) is { } pixels)
                image = Plugin.Textures.CreateFromRaw(RawImageSpecification.Bgra32(file.Header.Width, file.Header.Height), pixels);
        }
        catch (Exception e)
        {
            Plugin.Log.Warning(e, "Dessin d'icône non isolé");
        }

        if (known.Image != null) oldFrames.Add(known.Image); // sert peut-être encore à l'image en cours
        shapes[icon] = (path, DateTime.UtcNow, image);
        return image;
    }

    // Un dessin blanc sur un fond uni, sombre le plus souvent, parfois d'une couleur : tout ce qui n'est pas blanc devient transparent.
    // null si l'image a d'autres couleurs que celle de son fond.
    // shadow : l'icône a aussi une silhouette sombre derrière le dessin blanc ; elle est gardée, à demi transparente.
    internal static byte[]? White(byte[] from, int wide, int high, bool shadow)
    {
        // Le fond : la couleur la plus fréquente un peu à l'intérieur du bord.
        var edge = new Dictionary<int, int>();
        var inset = Math.Max(2, wide / 16);
        for (var i = inset * 2; i < wide - inset * 2; i++)
            foreach (var at in new[] { inset * wide + i, (high - 1 - inset) * wide + i, i * high / wide * wide + inset, i * high / wide * wide + wide - 1 - inset })
                if (from[at * 4 + 3] > 200 && Math.Min(from[at * 4], Math.Min(from[at * 4 + 1], from[at * 4 + 2])) < 190) // le dessin touche parfois le bord
                {
                    var key = (from[at * 4] >> 3) | (from[at * 4 + 1] >> 3) << 5 | (from[at * 4 + 2] >> 3) << 10;
                    edge[key] = edge.GetValueOrDefault(key) + 1;
                }

        if (edge.Count == 0) return null;
        var back = edge.MaxBy(e => e.Value).Key;
        var (b, g, r) = ((back & 31) * 8 + 4, (back >> 5 & 31) * 8 + 4, (back >> 10 & 31) * 8 + 4);
        var floor = Math.Max(70, Math.Min(b, Math.Min(g, r)) + 20);
        if (floor > 190) return null; // fond presque blanc : rien à distinguer

        var (seen, white, colour) = (0, 0, 0L);
        for (var i = 0; i + 3 < from.Length; i += 4)
        {
            if (from[i + 3] < 32 || Math.Abs(from[i] - b) + Math.Abs(from[i + 1] - g) + Math.Abs(from[i + 2] - r) < 40) continue;
            var (top, low) = (Math.Max(from[i], Math.Max(from[i + 1], from[i + 2])), Math.Min(from[i], Math.Min(from[i + 1], from[i + 2])));
            seen++;
            colour += top - low;
            if (low > 200) white++;
        }

        if (white < wide * high / 20 || colour > seen * 12L) return null;
        var made = new byte[from.Length];
        for (var i = 0; i + 3 < from.Length; i += 4)
        {
            var light = Math.Clamp((Math.Min(from[i], Math.Min(from[i + 1], from[i + 2])) - floor) / (float)(225 - floor), 0, 1);
            made[i] = made[i + 1] = made[i + 2] = 245;
            made[i + 3] = (byte)(from[i + 3] * light);
        }

        if (shadow)
            for (var y = 0; y < high; y++)
                for (var x = 0; x < wide; x++)
                {
                    var at = (y * wide + x) * 4;
                    // Plus sombre que le fond, et assez loin du blanc pour ne pas être son contour.
                    if (from[at + 3] < 200 || from[at + 1] > g - 8 || Near(x, y)) continue;
                    made[at + 3] = 120;
                }

        return made;

        bool Near(int x, int y)
        {
            var far = Math.Max(3, wide / 16);
            for (var dy = -far; dy <= far; dy++)
                for (var dx = -far; dx <= far; dx++)
                    if (x + dx >= 0 && x + dx < wide && y + dy >= 0 && y + dy < high && from[((y + dy) * wide + x + dx) * 4 + 1] > 120) return true;
            return false;
        }
    }

    public IDalamudTextureWrap? WhiteFrame()
    {
        // Relu de temps en temps : le mod peut être chargé après nous, ou changé en cours de jeu.
        if ((DateTime.UtcNow - whiteAt).TotalSeconds < 3) return whiteFrame;
        whiteAt = DateTime.UtcNow;
        var path = Modded("ui/uld/icona_frame_hr1.tex");
        if (path == whiteFrom) return whiteFrame;
        whiteFrom = path;
        try
        {
            var file = Read(path);
            if (file == null) return whiteFrame;
            // L'ancien sert peut-être encore à l'image en cours : il n'est libéré qu'à la fin.
            if (whiteFrame != null) oldFrames.Add(whiteFrame);
            var pixels = (byte[])file.ImageData.Clone();
            for (var i = 0; i + 3 < pixels.Length; i += 4)
                pixels[i] = pixels[i + 1] = pixels[i + 2] = Math.Max(pixels[i], Math.Max(pixels[i + 1], pixels[i + 2]));
            whiteFrame = Plugin.Textures.CreateFromRaw(RawImageSpecification.Bgra32(file.Header.Width, file.Header.Height), pixels);
        }
        catch (Exception e)
        {
            Plugin.Log.Warning(e, "Cadre blanchi impossible");
        }

        return whiteFrame;
    }

    public void Dispose()
    {
        Clear();
        whiteFrame?.Dispose();
        foreach (var shape in shapes.Values) shape.Image?.Dispose();
        foreach (var old in oldFrames) old.Dispose();
    }
}
