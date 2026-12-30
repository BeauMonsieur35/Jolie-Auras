using Dalamud.Bindings.ImGui;
using Dalamud.Game.Config;
using Dalamud.Interface;

namespace JolieAuras;

// Page « Frost UI » : installe l'interface de Sevii dans Penumbra, étape par étape.
// Dalamud ne laisse pas un plugin en installer un autre : pour Penumbra et Aetherment, on copie l'adresse et on ouvre les bonnes fenêtres.
internal static class FrostInstaller
{
    private const string PenumbraRepo = "https://raw.githubusercontent.com/xivdev/Penumbra/master/repo.json";
    private const string AethermentRepo = "https://aetherment.sevii.dev/plugin";
    private const byte InterfaceSlot = 0xE1; // ApiCollectionType.Interface

    private enum Step { Missing, Off, NoFolder, Paused, Ready }

    private static Step penumbra;
    private static (bool Installed, bool Loaded) aetherment;
    private static string root = "";
    private static string? mod; // dossier de Frost UI dans Penumbra, null s'il n'y est pas
    private static bool active, sharp, dark;
    private static DateTime nextCheck;

    private static readonly CancellationTokenSource stopper = new();
    private static volatile bool working;
    private static volatile float progress;
    private static volatile string error = "";
    private static bool restart; // activé pendant cette partie : le jeu garde les anciennes images jusqu'au prochain lancement
    private static string copied = "";

    public static void Draw()
    {
        if (DateTime.UtcNow >= nextCheck) Check();

        Ui.Card("Installation", "Frost UI est une interface pour FFXIV créée par Sevii. Jolie-Auras l'installe dans Penumbra avec un style déjà prêt.");
        var ready = penumbra == Step.Ready;
        Ui.Row("1. Penumbra");
        if (penumbra is Step.Missing or Step.Off) Plugins("Penumbra", penumbra == Step.Off, PenumbraRepo);
        else Ui.Word("Installé", Ui.Green);
        Ui.EndRow();
        Hint("Penumbra", penumbra == Step.Missing);

        Ui.Row("2. Dossier des mods");
        if (ready) Ui.Word("Prêt", Ui.Green);
        else if (penumbra is Step.NoFolder or Step.Paused) { if (Ui.PlaceButton("Ouvrir Penumbra")) Plugin.Commands.ProcessCommand("/penumbra"); }
        else Ui.Word("Après l'étape 1");
        Ui.EndRow();
        if (penumbra == Step.NoFolder) Ui.Note("Dans les réglages de Penumbra, choisis un dossier vide pour tes mods, par exemple C:\\FF14Mods.");
        if (penumbra == Step.Paused) Ui.Note("Penumbra est en pause : dans ses réglages, coche la case qui active les mods.");

        Ui.Row("3. Frost UI");
        if (working) Ui.Word(progress < 1 ? $"Téléchargement {progress * 100:0} %" : "Installation...", Ui.Gold);
        else if (mod != null && active) Ui.Word("Installé", Ui.Green);
        else if (!ready) Ui.Word("Après l'étape 2");
        else if (mod != null) { if (Ui.PlaceButton("Activer")) Try(() => Enable(mod)); }
        else if (Ui.PlaceButton("Installer (15 Mo)")) Start();
        Ui.EndRow();
        if (error.Length > 0) Ui.Note("Échec : " + error, new(1f, 0.45f, 0.4f, 1f));

        Ui.Row("4. Haute définition");
        Ui.Word(sharp ? "Activée" : "À activer", sharp ? Ui.Green : Ui.Gold);
        Ui.EndRow();
        if (!sharp) Ui.Note("Dans la Configuration système du jeu, règle « Type d'interface » sur « Haute définition (WQHD/4K) ».");

        Ui.Row("5. Thème sombre");
        Ui.Word(dark ? "Activé" : "À activer", dark ? Ui.Green : Ui.Gold);
        Ui.EndRow();
        if (!dark) Ui.Note("Dans la Configuration système du jeu, règle le thème visuel sur « Sombre ».");
        if (restart) Ui.Note("Relance le jeu pour que toute l'interface change.", Ui.Gold);
        Ui.EndCard();

        Ui.Card("Changer les couleurs", "Facultatif. Avec Aetherment, installe Frost UI depuis son onglet Mods : il remplace ce style et donne accès à toutes les options.");
        Ui.Row("Aetherment");
        if (aetherment.Loaded) Ui.Word("Installé", Ui.Green);
        else Plugins("Aetherment", aetherment.Installed, AethermentRepo);
        Ui.EndRow();
        Hint("Aetherment", !aetherment.Installed);
        Ui.EndCard();
        Ui.Note("Frost UI par Sevii (github.com/Sevii77/frost_ui), licences CC-BY-4.0 et Apache-2.0.");
    }

