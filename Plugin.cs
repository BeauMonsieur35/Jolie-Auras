#pragma warning disable // IUnlockState est encore marqué expérimental
using Dalamud.Game.Command;
using Dalamud.IoC;
using Dalamud.Plugin;
using Dalamud.Plugin.Services;
using FFXIVClientStructs.FFXIV.Client.Game.UI;
using Newtonsoft.Json;

namespace JolieAuras;

public sealed partial class Plugin : IDalamudPlugin
{
    private const string Command = "/jolieauras";
    private const string ShortCommand = "/ja";

    [PluginService] internal static IDalamudPluginInterface PluginInterface { get; private set; } = null!;
    [PluginService] internal static ICommandManager Commands { get; private set; } = null!;
    [PluginService] internal static IDataManager DataManager { get; private set; } = null!;
    [PluginService] internal static ITextureProvider Textures { get; private set; } = null!;
    [PluginService] internal static ITextureSubstitutionProvider Substitutions { get; private set; } = null!;
    [PluginService] internal static IObjectTable Objects { get; private set; } = null!;
    [PluginService] internal static ITargetManager Targets { get; private set; } = null!;
    [PluginService] internal static ICondition Condition { get; private set; } = null!;

    [PluginService] internal static IPluginLog Log { get; private set; } = null!;
    [PluginService] internal static IGameGui GameGui { get; private set; } = null!;
    [PluginService] internal static IAddonLifecycle AddonLifecycle { get; private set; } = null!;
    [PluginService] internal static IUnlockState Unlocks { get; private set; } = null!;
    [PluginService] internal static IJobGauges JobGauges { get; private set; } = null!;
    [PluginService] internal static IChatGui Chat { get; private set; } = null!;
    [PluginService] internal static IGameInteropProvider GameInterop { get; private set; } = null!;
    [PluginService] internal static IFlyTextGui FlyText { get; private set; } = null!;
    [PluginService] internal static IDutyState Duty { get; private set; } = null!;
    [PluginService] internal static IClientState ClientState { get; private set; } = null!;

    [PluginService] internal static IFramework Framework { get; private set; } = null!;
    [PluginService] internal static IGameConfig GameConfig { get; private set; } = null!;
    [PluginService] internal static IFateTable Fates { get; private set; } = null!;
    [PluginService] internal static ISeStringEvaluator Evaluator { get; private set; } = null!;

    public Config Config { get; }
    public GameData Data { get; }
    public SettingsWindow Settings { get; }
    private readonly Warmup warmup = new(); // en premier : prépare le code pendant que le reste se charge
    private bool shown;
    private readonly Overlay overlay;
    private readonly JournalLink journalLink;
    private readonly Hotbars hotbars = new();
    private readonly GameMessages messages;
    private readonly SelfGlow selfGlow;
    private readonly DodgeSound dodgeSound;
    private readonly JobPanel jobPanel;

    // Profil du personnage connecté, et identifiant de ce personnage (0 = personne).
    public Profile Profile { get; private set; } = null!;
    public ulong CharacterId { get; private set; }
    internal FlyLink FlyLink { get; }
    public List<Group> Groups => Profile.Groups;
    public List<TrackerBar> Bars => Profile.Bars;

