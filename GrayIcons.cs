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

    public void Dispose()
    {
        foreach (var texture in cache.Values) texture?.Dispose();
        cache.Clear();
    }
}
