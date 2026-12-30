using System.Globalization;

namespace JolieAuras;

// Une compétence d'un joueur, cumulée d'après les lignes du journal de combat d'ACT.
public sealed class LogSkill
{
    public uint Id;
    public string Name = "";
    public double Amount;
    public double Effective; // soins : PV vraiment rendus (le reste est de l'overheal)
    public int Casts;
    public int Hits;
    public int Crits;
    public int Directs;
    public double Max;
    public double Min = double.MaxValue;
    // Effet sur la durée (DoT ou HoT) : les touches sont des ticks, sans critique ni coup direct connus.
    public bool Tick;
    // Part d'un tick global (voir OverTime), ajustée au total d'ACT ; Weight est la puissance cumulée de ses ticks (0 si inconnue).
    public bool Shared;
    public double Weight;
    public uint LastSequence;
    public bool Shield; // bouclier
    public bool FromAction; // Id est celui d'une action, même pour un effet
}

public sealed class LogPlayer
{
    public string Name = "";
    public uint Job;
    // Champs modifiables : nécessaire pour relire les combats enregistrés sur le disque.
    public Dictionary<string, LogSkill> Damage = new();
    public Dictionary<string, LogSkill> Heal = new();
    public Dictionary<string, LogSkill> Taken = new();
    // Boucliers posés, par sort : Amount est la taille mesurée, qui sert à partager le total d'ACT.
    public Dictionary<string, LogSkill> Shields = new();

    // Dégâts évités aux joueurs par ses réductions (estimation). ACT ne les compte pas : jamais ajoutés aux soins.
    public Dictionary<string, LogSkill> Avoided = new();

    // DoT, débuffs et buffs posés, avec leur temps d'activité.
    public Dictionary<string, LogEffect> Effects = new();

    public Dictionary<string, LogSkill> Book(int mode) => mode switch { 1 => Heal, 2 => Taken, _ => Damage };
    public double Total(int mode) => Book(mode).Values.Sum(s => s.Amount);
}

// Un combat terminé, gardé pour être relu dans le journal.
// Chiffres d'ACT (via IINACT) pour un joueur, et ce qu'il en reste une fois retirés les coups lus un par un.
public sealed class LogTotals
{
    // Shield : dégâts absorbés par ses boucliers, estimés par ACT et déjà compris dans Healed.
    public float Damage, Healed, Taken, Shield;
    public double[] Rest = new double[3];
    public float Of(int mode) => mode switch { 1 => Healed, 2 => Taken, _ => Damage };
}

public sealed class LogFight
{
    public string Title = "";
    public DateTime Start;
    public double Seconds;
    public List<LogPlayer> Players = new();
    public Dictionary<string, LogTotals> Totals = new();
    public int Visit; // numéro du passage en instance (0 : hors instance)
    public List<LogDeath> Deaths = new();
}

// Journal détaillé d'un combat : tout est additionné à partir des lignes d'ACT (compétences, ticks), sans rien recalculer d'autre.
// Utilisé sur le fil principal uniquement.
public sealed class ActBook : IDisposable
{
    private readonly FightStore store = new();
    private readonly DeathBook deathBook = new();
    private readonly EffectBook effectBook = new(id => Plugin.DataManager.GetExcelSheet<Lumina.Excel.Sheets.Status>().TryGetRow(id, out var row) ? row.StatusCategory : 0);
    private List<LogDeath> deaths = new();
    public IReadOnlyList<LogDeath> Deaths => deaths;
    private bool saved = true; // le combat affiché est sur le disque (ou il n'y a rien à garder)

    private readonly Dictionary<string, LogPlayer> players = new();
    private readonly Dictionary<string, string> names = new();
    private readonly Dictionary<string, string> owners = new();
    private readonly Dictionary<string, uint> jobs = new();
    private readonly Dictionary<string, string?> ownerCache = new();
    private readonly Dictionary<string, DateTime> noOwnerUntil = new();
    private readonly List<(DateTime Time, string[] Line)> recent = new();

    // Effets actifs sur chaque cible, pour savoir de quels sorts vient un tick.
    private readonly OverTime overTime = new(KindOf);
    private static readonly Dictionary<uint, (bool Dot, bool Hot)> kinds = new();
    private uint territory;

