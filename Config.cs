using System.Numerics;
using Dalamud.Configuration;

namespace JolieAuras;

public enum Kind { Cooldown, Buff, Debuff }
public enum Visibility { Always, WhenActive, WhenInactive, WhenUsable, WhenGlowing }
public enum Side { Above, Below, Left, Right }
public enum Align { Center, Start, End }
public enum BarMode { Normal, Combat, Hover, Never }

public sealed class Entry
{
    public Guid Key { get; set; } = Guid.NewGuid();
    public Kind Kind { get; set; }
    public uint Id { get; set; }
    // Objet (potion) : Kind reste Cooldown. Id = 0 : la potion de force, dextérité, intelligence ou esprit adaptée à ton job (la meilleure que tu possèdes) ; on suit sa recharge et son nombre en inventaire.
    public bool IsItem { get; set; }
    public Visibility Visibility { get; set; } = Visibility.Always;
    // Icône toujours masquée tant que l'action n'est pas débloquée (niveau, synchronisation ou quête) ; passe avant tout le reste.
    public bool HideLocked { get; set; }
    public bool FollowCombo { get; set; } = true;
    // Deuxième combo suivi par la même icône (première action, 0 = aucun) : affiché tant que c'est lui qui est en cours.
    public uint SecondCombo { get; set; }
    // Coché : le jeu ne change pas cette action tout seul (Suppuration ne devient pas Aspiration d'énergie).
    public bool NoAuto { get; set; }
    public bool ComboDim { get; set; }
    // Pictomancien : peindre, puis se servir du tableau, sur la même icône. Allumé de base (nom changé : la 0.28.106 avait pu enregistrer « éteint »).
    public bool AutoPaint { get; set; } = true;
    // Rôdeur vipère : « Serpent par terre ! », l'icône montre celui des deux Crochets qui brille.
    public bool SnakeDown { get; set; }
    // Danseur : l'icône de la danse montre le pas à faire, et les autres icônes gardent leur action.
    public bool SmartDance { get; set; }
    // Raccourci clavier de cette icône : 0 comme son groupe, 1 affiché, 2 caché.
    public int KeyMode { get; set; }
    // Action de remplacement : affichée quand l'action principale n'est pas utilisable (0 = aucune).
    public uint Alternate { get; set; }
    // Surbrillance : quand l'action est utilisable, et/ou quand un effet choisi est présent (0 = aucun ; sur moi, ou sur la cible).
    // Icône transparente quand elle est indisponible, et son opacité.
    public bool Fade { get; set; }
    public float FadeAlpha { get; set; } = 0.45f;
    public bool GlowUsable { get; set; }
    public uint GlowBuff { get; set; }
    public bool GlowBuffOnTarget { get; set; }
    // Couleur des surbrillances (blanc = celle du jeu). La surbrillance d'effet a sa propre couleur.
    public Vector4 GlowUsableColor { get; set; } = Vector4.One;
    public Vector4 GlowBuffColor { get; set; } = Vector4.One;
    // Suivi de la durée d'un effet sur l'icône : le temps de l'effet remplace la recharge tant qu'il est actif (0 = aucun).
    // Clignotement quand il reste moins de BlinkBelow secondes ; vitesse en cycles par seconde environ.
    public bool Blink { get; set; }
    // L'icône « respire » doucement tant qu'elle est prête à l'emploi.
    public bool Pulse { get; set; }
    public int BlinkBelow { get; set; } = 5;
    public int BlinkSpeed { get; set; } = 4;
    // Icône personnalisée (numéro d'icône du jeu), 0 = l'icône normale.
    public uint CustomIcon { get; set; }
    // Surbrillance tant que l'effet suivi (TrackBuff) est actif, dans la couleur GlowBuffColor.
    // Surbrillance des combos et procs du jeu, et vitesse des pointillés de toute surbrillance (par icône).
    public bool HighlightProcs { get; set; } = true;
    public int HighlightSpeed { get; set; } = 40;
    public bool GlowTracked { get; set; }
    // Icône d'un effet : surbrillance tant qu'il est présent.
    public bool GlowActive { get; set; }
    public Vector4 GlowActiveColor { get; set; } = Vector4.One;
    // Icône d'un buff : il n'est pas montré une deuxième fois dans « Mes buffs ». Rien n'est ajouté à la liste des effets cachés : sans l'icône, il revient.
    public bool HideInBuffs { get; set; } = true;
    // Suivi d'un effet : l'icône de l'effet remplace celle de l'action tant qu'il est actif, et la surbrillance s'allume quand il est absent (action prête ; sur la cible : seulement avec une cible).
    public bool TrackShowIcon { get; set; }
    // Pendant l effet suivi, l icône affiche un balayage de recharge qui suit sa durée (au lieu du GCD).
    public bool TrackSweep { get; set; }
    public bool GlowWhenMissing { get; set; }
    // Coût en mana de cette icône : 0 = réglage général, 1 = toujours affiché, 2 = jamais.
    public int CostMode { get; set; }
    // Conditions de l'icône (règles « si… alors… »). Les anciennes options ci-dessus y sont converties une fois (RulesVersion).
    public List<IconRule> Rules { get; set; } = new();
    public int RulesVersion { get; set; }
    public Vector4 GlowMissingColor { get; set; } = Vector4.One;
    // Coché : l effet suivi (temps et surbrillance) ne s affiche qu une fois l action de remplacement lancée (ex. Sans pitié -> Rupture sonique) : pas de chevauchement avec l icône de remplacement.
    public bool TrackAfterReplacement { get; set; } = true;
    // Taille du temps de l'effet en % de celle du temps de recharge (100 = identique).
    public int TrackSize { get; set; } = 100;
    public uint TrackBuff { get; set; }
    public bool TrackBuffOnTarget { get; set; }
    // Autres effets suivis sur la même icône, par ordre de priorité (le premier présent l'emporte ; TrackBuff passe avant).
    public List<TrackedEffect> ExtraTracks { get; set; } = new();
    public Vector4 TrackColor { get; set; } = Ui.Ink;
    // Icône d'un buff ou d'un débuff : ses propres textes (nul : pas encore créés).
    public EffectTexts? Texts { get; set; }
    public EffectTexts TextsFor(Config config, Group group) => Texts ??= EffectTexts.Like(config.Auras.MyBuffs, Math.Max(1, (int)group.IconSize));
    // Texte libre affiché sur l'icône : le texte, sa place (0 à 8 : haut gauche... bas droite), police, couleur, contour, taille (en %) et décalage.
    public string CustomText { get; set; } = "";
    public int CustomTextPlace { get; set; } = 7;
    public string CustomTextFont { get; set; } = "Axis";
    public Vector4 CustomTextColor { get; set; } = Ui.Ink;
    public bool CustomTextOutline { get; set; } = true;
    public Vector4 CustomTextOutlineColor { get; set; } = new(0, 0, 0, 1);
    public int CustomTextOutlineWidth { get; set; } = 1;
    public int CustomTextSize { get; set; } = 100;
    public int CustomTextX { get; set; }
    public int CustomTextY { get; set; }
    // Cartes de l'Astromancien : icône du jeu dans un cadre de carte, avec un dos et un retournement à l'arrivée et au départ.
    public bool StylishDraw { get; set; }
}

