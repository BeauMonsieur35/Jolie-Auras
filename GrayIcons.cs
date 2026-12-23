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
            var file = Plugin.DataManager.GetFile<Lumina.Data.Files.TexFile>(path);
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

    // Cadres du jeu blanchis : l'original est orange, une couleur posée dessus serait faussée (du bleu donnerait du vert sombre).
    private IDalamudTextureWrap? whiteFrame;
    private bool whiteTried;

    public IDalamudTextureWrap? WhiteFrame()
    {
        if (whiteTried) return whiteFrame;
        whiteTried = true;
        try
        {
            var file = Plugin.DataManager.GetFile<Lumina.Data.Files.TexFile>("ui/uld/icona_frame_hr1.tex");
            if (file == null) return null;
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
        foreach (var texture in cache.Values) texture?.Dispose();
        cache.Clear();
        whiteFrame?.Dispose();
    }
}
