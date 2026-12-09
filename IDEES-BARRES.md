# Idées pour les Barres de suivi (Bars.cs)

Liste à reprendre dans la session du PC. Rien de tout cela n'est codé. Elle sera complétée : ne pas la considérer comme finale.

État actuel (Bars.cs) : classe `TrackerBar`, `BarSource { Action, Mana, Health }`, `BarsOverlay.DrawBar`. Barre continue qui se vide, icône, nom, temps à droite, couleurs (barre, fond, texte), bordure noire fixe d'1 px, déplacement à la souris quand le plugin est déverrouillé.

**Avancement (7 décembre) :** codés mais **non testés en jeu** et **non publiés** : idée 6 (bordure réglable), idée 9 (mode par segments, partiel : la case se remplit selon la part de la ressource), idée 10 (traits de séparation sur barre continue), idée 11 (échelle de la barre ; le texte garde la taille choisie, réglable de 8 à 40). Idées 2 et 3 (jauges de job, filtrées par job) codées aussi (Astrologue : cartes tirées et carte de la couronne ; pas de sceaux) ; piles de buff pas encore : non testées. Reste à faire : 1, 4, 5, 7, 8, 12 à 17.

Règles de travail : réponses courtes en français, rien d'envoyé sur GitHub sans le « applique » de l'utilisatrice.

## 1. Couleurs de barre personnalisables
Choix de la couleur selon ce qui est affiché (déjà partiellement présent : Color, BackColor, TextColor). À étendre selon la ressource.