public sealed class TrackedEffect
{
    public uint Id { get; set; }
    public bool OnTarget { get; set; }
}

public sealed class Group
{
    public Guid Key { get; set; } = Guid.NewGuid();
    public string Name { get; set; } = "Groupe";
    public Vector2 Position { get; set; } = new(500, 400);
    // Premier groupe d'un job, pas encore déplacé : il reste au milieu, sous le personnage, quel que soit l'écran et le nombre d'icônes.
    public bool AutoPlace { get; set; }
    // Groupe suivant, pas encore déplacé : au milieu de l'écran, en hauteur aussi.
    public bool Centered { get; set; }
    public bool Vertical { get; set; }
    public float IconSize { get; set; } = 56;
    public float Spacing { get; set; } = 4;
    public bool Collapse { get; set; } = true;
    public int MaxPerLine { get; set; } = 5;
    // Limite d'icônes par rangée (0 = limite du groupe), dans l'ordre des rangées.
    public List<int> RowLimits { get; set; } = new();
    public bool CombatOnly { get; set; }
    public bool CalmOnly { get; set; } // seulement hors combat
    public int Alpha { get; set; } = 100;
    public uint JobId { get; set; }
    public Guid? Parent { get; set; }
    public Side Side { get; set; } = Side.Below;
    // Alignement des icônes : sur la dernière ligne incomplète, et quand le groupe rétrécit (icônes masquées).
    public Align Align { get; set; } = Align.Center;
    public List<Entry> Entries { get; set; } = new();
    // Icône repère à côté du nom dans les réglages (0 = aucune), et groupe désactivé (jamais affiché).
    public uint Icon { get; set; }
    public bool Enabled { get; set; } = true;
    // Ancrage à un élément de DelvUI (0 = aucun, voir DelvAnchors), côté choisi et décalage.
    public int DelvAnchor { get; set; }
    public Side DelvSide { get; set; } = Side.Above;
    public Vector2 DelvOffset { get; set; }

    // Raccourcis clavier de ce groupe seulement. null : pas encore réglés ici, ceux de départ (Config.ShowKeybinds et la suite).
    public bool? ShowKeys { get; set; }
    public CdText? KeyText { get; set; } // Size : en % de la taille du jeu
    public bool KeysShown(Config config) => ShowKeys ?? config.ShowKeybinds;
    public CdText KeysStyle(Config config) => KeyText ?? config.KeyStyle();

    // Nouveau groupe vide ; le premier du job a sa place de départ.
    // Valeurs de départ des nouveaux groupes seulement : celles des groupes déjà créés viennent du fichier.
    // Le premier d'un job : grandes icônes, 7 puis 6 par rangée. Les suivants : même taille, sur une seule rangée.
    public static Group Create(string name, uint job, List<Group>? others = null) => others?.Any(g => g.JobId == job) == true
        ? new() { Name = name, JobId = job, IconSize = 50, MaxPerLine = 20, AutoPlace = true, Centered = true }
        : new()
    {
        Name = name, JobId = job, IconSize = 50, MaxPerLine = 7, RowLimits = new List<int> { 0, 6 },
        AutoPlace = true, Centered = others != null && others.Any(g => g.JobId == job || (g.JobId == 0 && g.Entries.Count > 0)),
    };

