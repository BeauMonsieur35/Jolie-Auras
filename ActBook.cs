using System.Globalization;

namespace JolieAuras;

// Une compétence d'un joueur, cumulée d'après les lignes du journal de combat d'ACT.
public sealed class LogSkill
{
    public uint Id;
    public string Name = "";
    public double Amount;
    public int Casts;
    public int Hits;
    public int Crits;
    public int Directs;
    public double Max;
    public double Min = double.MaxValue;
    // Effet sur la durée (DoT ou HoT) : les touches sont des ticks, sans critique ni coup direct connus.
    public bool Tick;
    public uint LastSequence;
}

public sealed class LogPlayer
{
    public string Name = "";
    public uint Job;
    public readonly Dictionary<string, LogSkill> Damage = new();
    public readonly Dictionary<string, LogSkill> Heal = new();
    public readonly Dictionary<string, LogSkill> Taken = new();

    public Dictionary<string, LogSkill> Book(int mode) => mode switch { 1 => Heal, 2 => Taken, _ => Damage };
    public double Total(int mode) => Book(mode).Values.Sum(s => s.Amount);
}

// Un combat terminé, gardé pour être relu dans le journal.
public sealed class LogTotals
{
    public float Damage, Healed, Taken;
    public float Of(int mode) => mode switch { 1 => Healed, 2 => Taken, _ => Damage };
}

public sealed class LogFight
{
    public string Title = "";
    public DateTime Start;
    public double Seconds;
    public List<LogPlayer> Players = new();
    public Dictionary<string, LogTotals> Totals = new();
}

// Journal détaillé d'un combat : tout est additionné à partir des lignes d'ACT (compétences, ticks), sans rien recalculer d'autre.
// Utilisé sur le fil principal uniquement.
public sealed class ActBook
{
    private readonly Dictionary<string, LogPlayer> players = new();
    private readonly Dictionary<string, string> names = new();
    private readonly Dictionary<string, string> owners = new();
    private readonly Dictionary<string, uint> jobs = new();
    private readonly Dictionary<string, string?> ownerCache = new();
    private readonly Dictionary<string, DateTime> noOwnerUntil = new();
    private readonly List<(DateTime Time, string[] Line)> recent = new();

    private DateTime? first;
    private DateTime last;
    private bool inCombat;
    private DateTime combatEnd = DateTime.MinValue;

    public IReadOnlyCollection<LogPlayer> Players => players.Values;
    public bool HasData => players.Count > 0;

    // Durée du combat : de la première touche à la dernière (ou à maintenant tant que le combat dure).
    public double Seconds => first == null ? 0 : Math.Max(1, ((inCombat ? DateTime.UtcNow : last) - first.Value).TotalSeconds);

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
    public void SetCombat(bool combat)
    {
        if (combat == inCombat) return;
        inCombat = combat;
        if (combat)
        {
            Archive();
            players.Clear();
            totals = new();
            first = null;
            currentStart = DateTime.Now;
            currentTitle = ZoneName();
            var from = DateTime.UtcNow.AddSeconds(-3);
            foreach (var (time, line) in recent.Where(r => r.Time >= from).ToList()) Apply(line, time);
        }
        else combatEnd = DateTime.UtcNow;
    }

    public void Clear()
    {
        players.Clear();
        first = null;
    }

    // Totaux d'ACT (via IINACT) par joueur : le journal y cale ses effets sur la durée, pour afficher les mêmes chiffres qu'ACT.
    private Dictionary<string, LogTotals> totals = new();
    public Dictionary<string, LogTotals> Totals => totals;

    public void SetTotals(IReadOnlyList<MeterCombatant> list, bool active)
    {
        if (first == null || (inCombat && !active)) return;
        var fresh = new Dictionary<string, LogTotals>();
        foreach (var c in list) fresh[c.Name] = new LogTotals { Damage = c.Damage, Healed = c.Healed, Taken = c.DamageTaken };
        totals = fresh;
    }

    // Total d'un joueur : celui d'ACT s'il est connu, sinon la somme des lignes.
    public static double PlayerTotal(LogPlayer player, int mode, IReadOnlyDictionary<string, LogTotals>? totals) =>
        totals != null && totals.TryGetValue(player.Name, out var t) && t.Of(mode) > 0 ? t.Of(mode) : player.Total(mode);

