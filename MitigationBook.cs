using System.Globalization;

namespace JolieAuras;

// Dégâts évités grâce aux réductions, estimés comme le fait FFLogs : le journal d'ACT ne donne que le coup déjà réduit.
// On suit les effets posés et retirés (lignes 26 et 30), sur le joueur touché et sur l'ennemi qui frappe ;
// à chaque coup, on calcule ce qu'il aurait fait sans eux, et l'écart est partagé entre les réductions actives.
public sealed class MitigationBook
{
    // Hit : à compter comme un coup réduit (faux pour le complément d'un coup déjà compté).
    public readonly record struct Share(uint Status, string SourceId, string SourceName, double Amount, bool Hit);

    // Physical et Magic : pourcentage retiré à chaque type de dégâts. OnEnemy : l'effet est posé sur l'ennemi.
    private readonly record struct Cut(int Physical, int Magic, bool OnEnemy = false);

    private sealed class Active
    {
        public uint Status;
        public string Name = "", SourceId = "", SourceName = "";
        public DateTime Since, Until;
    }

    // Pourcentages des infobulles du jeu, par nom anglais de l'effet.
    private static readonly Dictionary<string, Cut> Cuts = new(StringComparer.OrdinalIgnoreCase)
    {
        // Tanks
        ["Rampart"] = new(20, 20), ["Reprisal"] = new(10, 10, true),
        ["Sentinel"] = new(30, 30), ["Guardian"] = new(40, 40), ["Sheltron"] = new(15, 15), ["Holy Sheltron"] = new(15, 15),
        ["Knight's Resolve"] = new(15, 15), ["Intervention"] = new(10, 10), ["Arms Up"] = new(15, 15),
        ["Vengeance"] = new(30, 30), ["Damnation"] = new(40, 40), ["Raw Intuition"] = new(10, 10), ["Bloodwhetting"] = new(10, 10),
        ["Stem the Flow"] = new(10, 10), ["Nascent Glint"] = new(10, 10),
        ["Shadow Wall"] = new(30, 30), ["Shadowed Vigil"] = new(40, 40), ["Dark Mind"] = new(10, 20), ["Dark Missionary"] = new(5, 10), ["Oblation"] = new(10, 10),
        ["Nebula"] = new(30, 30), ["Great Nebula"] = new(40, 40), ["Camouflage"] = new(10, 10), ["Heart of Light"] = new(5, 10),
        ["Heart of Stone"] = new(15, 15), ["Heart of Corundum"] = new(15, 15), ["Clarity of Corundum"] = new(15, 15),
        // Soigneurs
        ["Temperance"] = new(10, 10), ["Aquaveil"] = new(15, 15), ["Confession"] = new(10, 10),
        ["Sacred Soil"] = new(10, 10), ["Fey Illumination"] = new(0, 5), ["Seraphic Illumination"] = new(0, 5), ["Desperate Measures"] = new(10, 10),
        ["Collective Unconscious"] = new(10, 10), ["Exaltation"] = new(10, 10), ["The Bole"] = new(10, 10), ["Sun Sign"] = new(10, 10),
        ["Kerachole"] = new(10, 10), ["Taurochole"] = new(10, 10), ["Holos"] = new(10, 10),
        // DPS (les trois premiers passent à 15 % au niveau 88)
        ["Troubadour"] = new(10, 10), ["Tactician"] = new(10, 10), ["Shield Samba"] = new(10, 10), ["Magick Barrier"] = new(0, 10),
        ["Feint"] = new(10, 5, true), ["Addle"] = new(5, 10, true), ["Dismantled"] = new(10, 10, true),
        ["Riddle of Earth"] = new(20, 20), ["Third Eye"] = new(10, 10), ["Tengentsu"] = new(10, 10), ["Tengentsu's Foresight"] = new(10, 10),
    };

    private readonly Func<uint, (string Name, string Description)> english;
    private readonly Dictionary<uint, string?> known = new();
    private readonly Dictionary<string, List<Active>> targets = new();
    private readonly Dictionary<string, uint> levels = new();

    // Coup reçu sous un bouclier : ACT n'en donne que ce qui a dépassé, la baisse du bouclier arrive un peu après (lignes 37 et 38).
    private sealed record Pending(DateTime Time, bool Empty, List<(Active Effect, double Left)> Cuts);
    private readonly Dictionary<string, List<Pending>> pending = new();
    private readonly Dictionary<string, double> shields = new();

    // english : nom et description anglais d'un effet.
    public MitigationBook(Func<uint, (string Name, string Description)> english) => this.english = english;

    private static uint Hex(string text) => uint.TryParse(text, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var v) ? v : 0;

    // Nom anglais de l'effet s'il réduit les dégâts, sinon null.
    private string? NameOf(uint status)
    {
        if (known.TryGetValue(status, out var name)) return name;
        var (text, description) = english(status);
        // Effet gardé par le lanceur d'une zone : ceux qui sont dedans en reçoivent un autre, seul à compter.
        var reduces = new[] { "reduc", "diminish", "magic defense" }.Any(word => description.Contains(word, StringComparison.OrdinalIgnoreCase));
        var zone = description.Contains("all who enter", StringComparison.OrdinalIgnoreCase) || description.Contains("within its bounds", StringComparison.OrdinalIgnoreCase);
        return known[status] = reduces && !zone && Cuts.ContainsKey(text) ? text : null;
    }