    // Copie des groupes (nouvelles clés), éventuellement pour un autre job.
    public static List<Group> CopyAll(IEnumerable<Group> source, uint? job = null)
    {
        var map = new Dictionary<Guid, Guid>();
        var result = new List<Group>();
        foreach (var g in source)
        {
            var copy = new Group
            {
                Name = g.Name,
                Position = g.Position,
                AutoPlace = g.AutoPlace,
                Centered = g.Centered,
                Vertical = g.Vertical,
                IconSize = g.IconSize,
                Spacing = g.Spacing,
                Collapse = g.Collapse,
                MaxPerLine = g.MaxPerLine,
                RowLimits = new List<int>(g.RowLimits),
                CombatOnly = g.CombatOnly,
                CalmOnly = g.CalmOnly,
                Alpha = g.Alpha,
                JobId = job ?? g.JobId,
                Parent = g.Parent,
                Side = g.Side,
                Align = g.Align,
                Icon = g.Icon,
                Enabled = g.Enabled,
                DelvAnchor = g.DelvAnchor,
                DelvSide = g.DelvSide,
                DelvOffset = g.DelvOffset,
                ShowKeys = g.ShowKeys,
                KeyText = g.KeyText?.Clone(),
                Entries = g.Entries.Select(e => new Entry { Kind = e.Kind, Id = e.Id, IsItem = e.IsItem, Visibility = e.Visibility, HideLocked = e.HideLocked, FollowCombo = e.FollowCombo, SecondCombo = e.SecondCombo, NoAuto = e.NoAuto, ComboDim = e.ComboDim, AutoPaint = e.AutoPaint, SnakeDown = e.SnakeDown, SmartDance = e.SmartDance, KeyMode = e.KeyMode, Alternate = e.Alternate, Fade = e.Fade, FadeAlpha = e.FadeAlpha, GlowUsable = e.GlowUsable, GlowBuff = e.GlowBuff, GlowBuffOnTarget = e.GlowBuffOnTarget, GlowUsableColor = e.GlowUsableColor, GlowBuffColor = e.GlowBuffColor, TrackBuff = e.TrackBuff, TrackSize = e.TrackSize, HighlightProcs = e.HighlightProcs, HighlightSpeed = e.HighlightSpeed, GlowTracked = e.GlowTracked, GlowActive = e.GlowActive, GlowActiveColor = e.GlowActiveColor, HideInBuffs = e.HideInBuffs, Texts = e.Texts?.Clone(), TrackAfterReplacement = e.TrackAfterReplacement, Blink = e.Blink, Pulse = e.Pulse, BlinkBelow = e.BlinkBelow, BlinkSpeed = e.BlinkSpeed, CustomIcon = e.CustomIcon, TrackBuffOnTarget = e.TrackBuffOnTarget, TrackColor = e.TrackColor, CustomText = e.CustomText, CustomTextPlace = e.CustomTextPlace, CustomTextFont = e.CustomTextFont, CustomTextColor = e.CustomTextColor, CustomTextOutline = e.CustomTextOutline, CustomTextOutlineColor = e.CustomTextOutlineColor, CustomTextOutlineWidth = e.CustomTextOutlineWidth, CustomTextSize = e.CustomTextSize, CustomTextX = e.CustomTextX, CustomTextY = e.CustomTextY, StylishDraw = e.StylishDraw, TrackSweep = e.TrackSweep, ExtraTracks = e.ExtraTracks.Select(t => new TrackedEffect { Id = t.Id, OnTarget = t.OnTarget }).ToList(), TrackShowIcon = e.TrackShowIcon, GlowWhenMissing = e.GlowWhenMissing, GlowMissingColor = e.GlowMissingColor, CostMode = e.CostMode, Rules = e.Rules.Select(r => r.Clone()).ToList(), RulesVersion = e.RulesVersion }).ToList(),
            };
            map[g.Key] = copy.Key;
            result.Add(copy);
        }

        foreach (var copy in result)
            if (copy.Parent is { } parent)
                copy.Parent = map.TryGetValue(parent, out var renamed) ? renamed : null;

        return result;
    }
}

// Un profil : un ensemble de groupes, utilisable par plusieurs personnages.
public sealed class Profile
{
    public Guid Key { get; set; } = Guid.NewGuid();
    public string Name { get; set; } = "Profil";
    public List<Group> Groups { get; set; } = new();
    // Barres de suivi (onglet Expérimental).
    public List<TrackerBar> Bars { get; set; } = new();
    // Point de fixation (voir Anchor.cs). Nul : pas encore posé.
    public AnchorPoint? Anchor { get; set; }
}

