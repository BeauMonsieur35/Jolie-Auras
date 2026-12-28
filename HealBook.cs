namespace JolieAuras;

// Montants des soins, retenus par soigneur et par sort, pour prédire ceux qui sont en cours d'incantation.
// Ne lit rien dans le jeu : on lui donne les soins reçus et l'heure.
public sealed class HealBook
{
    private const int Kept = 3;
    private const int Rated = 5;
    private const double Landing = 1.5; // le jeu annonce un soin un peu avant de l'ajouter aux PV

    private readonly Dictionary<(uint Caster, uint Action), List<uint>> known = new();
    private readonly Dictionary<uint, List<float>> rates = new(); // soin par point de puissance de chaque soigneur
    private readonly Dictionary<uint, (uint Action, double At)> done = new();
    private readonly List<Arrival> arrivals = new();

    private sealed class Arrival
    {
        public uint Caster, Target, Amount, Hp;
        public double Until;
    }

    public void Clear()
    {
        known.Clear();
        rates.Clear();
        done.Clear();
        arrivals.Clear();
    }

    // Soin annoncé par le jeu. « hp » : PV de la cible à cet instant.
    public void Seen(uint caster, uint action, uint target, uint amount, bool critical, uint hp, double now, int potency = 0)
    {
        if (amount == 0) return;
        done[caster] = (action, now);
        arrivals.Add(new Arrival { Caster = caster, Target = target, Amount = amount, Hp = hp, Until = now + Landing });
        if (critical) return;
        if (!known.TryGetValue((caster, action), out var list)) known[(caster, action)] = list = new List<uint>();
        list.Add(amount);
        if (list.Count > Kept) list.RemoveAt(0);
        if (potency <= 0) return;
        if (!rates.TryGetValue(caster, out var each)) rates[caster] = each = new List<float>();
        each.Add(amount / (float)potency);
        if (each.Count > Rated) each.RemoveAt(0);
    }

    // Soin attendu d'une incantation ; 0 : soin déjà annoncé (juste avant la fin de l'incantation), ou sort inconnu.
    // Sort jamais vu : sa puissance × le rendement de ce soigneur sur ses autres sorts, ou celui donné (« guess »).
    public uint Expected(uint caster, uint action, float elapsed, float total, double now, int potency = 0, float guess = 0)
    {
        if (done.TryGetValue(caster, out var last) && last.Action == action && now - last.At < Landing && elapsed > total * 0.5f) return 0;
        // Valeur du milieu : un bonus de passage ne fausse pas la suite.
        if (known.TryGetValue((caster, action), out var list)) return Middle(list);
        return (uint)MathF.Round(potency * (rates.TryGetValue(caster, out var each) ? Middle(each) : guess));

        static T Middle<T>(List<T> values) => values.Order().ElementAt((values.Count - 1) / 2);
    }

    // Soins annoncés mais pas encore dans les PV. Ils s'effacent dès que les PV montent.
    public IEnumerable<(uint Caster, uint Target, uint Amount)> Landings(Func<uint, uint?> hpOf, double now)
    {
        for (var i = arrivals.Count - 1; i >= 0; i--)
        {
            var a = arrivals[i];
            if (hpOf(a.Target) is not { } hp || now > a.Until || hp > a.Hp) { arrivals.RemoveAt(i); continue; }
            a.Hp = hp; // des dégâts entre-temps : la remontée se compte depuis le plus bas
        }

        return arrivals.Select(a => (a.Caster, a.Target, a.Amount)).ToList();
    }
}
