namespace JolieAuras;

// IINACT devine les alliés de proche en proche ; un ennemi qui en soigne un autre suffit à l'embrouiller. Il perd alors
// des joueurs en plein combat, puis les retrouve une seconde plus tard, ou jamais.
// Ceux déjà vus restent jusqu'au combat suivant, avec leurs derniers chiffres.
// Il prend aussi des ennemis pour des alliés : ce qu'un joueur a frappé sort du total. En alliance, tout ce qui n'est pas un joueur.
public sealed class MeterHold
{
    private readonly Dictionary<string, MeterCombatant> seen = new();

    public MeterEncounter Keep(MeterEncounter encounter, bool fresh, Func<string, bool> enemy)
    {
        if (fresh) seen.Clear();
        // Les chiffres d'un joueur perdu ne reculent jamais.
        var ahead = encounter.Combatants.Where(c => c.Held && seen.TryGetValue(c.Name, out var last) && (last.Damage > c.Damage || last.Healed > c.Healed)).Select(c => c.Name).ToHashSet();
        foreach (var c in encounter.Combatants)
            if (!ahead.Contains(c.Name) && c.Name != "YOU" && Ally(c) && (c.Damage > 0 || c.Healed > 0)) seen[c.Name] = c;
        var names = encounter.Combatants.Select(c => c.Name).Where(n => !ahead.Contains(n)).ToHashSet();
        var lost = seen.Values.Where(c => !names.Contains(c.Name)).ToList();
        var alliance = seen.Values.Count(c => c.Job.Length > 0) > 8;
        bool Counts(MeterCombatant c) => Ally(c) || (!alliance && !enemy(c.Name));
        if (lost.Count == 0 && encounter.Combatants.All(Counts)) return encounter;
        var seconds = MeterFill.Exact(encounter);
        return MeterFill.With(encounter, encounter.Combatants.Where(c => Counts(c) && !ahead.Contains(c.Name)).Concat(lost.Select(c => c with
        {
            Held = true, Dps = seconds > 0 ? c.Damage / seconds : c.Dps, Hps = seconds > 0 ? c.Healed / seconds : c.Hps,
        })));
    }

    private static bool Ally(MeterCombatant c) => c.Job.Length > 0 || c.Name is "Limit Break" or "YOU";
}

// IINACT devine qui est allié d'après les coups et les soins, et oublie parfois un joueur du groupe dans son résumé.
// Le journal détaillé, lui, lit toutes les lignes : les joueurs oubliés sont repris de là, et le total est refait.
public static class MeterFill
{
    // job : abréviation anglaise d'un joueur ; ours : ce joueur était-il avec nous ?
    public static MeterEncounter Complete(MeterEncounter encounter, IReadOnlyCollection<LogPlayer> players, IReadOnlyDictionary<string, LogTotals> totals,
        Func<LogPlayer, string> job, Func<string, bool> ours)
    {
        var rows = encounter.Combatants;
        if (rows.Count == 0 || encounter.Seconds <= 0 || rows.Any(c => c.Name == "YOU")) return encounter;
        var known = rows.Where(c => !c.Held).Select(c => c.Name).ToHashSet();
        if (players.All(p => known.Contains(p.Name))) return encounter;

        // Même combat des deux côtés ? Les joueurs connus des deux doivent y avoir à peu près les mêmes dégâts et soins.
        // Le journal est en avance d'une seconde ou deux sur IINACT.
        double here = 0, there = 0;
        foreach (var p in players)
        {
            if (rows.FirstOrDefault(c => c.Name == p.Name && !c.Held) is not { } c) continue;
            here += c.Damage + c.Healed;
            there += ActBook.PlayerTotal(p, 0, totals) + ActBook.PlayerTotal(p, 1, totals);
        }

        if (here <= 0 || Math.Abs(here - there) > here * 0.25 + here / encounter.Seconds * 3) return encounter;

        var seconds = Exact(encounter);
        if (seconds <= 0) return encounter;
        var added = new List<MeterCombatant>();
        var held = rows.Where(c => c.Held).ToDictionary(c => c.Name);
        foreach (var p in players)
        {
            if (known.Contains(p.Name)) continue;
            // Perdu en route : le journal continue de le suivre.
            if (held.TryGetValue(p.Name, out var last))
            {
                var (more, healing) = ((float)ActBook.PlayerTotal(p, 0, totals), (float)ActBook.PlayerTotal(p, 1, totals));
                (more, healing) = (MathF.Max(last.Damage, more), MathF.Max(last.Healed, healing));
                held[p.Name] = last with { Damage = more, Dps = more / seconds, Healed = healing, Hps = healing / seconds, DamageTaken = MathF.Max(last.DamageTaken, (float)p.Total(2)) };
                continue;
            }

            if (!ours(p.Name)) continue;
            var abbreviation = job(p);
            var hits = ActBook.Calibrated(p, 0, totals);
            var heals = ActBook.Calibrated(p, 1, totals);
            var (damage, healed) = ((float)hits.Sum(s => s.Amount), (float)heals.Sum(s => s.Amount));
            if (abbreviation.Length == 0 || (damage <= 0 && healed <= 0)) continue;
            var direct = hits.Where(s => !s.Tick).ToList();
            var count = Math.Max(1, direct.Sum(s => s.Hits));
            var over = healed > 0 ? (float)Math.Clamp(1 - heals.Sum(s => s.Effective) / healed, 0, 1) * 100 : 0;
            added.Add(new MeterCombatant(p.Name, abbreviation, damage, damage / seconds, 0,
                direct.Sum(s => s.Crits) * 100f / count, direct.Sum(s => s.Directs) * 100f / count, 0,
                healed, healed / seconds, 0, over, (float)p.Total(2), 0, ""));
        }

        if (added.Count == 0 && held.Count == 0) return encounter;
        return With(encounter, rows.Where(c => !c.Held).Concat(held.Values).Concat(added));
    }

    // Durée exacte d'IINACT : total / DPS.
    internal static float Exact(MeterEncounter encounter)
    {
        var exact = encounter.Combatants.Where(c => c.Dps > 0 && !c.Held).MaxBy(c => c.Damage);
        return exact != null ? exact.Damage / exact.Dps : encounter.Seconds;
    }

    // Le même combat avec ces joueurs : total et parts refaits.
    internal static MeterEncounter With(MeterEncounter encounter, IEnumerable<MeterCombatant> combatants)
    {
        var all = combatants.ToList();
        var old = encounter.Combatants;
        float Total(float total, Func<MeterCombatant, float> pick) => total + all.Sum(pick) - old.Sum(pick);
        var (damage, healed) = (Total(encounter.Damage, c => c.Damage), Total(encounter.Healed, c => c.Healed));
        return encounter with
        {
            Damage = damage, Dps = Total(encounter.Dps, c => c.Dps),
            Healed = healed, Hps = Total(encounter.Hps, c => c.Hps),
            DamageTaken = Total(encounter.DamageTaken, c => c.DamageTaken),
            Combatants = all.Select(c => c with
            {
                DamagePct = damage > 0 ? c.Damage / damage * 100 : 0,
                HealedPct = healed > 0 ? c.Healed / healed * 100 : 0,
            }).ToList(),
        };
    }
}