    public Plugin()
    {
        Config = LoadConfig();
        Theme.Start(); // avant les polices
        FlyLink = new FlyLink(() => Config, SaveSoon, (min, max) => overlay?.SampleFly(min, max));
        foreach (var bar in Config.Profiles.SelectMany(p => p.Bars)) { Gauges.SortCanvases(bar); Gauges.PaintSens(bar); }
        messages = new GameMessages(() => Config);
        selfGlow = new SelfGlow(() => Config.SelfGlow);
        dodgeSound = new DodgeSound(() => Config.DodgeSound);
        JobTints.Settings = Config;
        // Journal de combat : activé de base seulement si IINACT est installé (une seule fois, ensuite c'est le choix de la case).
        if (!Config.MeterDefaultChecked)
        {
            Config.MeterEnabled = PluginInterface.InstalledPlugins.Any(p => p.InternalName == "IINACT");
            Config.MeterDefaultChecked = true;
            Save();
        }
        // Fond des barres : #3B3B3F de base, appliqué une seule fois aux barres déjà créées (ensuite, c'est le choix de chacune).
        if (!Config.BarBackMigrated)
        {
            foreach (var profile in Config.Profiles)
                foreach (var bar in profile.Bars)
                    bar.BackColor = new TrackerBar().BackColor;
            Config.BarBackMigrated = true;
            Save();
        }
        Data = new GameData(DataManager);
        // Toutes les polices ensemble, dès maintenant : une seule préparation, terminée avant le premier affichage.
        using (PluginInterface.UiBuilder.FontAtlas.SuppressAutoRebuild())
        {
            Settings = new SettingsWindow(this);
            overlay = new Overlay(this);
            journalLink = new JournalLink(() => overlay);
            jobPanel = new JobPanel(this);
            Fonts.Start(Config.ExpresswayPath);
        }

        // Le personnage ne se lit que pendant le dessin (thread principal) ; en attendant, profil par défaut.
        Profile = Config.Profiles.FirstOrDefault(p => p.Key == Config.DefaultProfile) ?? Config.Profiles[0];

        Commands.AddHandler(Command, new CommandInfo((_, args) => OnCommand(args)) { HelpMessage = "Ouvre les réglages. « /jolieauras degats » : affiche ou cache le journal de combat. « /jolieauras jobs » : le panneau des jobs. « /jolieauras alea » : la liste des ALÉA." });
        Commands.AddHandler(ShortCommand, new CommandInfo((_, args) => OnCommand(args)) { HelpMessage = "Ouvre les réglages (raccourci). « /ja degats » : affiche ou cache le journal de combat. « /ja jobs » : le panneau des jobs. « /ja alea » : la liste des ALÉA." });
        PluginInterface.UiBuilder.Draw += Draw;
        PluginInterface.UiBuilder.OpenConfigUi += Open;
        PluginInterface.UiBuilder.OpenMainUi += Open;
    }

