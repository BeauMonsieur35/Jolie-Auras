using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Textures;
using Dalamud.Interface.Textures.TextureWraps;

namespace JolieAuras;

// Les icônes de job : celles de Frost UI quand Jolie-UI est là. Commun à Jolie-UI et à Jolie-Auras.
internal static class Jobs
{
    private sealed class Made { public required Task<byte[]?> Work; public IDalamudTextureWrap? Image; }

    private static bool worn;
    private static readonly Dictionary<uint, Made> made = new();

    public static void Take(bool on) => worn = on;

    // L'icône à montrer. Celle du jeu sans Jolie-UI, ou le temps que la nôtre soit prête. bare : celle du jeu sans son carré.
    public static ImTextureID Picture(uint job, bool bare = false)
    {
        if (worn && job > 0 && Own(job) is { } mine) return mine;
        return Plugin.Textures.GetFromGameIcon(new GameIconLookup((bare ? 62000u : 62100u) + job)).GetWrapOrEmpty().Handle;
    }

    private static ImTextureID? Own(uint job)
    {
        if (!made.TryGetValue(job, out var one)) made[job] = one = new Made { Work = Task.Run(() => Read(job)) };
        if (one.Image == null && one.Work is { IsCompletedSuccessfully: true, Result: { } pixels })
            one.Image = Plugin.Textures.CreateFromRaw(RawImageSpecification.Bgra32(JobArt.Side, JobArt.Side), pixels, "Job");
        return one.Image?.Handle;
    }

    private static byte[]? Read(uint job)
    {
        try { return JobArt.Picture(job); }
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
