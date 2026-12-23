using System.Globalization;

namespace JolieAuras;

// Le jeu n'envoie qu'un montant par cible pour tous les DoT (ou tous les HoT) réunis, sans dire de quels sorts il vient.
// On suit donc les effets posés et retirés (lignes 26 et 30 d'ACT) pour partager chaque tick entre les effets actifs :
// un seul effet actif reçoit tout le tick ; à plusieurs, on partage selon la valeur mesurée quand chacun était seul,
// sinon selon la puissance de chaque sort.
public sealed class OverTime
{
    // Weight : puissance du sort (0 si inconnue), qui sert à partager le total d'ACT comme il le fait lui-même.
    public readonly record struct Share(uint Status, string SourceId, string SourceName, double Amount, double Weight);

    private sealed class Active
    {
        public uint Status;
        public string SourceId = "", SourceName = "";
        public DateTime Until;
        public DateTime? Removed;
    }

    private readonly Func<uint, (bool Dot, bool Hot)> kindOf;
    private readonly Dictionary<string, List<Active>> targets = new();
    // Valeur moyenne d'un tick quand l'effet était seul sur sa cible.
    private readonly Dictionary<(string Source, uint Status), double> alone = new();
    // Effets que le jeu envoie avec leur propre numéro (zones comme Asile) : ils ne font jamais partie du montant global.
    private readonly HashSet<uint> exact = new();

    public OverTime(Func<uint, (bool Dot, bool Hot)> kindOf) => this.kindOf = kindOf;

    // Puissance par tick au niveau maximum, lue dans les fichiers du jeu (numéro d'effet → puissance).
    private static readonly Dictionary<uint, int> Potency = new()
    {
        // DoT
        [143] = 30, [144] = 50, [1871] = 85,                                                    // Vent, Extra Vent, Dia
        [161] = 45, [162] = 30, [163] = 50, [1210] = 35, [3871] = 60, [3872] = 40,              // Foudre
        [179] = 20, [189] = 40, [1895] = 85, [3883] = 140,                                      // Érudit
        [838] = 50, [843] = 60, [1881] = 70,                                                    // Conjonction
        [2614] = 40, [2615] = 60, [2616] = 90, [3897] = 40,                                     // Sage
        [118] = 40, [2719] = 45, [124] = 15, [129] = 20, [1200] = 20, [1201] = 25, [1228] = 50, // Dragon, barde, samouraï
        [248] = 30, [1837] = 120, [1838] = 60, [1866] = 50,                                     // Paladin, pistosabreur, machiniste
        // HoT
        [158] = 250, [150] = 150, [3880] = 175, [3986] = 175, [3904] = 200,                     // Mage blanc
        [835] = 250, [836] = 150, [3894] = 175, [1879] = 100, [956] = 100,                      // Astromancien
        [315] = 80, [3885] = 100, [2617] = 100, [2620] = 130, [2938] = 100,                     // Érudit, sage
        [1835] = 300, [2108] = 100, [3900] = 300, [2676] = 250, [3854] = 200, [2695] = 100,     // Tanks, samouraï, danseur
    };

    private static uint Hex(string text) => uint.TryParse(text, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var v) ? v : 0;

    public void MarkExact(uint status) => exact.Add(status);

    // Les valeurs mesurées ne valent que pour un même niveau : oubliées en changeant de zone (synchronisation de niveau).
    public void ForgetValues() => alone.Clear();

    // 26 : effet posé (ou renouvelé). 30 : effet retiré. 2 = effet, 4 = durée, 5 et 6 = source, 7 = cible.
    public void StatusLine(string[] line, DateTime now)
    {
        if (line.Length < 9) return;
        var status = Hex(line[2]);
        var (dot, hot) = kindOf(status);
        if (!dot && !hot) return;
        var target = line[7];
        if (!targets.TryGetValue(target, out var list))
        {
            if (line[0] == "30") return;
            if (targets.Count > 500) Prune(now);
            targets[target] = list = new List<Active>();
        }

        var known = list.Find(a => a.Status == status && a.SourceId == line[5]);
        if (line[0] == "30")
        {
            if (known != null) known.Removed = now;
            return;
        }

        if (known == null) list.Add(known = new Active { Status = status, SourceId = line[5] });
        known.SourceName = line[6];
        known.Removed = null;
        var seconds = double.TryParse(line[4], NumberStyles.Float, CultureInfo.InvariantCulture, out var d) && d > 0 ? d : 3600;
        known.Until = now.AddSeconds(Math.Min(seconds, 3600) + 3);
    }

    private void Prune(DateTime now)
    {
        foreach (var key in targets.Keys.ToList())
        {
            targets[key].RemoveAll(a => a.Until < now || a.Removed != null);
            if (targets[key].Count == 0) targets.Remove(key);
        }
    }

    // Parts d'un tick global. Vide si aucun effet connu n'est actif (effet posé avant la connexion, par exemple).
    public List<Share> Split(string target, bool heal, double amount, DateTime now)
    {
        var result = new List<Share>();
        if (!targets.TryGetValue(target, out var list)) return result;
        list.RemoveAll(a => a.Until < now || (a.Removed is { } r && (now - r).TotalSeconds > 1));

        var able = list.Where(a => !exact.Contains(a.Status) && (heal ? kindOf(a.Status).Hot : kindOf(a.Status).Dot)).ToList();
        // Un effet retiré à l'instant ne compte que s'il n'y en a pas d'autre (dernier tick arrivé juste après son retrait).
        var active = able.Where(a => a.Removed == null).ToList();
        if (active.Count == 0) active = able;
        if (active.Count == 0) return result;

        if (active.Count == 1)
        {
            var only = active[0];
            if (able.Count == 1)
            {
                var key = (only.SourceId, only.Status);
                alone[key] = alone.TryGetValue(key, out var before) ? before * 0.7 + amount * 0.3 : amount;
            }

            result.Add(new Share(only.Status, only.SourceId, only.SourceName, amount, Potency.GetValueOrDefault(only.Status)));
            return result;
        }

        var measured = active.All(a => alone.ContainsKey((a.SourceId, a.Status)));
        var weights = active.Select(a => measured ? alone[(a.SourceId, a.Status)] : Potency.TryGetValue(a.Status, out var p) ? p : 100.0).ToList();
        var sum = weights.Sum();
        for (var i = 0; i < active.Count; i++)
            result.Add(new Share(active[i].Status, active[i].SourceId, active[i].SourceName, amount * weights[i] / sum, Potency.GetValueOrDefault(active[i].Status)));
        return result;
    }
}
