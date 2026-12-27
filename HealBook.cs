namespace JolieAuras;

// Montants des soins, retenus par soigneur et par sort, pour prédire ceux qui sont en cours d'incantation.
// Ne lit rien dans le jeu : on lui donne les soins reçus et l'heure.
public sealed class HealBook
{
    private const int Kept = 3;
    private const double Landing = 1.5; // le jeu annonce un soin un peu avant de l'ajouter aux PV

    private readonly Dictionary<(uint Caster, uint Action), List<uint>> known = new();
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
        done.Clear();
        arrivals.Clear();
    }

    // Soin annoncé par le jeu. « hp » : PV de la cible à cet instant.
    public void Seen(uint caster, uint action, uint target, uint amount, bool critical, uint hp, double now)
    {
        if (amount == 0) return;
        done[caster] = (action, now);
        arrivals.Add(new Arrival { Caster = caster, Target = target, Amount = amount, Hp = hp, Until = now + Landing });
        if (critical) return;
        if (!known.TryGetValue((caster, action), out var list)) known[(caster, action)] = list = new List<uint>();
        list.Add(amount);
        if (list.Count > Kept) list.RemoveAt(0);
    }

    // Soin attendu d'une incantation ; 0 : montant encore inconnu, ou soin déjà annoncé (juste avant la fin de l'incantation).
    public uint Expected(uint caster, uint action, float elapsed, float total, double now)
    {
        if (done.TryGetValue(caster, out var last) && last.Action == action && now - last.At < Landing && elapsed > total * 0.5f) return 0;
        if (!known.TryGetValue((caster, action), out var list)) return 0;
        // Valeur du milieu : un bonus de passage ne fausse pas la suite.
        return list.Order().ElementAt((list.Count - 1) / 2);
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
