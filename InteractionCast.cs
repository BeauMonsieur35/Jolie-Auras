namespace JolieAuras;

// Suit la barre d'incantation du jeu pour ce que le personnage n'annonce pas comme un sort : coffre, objet de quête...
// Le jeu ne donne qu'un pourcentage entier : le temps est lissé entre deux valeurs.
public sealed class InteractionCast
{
    private const double Stall = 0.4;   // sans avancer pendant ce temps, l'interaction est finie
    private const double Settle = 0.1;  // laisse au personnage le temps d'annoncer un vrai sort

    private int percent = -1, firstPercent;
    private double firstAt = -1, movedAt, start;
    private bool blocked;
    private float unit = 0.01f; // durée du jeu en centièmes ; corrigée si l'horloge montre autre chose

    // Temps écoulé et durée en secondes, ou rien si aucune interaction n'est en cours.
    public (float Now, float Total)? Step(double time, int newPercent, int rawTotal, bool interrupted, bool casting)
    {
        var before = percent;
        percent = newPercent;
        // Barre repartie du début : nouvelle incantation.
        if (newPercent < before) { firstAt = -1; blocked = false; }
        // Sort, objet ou monture : déjà lu sur le personnage, la fin de sa barre ne doit pas revenir ici.
        if (casting) { blocked = true; firstAt = -1; return null; }
        if (blocked || before < 0 || interrupted || rawTotal <= 0 || newPercent >= 100) { firstAt = -1; return null; }

        if (newPercent > before)
        {
            movedAt = time;
            if (firstAt < 0)
            {
                firstAt = time;
                firstPercent = newPercent;
                start = time - newPercent / 100.0 * rawTotal * unit;
            }
        }

        if (firstAt < 0) return null;
        if (time - movedAt > Stall) { firstAt = -1; return null; }

        // Durée mesurée à l'horloge : seulement pour reconnaître l'unité, dix fois plus grande ou plus petite.
        if (newPercent - firstPercent >= 8 && movedAt > firstAt)
        {
            var measured = (movedAt - firstAt) * 100 / (newPercent - firstPercent);
            if (measured > rawTotal * unit * 3) unit *= 10;
            else if (measured < rawTotal * unit / 3) unit /= 10;
        }

        var total = rawTotal * unit;
        var read = newPercent / 100.0 * total;
        if (Math.Abs(time - start - read) > total * 0.02 + 0.05) start = time - read;
        return time - firstAt < Settle ? null : ((float)Math.Clamp(time - start, 0, total), total);
    }
}