// Au-dessous de ce temps restant (en secondes), le texte de recharge prend cette couleur.
public sealed class Tier
{
    public float Seconds { get; set; }
    public Vector4 Color { get; set; } = Vector4.One;
    // Taille du texte de recharge sous ce temps, en % de la taille normale (100 = inchangée).
    public int SizePercent { get; set; } = 100;
}

public sealed class Config : IPluginConfiguration
{
    public int Version { get; set; } = 1;
    public bool Locked { get; set; }
    public bool Mask { get; set; } = true;
    // Icônes d'action : bordure unie à la place du cadre du jeu.
    public bool IconBorder { get; set; }
    public int IconBorderWidth { get; set; } = 2;
    public Vector4 IconBorderColor { get; set; } = new(0, 0, 0, 1);
    public bool ShowGrid { get; set; } = true;
    public bool SnapToGrid { get; set; } = true;
    public int GridSize { get; set; } = 60;
    // Force de l'aimant entre deux groupes : distance à laquelle ils s'accrochent quand on lâche (0 = jamais).
    public int GroupSnap { get; set; } = 15;
    // Les icônes apparaissent en fondu (jeu verrouillé).
    public bool FadeIn { get; set; }
    // Les icônes grandissent en apparaissant (jeu verrouillé).
    public bool ZoomIn { get; set; }
    public bool Sweep { get; set; } = true;
    public bool GrayOnCooldown { get; set; }
    // Anciens réglages généraux : repris sur chaque icône au passage à la version 5, puis plus utilisés.
    public bool FadeOnCooldown { get; set; }
    public float FadeAlpha { get; set; } = 0.45f;
    public bool LongInMinutes { get; set; }
    public bool Tooltips { get; set; } = true;
    public bool GcdSweep { get; set; } = true;
    public bool GcdDarken { get; set; } = true;
    public int DarkenEnd { get; set; } = 90;
    public bool Flash { get; set; } = true;
    public int FlashIntensity { get; set; } = 100;
    public bool AvoidWindows { get; set; } = true;
    // Immersion : modules cachés sur une monture (noms de Mounts.Modules). Vide au départ : lu depuis l'ancien réglage « Immersion ».
    public List<string>? MountHidden { get; set; }
    public bool Immersion { get; set; }
    public int HighlightSpeed { get; set; } = 40;
    public BarMode[] Bars { get; set; } = new BarMode[10];
    public BarMode InventoryMode { get; set; }
    // « Quête suivante de l'épopée ».
    public BarMode StoryMode { get; set; }
    // Module « Potion de combat » : un groupe à part, d'une seule icône.
    public Group? Potion { get; set; }

    // Texte de recharge.
    public Vector4 CooldownColor { get; set; } = Ui.Ink;
    public int CooldownX { get; set; }
    public int CooldownY { get; set; }
    public bool CooldownByTime { get; set; }
    // Nul tant qu'il n'a pas été créé : une liste déjà remplie serait doublée au chargement.
    public List<Tier>? Tiers { get; set; }

