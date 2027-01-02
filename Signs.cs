using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Textures;
using Dalamud.Interface.Textures.TextureWraps;
using Lumina.Data.Files;

namespace JolieAuras;

// Les icônes du menu principal du jeu, réduites à leur dessin : ni rond ni carré derrière. À la couleur du thème, préparées une fois chacune, à part.
internal static class Signs
{
    private sealed class Made { public required Task<(byte[] Pixels, int Side)?> Work; public IDalamudTextureWrap? Image; }

    private static readonly Dictionary<(uint Icon, Vector4 Tint), Made> made = new();

    public static ImTextureID? Picture(uint icon, Vector4 tint)
    {
        if (icon is 0 or > 97) return null;
        if (!made.TryGetValue((icon, tint), out var one)) made[(icon, tint)] = one = new Made { Work = Task.Run(() => Paint(icon, tint)) };
        if (one.Image == null && one.Work is { IsCompletedSuccessfully: true, Result: { } done })
            one.Image = Plugin.Textures.CreateFromRaw(RawImageSpecification.Bgra32(done.Side, done.Side), done.Pixels, "Signe");
        return one.Image?.Handle;
    }

    private static (byte[], int)? Paint(uint icon, Vector4 tint)
    {
        try
        {
            if (Plugin.DataManager.GetFile<TexFile>($"ui/icon/000000/{icon:000000}_hr1.tex") is not { } file || file.Header.Width != file.Header.Height) return null;
            return (Draw(file.ImageData, file.Header.Width, tint), file.Header.Width);
        }
        catch (Exception e)
        {
            Plugin.Log.Warning(e, $"Icône {icon} laissée d'origine");
            return null;
        }
    }

    // from : l'icône du jeu, un dessin doré sur fond rouge, bleu ou noir ; en bleu, vert, rouge, opacité. Le même tri que dans Jolie-UI.
    internal static byte[] Draw(byte[] from, int side, Vector4 tint)
    {
        var to = new byte[side * side * 4];
        var edge = (int)(side * 0.09f); // le liseré de la plaque
        for (var y = edge; y < side - edge; y++)
            for (var x = edge; x < side - edge; x++)
            {
                var at = (y * side + x) * 4;
                var (blue, green, red, solid) = (from[at] / 255f, from[at + 1] / 255f, from[at + 2] / 255f, from[at + 3] / 255f);
                var part = Math.Clamp((green - 0.36f) / 0.16f, 0, 1) * Math.Clamp((red - blue + 0.02f) / 0.12f + Math.Clamp((red - 0.9f) * 10, 0, 1), 0, 1) * solid;
                if (part <= 0) continue;
                var color = Vector4.Lerp(tint * 0.72f, Vector4.Lerp(tint, tint == Vector4.One ? tint : Ui.Cream, 0.55f), Math.Clamp((green - 0.45f) / 0.45f, 0, 1));
                (to[at], to[at + 1], to[at + 2], to[at + 3]) = (Byte(color.Z), Byte(color.Y), Byte(color.X), Byte(part));
            }

        return to;

        static byte Byte(float v) => (byte)Math.Clamp(MathF.Round(v * 255), 0, 255);
    }

    public static void Stop()
    {
        foreach (var one in made.Values) one.Image?.Dispose();
        made.Clear();
    }
}