    // Un effet est un DoT ou un HoT si sa description anglaise le dit.
    private static (bool Dot, bool Hot) KindOf(uint status)
    {
        if (kinds.TryGetValue(status, out var known)) return known;
        var kind = (Dot: false, Hot: false);
        if (Plugin.DataManager.GetExcelSheet<Lumina.Excel.Sheets.Status>(Dalamud.Game.ClientLanguage.English).TryGetRow(status, out var row))
        {
            var text = row.Description.ExtractText();
            bool Says(string part) => text.Contains(part, StringComparison.OrdinalIgnoreCase);
            kind = (row.StatusCategory == 2 && (Says("damage over time") || Says("Bleeding HP over time")),
                    row.StatusCategory == 1 && (Says("regenerating HP over time") || Says("restoring HP over time")) && !Says("nearby party members"));
        }

        return kinds[status] = kind;
    }

    private DateTime? first;
    private DateTime last;
    private bool inCombat;
    private DateTime combatEnd = DateTime.MinValue;

    public IReadOnlyCollection<LogPlayer> Players => players.Values;
    public bool HasData => players.Count > 0;

    // Durée du combat : de la première touche à la dernière (ou à maintenant tant que le combat dure).
    public double Seconds => first == null ? 0 : actSeconds > 0 ? actSeconds : Math.Max(1, ((inCombat ? DateTime.UtcNow : last) - first.Value).TotalSeconds);

    public LogPlayer? Find(string name) => players.TryGetValue(name, out var p) ? p : null;

    private static uint Hex(string text) => uint.TryParse(text, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var v) ? v : 0;

    // Valeur telle que le jeu la code (AABBCCDD) : si CC contient 0x40, la valeur vaut DDAABB, sinon AABB.
    private static double Decode(uint value)
    {
        var aa = (value >> 24) & 0xFF;
        var bb = (value >> 16) & 0xFF;
        var cc = (value >> 8) & 0xFF;
        var dd = value & 0xFF;
        return (cc & 0x40) != 0 ? (dd << 16) | (aa << 8) | bb : (aa << 8) | bb;
    }

    // Appelé à chaque image avec l'état de combat du jeu : un nouveau combat repart de zéro, en reprenant les 3 dernières secondes.
    // Si ACT considère que c'est toujours le même combat (actActive), on continue au lieu de repartir de zéro.
    // Pendant un affrontement de boss, une interphase ne coupe pas le combat non plus.
    public void SetCombat(bool combat, bool actActive, BossPhase? phase = null)
    {
        WatchZone();
        TakeLoaded();
        // Les chiffres d'ACT bougent encore quelques secondes après la fin : on enregistre ensuite.
        if (!combat && !inCombat && !saved && (DateTime.UtcNow - combatEnd).TotalSeconds > 16) SaveCurrent();
        if (combat == inCombat) return;
        if (!combat) FlushEffects();
        inCombat = combat;
        if (combat) saved = false;
        if (!combat) (combatEnd, fightPhase) = (DateTime.UtcNow, phase?.Fought ?? 0);
        else if (actActive && first != null && totals.Count > 0 && currentVisit == visit) return;
        else if (first != null && players.Count > 0 && phase?.Continues(fightPhase) == true) Resume();
        else Restart();
    }

    private int fightPhase; // affrontement de boss du dernier combat

    // Suite du même boss : la pause ne compte pas dans la durée, et les coups portés juste avant le retour en combat sont repris.
    private void Resume()
    {
        var now = DateTime.UtcNow;
        first += now - last;
        foreach (var (time, line) in recent.Where(r => r.Time >= now.AddSeconds(-3) && (r.Time - combatEnd).TotalSeconds >= 4).ToList()) Apply(line, time);
        last = now;
    }

    // À chaque changement de zone : une instance (donjon, défi, raid...) reçoit un nouveau numéro, pour regrouper ses combats.
    private int visit, visits, currentVisit;
    private volatile Tuple<int, string> place = new(0, "");

    // Passage en instance actuel et son nom (lu aussi depuis le fil d'IINACT).
    public (int Visit, string Name) Place
    {
        get { var p = place; return (p.Item1, p.Item2); }
        private set => place = new Tuple<int, string>(value.Visit, value.Name);
    }

    private void WatchZone()
    {
        uint zone = Plugin.ClientState.TerritoryType;
        if (zone == 0 || zone == territory) return;
        territory = zone;
        overTime.ForgetValues();
        enemies.Clear();
        var duty = Plugin.DataManager.GetExcelSheet<Lumina.Excel.Sheets.TerritoryType>().TryGetRow(zone, out var row) && row.ContentFinderCondition.RowId != 0;
        visit = duty ? ++visits : 0;
        Place = (visit, ZoneName());
    }

    private LogFight? instance;
    private DateTime instanceUntil;