    // Coût en mana, en bas de l'icône.
    public bool ShowCost { get; set; } = true;
    // Rappel de rôle : posture de tank absente, icône au milieu de l écran (actif d office pour les tanks).
    public bool RoleReminder { get; set; } = true;
    public float RoleReminderSize { get; set; } = 70;
    public bool FoodReminder { get; set; } = true;
    public bool PetReminder { get; set; } = true;
    public bool KardiaReminder { get; set; } = true;
    public bool PartnerReminder { get; set; } = true;
    public bool RemindersInCombat { get; set; } = true; // faux : seulement hors combat
    public bool RemindersFightOnly { get; set; }
    public int RemindersAlpha { get; set; } = 100;
    public Vector2 RoleReminderOffset { get; set; }
    // Bouton JolieAuras à l écran (icône du plugin).
    public bool ShowButton { get; set; } = true;
    // Bouton fixé à la mini-carte : taille et décalage (depuis son coin bas droit), à l'échelle de la carte.
    public int MapButtonSize { get; set; } = 28;
    public int MapButtonX { get; set; }
    public int MapButtonY { get; set; }
    // Mini-carte du jeu : ce qui est caché.
    public bool HideMapLetters { get; set; } // ouest, sud, est
    public bool HideMapNorth { get; set; }
    public bool HideMapSpot { get; set; } // coordonnées
    public int MapWeather { get; set; } = 1; // météo : 0 comme le jeu, 1 petite, 2 cachée
    // Bouton du panneau des jobs : même taille, accroché au bouton des réglages (0 gauche, 1 droite, 2 haut, 3 bas).
    public bool ShowJobButton { get; set; } = true;
    public int JobButtonSide { get; set; }
    // Quêtes suivies : bouton de téléportation vers l'éthérite la plus proche de l'objectif.
    public bool QuestTeleport { get; set; }
    public bool QuestTeleportRight { get; set; }
    public int QuestTeleportSize { get; set; } = 22;
    public bool QuestTeleportThemed { get; set; } // éteint : cristal bleu ciel, bague dorée
    public int QuestTeleportX { get; set; }
    public int QuestTeleportY { get; set; }
    // Phrases à écrire pour une quête (« En mode de discussion Dire, saisir… »).
    // Nom des PNJ caché pendant qu'ils parlent dans une bulle.
    public bool HideTalkingNames { get; set; } = true;
    public bool QuestSay { get; set; } = true;
    public bool QuestSayRight { get; set; }
    public int QuestSaySize { get; set; } = 22;
    public int QuestSayX { get; set; }
    public int QuestSayY { get; set; }
    public LastCastConfig LastCast { get; set; } = new();
    public SpellReadyConfig SpellReady { get; set; } = new();
    public AimedCastConfig AimedCasts { get; set; } = new();
    public ItemSourceConfig ItemSource { get; set; } = new();
    public SelfGlowConfig SelfGlow { get; set; } = new();
    public ProcAuraConfig ProcAuras { get; set; } = new();
    public DodgeSoundConfig DodgeSound { get; set; } = new();
    public ExpBarConfig ExpBar { get; set; } = new();
    public InfoBarsConfig InfoBars { get; set; } = new();
    public bool MenuMatchWidth { get; set; } = true; // le menu du jeu, attaché : à la largeur de ce qu'il suit
    public EnemyListConfig EnemyList { get; set; } = new();
    public PeopleConfig People { get; set; } = new();
    public CastBarConfig CastBar { get; set; } = new();
    public TargetCastConfig TargetCast { get; set; } = new();
    public GcdBarConfig GcdBar { get; set; } = new();
    // Barres d'incantation et de GCD déjà passées du bord des icônes au point de fixation.
    public bool TimersOnPoint { get; set; }
    public NameplateConfig Nameplates { get; set; } = new();
    // Cadres du joueur, de groupe, de cible, de cible de la cible et de focalisation.
    public UnitFrameConfig PlayerFrame { get; set; } = UnitFrameConfig.ForPlayer();
    public GameMessageConfig Messages { get; set; } = new();
    public BossBarConfig BossBars { get; set; } = new();
    public AuraConfig Auras { get; set; } = new();
    // Combats écrits dans un fichier sans noms, à envoyer soi-même. Chacun décide pour soi : jamais copié avec un profil.
    public bool RecordFights { get; set; }
    public PartyFrameConfig PartyFrames { get; set; } = new();
    public AllianceFrameConfig AllianceOne { get; set; } = new();
    public AllianceFrameConfig AllianceTwo { get; set; } = new();
    // Style de départ des cadres Joueur et Groupe déjà appliqué (une seule fois).
    public bool FramesStyled { get; set; }
    public bool TargetsStyled { get; set; }
    // Réglages communs à tous les cadres (nul : pas encore repris des anciens réglages).
    public FrameShared? AllFrames { get; set; }
    public UnitFrameConfig TargetFrame { get; set; } = UnitFrameConfig.ForTarget();
    public UnitFrameConfig TargetTargetFrame { get; set; } = UnitFrameConfig.Small(1240, 640);
    public UnitFrameConfig FocusFrame { get; set; } = UnitFrameConfig.Small(1240, 560);
    // Fenêtre qui liste les ALÉA de la zone.
    public bool FateList { get; set; }
    public bool FateCombatOnly { get; set; }
    public bool FateCalmOnly { get; set; }
    public int FateAlpha { get; set; } = 100;
    // Cadenas fermé : ni déplacement ni agrandissement. Taille du texte, réglée en tirant le coin de la fenêtre.
    public bool FateLocked { get; set; }
    public CdText FateText { get; set; } = new() { Font = Fonts.Expressway, Points = 20 };
    // Sans fond ni bordure : seulement les textes et les icônes.
    public bool FateBare { get; set; }
    // Liste repliée : il ne reste que le bouton « + », à la place du « - ».
    public bool FateHidden { get; set; }
    public Vector2 FateButtonPos { get; set; }
    // ALÉA avec bonus d'expérience : ligne en couleur.
    public bool FateBonusTint { get; set; } = true;
    public Vector4 FateBonusColor { get; set; } = new(0.96f, 0.78f, 0.28f, 1f);
    // Rond autour du curseur : couleur selon la position par rapport à la cible (mêlée) et balayage du GCD.
    // Journal de combat (données d'IINACT) : place, taille, apparence et mode (0 DPS, 1 soins, 2 dégâts subis).
    public bool MeterEnabled { get; set; } = true;
    public bool MeterDefaultChecked { get; set; }
    public bool BarBackMigrated { get; set; }

