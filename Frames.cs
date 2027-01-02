using Dalamud.Interface.Textures.TextureWraps;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Game.ClientState.Objects.Enums;
using Dalamud.Game.ClientState.Objects.Types;
using Dalamud.Interface.Textures;
using Dalamud.Interface.Utility;
using FFXIVClientStructs.FFXIV.Client.Game.Group;
using FFXIVClientStructs.FFXIV.Client.UI.Agent;
using Newtonsoft.Json;
using ActionManager = FFXIVClientStructs.FFXIV.Client.Game.ActionManager;
using GameObjectStruct = FFXIVClientStructs.FFXIV.Client.Game.Object.GameObject;
using UIModule = FFXIVClientStructs.FFXIV.Client.UI.UIModule;

namespace JolieAuras;

public enum PartyRole { Tank, Healer, Melee, Ranged, Caster }
public enum FrameColor { Job, Role, Single, Dark }
// Les nouveaux points vont à la fin : le numéro est enregistré.
public enum FramePlace { Above, Below, Left, Right, Inside, InsideTop, InsideBottom, LeftTop, LeftBottom, RightTop, RightBottom }

public enum ShieldPlace { AfterLife, FromLeft, FromRight }

// Bouclier d'un cadre ou d'une nameplate. Sa couleur est à part : elle existait avant.
public sealed class ShieldLook
{
    public bool Show { get; set; } = true;
    public ShieldPlace Place { get; set; }
    public string Texture { get; set; } = string.Empty;
    // Part de la hauteur de la barre, et de quel côté elle se met.
    public int Height { get; set; } = 100;
    public Align Side { get; set; } = Align.Start;
    public bool Border { get; set; }
    public int BorderWidth { get; set; } = 1;
    public Vector4 BorderColor { get; set; } = new(0, 0, 0, 1);
    // Surbouclier : la part qui dépasse la vie maximum, dessinée par-dessus la vie.
    public bool Over { get; set; } = true;
    public Vector4? OverColor { get; set; }
}

public enum PurgeMark { Border, Health, Both }

// Ce qui vaut pour tous les cadres à la fois.
public sealed class FrameShared
{
    // La vie et la mana glissent vers leur nouvelle valeur.
    public bool Smooth { get; set; } = true;
    // Sous la souris, par-dessus la bordure normale.
    public bool HoverBorder { get; set; } = true;
    public int HoverBorderWidth { get; set; } = 2;
    public Vector4 HoverBorderColor { get; set; } = new(1f, 0.82f, 0.35f, 0.9f);
    // La touche pressée vise la personne du cadre survolé.
    public bool HoverCast { get; set; }
    // Effet que je peux dissiper, quand je suis soigneur.
    public bool Purge { get; set; } = true;
    public PurgeMark PurgeOn { get; set; }
    public int PurgeWidth { get; set; } = 2;
    public Vector4 PurgeColor { get; set; } = new(0.72f, 0.45f, 1f, 1f);
    public Vector4 ShieldColor { get; set; } = new(1f, 0.597f, 0f, 0.664f);
    public ShieldLook Shield { get; set; } = new();
    public bool ShowHeals { get; set; } = true;
    public Vector4 MyHealColor { get; set; } = new(0.45f, 1f, 0.55f, 0.6f);
    public bool OthersHeals { get; set; } = true;
    public Vector4 OtherHealColor { get; set; } = new(0.45f, 0.78f, 1f, 0.5f);
}

// Une rangée d'effets (buffs ou débuffs) d'un cadre.
public sealed class FrameEffects
{
    public bool Show { get; set; } = true;
    public bool OnlyMine { get; set; }
    public bool OnlyDispel { get; set; }
    // Posture, nourriture : sans durée, ou de plus de dix minutes.
    public bool HidePermanent { get; set; } = true;
    public int Size { get; set; } = 24;
    public int Gap { get; set; } = 2;
    public int Max { get; set; } = 6;
    // Cadres : placés à part, avec le côté et les décalages ci-dessous. Sinon, en rangée au-dessus du cadre.
    public bool Apart { get; set; }
    public FramePlace Place { get; set; } = FramePlace.Below;
    public Align Align { get; set; } = Align.Start;
    public int X { get; set; }
    public int Y { get; set; }
    public bool Border { get; set; }
    public int BorderWidth { get; set; } = 1;
    public Vector4 BorderColor { get; set; } = new(0, 0, 0, 1);
    public bool ShowTime { get; set; } = true;
    public CdText Time { get; set; } = new() { Font = Fonts.Expressway, Points = 15 };
    public int Low { get; set; } = 5;
    public Vector4 LowColor { get; set; } = new(1f, 0.45f, 0.38f, 1f);
    // Nombre de charges. Taille 0 : elle suit celle des icônes.
    public bool ShowStacks { get; set; } = true;
    public CdText Stacks { get; set; } = new() { Font = Fonts.Expressway };
    public Align StacksAlign { get; set; } = Align.End;
}

// Cadre d'un joueur ou d'un ennemi : moi, groupe, cible, cible de la cible, focalisation.
public class UnitFrameConfig
{
    public bool Enabled { get; set; }
    // Cache le cadre du jeu qu'il remplace.
    public bool HideGame { get; set; } = true;
    public bool CombatOnly { get; set; }
    public bool CalmOnly { get; set; } // seulement hors combat
    // Réglages par rôle ou par job (FrameRoles.cs) : ceux qui sont à l'écran (0 : ceux de tous), ceux de tous quand ils n'y sont pas, et ce que chacun a de différent.
    public uint Worn { get; set; }
    public string? Common { get; set; }
    public Dictionary<uint, string> Own { get; set; } = new();
    public Vector2 Position { get; set; } = new(900, 640);
    public int Alpha { get; set; } = 100;
    public int Range { get; set; } = 30;
    public int RangeAlpha { get; set; } = 100;
    public int RangeDark { get; set; }

    public int Width { get; set; } = 320;
    public int Height { get; set; } = 32;
    public string Texture { get; set; } = string.Empty;
    public FrameColor ColorMode { get; set; }
    public Vector4 Color { get; set; } = new(0.78f, 0.28f, 0.25f, 1f);
    public Vector4 FriendColor { get; set; } = new(0.35f, 0.62f, 0.38f, 1f);
    public Vector4 TankColor { get; set; } = new(0.25f, 0.42f, 0.78f, 1f);
    public Vector4 HealerColor { get; set; } = new(0.28f, 0.62f, 0.34f, 1f);
    public Vector4 DpsColor { get; set; } = new(0.68f, 0.26f, 0.26f, 1f);
    public Vector4 BackColor { get; set; } = new(0x3B / 255f, 0x3B / 255f, 0x3F / 255f, 0.9f);
    // Couleur « Noir » : vie noire sur fond gris, à part pour retrouver les autres couleurs en changeant de choix.
    public Vector4 DarkColor { get; set; } = new(0.07f, 0.07f, 0.07f, 1f);
    public Vector4 DarkBack { get; set; } = new(0.38f, 0.38f, 0.38f, 1f);
    [JsonIgnore] public Vector4 Back => ColorMode == FrameColor.Dark ? DarkBack : BackColor;
    // Bouclier et soins : anciens réglages de chaque cadre, repris une fois dans « Tous les cadres ».
    public Vector4 ShieldColor { get; set; } = new(1, 1, 1, 0.35f);
    public ShieldLook Shield { get; set; } = new();
    public bool ShowHeals { get; set; } = true;
    public Vector4 MyHealColor { get; set; } = new(0.45f, 1f, 0.55f, 0.6f);
    public bool OthersHeals { get; set; } = true;
    public Vector4 OtherHealColor { get; set; } = new(0.45f, 0.78f, 1f, 0.5f);
    public bool Border { get; set; } = true;
    public int BorderWidth { get; set; } = 1;
    public Vector4 BorderColor { get; set; } = new(0, 0, 0, 1);
    public bool TargetBorder { get; set; }
    public int TargetBorderWidth { get; set; } = 2;
    public Vector4 TargetBorderColor { get; set; } = Vector4.One;

    public bool ShowMana { get; set; }
    public bool ManaHealers { get; set; }
    public int ManaHeight { get; set; } = 6;
    public Vector4 ManaColor { get; set; } = new(0.78f, 0.42f, 0.66f, 1f);
    public bool ManaBorder { get; set; } = true;
    public int ManaBorderWidth { get; set; } = 1;
    public Vector4 ManaBorderColor { get; set; } = new(0, 0, 0, 1);
    // Détachée : sa propre barre, posée au milieu du bas du cadre puis décalée.
    public bool ManaApart { get; set; }
    public int ManaWidth { get; set; } = 200;
    public int ManaX { get; set; }
    public int ManaY { get; set; }
    public bool ShowManaText { get; set; }
    public string? ManaTag { get; set; }
    public Align ManaAlign { get; set; } = Align.Center;
    public CdText ManaText { get; set; } = new() { Font = Fonts.Expressway, Points = 16 };

    public bool ShowJob { get; set; } = true;
    // Dessin du job seul, sans son carré.
    public bool JobBare { get; set; }
    public int JobSize { get; set; } = 26;
    public FramePlace JobPlace { get; set; } = FramePlace.Inside;
    public Align JobAlign { get; set; } = Align.Start;
    public int JobX { get; set; }
    public int JobY { get; set; }

    public bool ShowName { get; set; } = true;
    public bool ShowLevel { get; set; } = true;
    // 0 : complet, 1 : prénom, 2 : initiales (joueurs seulement).
    public int NameFormat { get; set; }
    public Align NameAlign { get; set; } = Align.Start;
    public CdText Name { get; set; } = new() { Font = Fonts.Expressway, Points = 20 };
    public bool ShowHealth { get; set; } = true;
    public int HealthFormat { get; set; }
    public Align HealthAlign { get; set; } = Align.End;
    public CdText Health { get; set; } = new() { Font = Fonts.Expressway, Points = 18 };

    public FrameEffects Buffs { get; set; } = new();
    public FrameEffects Debuffs { get; set; } = new();

    public bool ShowCast { get; set; } = true;
    public int CastHeight { get; set; } = 20;
    public int CastGap { get; set; } = 3;
    public Vector4 CastColor { get; set; } = new(0.55f, 0.55f, 0.58f, 1f);
    public Vector4 InterruptColor { get; set; } = new(0.88f, 0.66f, 0.18f, 1f);
    public bool ShowCastIcon { get; set; } = true;
    public bool ShowCastName { get; set; } = true;
    public bool ShowCastTime { get; set; } = true;
    public Align CastNameAlign { get; set; } = Align.Start;
    public CdText Cast { get; set; } = new() { Font = Fonts.Expressway, Points = 16 };
    public Align CastTimeAlign { get; set; } = Align.End;
    public CdText CastTime { get; set; } = new() { Font = Fonts.Expressway, Points = 16 };

    // Invulnérabilité d'un tank ou d'un ennemi : au milieu de la barre de vie, avec le temps qui reste. Taille 0 : d'après la hauteur du cadre.
    public bool ShowSafe { get; set; } = true;
    public bool SafeBorder { get; set; } = true;
    public Align SafeAlign { get; set; } = Align.Center;
    public CdText Safe { get; set; } = new() { Font = Fonts.Expressway, Color = Overlay.SafeGold };

    // Tags des textes. Nuls : ceux qui correspondent aux anciens formats.
    public string? NameTag { get; set; }
    public string? HealthTag { get; set; }
    public string? CastTag { get; set; }
    public string? CastTimeTag { get; set; }
    [JsonIgnore] public string NameShown => NameTag ?? (ShowLevel ? "Niv. [niveau] " : string.Empty) + (NameFormat switch { 1 => "[prenom]", 2 => "[initiales]", _ => "[nom]" });
    [JsonIgnore] public string HealthShown => HealthTag ?? HealthFormat switch { 0 => "[valeur:court]   [pourcent]", 1 => "[pourcent]", 2 => "[valeur:court]", _ => "[valeur:court] / [max:court]" };
    // Textes ajoutés.
    public List<FrameText>? Texts { get; set; }