    // Tous les combats de la dernière instance, additionnés. Null si aucun combat en instance n'est connu.
    public LogFight? LastInstance()
    {
        if (DateTime.UtcNow < instanceUntil) return instance;
        instanceUntil = DateTime.UtcNow.AddSeconds(0.5);
        var fights = new List<LogFight>(History);
        if (first != null && players.Count > 0) fights.Insert(0, Snapshot());
        var last = fights.Count > 0 ? fights.Max(f => f.Visit) : 0;
        if (last == 0) return instance = null;
        return instance = Merge(fights.Where(f => f.Visit == last).ToList());
    }

    // Combats gardés sur le disque : lus au démarrage, ajoutés à la suite. Leurs instances gardent des numéros plus petits que les nouvelles.
    private void TakeLoaded()
    {
        if (store.TakeLoaded() is not { Count: > 0 } loaded) return;
        var shift = loaded.Max(f => f.Visit);
        foreach (var f in History) if (f.Visit > 0) f.Visit += shift;
        if (visit > 0) { visit += shift; Place = (visit, Place.Name); }
        if (currentVisit > 0) currentVisit += shift;
        visits += shift;
        History.AddRange(loaded);
        instanceUntil = DateTime.MinValue;
    }

    private void SaveCurrent()
    {
        saved = true;
        if (first != null && players.Count > 0) store.Save(Snapshot());
    }

    // Déchargement du plugin ou fermeture du jeu : le dernier combat est gardé aussi.
    public void Dispose()
    {
        if (inCombat) FlushEffects();
        if (!saved) SaveCurrent();
        store.Dispose();
    }

    // Compte le temps d'activité des effets jusqu'à maintenant (en combat seulement).
    public void FlushEffects()
    {
        if (inCombat && first is { } start) effectBook.Flush(DateTime.UtcNow, start, EffectsOf);
    }

    private Dictionary<string, LogEffect>? EffectsOf(string sourceId, string sourceName) =>
        Owner(sourceId, sourceName, out _) is { } name && players.TryGetValue(name, out var p) ? p.Effects : null;

    // Rang du combat en cours à cette heure : -1 pour le dernier, sinon sa place dans l'historique.
    public int FightAt(DateTime time)
    {
        if (HasData && currentStart <= time) return -1;
        var index = History.FindIndex(f => f.Start <= time);
        return index >= 0 ? index : -1;
    }

    private static LogFight Merge(List<LogFight> fights)
    {
        var merged = new Dictionary<string, LogPlayer>();
        foreach (var fight in fights)
        foreach (var p in fight.Players)
        {
            if (!merged.TryGetValue(p.Name, out var sum)) merged[p.Name] = sum = new LogPlayer { Name = p.Name };
            if (p.Job != 0) sum.Job = p.Job;
            for (var mode = 0; mode < 3; mode++)
            {
                var book = sum.Book(mode);
                // Chaque combat est déjà calé sur les totaux d'ACT : il ne reste qu'à additionner.
                foreach (var s in Calibrated(p, mode, fight.Totals))
                {
                    if (!book.TryGetValue(s.Name, out var t)) book[s.Name] = t = new LogSkill { Id = s.Id, Name = s.Name, Tick = s.Tick, Shield = s.Shield, FromAction = s.FromAction };
                    t.Amount += s.Amount;
                    t.Effective += s.Effective;
                    t.Casts += s.Casts;
                    t.Hits += s.Hits;
                    t.Crits += s.Crits;
                    t.Directs += s.Directs;
                    t.Max = Math.Max(t.Max, s.Max);
                    t.Min = Math.Min(t.Min, s.Min);
                }
            }

            foreach (var s in p.Avoided.Values)
            {
                if (!sum.Avoided.TryGetValue(s.Name, out var t)) sum.Avoided[s.Name] = t = new LogSkill { Id = s.Id, Name = s.Name, Tick = true };
                t.Amount += s.Amount;
                t.Hits += s.Hits;
            }

            foreach (var (key, e) in p.Effects)
            {
                if (!sum.Effects.TryGetValue(key, out var t)) sum.Effects[key] = t = new LogEffect { Id = e.Id, Name = e.Name, Enemy = e.Enemy };
                t.Applied += e.Applied;
                t.Active += Math.Min(e.Active, fight.Seconds);
            }
        }

        var oldest = fights[^1];
        var count = $"{fights.Count} combat{(fights.Count > 1 ? "s" : "")}";
        return new LogFight
        {
            Title = $"{oldest.Title} ({count})", Start = oldest.Start,
            Seconds = fights.Sum(f => f.Seconds), Players = merged.Values.ToList(), Visit = oldest.Visit,
            Deaths = fights.SelectMany(f => f.Deaths).OrderBy(d => d.Clock).ToList(),
        };
    }

