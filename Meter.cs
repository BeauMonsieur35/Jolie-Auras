using System.Numerics;
using Dalamud.Hooking;
using FFXIVClientStructs.FFXIV.Client.Game.Character;
using FFXIVClientStructs.FFXIV.Client.Game.Object;
using System.Globalization;
using Dalamud.Plugin.Ipc;
using Newtonsoft.Json.Linq;

namespace JolieAuras;

// Une ligne du compteur : un joueur (ou un familier, la Limite) du combat.
public sealed record MeterCombatant(
    string Name, string Job, float Damage, float Dps, float DamagePct, float CritPct, float DirectPct, float CritDirectPct,
    float Healed, float Hps, float HealedPct, float OverHealPct, float DamageTaken, int Deaths, string MaxHit,
    float DamageShield = -1) // boucliers selon IINACT ; -1 quand il ne les envoie pas
{
    // Oublié par IINACT depuis son dernier envoi : ses chiffres sont les derniers connus.
    public bool Held { get; init; }
}

// Un combat tel qu'IINACT le donne (mêmes calculs qu'ACT).
public sealed record MeterEncounter(
    string Title, string Duration, float Seconds, float Dps, float Damage, float Hps, float Healed, float DamageTaken, int Deaths,
    bool Active, IReadOnlyList<MeterCombatant> Combatants)
{
    // Heure de fin (combats de l'historique) : sert à retrouver le même combat dans le journal détaillé.
    public DateTime EndedAt { get; init; }
    // Passage en instance où il a eu lieu (0 : hors instance) : le bouton « Total » additionne ceux du dernier passage.
    public int Visit { get; init; }
    // Un numéro par combat : le même d'un envoi d'IINACT à l'autre, et après une interphase.
    public int Fight { get; init; }
    public string Place { get; init; } = "";
}

