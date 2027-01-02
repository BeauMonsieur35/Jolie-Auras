using System.Globalization;
using System.Numerics;
using System.Reflection;
using Dalamud.Plugin.Ipc;

namespace JolieAuras;

// L'apparence des textes flottants se règle dans Jolie-UI quand il est là. Les valeurs restent ici, avec les autres réglages : Jolie-UI les lit et les change par cette liaison.
internal sealed class FlyLink : IDisposable
{
    public const string PageName = "Textes flottants";

    private static readonly PropertyInfo[] Shared = new[]
    {
        nameof(Config.FlyCritSize), nameof(Config.FlyShort), nameof(Config.FlyMarks), nameof(Config.FlyIcons), nameof(Config.FlyNames), nameof(Config.FlyNameColor),
        nameof(Config.FlyHeight), nameof(Config.FlyLaneGap), nameof(Config.FlyOffsetX), nameof(Config.FlyOffsetY), nameof(Config.FlyRandom),
        nameof(Config.FlyOnImpact), nameof(Config.FlyDelay), nameof(Config.FlyDuration), nameof(Config.FlyRise), nameof(Config.FlyPreview),
        nameof(Config.FlyFace), nameof(Config.FlyDarkFont), nameof(Config.FlyDarkColor), nameof(Config.FlyDarkCritColor), nameof(Config.FlyDarkBlack), nameof(Config.FlyDarkRed), nameof(Config.FlyDarkBig), nameof(Config.FlySplash), nameof(Config.FlySplashCrit), nameof(Config.FlySplashHeal), nameof(Config.FlySplashStrength), nameof(Config.FlySplashWide),
        nameof(Config.FlySplashColor), nameof(Config.FlySplashCritColor), nameof(Config.FlySplashHealColor),
    }.Select(name => typeof(Config).GetProperty(name)!).ToArray();

    private readonly Func<Config> config;
    private readonly Action save;
    private readonly ICallGateProvider<string> asked = Plugin.PluginInterface.GetIpcProvider<string>("JolieAuras.Fly");
    private readonly ICallGateProvider<string, string, bool> told = Plugin.PluginInterface.GetIpcProvider<string, string, bool>("JolieAuras.Fly.Set");
    // Dessine l'aperçu dans la fenêtre ImGui en cours, entre ces deux coins.
    private readonly ICallGateProvider<Vector2, Vector2, bool> sampled = Plugin.PluginInterface.GetIpcProvider<Vector2, Vector2, bool>("JolieAuras.Fly.Sample");
    private readonly ICallGateSubscriber<string, bool> pages = Plugin.PluginInterface.GetIpcSubscriber<string, bool>("JolieUI.Page");
    private long seen, checkedAt;
    private bool here;

    public FlyLink(Func<Config> config, Action save, Action<Vector2, Vector2> sample)
    {
        (this.config, this.save) = (config, save);
        asked.RegisterFunc(Say);
        told.RegisterFunc(Set);
        sampled.RegisterFunc((min, max) =>
        {
            sample(min, max);
            return true;
        });
    }

    // La page est ouverte dans Jolie-UI : l'aperçu se montre aussi.
    public bool Watched => Environment.TickCount64 - seen < 300;

    // Jolie-UI est là, dans une version qui a cette page.
    public bool Here
    {
        get
        {
            if (Environment.TickCount64 - checkedAt < 1000) return here;
            checkedAt = Environment.TickCount64;
            return here = pages.HasFunction;
        }
    }

    public void Open()
    {
        try { pages.InvokeFunc(PageName); }
        catch (Dalamud.Plugin.Ipc.Exceptions.IpcError) { checkedAt = 0; }
    }

    // « Nom=valeur », séparés par des points-virgules.
    private string Say()
    {
        seen = Environment.TickCount64;
        return string.Join(';', Shared.Select(p => $"{p.Name}={Write(p.GetValue(config()))}").Append("Styles=" + string.Join('|', Splash.Names)).Append("Faces=" + string.Join('|', Obscure.Names)).Append("Fonts=" + string.Join('|', Obscure.Fonts.Select(f => $"{f.Name}:{f.Label}"))).Append("On=" + Write(config().FlyEnabled)));
    }

    private bool Set(string name, string value)
    {
        if (Shared.FirstOrDefault(p => p.Name == name) is not { } property || Read(property.PropertyType, value) is not { } read) return false;
        property.SetValue(config(), read);
        save();
        return true;
    }

    private static string Write(object? value) => value switch
    {
        bool on => on ? "1" : "0",
        Vector4 c => string.Create(CultureInfo.InvariantCulture, $"{c.X:R},{c.Y:R},{c.Z:R},{c.W:R}"),
        _ => Convert.ToString(value, CultureInfo.InvariantCulture) ?? string.Empty,
    };

    private static object? Read(Type type, string value)
    {
        if (type == typeof(bool)) return value == "1";
        if (type == typeof(string)) return Obscure.Fonts.Any(f => f.Name == value) ? value : null;
        if (type == typeof(int)) return int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var number) ? number : null;
        var parts = value.Split(',').Select(p => float.TryParse(p, NumberStyles.Float, CultureInfo.InvariantCulture, out var f) ? Math.Clamp(f, 0, 1) : float.NaN).ToArray();
        return parts.Length == 4 && !parts.Any(float.IsNaN) ? new Vector4(parts[0], parts[1], parts[2], parts[3]) : null;
    }

    public void Dispose()
    {
        asked.UnregisterFunc();
        told.UnregisterFunc();
        sampled.UnregisterFunc();
    }
}