    private LogFight Snapshot() => new() { Title = currentTitle, Start = currentStart, Seconds = Seconds, Players = players.Values.ToList(), Totals = totals, Visit = currentVisit, Deaths = deaths };

    private void Restart()
    {
        Archive();
        players.Clear();
        deaths = new();
        saved = false;
        totals = new();
        actSeconds = 0;
        actDamage = 0;
        first = null;
        currentStart = DateTime.Now;
        currentTitle = ZoneName();
        currentVisit = visit;
        var from = DateTime.UtcNow.AddSeconds(-3);
        foreach (var (time, line) in recent.Where(r => r.Time >= from).ToList()) Apply(line, time);
        effectBook.Restart(DateTime.UtcNow);
        effectBook.CountRecent(from, EffectsOf);
    }

    // Efface le combat affiché, sur le disque aussi.
    public void Clear()
    {
        store.Delete(currentStart);
        saved = true;
        deaths = new();
        players.Clear();
        totals = new();
        actSeconds = 0;
        actDamage = 0;
        first = null;
        instanceUntil = DateTime.MinValue;
    }

    // Efface un combat de l'historique ; il ne compte plus non plus dans « Dernière instance ».
    public void Delete(LogFight fight)
    {
        History.Remove(fight);
        store.Delete(fight.Start);
        instanceUntil = DateTime.MinValue;
    }

    // Efface tout, sauf un combat en cours.
    public void DeleteAll()
    {
        foreach (var fight in History) store.Delete(fight.Start);
        History.Clear();
        if (!inCombat) Clear();
        instanceUntil = DateTime.MinValue;
    }

    public bool InCombat => inCombat;

    // Totaux d'ACT (via IINACT) par joueur : le journal y cale ses effets sur la durée, pour afficher les mêmes chiffres qu'ACT.
    private Dictionary<string, LogTotals> totals = new();
    public Dictionary<string, LogTotals> Totals => totals;

    private MeterEncounter? lastEncounter;
    private double actSeconds;
    private float actDamage;
    private int actFight;

    // Appelé à chaque image ; ne travaille que lorsqu'IINACT a envoyé de nouveaux chiffres.
    public void SetTotals(MeterEncounter encounter)
    {
        if (ReferenceEquals(encounter, lastEncounter)) return;
        lastEncounter = encounter;
        if (inCombat && !encounter.Active) return; // chiffres du combat d'avant
        if (!inCombat && (DateTime.UtcNow - combatEnd).TotalSeconds > 15) return; // combat des autres, sans toi
        // Le total d'ACT retombe : ACT a commencé un nouveau combat.
        var next = encounter.Fight != actFight;
        actFight = encounter.Fight;
        if (next && encounter.Damage < actDamage * 0.5f)
        {
            if (!inCombat) return;
            FlushEffects();
            Restart();
        }

        if (first == null) return;
        actDamage = encounter.Damage;
        var fresh = new Dictionary<string, LogTotals>();
        foreach (var c in encounter.Combatants)
        {
            // Oublié par IINACT : la dernière part de ses effets sur la durée reste, et ses coups continuent d'être lus.
            if (c.Held && totals.TryGetValue(c.Name, out var old)) { fresh[c.Name] = old; continue; }
            var t = new LogTotals { Damage = c.Damage, Healed = c.Healed, Taken = c.DamageTaken, Shield = Math.Max(0, c.DamageShield) };
            if (players.TryGetValue(c.Name, out var p))
                for (var mode = 0; mode < 3; mode++)
                    t.Rest[mode] = t.Of(mode) - p.Book(mode).Values.Where(s => !Shared(s)).Sum(s => s.Amount);
            t.Rest[1] -= t.Shield;
            fresh[c.Name] = t;
            // Durée exacte d'ACT : total / DPS.
            if (c.Dps > 0 && c.Damage > 0) actSeconds = c.Damage / c.Dps;
        }

        totals = fresh;
    }

    // Tick sans numéro d'effet : le jeu n'envoie qu'un montant global, qu'ACT répartit avec son propre calcul.
    // Les ticks numérotés (Asile) sont exacts et ne sont jamais ajustés.
    private static bool Shared(LogSkill s) => s.Shared;

    // Total d'un joueur : la somme des compétences affichées.
    public static double PlayerTotal(LogPlayer player, int mode, IReadOnlyDictionary<string, LogTotals>? totals) =>
        Calibrated(player, mode, totals).Sum(s => s.Amount);

