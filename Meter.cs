using System.Globalization;
using Dalamud.Plugin.Ipc;
using Newtonsoft.Json.Linq;

namespace JolieAuras;

// Une ligne du compteur : un joueur (ou un familier, la Limite) du combat.
public sealed record MeterCombatant(
    string Name, string Job, float Damage, float Dps, float DamagePct, float CritPct, float DirectPct, float CritDirectPct,
    float Healed, float Hps, float HealedPct, float OverHealPct, float DamageTaken, int Deaths, string MaxHit);

// Un combat tel qu'IINACT le donne (mêmes calculs qu'ACT).
public sealed record MeterEncounter(
    string Title, string Duration, float Seconds, float Dps, float Damage, float Hps, float Healed, float DamageTaken, int Deaths,
    bool Active, IReadOnlyList<MeterCombatant> Combatants);

// Connexion à IINACT par IPC Dalamud : IINACT nous pousse les données de combat (« CombatData »).
public sealed class MeterClient : IDisposable
{
    private const string Receiver = "JolieAuras.MeterReceiver";
    private readonly ICallGateProvider<JObject, bool> provider;
    private readonly object sync = new();
    private readonly List<MeterEncounter> history = new();
    private MeterEncounter? current;
    private DateTime nextTry = DateTime.MinValue;

    public bool Connected { get; private set; }
    public string Status { get; private set; } = "Pas encore connecté";

    public MeterClient()
    {
        provider = Plugin.PluginInterface.GetIpcProvider<JObject, bool>(Receiver);
        provider.RegisterFunc(Receive);
    }

    public MeterEncounter? Current { get { lock (sync) return current; } }

    // Du plus récent au plus ancien.
    public List<MeterEncounter> History { get { lock (sync) return history.ToList(); } }

    // Appelé à chaque image : (re)connexion toutes les 5 secondes tant qu'IINACT ne répond pas.
    public void Update()
    {
        playerName = Plugin.Objects.LocalPlayer?.Name.TextValue ?? playerName;
        if (DateTime.UtcNow < nextTry) return;
        nextTry = DateTime.UtcNow.AddSeconds(5);
        if (Plugin.Objects.LocalPlayer == null) return;

        try
        {
            var listening = Plugin.PluginInterface.GetIpcSubscriber<bool>("IINACT.Server.Listening").InvokeFunc();
            if (!listening)
            {
                Connected = false;
                Status = "IINACT ne répond pas (pas lancé ?)";
                return;
            }

            if (Connected) return;
            if (!Plugin.PluginInterface.GetIpcSubscriber<string, bool>("IINACT.CreateSubscriber").InvokeFunc(Receiver))
            {
                Status = "IINACT refuse l'abonnement";
                return;
            }

            var subscribe = JObject.Parse("{\"call\":\"subscribe\",\"events\":[\"CombatData\"]}");
            Plugin.PluginInterface.GetIpcSubscriber<JObject, bool>("IINACT.IpcProvider." + Receiver).InvokeAction(subscribe);
            Connected = true;
            Status = "Connecté à IINACT";
        }
        catch
        {
            Connected = false;
            Status = "IINACT introuvable (installé et activé ?)";
        }
    }

    // Reçu sur le fil d'IINACT : lecture rapide, puis remplacement du combat en cours.
    private bool Receive(JObject data)
    {
        try
        {
            if (data["type"]?.ToString() != "CombatData") return true;
            var encounter = Parse(data);
            if (encounter == null) return true;

            lock (sync)
            {
                // Un nouveau combat commence : le précédent part dans l'historique.
                if (current != null && (encounter.Seconds + 1 < current.Seconds || encounter.Title != current.Title && current.Seconds > 0))
                    Archive(current);
                current = encounter;
                if (!encounter.Active) Archive(encounter);
            }

        }
        catch (Exception e)
        {
            Plugin.Log.Warning(e, "Données de combat d'IINACT illisibles");
        }

        return true;
    }

    private void Archive(MeterEncounter encounter)
    {
        if (encounter.Combatants.Count == 0) return;
        if (history.Count > 0 && history[0].Title == encounter.Title && Math.Abs(history[0].Seconds - encounter.Seconds) < 2) return;
        history.Insert(0, encounter with { Active = false });
        if (history.Count > 20) history.RemoveAt(history.Count - 1);
    }

    private static float Num(JToken? token)
    {
        var text = token?.ToString().Replace("%", "").Replace(",", ".").Trim() ?? "";
        return float.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var value) && !float.IsNaN(value) && !float.IsInfinity(value) ? value : 0;
    }

    private static volatile string playerName = "";

    private static MeterEncounter? Parse(JObject data)
    {
        if (data["Encounter"] is not JObject enc || data["Combatant"] is not JObject list) return null;
        // Nom du joueur lu sur le fil principal (Update) : la table des objets ne se lit pas depuis le fil d'IINACT.
        var me = playerName;
        var combatants = new List<MeterCombatant>();
        foreach (var property in list.Properties())
        {
            if (property.Value is not JObject c) continue;
            var name = c["name"]?.ToString() ?? property.Name;
            if (name == "YOU") name = me.Length > 0 ? me : name;
            var hits = Num(c["hits"]);
            float Pct(string count, string fallback) => hits > 0 ? Num(c[count]) / hits * 100 : Num(c[fallback]);
            combatants.Add(new MeterCombatant(
                name, (c["Job"]?.ToString() ?? "").ToUpperInvariant(),
                Num(c["damage"]), Num(c["encdps"]), Num(c["damage%"]),
                Pct("crithits", "crithit%"), Pct("DirectHitCount", "DirectHitPct"), Pct("CritDirectHitCount", "CritDirectHitPct"),
                Num(c["healed"]), Num(c["enchps"]), Num(c["healed%"]), Num(c["OverHealPct"]),
                Num(c["damagetaken"]), (int)Num(c["deaths"]), c["maxhit"]?.ToString() ?? ""));
        }

        var duration = enc["duration"]?.ToString() ?? "00:00";
        var seconds = 0f;
        foreach (var part in duration.Split(':')) seconds = seconds * 60 + Num(part);
        var active = !bool.TryParse(data["isActive"]?.ToString(), out var isActive) || isActive;

        return new MeterEncounter(
            enc["title"]?.ToString() ?? "Combat", duration, seconds,
            Num(enc["encdps"]), Num(enc["damage"]), Num(enc["enchps"]), Num(enc["healed"]), Num(enc["damagetaken"]),
            (int)Num(enc["deaths"]), active, combatants);
    }

    public void Dispose()
    {
        provider.UnregisterFunc();
        if (!Connected) return;
        try { Plugin.PluginInterface.GetIpcSubscriber<string, bool>("IINACT.Unsubscribe").InvokeFunc(Receiver); }
        catch { /* IINACT déjà déchargé */ }
    }
}
