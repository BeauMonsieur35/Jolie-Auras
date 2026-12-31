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
        foreach (var old in oldFrames) old.Dispose();
    }
}