    // Compétences d'un joueur ; les ticks globaux valent ce qu'ACT compte en plus des coups lus un par un.
    public static List<LogSkill> Calibrated(LogPlayer player, int mode, IReadOnlyDictionary<string, LogTotals>? totals)
    {
        if (mode is < 0 or > 2) mode = 0; // onglets sans total à eux (morts, effets) : classés par dégâts
        var list = player.Book(mode).Values.ToList();
        if (totals == null || !totals.TryGetValue(player.Name, out var t) || t.Of(mode) <= 0) return list;
        if (mode == 1 && t.Shield > 0) list.AddRange(ShieldRows(player, t.Shield));
        var rest = t.Rest[mode];
        if (rest <= 0) return list;
        var ticks = list.Where(Shared).Sum(s => s.Amount);
        if (ticks <= 0)
        {
            // Aucun tick à son nom dans les lignes, mais ACT lui en attribue (plus de 0,5 % du total).
            if (rest > t.Of(mode) * 0.005)
                list.Add(new LogSkill { Name = mode == 1 ? "Soins sur la durée (HoT)" : "Dégâts sur la durée (DoT)", Amount = rest, Effective = rest, Tick = true });
            return list;
        }

        // Comme ACT : partage selon la puissance des sorts et leur nombre de ticks. Si une puissance manque, selon les montants lus.
        var shared = list.Where(Shared).ToList();
        var byWeight = shared.All(s => s.Weight > 0);
        var sum = byWeight ? shared.Sum(s => s.Weight) : ticks;
        return list.Select(s =>
        {
            if (!Shared(s)) return s;
            var amount = rest * (byWeight ? s.Weight : s.Amount) / sum;
            var factor = s.Amount > 0 ? amount / s.Amount : 0;
            return new LogSkill { Id = s.Id, Name = s.Name, Amount = amount, Effective = s.Effective * factor, Hits = s.Hits, Max = s.Max * factor, Min = s.Min * factor, Tick = true, Shared = true };
        }).ToList();
    }

    // Total de boucliers d'ACT partagé entre les sorts qui en ont posé, selon leur taille mesurée (à défaut, leur nombre).
    private static IEnumerable<LogSkill> ShieldRows(LogPlayer player, double total)
    {
        var shields = player.Shields.Values.ToList();
        if (shields.Count == 0) return new[] { new LogSkill { Name = "Boucliers", Amount = total, Effective = total, Tick = true, Shield = true } };
        var bySize = shields.All(s => s.Amount > 0);
        var sum = shields.Sum(s => bySize ? s.Amount : s.Hits);
        return shields.Select(s =>
        {
            var amount = total * (bySize ? s.Amount : s.Hits) / sum;
            return new LogSkill { Id = s.Id, Name = s.Name, Amount = amount, Effective = amount, Hits = s.Hits, Tick = true, Shield = true, FromAction = s.FromAction };
        });
    }

    private readonly MitigationBook mitigation = new(id =>
        Plugin.DataManager.GetExcelSheet<Lumina.Excel.Sheets.Status>(Dalamud.Game.ClientLanguage.English).TryGetRow(id, out var row) ? (row.Name.ExtractText(), row.Description.ExtractText()) : ("", ""));

    // Dégâts évités sur un coup reçu, au nom de chaque joueur dont une réduction était active.
    private void AddAvoided(List<MitigationBook.Share> shares)
    {
        foreach (var share in shares)
        {
            if (Owner(share.SourceId, share.SourceName, out _) is not { } player) continue;
            var name = Plugin.DataManager.GetExcelSheet<Lumina.Excel.Sheets.Status>().TryGetRow(share.Status, out var row) ? row.Name.ExtractText() : "";
            if (name.Length == 0) continue;
            var book = Get(player).Avoided;
            if (!book.TryGetValue(name, out var s)) book[name] = s = new LogSkill { Id = share.Status, Name = name, Tick = true };
            s.Amount += share.Amount;
            if (share.Hit) s.Hits++;
        }
    }

    private readonly ShieldBook shieldBook = new(IsShield);
    private static readonly Dictionary<uint, bool> shieldKinds = new();

