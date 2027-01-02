using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Textures;
using Dalamud.Interface.Textures.TextureWraps;
using Lumina.Data.Files;

namespace JolieAuras;

// Les icônes de job vues par le thème, préparées une fois chacune, à part. Commun à Jolie-UI et à Jolie-Auras.
internal static class Jobs
{
    private sealed class Made { public required Task<byte[]?> Work; public IDalamudTextureWrap? Image; }

    public static int Style { get; private set; } // 0 : celles du plugin
    private static Vector4 gold = Vector4.One, second = Vector4.One;
    private static readonly Dictionary<(int Style, uint Job, Vector4 Gold, Vector4 Second), Made> made = new();

    public static void Take(int style, Vector4 accent, Vector4 other) => (Style, gold, second) = (Math.Clamp(style, 0, JobArt.Styles.Length), accent, other);

    // L'icône à montrer. Celle du jeu sans thème, ou le temps que la nôtre soit prête. bare : celle du jeu sans son carré.
    public static ImTextureID Picture(uint job, bool bare = false, int? style = null)
    {
        var look = style ?? Style;
        if (look > 0 && job > 0 && Own(look, job) is { } mine) return mine;
        return Plugin.Textures.GetFromGameIcon(new GameIconLookup((bare ? 62000u : 62100u) + job)).GetWrapOrEmpty().Handle;
    }

    private static ImTextureID? Own(int style, uint job)
    {
        var (tint, other) = (style >= JobArt.Gilt ? gold : Vector4.One, style == JobArt.Split ? second : Vector4.One); // le néon n'a pas de doré
        if (!made.TryGetValue((style, job, tint, other), out var one))
            made[(style, job, tint, other)] = one = new Made { Work = Task.Run(() => Paint(style, job, tint, other)) };
        if (one.Image == null && one.Work is { IsCompletedSuccessfully: true, Result: { } pixels })
            one.Image = Plugin.Textures.CreateFromRaw(RawImageSpecification.Bgra32(JobArt.Side, JobArt.Side), pixels, "Job");
        return one.Image?.Handle;
    }

    private static byte[]? Paint(int style, uint job, Vector4 tint, Vector4 other)
    {
        try
        {
            // Le symbole d'origine, même quand un mod d'interface le remplace.
            return Plugin.DataManager.GetFile<TexFile>($"ui/icon/062000/{62000 + job:000000}_hr1.tex") is { } file
                ? JobArt.Paint(file.ImageData, file.Header.Width, file.Header.Height, style, JobArt.Role(job), tint, other)
                : null;
        }
        catch (Exception e)
        {
            Plugin.Log.Warning(e, $"Icône du job {job} laissée d'origine");
            return null;
        }
    }

    public static void Stop()
    {
        foreach (var one in made.Values) one.Image?.Dispose();
        made.Clear();
    }
}