    // Nul tant qu'elles n'ont pas été créées : une liste déjà remplie serait doublée au chargement.
    public List<PlateRule>? Rules { get; set; }

    [JsonIgnore] public List<PlateRule> AllRules => Rules ??= StartRules();
    protected virtual List<PlateRule> StartRules() => new();

    // Reprend tous les réglages d'un autre cadre, sauf sa place et le fait d'être affiché.
    public void CopyFrom(UnitFrameConfig other)
    {
        var place = Position;
        FrameRoles.Write(this, FrameRoles.Read(other, null));
        Position = place;
    }

    public static UnitFrameConfig ForTarget() => new()
    {
        Buffs = new FrameEffects { Place = FramePlace.Above, Max = 10 },
        Debuffs = new FrameEffects { OnlyMine = true, Size = 28, Max = 10, Y = 26 },
    };

    // Mon personnage : sa mana, tous ses effets ; mon incantation a déjà sa propre barre.
    public static UnitFrameConfig ForPlayer() => new()
    {
        Position = new Vector2(480, 640), ShowMana = true, ManaHealers = false, ShowCast = false,
        Buffs = new FrameEffects { Place = FramePlace.Above, Max = 10 },
        Debuffs = new FrameEffects { Size = 28, Max = 10, Y = 4 },
    };

    // Couleurs, bords et textes du style de départ des cadres Joueur et Groupe.
    protected void Dress()
    {
        (Height, ColorMode, Border, BorderWidth) = (40, FrameColor.Job, true, 1);
        BackColor = new Vector4(0.184f, 0.18f, 0.18f, 1f);
        FriendColor = new Vector4(0.483f, 0.723f, 0.375f, 1f);
        ShieldColor = new Vector4(1f, 0.597f, 0f, 0.664f);
        ManaColor = new Vector4(0f, 0.635f, 0.988f, 1f);
        (TargetBorder, TargetBorderWidth, ShowCast) = (true, 1, false);
        // Icône de job à cheval sur le coin, nom et vie à cheval sur les bords.
        (ShowJob, JobBare, JobSize, JobPlace, JobAlign, JobX) = (true, true, 30, FramePlace.Inside, Align.Start, -15);
        (ShowName, NameTag, NameAlign) = (true, "[nom]", Align.End);
        (ShowHealth, HealthAlign) = (true, Align.Start);
    }

    public static UnitFrameConfig StyledPlayer()
    {
        var frame = new UnitFrameConfig { Width = 300, ShowMana = false };
        frame.Dress();
        (frame.Height, frame.JobY, frame.TargetBorder) = (30, -12, false);
        frame.Name = new CdText { Font = Fonts.Expressway, Points = 20, X = 1, Y = -15 };
        frame.HealthTag = "[valeur:court] - [pourcent]";
        frame.Health = new CdText { Font = Fonts.Expressway, Points = 20, X = -13, Y = 13 };
        frame.Texts = new List<FrameText> { new() { Tag = "Lv [niveau]", Align = Align.Start, Style = new CdText { Font = Fonts.Expressway, Points = 20, X = -1, Y = -15 } } };
        // Mes buffs au milieu de l'écran : le cadre est à gauche du centre.
        frame.Buffs = new FrameEffects { Place = FramePlace.Above, Align = Align.Center, Size = 40, Gap = 2, Max = 10, X = 370, Y = -7, Border = true, Time = new CdText { Font = Fonts.Expressway, Points = 20 } };
        frame.Debuffs = new FrameEffects { Place = FramePlace.Above, Align = Align.End, Size = 52, Gap = 3, Max = 10, Y = -82, Border = true, HidePermanent = false, Time = new CdText { Font = Fonts.Expressway, Points = 20 } };
        return frame;
    }

    // Comme le mien, avec une mana détachée à cheval sur le bas du cadre (elle ne s'affiche que pour un joueur).
    public static UnitFrameConfig StyledTarget()
    {
        var frame = StyledPlayer();
        (frame.Range, frame.RangeAlpha) = (30, 25);
        (frame.ShowMana, frame.ManaApart, frame.ManaWidth, frame.ManaHeight, frame.ManaX, frame.ManaY) = (true, true, 175, 10, 56, -6);
        (frame.ShowManaText, frame.ManaText) = (true, new CdText { Font = Fonts.Expressway, Points = 20 });
        // Sous la cible de la cible, qui se place juste en dessous à droite.
        (frame.ShowCast, frame.CastGap) = (true, 34);
        // Icône à part des textes : un ennemi n'en a pas, et ils ne doivent pas bouger.
        (frame.JobPlace, frame.JobX, frame.JobY) = (FramePlace.InsideTop, -15, -15);
        (frame.Health.X, frame.Texts![0].Style.X) = (2, 14);
        // Au-dessus du cadre ; déplacés à part, les buffs se mettent dessous.
        frame.Buffs = new FrameEffects { Place = FramePlace.Below, Size = 45, Gap = 2, Max = 16, Y = 6, HidePermanent = false, Border = true, Time = new CdText { Font = Fonts.Expressway, Points = 20 } };
        frame.Debuffs = new FrameEffects { Place = FramePlace.Above, Size = 46, Gap = 2, Max = 7, Y = -16, OnlyMine = true, HidePermanent = false, Border = true, Time = new CdText { Font = Fonts.Expressway, Points = 20 } };
        return frame;
    }

    // Une petite barre avec le nom à cheval sur le haut, rien d'autre.
    public static UnitFrameConfig StyledTargetTarget()
    {
        var frame = new UnitFrameConfig();
        frame.Dress();
        (frame.Width, frame.Height, frame.Range, frame.RangeAlpha, frame.TargetBorder) = (160, 20, 30, 25, false);
        (frame.ShowJob, frame.ShowHealth, frame.ShowMana) = (false, false, false);
        frame.ShieldColor = new Vector4(0.949f, 0.741f, 0.886f, 1f);
        (frame.NameAlign, frame.Name) = (Align.Center, new CdText { Font = Fonts.Expressway, Points = 16, Y = -10 });
        (frame.Buffs.Show, frame.Debuffs.Show) = (false, false);
        return frame;
    }

    // Cible de la cible et focalisation : plus petits, sans buffs.
    public static UnitFrameConfig Small(float x, float y) => new()
    {
        Position = new Vector2(x, y), Width = 200, Height = 24, ShowLevel = false, HealthFormat = 1, JobSize = 22, CastHeight = 16,
        Name = new CdText { Font = Fonts.Expressway, Points = 17 }, Health = new CdText { Font = Fonts.Expressway, Points = 16 }, Cast = new CdText { Font = Fonts.Expressway, Points = 14 }, CastTime = new CdText { Font = Fonts.Expressway, Points = 14 },
        Buffs = new FrameEffects { Show = false, Place = FramePlace.Above },
        Debuffs = new FrameEffects { OnlyMine = true, Size = 22, Y = 20 },
    };
}

// Place et disposition d'un cadre de groupe ou d'alliance, gardées pour un job.
public sealed record PartyPlace(Vector2 Position, bool Horizontal, int PerLine, bool Leftward, int GapX, int GapY);

public class PartyFrameConfig : UnitFrameConfig
{
    // Ancienne disposition selon le job, reprise une fois dans Own (FrameRoles.cs).
    public bool PlaceByJob { get; set; }
    public uint PlaceJob { get; set; }
    public PartyPlace? CommonPlace { get; set; }
    public Dictionary<uint, PartyPlace> JobPlaces { get; set; } = new();

    [JsonIgnore]
    public PartyPlace Place
    {
        get => new(Position, Horizontal, PerLine, Leftward, GapX, GapY);
        set => (Position, Horizontal, PerLine, Leftward, GapX, GapY) = (value.Position, value.Horizontal, value.PerLine, value.Leftward, value.GapX, value.GapY);
    }

    public PartyFrameConfig()
    {
        Position = new Vector2(60, 420);
        Width = 200;
        Height = 44;
        RangeAlpha = 45;
        TargetBorder = true;
        ShowMana = true;
        ManaHealers = true;
        ShowLevel = false;
        HealthFormat = 1;
        ShowCast = false;
        CastHeight = 14;
        Cast.Points = 13;
        Name.Points = 18;
        Name.Y = -9;
        Health.Points = 17;
        Health.Y = -9;
        Buffs = new FrameEffects { OnlyMine = true, Apart = true, Size = 16, Max = 5, Place = FramePlace.Inside, Align = Align.End, X = -3, Y = 9, Time = new CdText { Font = Fonts.Expressway, Points = 13 } };
        Debuffs = new FrameEffects { Apart = true, Size = 26, Max = 5, Place = FramePlace.Right, X = 2 };
    }

    public static PartyFrameConfig Styled()
    {
        var frame = new PartyFrameConfig { Width = 325, PerLine = 4, GapX = 9, GapY = 39, Leftward = true, Range = 30, RangeAlpha = 25, ShowMana = true, ManaHealers = false };
        frame.Dress();
        frame.JobY = -17;
        (frame.ShowLeader, frame.LeaderSize, frame.LeaderX, frame.LeaderY) = (true, 24, 10, -20);
        frame.Name = new CdText { Font = Fonts.Expressway, Points = 20, X = 1, Y = -20 };
        frame.HealthTag = "[valeur:court]";
        frame.Health = new CdText { Font = Fonts.Expressway, Points = 20, X = -11, Y = 17 };
        (frame.ManaApart, frame.ManaWidth, frame.ManaHeight, frame.ManaX, frame.ManaY, frame.ShowManaText) = (true, 200, 10, 40, -5, true);
        frame.Buffs = new FrameEffects { OnlyMine = true, Apart = true, Size = 24, Gap = 4, Max = 4, Place = FramePlace.Inside, Align = Align.Start, X = 32, Y = -22, Border = true, Time = new CdText { Font = Fonts.Expressway, Points = 16, Y = 9 } };
        frame.Debuffs = new FrameEffects { HidePermanent = false, Apart = true, Size = 30, Gap = 4, Max = 4, Place = FramePlace.Inside, Align = Align.Start, X = 132, Y = 1, Border = true, Time = new CdText { Font = Fonts.Expressway, Points = 16, Y = 12 } };
        return frame;
    }

    // Membre sur une autre carte ou un autre monde : cadre vide de cette couleur.
    public bool ShowAway { get; set; } = true;
    public Vector4 AwayColor { get; set; } = new(0.184f, 0.18f, 0.18f, 1f);
    // Membre mort : cadre de cette couleur et tête de mort, puis ange quand une résurrection l'attend.
    public bool ShowDead { get; set; } = true;
    public Vector4 DeadColor { get; set; } = new(0.42f, 0.42f, 0.43f, 1f);
    // Mon partenaire de danse : son icône de job pulse dans cette couleur.
    public bool PartnerPulse { get; set; } = true;
    public Vector4 PartnerColor { get; set; } = new(1f, 0.43f, 0.75f, 1f);
    // Icône du chef de groupe.
    public bool ShowLeader { get; set; }
    public int LeaderSize { get; set; } = 24;
    public FramePlace LeaderPlace { get; set; } = FramePlace.Inside;
    public Align LeaderAlign { get; set; } = Align.Start;
    public int LeaderX { get; set; }
    public int LeaderY { get; set; }
    // Icône d'un membre qui regarde une cinématique, et de combien sa barre s'assombrit.
    public bool ShowScene { get; set; } = true;
    public int SceneSize { get; set; } = 34;
    public int SceneDark { get; set; } = 40;
    public FramePlace ScenePlace { get; set; } = FramePlace.Inside;
    public Align SceneAlign { get; set; } = Align.Center;
    public int SceneX { get; set; }
    public int SceneY { get; set; }

