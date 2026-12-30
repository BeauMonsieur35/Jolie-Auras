using Dalamud.Bindings.ImGui;
using Dalamud.Interface.GameFonts;
using Dalamud.Interface.ManagedFontAtlas;
using Dalamud.Interface.Utility;

namespace JolieAuras;

// Polices à la taille demandée par chaque groupe : celles du jeu, ou Expressway si elle est sur l'ordinateur.
// Sa licence interdit de la fournir : à défaut, Overpass Bold, une police libre très proche, livrée avec le plugin.
public sealed class Fonts : IDisposable
{
    public const string Expressway = "Expressway";
    private const string Spare = "Overpass";

    // Polices libres livrées avec le plugin. Drop : descente du dessin, en part de la taille, pour s'aligner comme Expressway.
    private static readonly Dictionary<string, (string File, float Drop)> Bundled = new()
    {
        [Spare] = ("Overpass-Bold.ttf", 0.11f), ["Barlow"] = ("Barlow-Medium.ttf", -0.01f), ["Urbanist"] = ("Urbanist-ExtraBold.ttf", 0.03f),
    };

    // Police générale : celle de tous les textes réglés sur « Expressway », la police de départ de la plupart des modules.
    public static Config? Source { get; set; }
    public static string Main => Source is { MainFont.Length: > 0 } config ? config.MainFont : Expressway;

    // Choix proposés dans les réglages (nom enregistré, nom affiché).
    public static readonly (string Name, string Label)[] Choices =
    {
        ("TrumpGothic", "Trump Gothic (jeu)"),
        ("Axis", "Axis (jeu)"),
        ("MiedingerMid", "Miedinger (jeu)"),
        ("Meidinger", "Meidinger gras (jeu)"),
        ("Jupiter", "Jupiter (jeu)"),
        ("JupiterNumeric", "Jupiter chiffres (jeu)"),
        (Expressway, "Expressway"),
        (Spare, "Overpass"),
        ("Barlow", "Barlow"),
        ("Urbanist", "Urbanist"),
    };

    private readonly Dictionary<(string Font, int Size), IFontHandle> handles = new();
    // Chaque module a ses polices : la même, déjà prête ailleurs, dépanne le temps qu'une taille se charge.
    private static readonly List<Fonts> all = new();

    public Fonts() => all.Add(this);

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

    public IDisposable Push(string name, GameFontFamily fallback, float size, string customPath = "")
    {
        if (Handle(name, fallback, size, customPath) is { Available: true } ready) return ready.Push();
        // Pas encore chargée : la taille la plus proche déjà prête, sinon la police de Dalamud, mise à la bonne taille.
        var font = Key(name, fallback, customPath).Font;
        var pixels = Pixels(size);
        var close = all.SelectMany(f => f.handles).Where(h => h.Key.Font == font && h.Value.Available).OrderBy(h => Math.Abs(h.Key.Size - pixels)).Select(h => h.Value).FirstOrDefault();
        return new Stand(close, pixels);
    }

    // Police seule (fenêtres) : pareil, le texte a sa bonne taille dès la première image.
    public static IDisposable Push(IFontHandle handle, float size) => handle.Available ? handle.Push() : new Stand(null, size);

    // La même police, étirée à une autre taille : pour un aperçu seulement.
    public static IDisposable Stretch(IFontHandle? handle, float size) => new Stand(handle is { Available: true } ? handle : null, size);

    // Police de remplacement, étirée à la taille voulue le temps que la vraie se charge.
    private sealed class Stand : IDisposable
    {
        private readonly IDisposable? held;
        private readonly ImFontPtr font;
        private readonly float before;
        private bool done;

        public Stand(IFontHandle? close, float size)
        {
            held = close?.Push();
            font = close != null ? ImGui.GetFont() : ImGui.GetIO().FontDefault;
            if (font.IsNull) font = ImGui.GetFont();
            before = font.Scale;
            if (font.FontSize > 0) font.Scale = size / font.FontSize;
            ImGui.PushFont(font);
        }

        public void Dispose()
        {
            if (done) return;
            done = true;
            // L'échelle d'abord : la police d'avant, si c'est la même, reprend ainsi sa taille.
            font.Scale = before;
            ImGui.PopFont();
            held?.Dispose();
        }
    }

    // Polices en cours de chargement. En demander une autre annule le chargement et le recommence pour toutes :
    // celles d'une même image partent donc ensemble, les suivantes attendent leur tour.
    private static readonly List<(IFontHandle Handle, double At)> loading = new();
    private static int loadingFrame = -1;

    private static bool Busy()
    {
        var now = ImGui.GetTime();
        loading.RemoveAll(l => l.Handle.Available || l.Handle.LoadException != null || now - l.At > 5);
        return loading.Count > 0 && loadingFrame != ImGui.GetFrameCount();
    }

    private (string Font, string? File) Key(string name, GameFontFamily fallback, string customPath)
    {
        if (name == Expressway) name = Main;
        if (Bundled.ContainsKey(name)) return (name, null);
        if (name != Expressway) return ((Family(name) ?? fallback).ToString(), null);
        return FindExpressway(customPath) is { } file ? ($"{Expressway}|{file}", file) : (Spare, null);
    }

    // Charge une police avant d'en avoir besoin.
    public void Prepare(string name, GameFontFamily fallback, float size, string customPath = "") => Handle(name, fallback, size, customPath);

    private IFontHandle? Handle(string name, GameFontFamily fallback, float size, string customPath)
    {
        var pixels = Pixels(size);
        var (font, file) = Key(name, fallback, customPath);
        var key = (font, pixels);

        if (!handles.TryGetValue(key, out var handle))
        {
            // Pendant qu'on fait glisser un curseur, rien n'est chargé si une police proche est déjà prête.
            if (ImGui.IsMouseDown(ImGuiMouseButton.Left) && handles.Any(h => h.Key.Font == font && h.Value.Available)) return null;
            if (Busy()) return null;

            if (file != null)
                handle = Plugin.PluginInterface.UiBuilder.FontAtlas.NewDelegateFontHandle(e =>
                    e.OnPreBuild(toolkit => toolkit.AddFontFromFile(file, new SafeFontConfig { SizePx = pixels })));
            else if (Bundled.TryGetValue(font, out var own))
                handle = Plugin.PluginInterface.UiBuilder.FontAtlas.NewDelegateFontHandle(e => e.OnPreBuild(toolkit =>
                {
                    var stream = typeof(Fonts).Assembly.GetManifestResourceStream("JolieAuras.Polices." + own.File)!;
                    toolkit.AddFontFromStream(stream, new SafeFontConfig { SizePx = pixels, GlyphOffset = new System.Numerics.Vector2(0, MathF.Round(pixels * own.Drop)) }, false, own.File);
                }));
            else
                handle = Plugin.PluginInterface.UiBuilder.FontAtlas.NewGameFontHandle(new GameFontStyle(Family(font) ?? fallback, pixels));
            handles[key] = handle;
            loading.Add((handle, ImGui.GetTime()));
            loadingFrame = ImGui.GetFrameCount();
        }

        return handle;
    }

    public void Dispose()
    {
        all.Remove(this);
        foreach (var handle in handles.Values)
        {
            loading.RemoveAll(l => l.Handle == handle);
            handle.Dispose();
        }

        handles.Clear();
    }
}
