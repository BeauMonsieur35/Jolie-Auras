using System.Reflection;
using Newtonsoft.Json;

namespace JolieAuras;

// Bas de la fenêtre de réglages : « Annuler » et « Page par défaut ».
public sealed partial class SettingsWindow
{
    private static readonly JsonSerializerSettings UndoJson = new() { ObjectCreationHandling = ObjectCreationHandling.Replace };
    private static readonly PropertyInfo[] Stored = typeof(Config).GetProperties(BindingFlags.Public | BindingFlags.Instance)
        .Where(p => p.CanRead && p.CanWrite && p.Name is not (nameof(Config.Version) or nameof(Config.Locked)) && p.GetCustomAttribute<JsonIgnoreAttribute>() == null).ToArray();

    private const int UndoMax = 30;
    private Dictionary<string, string>? settled; // les réglages tels qu'ils étaient avant le changement en cours
    private readonly List<Dictionary<string, string>> history = new(); // ce qu'il faut remettre, du plus ancien au plus récent
    private long settleAt; // 0 : rien n'a changé depuis

    private Dictionary<string, string> Snapshot() => Stored.ToDictionary(p => p.Name, p => JsonConvert.SerializeObject(p.GetValue(Config), UndoJson));

    // À chaque ouverture de la fenêtre : on repart des réglages du moment.
    private void StartUndo()
    {
        history.Clear();
        settleAt = 0;
        settled = Snapshot();
    }

    // Un curseur qu'on glisse ne compte que pour un changement : on attend qu'il soit lâché.
    private void WatchUndo()
    {
        if (touched) settleAt = Environment.TickCount64 + 600;
        if (settleAt == 0 || Environment.TickCount64 < settleAt || Dalamud.Bindings.ImGui.ImGui.IsMouseDown(Dalamud.Bindings.ImGui.ImGuiMouseButton.Left)) return;
        Settle();
    }

    private void Settle()
    {
        settleAt = 0;
        var now = Snapshot();
        if (settled != null)
        {
            var changed = settled.Where(p => now[p.Key] != p.Value).ToDictionary(p => p.Key, p => p.Value);
            if (changed.Count > 0) history.Add(changed);
            if (history.Count > UndoMax) history.RemoveAt(0);
        }

        settled = now;
    }

    private bool CanUndo => history.Count > 0 || settleAt != 0;

    private void UndoLast()
    {
        if (settleAt != 0) Settle();
        if (history.Count == 0) return;
        var last = history[^1];
        history.RemoveAt(history.Count - 1);
        foreach (var property in Stored)
            if (last.TryGetValue(property.Name, out var json)) property.SetValue(Config, JsonConvert.DeserializeObject(json, property.PropertyType, UndoJson));
        // Les retours en arrière de la page Général visent des objets remplacés.
        undo.Clear();
        plugin.RefreshProfile();
        settled = Snapshot();
        plugin.SaveSoon();
    }

    // --- Page par défaut : les réglages de la page ouverte, sauf son interrupteur et sa place à l'écran.
    private static object? StartOf(string page, int tab)
    {
        var fresh = new Config();
        return page switch
        {
            TimerPage => tab == 0 ? fresh.CastBar : tab == 1 ? fresh.TargetCast : fresh.GcdBar,
            ReadyPage => tab == 1 ? fresh.LastCast : fresh.SpellReady,
            AllFramesPage => new FrameShared(),
            "Joueur" => UnitFrameConfig.StyledPlayer(),
            "Cible" => UnitFrameConfig.StyledTarget(),
            "Cible de la cible" => UnitFrameConfig.StyledTargetTarget(),
            "Groupe" => PartyFrameConfig.Styled(),
            "Alliance 1" => fresh.AllianceOne,
            "Alliance 2" => fresh.AllianceTwo,
            "Focalisation" => fresh.FocusFrame,
            "Liste d'inimitié" => fresh.EnemyList,
            "Buffs et débuffs" => fresh.Auras,
            "Cooldown tracker" => fresh.Cooldowns,
            "Nameplates" => fresh.Nameplates,
            "Noms" => fresh.People,
            "Barre d'expérience" => fresh.ExpBar,
            "Chronologie des boss" => fresh.BossBars,
            ShamePage => fresh.DodgeSound,
            ProcPage => fresh.ProcAuras,
            AimedPage => fresh.AimedCasts,
            SourcePage => fresh.ItemSource,
            ComfortPage => fresh.SelfGlow,
            "Messages du jeu" => fresh.Messages,
            _ => null,
        };
    }