    // Dégâts flottants (expérimental) : chiffres de tes coups dessinés par JolieAuras au-dessus des ennemis.
    public bool FlyEnabled { get; set; }
    public bool FlyPreview { get; set; }
    public bool FlyHideGame { get; set; } = true;
    public bool FlyPets { get; set; } = true;
    public bool FlyAutoAttacks { get; set; } = true;
    // Soins flottants : tes soins, dessinés au-dessus de la cible soignée.
    public bool FlyHeals { get; set; } = true;
    public bool FlyTicks { get; set; } = true;
    public bool FlyHots { get; set; } = true;
    public bool FlyHealsOnOthers { get; set; } = true;
    public bool FlyHealPlus { get; set; } = true;
    public int FlyMinHeal { get; set; }
    public Vector4 FlyHealColor { get; set; } = new(0.35f, 0.95f, 0.45f, 1f);
    public bool FlyShields { get; set; } = true;
    public Vector4 FlyShieldColor { get; set; } = new(1f, 0.85f, 0.2f, 1f);
    public bool FlyIcons { get; set; } = true;
    public bool FlyShort { get; set; }
    public bool FlyMarks { get; set; } = true;
    public bool FlyNames { get; set; }
    public bool FlyOnImpact { get; set; } = true; // au moment où l'animation touche ; sinon après le délai
    public int FlyDelay { get; set; } = 3;
    public int FlyRandom { get; set; } = 35;
    public int FlyOffsetX { get; set; }
    public int FlyOffsetY { get; set; }
    public Vector4 FlyNameColor { get; set; } = new(0.85f, 0.85f, 0.85f, 1f);
    public bool FlyShowNormal { get; set; } = true;
    public bool FlyShowCrit { get; set; } = true;
    public bool FlyShowDirect { get; set; } = true;
    public bool FlyShowCritDirect { get; set; } = true;
    public int FlyMinDamage { get; set; }
    public bool FlyHideGameDots { get; set; }
    public bool FlyHideGameStatus { get; set; }
    public bool FlyHideGameResource { get; set; } = true;
    public bool FlyHideGameExp { get; set; } = true;
    public bool FlyHideGameTaken { get; set; } = true;
    public bool FlyHideGameHealsTaken { get; set; }
    public bool FlyHideGameMiss { get; set; }
    public string FlyFont { get; set; } = "Expressway";
    public int FlySize { get; set; } = 26;
    // Taille du texte des dégâts et des soins ; 0 = pas encore réglée, on garde l'ancienne taille unique (FlySize).
    public int FlyDamageSize { get; set; }
    public int FlyHealSize { get; set; }
    public int FlyCritSize { get; set; } = 140;
    public int FlyDuration { get; set; } = 12;
    public int FlyRise { get; set; } = 70;
    public int FlyLaneGap { get; set; } = 90;
    public int FlyHeight { get; set; } = 25;
    public Vector4 FlyColor { get; set; } = Ui.Ink;
    public Vector4 FlyCritColor { get; set; } = new(1f, 0.78f, 0.25f, 1f);
    public Vector4 FlyDirectColor { get; set; } = new(0.55f, 0.85f, 1f, 1f);
    public Vector4 FlyCritDirectColor { get; set; } = new(1f, 0.45f, 0.25f, 1f);
    // Peinture derrière les chiffres (voir Splash.Names), par type de coup.
    public int FlyFace { get; set; } // chiffres : 0 la police choisie, 1 « Obscure »
    // « Encre obscure » et son critique : leur police, leurs couleurs et l'opacité de chaque peinture.
    public string FlyDarkFont { get; set; } = Obscure.Name;
    public Vector4 FlyDarkColor { get; set; } = Obscure.Gold;
    public Vector4 FlyDarkCritColor { get; set; } = Obscure.Gold;
    public int FlyDarkBlack { get; set; } = 100;
    public int FlyDarkRed { get; set; } = 100;
    public bool FlyDarkBig { get; set; } // critiques agrandis ; sinon à la taille d'un coup normal
    public int FlySplash { get; set; } = 4;
    public int FlySplashCrit { get; set; } = 2;
    public int FlySplashHeal { get; set; } = 4;
    public int FlySplashStrength { get; set; } = 90;
    public int FlySplashWide { get; set; } = 100; // largeur de la peinture, en % de celle qui va avec le chiffre
    public Vector4 FlySplashColor { get; set; } = new(0.25f, 0.46f, 0.57f, 1f);
    public Vector4 FlySplashCritColor { get; set; } = new(0.69f, 0.13f, 0.11f, 1f);
    public Vector4 FlySplashHealColor { get; set; } = new(0.16f, 0.43f, 0.23f, 1f);
    public bool FlyOutline { get; set; } = true;
    public int FlyOutlineWidth { get; set; } = 2;
    public Vector4 FlyOutlineColor { get; set; } = new(0f, 0f, 0f, 1f);
    public Vector2 MeterPos { get; set; } = new(40, 400);
    public Vector2 MeterSize { get; set; } = new(280, 200);
    public int MeterRowHeight { get; set; } = 20;
    public int MeterFontSize { get; set; } = 16;
    public int MeterOpacity { get; set; } = 60;
    // 0 : dégâts, 1 : soins.
    public int MeterMode { get; set; }
    public bool MeterHideEmpty { get; set; }
    public bool MeterCombatOnly { get; set; }
    public bool MeterCalmOnly { get; set; }
    public bool MeterPreview { get; set; }
    // Cachée par le bouton « - » : réaffichée par un clic droit sur le bouton rond ou /ja degats.
    public bool MeterHidden { get; set; }
    // Panneau des jobs affiché (bouton de la mini-carte, croix de la fenêtre ou /ja jobs).
    public bool JobPanel { get; set; }
    // Job au hasard (dé magique du panneau) : jobs jamais tirés, et niveaux acceptés.
    public bool JobRoll { get; set; } = true;
    public List<uint> JobRollSkip { get; set; } = new();
    public int JobRollMin { get; set; } = 1;
    public int JobRollMax { get; set; } = 100;
    // Éléments attachés à un autre : par nom d'élément (voir Links.cs).
    public Dictionary<string, Link>? Links { get; set; }
    // Couleurs de job changées (abréviation anglaise) ; les autres gardent celle de départ.
    public Dictionary<string, Vector4>? JobColors { get; set; }
    // Fond des fenêtres et de l'infobulle.
    public Vector4 WindowColor { get; set; } = Ui.BackDefault;
    // Liseré en haut des fenêtres.
    public Vector4 StripColor { get; set; } = Ui.StripDefault;
    public Vector4 WindowTextColor { get; set; } = Ui.Ink;
    // Titres des cadres et du menu. Nul : jaune doux dans les cadres, couleur du plugin dans le menu.
    public Vector4? WindowTitleColor { get; set; }
    // Contour des textes du panneau des jobs et de l'infobulle.
    public bool JobOutline { get; set; }
    public int JobOutlineWidth { get; set; } = 1;
    public Vector4 JobOutlineColor { get; set; } = new(0, 0, 0, 1);
    // Texte de l'infobulle ; police vide : celle des réglages.
    public string TipFont { get; set; } = string.Empty;
    // Taille de toute l'infobulle, en % : actions et objets, puis buffs et débuffs.
    public int TipActionSize { get; set; } = 100;
    public int TipAuraSize { get; set; } = 100;
    public Vector4 TipColor { get; set; } = Ui.Ink;
    public bool TipOutline { get; set; }
    public int TipOutlineWidth { get; set; } = 1;
    public Vector4 TipOutlineColor { get; set; } = new(0, 0, 0, 1);
    public bool MeterElementColors { get; set; } = true;
    public bool MeterShowRank { get; set; } = true;
    public bool MeterJobIcons { get; set; } = true;
    public Vector4 MeterWindowBorderColor { get; set; } = new(0.20f, 0.20f, 0.20f, 1);
    public int MeterRowGap { get; set; } = 1;
    public int MeterBarOpacity { get; set; } = 70;
    public Vector4 MeterRowBg { get; set; } = new(0.105f, 0.105f, 0.105f, 0.85f);
    public string MeterTexture { get; set; } = string.Empty;
    public bool MeterBorder { get; set; } = true;
    public int MeterBorderWidth { get; set; } = 1;
    public Vector4 MeterBorderColor { get; set; } = new(0, 0, 0, 1);
    // Vide = police de Dalamud (comme les réglages) ; sinon un nom de Fonts.Choices.
    public string MeterFont { get; set; } = string.Empty;
    // Titre de la fenêtre (nom du combat) et temps de combat : réglés à part du texte des barres.
    // Menus (boutons du haut) : même style que le texte des barres, ou leur propre style.
    public bool MeterMenuLikeBars { get; set; } = true;
    public CdText? MeterMenuText { get; set; }
    public bool MeterShowTitle { get; set; } = true;
    public bool MeterShowTime { get; set; } = true;
    public bool MeterShowBarText { get; set; } = true;
    public string MeterTitleFont { get; set; } = string.Empty;
    public int MeterTitleSize { get; set; } = 16;
    public Vector4 MeterTitleColor { get; set; } = new(0.96f, 0.78f, 0.28f, 1);
    public string MeterTimeFont { get; set; } = string.Empty;
    public int MeterTimeSize { get; set; } = 16;
    public Vector4 MeterTimeColor { get; set; } = new(0.30f, 0.82f, 0.42f, 1);
    public Vector4 MeterTimeEndedColor { get; set; } = new(0.55f, 0.56f, 0.60f, 1);
    public Vector4 MeterTextColor { get; set; } = Ui.Ink;
    public bool MeterTextOutline { get; set; } = true;
    public int MeterTextOutlineWidth { get; set; } = 1;
    public Vector4 MeterTextOutlineColor { get; set; } = new(0, 0, 0, 1);
    public bool MeterTitleOutline { get; set; }
    public int MeterTitleOutlineWidth { get; set; } = 1;
    public Vector4 MeterTitleOutlineColor { get; set; } = new(0, 0, 0, 1);
    public bool MeterTimeOutline { get; set; }
    public int MeterTimeOutlineWidth { get; set; } = 1;
    public Vector4 MeterTimeOutlineColor { get; set; } = new(0, 0, 0, 1);
    // Cooldown tracker (expérimental) : recharges des membres du groupe.
    public CdConfig Cooldowns { get; set; } = new();