    // Déverrouillé : faux groupe de huit, ou de quatre.
    public bool PreviewFour { get; set; }
    public bool ShowSolo { get; set; }
    // Groupe de quatre au plus : seulement les autres. Seul, je reste affiché (ShowSolo).
    public bool HideSelfFour { get; set; }
    // Quel que soit le nombre de joueurs.
    public bool HideSelf { get; set; }
    public bool WithoutMe(int count) => count > 1 && (HideSelf || (HideSelfFour && count <= 4));
    public bool Horizontal { get; set; }
    public int PerLine { get; set; } = 8;
    // Les colonnes suivantes se mettent à gauche ; la première ne bouge pas.
    public bool Leftward { get; set; }
    public int GapX { get; set; } = 6;
    public int GapY { get; set; } = 6;
    // Rangé par rôle, dans cet ordre (nul : ordre de départ). Sinon, l'ordre de la liste d'équipe du jeu.
    public bool SortRoles { get; set; }
    public bool SelfFirst { get; set; }
    public PartyRole[]? RoleOrder { get; set; }
    [JsonIgnore] public PartyRole[] Roles => (RoleOrder ?? Array.Empty<PartyRole>()).Concat(Enum.GetValues<PartyRole>()).Distinct().ToArray();

    protected override List<PlateRule> StartRules() => new()
    {
        new() { Type = PlateRuleType.Aggro, Role = PlateRole.NotTank, Part = PlatePart.Border, Color = new Vector4(0.92f, 0.25f, 0.2f, 1f) },
    };
}

// Une des deux autres équipes d'un raid en alliance : comme le groupe, en plus petit.
public sealed class AllianceFrameConfig : PartyFrameConfig
{
    public AllianceFrameConfig()
    {
        Dress();
        Position = new Vector2(-1); // placée au premier affichage, selon l'écran
        (Width, Height, PerLine, GapX, GapY, Leftward) = (190, 26, 4, 16, 6, false);
        (Range, RangeAlpha, ShowMana, SortRoles) = (30, 35, false, true);
        (JobSize, JobX, ShowLevel) = (24, -12, false);
        (NameAlign, Name) = (Align.Start, new CdText { Font = Fonts.Expressway, Points = 16, X = 14 });
        (HealthAlign, HealthTag, Health) = (Align.End, "[pourcent]", new CdText { Font = Fonts.Expressway, Points = 15 });
        (Buffs.Show, Debuffs.Show) = (false, false);
    }

    // Lettre de l'équipe (A, B ou C) au-dessus du bloc.
    public bool ShowTitle { get; set; } = true;
    public CdText Title { get; set; } = new() { Font = Fonts.Expressway, Points = 18 };
    public string TitleTag { get; set; } = "Alliance [lettre]";
    public Align TitleAlign { get; set; } = Align.Center;
    [JsonIgnore] public string Letter = string.Empty;
}

public sealed partial class Overlay
{
    // Tout ce qu'un cadre affiche à cet instant.
    private sealed class FrameUnit
    {
        public IGameObject? Object;
        public int Index;
        public string Name = string.Empty, Victim = string.Empty, CastTarget = string.Empty;
        public float Distance = -1; // inconnue
        public uint Job;
        public int Level;
        public float Hp, MaxHp, Mp, MaxMp, Shield, MyHeal, OtherHeal;
        public bool Dead, Raised, Hostile, IsTarget, Far, Player, Away, Leader, Scene, Partner;
        public Vector4 Color, BorderColor, NameColor;
        public float BorderWidth;
        // Invulnérabilité : secondes qui restent ; Endless : sans durée connue.
        public float Safe;
        // Groupe : à qui est ce cadre, pour le cooldown tracker.
        public CooldownBook.Member Member;
        // Liste d'inimitié.
        public int Threat;
        public string Letter = string.Empty;
        public uint Sign;
        public List<PlateEffect> Buffs = new(), Debuffs = new();
        public (string Name, uint Icon, float Now, float Total, bool Interruptible)? Cast;
    }

    // Barres fluides : part affichée de chaque barre, et quand elle a été dessinée pour la dernière fois.
    private readonly Dictionary<(object Frame, ulong Id, int Part), (float Shown, long Seen)> gliding = new();

    private float Glide(object frame, ulong id, int part, float real)
    {
        var now = Environment.TickCount64;
        // Barre qui vient d'apparaître, ou qui montre quelqu'un d'autre : tout de suite à sa vraie valeur.
        var shown = gliding.TryGetValue((frame, id, part), out var last) && now - last.Seen < 500 ? real + (last.Shown - real) * MathF.Exp(-9 * ImGui.GetIO().DeltaTime) : real;
        if (MathF.Abs(shown - real) < 0.001f) shown = real;
        if (gliding.Count > 400) foreach (var old in gliding.Where(g => now - g.Value.Seen > 500).Select(g => g.Key).ToList()) gliding.Remove(old);
        gliding[(frame, id, part)] = (shown, now);
        return shown;
    }

    private FrameShared Shared => Config.AllFrames ?? new FrameShared();
    // Cadre sous la souris à l'image précédente : il est dessiné avant que la souris soit lue.
    private string overFrame = string.Empty, overFrameNow = string.Empty;
    private readonly Vector2?[] allianceDrags = new Vector2?[2];
    private Vector2? playerDrag, partyDrag, targetDrag, targetTargetDrag, focusDrag;
    private readonly Dictionary<string, Vector2?> effectDrags = new();
    private nint frameHover; // dernier joueur donné au jeu comme « sous la souris »

    // Rôle d'un job dans le groupe. Un métier n'en a pas.
    private static PartyRole? PartyRoleOf(uint job)
    {
        if (job == 0 || !Plugin.DataManager.GetExcelSheet<Lumina.Excel.Sheets.ClassJob>().TryGetRow(job, out var row)) return null;
        return row.Role switch
        {
            1 => PartyRole.Tank, 4 => PartyRole.Healer, 2 => PartyRole.Melee,
            3 => row.PrimaryStat == 4 ? PartyRole.Caster : PartyRole.Ranged, // 4 : Intelligence
            _ => null,
        };
    }

    // Membres dans l'ordre des cadres. À rôle égal, l'ordre du jeu.
    private List<T> PartyOrder<T>(PartyFrameConfig config, IEnumerable<T> members, Func<T, uint> job, Func<T, bool> self)
    {
        if (!config.SortRoles) return members.ToList();
        var roles = config.Roles;
        int Rank(T m) => PartyRoleOf(job(m)) is { } role ? Array.IndexOf(roles, role) : roles.Length;
        var left = members.OrderBy(m => config.SelfFirst && self(m) ? -1 : Rank(m)).ToList();
        if (left.Count is <= 4 or > 8) return left;

        // Deux blocs de 4 : chaque rôle a la même place dans les deux. Sans second du même rôle, c'est le dernier de l'ordre qui prend la place.
        List<T> first = new(), second = new();
        var pairs = left.Count - 4;
        while (left.Count > 0)
        {
            var rank = Rank(left[0]);
            first.Add(left[0]);
            left.RemoveAt(0);
            if (first.Count > pairs) continue;
            var same = left.FindIndex(m => Rank(m) == rank);
            var at = same >= 0 ? same : left.Count - 1;
            second.Add(left[at]);
            left.RemoveAt(at);
        }

        return first.Concat(second).ToList();
    }

    // Place de chaque membre, dans l'écran.
    private List<(Vector2 Pos, Vector2 Size)> PartySpots(PartyFrameConfig config, int count)
    {
        var scale = ImGuiHelpers.GlobalScale;
        var size = new Vector2(MathF.Round(config.Width * scale), MathF.Round(config.Height * scale));
        var cast = config.ShowCast ? config.CastHeight + config.CastGap : 0;
        var step = size + new Vector2(config.GapX, config.GapY + cast) * scale;
        var line = Math.Max(1, config.PerLine);
        var from = new Vector2(Snap(config.Position.X), Snap(config.Position.Y));
        if (config.Leftward && config.Horizontal) from.X -= (Math.Min(count, line) - 1) * step.X;
        return Enumerable.Range(0, count).Select(i =>
        {
            var place = config.Horizontal ? new Vector2(i % line, i / line) : new Vector2(config.Leftward ? -(i / line) : i / line, i % line);
            return (from + place * step, size);
        }).ToList();
    }

    // Une seule fois : style de départ des cadres Joueur et Groupe, à la place de ceux de DelvUI s'il est là.
    // Un cadre déjà affiché garde ses réglages.
    private void StyleFrames(Vector2 screen)
    {
        Config.FramesStyled = true;
        if (!Config.PlayerFrame.Enabled)
        {
            Config.PlayerFrame.CopyFrom(UnitFrameConfig.StyledPlayer());
            Config.PlayerFrame.Position = DelvAnchors.Find(1, screen)?.Pos ?? screen / 2 + new Vector2(-520, 265);
        }

        if (!Config.PartyFrames.Enabled)
        {
            Config.PartyFrames.CopyFrom(PartyFrameConfig.Styled());
            var party = screen / 2 + new Vector2(-681, -170);
            // Deux colonnes doivent tenir dans l'écran.
            Config.PartyFrames.Position = DelvAnchors.PartyFrames(4, screen)?[0].Pos ?? party with { X = MathF.Max(party.X, 345) };
        }

        plugin.Save();
    }

    // Une seule fois : bouclier et soins réglés cadre par cadre passent dans « Tous les cadres », comme la purge.
    private void ShareFrames()
    {
        var from = Config.PartyFrames.Enabled ? Config.PartyFrames : Config.PlayerFrame;
        Config.AllFrames = new FrameShared
        {
            ShieldColor = from.ShieldColor, Shield = JsonConvert.DeserializeObject<ShieldLook>(JsonConvert.SerializeObject(from.Shield)) ?? new(),
            ShowHeals = from.ShowHeals, MyHealColor = from.MyHealColor, OthersHeals = from.OthersHeals, OtherHealColor = from.OtherHealColor,
        };
        foreach (var frame in new[] { Config.PartyFrames, Config.PlayerFrame, Config.TargetFrame, Config.TargetTargetFrame, Config.FocusFrame })
            frame.Rules?.RemoveAll(r => r is { Type: PlateRuleType.Dispellable, Part: PlatePart.Border });
        plugin.Save();
    }

    // De même pour la cible et la cible de la cible. Un cadre affiché n'est repris que s'il a encore sa taille d'origine.
    private void StyleTargets(Vector2 screen)
    {
        Config.TargetsStyled = true;
        var (target, second) = (Config.TargetFrame, Config.TargetTargetFrame);
        if (!target.Enabled || (target.Width, target.Height) == (320, 32))
        {
            target.CopyFrom(UnitFrameConfig.StyledTarget());
            target.Position = DelvAnchors.Find(2, screen)?.Pos ?? screen / 2 + new Vector2(220, 265);
        }

        if (!second.Enabled || (second.Width, second.Height) == (200, 24))
        {
            second.CopyFrom(UnitFrameConfig.StyledTargetTarget());
            second.Position = DelvAnchors.Find(6, screen)?.Pos ?? screen / 2 + new Vector2(440, 304);
        }

        plugin.Save();
    }