    private Config LoadConfig()
    {
        var config = PluginInterface.GetPluginConfig() as Config ?? ImportOldConfig();
        var fresh = config == null;
        config ??= new Config { Version = 10 };

        if (!fresh && config.Version < 2)
        {
            // La poignée et le bouton + ne comptent plus dans la disposition : les icônes gardent leur place.
            foreach (var group in config.Groups)
                group.Position += (Overlay.BoxSize(group, group.Entries.Count + 2) - Overlay.BoxSize(group, Math.Max(group.Entries.Count, 1))) / 2;
        }

        if (config.Profiles.Count == 0)
        {
            // Les groupes déjà créés passent dans un profil « Défaut » ; sinon un seul groupe vide.
            var groups = config.Groups.Count > 0 ? config.Groups : new List<Group> { Group.Create("Groupe 1", 0) };
            var profile = new Profile { Name = "Défaut", Groups = groups };
            config.Profiles.Add(profile);
            config.DefaultProfile = profile.Key;
            config.Groups = new List<Group>();
        }

        config.Tiers ??= Config.DefaultTiers();
        // Potion : l'ancienne surbrillance bleue, mise d'office, prend la couleur du jeu.
        foreach (var act in config.Potion?.Entries.SelectMany(e => e.Rules).SelectMany(r => r.Then) ?? Enumerable.Empty<IconAct>())
            if (act.Type == ActType.Glow && act.Color == new System.Numerics.Vector4(0.35f, 0.8f, 1f, 1f)) act.Color = System.Numerics.Vector4.One;
        // Cyan d'origine de la version 0.28.126, jamais choisi à la main : il prend la couleur du plugin.
        if (config.StripColor == new System.Numerics.Vector4(0.15f, 0.82f, 0.93f, 1f)) config.StripColor = Ui.StripDefault;
        if (config.Version < 4)
        {
            // Couleurs du coût en mana relevées sur la barre d'action du jeu.
            config.CostColor = Config.DefaultCostColor;
            config.CostLackColor = Config.DefaultCostLack;
        }

        if (config.Version < 5 && config.FadeOnCooldown)
        {
            // La transparence se règle maintenant icône par icône : celles qui existent gardent l'ancien réglage.
            foreach (var entry in config.Profiles.SelectMany(p => p.Groups).SelectMany(g => g.Entries))
            {
                entry.Fade = true;
                entry.FadeAlpha = config.FadeAlpha;
            }
        }

        // Boutons Métamorphose et Maléfice, retirés avec eux de Jolie-Miroir.
        foreach (var bar in config.InfoBars.Bars) bar.Slots.RemoveAll(s => s is "b:sorciere" or "b:malefice");

        // Une barre se place dans « Position » : celles qui utilisaient « Attacher à » restent où elles sont.
        foreach (var id in config.Links?.Keys.Where(k => k.StartsWith("b:")).ToList() ?? new()) config.Links!.Remove(id);

        // Le plugin passe du jaune au rose, une seule fois : une autre couleur choisie à la main est gardée.
        if (config.Version < 6 && config.StripColor is { X: > 0.99f, Y: > 0.69f and < 0.77f, Z: < 0.13f }) config.StripColor = Ui.StripDefault;
        // Le rose vif de la version 0.28.152 devient le rose poudré.
        if (config.Version < 7 && config.StripColor is { X: > 0.99f, Y: > 0.43f and < 0.44f, Z: > 0.677f and < 0.687f }) config.StripColor = Ui.StripDefault;

        // Du rose poudré à la lavande, et du presque noir au gris : seulement les couleurs jamais changées à la main.
        if (config.Version < 8)
        {
            if (Near(config.StripColor, new(0.89f, 0.604f, 0.706f, 1f))) config.StripColor = Ui.StripDefault;
            if (Near(config.WindowColor, new(0.022f, 0.025f, 0.047f, 0.98f))) config.WindowColor = Ui.BackDefault;
        }

        // Le vert sauge de la version 0.28.183 aussi.
        if (config.Version < 9 && Near(config.StripColor, new(0.686f, 0.718f, 0.581f, 1f))) config.StripColor = Ui.StripDefault;
        if (config.Version < 9) Log.Information($"Blanc cassé : {InkMove.Run(config)} textes changés");

        // Groupes créés avant la 0.28.185 et jamais déplacés : ils étaient restés dans un coin.
        if (config.Version < 10)
            foreach (var group in config.Profiles.SelectMany(p => p.Groups))
                if (group is { AutoPlace: false, Parent: null, DelvAnchor: 0 } && group.Position == new System.Numerics.Vector2(500, 400) && config.Links?.Keys.Any(k => k.Contains(group.Key.ToString())) != true)
                    (group.AutoPlace, group.Centered, group.IconSize) = (true, true, group.IconSize == 46 ? 50 : group.IconSize);

        // De la lavande au lilas, et du gris au bleu nuit : seulement les couleurs jamais changées à la main.
        if (config.Version < 11)
        {
            if (Near(config.StripColor, new(0xB7 / 255f, 0x9C / 255f, 0xED / 255f, 1f))) config.StripColor = Ui.StripDefault;
            if (Near(config.WindowColor, new(0.129f, 0.129f, 0.129f, 0.98f))) config.WindowColor = Ui.BackDefault;
        }

        // Le vert des versions 0.28.186 et 0.28.187 aussi.
        if (config.Version < 12 && Near(config.StripColor, new(0.37f, 0.88f, 0.54f, 1f))) config.StripColor = Ui.StripDefault;

        config.Version = 12;
        PluginInterface.SavePluginConfig(config);
        return config;
    }

    private static bool Near(System.Numerics.Vector4 a, System.Numerics.Vector4 b) => (a - b).Length() < 0.004f;

    // Reprend la configuration des anciens noms du plugin (JolieAura, PistoAuras).
    private static Config? ImportOldConfig()
    {
        foreach (var oldName in new[] { "JolieAura", "PistoAuras" })
        {
            try
            {
                var folder = PluginInterface.ConfigDirectory.Parent;
                var file = folder == null ? string.Empty : Path.Combine(folder.FullName, oldName + ".json");
                if (!File.Exists(file)) continue;

                // Le fichier cite les types par leur ancien nom : on le met à jour avant de le lire.
                var text = System.Text.RegularExpressions.Regex.Replace(File.ReadAllText(file), oldName + "(?!s)", "JolieAuras");
                if (oldName == "JolieAura") text = text.Replace("JolieAurass", "JolieAuras");
                var settings = new JsonSerializerSettings
                {
                    TypeNameHandling = TypeNameHandling.Objects,
                    ObjectCreationHandling = ObjectCreationHandling.Replace,
                };
                var config = JsonConvert.DeserializeObject<Config>(text, settings);
                if (config != null) return config;
            }
            catch (Exception exception)
            {
                Log.Warning(exception, $"Impossible de reprendre la configuration de {oldName}.");
            }
        }

        return null;
    }

    // Après « Annuler » : les profils ont été relus, il faut reprendre celui du personnage.
    internal void RefreshProfile() => ResolveProfile();

