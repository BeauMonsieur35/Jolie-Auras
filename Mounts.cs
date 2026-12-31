using System.Collections.Generic;
using Dalamud.Game.ClientState.Conditions;

namespace JolieAuras;

// Immersion : chaque module peut se cacher tant qu'on est sur une monture.
public static class Mounts
{
    public static readonly string[] Modules =
    {
        "Icônes", "Jauges de job", "Incantation", "GCD", "Sort prêt", "Dernier sort utilisé", "Potion de combat", "Auras de proc",
        "Joueur", "Groupe", "Alliances", "Cible", "Cible de la cible", "Focalisation", "Liste d'inimitié", "Buffs et débuffs", "Cooldown tracker",
        "Curseur", "Nameplates", "Noms", "Barre d'expérience", "Barres d'info", "ALÉA de la zone", "Journal", "Surbrillance joueur",
    };

    // Ce que l'ancien réglage « Cacher sur une monture » cachait.
    private static readonly string[] Before = { "Icônes", "Jauges de job", "GCD", "Sort prêt", "Dernier sort utilisé", "Potion de combat", "Cooldown tracker" };

    public static List<string> Hidden(Config config) => config.MountHidden ??= config.Immersion ? new List<string>(Before) : new List<string>();

    // En jeu seulement : pendant la mise en place, tout reste visible.
    public static bool Away(Config config, string module) => config.Locked && Plugin.Condition[ConditionFlag.Mounted] && Hidden(config).Contains(module);
}