    public bool CursorRing { get; set; } = true;
    public int CursorRingSize { get; set; } = 36;
    public bool CursorRingGcd { get; set; } = true;
    // Décalage du centre du rond par rapport à la pointe du curseur (le dessin du curseur est en bas à droite de sa pointe).
    public int CursorRingDx { get; set; } = 4;
    public int CursorRingDy { get; set; } = 6;
    public Vector4 RingBackColor { get; set; } = new(0.25f, 0.9f, 0.3f, 1);
    public Vector4 RingFlankColor { get; set; } = new(0.3f, 0.55f, 1f, 1);
    public Vector4 RingFrontColor { get; set; } = new(1f, 0.25f, 0.25f, 1);
    public Vector4 RingNoneColor { get; set; } = new(1f, 1f, 1f, 0.85f);
    public Vector4 CostColor { get; set; } = DefaultCostColor;
    public Vector4 CostLackColor { get; set; } = DefaultCostLack;
    public static readonly Vector4 DefaultCostColor = new(0.97f, 0.85f, 0.97f, 1);
    public static readonly Vector4 DefaultCostLack = new(1f, 0.27f, 0.27f, 1);
    public int CostSize { get; set; } = 100;
    public int CostX { get; set; }
    public int CostY { get; set; }

    // Page Général : parties cochées pour changer la police ou la texture d'un coup (absente : choix de départ).
    public Dictionary<string, bool> FontPicks { get; set; } = new();
    public Dictionary<string, bool> TexturePicks { get; set; } = new();
    public Dictionary<string, bool> InkPicks { get; set; } = new(); // pareil, pour la couleur des textes
    public Dictionary<string, bool> BackPicks { get; set; } = new(); // pareil, pour le fond des barres

