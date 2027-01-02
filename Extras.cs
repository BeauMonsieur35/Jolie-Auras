namespace JolieAuras;

// Les essais de « Belle Époque » choisis dans Jolie-UI, en plus de la police. Ce fichier est commun aux trois plugins, à part son espace de noms.
internal static class Extras
{
    public static bool Pick { get; private set; } // choix en cours : pinceau noir et éclat d'or
    public static bool Tips { get; private set; } // info-bulles sur un papier d'encre déchiré
    public static bool Boss { get; private set; } // cible : barre fine, nom gravé dessous
    public static bool Me { get; private set; } // mon cadre : grands chiffres, mana en segments
    public static bool Team { get; private set; } // équipe : encre à la couleur du job
    public static bool BossBig { get; private set; } // cible et équipe : la même disposition que mon cadre
    public static bool TeamBig { get; private set; }
    public static bool Mono { get; private set; } // icônes des menus en noir et blanc, dans tous les thèmes
    public static int Signs { get; private set; } // allure des icônes des menus (MenuArt)

    public static void Take((int Font, int Pick, int Tips, int Boss, int Me, int Team, int Mono) told) =>
        (Pick, Tips, Boss, BossBig, Me, Team, TeamBig, Mono, Signs) = (told.Pick > 0, told.Tips > 0, told.Boss == 1, told.Boss == 2, told.Me > 0, told.Team == 1, told.Team == 2, told.Mono > 0, told.Mono < 0 ? 1 - told.Mono : told.Mono);
}