    // Boutons d'un plugin qui manque ; posés de droite à gauche.
    private static void Plugins(string name, bool installed, string repo)
    {
        if (installed)
        {
            if (Ui.PlaceButton("Réactiver##" + name)) Plugin.PluginInterface.OpenPluginInstallerTo(PluginInstallerOpenKind.InstalledPlugins, name);
            return;
        }

        if (Ui.PlaceButton("Télécharger##" + name)) Plugin.PluginInterface.OpenPluginInstallerTo(PluginInstallerOpenKind.AllPlugins, name);
        if (!Ui.PlaceButton("Copier l'adresse##" + name)) return;
        ImGui.SetClipboardText(repo);
        Plugin.PluginInterface.OpenDalamudSettingsTo(SettingsOpenKind.Experimental, string.Empty);
        copied = name;
    }

    private static void Hint(string name, bool missing)
    {
        if (missing && copied == name) Ui.Note("Adresse copiée. Colle-la (Ctrl+V) dans les dépôts de plugins personnalisés, clique sur +, enregistre, puis clique sur « Télécharger ».");
    }

    // --- État, relu une fois par seconde quand la page est ouverte.
    private static void Check()
    {
        nextCheck = DateTime.UtcNow.AddSeconds(1);
        sharp = Plugin.GameConfig.TryGet(SystemConfigOption.UiAssetType, out uint quality) && quality == 1;
        dark = Plugin.GameConfig.TryGet(SystemConfigOption.ColorThemeType, out uint theme) && theme == 0;
        aetherment = Find("Aetherment");
        var found = Find("Penumbra");
        (mod, active, root) = (null, false, "");
        penumbra = !found.Installed ? Step.Missing : Step.Off;
        if (!found.Loaded) return;
        try
        {
            root = Ask<string>("Penumbra.GetModDirectory");
            if (root.Length == 0 || !Directory.Exists(root)) { penumbra = Step.NoFolder; return; }
            mod = Mod();
            active = mod != null && Enabled(mod);
            penumbra = Ask<bool>("Penumbra.GetEnabledState") ? Step.Ready : Step.Paused;
        }
        catch (Exception e)
        {
            // Penumbra démarre ou a changé : on réessaie à la prochaine lecture.
            Plugin.Log.Debug(e, "Penumbra ne répond pas");
            penumbra = Step.Off;
        }
    }

    private static (bool Installed, bool Loaded) Find(string name)
    {
        var found = Plugin.PluginInterface.InstalledPlugins.Where(p => p.InternalName == name).ToList();
        return (found.Count > 0, found.Any(p => p.IsLoaded));
    }

    private static T Ask<T>(string name) => Plugin.PluginInterface.GetIpcSubscriber<T>(name).InvokeFunc();

    private static string? Mod()
    {
        var mods = Ask<Dictionary<string, string>>("Penumbra.GetModList");
        if (mods.ContainsKey(FrostPack.Folder)) return FrostPack.Folder;
        return mods.Where(m => m.Value == "Frost UI").Select(m => m.Key).FirstOrDefault();
    }

    private static Guid Collection() =>
        Plugin.PluginInterface.GetIpcSubscriber<byte, (Guid Id, string Name)?>("Penumbra.GetCollection").InvokeFunc(InterfaceSlot)?.Id ?? Guid.Empty;