    private void DrawFrames(IBattleChara player, List<(Vector2 Min, Vector2 Max)> covers, ref nint hovered)
    {
        var under = hovered;
        var scale = ImGuiHelpers.GlobalScale;
        var viewport = ImGui.GetMainViewport();
        var party = Config.PartyFrames;
        if (!Config.FramesStyled) StyleFrames(viewport.Size);
        if (!Config.TargetsStyled) StyleTargets(viewport.Size);
        if (Config.AllFrames == null) ShareFrames();
        ReadHeals(player);
        partyPlaces.Clear();
        if (party.Enabled && FrameWanted(party) && !Away("Groupe")) Team("groupe", party, ReadParty(party, player), ref partyDrag);
        for (var i = 0; i < 2; i++)
        {
            var alliance = i == 0 ? Config.AllianceOne : Config.AllianceTwo;
            if (!alliance.Enabled || !FrameWanted(alliance) || Away("Alliances")) continue;
            // Première fois : en haut à droite, l'une sous l'autre.
            if (alliance.Position == new Vector2(-1)) alliance.Position = new Vector2(viewport.Size.X * 0.98f - (alliance.Width * 2 + alliance.GapX) * scale, viewport.Size.Y * 0.3f + i * ((alliance.Height + alliance.GapY) * 4 + 40) * scale);
            Team("alliance" + (i + 1), alliance, ReadAlliance(alliance, player, i), ref allianceDrags[i]);
        }

        void Team(string id, PartyFrameConfig party, List<FrameUnit> units, ref Vector2? drag)
        {
            var spots = PartySpots(party, units.Count);
            if (id == "groupe")
                for (var i = 0; i < units.Count; i++) partyPlaces.Add((units[i].Member, spots[i].Pos, spots[i].Size));
            if (!Config.Locked && units.Count > 0) SampleEffects(party, units[0]);
            DrawFrameList(id, party, units, spots, covers, ref under);
            if (!Config.Locked && spots.Count > 0)
            {
                var low = new Vector2(spots.Min(s => s.Pos.X), spots.Min(s => s.Pos.Y));
                var high = new Vector2(spots.Max(s => s.Pos.X + s.Size.X), spots.Max(s => s.Pos.Y + s.Size.Y));
                var place = party.Position;
                DragModule("cadre" + id, viewport.Pos + low, high - low, low, ref drag, p => party.Position = place + p - low);
                DragEffects(id, party, units[0], spots[0].Pos, spots[0].Size);
            }
        }

        var target = Plugin.Targets.Target ?? Plugin.Targets.SoftTarget;
        if (!Away("Joueur")) Single("joueur", Config.PlayerFrame, player, ref playerDrag);
        if (!Away("Cible")) Single("cible", Config.TargetFrame, target, ref targetDrag);
        if (!Away("Cible de la cible")) Single("cibledecible", Config.TargetTargetFrame, TargetOf(target), ref targetTargetDrag);
        if (!Away("Focalisation")) Single("focus", Config.FocusFrame, Plugin.Targets.FocusTarget, ref focusDrag);
        if (!Away("Liste d'inimitié")) DrawEnemyList(player, covers, ref under);
        hovered = under;
        (overFrame, overFrameNow) = (overFrameNow, string.Empty);

        void Single(string id, UnitFrameConfig config, IGameObject? who, ref Vector2? drag)
        {
            if (!config.Enabled || !FrameWanted(config)) return;
            FrameUnit unit;
            if (who != null && who.Address != nint.Zero) unit = ReadUnit(config, who, player, null);
            // Réglages ouverts sans cible : un exemple, pour voir ce qu'on change.
            else if (!Config.Locked) unit = SampleUnit(config, player, 0, player.ClassJob.RowId, true);
            else return;
            var at = new Vector2(Snap(config.Position.X), Snap(config.Position.Y));
            var size = new Vector2(MathF.Round(config.Width * scale), MathF.Round(config.Height * scale));
            if (!Config.Locked) SampleEffects(config, unit);
            DrawFrameList(id, config, new List<FrameUnit> { unit }, new() { (at, size) }, covers, ref under);
            if (Config.Locked) return;
            DragModule("cadre" + id, viewport.Pos + at, size, config.Position, ref drag, p => config.Position = p);
            DragEffects(id, config, unit, at, size);
        }
    }

    // Vraie cible, comme /assist. Pour un joueur, TargetObject de Dalamud donne ce que son personnage regarde : rien, ou quelqu'un d'autre.
    internal static unsafe IGameObject? TargetOf(IGameObject? who)
    {
        if (who == null || who.Address == nint.Zero) return null;
        if (who is not ICharacter) return who.TargetObject;
        ulong id = ((FFXIVClientStructs.FFXIV.Client.Game.Character.Character*)who.Address)->GetTargetId();
        return id is 0 or 0xE0000000 ? null : Plugin.Objects.SearchById(id);
    }

    // Déverrouillé : un exemple à la place d'une rangée vide, pour la voir et la déplacer.
    private void SampleEffects(UnitFrameConfig config, FrameUnit unit)
    {
        if (unit.Shield <= 0 && !unit.Dead) unit.Shield = 0.15f;
        if (unit.Safe <= 0) unit.Safe = 8;
        if (unit.Buffs.Count == 0 && !AuraApart(Config, config, false)) AddEffects(config.Buffs, unit.Buffs, (158u, 14f), (297u, 22f));
        if (unit.Debuffs.Count == 0 && !AuraApart(Config, config, true)) AddEffects(config.Debuffs, unit.Debuffs, (18u, 9f), (1200u, 18f));
    }

    private static void AddEffects(FrameEffects wanted, List<PlateEffect> list, params (uint Id, float Left)[] effects)
    {
        if (!wanted.Show) return;
        foreach (var (id, left) in effects)
            if (Plugin.DataManager.GetExcelSheet<Lumina.Excel.Sheets.Status>().TryGetRow(id, out var row) && row.Icon != 0) list.Add(new PlateEffect(row.Icon, left, true, list.Count == 0 ? 3 : 0));
    }

    // Buffs et débuffs placés à part : chaque rangée se déplace à la souris. Leur place reste comptée depuis le cadre.
    private void DragEffects(string id, UnitFrameConfig config, FrameUnit unit, Vector2 at, Vector2 size)
    {
        One("buffs", config.Buffs, unit.Buffs);
        One("debuffs", config.Debuffs, unit.Debuffs);

        void One(string kind, FrameEffects wanted, List<PlateEffect> list)
        {
            if (!wanted.Show || !wanted.Apart || list.Count == 0) return;
            var scale = ImGuiHelpers.GlobalScale;
            var row = EffectRow(wanted, list.Count, scale);
            var start = at + Spot(wanted.Place, wanted.Align, Vector2.Zero, size, row, 3 * scale);
            var now = start + new Vector2(wanted.X, wanted.Y) * scale;
            var key = id + kind;
            var drag = effectDrags.GetValueOrDefault(key);
            DragModule("effets" + key, ImGui.GetMainViewport().Pos + now, row, now, ref drag, p => (wanted.X, wanted.Y) = ((int)MathF.Round((p.X - start.X) / scale), (int)MathF.Round((p.Y - start.Y) / scale)));
            effectDrags[key] = drag;
        }
    }

    // Rangées au-dessus du cadre et de tout ce qui en dépasse : la plus utile d'abord (débuffs d'un ennemi, buffs d'un joueur).
    private void DrawFrameEffects(UnitFrameConfig config, FrameUnit unit, Vector2 min, Vector2 size, float mana, float scale)
    {
        var top = 0f;
        void Text(bool shown, CdText style) { if (shown) top = MathF.Min(top, (size.Y - mana - style.Points) / 2 + style.Y); }
        Text(config.ShowName, config.Name);
        Text(config.ShowHealth, config.Health);
        foreach (var text in config.Texts ?? new List<FrameText>())
        {
            Text(text.Show && text.Place == FramePlace.Inside, text.Style);
            if (text.Show && text.Place is (FramePlace.InsideTop or FramePlace.LeftTop or FramePlace.RightTop)) top = MathF.Min(top, text.Style.Y);
            if (text.Show && text.Place == FramePlace.Above) top = MathF.Min(top, -text.Style.Points - 3 * scale + text.Style.Y);
        }
        if (config.ShowJob && unit.Job != 0 && !unit.Hostile) top = MathF.Min(top, Spot(config.JobPlace, config.JobAlign, Vector2.Zero, size, new Vector2(config.JobSize * scale), 3 * scale).Y + config.JobY * scale);
        if (unit.Leader && config is PartyFrameConfig { ShowLeader: true } party) top = MathF.Min(top, Spot(party.LeaderPlace, party.LeaderAlign, Vector2.Zero, size, new Vector2(party.LeaderSize * scale), 3 * scale).Y + party.LeaderY * scale);
        if (unit.Scene && config is PartyFrameConfig { ShowScene: true } team) top = MathF.Min(top, Spot(team.ScenePlace, team.SceneAlign, Vector2.Zero, size, new Vector2(team.SceneSize * scale), 3 * scale).Y + team.SceneY * scale);

        if (unit.Hostile) { Row(config.Debuffs, unit.Debuffs); Row(config.Buffs, unit.Buffs); }
        else { Row(config.Buffs, unit.Buffs); Row(config.Debuffs, unit.Debuffs); }

        void Row(FrameEffects wanted, List<PlateEffect> list)
        {
            if (!wanted.Show || list.Count == 0) return;
            if (wanted.Apart) { DrawEffects(wanted, list, min, size, scale, 1); return; }
            top -= EffectRow(wanted, list.Count, scale).Y + 3 * scale;
            DrawEffects(wanted, list, min, size, scale, 1, new Vector2(0, top));
        }
    }

    private bool FrameWanted(UnitFrameConfig config) => !Config.Locked || !Hushed(config.CombatOnly, config.CalmOnly);

    // Le jeu connaît la personne survolée : les macros <mo> et les plugins comme Redirect marchent sur les cadres et les nameplates.
    // « weak » (nameplates) : ne remplace pas ce que l'interface du jeu a déjà sous la souris.
    private unsafe void MouseOver(nint now, bool weak = false)
    {
        SetCastOver(weak ? nint.Zero : now);
        if (now == nint.Zero && frameHover == nint.Zero) return;
        var ui = UIModule.Instance();
        var pronouns = ui == null ? null : ui->GetPronounModule();
        if (pronouns == null) return;
        var known = (nint)pronouns->UiMouseOverTarget;
        if (weak && known != nint.Zero && known != frameHover) now = nint.Zero;
        if (now != nint.Zero) pronouns->UiMouseOverTarget = (GameObjectStruct*)now;
        // Seulement si c'est encore le nôtre : le jeu a pu en mettre un autre.
        else if ((nint)pronouns->UiMouseOverTarget == frameHover) pronouns->UiMouseOverTarget = null;
        frameHover = now;
    }

    private void DrawFrameList(string id, UnitFrameConfig config, List<FrameUnit> units, List<(Vector2 Pos, Vector2 Size)> spots, List<(Vector2 Min, Vector2 Max)> covers, ref nint hovered)
    {
        var viewport = ImGui.GetMainViewport();
        bool Covered(int i)
        {
            var min = viewport.Pos + spots[i].Pos;
            var max = min + spots[i].Size;
            return covers.Any(c => min.X < c.Max.X && max.X > c.Min.X && min.Y < c.Max.Y && max.Y > c.Min.Y);
        }

        ImGuiHelpers.ForceNextWindowMainViewport();
        ImGui.SetNextWindowPos(viewport.Pos, ImGuiCond.Always);
        ImGui.SetNextWindowSize(viewport.Size, ImGuiCond.Always);
        ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, Vector2.Zero);
        var open = ImGui.Begin("##joliecadre" + id, ImGuiWindowFlags.NoDecoration | ImGuiWindowFlags.NoBackground | ImGuiWindowFlags.NoInputs | ImGuiWindowFlags.NoSavedSettings | ImGuiWindowFlags.NoFocusOnAppearing | ImGuiWindowFlags.NoNav | ImGuiWindowFlags.NoBringToFrontOnFocus);
        if (open && config is AllianceFrameConfig { ShowTitle: true } team && units.Count > 0)
        {
            var low = new Vector2(spots.Min(s => s.Pos.X), spots.Min(s => s.Pos.Y));
            var tall = team.Title.Points * 1.3f + 4;
            PlateText(team.Title, team.TitleTag.Replace("[lettre]", team.Letter), viewport.Pos + low - new Vector2(0, tall), new Vector2(spots.Max(s => s.Pos.X + s.Size.X) - low.X, tall), 0, team.TitleAlign, 1, team.Title.Color);
        }