    // Le profil suit le personnage connecté ; sans choix, c'est le profil par défaut.
    private void ResolveProfile()
    {
        var id = ContentId();
        Profile? found = null;
        if (id != 0 && Config.Assignments.TryGetValue(id, out var key))
            found = Config.Profiles.FirstOrDefault(p => p.Key == key);
        found ??= Config.Profiles.FirstOrDefault(p => p.Key == Config.DefaultProfile) ?? Config.Profiles[0];

        Profile = found;
        CharacterId = id;

        if (id != 0 && Objects.LocalPlayer is { } player)
        {
            var name = player.Name.TextValue;
            if (!Config.Characters.TryGetValue(id, out var known) || known != name)
            {
                Config.Characters[id] = name;
                Save();
            }
        }
    }

    private static unsafe ulong ContentId()
    {
        var state = PlayerState.Instance();
        return state == null ? 0 : state->ContentId;
    }

    // Le personnage connecté utilise désormais ce profil.
    public void Assign(Profile profile)
    {
        if (CharacterId != 0) Config.Assignments[CharacterId] = profile.Key;
        else Config.DefaultProfile = profile.Key;
        Profile = profile;
        Save();
    }

    public void Save()
    {
        saveAt = 0;
        PluginInterface.SavePluginConfig(Config);
    }

    // Pendant un réglage à la souris : tout le fichier était réécrit à chaque image. Une seule fois, une demi-seconde après le dernier changement.
    private long saveAt;
    public void SaveSoon() => saveAt = Environment.TickCount64 + 500;

    public void ToggleJobPanel() => jobPanel.Toggle();

    public CooldownBook Cooldowns => overlay.Cooldowns;
    internal Overlay Display => overlay;
    public string MeterStatus => overlay.MeterStatus;
    internal (System.Numerics.Vector2 Min, System.Numerics.Vector2 Max, float Name) PreviewPlate(System.Numerics.Vector2 foot, bool target, bool fighting, float fit) => overlay.PreviewPlate(foot, target, fighting, fit);

    private void Open() => Settings.Reopen();

    // « degats » (ou « dps ») : affiche ou cache le journal de combat ; sinon les réglages.
    private void OnCommand(string args)
    {
        var word = args.Trim().ToLowerInvariant();
        if (word is "degats" or "dégâts" or "dps" or "journal")
        {
            Config.MeterHidden = !Config.MeterHidden;
            Save();
            return;
        }

        if (word is "jobs" or "job")
        {
            jobPanel.Toggle();
            return;
        }

        if (word is "alea" or "aléa" or "aleas" or "aléas")
        {
            Config.FateList = !Config.FateList;
            Save();
            return;
        }

        Open();
    }

    private void Draw()
    {
        if (!warmup.Ready || !Fonts.Settled) return;
        Fonts.Tick();
        var clock = shown ? null : System.Diagnostics.Stopwatch.StartNew();
        ResolveProfile();
        Ui.StripColor = Config.StripColor;
        Ui.Cream = Config.WindowTextColor;
        Ui.TitleColor = Config.WindowTitleColor;
        Ui.BackColor = Config.WindowColor;
        Theme.Apply(); // celui de Jolie-UI, s'il est là
        Addons.Read();
        try
        {
            hotbars.Update(Config);
            overlay.Draw();
        }
        finally
        {
            Addons.Forget();
        }

        Theme.Own(Config.StripColor);
        Settings.Draw();
        Theme.Apply();
        jobPanel.Draw();
        Escape.Draw();
        if (saveAt != 0 && Environment.TickCount64 >= saveAt) Save();
        if (clock == null) return;
        shown = true;
        Log.Information($"Préparé en {warmup.Took} ms, première image en {clock.ElapsedMilliseconds} ms");
    }

    public void Dispose()
    {
        PluginInterface.UiBuilder.Draw -= Draw;
        PluginInterface.UiBuilder.OpenConfigUi -= Open;
        PluginInterface.UiBuilder.OpenMainUi -= Open;
        Commands.RemoveHandler(Command);
        Commands.RemoveHandler(ShortCommand);
        FlyLink.Dispose();
        journalLink.Dispose();
        Theme.Stop();
        Jobs.Stop();
        Weave.Stop();
        Signs.Stop();
        warmup.Dispose();
        FrostInstaller.Stop();
        overlay.Dispose();
        Settings.Dispose();
        jobPanel.Dispose();
        hotbars.Dispose();
        messages.Dispose();
        selfGlow.Dispose();
        dodgeSound.Dispose();
        Fonts.Close();
        Save();
    }
}