    // Effet de bouclier : sa description anglaise parle d'annuler ou d'empêcher les dégâts.
    private static bool IsShield(uint status)
    {
        if (shieldKinds.TryGetValue(status, out var known)) return known;
        var text = Plugin.DataManager.GetExcelSheet<Lumina.Excel.Sheets.Status>(Dalamud.Game.ClientLanguage.English).TryGetRow(status, out var row) ? row.Description.ExtractText() : "";
        return shieldKinds[status] = text.Contains("nullifying damage", StringComparison.OrdinalIgnoreCase) || text.Contains("preventing damage", StringComparison.OrdinalIgnoreCase);
    }

    private void AddShield(ShieldBook.Cast cast)
    {
        if (!inCombat || Owner(cast.SourceId, cast.SourceName, out _) is not { } player) return;
        var name = cast.ActionName;
        if (cast.Action == 0) name = Plugin.DataManager.GetExcelSheet<Lumina.Excel.Sheets.Status>().TryGetRow(cast.Status, out var row) ? row.Name.ExtractText() : "";
        if (name.Length == 0) return;
        name += " (bouclier)";
        var book = Get(player).Shields;
        if (!book.TryGetValue(name, out var s)) book[name] = s = new LogSkill { Id = cast.Action != 0 ? cast.Action : cast.Status, Name = name, FromAction = cast.Action != 0 };
        s.Amount += cast.Amount;
        s.Hits++;
    }

    // Combats précédents, du plus récent au plus ancien : les 100 derniers, gardés aussi sur le disque.
    private const int Kept = 100;
    public List<LogFight> History { get; } = new();
    public string CurrentTitle => currentTitle;
    public DateTime CurrentStart => currentStart;
    private string currentTitle = "";
    private DateTime currentStart = DateTime.Now;

    private static string ZoneName()
    {
        try
        {
            if (Plugin.DataManager.GetExcelSheet<Lumina.Excel.Sheets.TerritoryType>().TryGetRow(Plugin.ClientState.TerritoryType, out var row))
            {
                var name = row.PlaceName.ValueNullable?.Name.ExtractText() ?? "";
                if (name.Length > 0) return name;
            }
        }
        catch { /* zone inconnue */ }
        return "Combat";
    }

    // Le combat qui vient de finir est rangé dans l'historique avant que le suivant ne commence.
    private void Archive()
    {
        if (first == null || players.Count == 0) return;
        var fight = new LogFight { Title = currentTitle, Start = currentStart, Seconds = actSeconds > 0 ? actSeconds : Math.Max(1, (last - first.Value).TotalSeconds), Players = players.Values.ToList(), Totals = totals, Visit = currentVisit, Deaths = deaths };
        History.Insert(0, fight);
        store.Save(fight);
        while (History.Count > Kept) Delete(History[^1]);
    }

    // Une ligne d'ACT. Les 3 dernières secondes sont gardées pour le début d'un combat ; le reste ne compte que pendant le combat
    // (et un instant après, pour les derniers ticks).
    public void Process(string[] line)
    {
        var now = DateTime.UtcNow;
        try { if (shieldBook.Read(line, now) is { } cast) AddShield(cast); }
        catch { /* ligne inattendue : ignorée */ }
        try
        {
            if (line[0] is "37" or "38")
            {
                var absorbed = mitigation.Absorbed(line, now);
                if (inCombat || (now - combatEnd).TotalSeconds < 4) AddAvoided(absorbed);
                return;
            }

            mitigation.Read(line, now);
        }
        catch { /* ligne inattendue : ignorée */ }

        try
        {
            var counted = inCombat || (now - combatEnd).TotalSeconds < 4;
            if (deathBook.Read(line, now) is { } death && counted && first is { } began)
            {
                death.At = (now - began).TotalSeconds;
                death.Clock = DateTime.Now;
                death.Fight = currentTitle;
                deaths.Add(death);
            }

            effectBook.Read(line, now, inCombat ? first : null, EffectsOf);
        }
        catch { /* ligne inattendue : ignorée */ }

        if (line[0] == "25") return;
        if (line[0] == "03") Apply(line, now);
        // Effets posés et retirés : suivis en permanence, même hors combat.
        else if (line[0] is "26" or "30") overTime.StatusLine(line, now);
        else
        {
            recent.Add((now, line));
            if (recent.Count > 4000 || (recent.Count > 0 && (now - recent[0].Time).TotalSeconds > 10))
                recent.RemoveAll(r => (now - r.Time).TotalSeconds > 5);
            if (inCombat || (now - combatEnd).TotalSeconds < 4) Apply(line, now);
        }
    }

    // Noms de ce que les joueurs ont frappé dans cette zone (lus aussi depuis le fil d'IINACT, qui change les majuscules).
    private readonly System.Collections.Concurrent.ConcurrentDictionary<string, bool> enemies = new(StringComparer.OrdinalIgnoreCase);
    public bool IsEnemy(string name) => enemies.ContainsKey(name);

