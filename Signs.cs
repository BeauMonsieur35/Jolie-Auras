using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Textures;
using Dalamud.Interface.Textures.TextureWraps;
using Lumina.Data.Files;

namespace JolieAuras;

// Les icônes du menu principal du jeu, réduites à leur dessin : ni rond ni carré derrière. Aux couleurs choisies dans Jolie-UI, préparées une fois chacune, à part.
internal static class Signs
{
    private sealed class Made { public required Task<(byte[] Pixels, int Side)?> Work; public IDalamudTextureWrap? Image; }

    private static readonly Dictionary<(uint Icon, (Vector4 Fill, Vector4 Line) Worn), Made> made = new();

    public static ImTextureID? Picture(uint icon, (Vector4 Fill, Vector4 Line) worn)
    {
        if (icon is 0 or > 97) return null;
        if (!made.TryGetValue((icon, worn), out var one)) made[(icon, worn)] = one = new Made { Work = Task.Run(() => Paint(icon, worn)) };
        if (one.Image == null && one.Work is { IsCompletedSuccessfully: true, Result: { } done })
            one.Image = Plugin.Textures.CreateFromRaw(RawImageSpecification.Bgra32(done.Side, done.Side), done.Pixels, "Signe");
        return one.Image?.Handle;
    }

    private static (byte[], int)? Paint(uint icon, (Vector4 Fill, Vector4 Line) worn)
    {
        try
        {
            if (Plugin.DataManager.GetFile<TexFile>($"ui/icon/000000/{icon:000000}_hr1.tex") is not { } file || file.Header.Width != file.Header.Height) return null;
            return (MenuArt.Draw(file.ImageData, file.Header.Width, icon, worn.Fill, worn.Line), file.Header.Width);
        }
        catch (Exception e)
        {
            Plugin.Log.Warning(e, $"Icône {icon} laissée d'origine");
            return null;
        }
    }

    public static void Stop()
    {
        foreach (var one in made.Values) one.Image?.Dispose();
        made.Clear();
    }
}
