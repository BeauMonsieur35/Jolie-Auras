using System.Globalization;

namespace JolieAuras;

// Boucliers posés : ACT ne donne qu'un total par joueur, on cherche donc de quels sorts il vient.
// 21 et 22 disent quelle action pose quel effet ; 26 quand l'effet arrive ; 37 et 38 donnent le bouclier de la cible (en % de ses PV max),
// dont la hausse mesure la taille du bouclier posé.
public sealed class ShieldBook
{
    // Action : 0 si l'effet ne vient pas directement d'une action. Amount : taille mesurée (0 si inconnue).
    public readonly record struct Cast(string SourceId, string SourceName, uint Action, string ActionName, uint Status, double Amount);

    private readonly Func<uint, bool> isShield;
    private readonly Dictionary<(string Source, uint Status), (uint Id, string Name)> actions = new();
    private readonly Dictionary<string, double> percent = new();
    private readonly Dictionary<string, (DateTime Time, double Amount)> rises = new();

    public ShieldBook(Func<uint, bool> isShield) => this.isShield = isShield;

    private static uint Hex(string text) => uint.TryParse(text, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var v) ? v : 0;
    private static double Number(string text) => double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var v) ? v : -1;

    // Renvoie le bouclier posé si la ligne en annonce un.
    public Cast? Read(string[] line, DateTime now)
    {
        switch (line[0])
        {
            case "21" or "22" when line.Length > 24:
                for (var i = 8; i + 1 < 24; i += 2)
                {
                    if ((Hex(line[i]) & 0xFF) is not (0x0E or 0x0F)) continue;
                    var given = Hex(line[i + 1]) >> 16;
                    if (isShield(given)) actions[(line[2], given)] = (Hex(line[4]), line[5]);
                }

                return null;

            case "37" or "38" when line.Length > 9:
            {
                var max = Number(line[6]);
                var now100 = Number(line[9]);
                if (max <= 0 || now100 < 0) return null; // forme courte : le bouclier n'y est pas
                var before = percent.GetValueOrDefault(line[2]);
                percent[line[2]] = now100;
                if (percent.Count > 2000) percent.Clear();
                if (now100 > before) rises[line[2]] = (now, (now100 - before) / 100 * max);
                return null;
            }

            case "26" when line.Length > 8:
            {
                var status = Hex(line[2]);
                if (!isShield(status)) return null;
                var amount = rises.Remove(line[7], out var rise) && (now - rise.Time).TotalSeconds < 1.5 ? rise.Amount : 0;
                var action = actions.GetValueOrDefault((line[5], status));
                return new Cast(line[5], line[6], action.Id, action.Name ?? "", status, amount);
            }
        }

        return null;
    }
}