    private LogPlayer Get(string name)
    {
        if (!players.TryGetValue(name, out var p)) players[name] = p = new LogPlayer { Name = name, Job = jobs.TryGetValue(name, out var j) ? j : 0 };
        return p;
    }

    // Joueur à qui reviennent les actions : le lanceur, ou le propriétaire s'il s'agit d'un familier. Null pour un ennemi ou un inconnu.
    private string? Owner(string sourceId, string sourceName, out string? pet)
    {
        pet = null;
        if (sourceId.StartsWith("10", StringComparison.Ordinal)) return sourceName;
        if (!sourceId.StartsWith("4", StringComparison.Ordinal)) return null;
        // Ennemi sans propriétaire connu : on ne le recherche qu'une fois toutes les 3 secondes.
        if (noOwnerUntil.TryGetValue(sourceId, out var until) && DateTime.UtcNow < until) return null;
        if (!ownerCache.TryGetValue(sourceId, out var owner))
        {
            owner = null;
            if (owners.TryGetValue(sourceId, out var ownerId) && names.TryGetValue(ownerId, out var ownerName)) owner = ownerName;
            else if (Plugin.Objects.SearchByEntityId(Hex(sourceId)) is Dalamud.Game.ClientState.Objects.Types.IBattleNpc npc
                     && npc.OwnerId != 0 && npc.OwnerId != 0xE0000000
                     && Plugin.Objects.SearchByEntityId(npc.OwnerId) is Dalamud.Game.ClientState.Objects.SubKinds.IPlayerCharacter pc)
                owner = pc.Name.TextValue;
            // Un propriétaire connu est gardé ; sinon on réessaiera (le familier peut apparaître plus tard).
            if (owner != null) ownerCache[sourceId] = owner;
            else
            {
                noOwnerUntil[sourceId] = DateTime.UtcNow.AddSeconds(3);
                if (noOwnerUntil.Count > 2000) noOwnerUntil.Clear();
            }
        }

        if (owner != null) pet = sourceName;
        return owner;
    }

    private static void Add(Dictionary<string, LogSkill> book, uint id, string name, double amount, bool crit, bool direct, bool tick, uint sequence, bool shared = false, double weight = 0, double effective = 0)
    {
        if (!book.TryGetValue(name, out var s)) book[name] = s = new LogSkill { Id = id, Name = name, Tick = tick, Shared = shared };
        s.Weight += weight;
        s.Amount += amount;
        s.Effective += effective;
        s.Hits++;
        if (crit) s.Crits++;
        if (direct) s.Directs++;
        s.Max = Math.Max(s.Max, amount);
        s.Min = Math.Min(s.Min, amount);
        if (!tick && sequence != s.LastSequence)
        {
            s.Casts++;
            s.LastSequence = sequence;
        }
    }

    private void Touch(DateTime time)
    {
        first ??= time;
        last = time;
    }

    private void Apply(string[] line, DateTime time)
    {
        try
        {
            switch (line[0])
            {
                // Combattant : nom, job et propriétaire (familiers).
                case "03" when line.Length > 6:
                {
                    names[line[2]] = line[3];
                    if (line[2].StartsWith("10", StringComparison.Ordinal)) jobs[line[3]] = Hex(line[4]);
                    var owner = line[6];
                    if (owner.Length > 0 && owner != "0" && owner != "0000" && owner != "00000000") owners[line[2]] = owner;
                    break;
                }

                // Compétence (21 : une cible, 22 : une cible d'une attaque de zone).
                case "21" or "22" when line.Length > 44:
                    Ability(line, time);
                    break;

                // Tick d'un effet sur la durée.
                case "24" when line.Length > 18:
                    TickLine(line, time);
                    break;
            }
        }
        catch { /* ligne inattendue : ignorée */ }
    }

