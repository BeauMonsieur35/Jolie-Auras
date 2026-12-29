using Dalamud.Bindings.ImGui;
using Dalamud.Interface.GameFonts;
using Dalamud.Interface.ManagedFontAtlas;
using Dalamud.Interface.Utility;

namespace JolieAuras;

// Polices à la taille demandée par chaque groupe : celles du jeu, ou Expressway si elle est installée sur l'ordinateur.
public sealed class Fonts : IDisposable
{
    public const string Expressway = "Expressway";

    // Choix proposés dans les réglages (nom enregistré, nom affiché).
    public static readonly (string Name, string Label)[] Choices =
    {
        ("TrumpGothic", "Trump Gothic (jeu)"),
        ("Axis", "Axis (jeu)"),
        ("MiedingerMid", "Miedinger (jeu)"),
        ("Meidinger", "Meidinger gras (jeu)"),
        ("Jupiter", "Jupiter (jeu)"),
        ("JupiterNumeric", "Jupiter chiffres (jeu)"),
        (Expressway, "Expressway (police installée)"),
    };

    private readonly Dictionary<(string Font, int Size), IFontHandle> handles = new();

    private static GameFontFamily? Family(string name) => Enum.TryParse<GameFontFamily>(name, out var family) ? family : null;

    // Fichier d'Expressway : celui indiqué, sinon le premier trouvé dans les polices de Windows.
    private static string? cachedFile;
    private static string cachedFor = "\0";
    private static DateTime cachedAt;

    public static string? FindExpressway(string custom)
    {
        // La recherche parcourt des dossiers : on garde le résultat quelques secondes.
        if (custom == cachedFor && DateTime.UtcNow - cachedAt < TimeSpan.FromSeconds(5)) return cachedFile;
        cachedFor = custom;
        cachedAt = DateTime.UtcNow;
        return cachedFile = Search(custom);
    }

    private static string? Search(string custom)
    {
        if (!string.IsNullOrWhiteSpace(custom) && File.Exists(custom)) return custom;

        var folders = new[]
        {
            Environment.GetFolderPath(Environment.SpecialFolder.Fonts),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Microsoft", "Windows", "Fonts"),
        };

        var files = new List<string>();
        foreach (var folder in folders)
        {
            if (!Directory.Exists(folder)) continue;
            foreach (var pattern in new[] { "*.ttf", "*.otf" })
                files.AddRange(Directory.EnumerateFiles(folder, pattern).Where(f => Path.GetFileName(f).Contains("expressway", StringComparison.OrdinalIgnoreCase)));
        }

        // Rien d'installé dans Windows : on prend l'Expressway livrée avec DelvUI (même police, même rendu).
        if (files.Count == 0)
        {
            var roots = new List<string> { Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "XIVLauncher", "installedPlugins") };
            var own = Plugin.PluginInterface.AssemblyLocation.Directory?.Parent?.Parent?.FullName;
            if (own != null) roots.Insert(0, own);
            foreach (var root in roots)
            {
                var delvui = Path.Combine(root, "DelvUI");
                if (!Directory.Exists(delvui)) continue;
                // La version la plus récente d'abord.
                foreach (var version in Directory.EnumerateDirectories(delvui).OrderByDescending(d => d, StringComparer.OrdinalIgnoreCase))
                {
                    var file = Path.Combine(version, "Media", "Fonts", "Expressway.ttf");
                    if (File.Exists(file)) return file;
                }
            }
        }

        // Les variantes italique, fine ou condensée sont écartées ; le gras passe en premier (plus lisible sur une icône).
        static bool Plain(string file) => !new[] { "italic", "oblique", "light", "thin", "cond", "ital" }
            .Any(word => Path.GetFileName(file).Contains(word, StringComparison.OrdinalIgnoreCase));
        return files.Where(Plain).OrderByDescending(f => Path.GetFileName(f).Contains("bold", StringComparison.OrdinalIgnoreCase)).FirstOrDefault()
               ?? files.FirstOrDefault();
    }

    // Taille réelle d'une police, en pixels entiers.
    public static int Pixels(float size) => Math.Max(8, (int)MathF.Round(size));

    public IDisposable Push(string name, GameFontFamily fallback, float size, string customPath = "") => Handle(name, fallback, size, customPath).Push();

    // Charge une police avant d'en avoir besoin.
    public void Prepare(string name, GameFontFamily fallback, float size, string customPath = "") => Handle(name, fallback, size, customPath);

    private IFontHandle Handle(string name, GameFontFamily fallback, float size, string customPath)
    {
        var pixels = Pixels(size);
        var file = name == Expressway ? FindExpressway(customPath) : null;
        // Police absente : on garde celle du jeu prévue par défaut pour ce texte.
        var font = file != null ? $"{Expressway}|{file}" : (Family(name) ?? fallback).ToString();
        var key = (font, pixels);

        if (!handles.TryGetValue(key, out var handle))
        {
            // Pendant qu'on fait glisser un curseur, on réutilise une police déjà prête.
            var close = handles.Where(h => h.Key.Font == font)
                .OrderBy(h => Math.Abs(h.Key.Size - pixels))
                .Select(h => h.Value)
                .FirstOrDefault();
            if (close != null && ImGui.IsMouseDown(ImGuiMouseButton.Left)) return close;

            if (file != null)
                handle = Plugin.PluginInterface.UiBuilder.FontAtlas.NewDelegateFontHandle(e =>
                    e.OnPreBuild(toolkit => toolkit.AddFontFromFile(file, new SafeFontConfig { SizePx = pixels })));
            else
                handle = Plugin.PluginInterface.UiBuilder.FontAtlas.NewGameFontHandle(new GameFontStyle(Family(name) ?? fallback, pixels));
            handles[key] = handle;
        }

        return handle;
    }

    public void Dispose()
    {
        foreach (var handle in handles.Values) handle.Dispose();
        handles.Clear();
    }
}
