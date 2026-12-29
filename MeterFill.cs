namespace JolieAuras;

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
        var known = rows.Select(c => c.Name).ToHashSet();
        if (players.All(p => known.Contains(p.Name))) return encounter;

        // Même combat des deux côtés ? Les joueurs connus des deux doivent y avoir à peu près les mêmes dégâts et soins.
        // Le journal est en avance d'une seconde ou deux sur IINACT.
        double here = 0, there = 0;
        foreach (var p in players)
        {
            if (rows.FirstOrDefault(c => c.Name == p.Name) is not { } c) continue;
            here += c.Damage + c.Healed;
            there += ActBook.PlayerTotal(p, 0, totals) + ActBook.PlayerTotal(p, 1, totals);
        }

        if (here <= 0 || Math.Abs(here - there) > here * 0.25 + here / encounter.Seconds * 3) return encounter;

        // Durée exacte d'IINACT : total / DPS.
        var exact = rows.Where(c => c.Dps > 0).MaxBy(c => c.Damage);
        var seconds = exact != null ? exact.Damage / exact.Dps : encounter.Seconds;
        if (seconds <= 0) return encounter;
        var added = new List<MeterCombatant>();
        foreach (var p in players)
        {
            if (known.Contains(p.Name) || !ours(p.Name)) continue;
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

        if (added.Count == 0) return encounter;
        var allDamage = encounter.Damage + added.Sum(c => c.Damage);
        var allHealed = encounter.Healed + added.Sum(c => c.Healed);
        return encounter with
        {
            Damage = allDamage, Dps = encounter.Dps + added.Sum(c => c.Dps),
            Healed = allHealed, Hps = encounter.Hps + added.Sum(c => c.Hps),
            DamageTaken = encounter.DamageTaken + added.Sum(c => c.DamageTaken),
            Combatants = rows.Concat(added).Select(c => c with
            {
                DamagePct = allDamage > 0 ? c.Damage / allDamage * 100 : 0,
                HealedPct = allHealed > 0 ? c.Healed / allHealed * 100 : 0,
            }).ToList(),
        };
    }
}