    private void Ability(string[] line, DateTime time)
    {
        var sourceId = line[2];
        var sourceName = line[3];
        var abilityId = Hex(line[4]);
        var ability = line[5];
        var targetId = line[6];
        var targetName = line[7];
        var sequence = Hex(line[44]);

        // Premier effet de dégâts et premier effet de soin de la ligne.
        var damage = -1.0;
        var heal = -1.0;
        uint damageFlags = 0, healFlags = 0;
        for (var i = 8; i + 1 < 24; i += 2)
        {
            var flags = Hex(line[i]);
            var kind = flags & 0xFF;
            if (damage < 0 && kind is 3 or 5 or 6) { damage = Decode(Hex(line[i + 1])); damageFlags = flags; }
            else if (heal < 0 && kind == 4) { heal = Decode(Hex(line[i + 1])); healFlags = flags; }
        }

        if (damage < 0 && heal < 0) return;
        var player = Owner(sourceId, sourceName, out var pet);
        var name = pet != null ? $"{ability} ({pet})" : ability;

        if (damage >= 0)
        {
            if (player != null && targetId.StartsWith("4", StringComparison.Ordinal))
            {
                if (targetName.Length > 0) enemies[targetName] = true;
                Add(Get(player).Damage, abilityId, name, damage, (damageFlags & 0x2000) != 0, (damageFlags & 0x4000) != 0, false, sequence);
                Touch(time);
            }
            else if (player == null && targetId.StartsWith("10", StringComparison.Ordinal))
            {
                Add(Get(targetName).Taken, abilityId, ability, damage, false, false, false, sequence);
                AddAvoided(mitigation.Split(sourceId, targetId, damageFlags, damage, time));
            }
        }

        // Un soin noté sur un ennemi (attaque qui soigne) revient au lanceur : ce sont ses PV qui comptent.
        var onSelf = targetId.StartsWith("4", StringComparison.Ordinal);
        if (heal >= 0 && player != null && (onSelf || targetId.StartsWith("10", StringComparison.Ordinal)))
        {
            var effective = onSelf ? Effective(heal, line[34], line[35]) : Effective(heal, line[24], line[25]);
            Add(Get(player).Heal, abilityId, name, heal, (healFlags & 0x200000) != 0, false, false, sequence, effective: effective);
            Touch(time);
        }
    }

    // Comme ACT : le soin utile est limité aux PV qui manquaient au moment du soin.
    private static double Effective(double heal, string current, string max) =>
        double.TryParse(current, NumberStyles.Float, CultureInfo.InvariantCulture, out var hp) && double.TryParse(max, NumberStyles.Float, CultureInfo.InvariantCulture, out var full) && full > 0
            ? Math.Min(heal, Math.Max(0, full - hp)) : heal;

    private void TickLine(string[] line, DateTime time)
    {
        var kind = line[4];
        if (kind is not ("DoT" or "HoT")) return;
        var targetId = line[2];
        var targetName = line[3];
        var effect = Hex(line[5]);
        var amount = Hex(line[6]);
        if (amount == 0) return;
        var useful = kind == "HoT" ? Effective(amount, line[7], line[8]) / amount : 0;
        if (effect != 0)
        {
            overTime.MarkExact(effect);
            Tick(kind, targetId, targetName, line[17], line[18], effect, amount, false, 0, useful, time);
            return;
        }

        var shares = overTime.Split(targetId, kind == "HoT", amount, time);
        if (shares.Count == 0) Tick(kind, targetId, targetName, line[17], line[18], 0, amount, true, 0, useful, time);
        foreach (var s in shares) Tick(kind, targetId, targetName, s.SourceId, s.SourceName, s.Status, s.Amount, true, s.Weight, useful, time);
    }

    // Un tick (ou sa part) au nom de l'effet et du joueur qui l'a posé. useful : part du soin vraiment utile (0 à 1).
    private void Tick(string kind, string targetId, string targetName, string sourceId, string sourceName, uint effect, double amount, bool shared, double weight, double useful, DateTime time)
    {
        var status = effect != 0 && Plugin.DataManager.GetExcelSheet<Lumina.Excel.Sheets.Status>().TryGetRow(effect, out var row) ? row.Name.ExtractText() : "";
        var player = Owner(sourceId, sourceName, out var pet);
        var baseName = status.Length > 0 ? status : kind == "HoT" ? "Soin sur la durée" : "Dégâts sur la durée";
        var name = baseName + (pet != null ? $" ({pet})" : "") + (kind == "HoT" ? " (HoT)" : " (DoT)");

        if (kind == "DoT")
        {
            if (player != null && targetId.StartsWith("4", StringComparison.Ordinal))
            {
                Add(Get(player).Damage, effect, name, amount, false, false, true, 0, shared, weight);
                Touch(time);
            }
            else if (player == null && targetId.StartsWith("10", StringComparison.Ordinal))
            {
                Add(Get(targetName).Taken, effect, baseName + " (DoT)", amount, false, false, true, 0, shared, weight);
            }
        }
        else if (player != null)
        {
            Add(Get(player).Heal, effect, name, amount, false, false, true, 0, shared, weight, amount * useful);
            Touch(time);
        }
    }
}
