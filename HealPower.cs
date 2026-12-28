namespace JolieAuras;

// Estimation d'un soin jamais vu : puissance du sort × ce que rend un point de puissance pour ce lanceur.
// Puissances lues dans les fichiers du jeu ; rendement mesuré sur de vrais combats, du niveau 20 au niveau 100.
public static class HealPower
{
    // Sorts de soin à incantation : puissance avant le niveau 85, puis après.
    private static readonly Dictionary<uint, (int Low, int High)> Spells = new()
    {
        [120] = (450, 500), [135] = (700, 800), [131] = (550, 600), [124] = (300, 400), [133] = (200, 250), [37010] = (250, 250), // mage blanc
        [190] = (400, 450), [185] = (300, 300), [186] = (200, 200), [37013] = (200, 200), // érudit
        [3594] = (450, 500), [3610] = (700, 800), [3600] = (330, 400), [3601] = (200, 250), [37030] = (250, 250), // astromancien
        [24284] = (400, 450), [24286] = (300, 300), // sage
        [3541] = (1000, 1000), [7514] = (350, 350), [16230] = (400, 400), // paladin, mage rouge, invocateur
        [18303] = (100, 100), [18318] = (50, 50), [23272] = (400, 400), // mage bleu
    };

    // Soin d'un point de puissance, pour 10 000 PV maximum d'un soigneur.
    private static readonly (int Level, float Rate)[] Rates = { (1, 12f), (20, 10.8f), (30, 8f), (40, 7f), (50, 5.95f), (70, 5.9f), (75, 4.9f), (85, 4f), (100, 4.15f) };

    // 0 : ce sort n'est pas un soin connu.
    public static int Potency(uint action, int level) => Spells.TryGetValue(action, out var p) ? level >= 85 ? p.High : p.Low : 0;

    // Un tank a bien plus de PV pour la même force de soin.
    public static float PerPotency(int level, uint maxHp, bool tank)
    {
        var next = Array.FindIndex(Rates, r => r.Level >= level);
        var rate = next < 0 ? Rates[^1].Rate : next == 0 ? Rates[0].Rate
            : Rates[next - 1].Rate + (Rates[next].Rate - Rates[next - 1].Rate) * (level - Rates[next - 1].Level) / (Rates[next].Level - Rates[next - 1].Level);
        return maxHp * rate / 10000 * (tank ? 0.49f : 1);
    }
}
