using System.Globalization;

namespace JolieAuras;

// Un coup ou un soin reçu peu avant une mort.
public sealed class DeathEvent
{
    public double Before; // secondes avant la mort
    public uint Id;
    public bool Status; // Id est celui d'un effet (tick), sinon d'une action
    public string Name = "", Source = "";
    public double Amount;
    public bool Heal;
    public double Hp, MaxHp; // PV juste avant l'événement
}

public sealed class LogDeath
{
    public string Name = "";
    public double At; // secondes depuis le début du combat
    public DateTime Clock;
    public string Fight = "";
    public List<DeathEvent> Events = new();
}

// Garde les derniers coups et soins reçus par chaque joueur, pour les relire s'il meurt.
public sealed class DeathBook
{
    private const double Window = 10;
    private readonly Dictionary<string, List<(DateTime Time, DeathEvent Event)>> recent = new();

    private static uint Hex(string text) => uint.TryParse(text, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var v) ? v : 0;
    private static double Number(string text) => double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var v) ? v : 0;

    // Valeur telle que le jeu la code (AABBCCDD) : si CC contient 0x40, la valeur vaut DDAABB, sinon AABB.
    private static double Decode(uint value) =>
        (value & 0x4000) != 0 ? ((value & 0xFF) << 16) | (value >> 16) : value >> 16;

    private static bool Player(string id) => id.StartsWith("10", StringComparison.Ordinal);

    // Renvoie la mort quand la ligne en est une (25 : cible, nom, source, nom).
    public LogDeath? Read(string[] line, DateTime now)
    {
        switch (line[0])
        {
            case "21" or "22" when line.Length > 44:
                for (var i = 8; i + 1 < 24; i += 2)
                {
                    var kind = Hex(line[i]) & 0xFF;
                    if (kind is not (3 or 4 or 5 or 6)) continue;
                    var heal = kind == 4;
                    // Un soin noté sur un ennemi (attaque qui soigne) revient au lanceur.
                    var self = heal && !Player(line[6]);
                    var target = self ? line[2] : line[6];
                    if (!Player(target)) continue;
                    var amount = Decode(Hex(line[i + 1]));
                    Keep(target, now, new DeathEvent { Id = Hex(line[4]), Name = line[5], Source = line[3], Amount = amount, Heal = heal, Hp = Number(line[self ? 34 : 24]), MaxHp = Number(line[self ? 35 : 25]) });
                }

                return null;

            case "24" when line.Length > 18 && line[4] is "DoT" or "HoT":
            {
                if (!Player(line[2])) return null;
                var heal = line[4] == "HoT";
                Keep(line[2], now, new DeathEvent { Id = Hex(line[5]), Status = true, Name = heal ? "Soins sur la durée" : "Dégâts sur la durée", Source = line[18], Amount = Hex(line[6]), Heal = heal, Hp = Number(line[7]), MaxHp = Number(line[8]) });
                return null;
            }

            case "25" when line.Length > 3 && Player(line[2]):
            {
                var death = new LogDeath { Name = line[3] };
                if (recent.Remove(line[2], out var list))
                    foreach (var (time, e) in list)
                    {
                        var before = (now - time).TotalSeconds;
                        if (before > Window) continue;
                        e.Before = before;
                        death.Events.Add(e);
                    }

                return death;
            }
        }

        return null;
    }

    private void Keep(string target, DateTime now, DeathEvent e)
    {
        if (!recent.TryGetValue(target, out var list)) recent[target] = list = new();
        list.Add((now, e));
        if (list.Count > 60 || (now - list[0].Time).TotalSeconds > Window * 2) list.RemoveAll(x => (now - x.Time).TotalSeconds > Window);
    }
}

// Temps pendant lequel un effet posé par un joueur était actif (sur au moins une cible).
public sealed class LogEffect
{
    public uint Id;
    public string Name = "";
    public bool Enemy; // DoT ou débuff sur un ennemi ; sinon buff sur des joueurs
    public int Applied;
    public double Active; // secondes, sans compter deux fois les moments où plusieurs cibles l'avaient
    public double Until;  // fin de la dernière période comptée, en secondes depuis le début du combat
}

// Suit les effets posés et retirés (lignes 26 et 30 d'ACT). Les effets permanents (posture, repas…) sont ignorés.
public sealed class EffectBook
{
    private const double LongestSeconds = 120;

    private sealed class Active
    {
        public uint Status;
        public string Name = "", SourceId = "", SourceName = "", Target = "";
        public bool Enemy;
        public DateTime From, Until, AppliedAt;
        public double Full;
        public DateTime CountedAt; // dernière pose comptée
    }

    // Catégorie de l'effet dans les données du jeu : 1 bénéfique, 2 nuisible.
    private readonly Func<uint, int> categoryOf;
    private readonly List<Active> active = new();