    private object? NowOf(string page, int tab) => page switch
    {
        TimerPage => TimerOf(tab),
        ReadyPage => tab == 1 ? Config.LastCast : Config.SpellReady,
        AllFramesPage => Config.AllFrames ??= new FrameShared(),
        "Joueur" => Config.PlayerFrame,
        "Cible" => Config.TargetFrame,
        "Cible de la cible" => Config.TargetTargetFrame,
        "Groupe" => Config.PartyFrames,
        "Alliance 1" => Config.AllianceOne,
        "Alliance 2" => Config.AllianceTwo,
        "Focalisation" => Config.FocusFrame,
        "Liste d'inimitié" => Config.EnemyList,
        "Buffs et débuffs" => Config.Auras,
        "Cooldown tracker" => Config.Cooldowns,
        "Nameplates" => Config.Nameplates,
        "Noms" => Config.People,
        "Barre d'expérience" => Config.ExpBar,
        "Chronologie des boss" => Config.BossBars,
        ShamePage => Config.DodgeSound,
        ProcPage => Config.ProcAuras,
        AimedPage => Config.AimedCasts,
        SourcePage => Config.ItemSource,
        ComfortPage => Config.SelfGlow,
        "Messages du jeu" => Config.Messages,
        _ => null,
    };

    // Pages dont les réglages sont rangés directement dans la configuration.
    private static Func<string, bool>? LooseOf(string page) => page switch
    {
        ComfortPage => n => n.StartsWith("CursorRing") && n != nameof(Config.CursorRing) || n is nameof(Config.RingBackColor) or nameof(Config.RingFlankColor) or nameof(Config.RingFrontColor) or nameof(Config.RingNoneColor)
            || n.StartsWith("Quest") && n is not (nameof(Config.QuestTeleport) or nameof(Config.QuestSay)),
        FatePage => n => n is nameof(Config.FateText) or nameof(Config.FateBare) or nameof(Config.FateBonusTint) or nameof(Config.FateBonusColor)
            or nameof(Config.FateAlpha) or nameof(Config.FateCombatOnly) or nameof(Config.FateCalmOnly),
        "Journal" => n => n.StartsWith("Meter") && n is not (nameof(Config.MeterEnabled) or nameof(Config.MeterHidden) or nameof(Config.MeterDefaultChecked) or nameof(Config.MeterMode)),
        "Textes flottants" => n => n.StartsWith("Fly") && n != nameof(Config.FlyEnabled),
        _ => null,
    };

    private bool HasDefault(PageInfo info) => LooseOf(info.Name) != null || NowOf(info.Name, TabOf(info)) != null;

    private void ResetPage(PageInfo info)
    {
        var tab = TabOf(info);
        if (LooseOf(info.Name) is { } loose) CopyStart(new Config(), Config, loose);
        // « QoL » a les deux : le curseur, et la surbrillance qui a sa propre configuration.
        if (StartOf(info.Name, tab) is { } start && NowOf(info.Name, tab) is { } now) CopyStart(start, now, _ => true);
        touched = true;
    }

    private static void CopyStart(object from, object to, Func<string, bool> which)
    {
        foreach (var property in to.GetType().GetProperties(BindingFlags.Public | BindingFlags.Instance))
        {
            if (!property.CanRead || !property.CanWrite || property.GetIndexParameters().Length > 0 || property.GetCustomAttribute<JsonIgnoreAttribute>() != null) continue;
            // Place à l'écran, interrupteur du module et élément du jeu masqué : gardés.
            if (property.PropertyType == typeof(System.Numerics.Vector2) || property.Name is "Enabled" or "HideGame" or "Worn" or "Common" or "Own" or "PlaceByJob" or "PlaceJob" or "CommonPlace" or "JobPlaces" or "CanLink" || !which(property.Name)) continue;
            if (from.GetType().GetProperty(property.Name) is { } source) property.SetValue(to, source.GetValue(from));
        }
    }
}