## 2. Toutes les ressources de job
Ajouter à `BarSource` les jauges de chaque job (liste de mémoire, patch 7.x, à vérifier) :
- Tanks : PLD jauge de serment ; WAR jauge de férocité ; DRK sang + temps de Ténèbres ; GNB cartouches.
- Soigneurs : WHM lys (et lys de sang) ; SCH Aetherflow + jauge de la fée ; AST cartes, sceaux ; SGE Addersgall (et dards).
- Mêlée : MNK chakras, Nadi ; DRG jauge du dragon (Firstmind's Focus) ; NIN Ninki, Kazematoi ; SAM Kenki, Sen, Meditation ; RPR jauge d'âme, jauge de l'ombre (Lemure, Void) ; VPR Rattling Coil, offrandes de serpent.
- Distance physique : BRD chant, répertoire, voix de l'âme ; MCH chaleur, batterie ; DNC Esprit, plumes, pas de danse.
- Magiciens : BLM feu astral / glace ombrale, cœurs ombraux, polyglottes ; SMN Aetherflow, attunement (Ifrit, Titan, Garuda), durée de l'invocation ; RDM mana blanc et noir, piles de mana ; PCT palette, peinture blanche, motifs.
- Commun : mana, points de vie (déjà faits).
Deux types : jauges (API des jauges de Dalamud, `IJobGauges`) et piles de buff (lues comme un effet sur soi).

## 3. Filtrage par job
Une ressource n'est proposée dans le sélecteur qu'aux jobs qui l'utilisent, pour alléger l'interface. Mana et Points de vie restent pour tous.

## 4. Textures nommées
Menu de textures avec des noms. Pack déjà créé (CC0, créé de zéro, niveaux de gris, teintées par la couleur de la barre) : Lisse, Degrade, Satin, Verre, Brosse, Raye, Grain, Cristal, Carbone (`TexturesBarres.zip`, PNG 512x64). « Cristal » est le moins réussi.
Prévoir aussi un dossier personnel : l'utilisateur y dépose des PNG qui apparaissent dans le menu avec leur nom.
Ne pas copier les textures d'ElvUI ou de SharedMedia (licences variables).

## 5. Option : textures de DelvUI s'il est installé (à vérifier)
Vérifier d'abord si le dossier d'installation de DelvUI contient des images de barres, et leurs noms. Si oui, les lire en option, avec les textures du n°4 en secours. Chemin variable selon la version. IPC seulement si DelvUI l'offre.

## 6. Bordure réglable
Aujourd'hui fixe (1 px, noir presque opaque). Rendre configurable : activée ou non, épaisseur, couleur (noir par défaut).

## 7. Texte à tags en anglais, comme ElvUI
- Champ de saisie du format, par exemple `[health:percent] [health]`.
- Tags de base : `[health]`, `[mana]`, `[time]`, `[charges]`, `[name]`, et les ressources de job (`[kenki]`, `[ninki]`, `[aetherflow]`, etc.).
- Modificateurs après les deux-points : `:percent`, `:max`, `:missing`, `:short` (8,4k).
- Colonne de formules déjà faites sur le côté : un clic les ajoute dans le champ (Pourcentage, Valeur / max, Valeur et pourcentage, etc.).
- Aperçu en direct avec de vraies valeurs.
- Réglages du texte comme ElvUI : police, taille, contour (aucun, simple, épais), alignement (gauche, centre, droite), décalage X et Y.
- Tags en anglais ; les menus et noms du plugin restent en français.
- La taille du texte est choisie par l'utilisateur, jamais adaptée automatiquement à la barre.

## 8. Conditions sur les barres (séparées du texte)
- Condition : comparer une ressource à une valeur (`aetherflow >= 2`, vie < 30 %), effet présent ou absent, action prête, en combat.
- Effets sur la barre : se remplit, apparaît ou disparaît, change de couleur, clignote.
- Plusieurs conditions combinables avec « et » ou « ou ».
- Éditeur à menus : ressource, signe, valeur.
- Exemple voulu : la barre est affichée en permanence mais ne se remplit que lorsque Aetherflow est à 2 charges ou plus.
- Dans les réglages de la barre, une **catégorie « Conditions »** regroupe tout cela.
- Changement de couleur selon une condition (ajout du 7 décembre) : couleur différente selon la mana ou la vie restante (par exemple rouge sous 30 %, orange sous 60 %), ou selon la **présence d'un buff** (effet présent sur soi ou sur la cible).
- Plusieurs seuils de couleur possibles par barre, avec une couleur par seuil ; la première condition vraie s'applique (ordre modifiable).

## 9. Deux modes de barre
- Continue : se remplit et se vide (temps, mana, vie, jauges).
- Par segments : fond gris foncé, une case par charge, colorée quand la charge est possédée (Aetherflow 3, chakras 5, cartouches, etc.).
- Réglages : nombre de cases (par défaut le maximum de la ressource), espace entre cases, couleur des cases pleines et vides, couleur différente par case possible.

## 10. Segmentation optionnelle
Activable sur n'importe quelle barre, continue ou par segments.
- Nombre de segments au choix.
- Trait léger à chaque séparation (couleur, transparence, épaisseur réglables).
- Segments toujours de largeur égale, quel que soit le nombre ; calcul sur la largeur réelle de la barre.
- En mode continu, le remplissage n'est pas coupé par les traits.

## 11. Tout suit la taille de la barre, sauf le texte
Agrandir ou réduire la barre fait suivre proportionnellement : traits de segmentation, séparations entre cases, icône, bordure. Le texte garde la taille choisie par l'utilisateur. Segments toujours égaux. Un réglage d'échelle global par barre, en plus de largeur et hauteur.

## 12. Groupes de barres aimantées
Comme pour les groupes d'icônes : plusieurs barres rangées dans un groupe, aimantées les unes aux autres, déplacées d'un seul bloc.
- Sens vertical ou horizontal.
- Empilement libre : une barre peut s'aimanter au-dessus, en dessous, à gauche ou à droite d'une autre, au choix de l'utilisatrice (pas seulement une pile simple).
- Espacement réglable entre les barres.
- Alignement (gauche, centre, droite).
- Réorganiser l'ordre des barres dans le groupe.
- Reprendre le fonctionnement des groupes d'icônes existants (aimantation, glisser du bloc entier).
- Option « unifier la taille » : toutes les barres du groupe prennent la même largeur et la même hauteur (réglées une seule fois pour le groupe).
- Cette unification s'étend à la bordure et aux réglages visuels du même genre (épaisseur et couleur de la bordure, texture, etc.) : réglés une fois pour tout le groupe. La liste exacte des réglages unifiés est à préciser avec l'utilisatrice.

## 13. Barre aimantée à un groupe d'icônes : la barre suit la taille du groupe
Quand une barre est aimantée à un groupe d'icônes, option pour que sa largeur (ou sa hauteur, si elle est sur le côté) suive celle du groupe.
- Exemple : 5 icônes donnent une barre de 100 ; en ajoutant un sixième icône, la barre passe à 125 automatiquement.
- Suit le nombre d'icônes, leur taille et leur espacement, y compris quand une icône apparaît ou disparaît (visibilité, « seulement en combat », etc.) : prévoir de se baser sur la largeur réellement affichée du groupe.
- Option activable par barre ; désactivée, la barre garde sa taille manuelle.
- À relier à l'idée 12 (groupes de barres, unifier la taille) et à l'idée 11 (tout suit la taille de la barre).

## 14. Animations d'apparition et de disparition (icônes, et barres si possible)
Options pour rendre les changements plus fluides, quand une icône apparaît ou disparaît (visibilité, effet qui s'active ou se termine, etc.).
- Apparition et disparition : **fondu** (la transparence monte ou descend) et/ou **glissement** (l'icône entre ou sort par un côté, dans une direction au choix).
- **Réorganisation fluide :** quand une icône part, les autres glissent doucement pour combler le vide, au lieu de sauter d'un coup. Exemple : trois icônes alignées à gauche, celle de gauche disparaît, les deux autres se décalent en douceur.
- Même chose à l'apparition d'une icône : les autres s'écartent doucement pour lui faire de la place.
- Réglages : activer ou non, type (fondu, glissement, les deux), durée, et si possible le style d'accélération (linéaire ou adouci).
- À relier à l'alignement du groupe (gauche, centre, droite) : le mouvement doit rester correct quel que soit l'alignement.
- Point technique à prévoir : une icône qui disparaît doit rester dessinée pendant la durée de l'animation (il faut mémoriser son état de sortie), puis être retirée.
- Autres transitions possibles, toutes **optionnelles** (propositions de Claude, à valider) :
  - **Zoom :** l'icône grandit en apparaissant et rétrécit en disparaissant.
  - **Rebond :** un petit effet élastique à l'arrivée d'une icône.
  - **Flash ou halo :** un bref éclat quand une action redevient prête ou qu'un buff s'active.
  - **Pulsation :** l'icône « respire » doucement tant qu'elle est prête à l'emploi.
  - **Clignotement avant la fin :** l'icône ou la barre clignote quand il reste peu de temps (seuil réglable).
  - **Barres :** transition douce de la couleur et du remplissage (la barre glisse au lieu de sauter quand la valeur change), apparition et disparition en fondu.
  - Chaque transition a son propre interrupteur, et un réglage global « désactiver toutes les animations » pour les petites configurations.

## 15. Icône personnalisée, prise dans la banque d'icônes du jeu
Pouvoir remplacer l'icône affichée d'une entrée (icône d'un groupe, et icône d'une barre) par n'importe quelle icône du jeu, par exemple celles que le jeu propose pour les macros ou l'icône d'une autre action.
- Option par entrée : « Icône personnalisée », vide par défaut (l'icône normale de l'action ou de l'effet).
- **Emplacement :** dans le **menu du clic droit** de l'entrée, à côté des autres options (Action de remplacement, Remplacement automatique du jeu, Seulement si utilisable, etc.). L'utilisatrice avait parlé d'épurer ce menu : à reprendre lors de l'implémentation, par exemple en regroupant les options par catégories ou en sous-menus pour qu'il reste lisible. Précision apportée ensuite par l'utilisatrice : voir l'idée 16 (fenêtre d'options par icône), où cette option doit se trouver.
- Un **sélecteur d'icônes** pour choisir : parcourir la banque d'icônes du jeu par pages, avec un champ pour saisir directement un numéro d'icône. Possibilité de rechercher les icônes d'actions par nom pour réutiliser l'icône d'un autre sort.
- Les icônes du jeu se chargent déjà dans le plugin par leur numéro (`Plugin.Textures.GetFromGameIcon(new GameIconLookup(id))`), donc aucune image à fournir et aucun souci de droits.
- À vérifier sur le PC : quelles plages de numéros contiennent les icônes de macros et les autres icônes utiles, et comment ne pas afficher une page de numéros vides.
- Pas d'images extérieures dans cette idée (le dossier de fichiers personnels est une autre idée possible, à discuter).

## 16. Fenêtre d'options par icône (remplace le panneau du bas)
Aujourd'hui, les options d'une entrée (Affichage, Suivre le combo, Remplacement automatique du jeu, Action de remplacement, déplacer, retirer) s'affichent dans un panneau en bas de la mini-barre, ce qui est jugé un peu brouillon.
- Nouveau fonctionnement : un **clic sur une icône** (dans la mini-barre d'icônes du groupe) ouvre une **petite fenêtre dédiée** qui regroupe toutes les options de cette icône.
- La fenêtre porte le nom et l'icône de l'entrée en titre, pour savoir de quoi on parle.
- Options organisées en **catégories lisibles** (par exemple Affichage, Remplacement, Apparence), au lieu d'une longue liste.
- Y placer aussi l'**icône personnalisée** (idée 15), les futures **conditions** (idée 8) et les **animations** (idée 14) propres à l'icône.
- Elle peut rester ouverte à côté de la fenêtre de réglages, et changer de contenu quand on clique sur une autre icône.
- Réponse de l'utilisatrice : elle peut être **attachée à la fenêtre de réglages**, à condition de retravailler l'interface (voir idée 17). **Confirmé le 8 décembre :** on garde le clic droit sur l'icône pour « Retirer ».
- **Appliquer à tout le groupe :** dans cette fenêtre, un moyen de transférer les réglages d'une icône aux autres icônes du même groupe (conditions, visibilité, animations, et les autres modifications).
  - Soit un bouton « Appliquer à tout le groupe » qui copie **tous** les réglages de l'icône vers les autres.
  - Soit un choix **réglage par réglage** (une case ou un bouton par catégorie, ou par option), pour ne copier que ce qu'on veut (par exemple les conditions seulement).
  - Prévoir une confirmation ou un moyen d'annuler, car cela remplace les réglages existants des autres icônes.
  - Ne pas copier ce qui est propre à une icône (l'action ou l'effet suivi, l'action de remplacement, l'icône personnalisée par défaut). **Validé par l'utilisatrice** : ce qui est copié, ce sont les **réglages « de base »**, ceux qu'on peut vouloir appliquer à tout un groupe pour une raison ou une autre : clignotement, animations, conditions, visibilité, etc. Le transfert ne touche jamais à l'identité de l'icône (quelle action, quel remplacement, quelle icône).
  - Le même principe pourrait servir pour copier d'une barre vers les autres barres de son groupe (idée 12).

## 17. Refonte visuelle de l'interface des réglages (sobre, épurée, façon ElvUI)
Les réglages actuels sont jugés « assez vilains », dans le style par défaut de Dalamud. Objectif : une interface sobre, fine et épurée, inspirée de la capture d'ElvUI envoyée plus tôt (fenêtre « Text Format »).
- **Ce qui plaît dans la capture d'ElvUI :**
  - fond sombre uni, panneaux plats, pas de relief ni de dégradés ;
  - titres des sections en doré, en petit et fin ;
  - texte fin et discret, beaucoup d'espace entre les blocs ;
  - curseurs fins avec valeur minimale et maximale aux extrémités et la valeur dans une petite case au centre ;
  - listes déroulantes sobres avec une petite flèche dorée ;
  - case « Enable » verte, bouton « Okay » discret.
- **Comment :** appliquer un style ImGui propre à JolieAuras sur toute la fenêtre de réglages (couleurs, arrondis quasi nuls, bordures fines, espacements), et créer quelques composants maison : curseur avec min / max et case de valeur, liste déroulante épurée, titre de section doré.
- Garder les polices réelles de bonne taille (pas de `SetWindowFontScale`) et choisir une police plus fine si possible.
- **Fenêtre d'options par icône (idée 16) attachée à la fenêtre de réglages :** si on choisit ce mode, elle doit être intégrée dans cette refonte pour former un ensemble cohérent. Les deux se conçoivent donc ensemble.
- **Maquette validée le 7 décembre** (« c'est parfait, on garde cette idée ») : voir `Maquettes/apercu-interface.png` dans ce dossier. Elle montre le panneau de gauche (groupe, icônes, disposition, comportement) et le panneau d'options de l'icône attaché à droite (Affichage, Clignotement, Animations, Conditions, bouton « Appliquer à tout le groupe »). À appliquer **mercredi 9 décembre**, en reprenant ce style.
- La maquette est une image dessinée : les icônes y sont des carrés de couleur, et elle n'est pas du code ImGui. Elle sert de référence visuelle.
- Gros chantier : à faire en plusieurs étapes, en commençant par le style global puis les composants, puis chaque onglet.

## 18. Consommables : potions de boost et potions de soin (ajouté le 7 décembre, à faire)
Nouvelle catégorie « Consommables » dans le sélecteur d'icônes (et pour les barres si possible), en deux sous-groupes.
- **Potions de boost :** seulement la **dernière génération de gemdraughts** (par exemple « Grade 4 Gemdraught of Strength » : +10 % à la caractéristique, 30 s de durée, recharge de 4 min 30 en qualité supérieure). Gemdraughts de Force, Dextérité, Intelligence, Esprit, Vitalité. Pas les anciens grades, ni les teintures, ni les infusions, ni les objets d'artisanat, ni les antidotes.
- **Filtrage par job :** chaque job ne voit que la potion de sa caractéristique (Force : tanks, Guerrier, Samouraï, Moine, Dragoon, Faucheur ; Dextérité : distances physiques, Ninja, Vipère ; Intelligence : magiciens ; Esprit : soigneurs). Vérifier dans les données du jeu quelle caractéristique correspond à chaque job.
- **Potions de soin :** seulement celles dont le **niveau requis est de 50 ou plus** (l'utilisatrice a dit « exclus tout ce qui est en dessous de 50 » ; niveau requis retenu, pas niveau d'objet : à confirmer avec elle). Exclut donc Potion et Hi-Potion. Proposition : une seule icône « Potion de soin » qui prend la meilleure potion du sac utilisable au niveau du joueur, avec la liste complète en option. Aucune potion de soin plus récente que la Hyper-Potion (patch 6.3, niveau 90) n'a été trouvée pour Dawntrail : à vérifier dans les données du jeu.
- **Suivi :** recharge de la potion, nombre restant dans le sac, et si possible le buff de 30 s.
- **À vérifier :** la version normale et la version qualité supérieure (HQ) partagent-elles la même recharge ? (le wiki donne 5 min et 4 min 30). Comment repérer automatiquement le dernier grade quand un nouveau patch en ajoute un (lire la feuille Item de Lumina plutôt que coder les numéros d'objets en dur). Les potions de boost partagent une seule recharge entre elles.

## 19. Alertes préconfigurées, au centre de l'écran (ajouté le 7 décembre, à faire)
Des alertes prêtes à l'emploi, activables sans rien régler, mais modifiables.
- **Posture de tank non activée :** un message ou une icône s'affiche au milieu de l'écran quand la posture du tank n'est pas active. Une posture par job : Iron Will (Paladin), Defiance (Guerrier), Grit (Chevalier noir), Royal Guard (Pistosabreur). Vérifier les noms des effets en français dans les données du jeu.
- **Familier manquant (validé) :** pour l'Invocateur (carbuncle) et l'Érudit (fée) quand le familier n'est pas invoqué. L'alerte disparaît dès qu'il est de retour.
- **Seulement pour les jobs concernés** (même filtrage que l'idée 3).
- **Affichage :** texte, icône, ou les deux ; texte réglable comme l'idée 7 ; position libre, taille réglable, déplacement à la souris quand le plugin est déverrouillé.
- **Options :** seulement en instance ou en combat (pour ne pas alerter en ville), petit délai avant l'affichage, animation (idée 14).
- **Autres alertes proposées par Claude, à valider avec l'utilisatrice :** effet de nourriture manquant, buff de classe à renouveler.

## Idées à ajouter plus tard
(vide pour l'instant : l'utilisatrice en ajoute à voix haute ou par écrit)

## État au 9 décembre (fin de journée) : codé, compilé, NON testé en jeu, NON poussé après la v0.18.2
Faits : 16 et 17 (interface en deux panneaux, style global, composants, « Appliquer à tout le groupe »), 15 (icône personnalisée par icône : sélecteur et numéro), 4 (9 textures + dossier de textures perso), 6, 9, 10, 11, 13 (barre collée à un groupe, avec espace), 12 (version simple : une barre se colle à une autre, côté et espace, le bloc suit la barre de départ), 8 (règles de couleur : sous un seuil ou effet présent, ordre modifiable), 7 en partie (texte libre `[nom] [temps] [pourcent]`, police, contour, alignement, X et Y pour le nom et le temps), 14 en partie (fondu, zoom, clignotement par icône, remplissage de barre en douceur), jauges de job avec excédent et maximum selon le niveau (Pistosabreur).
Pas faits : 5 (textures de DelvUI : non vérifié), tags façon ElvUI complets avec modificateurs et aperçu, conditions « et / ou » sur les icônes et sur la visibilité des barres, glissement et réarrangement fluide des icônes, rebond, halo, pulsation, groupes de barres avec « unifier la taille », sceaux de l'Astrologue (absents de l'API).

## Ajouts du 9 décembre (suite, non testés)
Fait : rappels (nourriture, posture de tank, potion), potion de mon job (recharge et nombre en inventaire), piles d'effet sur les icônes, pulsation d'une icône prête, tags de texte des barres `[valeur] [max] [manque]` avec `:court`, bouton « Appliquer le style aux autres barres de ce job ».
Reste : textures DelvUI (non vérifié), conditions « et / ou », glissement fluide et réarrangement des icônes, rebond, halo, sceaux de l'Astrologue (absents de l'API), recharge d'autres objets que la potion.