        if (open)
            for (var i = 0; i < units.Count; i++)
            {
                if (Covered(i)) continue;
                ImGui.PushStyleVar(ImGuiStyleVar.Alpha, Math.Clamp(config.Alpha, 10, 100) / 100f * (units[i].Far && !Gone(config, units[i]) ? Math.Clamp(config.RangeAlpha, 10, 100) / 100f : 1));
                if (Shared.HoverBorder && overFrame == id + i) (units[i].BorderColor, units[i].BorderWidth) = (Shared.HoverBorderColor, Shared.HoverBorderWidth);
                DrawFrame(config, units[i], viewport.Pos + spots[i].Pos, spots[i].Size);
                ImGui.PopStyleVar();
            }

        ImGui.End();
        ImGui.PopStyleVar();
        if (!Config.Locked) return;
        for (var i = 0; i < units.Count; i++)
        {
            if (Covered(i) || !ClickFrame(id + i, units[i], viewport.Pos + spots[i].Pos, spots[i].Size)) continue;
            overFrameNow = id + i;
            if (units[i].Object is { } under) hovered = under.Address;
        }
    }

    // Clic gauche : cibler. Clic droit : menu du jeu. Vrai quand la souris est dessus.
    private unsafe bool ClickFrame(string id, FrameUnit unit, Vector2 at, Vector2 size)
    {
        ImGuiHelpers.ForceNextWindowMainViewport();
        ImGui.SetNextWindowPos(at, ImGuiCond.Always);
        ImGui.SetNextWindowSize(size, ImGuiCond.Always);
        ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, Vector2.Zero);
        ImGui.PushStyleVar(ImGuiStyleVar.WindowMinSize, Vector2.One);
        var over = false;
        if (ImGui.Begin("##joliecadreclic" + id, ImGuiWindowFlags.NoDecoration | ImGuiWindowFlags.NoBackground | ImGuiWindowFlags.NoMove | ImGuiWindowFlags.NoSavedSettings | ImGuiWindowFlags.NoFocusOnAppearing | ImGuiWindowFlags.NoNav | ImGuiWindowFlags.NoBringToFrontOnFocus))
        {
            ImGui.InvisibleButton("##clic", size, ImGuiButtonFlags.MouseButtonLeft | ImGuiButtonFlags.MouseButtonRight);
            over = ImGui.IsItemHovered();
            if (over && ImGui.IsMouseReleased(ImGuiMouseButton.Left) && ImGui.IsItemDeactivated() && unit.Object is { } who) Plugin.Targets.Target = who;
            if (over && ImGui.IsMouseReleased(ImGuiMouseButton.Right) && ImGui.IsItemDeactivated())
            {
                var hud = AgentHUD.Instance();
                if (hud != null && unit.Object is { } there) hud->OpenContextMenuFromTarget((GameObjectStruct*)there.Address);
                else if (hud != null && unit.Index >= 0 && Plugin.GameGui.GetAddonByName("_PartyList") is { IsNull: false } list)
                    hud->OpenContextMenuFromPartyAddon(((FFXIVClientStructs.FFXIV.Component.GUI.AtkUnitBase*)list.Address)->Id, unit.Index);
            }
        }

        ImGui.End();
        ImGui.PopStyleVar(2);
        return over;
    }

    // Joueurs visés par un ennemi en combat.
    private static HashSet<ulong> Chased()
    {
        var chased = new HashSet<ulong>();
        foreach (var thing in Plugin.Objects)
            if (thing is IBattleNpc { BattleNpcKind: BattleNpcSubKind.Combatant, IsDead: false } npc && npc.StatusFlags.HasFlag(StatusFlags.InCombat)) chased.Add(npc.TargetObjectId);
        return chased;
    }

    // Une des deux autres équipes, dans l'ordre des listes du jeu.
    private unsafe List<FrameUnit> ReadAlliance(AllianceFrameConfig config, IBattleChara player, int slot)
    {
        config.Letter = ((char)('B' + slot)).ToString();
        if (!Config.Locked)
            return PartyOrder(config, CooldownBook.PreviewJobs.Select((job, i) => (Job: job, Index: i)), m => m.Job, _ => false).Select(m => SampleUnit(config, player, m.Index, m.Job, false)).ToList();
        var units = new List<FrameUnit>();
        var group = GroupManager.Instance()->GetGroup(false);
        if (group == null || !group->IsAlliance) return units;
        var letter = group->GetAllianceGroupIndexBySlot(slot);
        if (letter < 6) config.Letter = ((char)('A' + letter)).ToString();
        // Équipes de quatre (certaines zones) ou de huit, à la suite dans la même liste.
        var size = group->IsSmallGroupAlliance ? 4 : 8;
        var members = new List<(int Index, uint Job)>();
        for (var i = slot * size; i < (slot + 1) * size; i++)
            if (group->AllianceMembers[i] is { EntityId: not (0 or 0xE0000000), ClassJob: > 0 } known) members.Add((i, known.ClassJob));
        if (members.Count == 0) return units;
        var chased = Chased();
        foreach (var (index, job) in PartyOrder(config, members, m => m.Job, _ => false))
        {
            ref var known = ref group->AllianceMembers[index];
            if (Plugin.Objects.SearchByEntityId(known.EntityId) is { } there && there.Address != nint.Zero) { units.Add(ReadUnit(config, there, player, chased)); continue; }
            var far = new FrameUnit { Index = -1, Name = known.NameString, Job = job, Level = known.Level, Far = true, Player = true };
            ReadFar(config, far, ref known);
            units.Add(far);
        }

        return units;
    }

    // Trop loin pour être visible : seulement ce que donne la liste du jeu.
    private void ReadFar(UnitFrameConfig config, FrameUnit far, ref PartyMember known)
    {
        (far.Hp, far.MaxHp, far.Mp, far.MaxMp) = (known.CurrentHP, known.MaxHP, known.CurrentMP, known.MaxMP);
        // Même carte que moi : seulement trop loin. Sinon, il est ailleurs.
        far.Away = known.TerritoryType != Plugin.ClientState.TerritoryType || far.MaxHp <= 0;
        far.Dead = !far.Away && far.Hp <= 0;
        if (far.Dead) foreach (ref readonly var status in known.StatusManager.Status) far.Raised |= Raising(status.StatusId);
        ColorFar(config, far);
    }

    private void ColorFar(UnitFrameConfig config, FrameUnit far) => ColorFrame(config, far, rule => rule.Type switch
    {
        PlateRuleType.OutOfRange => true,
        PlateRuleType.Dead => far.Dead,
        PlateRuleType.HealthBelow => far.MaxHp > 0 && far.Hp / far.MaxHp * 100 <= rule.Value,
        PlateRuleType.NameContains => rule.Text.Trim().Length > 0 && GameData.Found(far.Name, rule.Text),
        _ => false,
    });

    // Cadres du groupe à l'écran, avec leur joueur. Exemple : le faux groupe des réglages.
    private readonly List<(CooldownBook.Member Member, Vector2 Pos, Vector2 Size)> partyPlaces = new();
    private bool partySample;

    private unsafe List<FrameUnit> ReadParty(PartyFrameConfig config, IBattleChara player)
    {
        var members = cooldownBook.Members();
        // L'aperçu du cooldown tracker a besoin de cadres : un faux groupe quand je suis seul.
        var tracker = Config.Cooldowns is { Enabled: true, Anchored: true, Preview: true } && plugin.Settings.IsOpen;
        partySample = !Config.Locked || (tracker && members.Count <= 1 && !config.ShowSolo);
        if (partySample)
        {
            var sample = cooldownBook.PreviewMembers(tracker ? plugin.Settings.CooldownJob : CooldownBook.PreviewJobs[0], !Config.Locked ? !config.PreviewFour : Config.Cooldowns.PreviewFull);
            var alone = config.WithoutMe(sample.Count);
            return PartyOrder(config, sample.Where(m => !alone || !m.Self), m => m.Job, m => m.Self)
                .Select(m =>
                {
                    var unit = SampleUnit(config, player, (int)m.Id - 1, m.Job, false);
                    unit.Member = m;
                    return unit;
                }).ToList();
        }

        if (members.Count <= 1 && !config.ShowSolo) return new List<FrameUnit>();

        var chased = Chased();
        var others = config.WithoutMe(members.Count);

        var units = new List<FrameUnit>();
        var group = GroupManager.Instance()->GetGroup(false);
        // Le numéro reste celui de la liste du jeu : son menu s'en sert.
        foreach (var (member, i) in PartyOrder(config, members.Select((m, i) => (Member: m, Index: i)).Where(m => !others || !m.Member.Self), m => m.Member.Job, m => m.Member.Self))
        {
            var there = member.Self ? player : Plugin.Objects.SearchByEntityId(member.Id);
            if (there != null && there.Address != nint.Zero)
            {
                var unit = ReadUnit(config, there, player, chased);
                (unit.Index, unit.Leader, unit.Member) = (i, member.Leader, member);
                units.Add(unit);
                continue;
            }

            // Trop loin pour être visible : seulement ce que donne la liste d'équipe.
            var far = new FrameUnit { Index = i, Name = member.Name, Job = member.Job, Level = member.Level, Far = true, Player = true, Away = true, Leader = member.Leader, Member = member };
            for (var k = 0; group != null && k < group->MemberCount; k++)
            {
                ref var known = ref group->PartyMembers[k];
                if (member.Content != 0 ? known.ContentId != member.Content : known.EntityId != member.Id) continue;
                ReadFar(config, far, ref known);
            }

            ColorFar(config, far);
            units.Add(far);
        }

        return units;
    }

    private unsafe FrameUnit ReadUnit(UnitFrameConfig config, IGameObject thing, IBattleChara player, HashSet<ulong>? chased)
    {
        var id = thing.GameObjectId;
        var unit = new FrameUnit { Object = thing, Index = -1, Name = thing.Name.TextValue, IsTarget = id == Plugin.Targets.Target?.GameObjectId, Player = thing.ObjectKind == ObjectKind.Pc };
        var away = MathF.Max(0, new Vector2(player.Position.X - thing.Position.X, player.Position.Z - thing.Position.Z).Length() - player.HitboxRadius - thing.HitboxRadius);
        unit.Far = id != player.GameObjectId && away > config.Range;
        if (id != player.GameObjectId) unit.Distance = away;
        if (thing is not IBattleChara chara)
        {
            ColorFrame(config, unit, rule => rule.Type switch
            {
                PlateRuleType.IsTarget => unit.IsTarget,
                PlateRuleType.OutOfRange => unit.Far,
                PlateRuleType.NameContains => rule.Text.Trim().Length > 0 && GameData.Found(unit.Name, rule.Text),
                _ => false,
            });
            return unit;
        }

        (unit.Job, unit.Level, unit.Hp, unit.MaxHp, unit.Mp, unit.MaxMp) = (chara.ClassJob.RowId, chara.Level, chara.CurrentHp, chara.MaxHp, chara.CurrentMp, chara.MaxMp);
        unit.Shield = chara.ShieldPercentage / 100f;
        if (Shared.ShowHeals) (unit.MyHeal, unit.OtherHeal) = comingHeals.GetValueOrDefault(thing.EntityId);
        unit.Dead = chara.IsDead || (unit.MaxHp > 0 && unit.Hp <= 0);
        unit.Scene = unit.Player && chara.OnlineStatus.RowId == WatchingScene;
        // Attaquable (action 7 : attaque automatique).
        unit.Hostile = config is EnemyListConfig || !unit.Player && ActionManager.CanUseActionOnTarget(7, (GameObjectStruct*)thing.Address);
        if (chara.IsCasting && chara.TotalCastTime > 0)
        {
            var (name, icon) = CastLook(new Cast((byte)chara.CastActionType, chara.CastActionId, 0, 0, 0));
            unit.Cast = (name.Length > 0 ? name : "Incantation", icon, chara.CurrentCastTime, chara.TotalCastTime, chara.IsCastInterruptible);
        }

        var dispel = false;
        var sheet = Plugin.DataManager.GetExcelSheet<Lumina.Excel.Sheets.Status>();
        foreach (var status in chara.StatusList)
        {
            unit.Raised |= Raising(status.StatusId);
            if (status.StatusId is 1824 or 2027 && status.SourceId == player.EntityId) unit.Partner = true; // « Partenaire de position rapprochée », posé par moi
            if (unit.Hostile && FoeIsSafe(status.StatusId)) unit.Safe = MathF.Max(unit.Safe, MathF.Abs(status.RemainingTime) is > 0 and < 600 and var rest ? rest : Endless);
            else if (Array.IndexOf(SafeStatuses, status.StatusId) >= 0) unit.Safe = MathF.Max(unit.Safe, MathF.Abs(status.RemainingTime));
            if (status.StatusId == 0 || !sheet.TryGetRow(status.StatusId, out var row) || row.Icon == 0) continue;
            var harmful = row.StatusCategory == 2;
            if (harmful && row.CanDispel) dispel = true;
            var wanted = harmful ? config.Debuffs : config.Buffs;
            if (!wanted.Show || AuraTaken(config, status.StatusId, harmful)) continue;
            var mine = FromMe(status.SourceId, player);
            var left = MathF.Abs(status.RemainingTime);
            if ((wanted.OnlyMine && !mine) || (wanted.OnlyDispel && !row.CanDispel)) continue;
            if (wanted.HidePermanent && (left is <= 0 or > 600 || row.IsPermanent || row.IsFcBuff)) continue;
            var stacks = row.MaxStacks > 1 ? Math.Clamp((int)status.Param, 1, row.MaxStacks) - 1 : 0;
            (harmful ? unit.Debuffs : unit.Buffs).Add(new PlateEffect(row.Icon + (uint)stacks, left, mine, row.MaxStacks > 1 ? stacks + 1 : 0, row.MaxStacks));
        }

        unit.Buffs = Sort(unit.Buffs, config.Buffs.Max);
        unit.Debuffs = Sort(unit.Debuffs, config.Debuffs.Max);
        ColorFrame(config, unit, rule => rule.Type switch
        {
            PlateRuleType.Aggro => chased != null ? chased.Contains(id) : unit.Hostile && chara.TargetObjectId == player.GameObjectId,
            PlateRuleType.MyEffect => FrameEffectLeft(chara, player, rule.Id, true, unit.Hostile) != null,
            PlateRuleType.MyEffectMissing => FrameEffectLeft(chara, player, rule.Id, true, unit.Hostile) == null,
            PlateRuleType.MyEffectEnding => FrameEffectLeft(chara, player, rule.Id, true, unit.Hostile) is { } left && left > 0 && left <= rule.Value,
            PlateRuleType.AnyEffect => FrameEffectLeft(chara, player, rule.Id, false, unit.Hostile) != null,
            PlateRuleType.HealthBelow => unit.MaxHp > 0 && unit.Hp / unit.MaxHp * 100 <= rule.Value,
            PlateRuleType.Casting => unit.Cast != null,
            PlateRuleType.Interruptible => unit.Cast is { Interruptible: true },
            PlateRuleType.CastOnMe => unit.Cast != null && chara.CastTargetObjectId == player.GameObjectId,
            PlateRuleType.IsTarget => unit.IsTarget,
            PlateRuleType.IsFocus => id == Plugin.Targets.FocusTarget?.GameObjectId,
            PlateRuleType.OutOfRange => unit.Far,
            PlateRuleType.NameContains => rule.Text.Trim().Length > 0 && GameData.Found(unit.Name, rule.Text),
            PlateRuleType.Dispellable => dispel,
            PlateRuleType.Dead => unit.Dead,
            _ => false,
        });
        if (dispel) MarkPurge(unit, player);
        return unit;

        // Les miens d'abord, puis ceux qui finissent le plus tôt ; sans durée, à la fin.
        static List<PlateEffect> Sort(List<PlateEffect> list, int most) =>
            list.OrderByDescending(e => e.Mine).ThenBy(e => e.Left <= 0).ThenBy(e => e.Left).Take(Math.Clamp(most, 1, 30)).ToList();
    }

    // Temps restant de l'effet cherché, ou nul s'il est absent (id 0 : n'importe quel débuff d'un ennemi, n'importe quel buff d'un allié).
    private static float? FrameEffectLeft(IBattleChara who, IBattleChara player, uint id, bool mine, bool hostile)
    {
        var name = id != 0 ? StatusName(id) : string.Empty;
        float? best = null;
        foreach (var status in who.StatusList)
        {
            if (status.StatusId == 0 || (mine && !FromMe(status.SourceId, player))) continue;
            var left = MathF.Abs(status.RemainingTime);
            if (id == 0 ? Harmful(status.StatusId) != hostile || left <= 0 : status.StatusId != id && (name.Length == 0 || StatusName(status.StatusId) != name)) continue;
            if (best == null || left < best) best = left;
        }

        return best;
    }

    internal static byte RoleOf(uint job) => job != 0 && Plugin.DataManager.GetExcelSheet<Lumina.Excel.Sheets.ClassJob>().TryGetRow(job, out var row) ? row.Role : (byte)0;

    private void ColorFrame(UnitFrameConfig config, FrameUnit unit, Func<PlateRule, bool> holds)
    {
        var role = unit.Hostile ? (byte)0 : RoleOf(unit.Job);
        unit.Color = config.ColorMode == FrameColor.Dark ? config.DarkColor : unit.Hostile ? config.Color : role == 0 && !unit.Player ? config.FriendColor : config.ColorMode switch
        {
            FrameColor.Job => JobTints.Of(unit.Job) ?? config.FriendColor,
            FrameColor.Role => role switch { 1 => config.TankColor, 4 => config.HealerColor, 2 or 3 => config.DpsColor, _ => config.FriendColor },
            _ => config.FriendColor,
        };
        unit.NameColor = config.Name.Color;
        var marked = unit.IsTarget && config.TargetBorder && config != Config.PlayerFrame;
        unit.BorderColor = marked ? config.TargetBorderColor : config.BorderColor;
        unit.BorderWidth = marked ? config.TargetBorderWidth : config.Border ? config.BorderWidth : 0;

        var me = Plugin.Objects.LocalPlayer?.ClassJob.RowId ?? 0;
        bool bar = false, border = false, name = false;
        foreach (var rule in config.AllRules)
        {
            if (rule.Part switch { PlatePart.Health => bar, PlatePart.Border => border, _ => name }) continue;
            // Ici, le rôle ou le job est celui de la personne du cadre ; sur un ennemi, c'est le mien.
            if (!rule.Fits(unit.Hostile ? RoleOf(me) : role, unit.Hostile ? me : unit.Job) || !holds(rule)) continue;
            switch (rule.Part)
            {
                case PlatePart.Health: unit.Color = rule.Color; bar = true; break;
                case PlatePart.Border: unit.BorderColor = rule.Color; unit.BorderWidth = MathF.Max(MathF.Max(unit.BorderWidth, config.BorderWidth), 2); border = true; break;
                default: unit.NameColor = rule.Color; name = true; break;
            }
        }
    }

    // Exemple pendant les réglages : un joueur du faux groupe, ou un ennemi.
    private FrameUnit SampleUnit(UnitFrameConfig config, IBattleChara player, int index, uint job, bool enemy)
    {
        var life = enemy ? 0.54f : new[] { 0.82f, 1f, 0.46f, 0.91f, 0.67f, 1f, 0.28f, 0.75f }[index % 8];
        var unit = new FrameUnit
        {
            Index = -1, Name = enemy ? "Ennemi d'exemple" : plugin.Data.JobName(job), Job = enemy ? 0 : job, Level = player.Level, Player = !enemy, Hostile = enemy,
            MaxHp = enemy ? 8_400_000 : 210_000 - index * 9000, MaxMp = 10000, Mp = 10000 - index * 900, IsTarget = !enemy && index == 1, Shield = index == 0 && !enemy ? 0.12f : 0,
            Distance = 12, Victim = "Sa cible", CastTarget = "Cible du sort",
            Cast = enemy || config is PartyFrameConfig && index == 2 ? ("Incantation", 0, (float)(ImGui.GetTime() % 3), 3, enemy) : null,
        };
        unit.Hp = MathF.Round(unit.MaxHp * life);
        // Faux groupe : un mort, relevé une fois sur deux.
        if (!enemy && config is PartyFrameConfig { ShowDead: true } && index == 4) (unit.Hp, unit.Mp, unit.Dead, unit.Raised) = (0, 0, true, ImGui.GetTime() % 6 > 3);
        // Faux groupe : un chef, un membre en cinématique, un membre ailleurs, et à huit un membre hors de portée.
        if (!enemy && config is PartyFrameConfig { } party) (unit.Leader, unit.Scene, unit.Away, unit.Far, unit.Partner) = (index == 0, index == 1, index == 3, index == 3 || index == 5, index == 2 && player.ClassJob.RowId == 38);
        if (Shared.ShowHeals && config is PartyFrameConfig) (unit.MyHeal, unit.OtherHeal) = (index is 0 or 2 ? unit.MaxHp * 0.14f : 0, index is 2 or 3 ? unit.MaxHp * 0.08f : 0);
        AddEffects(config.Buffs, unit.Buffs, enemy ? new[] { (1202u, 12f) } : index % 3 == 0 ? new[] { (158u, 14f), (297u, 22f) } : new[] { (158u, 4f) });
        AddEffects(config.Debuffs, unit.Debuffs, enemy ? new[] { (1200u, 18f), (1201u, 4f) } : index == 2 ? new[] { (18u, 9f) } : Array.Empty<(uint, float)>());
        ColorFrame(config, unit, rule => index == 2 && rule.Type == PlateRuleType.Dispellable);
        if (index == 2 && !enemy) MarkPurge(unit, player);
        return unit;
    }

    // Icône qui grossit un peu et s'entoure d'une lueur, toutes les 1,5 s.
    private static void Pulse(ImDrawListPtr draw, ImTextureID picture, Vector2 at, float side, Vector4 color)
    {
        var beat = (1 - MathF.Cos((float)(ImGui.GetTime() % 1.5 / 1.5) * MathF.Tau)) / 2;
        var middle = at + new Vector2(side / 2);
        // Lueur : des disques de plus en plus petits, qui s'additionnent vers le milieu.
        for (var i = 0; i < 8; i++) draw.AddCircleFilled(middle, side * (0.78f - i * 0.07f), ImGui.GetColorU32(color with { W = color.W * 0.085f * beat }), 32);
        var half = new Vector2(side * (1 + 0.1f * beat) / 2);
        // Contour de la même couleur, qui suit le dessin de l'icône.
        var edge = side * 0.045f;
        var ink = ImGui.GetColorU32(color with { W = color.W * 0.7f * beat });
        for (var i = 0; i < 8; i++)
        {
            var (sin, cos) = MathF.SinCos(i * MathF.Tau / 8);
            var shift = new Vector2(cos, sin) * edge;
            draw.AddImage(picture, middle - half + shift, middle + half + shift, Vector2.Zero, Vector2.One, ink);
        }

        draw.AddImage(picture, middle - half, middle + half, Vector2.Zero, Vector2.One, ImGui.GetColorU32(Vector4.One));
    }

    // Résurrection reçue, pas encore acceptée.
    private static bool Raising(uint status) => status is 148 or 1140;

    private const uint WatchingScene = 15; // statut en ligne « Cinématique » du jeu

    private static bool Gone(UnitFrameConfig config, FrameUnit unit) => unit.Away && config is PartyFrameConfig { ShowAway: true };

    // Son nom dans les styles module par module de Jolie-UI.
    private string ModuleOf(UnitFrameConfig config) => config switch
    {
        EnemyListConfig => "inimitie",
        AllianceFrameConfig => "alliance",
        PartyFrameConfig => "groupe",
        _ => config == Config.TargetFrame ? "cible" : config == Config.TargetTargetFrame ? "ciblecible" : config == Config.FocusFrame ? "focalisation" : "joueur",
    };

    private void DrawFrame(UnitFrameConfig config, FrameUnit unit, Vector2 min, Vector2 size)
    {
        using var own = Looks.Of(ModuleOf(config));
        var gone = Gone(config, unit);
        var fallen = unit.Dead && !gone && config is PartyFrameConfig { ShowDead: true };
        var draw = ImGui.GetWindowDrawList();
        var scale = ImGuiHelpers.GlobalScale;
        var max = min + size;
        var pad = 6 * scale;

        // Mana en bas du cadre, prise sur la hauteur de la vie.
        var hasMana = config.ShowMana && !gone && !(fallen && !config.ManaApart) && unit.MaxMp > 0 && !unit.Hostile && (!config.ManaHealers || RoleOf(unit.Job) == 4);
        var mana = hasMana && !config.ManaApart ? MathF.Min(size.Y / 2, MathF.Round(config.ManaHeight * scale)) : 0;
        var low = new Vector2(max.X, max.Y - mana);
        var life = unit.MaxHp > 0 ? Math.Clamp(unit.Hp / unit.MaxHp, 0, 1) : unit.Object is IBattleChara || unit.Far ? 0 : 1;
        var magic = unit.MaxMp > 0 ? Math.Clamp(unit.Mp / unit.MaxMp, 0, 1) : 0;
        if (Shared.Smooth && !gone)
        {
            var who = unit.Object?.GameObjectId is { } id and not 0 ? id : (ulong)(uint)unit.Name.GetHashCode();
            life = Glide(config, who, 0, life);
            if (hasMana) magic = Glide(config, who, 1, magic);
        }

        // Une disposition à essayer : vie et mana ont leur propre place, sur un fond d'encre ou sans fond.
        var trial = gone || fallen ? Trial.None : TrialOf(config);
        var apart = hasMana && config.ManaApart && trial != Trial.Boss; // mana détachée : elle garde la place et la taille des réglages
        if (trial != Trial.None)
        {
            var bars = TrialBars(trial, min, size, hasMana && !apart, scale, config.ManaHeight);
            TrialBack(trial, min, size, unit.Color, scale);
            Looks.Ground(draw, bars.Min, bars.Max, ImGui.GetColorU32(config.Back));
            PlateFill(config.Texture, bars.Min, bars.Max, life, unit.Color);
            life = DrawHeals(Shared, unit, bars.Min, bars.Max, life, bars.Max);
            if (!unit.Dead) DrawShield(Shared.Shield, Shared.ShieldColor, unit.Shield, life, bars.Min, bars.Max, scale, bars.Max);
            if (hasMana && !apart)
            {
                if (trial == Trial.Me) Ladder(bars.ManaMin, bars.ManaMax, magic, config.ManaColor);
                else
                {
                    draw.AddRectFilled(bars.ManaMin, bars.ManaMax, ImGui.GetColorU32(config.Back));
                    PlateFill(config.Texture, bars.ManaMin, bars.ManaMax, magic, config.ManaColor);
                }
            }

            if (trial == Trial.Boss) Filigree(bars.Min, bars.Max, scale);
            if (unit.Far && config.RangeDark > 0) draw.AddRectFilled(min, max, ImGui.GetColorU32(new Vector4(0, 0, 0, Math.Clamp(config.RangeDark, 0, 100) / 100f)));
            var signal = config.ShowSafe && unit.Safe > 0 && config.SafeBorder ? config.Safe.Color : unit.BorderWidth > 0 && unit.BorderColor != config.BorderColor ? unit.BorderColor : (Vector4?)null;
            Looks.Frame(draw, bars.Min, bars.Max, signal, Looks.Fine);
            mana = 0;
            low = max;
        }
        else Looks.Ground(draw, min, max, ImGui.GetColorU32(gone ? ((PartyFrameConfig)config).AwayColor : fallen ? ((PartyFrameConfig)config).DeadColor : config.Back));
        var usual = trial == Trial.None;
        if (!gone && usual) PlateFill(config.Texture, min, low, life, unit.Color, (min, max));
        if (!gone && usual) life = DrawHeals(Shared, unit, min, low, life, max);
        if (!unit.Dead && !gone && usual) DrawShield(Shared.Shield, Shared.ShieldColor, unit.Shield, life, min, low, scale, max);

        if (mana > 0) PlateFill(config.Texture, new Vector2(min.X, low.Y), max, magic, config.ManaColor, (min, max));
        if (unit.Far && !gone && usual && config.RangeDark > 0) Looks.Fill(draw, min, max, min, max, ImGui.GetColorU32(new Vector4(0, 0, 0, Math.Clamp(config.RangeDark, 0, 100) / 100f)));
        var scene = unit.Scene && !gone && !fallen && config is PartyFrameConfig { ShowScene: true } ? (PartyFrameConfig)config : null;
        if (scene is { SceneDark: > 0 }) Looks.Fill(draw, min, max, min, max, ImGui.GetColorU32(new Vector4(0, 0, 0, Math.Clamp(scene.SceneDark, 0, 100) / 100f)));
        if (mana > 0 && config.ManaBorder && Looks.Frames == 0) PlateBorder(new Vector2(min.X, low.Y), max, config.ManaBorderWidth * scale, config.ManaBorderColor);
        var safe = config.ShowSafe && unit.Safe > 0 && !fallen && !gone;
        if (!usual) { }
        else if (safe && config.SafeBorder) FrameEdge(true, min, max, MathF.Max(2, unit.BorderWidth) * scale, config.Safe.Color, true);
        else FrameEdge(true, min, max, unit.BorderWidth * scale, unit.BorderColor, unit.BorderWidth > 0 && unit.BorderColor != config.BorderColor);
        var (manaAt, manaSize) = (new Vector2(min.X, low.Y), new Vector2(size.X, mana));
        if (apart)
        {
            manaSize = new Vector2(MathF.Round(config.ManaWidth * scale), MathF.Max(2, MathF.Round(config.ManaHeight * scale)));
            manaAt = new Vector2(min.X + Snap((size.X - manaSize.X) / 2 + config.ManaX * scale), max.Y + Snap(config.ManaY * scale));
            if (trial == Trial.Me)
            {
                var rim = new Vector2(MathF.Max(1, MathF.Round(1.5f * scale)));
                draw.AddRectFilled(manaAt - rim, manaAt + manaSize + rim, ImGui.GetColorU32(new Vector4(0.02f, 0.018f, 0.018f, 1)));
                Ladder(manaAt, manaAt + manaSize, magic, config.ManaColor);
            }
            else
            {
                Looks.Ground(draw, manaAt, manaAt + manaSize, ImGui.GetColorU32(config.Back));
                PlateFill(config.Texture, manaAt, manaAt + manaSize, magic, config.ManaColor);
            }

            if (unit.Far && config.RangeDark > 0) Looks.Fill(draw, manaAt, manaAt + manaSize, manaAt, manaAt + manaSize, ImGui.GetColorU32(new Vector4(0, 0, 0, Math.Clamp(config.RangeDark, 0, 100) / 100f)));
            if (trial != Trial.Me) FrameEdge(config.ManaBorder, manaAt, manaAt + manaSize, config.ManaBorderWidth * scale, config.ManaBorderColor);
        }

        float left = pad, right = pad;
        if (config.ShowJob && unit.Job != 0 && !unit.Hostile)
        {
            var side = MathF.Round(config.JobSize * scale);
            var at = Spot(config.JobPlace, config.JobAlign, min, size, new Vector2(side), 3 * scale) + new Vector2(config.JobX, config.JobY) * scale;
            var line = trial == Trial.Me && Within(config.JobPlace);
            if (line) (at, side) = TrialIcon(config, min, size, hasMana && !apart, scale);
            var picture = Jobs.Picture(unit.Job, config.JobBare);
            if (unit.Partner && !gone && config is PartyFrameConfig { PartnerPulse: true } dance) Pulse(draw, picture, at, side, dance.PartnerColor);
            else draw.AddImage(picture, at, at + new Vector2(side), Vector2.Zero, Vector2.One, ImGui.GetColorU32(Vector4.One));
            // Icône dans le cadre : les textes commencent après elle.
            if (line) left = at.X - min.X + side + 5 * scale;
            else if (config.JobPlace == FramePlace.Inside && config.JobAlign == Align.Start) left += side + config.JobX * scale;
            if (!line && config.JobPlace == FramePlace.Inside && config.JobAlign == Align.End) right += side - config.JobX * scale;
        }

        if (unit.Leader && config is PartyFrameConfig { ShowLeader: true } leads)
        {
            var side = MathF.Round(leads.LeaderSize * scale);
            var at = Spot(leads.LeaderPlace, leads.LeaderAlign, min, size, new Vector2(side), 3 * scale) + new Vector2(leads.LeaderX, leads.LeaderY) * scale;
            if (trial == Trial.Me && Within(leads.LeaderPlace)) at.Y = MathF.Min(at.Y, min.Y - side * 0.85f); // au-dessus de la ligne
            draw.AddImage(Plugin.Textures.GetFromGameIcon(new GameIconLookup(61521)).GetWrapOrEmpty().Handle, at, at + new Vector2(side), Vector2.Zero, Vector2.One, ImGui.GetColorU32(Vector4.One));
        }

        if (!usual && hasMana && manaSize.Y < 1)
        {
            var bars = TrialBars(trial, min, size, true, scale, config.ManaHeight);
            (manaAt, manaSize) = (bars.ManaMin, bars.ManaMax - bars.ManaMin);
        }

        // Équipe : les textes commencent après la tache d'encre, au-dessus de la barre.
        var bottom = mana;
        if (trial == Trial.Team)
        {
            left = MathF.Max(left, Blot(size) * 1.3f);
            bottom = max.Y - TrialBars(trial, min, size, hasMana && !apart, scale, config.ManaHeight).Min.Y;
        }

        var box = new Vector2(size.X - left - right, size.Y - bottom);
        var origin = new Vector2(min.X + left, min.Y);
        var room = box.X;
        var source = gone ? Source(unit) with { Hp = 0, MaxHp = 0, Mp = 0, MaxMp = 0, Shield = 0, Dead = false } : Source(unit);
        if (hasMana && config.ShowManaText && (trial != Trial.Me || apart)) PlateText(config.ManaText, Fill(config.ManaTag ?? "[mana]", source), manaAt, manaSize, 4 * scale, config.ManaAlign, 1, config.ManaText.Color);
        // Vie écrite au milieu : elle laisse la place le temps de l'invulnérabilité.
        var hidden = safe && config.HealthAlign == config.SafeAlign && MathF.Abs(config.Health.Y - config.Safe.Y) < config.Health.Points;
        // Ennemi : nom et vie sur la même ligne gardent chacun leur côté du mot.
        var beside = safe && unit.Hostile && config.SafeAlign == Align.Center ? (box.X - SafeWide(config, unit.Safe, size.X, scale)) / 2 - pad * 2 : float.MaxValue;
        if (config.NameAlign != Align.Center && MathF.Abs(config.Name.Y - config.Safe.Y) < config.Name.Points) room = MathF.Min(room, beside);
        if (beside < float.MaxValue && MathF.Abs(config.Health.Y - config.Safe.Y) < config.Health.Points && TextWidth(config.Health, Fill(config.HealthShown, source), 1) > beside) hidden = true;
        var placed = false;
        if (trial is Trial.Boss or Trial.Me)
        {
            var bars = TrialBars(trial, min, size, hasMana && !apart, scale, config.ManaHeight);
            var level = trial == Trial.Me && config.Texts?.Find(IsLevel) is { } rank ? Fill(rank.Tag, source) : string.Empty;
            placed = TrialTexts(trial, config, unit, Fill(config.NameShown, source), Fill(config.HealthShown, source), level, left, min, size, bars.Min, bars.Max, hidden, scale);
        }

        if (!placed && config.ShowHealth && !fallen && !hidden && Fill(config.HealthShown, source) is { Length: > 0 } text)
        {
            var wide = PlateText(config.Health, text, origin, box, 0, config.HealthAlign, 1, config.Health.Color).Width;
            // Sur la même ligne : le nom s'arrête avant la vie.
            if (config.HealthAlign != config.NameAlign && MathF.Abs(config.Health.Y - config.Name.Y) < config.Health.Points) room -= wide + pad;
        }

        if (!placed && config.ShowName) PlateText(config.Name, Fill(config.NameShown, source), origin, box, 0, config.NameAlign, 1, unit.NameColor, room);
        DrawExtraTexts(trial == Trial.Me ? config.Texts?.FindAll(t => !IsLevel(t)) : config.Texts, source, min, size, origin, box, 0, scale, 1);

        if (gone) return;
        if (scene != null)
        {
            var side = MathF.Round(scene.SceneSize * scale);
            var at = Spot(scene.ScenePlace, scene.SceneAlign, min, size, new Vector2(side), 3 * scale) + new Vector2(scene.SceneX, scene.SceneY) * scale;
            draw.AddImage(Plugin.Textures.GetFromGameIcon(new GameIconLookup(61508)).GetWrapOrEmpty().Handle, at, at + new Vector2(side), Vector2.Zero, Vector2.One, ImGui.GetColorU32(Vector4.One));
        }

        if (safe) DrawSafe(config, unit.Safe, min, new Vector2(size.X, size.Y - mana), scale);
        if (fallen) DrawFallen(unit.Raised, min, new Vector2(max.X, low.Y));
        DrawFrameEffects(config, unit, min, size, mana, scale);
        // Barre de la cible affichée à part : pas deux fois.
        if (config.ShowCast && unit.Cast is { } cast && !(config == Config.TargetFrame && Config.TargetCast.Enabled)) DrawFrameCast(config, cast, source, min, max, scale);
        if (config is EnemyListConfig foes) DrawEnemyMarks(foes, unit, min, size, scale);
    }

    internal static readonly Vector4 SafeGold = new(1f, 0.82f, 0.34f, 1f);
    // Invincible, Holmgang, Mort-vivant, Marcheur des limbes, Bolide, Sur le fil.
    private static readonly uint[] SafeStatuses = { 82, 409, 810, 811, 1836, 3255 };

    private const float Endless = 9999;

    // Ennemis : tous les effets du jeu qui annoncent une invulnérabilité entière. Lus en anglais, toujours présent et écrit de la même façon.
    // Pas ceux qui n'arrêtent qu'un côté, un seul coup, ou un seul type d'attaque.
    private static Task<HashSet<uint>>? foeSafe; // lus à côté : des milliers d'effets à parcourir, sans arrêter le jeu
    private static bool FoeIsSafe(uint status) => (foeSafe ??= Task.Run(ReadFoeSafe)) is { IsCompletedSuccessfully: true } read && read.Result.Contains(status);
    private static HashSet<uint> ReadFoeSafe() => Plugin.DataManager.GetExcelSheet<Lumina.Excel.Sheets.Status>(Dalamud.Game.ClientLanguage.English)
        .Where(s => s.Description.ExtractText() is var told && !told.Contains("minions") && !told.Contains("certain direction") && !told.Contains("for one strike")
            && (s.Icon == 215024 || System.Text.RegularExpressions.Regex.IsMatch(told, "(Invulnerable|Impervious) to (all|most) (damage|attacks)", System.Text.RegularExpressions.RegexOptions.IgnoreCase)))
        .Select(s => s.RowId).ToHashSet();

    internal static int SafePoints(CdText style, int height) => style.Points > 0 ? style.Points : Math.Clamp((int)MathF.Round(height * 0.6f), 10, 20);

    private void DrawSafe(UnitFrameConfig config, float left, Vector2 min, Vector2 box, float scale)
    {
        var (style, pad) = SafeStyle(config, left, box.X, scale);
        PlateText(style, left >= Endless ? SafeWord : $"{SafeWord}  {MathF.Ceiling(left):0}", min, box, pad, config.SafeAlign, 1, style.Color);
    }

    private const string SafeWord = "INVULNÉRABLE";
    private static string SafeWidest(float left) => left >= Endless ? SafeWord : SafeWord + "  00";
    private float SafeWide(UnitFrameConfig config, float left, float wide, float scale) => TextWidth(SafeStyle(config, left, wide, scale).Style, SafeWidest(left), 1);

    private (CdText Style, float Pad) SafeStyle(UnitFrameConfig config, float left, float room, float scale)
    {
        var style = config.Safe.Copy();
        (style.Points, style.X, style.Y) = (SafePoints(config.Safe, config.Height), config.Safe.X, config.Safe.Y);
        var pad = config.SafeAlign == Align.Center ? 0 : 6 * scale;
        // Cadre étroit : le texte rétrécit pour tenir, toujours de la même façon quel que soit le temps.
        var wide = TextWidth(style, SafeWidest(left), 1);
        if (wide > room - pad * 2) style.Points = Math.Max(8, (int)(style.Points * (room - pad * 2) / wide));
        return (style, pad);
    }

    // Au milieu du cadre : tête de mort, ou ange si la résurrection attend.
    private static void DrawFallen(bool raised, Vector2 min, Vector2 max)
    {
        IDalamudTextureWrap? icons = null;
        try { icons = Plugin.Textures.GetFromManifestResource(typeof(Overlay).Assembly, "JolieAuras.TexturesCartes.morts.png").GetWrapOrDefault(); }
        catch { /* sans image : le cadre gris suffit */ }
        if (icons == null) return;
        var side = MathF.Round(MathF.Min(max.X - min.X, max.Y - min.Y) * 0.8f);
        var at = new Vector2(Snap((min.X + max.X - side) / 2), Snap((min.Y + max.Y - side) / 2));
        ImGui.GetWindowDrawList().AddImage(icons.Handle, at, at + new Vector2(side), new Vector2(raised ? 0.5f : 0, 0), new Vector2(raised ? 1 : 0.5f, 1), ImGui.GetColorU32(Vector4.One));
    }

    // Bouclier sur la barre de vie. À la suite de la vie, il recule quand il n'a plus la place.
    private static void DrawShield(ShieldLook look, Vector4 color, float shield, float life, Vector2 min, Vector2 max, float scale, Vector2? corner = null)
    {
        if (!look.Show || shield <= 0) return;
        shield = MathF.Min(1, shield);
        var from = look.Place switch { ShieldPlace.FromLeft => 0, ShieldPlace.FromRight => 1 - shield, _ => MathF.Min(life, 1 - shield) };
        var wide = max.X - min.X;
        var full = max.Y - min.Y;
        var high = Math.Clamp(Snap(full * look.Height / 100f), MathF.Min(1, full), full);
        var top = min.Y + Snap(look.Side switch { Align.Start => 0, Align.Center => (full - high) / 2, _ => full - high });
        Vector2 a = new(min.X + wide * from, top), b = new(min.X + wide * (from + shield), top + high);
        var draw = ImGui.GetWindowDrawList();
        // À la suite de la vie, ce qui ne tient plus dans le cadre revient sur la vie : c'est le surbouclier.
        var cut = look.Place == ShieldPlace.AfterLife ? Math.Clamp(life, from, from + shield) : from;
        if (!look.Over)
        {
            if (cut >= from + shield) return;
            a.X = min.X + wide * cut;
        }
        else Fill(from, cut, look.OverColor ?? color);
        Fill(cut, from + shield, color);
        if (look.Border) PlateBorder(a, b, look.BorderWidth * scale, look.BorderColor);

        void Fill(float left, float right, Vector4 tint)
        {
            if (right <= left) return;
            Vector2 low = new(min.X + wide * left, top), end = new(min.X + wide * right, top + high);
            if (BarsOverlay.BarTexture(look.Texture) is { } texture) Looks.Fill(draw, low, end, min, corner ?? max, ImGui.GetColorU32(tint), texture.Handle, new Vector2(left, 0), new Vector2(right, 1));
            else Looks.Fill(draw, low, end, min, corner ?? max, ImGui.GetColorU32(tint));
        }
    }

    // Purge (niveau 10) : seulement si je suis soigneur, sur un allié vivant.
    private void MarkPurge(FrameUnit unit, IBattleChara me)
    {
        if (!Shared.Purge || unit.Hostile || unit.Dead || me.Level < 10 || RoleOf(me.ClassJob.RowId) != 4) return;
        if (Shared.PurgeOn != PurgeMark.Border) unit.Color = Shared.PurgeColor;
        if (Shared.PurgeOn != PurgeMark.Health) (unit.BorderColor, unit.BorderWidth) = (Shared.PurgeColor, Shared.PurgeWidth);
    }

    // Coin haut gauche d'un élément posé contre un cadre, ou dedans.
    private static Vector2 Spot(FramePlace place, Align align, Vector2 min, Vector2 size, Vector2 item, float gap)
    {
        var across = align switch { Align.Start => 0, Align.Center => (size.X - item.X) / 2, _ => size.X - item.X };
        var middle = min.Y + (size.Y - item.Y) / 2;
        var within = min.X + across + (align == Align.Start ? gap : align == Align.End ? -gap : 0);
        return place switch
        {
            FramePlace.Above => new Vector2(min.X + across, min.Y - gap - item.Y),
            FramePlace.Below => new Vector2(min.X + across, min.Y + size.Y + gap),
            FramePlace.Left => new Vector2(min.X - gap - item.X, middle),
            FramePlace.LeftTop => new Vector2(min.X - gap - item.X, min.Y),
            FramePlace.LeftBottom => new Vector2(min.X - gap - item.X, min.Y + size.Y - item.Y),
            FramePlace.Right => new Vector2(min.X + size.X + gap, middle),
            FramePlace.RightTop => new Vector2(min.X + size.X + gap, min.Y),
            FramePlace.RightBottom => new Vector2(min.X + size.X + gap, min.Y + size.Y - item.Y),
            FramePlace.InsideTop => new Vector2(within, min.Y + gap),
            FramePlace.InsideBottom => new Vector2(within, min.Y + size.Y - gap - item.Y),
            _ => new Vector2(within, middle),
        };
    }

    private void DrawFrameCast(UnitFrameConfig config, (string Name, uint Icon, float Now, float Total, bool Interruptible) cast, in TagSource source, Vector2 min, Vector2 max, float scale)
    {
        var draw = ImGui.GetWindowDrawList();
        var pad = 5 * scale;
        var from = new Vector2(min.X, max.Y + MathF.Round(config.CastGap * scale));
        var size = new Vector2(max.X - min.X, MathF.Max(2, MathF.Round(config.CastHeight * scale)));
        if (config.ShowCastIcon && cast.Icon != 0)
        {
            var side = new Vector2(size.Y);
            Looks.Icon(draw, Plugin.Textures.GetFromGameIcon(new GameIconLookup(cast.Icon)).GetWrapOrEmpty().Handle, from, from + side, new Vector2(0.07f), new Vector2(0.93f), ImGui.GetColorU32(Vector4.One));
            IconRim(config.Border, from, from + side, config.BorderWidth * scale, config.BorderColor);
            from.X += side.X + 3 * scale;
            size.X -= side.X + 3 * scale;
        }

        var to = from + size;
        Looks.Ground(draw, from, to, ImGui.GetColorU32(config.Back));
        PlateFill(config.Texture, from, to, Math.Clamp(cast.Now / cast.Total, 0, 1), cast.Interruptible ? config.InterruptColor : config.CastColor);
        FrameEdge(config.Border, from, to, config.BorderWidth * scale, config.BorderColor);
        CastTexts(source, config.CastTag ?? "[sort]", config.CastTimeTag ?? "[temps]", from, size, pad, 1, config.ShowCastName ? config.Cast : null, config.CastNameAlign, config.ShowCastTime ? config.CastTime : null, config.CastTimeAlign);
    }
}