    // Compétences d'un joueur : les effets sur la durée (ticks) sont ajustés pour que le total soit celui d'ACT, comme le fait ACT.
    public static List<LogSkill> Calibrated(LogPlayer player, int mode, IReadOnlyDictionary<string, LogTotals>? totals)
    {
        var list = player.Book(mode).Values.ToList();
        if (totals == null || !totals.TryGetValue(player.Name, out var t) || t.Of(mode) <= 0) return list;
        var direct = list.Where(s => !s.Tick).Sum(s => s.Amount);
        var ticks = list.Where(s => s.Tick).Sum(s => s.Amount);
        var wanted = t.Of(mode) - direct;
        if (ticks <= 0 || wanted <= 0) return list;
        var factor = wanted / ticks;
        return list.Select(s => s.Tick ? new LogSkill { Id = s.Id, Name = s.Name, Amount = s.Amount * factor, Casts = s.Casts, Hits = s.Hits, Crits = s.Crits, Directs = s.Directs, Max = s.Max * factor, Min = s.Min * factor, Tick = true } : s).ToList();
    }

    // Combats précédents, du plus récent au plus ancien (20 au maximum).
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
        History.Insert(0, new LogFight { Title = currentTitle, Start = currentStart, Seconds = Math.Max(1, (last - first.Value).TotalSeconds), Players = players.Values.ToList(), Totals = totals });
        if (History.Count > 20) History.RemoveRange(20, History.Count - 20);
    }

    // Une ligne d'ACT. Les 3 dernières secondes sont gardées pour le début d'un combat ; le reste ne compte que pendant le combat
    // (et un instant après, pour les derniers ticks).
    public void Process(string[] line)
    {
        var now = DateTime.UtcNow;
        if (line[0] == "03") Apply(line, now);
        else
        {
            recent.Add((now, line));
            if (recent.Count > 4000 || (recent.Count > 0 && (now - recent[0].Time).TotalSeconds > 10))
                recent.RemoveAll(r => (now - r.Time).TotalSeconds > 5);
            if (inCombat || (now - combatEnd).TotalSeconds < 4) Apply(line, now);
        }
    }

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

    private static void Add(Dictionary<string, LogSkill> book, uint id, string name, double amount, bool crit, bool direct, bool tick, uint sequence)
    {
        if (!book.TryGetValue(name, out var s)) book[name] = s = new LogSkill { Id = id, Name = name, Tick = tick };
        s.Amount += amount;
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
                Add(Get(player).Damage, abilityId, name, damage, (damageFlags & 0x2000) != 0, (damageFlags & 0x4000) != 0, false, sequence);
                Touch(time);
            }
            else if (player == null && targetId.StartsWith("10", StringComparison.Ordinal))
            {
                Add(Get(targetName).Taken, abilityId, ability, damage, false, false, false, sequence);
            }
        }

        if (heal >= 0 && player != null && targetId.StartsWith("10", StringComparison.Ordinal))
        {
            Add(Get(player).Heal, abilityId, name, heal, (healFlags & 0x2000) != 0, false, false, sequence);
            Touch(time);
        }
    }

    private void TickLine(string[] line, DateTime time)
    {
        var kind = line[4];
        if (kind is not ("DoT" or "HoT")) return;
        var targetId = line[2];
        var targetName = line[3];
        var effect = Hex(line[5]);
        var amount = Hex(line[6]);
        if (amount == 0) return;
        var status = effect != 0 && Plugin.DataManager.GetExcelSheet<Lumina.Excel.Sheets.Status>().TryGetRow(effect, out var row) ? row.Name.ExtractText() : "";
        var player = Owner(line[17], line[18], out var pet);
        var baseName = status.Length > 0 ? status : kind == "HoT" ? "Soin sur la durée" : "Dégâts sur la durée";
        var name = baseName + (pet != null ? $" ({pet})" : "") + (kind == "HoT" ? " (HoT)" : " (DoT)");

        if (kind == "DoT")
        {
            if (player != null && targetId.StartsWith("4", StringComparison.Ordinal))
            {
                Add(Get(player).Damage, effect, name, amount, false, false, true, 0);
                Touch(time);
            }
            else if (player == null && targetId.StartsWith("10", StringComparison.Ordinal))
            {
                Add(Get(targetName).Taken, effect, baseName + " (DoT)", amount, false, false, true, 0);
            }
        }
        else if (player != null)
        {
            Add(Get(player).Heal, effect, name, amount, false, false, true, 0);
            Touch(time);
        }
    }
}