// Connexion à IINACT par IPC Dalamud : IINACT nous pousse les données de combat (« CombatData »).
// Un coup lu dans le jeu : lanceur, cible, action, dégâts, critique, coup direct.
public readonly record struct MeterHit(uint CasterId, bool FromPet, uint TargetId, uint ActionId, byte ActionType, uint Damage, bool Crit, bool Direct, bool Heal = false);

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
        phase.Listen();
        StartEffectHook();
        StartTickHook();
    }

    public MeterEncounter? Current { get { lock (sync) return current; } }

    // Bouton « effacer » : le combat affiché disparaît (il reste dans l'historique s'il était fini).
    private DateTime? clearedAt;
    private DateTime lastHit = DateTime.MinValue;

    public void Clear()
    {
        lock (sync)
        {
            clearedAt = DateTime.UtcNow;
            current = null;
            before = null;
        }
    }

    // Efface tout le journal : l'affichage et l'historique.
    public void ClearAll()
    {
        Clear();
        lock (sync)
        {
            history.Clear();
        }
    }

    // Un combat avec les joueurs qu'IINACT a oubliés (voir MeterFill). Fil principal seulement ; refait quatre fois par seconde au plus.
    private readonly Dictionary<MeterEncounter, (DateTime Until, MeterEncounter Full)> full = new(ReferenceEqualityComparer.Instance);

    public MeterEncounter Complete(MeterEncounter encounter)
    {
        var now = DateTime.UtcNow;
        if (full.TryGetValue(encounter, out var kept) && now < kept.Until) return kept.Full;
        if (full.Count > 300) full.Clear();
        var result = encounter;
        if (!Plugin.ClientState.IsPvP)
        {
            var index = encounter.EndedAt == default ? -1 : Book.FightAt(encounter.EndedAt);
            var fight = index >= 0 ? Book.History[index] : null;
            // Hors instance, le journal lit aussi les passants : seuls les membres du groupe sont ajoutés.
            var party = encounter.Visit == 0 ? PartyNames() : null;
            result = MeterFill.Complete(encounter, fight?.Players ?? Book.Players, fight?.Totals ?? Book.Totals,
                p => Plugin.DataManager.GetExcelSheet<Lumina.Excel.Sheets.ClassJob>(Dalamud.Game.ClientLanguage.English).TryGetRow(p.Job, out var row) && p.Job != 0
                    ? row.Abbreviation.ExtractText().ToUpperInvariant() : "",
                name => party == null || party.Contains(name));
            // Combat en cours : un joueur affiché ne disparaît plus, même si le journal et IINACT ne s'accordent plus un instant.
            if (encounter.EndedAt == default)
            {
                result = shownHold.Keep(result, encounter.Fight != shownFight, Book.IsEnemy);
                shownFight = encounter.Fight;
            }
        }

        // Un vieux combat ne change plus.
        var old = encounter.EndedAt != default && (DateTime.Now - encounter.EndedAt).TotalSeconds > 30;
        full[encounter] = (now.AddSeconds(old ? 30 : 0.25), result);
        return result;
    }

    private readonly MeterHold shownHold = new();
    private int shownFight;

    private static unsafe HashSet<string> PartyNames()
    {
        var names = new HashSet<string>();
        if (playerName.Length > 0) names.Add(playerName);
        var manager = FFXIVClientStructs.FFXIV.Client.Game.Group.GroupManager.Instance();
        if (manager == null) return names;
        var group = manager->GetGroup(false);
        for (var i = 0; i < Math.Min((int)group->MemberCount, group->PartyMembers.Length); i++) names.Add(group->PartyMembers[i].NameString);
        return names;
    }

    // Bouton « Total » : tous les combats de la dernière instance additionnés (dégâts, soins, subis), celui en cours compris.
    // Null si aucun combat en instance n'est connu.
    // DPS et HPS sur la durée cumulée des combats ; pourcentages recalculés ; taux de critique pondérés par les dégâts.
    public MeterEncounter? TotalEncounter()
    {
        List<MeterEncounter> parts;
        lock (sync)
        {
            parts = history.ToList();
            if (current is { Active: true } live)
                parts.Add(live);
        }

        var visit = parts.Count > 0 ? parts.Max(p => p.Visit) : 0;
        if (visit == 0) return null;
        parts.RemoveAll(p => p.Visit != visit);
        return Combine(parts.Select(Complete).ToList(), $"{parts[0].Place} ({parts.Count} combat{(parts.Count > 1 ? "s" : "")})", false);
    }

    // Plusieurs combats additionnés.
    private static MeterEncounter Combine(List<MeterEncounter> parts, string title, bool active)
    {
        var seconds = parts.Sum(p => p.Seconds);
        var rows = parts.SelectMany(p => p.Combatants.Select(c => (Part: p, Row: c))).GroupBy(x => x.Row.Name).Select(g =>
        {
            var damage = g.Sum(x => x.Row.Damage);
            var healed = g.Sum(x => x.Row.Healed);
            float Weighted(Func<MeterCombatant, float> pick, Func<MeterCombatant, float> weight)
            {
                var total = g.Sum(x => weight(x.Row));
                return total > 0 ? g.Sum(x => pick(x.Row) * weight(x.Row)) / total : 0;
            }

            return new MeterCombatant(
                g.Key, g.Select(x => x.Row.Job).LastOrDefault(j => j.Length > 0) ?? "",
                damage, seconds > 0 ? damage / seconds : 0, 0,
                Weighted(c => c.CritPct, c => c.Damage), Weighted(c => c.DirectPct, c => c.Damage), Weighted(c => c.CritDirectPct, c => c.Damage),
                healed, seconds > 0 ? healed / seconds : 0, 0, Weighted(c => c.OverHealPct, c => c.Healed),
                g.Sum(x => x.Row.DamageTaken), g.Sum(x => x.Row.Deaths), g.OrderByDescending(x => x.Row.Damage).Select(x => x.Row.MaxHit).FirstOrDefault(m => m.Length > 0) ?? "",
                g.Any(x => x.Row.DamageShield >= 0) ? g.Sum(x => Math.Max(0, x.Row.DamageShield)) : -1)
            { Held = g.Any(x => x.Row.Held) || g.All(x => x.Part != parts[^1]) };
        }).ToList();

        var totalDamage = rows.Sum(r => r.Damage);
        var totalHealed = rows.Sum(r => r.Healed);
        rows = rows.Select(r => r with { DamagePct = totalDamage > 0 ? r.Damage / totalDamage * 100f : 0, HealedPct = totalHealed > 0 ? r.Healed / totalHealed * 100f : 0 })
            .OrderByDescending(r => r.Damage).ToList();

        var span = TimeSpan.FromSeconds(seconds);
        return new MeterEncounter(
            title, span.TotalHours >= 1 ? span.ToString(@"h\:mm\:ss") : span.ToString(@"mm\:ss"), seconds,
            seconds > 0 ? totalDamage / seconds : 0, totalDamage, seconds > 0 ? totalHealed / seconds : 0, totalHealed,
            rows.Sum(r => r.DamageTaken), rows.Sum(r => r.Deaths), active, rows);
    }

    // Du plus récent au plus ancien.
    public List<MeterEncounter> History { get { lock (sync) return history.ToList(); } }

    // Appelé à chaque image : (re)connexion toutes les 5 secondes tant qu'IINACT ne répond pas.
    public void Update()
    {
        playerName = Plugin.Objects.LocalPlayer?.Name.TextValue ?? playerName;
        FindServer();
        // Ticks lus dans les lignes d'ACT : transmis ici, sur le fil principal.
        actLines.MyId = Plugin.Objects.LocalPlayer?.EntityId ?? 0;
        while (actLines.TryDequeue(out var line)) ActTick?.Invoke(line.Target, line.Source, line.Heal, line.Amount, line.Status);
        // Journal détaillé : les lignes d'ACT sont additionnées pendant le combat.
        // À terre pendant que le groupe se bat encore : c'est toujours le même combat.
        var fighting = Plugin.Condition[Dalamud.Game.ClientState.Conditions.ConditionFlag.InCombat]
                       || (Book.InCombat && Current?.Active == true && Plugin.Condition[Dalamud.Game.ClientState.Conditions.ConditionFlag.Unconscious]);
        phase.Update();
        Book.SetCombat(fighting, Current?.Active == true, phase);
        while (actLines.TryDequeueLine(out var raw)) Book.Process(raw);
        if (Current is { } shownEncounter) Book.SetTotals(shownEncounter);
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
            var type = data["type"]?.ToString();
            if (type != "CombatData") return true;
            var encounter = Parse(data);
            if (encounter == null) return true;

            lock (sync)
            {
                encounter = hold.Keep(encounter, encounter.Active && (!lastActive || encounter.Seconds < lastSeconds - 3), Book.IsEnemy);
                // Effacé : plus rien ne s'affiche tant qu'un nouveau combat n'a pas commencé (combat actif et un coup porté depuis).
                if (clearedAt is { } at)
                {
                    if (!encounter.Active || lastHit <= at) return true;
                    clearedAt = null;
                }
                // Nouveau combat : il appartient à l'instance où il commence, même si sa fin arrive après la sortie.
                if (current == null || (encounter.Active && (!lastActive || encounter.Seconds < lastSeconds - 3)))
                {
                    // Même boss après une interphase : IINACT repart de zéro, on ajoute la suite à ce qui précède.
                    before = current is { Combatants.Count: > 0 } && phase.Continues(fightPhase) ? current : null;
                    if (before == null) ((startVisit, startPlace), fightNumber) = (Book.Place, fightNumber + 1);
                    else if (archived != null) history.Remove(archived);
                    (archived, ended, fightPhase) = (null, false, 0);
                }

                (lastActive, lastSeconds) = (encounter.Active, encounter.Seconds);
                if (encounter.Active) fightPhase = phase.Fought;
                if (before != null) encounter = Combine(new List<MeterEncounter> { before, encounter }, encounter.Title, encounter.Active);
                encounter = encounter with { Visit = startVisit, Place = startPlace, Fight = fightNumber };
                current = encounter;
                // Combat fini : il part dans l'historique.
                if (!encounter.Active)
                {
                    Archive(encounter);
                    ended = true;
                }
            }

        }
        catch (Exception e)
        {
            Plugin.Log.Warning(e, "Données de combat d'IINACT illisibles");
        }

        return true;
    }



    // Affrontement de boss en cours, et ce qui en a déjà été compté avant une interphase.
    private readonly BossPhase phase = new();
    private MeterEncounter? before, archived;
    private readonly MeterHold hold = new();
    private int fightPhase;
    private bool lastActive;
    private float lastSeconds;

    // Combat fini, en attente du suivant (jusqu'au premier coup).
    private volatile bool ended;
    private int startVisit, fightNumber;
    private string startPlace = "";

    private void Archive(MeterEncounter encounter)
    {
        if (encounter.Combatants.Count == 0) return;
        var snapshot = encounter with { Active = false, EndedAt = DateTime.Now };
        // Même combat déjà rangé (renvoyé ou renommé par IINACT) : mis à jour au lieu d'en ajouter un.
        if (history.Count > 0 && Math.Abs(history[0].Seconds - encounter.Seconds) < 3 && (history[0].Title == encounter.Title || ended))
            history[0] = snapshot with { EndedAt = history[0].EndedAt, Visit = history[0].Visit, Place = history[0].Place };
        else history.Insert(0, snapshot);
        archived = history[0];
        // 20 combats gardés, plus tous ceux de la dernière instance (100 au plus) pour que « Total » soit complet.
        var latest = history.Max(h => h.Visit);
        for (var i = history.Count - 1; i >= 20; i--)
            if (i >= 100 || latest == 0 || history[i].Visit != latest) history.RemoveAt(i);
    }

    private static float Num(JToken? token)
    {
        var text = token?.ToString().Replace("%", "").Replace(",", ".").Trim() ?? "";
        return float.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var value) && !float.IsNaN(value) && !float.IsInfinity(value) ? value : 0;
    }

    private static volatile string playerName = "";
    private static bool shieldLogged;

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
            // Bouclier : le nom du champ varie selon la version (casse, « DamageShield »...) ; on prend le premier champ dont le nom contient « shield ».
            var shieldToken = c.Properties().FirstOrDefault(p => p.Name.Contains("shield", StringComparison.OrdinalIgnoreCase))?.Value;
            if (!shieldLogged)
            {
                shieldLogged = true;
                Plugin.Log.Information("Champs envoyés par IINACT : " + string.Join(", ", c.Properties().Select(p => p.Name)));
            }

            combatants.Add(new MeterCombatant(
                name, (c["Job"]?.ToString() ?? "").ToUpperInvariant(),
                Num(c["damage"]), Num(c["encdps"]), Num(c["damage%"]),
                Pct("crithits", "crithit%"), Pct("DirectHitCount", "DirectHitPct"), Pct("CritDirectHitCount", "CritDirectHitPct"),
                Num(c["healed"]), Num(c["enchps"]), Num(c["healed%"]), Num(c["OverHealPct"]),
                Num(c["damagetaken"]), (int)Num(c["deaths"]), c["maxhit"]?.ToString() ?? "",
                shieldToken != null ? Num(shieldToken) : -1));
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


    // ---- Coups et soins : lus directement dans le jeu, à chaque effet d'action reçu du serveur (textes flottants). ----
    // (IINACT ne transmet pas les lignes du journal par IPC.)
    private Hook<ActionEffectHandler.Delegates.Receive>? effectHook;

    // Chaque coup porté à un ennemi par un joueur ou son familier (pour les dégâts flottants).
    public static event Action<MeterHit>? Hit;
    // Toute action lancée (lanceur, identifiant) : sert au suivi des boucliers.
    // Lignes d'IINACT sur les ennemis et les messages du jeu ; faux quand IINACT n'est pas là : on lit le jeu directement.
    public static event Action<string[]>? EnemyLine;
    public static bool FromAct { get; private set; }
    public static event Action<uint, uint>? ActionUsed;
    // Soin annoncé par le jeu, avant qu'il s'ajoute aux PV : lanceur, action, cible, montant, critique.
    public static event Action<uint, uint, uint, uint, bool>? HealSeen;
    // Coup d'un ennemi reçu par toi : action, dégâts ?, effets posés, personnes touchées en même temps.
    public static event Action<uint, bool, List<uint>, int>? Struck;
    // Tout le groupe est à terre : le combat recommence.
    public static event Action? Wiped;

    // Ticks de dégâts (DoT) et de soins (HoT) sur la durée : le jeu les envoie dans un paquet de contrôle d'acteur (catégorie 23).
    public static event Action<uint, uint, bool, uint, uint>? Tick; // cible, source, soin ?, montant, statut
    public static event Action<uint, uint, string>? Miss; // lanceur, cible, texte (« Invulnérable », « Raté »)
    // Mêmes ticks, lus dans les lignes de journal d'ACT (source = toi, vérifiée par ACT).
    public static event Action<uint, uint, bool, uint, uint>? ActTick; // cible, source, soin ?, montant, statut
    private readonly ActLines actLines = new();
    public string ActStatus => actLines.Status;
    // À part : la chronologie des boss marche aussi quand le journal est coupé.
    public void ReadEnemies()
    {
        FindServer();
        while (actLines.TryDequeueEnemy(out var line)) EnemyLine?.Invoke(line);
        FromAct = actLines.Connected;
    }

    public bool ActConnected => actLines.Connected;
    public void Need(bool journal, bool fights)
    {
        actLines.Need(journal, fights);
        if (!fights) FromAct = false;
    }

    // Adresse du serveur d'IINACT : le port peut être changé dans ses réglages. Sans réponse, on garde la dernière connue.
    private DateTime nextServer = DateTime.MinValue;

    private void FindServer()
    {
        if (actLines.Connected || DateTime.UtcNow < nextServer) return;
        nextServer = DateTime.UtcNow.AddSeconds(5);
        try
        {
            var port = Plugin.PluginInterface.GetIpcSubscriber<int>("IINACT.Server.Port").InvokeFunc();
            var ip = Plugin.PluginInterface.GetIpcSubscriber<string>("IINACT.Server.Ip").InvokeFunc();
            var ssl = Plugin.PluginInterface.GetIpcSubscriber<bool>("IINACT.Server.SslEnabled").InvokeFunc();
            actLines.Address = ActLines.At(ip, port, ssl);
        }
        catch { /* IINACT absent, ou trop ancien pour donner son adresse */ }
    }
    // Journal détaillé du combat en cours, d'après les lignes d'ACT.
    public ActBook Book { get; } = new();
    private Hook<FFXIVClientStructs.FFXIV.Client.Network.PacketDispatcher.Delegates.HandleActorControlPacket>? controlHook;

    private unsafe void StartTickHook()
    {
        try
        {
            controlHook = Plugin.GameInterop.HookFromAddress<FFXIVClientStructs.FFXIV.Client.Network.PacketDispatcher.Delegates.HandleActorControlPacket>(
                FFXIVClientStructs.FFXIV.Client.Network.PacketDispatcher.Addresses.HandleActorControlPacket.Value, OnActorControl);
            controlHook.Enable();
        }
        catch (Exception e)
        {
            Plugin.Log.Warning(e, "Lecture des DoT et HoT impossible");
        }
    }

    private void OnActorControl(uint entityId, uint category, uint p1, uint p2, uint p3, uint p4, uint p5, uint p6, uint p7, uint p8, GameObjectId targetId64, bool isReplay)
    {
        controlHook!.Original(entityId, category, p1, p2, p3, p4, p5, p6, p7, p8, targetId64, isReplay);
        try
        {
            // 23 : tick d'un effet sur la durée. p1 = statut, p2 = 3 dégâts / 4 soins, p3 = montant, p4 = source.

            if (category == 0x4000000F) Wiped?.Invoke();
            if (category != 23) return;
            if (p3 == 0) return;
            // Au-delà de 6, ce ne sont plus des PV : gain ou perte de PM (Rêve lucide…). Ce n'est ni un dégât ni un soin.
            if (p2 > 6) return;
            Tick?.Invoke(entityId, p4, p2 == 4, p3, p1);
        }
        catch (Exception e)
        {
            Plugin.Log.Verbose(e, "Tick illisible");
        }
    }

    private unsafe void StartEffectHook()
    {
        try
        {
            effectHook = Plugin.GameInterop.HookFromAddress<ActionEffectHandler.Delegates.Receive>(ActionEffectHandler.Addresses.Receive.Value, OnActionEffect);
            effectHook.Enable();
        }
        catch (Exception e)
        {
            Plugin.Log.Warning(e, "Lecture des compétences impossible");
        }
    }

    private unsafe void OnActionEffect(uint casterId, Character* caster, Vector3* targetPos, ActionEffectHandler.Header* header, ActionEffectHandler.TargetEffects* effects, GameObjectId* targets)
    {
        effectHook!.Original(casterId, caster, targetPos, header, effects, targets);
        try
        {
            if (header->ActionType == 1) ActionUsed?.Invoke(casterId, header->ActionId);
            if (Struck != null && header->ActionType == 1 && casterId >> 28 == 4 && Plugin.Objects.LocalPlayer is { } self)
                for (var t = 0; t < header->NumTargets && t < 32; t++)
                {
                    if (targets[t].ObjectId != self.EntityId) continue;
                    var struck = false;
                    var statuses = new List<uint>();
                    foreach (var effect in effects[t].Effects)
                        if (effect.Type is 3 or 5 or 6) struck = true;
                        else if (effect.Type == 0x0E) statuses.Add(effect.Value);
                    if (struck || statuses.Count > 0) Struck.Invoke(header->ActionId, struck, statuses, header->NumTargets);
                    break;
                }

            if (header->ActionType == 1 && HealSeen != null)
                for (var t = 0; t < header->NumTargets && t < 32; t++)
                {
                    uint healed = 0;
                    bool critical = false, hurt = false;
                    foreach (var effect in effects[t].Effects)
                    {
                        if (effect.Type is 3 or 5 or 6) hurt = true;
                        // 0x80 : l'effet revient au lanceur, pas à cette cible.
                        if (effect.Type != 4 || (effect.Param4 & 0x80) != 0) continue;
                        healed += (uint)(effect.Value + ((effect.Param4 & 0x40) != 0 ? effect.Param3 << 16 : 0));
                        critical |= (effect.Param1 & 0x20) != 0;
                    }

                    if (healed > 0 && !hurt) HealSeen.Invoke(casterId, header->ActionId, targets[t].ObjectId, healed, critical);
                }

            var damageOk = header->ActionType is 1 or 2; // dégâts : actions et objets seulement ; les soins passent quel que soit le type (ex. Kardia)
            // Attaque d'un ennemi sur un joueur : le combat suivant a commencé.
            if (ended && casterId >> 28 == 4 && header->ActionType == 1)
                for (var t = 0; t < header->NumTargets && t < 32; t++)
                    if (targets[t].ObjectId >> 28 == 1)
                        foreach (var effect in effects[t].Effects)
                            if (effect.Type is 3 or 5 or 6) ended = false;

            var player = Owner(casterId, out var pet);
            if (player == null) return;

            var actionId = header->ActionId;
            for (var t = 0; t < header->NumTargets && t < 32; t++)
            {
                if (targets[t].ObjectId >> 28 != 4)
                {
                    // Alliés : seulement les soins (type 4), pour les soins flottants.
                    foreach (var effect in effects[t].Effects)
                    {
                        if (effect.Type != 4) continue;
                        var heal = (uint)(effect.Value + ((effect.Param4 & 0x40) != 0 ? effect.Param3 << 16 : 0));
                        if (heal > 0) ended = false;
                        if (heal > 0) Hit?.Invoke(new MeterHit(casterId, pet != null, targets[t].ObjectId, actionId, header->ActionType, heal, (effect.Param0 & 0x20) != 0, false, true));
                        break;
                    }

                    continue;
                }

                if (!damageOk) continue;
                // Aucun dégât sur cette cible : cible invulnérable (type 7) ou coup raté (type 1).
                var missText = "";
                var dealt = false;
                foreach (var effect in effects[t].Effects)
                {
                    // Soin joint à une attaque (Voie de la tempête…) : un effet de soin sur la cible ennemie revient au lanceur.
                    if (effect.Type == 4)
                    {
                        var selfHeal = (uint)(effect.Value + ((effect.Param4 & 0x40) != 0 ? effect.Param3 << 16 : 0));
                        if (selfHeal > 0)
                        {
                            ended = false;
                            Hit?.Invoke(new MeterHit(casterId, pet != null, casterId, actionId, header->ActionType, selfHeal, (effect.Param0 & 0x20) != 0, false, true));
                        }
                    }
                    else if (effect.Type is 3 or 5 or 6) dealt = true;
                    else if (effect.Type == 7 && missText.Length == 0) missText = "Invulnérable";
                    else if (effect.Type == 1 && missText.Length == 0) missText = "Raté";
                }

                if (!dealt && missText.Length > 0) Miss?.Invoke(casterId, (uint)targets[t].ObjectId, missText);
                foreach (var effect in effects[t].Effects)
                {
                    if (effect.Type is not (3 or 5 or 6)) continue; // 3 dégâts, 5 bloqués, 6 parés
                    var damage = (float)effect.Value + ((effect.Param4 & 0x40) != 0 ? effect.Param3 << 16 : 0);
                    lock (sync)
                    {
                        ended = false;
                        lastHit = DateTime.UtcNow;
                    }

                    Hit?.Invoke(new MeterHit(casterId, pet != null, targets[t].ObjectId, actionId, header->ActionType, (uint)damage, (effect.Param0 & 0x20) != 0, (effect.Param0 & 0x40) != 0));
                    break;
                }
            }
        }
        catch (Exception e)
        {
            Plugin.Log.Verbose(e, "Effet d'action illisible");
        }
    }

    // Lanceur → nom du joueur (son familier compte pour lui).
    private static string? Owner(uint entityId, out string? pet)
    {
        pet = null;
        var obj = Plugin.Objects.SearchByEntityId(entityId);
        if (obj is Dalamud.Game.ClientState.Objects.SubKinds.IPlayerCharacter) return obj.Name.TextValue;
        if (obj is Dalamud.Game.ClientState.Objects.Types.IBattleNpc npc && npc.OwnerId != 0 && npc.OwnerId != 0xE0000000
            && Plugin.Objects.SearchByEntityId(npc.OwnerId) is Dalamud.Game.ClientState.Objects.SubKinds.IPlayerCharacter owner)
        {
            pet = npc.Name.TextValue;
            return owner.Name.TextValue;
        }

        return null;
    }
    public void Dispose()
    {
        phase.Dispose();
        effectHook?.Dispose();
        controlHook?.Dispose();
        actLines.Dispose();
        Book.Dispose();
        provider.UnregisterFunc();
        if (!Connected) return;
        try { Plugin.PluginInterface.GetIpcSubscriber<string, bool>("IINACT.Unsubscribe").InvokeFunc(Receiver); }
        catch { /* IINACT déjà déchargé */ }
    }
}
