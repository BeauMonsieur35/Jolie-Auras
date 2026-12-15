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
    float Healed, float Hps, float HealedPct, float OverHealPct, float DamageTaken, int Deaths, string MaxHit);

// Un combat tel qu'IINACT le donne (mêmes calculs qu'ACT).
public sealed record MeterEncounter(
    string Title, string Duration, float Seconds, float Dps, float Damage, float Hps, float Healed, float DamageTaken, int Deaths,
    bool Active, IReadOnlyList<MeterCombatant> Combatants, IReadOnlyDictionary<string, List<SkillRow>>? Skills = null,
    IReadOnlyDictionary<string, List<SkillRow>>? HealSkills = null, IReadOnlyDictionary<string, List<SkillRow>>? TakenSkills = null);

// Une compétence d'un joueur pendant un combat.
public sealed record SkillRow(uint ActionId, string Name, float Damage, int Hits, int Crits, int Directs, float Max, bool Dot);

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
            shieldTotals.Clear();
            current = null;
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

    // Le journal d'un seul combat « Total » : tous les combats enregistrés additionnés (dégâts, soins, subis, compétences),
    // plus le combat en cours. DPS et HPS sur la durée cumulée des combats ; pourcentages recalculés ; taux de critique pondérés par les dégâts.
    public MeterEncounter? TotalEncounter()
    {
        lock (sync)
        {
            var parts = history.ToList();
            if (current is { Active: true } live)
                parts.Add(live with { Skills = Snapshot(skills, restDamage, 0), HealSkills = Snapshot(heals, restHeal, 1), TakenSkills = Snapshot(taken, restTaken, 2) });
            if (parts.Count == 0) return null;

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
                    g.Sum(x => x.Row.DamageTaken), g.Sum(x => x.Row.Deaths), g.OrderByDescending(x => x.Row.Damage).Select(x => x.Row.MaxHit).FirstOrDefault(m => m.Length > 0) ?? "");
            }).ToList();

            var totalDamage = rows.Sum(r => r.Damage);
            var totalHealed = rows.Sum(r => r.Healed);
            rows = rows.Select(r => r with { DamagePct = totalDamage > 0 ? r.Damage / totalDamage * 100f : 0, HealedPct = totalHealed > 0 ? r.Healed / totalHealed * 100f : 0 })
                .OrderByDescending(r => r.Damage).ToList();

            var span = TimeSpan.FromSeconds(seconds);
            return new MeterEncounter(
                "Total", span.TotalHours >= 1 ? span.ToString(@"h\:mm\:ss") : span.ToString(@"mm\:ss"), seconds,
                seconds > 0 ? totalDamage / seconds : 0, totalDamage, seconds > 0 ? totalHealed / seconds : 0, totalHealed,
                rows.Sum(r => r.DamageTaken), rows.Sum(r => r.Deaths), false, rows,
                MergeBooks(parts.Select(p => p.Skills)), MergeBooks(parts.Select(p => p.HealSkills)), MergeBooks(parts.Select(p => p.TakenSkills)));
        }
    }

    private static Dictionary<string, List<SkillRow>> MergeBooks(IEnumerable<IReadOnlyDictionary<string, List<SkillRow>>?> books)
    {
        var merged = new Dictionary<string, Dictionary<string, SkillRow>>();
        foreach (var book in books)
        {
            if (book == null) continue;
            foreach (var (player, rows) in book)
            {
                if (!merged.TryGetValue(player, out var byName)) merged[player] = byName = new Dictionary<string, SkillRow>();
                foreach (var r in rows)
                    byName[r.Name] = byName.TryGetValue(r.Name, out var old)
                        ? old with { Damage = old.Damage + r.Damage, Hits = old.Hits + r.Hits, Crits = old.Crits + r.Crits, Directs = old.Directs + r.Directs, Max = MathF.Max(old.Max, r.Max) }
                        : r;
            }
        }

        return merged.ToDictionary(p => p.Key, p => p.Value.Values.ToList());
    }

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

    // Boucliers : comptés à part des soins (IINACT en compte peut-être déjà une partie). Le jeu ne donne que le pourcentage de PV max de la cible ; une hausse juste après
    // qu'un joueur a visé cette cible compte pour ce joueur (montant approché, au pourcent de PV max près).
    public static bool CountShields = true;
    private readonly Dictionary<string, float> shieldTotals = new();
    private readonly Dictionary<uint, (string Name, string Skill, uint ActionId, DateTime Time)> shieldSource = new();
    private readonly Dictionary<uint, byte> lastShieldPct = new();
    private bool wasInCombat;

    public void WatchShields()
    {
        var inCombat = Plugin.Condition[Dalamud.Game.ClientState.Conditions.ConditionFlag.InCombat];
        if (inCombat && !wasInCombat) lock (sync) shieldTotals.Clear();
        wasInCombat = inCombat;

        var seen = new HashSet<uint>();
        foreach (var obj in Plugin.Objects)
        {
            if (obj is not Dalamud.Game.ClientState.Objects.SubKinds.IPlayerCharacter player) continue;
            seen.Add(player.EntityId);
            var now = player.ShieldPercentage;
            lastShieldPct.TryGetValue(player.EntityId, out var before);
            lastShieldPct[player.EntityId] = now;
            if (!CountShields || now <= before || player.MaxHp == 0) continue;
            lock (sync)
            {
                if (!shieldSource.TryGetValue(player.EntityId, out var source) || (DateTime.UtcNow - source.Time).TotalSeconds > 1.6) continue;
                var amount = (now - before) / 100f * player.MaxHp;
                shieldTotals[source.Name] = shieldTotals.GetValueOrDefault(source.Name) + amount;
                BeginIfEnded(source.Name);
                AddTo(heals, source.Name, source.ActionId, source.Skill + " (bouclier)", amount, false, false, false);
            }
        }

        foreach (var gone in lastShieldPct.Keys.Where(k => !seen.Contains(k)).ToList()) lastShieldPct.Remove(gone);
    }

    // Total des boucliers posés par un joueur dans ce combat (montant approché), à part des soins d'IINACT.
    public float ShieldOf(string player)
    {
        lock (sync) return shieldTotals.GetValueOrDefault(player);
    }


    // Reçu sur le fil d'IINACT : lecture rapide, puis remplacement du combat en cours.
    private bool Receive(JObject data)
    {
        try
        {
            var type = data["type"]?.ToString();
            if (type == "LogLine") { ReadLogLine(data); return true; }
            if (type != "CombatData") return true;
            var encounter = Parse(data);
            if (encounter == null) return true;

            lock (sync)
            {
                // Effacé : plus rien ne s'affiche tant qu'un nouveau combat n'a pas commencé (combat actif et un coup porté depuis).
                if (clearedAt is { } at)
                {
                    if (!encounter.Active || lastHit <= at) return true;
                    clearedAt = null;
                }
                // Pas de détection de « nouveau combat » par le temps : à la fin, IINACT raccourcit la durée (jusqu'au
                // dernier coup), ce qui ressemblait à un nouveau combat et vidait le détail. Le détail repart de zéro
                // seulement au premier coup porté après la fin d'un combat.
                current = encounter;
                UpdateRest(encounter);
                // Combat fini : il part dans l'historique avec une copie du détail. Le détail en direct reste
                // affiché jusqu'au premier coup du combat suivant.
                if (!encounter.Active)
                {
                    Archive(encounter);
                    if (!ended) Note($"fin du combat {encounter.Title} {encounter.Duration}");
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


    // Diagnostic temporaire du détail par compétence (affiché dans la fenêtre de détail).
    private int hitsRead;
    private readonly List<string> notes = new();

    private void Note(string text)
    {
        notes.Add($"{DateTime.Now:HH:mm:ss} {text}");
        if (notes.Count > 6) notes.RemoveAt(0);
    }

    public string Diagnostic(MeterEncounter encounter)
    {
        lock (sync)
            return $"Diag : coups lus {hitsRead}, joueurs en direct {skills.Count} ({string.Join(", ", skills.Keys)}), soigneurs lus {heals.Count} ({string.Join(", ", heals.Keys)}), dernier soin : {LastHealInfo}, fin {ended}, "
                   + $"combat affiché {(encounter.Skills == null ? "en direct" : $"archivé ({encounter.Skills.Count} joueurs)")}, historique {history.Count}\n"
                   + (lastOrphanDot.Length > 0 ? lastOrphanDot + "\n" : "")
                   + (lastOrphanCast.Length > 0 ? lastOrphanCast + "\n" : "")
                   + string.Join("\n", notes);
    }
    private string lastOrphanDot = "";
    private string lastOrphanCast = "";
    public string OrphanInfo() { lock (sync) return (lastOrphanDot.Length > 0 ? lastOrphanDot + "\n" : "") + (lastOrphanCast.Length > 0 ? lastOrphanCast + "\n" : "") + "Tick sur ennemi : " + (LastEnemyTickInfo.Length > 0 ? LastEnemyTickInfo : "aucun reçu") + "\nTick d'un effet : " + (LastStatusTickInfo.Length > 0 ? LastStatusTickInfo : "aucun reçu"); }

    // Combat fini, en attente du suivant : le premier coup porté repart d'un détail vide.
    private bool ended;

    private void Archive(MeterEncounter encounter)
    {
        if (encounter.Combatants.Count == 0) return;
        var snapshot = encounter with { Active = false, Skills = Snapshot(skills, restDamage, 0), HealSkills = Snapshot(heals, restHeal, 1), TakenSkills = Snapshot(taken, restTaken, 2) };
        // Même combat déjà rangé (renvoyé ou renommé par IINACT) : mis à jour au lieu d'en ajouter un.
        if (history.Count > 0 && Math.Abs(history[0].Seconds - encounter.Seconds) < 3 && (history[0].Title == encounter.Title || ended))
        {
            // IINACT renvoie parfois le même combat plus tard (changement de zone, sortie du donjon) alors que le détail en direct a déjà
            // été vidé par un nouvel événement : un détail plus pauvre ne remplace jamais celui qui est déjà rangé.
            var old = history[0];
            static float Sum(IReadOnlyDictionary<string, List<SkillRow>>? book) => book == null ? 0 : book.Values.Sum(rows => rows.Sum(r => r.Damage));
            if (old.Skills != null && Sum(snapshot.Skills) < Sum(old.Skills) * 0.9f)
            {
                snapshot = snapshot with { Skills = old.Skills };
                Note("détail des dégâts conservé (combat renvoyé par IINACT)");
            }

            if (old.HealSkills != null && Sum(snapshot.HealSkills) < Sum(old.HealSkills) * 0.9f) snapshot = snapshot with { HealSkills = old.HealSkills };
            if (old.TakenSkills != null && Sum(snapshot.TakenSkills) < Sum(old.TakenSkills) * 0.9f) snapshot = snapshot with { TakenSkills = old.TakenSkills };
            history[0] = snapshot;
        }
        else
        {
            history.Insert(0, snapshot);
        }
        if (history.Count > 20) history.RemoveAt(history.Count - 1);
    }

    // ---- Détail par compétence : lu dans le journal de combat diffusé par IINACT (« LogLine »), comme Cactbot. ----

    private sealed class SkillStat
    {
        public uint ActionId;
        public string Name = "";
        public float Damage;
        public int Hits;
        public int Crits;
        public int Directs;
        public float Max;
        public bool Dot;
    }

    // Joueur → compétence → cumul, pour le combat en cours (sous « sync »).
    private Dictionary<string, Dictionary<string, SkillStat>> skills = new();
    // Familiers et invocations : identifiant → identifiant du propriétaire ; et identifiant → nom.
    private readonly Dictionary<string, string> owners = new();
    private readonly Dictionary<string, string> names = new();

    private static uint Hex(string text) => uint.TryParse(text, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var v) ? v : 0;

    // Valeur de dégâts telle que le jeu la code (AABBCCDD) : si CC contient 0x40, les dégâts valent DDAABB, sinon AABB.
    private static float DecodeDamage(uint value)
    {
        var aa = (value >> 24) & 0xFF;
        var bb = (value >> 16) & 0xFF;
        var cc = (value >> 8) & 0xFF;
        var dd = value & 0xFF;
        return (cc & 0x40) != 0 ? (dd << 16) | (aa << 8) | bb : (aa << 8) | bb;
    }

    // Joueur à qui reviennent les dégâts : le lanceur, ou le propriétaire s'il s'agit d'un familier.
    private string? Player(string sourceId, string sourceName, out string? pet)
    {
        pet = null;
        if (owners.TryGetValue(sourceId, out var owner) && names.TryGetValue(owner, out var ownerName))
        {
            pet = sourceName;
            return ownerName;
        }

        // Joueurs : identifiants en 10xxxxxx.
        return sourceId.StartsWith("10", StringComparison.Ordinal) && sourceName.Length > 0 ? sourceName : null;
    }

    // Soins par compétence (mode « Soins ») et dégâts reçus par capacité ennemie (mode « Tank »).
    private Dictionary<string, Dictionary<string, SkillStat>> heals = new();
    private Dictionary<string, Dictionary<string, SkillStat>> taken = new();

    // Premier événement après la fin d'un combat : tous les détails repartent de zéro.
    private void BeginIfEnded(string who)
    {
        if (!ended) return;
        skills = new Dictionary<string, Dictionary<string, SkillStat>>();
        heals = new Dictionary<string, Dictionary<string, SkillStat>>();
        taken = new Dictionary<string, Dictionary<string, SkillStat>>();
        restDamage.Clear();
        restHeal.Clear();
        restTaken.Clear();
        ended = false;
        Note($"vidé : nouvel événement de {who}");
    }

    private void Add(string player, uint actionId, string name, float damage, bool crit, bool direct, bool dot)
        => AddTo(skills, player, actionId, name, damage, crit, direct, dot);

    private static void AddTo(Dictionary<string, Dictionary<string, SkillStat>> book, string player, uint actionId, string name, float damage, bool crit, bool direct, bool dot)
    {
        if (!book.TryGetValue(player, out var list)) book[player] = list = new Dictionary<string, SkillStat>();
        if (!list.TryGetValue(name, out var stat)) list[name] = stat = new SkillStat { ActionId = actionId, Name = name, Dot = dot };
        stat.Damage += damage;
        stat.Hits++;
        if (crit) stat.Crits++;
        if (direct) stat.Directs++;
        stat.Max = MathF.Max(stat.Max, damage);
    }

    private void ReadLogLine(JObject data)
    {
        if (data["line"] is not JArray array || array.Count < 3) return;
        var line = array.Select(t => t.ToString()).ToArray();
        switch (line[0])
        {
            // Nouveau combattant : on retient son nom et son propriétaire (familiers).
            case "03" when line.Length > 6:
                names[line[2]] = line[3];
                var owner = line[6];
                if (owner.Length > 0 && owner != "0" && owner != "0000" && owner != "00000000") owners[line[2]] = owner;
                break;

            // Compétence (21 : une cible, 22 : une cible d'une attaque de zone).
            case "21" or "22" when line.Length > 23:
            {
                var target = line[6];
                if (!target.StartsWith("4", StringComparison.Ordinal)) break; // seulement les dégâts aux ennemis
                var player = Player(line[2], line[3], out var pet);
                if (player == null) break;
                names[line[2]] = line[3];
                for (var i = 8; i + 1 < 24; i += 2)
                {
                    var flags = Hex(line[i]);
                    var kind = flags & 0xFF;
                    if (kind is not (3 or 5 or 6)) continue; // 3 dégâts, 5 bloqués, 6 parés
                    var damage = DecodeDamage(Hex(line[i + 1]));
                    var name = pet != null ? $"{line[5]} ({pet})" : line[5];
                    lock (sync) Add(player, Hex(line[4]), name, damage, (flags & 0x2000) != 0, (flags & 0x4000) != 0, false);
                    break;
                }

                break;
            }

            // Tic de dégâts sur la durée : attribué quand le jeu donne le lanceur.
            case "24" when line.Length > 18 && line[4] == "DoT":
            {
                var player = Player(line[17], line[18], out var pet);
                if (player == null)
                {
                    // Diagnostic : tick de dégâts sur la durée sans lanceur lisible (ex. effets au sol comme Terre salée).
                    lock (sync) lastOrphanDot = $"DoT sans lanceur : cible {line[2]}/{line[3]} · effet {line[5]} · dégâts {line[6]} · lanceur « {line[17]} » « {line[18]} » · {line.Length} champs";
                    break;
                }

                var effect = Hex(line[5]);
                var status = effect != 0 && Plugin.DataManager.GetExcelSheet<Lumina.Excel.Sheets.Status>().TryGetRow(effect, out var row) ? row.Name.ExtractText() : "";
                var name = (status.Length > 0 ? status : "Dégâts sur la durée") + (pet != null ? $" ({pet})" : "") + " (DoT)";
                lock (sync) Add(player, 0, name, Hex(line[6]), false, false, true);
                break;
            }
        }
    }

    // Dégâts / soins / dégâts subis que le détail par compétence ne couvre pas (DoT, HoT…) : total d'IINACT moins ce qu'on a lu,
    // calculé à chaque envoi d'IINACT (les deux chiffres au même instant) et jamais en baisse pendant le combat.
    private readonly Dictionary<string, float> restDamage = new();
    private readonly Dictionary<string, float> restHeal = new();
    private readonly Dictionary<string, float> restTaken = new();

    private static string RestName(int mode) => mode switch { 1 => "Soins sur la durée", 2 => "Dégâts subis sur la durée", _ => "Dégâts sur la durée" };

    private static void Bump(Dictionary<string, Dictionary<string, SkillStat>> book, Dictionary<string, float> rest, string player, float total)
    {
        if (!book.TryGetValue(player, out var list)) return;
        var value = total - list.Values.Where(s => !s.Name.EndsWith(" (bouclier)")).Sum(s => s.Damage);
        if (value > (rest.TryGetValue(player, out var old) ? old : 0)) rest[player] = value;
    }

    private void UpdateRest(MeterEncounter encounter)
    {
        foreach (var c in encounter.Combatants)
        {
            Bump(skills, restDamage, c.Name, c.Damage);
            Bump(heals, restHeal, c.Name, c.Healed);
            Bump(taken, restTaken, c.Name, c.DamageTaken);
        }
    }

    // Liste de compétences d'un joueur, avec la ligne « sur la durée » (si elle pèse plus de 0,5 % du total).
    private static List<SkillRow> RowsOf(Dictionary<string, SkillStat> list, Dictionary<string, float> rest, string player, int mode)
    {
        var rows = list.Values.Select(s => new SkillRow(s.ActionId, s.Name, s.Damage, s.Hits, s.Crits, s.Directs, s.Max, s.Dot)).ToList();
        var counted = list.Values.Where(s => !s.Name.EndsWith(" (bouclier)")).Sum(s => s.Damage);
        if (rest.TryGetValue(player, out var value) && value > 0 && value > (counted + value) * 0.005f)
            rows.Add(new SkillRow(0, RestName(mode), value, 0, 0, 0, 0, true));
        return rows;
    }

    private Dictionary<string, List<SkillRow>> Snapshot(Dictionary<string, Dictionary<string, SkillStat>> book, Dictionary<string, float> rest, int mode) =>
        book.ToDictionary(p => p.Key, p => RowsOf(p.Value, rest, p.Key, mode));


    // Compétences d'un joueur pour un combat, selon l'onglet (0 dégâts, 1 soins, 2 dégâts subis) :
    // figées pour l'historique, en direct pour le combat en cours.
    public List<SkillRow> SkillsOf(string player, MeterEncounter encounter, int mode = 0)
    {
        var saved = mode switch { 1 => encounter.HealSkills, 2 => encounter.TakenSkills, _ => encounter.Skills };
        if (encounter.Skills != null) return saved != null && saved.TryGetValue(player, out var rows) ? rows : new List<SkillRow>();
        lock (sync)
        {
            var book = mode switch { 1 => heals, 2 => taken, _ => skills };
            var rest = mode switch { 1 => restHeal, 2 => restTaken, _ => restDamage };
            return book.TryGetValue(player, out var live) ? RowsOf(live, rest, player, mode) : new List<SkillRow>();
        }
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


    // ---- Détail par compétence : lu directement dans le jeu, à chaque effet d'action reçu du serveur. ----
    // (IINACT ne transmet pas les lignes du journal par IPC.)
    private Hook<ActionEffectHandler.Delegates.Receive>? effectHook;

    // Chaque coup porté à un ennemi par un joueur ou son familier (pour les dégâts flottants).
    public static event Action<MeterHit>? Hit;
    // Toute action lancée (lanceur, identifiant) : sert au suivi des boucliers.
    public static event Action<uint, uint>? ActionUsed;

    // Ticks de dégâts (DoT) et de soins (HoT) sur la durée : le jeu les envoie dans un paquet de contrôle d'acteur (catégorie 23).
    public static event Action<uint, uint, bool, uint, uint>? Tick; // cible, source, soin ?, montant, statut
    public static event Action<uint, uint, string>? Miss; // lanceur, cible, texte (« Invulnérable », « Raté »)
    public static string LastTickInfo = "";
    public static string LastEnemyTickInfo = "";
    public static string LastStatusTickInfo = "";
    // Diagnostic : tous les paquets de contrôle d'acteur reçus (catégorie → nombre, dernier exemple).
    private static readonly Dictionary<uint, (int Count, string Sample, DateTime Time)> controlSeen = new();
    public static string ControlSummary()
    {
        lock (controlSeen)
            return controlSeen.Count == 0 ? "aucun paquet reçu" : string.Join("\n", controlSeen.OrderByDescending(p => p.Value.Time).Take(10).Select(p => $"cat {p.Key} ×{p.Value.Count} · {p.Value.Sample}"));
    }
    public static string LastHealInfo = "";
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
            lock (controlSeen)
            {
                controlSeen.TryGetValue(category, out var seen);
                controlSeen[category] = (seen.Count + 1, $"cible {entityId:X} · {p1} · {p2} · {p3} · {p4:X}", DateTime.UtcNow);
            }

            if (category != 23) return;
            LastTickInfo = $"cible {entityId:X} · statut {p1} · type {p2} · montant {p3} · source {p4:X}";
            if (p1 != 0) LastStatusTickInfo = $"cible {entityId:X} · statut {p1} · type {p2} · montant {p3} · source {p4:X}";
            if (entityId >> 28 == 4) LastEnemyTickInfo = $"cible ennemie {entityId:X} · statut {p1} · type {p2} · montant {p3} · source {p4:X} · moi {Plugin.Objects.LocalPlayer?.EntityId:X}";
            if (p3 == 0) return;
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
            var damageOk = header->ActionType is 1 or 2; // dégâts : actions et objets seulement ; les soins passent quel que soit le type (ex. Kardia)
            // Attaque d'un ennemi : les dégâts reçus par les joueurs, par capacité (mode « Tank »).
            if (casterId >> 28 == 4 && header->ActionType == 1)
            {
                var enemyAbility = Plugin.DataManager.GetExcelSheet<Lumina.Excel.Sheets.Action>().TryGetRow(header->ActionId, out var enemyRow) ? enemyRow.Name.ExtractText() : "";
                if (enemyAbility.Length == 0) enemyAbility = $"Action {header->ActionId}";
                for (var t = 0; t < header->NumTargets && t < 32; t++)
                {
                    if (targets[t].ObjectId >> 28 != 1) continue; // joueurs seulement
                    var victim = Plugin.Objects.SearchByEntityId((uint)targets[t].ObjectId)?.Name.TextValue;
                    if (string.IsNullOrEmpty(victim)) continue;
                    foreach (var effect in effects[t].Effects)
                    {
                        if (effect.Type is not (3 or 5 or 6)) continue;
                        var received = (float)effect.Value + ((effect.Param4 & 0x40) != 0 ? effect.Param3 << 16 : 0);
                        lock (sync)
                        {
                            BeginIfEnded(victim);
                            AddTo(taken, victim, header->ActionId, enemyAbility, received, false, false, false);
                        }

                        break;
                    }
                }
            }

            var player = Owner(casterId, out var pet);
            if (player == null)
            {
                // Diagnostic : dégâts infligés à un ennemi par un lanceur sans propriétaire joueur (ex. effet au sol).
                var hitsEnemy = false;
                for (var t = 0; t < header->NumTargets && t < 32; t++)
                    if (targets[t].ObjectId >> 28 == 4 && effects[t].Effects[0].Type == 3) hitsEnemy = true;
                if (hitsEnemy)
                {
                    var o = Plugin.Objects.SearchByEntityId(casterId);
                    if (o is Dalamud.Game.ClientState.Objects.Types.IBattleNpc hostile && hostile.StatusFlags.HasFlag(Dalamud.Game.ClientState.Objects.Enums.StatusFlags.Hostile)) return; // un monstre qui frappe un autre PNJ : du bruit
                    var owner = (o as Dalamud.Game.ClientState.Objects.Types.IBattleNpc)?.OwnerId ?? 0;
                    lock (sync) lastOrphanCast = $"Lanceur inconnu : {casterId:X} · « {o?.Name.TextValue} » · {o?.ObjectKind}/{o?.SubKind} · propriétaire {owner:X} · action {header->ActionId} (type {header->ActionType})";
                }

                return;
            }

            var actionId = header->ActionId;
            var actionName = header->ActionType == 1 && Plugin.DataManager.GetExcelSheet<Lumina.Excel.Sheets.Action>().TryGetRow(actionId, out var row)
                ? row.Name.ExtractText() : "";
            if (actionName.Length == 0) actionName = $"Action {actionId}";
            var name = pet != null ? $"{actionName} ({pet})" : actionName;

            for (var t = 0; t < header->NumTargets && t < 32; t++)
            {
                if (targets[t].ObjectId >> 28 != 4)
                {
                    // Alliés : seulement les soins (type 4), pour les soins flottants.
                    // Qui a visé cette cible à l'instant : si un bouclier apparaît, il lui sera attribué.
                    lock (sync) shieldSource[(uint)targets[t].ObjectId] = (player, name, actionId, DateTime.UtcNow);
                    foreach (var effect in effects[t].Effects)
                    {
                        if (effect.Type != 4) continue;
                        var heal = (uint)(effect.Value + ((effect.Param4 & 0x40) != 0 ? effect.Param3 << 16 : 0));
                        LastHealInfo = $"type {header->ActionType} · action {actionId} · lanceur {casterId:X} · soin {heal}";
                        if (heal > 0)
                            lock (sync)
                            {
                                BeginIfEnded(player);
                                AddTo(heals, player, actionId, name, heal, (effect.Param0 & 0x20) != 0, false, false);
                            }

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
                        LastHealInfo = $"type {header->ActionType} · action {actionId} · lanceur {casterId:X} · soin {selfHeal} (sur le lanceur)";
                        if (selfHeal > 0)
                        {
                            lock (sync)
                            {
                                BeginIfEnded(player);
                                AddTo(heals, player, actionId, name, selfHeal, (effect.Param0 & 0x20) != 0, false, false);
                            }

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
                        // Premier coup après la fin d'un combat : nouveau détail.
                        BeginIfEnded(player);
                        hitsRead++;
                        lastHit = DateTime.UtcNow;
                        Add(player, actionId, name, damage, (effect.Param0 & 0x20) != 0, (effect.Param0 & 0x40) != 0, false);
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
        effectHook?.Dispose();
        controlHook?.Dispose();
        provider.UnregisterFunc();
        if (!Connected) return;
        try { Plugin.PluginInterface.GetIpcSubscriber<string, bool>("IINACT.Unsubscribe").InvokeFunc(Receiver); }
        catch { /* IINACT déjà déchargé */ }
    }
}
