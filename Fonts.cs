using Dalamud.Bindings.ImGui;
using Dalamud.Interface.GameFonts;
using Dalamud.Interface.ManagedFontAtlas;
using Dalamud.Interface.Utility;

namespace JolieAuras;

// Polices à la taille demandée par chaque groupe : celles du jeu, ou Expressway si elle est sur l'ordinateur.
// Sa licence interdit de la fournir : à défaut, Overpass Bold, une police libre très proche, livrée avec le plugin.
public sealed class Fonts
{
    public const string Expressway = "Expressway";
    private const string Spare = "Overpass";
    public const string Carved = "Cinzel", Narrow = "Bebas Neue"; // « Belle Époque » : noms gravés et grands chiffres

    // Polices libres livrées avec le plugin. Drop : descente du dessin, en part de la taille, pour s'aligner comme Expressway.
    private static readonly Dictionary<string, (string File, float Drop)> Bundled = new()
    {
        [Spare] = ("Overpass-Bold.ttf", 0.11f), ["Barlow"] = ("Barlow-Medium.ttf", -0.01f), ["Urbanist"] = ("Urbanist-ExtraBold.ttf", 0.03f),
        [Carved] = ("Cinzel-Medium.ttf", 0.067f), [Narrow] = ("BebasNeue-Regular.ttf", 0.073f),
    };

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
        (Carved, "Cinzel"),
        (Narrow, "Bebas Neue"),
    };

    // Communes à tous les modules : une même taille n'est chargée qu'une fois.
    private static readonly Dictionary<(string Font, int Size), IFontHandle> handles = new();

    // Polices qui ne se choisissent pas : celle de Dalamud (journal de combat) et ses icônes.
    private const string Default = "Dalamud", Symbols = "Symboles";

    // Polices déjà servies, et leur dernier jour : elles sont redemandées dès le lancement suivant,
    // et l'affichage les attend. Sans cela, les premiers textes s'écrivent dans une autre police.
    private const int Kept = 60, KeptDays = 7;
    private const long Longest = 3000, Again = 1200; // millisecondes : au-delà, on affiche quand même ; sans réponse, on redemande
    private static readonly Dictionary<(string Font, int Size), int> used = new();
    private static readonly List<IFontHandle> early = new();
    private static long startedAt, writeAt;
    private static int today;

    private static string UsedFile => Path.Combine(Plugin.PluginInterface.GetPluginConfigDirectory(), "Polices.json");

    private sealed class Served
    {
        public string Font { get; set; } = string.Empty;
        public int Size { get; set; }
        public int Day { get; set; }
    }

    // Au chargement du plugin : toutes d'un coup, en un seul passage.
    public static void Start(string customPath)
    {
        startedAt = Environment.TickCount64;
        today = (int)(DateTime.UtcNow - DateTime.UnixEpoch).TotalDays;
        try
        {
            if (!File.Exists(UsedFile)) return;
            var list = Newtonsoft.Json.JsonConvert.DeserializeObject<List<Served>>(File.ReadAllText(UsedFile)) ?? new();
            foreach (var one in list.Where(o => today - o.Day <= KeptDays && o.Size is >= 8 and <= 400).OrderByDescending(o => o.Day).Take(Kept))
            {
                var (font, file) = one.Font is Default ? (Worn(Default), null) : one.Font == Symbols ? (one.Font, null) : Key(one.Font, GameFontFamily.Axis, customPath);
                used[(one.Font, one.Size)] = one.Day;
                if (!handles.ContainsKey((font, one.Size))) early.Add(Load(font, file, GameFontFamily.Axis, one.Size));
            }
        }
        catch (Exception exception)
        {
            Plugin.Log.Warning(exception, "Polices déjà servies illisibles : elles se chargeront au fur et à mesure.");
        }
    }

    // Vrai quand les polices demandées au lancement sont là.
    public static bool Settled
    {
        get
        {
            if (early.Count == 0) return true;
            var waited = Environment.TickCount64 - startedAt;
            if (!early.All(Ready) && waited < Longest)
            {
                if (!asked && waited > Again && !early.Any(Ready)) Ask();
                return false;
            }

            if (!early.All(Ready)) Plugin.Log.Warning($"Polices en retard : préparation {Plugin.PluginInterface.UiBuilder.FontAtlas.BuildTask.Status}, redemandée {asked}");
            Plugin.Log.Information($"{early.Count(h => h.Available)} polices sur {early.Count} prêtes en {Environment.TickCount64 - startedAt} ms");
            early.Clear();
            return true;
        }
    }

    // La préparation part d'elle-même après le chargement ; il arrive qu'elle ne vienne pas. Hors du fil du jeu, pour ne pas l'attendre.
    private static bool asked;

    private static void Ask()
    {
        asked = true;
        var atlas = Plugin.PluginInterface.UiBuilder.FontAtlas;
        Task.Run(async () =>
        {
            try { await atlas.BuildFontsAsync(); }
            catch (Exception exception) { Plugin.Log.Warning(exception, "Préparation des polices impossible"); }
        });
    }

    // Retenue pour le prochain lancement ; le fichier est écrit un peu plus tard, une fois pour toutes les nouvelles.
    private static void Serve(string font, int size)
    {
        if (used.TryGetValue((font, size), out var day) && day == today) return;
        used[(font, size)] = today;
        writeAt = Environment.TickCount64 + 5000;
    }

    public static void Tick()
    {
        if (writeAt != 0 && Environment.TickCount64 >= writeAt) Write();
    }

    private static void Write()
    {
        writeAt = 0;
        try
        {
            var list = used.OrderByDescending(u => u.Value).Take(Kept).Select(u => new Served { Font = u.Key.Font, Size = u.Key.Size, Day = u.Value });
            File.WriteAllText(UsedFile, Newtonsoft.Json.JsonConvert.SerializeObject(list));
        }
        catch (Exception exception)
        {
            Plugin.Log.Warning(exception, "Polices servies non enregistrées.");
        }
    }

    public static void Close()
    {
        if (writeAt != 0) Write();
        foreach (var handle in handles.Values) handle.Dispose();
        handles.Clear();
        loading.Clear();
        early.Clear();
    }

    // Police de Dalamud, à une taille du journal de combat.
    public static IFontHandle Plain(int size) => Fixed(Default, size);
    public static IFontHandle Icons(int pixels) => Fixed(Symbols, pixels);

    private static IFontHandle Fixed(string font, int size)
    {
        Serve(font, size);
        if (font == Default) font = Worn(font);
        return handles.TryGetValue((font, size), out var handle) ? handle : Load(font, null, GameFontFamily.Axis, size);
    }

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
        var close = handles.Where(h => h.Key.Font == font && h.Value.Available).OrderBy(h => Math.Abs(h.Key.Size - pixels)).Select(h => h.Value).FirstOrDefault();
        return new Stand(close, pixels);
    }

    // Prête, ou impossible à charger : dans les deux cas, inutile d'attendre plus.
    public static bool Ready(IFontHandle handle) => handle.Available || handle.LoadException != null;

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
    private static readonly List<(IFontHandle Handle, long At)> loading = new();
    private static int loadingFrame = -1;

    private static bool Busy()
    {
        var now = Environment.TickCount64;
        loading.RemoveAll(l => l.Handle.Available || l.Handle.LoadException != null || now - l.At > 5000);
        return loading.Count > 0 && loadingFrame != ImGui.GetFrameCount();
    }

    // Avec la police du thème, le nom dit laquelle elle habille : tout (impair) ou tout sauf les chiffres (pair) ; 3 et 4 : celle de « Cyber », 5 et 6 : celle de « Vapeur ».
    // La lettre qui suit dit lequel des jeux de Faces, « a » étant Palatino.
    private static string Worn(string font) => font is not (Carved or Narrow) && Looks.Text > 0 && Theme.HasFont((Looks.Text + 1) / 2) ? $"{Dressed}{Looks.Text}{(char)('a' + (Looks.Text <= 2 ? Faces.Worn : 0))}|{font}" : font;
    private const string Dressed = "Palatino";

    private static (string Font, string? File) Key(string name, GameFontFamily fallback, string customPath)
    {
        var (font, file) = Own(name, fallback, customPath);
        return (Worn(font), file);
    }

    private static (string Font, string? File) Own(string name, GameFontFamily fallback, string customPath)
    {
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
        var known = file != null ? Expressway : Own(name, fallback, customPath).Font;
        if (handles.TryGetValue((font, pixels), out var handle))
        {
            Serve(known, pixels);
            return handle;
        }

        // Pendant qu'on fait glisser un curseur, rien n'est chargé si une police proche est déjà prête.
        if (ImGui.IsMouseDown(ImGuiMouseButton.Left) && handles.Any(h => h.Key.Font == font && h.Value.Available)) return null;
        if (Busy()) return null;

        Serve(known, pixels);
        handle = Load(font, file, fallback, pixels);
        loadingFrame = ImGui.GetFrameCount();
        return handle;
    }

    private static readonly ushort[] Digits = { 0x30, 0x39, 0 };

    // La police du thème, complétée par celle choisie dans les réglages : ses signes manquants, et ses chiffres si on les garde.
    private static ImFontPtr Dress(IFontAtlasBuildToolkitPreBuild tk, string font, string? file, GameFontFamily fallback, int pixels, bool keepDigits, int family, int face)
    {
        var size = font == Default ? pixels * ImGuiHelpers.GlobalScale : pixels;
        // Le premier dessin d'un signe l'emporte ; la ligne d'écriture est celle de la première police.
        var made = keepDigits ? Own(default, Digits) : default;
        var line = Faces.Measure(file ?? (Bundled.TryGetValue(font, out var known) ? known.File : "Barlow-Medium.ttf")).Line;
        if (face > 0) made = Faces.Make(tk, face, false, size, SettingsWindow.Latin, made, line);
        else if (Theme.Find(false, family) is { } letters) made = Faces.FromFile(tk, letters, false, size, SettingsWindow.Latin, made, line);
        return Own(made, null);

        ImFontPtr Own(ImFontPtr into, ushort[]? signs)
        {
            var config = new SafeFontConfig { SizePx = size, MergeFont = into, GlyphRanges = signs };
            if (font == Default) return tk.AddDalamudAssetFont(Dalamud.DalamudAsset.NotoSansCjkMedium, config with { GlyphRanges = signs ?? SettingsWindow.Others });
            if (file != null) return tk.AddFontFromFile(file, config);
            if (Bundled.TryGetValue(font, out var own))
                return tk.AddFontFromStream(typeof(Fonts).Assembly.GetManifestResourceStream("JolieAuras.Polices." + own.File)!, config with { GlyphOffset = new System.Numerics.Vector2(0, MathF.Round(pixels * own.Drop)) }, false, own.File);
            return tk.AddGameGlyphs(new GameFontStyle(Family(font) ?? fallback, pixels), signs, into);
        }
    }

    private static IFontHandle Load(string font, string? file, GameFontFamily fallback, int pixels)
    {
        var atlas = Plugin.PluginInterface.UiBuilder.FontAtlas;
        IFontHandle handle;
        if (font.StartsWith(Dressed))
            handle = atlas.NewDelegateFontHandle(e => e.OnPreBuild(tk => tk.Font = Dress(tk, font[(Dressed.Length + 3)..], file, fallback, pixels, (font[Dressed.Length] - '0') % 2 == 0, (font[Dressed.Length] - '0' + 1) / 2, font[Dressed.Length + 1] - 'a')));
        else if (font == Default)
            handle = atlas.NewDelegateFontHandle(e => e.OnPreBuild(tk => tk.AddDalamudDefaultFont(pixels * ImGuiHelpers.GlobalScale, SettingsWindow.Others)));
        else if (font == Symbols)
            handle = atlas.NewDelegateFontHandle(e => e.OnPreBuild(tk => tk.AddFontAwesomeIconFont(new SafeFontConfig { SizePx = pixels })));
        else if (file != null)
            handle = atlas.NewDelegateFontHandle(e =>
                e.OnPreBuild(toolkit => toolkit.AddFontFromFile(file, new SafeFontConfig { SizePx = pixels })));
        else if (Bundled.TryGetValue(font, out var own))
            handle = atlas.NewDelegateFontHandle(e => e.OnPreBuild(toolkit =>
            {
                var stream = typeof(Fonts).Assembly.GetManifestResourceStream("JolieAuras.Polices." + own.File)!;
                toolkit.AddFontFromStream(stream, new SafeFontConfig { SizePx = pixels, GlyphOffset = new System.Numerics.Vector2(0, MathF.Round(pixels * own.Drop)) }, false, own.File);
            }));
        else
            handle = atlas.NewGameFontHandle(new GameFontStyle(Family(font) ?? fallback, pixels));
        handles[(font, pixels)] = handle;
        loading.Add((handle, Environment.TickCount64));
        return handle;
    }
}