    // Police de chaque texte (nom d'une police du jeu, ou « Expressway »), et fichier d'Expressway si elle n'est pas dans les polices de Windows.
    public string CooldownFont { get; set; } = "TrumpGothic";
    public string CostFont { get; set; } = "Axis";
    public string StackFont { get; set; } = "MiedingerMid";
    public string ExpresswayPath { get; set; } = "";

    // Contour des textes : actif, couleur et épaisseur (1 = comme avant).
    public bool CooldownOutline { get; set; } = true;
    public Vector4 CooldownOutlineColor { get; set; } = new(0, 0, 0, 1);
    public int CooldownOutlineWidth { get; set; } = 1;
    // Taille du texte de recharge en % de la taille de base.
    public int CooldownTextSize { get; set; } = 100;
    public bool CostOutline { get; set; } = true;
    public Vector4 CostOutlineColor { get; set; } = new(0.6f, 0.31f, 0.56f, 1);
    public Vector4 CostLackOutlineColor { get; set; } = new(0.45f, 0.04f, 0.04f, 1);
    public int CostOutlineWidth { get; set; } = 1;
    public bool StackOutline { get; set; } = true;
    public Vector4 StackOutlineColor { get; set; } = new(0.7f, 0.33f, 0.05f, 1);
    public int StackOutlineWidth { get; set; } = 1;

    // Texte des stacks.
    // Raccourci clavier de l'action (lu sur la barre d'action du jeu), en haut à gauche de l'icône.
    public bool ShowKeybinds { get; set; }
    public int KeybindSize { get; set; } = 100;
    public int KeybindX { get; set; }
    public int KeybindY { get; set; }
    public string KeybindFont { get; set; } = "Axis";
    public Vector4 KeybindColor { get; set; } = Ui.Ink;
    public bool KeybindOutline { get; set; } = true;
    public Vector4 KeybindOutlineColor { get; set; } = new(0, 0, 0, 1);
    public int KeybindOutlineWidth { get; set; } = 1;
    public CdText KeyStyle() => new() { Font = KeybindFont, Size = KeybindSize, Color = KeybindColor, Outline = KeybindOutline, OutlineColor = KeybindOutlineColor, OutlineWidth = KeybindOutlineWidth, X = KeybindX, Y = KeybindY };

    // Ceux d'un groupe deviennent ceux de tous : plus aucun n'a les siens.
    public void KeysEverywhere(Group from, IEnumerable<Group> groups)
    {
        var style = from.KeysStyle(this);
        ShowKeybinds = from.KeysShown(this);
        (KeybindFont, KeybindSize, KeybindColor, KeybindX, KeybindY) = (style.Font, style.Size, style.Color, style.X, style.Y);
        (KeybindOutline, KeybindOutlineColor, KeybindOutlineWidth) = (style.Outline, style.OutlineColor, style.OutlineWidth);
        foreach (var group in groups) (group.ShowKeys, group.KeyText) = (null, null);
    }

    public Vector4 StackColor { get; set; } = Ui.Ink;
    // Taille du texte des stacks en % de la taille de base.
    public int StackSize { get; set; } = 100;
    public int StackX { get; set; }
    public int StackY { get; set; }

    // Profils, et profil utilisé par chaque personnage (identifiant du personnage).
    public List<Profile> Profiles { get; set; } = new();
    public Guid DefaultProfile { get; set; }
    public Dictionary<ulong, Guid> Assignments { get; set; } = new();
    public Dictionary<ulong, string> Characters { get; set; } = new();

    // Anciennes versions : les groupes étaient directement ici. Repris dans un profil au chargement.
    public List<Group> Groups { get; set; } = new();

    public static List<Tier> DefaultTiers() => new()
    {
        new Tier { Seconds = 5, Color = new Vector4(1f, 0.25f, 0.25f, 1) },
        new Tier { Seconds = 10, Color = new Vector4(1f, 0.65f, 0.1f, 1) },
    };
}