    private static bool Enabled(string folder)
    {
        var collection = Collection();
        if (collection == Guid.Empty) return false;
        var (_, settings) = Plugin.PluginInterface.GetIpcSubscriber<Guid, string, string, bool, (int, (bool, int, Dictionary<string, List<string>>, bool)?)>("Penumbra.GetCurrentModSettings.V5").InvokeFunc(collection, folder, "", false);
        return settings?.Item1 == true;
    }

    // Active le mod dans la collection de l'interface ; s'il n'y en a pas, celle de Penumbra par défaut prend ce rôle.
    private static void Enable(string folder)
    {
        var collection = Collection();
        if (collection == Guid.Empty)
        {
            var all = Ask<Dictionary<Guid, string>>("Penumbra.GetCollections.V5").Where(c => c.Key != Guid.Empty).ToList();
            if (all.Count == 0) throw new InvalidOperationException("Penumbra n'a aucune collection");
            collection = all.OrderByDescending(c => c.Value == "Default").First().Key;
            var (set, _) = Plugin.PluginInterface.GetIpcSubscriber<byte, Guid?, bool, bool, (int, (Guid, string)?)>("Penumbra.SetCollection").InvokeFunc(InterfaceSlot, collection, true, false);
            if (set > 1) throw new InvalidOperationException($"Penumbra a refusé la collection (code {set})");
        }

        var code = Plugin.PluginInterface.GetIpcSubscriber<Guid, string, string, bool, int>("Penumbra.TrySetMod.V5").InvokeFunc(collection, folder, "", true);
        if (code > 1) throw new InvalidOperationException($"Penumbra a refusé d'activer le mod (code {code})"); // 0 : fait, 1 : déjà actif
        restart = true;
        nextCheck = DateTime.MinValue;
    }

    private static void Try(Action action)
    {
        error = "";
        try { action(); }
        catch (Exception e) { Fail(e); }
    }

    private static void Fail(Exception e)
    {
        Plugin.Log.Error(e, "Installation de Frost UI");
        error = e is System.Net.Http.HttpRequestException or TaskCanceledException ? "téléchargement impossible, réessaie plus tard." : e.Message;
    }

    // --- Installation : téléchargement en arrière-plan, appels à Penumbra sur le fil du jeu.
    private static void Start()
    {
        if (working) return;
        (working, progress, error) = (true, 0, "");
        var (folder, stop) = (root, stopper.Token);
        _ = Task.Run(async () =>
        {
            var file = Path.GetTempFileName();
            try
            {
                await FrostPack.Download(FrostPack.Address, file, FrostPack.Hash, p => progress = Math.Min(p, 0.99f), stop).ConfigureAwait(false);
                progress = 1;
                FrostPack.Unpack(file, folder, stop);
                await Plugin.Framework.RunOnFrameworkThread(() =>
                {
                    var code = Plugin.PluginInterface.GetIpcSubscriber<string, int>("Penumbra.AddMod.V5").InvokeFunc(FrostPack.Folder);
                    if (code != 0) throw new InvalidOperationException($"Penumbra a refusé le mod (code {code})");
                }).ConfigureAwait(false);

                // Penumbra peut lire le mod un peu après : jusqu'à 20 secondes.
                var there = false;
                for (var i = 0; i < 40 && !there; i++)
                {
                    there = await Plugin.Framework.RunOnFrameworkThread(() => Mod() != null).ConfigureAwait(false);
                    if (!there) await Task.Delay(500, stop).ConfigureAwait(false);
                }

                if (!there) throw new InvalidOperationException("Penumbra ne voit pas le mod. Clique sur « Rediscover Mods » dans ses réglages, puis sur « Activer » ici.");
                await Plugin.Framework.RunOnFrameworkThread(() => Enable(FrostPack.Folder)).ConfigureAwait(false);
            }
            catch (Exception e)
            {
                if (!stop.IsCancellationRequested) Fail(e);
            }
            finally
            {
                try { File.Delete(file); } catch (IOException) { }
                working = false;
            }
        });
    }

    // Plugin déchargé : on arrête un téléchargement en cours.
    public static void Stop() => stopper.Cancel();
}