    public EffectBook(Func<uint, int> categoryOf) => this.categoryOf = categoryOf;

    // find : le joueur du combat en cours à qui revient cet effet, ou null. start : début du combat, null hors combat.
    public delegate Dictionary<string, LogEffect>? Finder(string sourceId, string sourceName);

    public void Read(string[] line, DateTime now, DateTime? start, Finder find)
    {
        if (line[0] == "25" && line.Length > 3)
        {
            foreach (var a in active.Where(a => a.Target == line[2]).ToList()) Close(a, now, start, find);
            return;
        }

        if (line[0] is not ("26" or "30") || line.Length < 9) return;
        var status = uint.TryParse(line[2], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var id) ? id : 0;
        var known = active.Find(a => a.Status == status && a.SourceId == line[5] && a.Target == line[7]);
        if (line[0] == "30")
        {
            if (known != null) Close(known, now, start, find);
            return;
        }

        if (!double.TryParse(line[4], NumberStyles.Float, CultureInfo.InvariantCulture, out var seconds) || seconds <= 0 || seconds > LongestSeconds) return;
        var category = categoryOf(status);
        var onEnemy = line[7].StartsWith("4", StringComparison.Ordinal);
        if (line[3].Length == 0 || !(category == 2 ? onEnemy : category == 1 && line[7].StartsWith("10", StringComparison.Ordinal))) return;
        if (!line[5].StartsWith("10", StringComparison.Ordinal) && !line[5].StartsWith("4", StringComparison.Ordinal)) return;

        if (known != null && known.Until < now) { Close(known, now, start, find); known = null; }
        // Le même effet posé sur plusieurs cibles d'un coup ne compte que pour une pose.
        var together = active.Any(a => a.Status == status && a.SourceId == line[5] && (now - a.AppliedAt).TotalSeconds < 1);
        if (known == null) active.Add(known = new Active { Status = status, Name = line[3], SourceId = line[5], SourceName = line[6], Target = line[7], Enemy = onEnemy, From = now });
        // Une durée plus courte que la durée pleine : l'effet perd une charge, il n'est pas reposé.
        else if (seconds < known.Full * 0.95) { known.Until = now.AddSeconds(seconds); return; }

        known.Full = Math.Max(known.Full, seconds);
        known.Until = now.AddSeconds(seconds);
        known.AppliedAt = now;
        // Effet renouvelé sans cesse par la proximité (partenaire de danse, zone au sol) : une seule pose.
        var renewed = (now - known.CountedAt).TotalSeconds < known.Full * 0.1;
        known.CountedAt = now;
        if (start != null && !together && !renewed && Effect(known, find) is { } effect) effect.Applied++;
    }

    private static LogEffect? Effect(Active a, Finder find)
    {
        if (find(a.SourceId, a.SourceName) is not { } effects) return null;
        var key = (a.Enemy ? "-" : "+") + a.Name;
        if (!effects.TryGetValue(key, out var effect)) effects[key] = effect = new LogEffect { Id = a.Status, Name = a.Name, Enemy = a.Enemy };
        return effect;
    }

    private void Close(Active a, DateTime now, DateTime? start, Finder find)
    {
        if (start is { } s) Flush(now, s, find);
        active.Remove(a);
    }

    // Compte le temps écoulé depuis la dernière fois. À appeler régulièrement et à la fin du combat.
    public void Flush(DateTime now, DateTime start, Finder find)
    {
        // Du plus ancien au plus récent : deux périodes qui se recouvrent ne comptent qu'une fois.
        foreach (var a in active.OrderBy(a => a.From).ToList())
        {
            var end = a.Until < now ? a.Until : now;
            var from = Math.Max(0, (a.From - start).TotalSeconds);
            var to = (end - start).TotalSeconds;
            if (to > from && Effect(a, find) is { } effect)
            {
                from = Math.Max(from, effect.Until);
                if (to > from) effect.Active += to - from;
                effect.Until = Math.Max(effect.Until, to);
                a.From = end;
            }
        }

        active.RemoveAll(a => (now - a.Until).TotalSeconds > 5);
    }

    // Nouveau combat : les effets déjà en place comptent depuis son début, et ceux posés juste avant comptent pour une pose.
    public void Restart(DateTime now)
    {
        foreach (var a in active) a.From = a.AppliedAt;
        active.RemoveAll(a => a.Until < now);
    }

    // Poses faites dans les secondes avant le premier coup.
    public void CountRecent(DateTime from, Finder find)
    {
        foreach (var group in active.Where(a => a.AppliedAt >= from).GroupBy(a => (a.Status, a.SourceId)))
            if (Effect(group.First(), find) is { } effect && effect.Applied == 0) effect.Applied = 1;
    }
}