    // 37 et 38 : bouclier de la cible, en % de ses PV max. Sa baisse après un coup donne la part absorbée, qui était réduite elle aussi.
    public List<Share> Absorbed(string[] line, DateTime now)
    {
        var result = new List<Share>();
        if (line.Length < 10 || !line[2].StartsWith("10", StringComparison.Ordinal)) return result;
        if (!double.TryParse(line[6], NumberStyles.Float, CultureInfo.InvariantCulture, out var max) || max <= 0
            || !double.TryParse(line[9], NumberStyles.Float, CultureInfo.InvariantCulture, out var percent)) return result; // forme courte : le bouclier n'y est pas
        var drop = shields.GetValueOrDefault(line[2]) - percent;
        shields[line[2]] = percent;
        if (!pending.TryGetValue(line[2], out var hits)) return result;
        hits.RemoveAll(h => (now - h.Time).TotalSeconds > 2);
        if (drop <= 0 || hits.Count == 0) return result;

        // Les coups entièrement absorbés d'abord ; à défaut, tous ceux reçus depuis la dernière lecture.
        var taken = hits.Any(h => h.Empty) ? hits.Where(h => h.Empty).ToList() : hits.ToList();
        foreach (var hit in taken) Spread(result, hit.Cuts, drop / 100 * max / taken.Count, hit.Empty);
        hits.Clear();
        return result;
    }

    // Les réductions se multiplient entre elles ; chacune reçoit une part de l'écart selon sa force.
    private static void Spread(List<Share> result, List<(Active Effect, double Left)> cuts, double amount, bool hit)
    {
        if (cuts.Count == 0 || amount <= 0) return;
        var left = cuts.Aggregate(1.0, (product, c) => product * c.Left);
        var avoided = amount / left - amount;
        foreach (var (effect, own) in cuts)
            result.Add(new Share(effect.Status, effect.SourceId, effect.SourceName, avoided * Math.Log(own) / Math.Log(left), hit));
    }

    // 03 : niveau d'un joueur. 26 : effet posé. 30 : effet retiré.
    public void Read(string[] line, DateTime now)
    {
        if (line[0] == "03")
        {
            if (line.Length > 5 && line[2].StartsWith("10", StringComparison.Ordinal)) levels[line[2]] = Hex(line[5]);
            return;
        }

        if (line[0] is not ("26" or "30") || line.Length < 9 || NameOf(Hex(line[2])) is not { } name) return;
        var status = Hex(line[2]);
        var target = line[7];
        if (Cuts[name].OnEnemy == target.StartsWith("10", StringComparison.Ordinal)) return;
        if (!targets.TryGetValue(target, out var list))
        {
            if (line[0] == "30") return;
            if (targets.Count > 500)
                foreach (var key in targets.Where(t => t.Value.All(a => a.Until < now)).Select(t => t.Key).ToList()) targets.Remove(key);
            targets[target] = list = new List<Active>();
        }

        list.RemoveAll(a => a.Until < now || (a.Status == status && a.SourceId == line[5]));
        if (line[0] == "30") return;
        var seconds = double.TryParse(line[4], NumberStyles.Float, CultureInfo.InvariantCulture, out var d) && d > 0 ? Math.Min(d, 3600) : 3600;
        list.Add(new Active { Status = status, Name = name, SourceId = line[5], SourceName = line[6], Since = now, Until = now.AddSeconds(seconds + 2) });
    }

    // Le même effet posé par deux joueurs ne se cumule pas : seul le plus récent compte.
    private IEnumerable<Active> On(string id, DateTime now) =>
        targets.TryGetValue(id, out var list) ? list.Where(a => a.Until >= now).GroupBy(a => a.Name).Select(g => g.MaxBy(a => a.Since)!) : Enumerable.Empty<Active>();

    private double Percent(Active effect, bool? magic, DateTime now)
    {
        var cut = Cuts[effect.Name];
        // Type de dégâts particulier (ni physique ni magique) : la plus petite des deux valeurs.
        double value = magic switch { true => cut.Magic, false => cut.Physical, _ => Math.Min(cut.Physical, cut.Magic) };
        if (effect.Name is "Troubadour" or "Tactician" or "Shield Samba" && levels.GetValueOrDefault(effect.SourceId) >= 88) value = 15;
        // Intervention : 10 % de plus si le paladin est lui-même sous Rempart, Sentinelle ou Garde extrême.
        if (effect.Name == "Intervention" && On(effect.SourceId, now).Any(a => a.Name is "Rampart" or "Sentinel" or "Guardian")) value += 10;
        return value / 100;
    }

    // Dégâts évités sur un coup reçu, par réduction active. flags : code du coup dans la ligne d'ACT (son type est dans le 3e octet).
    public List<Share> Split(string sourceId, string targetId, uint flags, double amount, DateTime now)
    {
        var result = new List<Share>();
        bool? magic = ((flags >> 16) & 0xF) switch { 5 => true, 1 or 2 or 3 or 4 or 7 => false, _ => null };
        var active = On(targetId, now).Concat(On(sourceId, now)).Select(a => (Effect: a, Left: 1 - Percent(a, magic, now))).Where(a => a.Left is < 1 and > 0).ToList();
        if (shields.GetValueOrDefault(targetId) > 0)
        {
            if (!pending.TryGetValue(targetId, out var hits)) pending[targetId] = hits = new List<Pending>();
            if (hits.Count > 50) hits.Clear();
            hits.Add(new Pending(now, amount <= 0, active));
        }

        Spread(result, active, amount, true);
        return result;
    }
}
