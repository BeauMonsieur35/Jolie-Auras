using System.Numerics;
using System.Runtime.Serialization;
using Dalamud.Game.ClientState.JobGauge.Types;
using Dalamud.Bindings.ImGui;
using Dalamud.Game.ClientState.Objects.Types;
using Dalamud.Interface.GameFonts;
using Dalamud.Interface.Textures;
using Dalamud.Interface.Utility;

namespace JolieAuras;

// Ce que suit une barre : une action, un buff ou un débuff (voir Kind), ou une ressource du personnage.
public enum BarSource { Action, Mana, Health, Gauge }

// Règle de couleur d'une barre : sous un pourcentage restant, ou quand un effet est présent. La première règle vraie s'applique.
public sealed class ColorRule
{
    public Guid Key { get; set; } = Guid.NewGuid();
    // 0 = inférieur ou égal à un seuil, 1 = effet présent (sur moi ou sur la cible), 2 = supérieur ou égal à un seuil.
    // Le seuil est en % de la barre, ou en valeur réelle (secondes, jauge, mana, points de vie) si UseValue.
    public int Type { get; set; }
    public int Percent { get; set; } = 30;
    public bool UseValue { get; set; }
    public float Value { get; set; } = 10;
    public uint BuffId { get; set; }
    public bool OnTarget { get; set; }
    public Vector4 Color { get; set; } = new(0.9f, 0.55f, 0.15f, 1f);
}

// Barre de suivi (Expérimental) : une barre qui se vide, comme les barres de WeakAuras.
public sealed class TrackerBar
{
    public Guid Key { get; set; } = Guid.NewGuid();
    public string Name { get; set; } = string.Empty;
    public bool Enabled { get; set; } = true;
    public uint JobId { get; set; }
    public BarSource Source { get; set; } = BarSource.Action;
    // Durée maximale d'un effet suivi, en secondes (0 = automatique : la plus longue vue). Sert de base à la barre pleine.
    public int MaxDuration { get; set; }
    public Kind Kind { get; set; } = Kind.Buff;
    public uint Id { get; set; }
    // Jauge de job suivie (voir Gauges.cs), quand la source est une jauge.
    public string GaugeId { get; set; } = string.Empty;

    // Affichage en formes (losange, rond…) au lieu d'une barre : forme (voir Shapes.Names), taille, écart, nombre.
    public bool AsShapes { get; set; }
    public int Shape { get; set; }
    // Avec « Symboles » : le dessin choisi pour chaque case. Rien : le premier.
    public List<int>? SymbolPicks { get; set; }
    public int ShapeSize { get; set; } = 28;
    public int ShapeGap { get; set; } = 6;
    public int ShapeCount { get; set; } = 1;
    // Place et textes de l'affichage qui n'est pas montré. Rien : jamais utilisé.
    public BarPlace? Hidden { get; set; }

    // Passe d'un affichage à l'autre : chacun retrouve sa place et ses textes.
    public void SwitchTo(bool shapes)
    {
        if (shapes == AsShapes) return;
        var mine = BarPlace.Of(this);
        if (Hidden != null) Hidden.Apply(this);
        else if (shapes)
        {
            // Première fois : au même centre que la barre, sans texte s'il y a plusieurs formes.
            ShapeCount = Segmented ? SegmentCount : Split ? SplitCount : 1;
            var count = BarsOverlay.CountOf(this);
            var scale = ImGuiHelpers.GlobalScale;
            var bar = new Vector2(Width, Height) * scale * Math.Max(10, Scale) / 100f;
            Position += (bar - new Vector2(count * ShapeSize + (count - 1) * ShapeGap, ShapeSize) * scale) / 2;
            Position = new Vector2(MathF.Round(Position.X), MathF.Round(Position.Y));
            Scale = 100;
            ShowName = false;
            ShowTime &= count == 1;
            (TimeAlign, TimeX, TimeY) = (0, 0, 0);
        }

        Hidden = mine;
        AsShapes = shapes;
    }

    public Vector2 Position { get; set; } = new(600, 300);
    public float Width { get; set; } = 220;
    public float Height { get; set; } = 22;
    public bool ShowIcon { get; set; }
    public bool ShowName { get; set; }
    public bool ShowTime { get; set; } = true;
    // Masquer quand il n'y a rien à suivre (effet absent, action prête). Sans effet pendant le placement des barres.
    public bool HideWhenIdle { get; set; }
    public bool CombatOnly { get; set; }
    public bool CalmOnly { get; set; } // seulement hors combat
    public int Alpha { get; set; } = 100;
    // Action à recharge : la barre s'affiche pleine, avec « Prêt », quand l'action est disponible (prête et utilisable).
    public bool ShowReady { get; set; }
    // Écrire « Prêt » dans la barre : facultatif, la couleur suffit souvent.
    public bool ReadyText { get; set; }
    public Vector4 ReadyColor { get; set; } = new(0.3f, 0.85f, 0.4f, 1f);
    // La barre se remplit au lieu de se vider.
    public bool Reverse { get; set; }
    public Vector4 Color { get; set; } = new(0.25f, 0.65f, 1f, 1f);
    // Deuxième couleur, pour les jauges à deux états (Glace ombrale sur la barre Feu astral / Glace ombrale).
    public Vector4 AltColor { get; set; } = new(0.35f, 0.7f, 1f, 1f);
    // Mage noir : repère sur la barre de mana (valeur en PM, largeur en pixels, hauteur en % de la barre, couleur).
    // Mana : pendant une incantation, la part que le sort va coûter s'affiche dans une autre couleur.
    public bool CostPreview { get; set; }
    public int PreviewOpacity { get; set; } = 35;
    // Mana : ce que Rêve lucide va encore rendre, en transparence.
    public bool LucidPreview { get; set; } = true;
    // Mage noir, Polyglottes : la charge en cours de recharge se remplit petit à petit, plus transparente.
    public bool PolyProgress { get; set; } = true;
    public int PolyProgressOpacity { get; set; } = 35;
    public bool HeartsColorOn { get; set; }
    public Vector4 HeartsColor { get; set; } = new(0.6f, 0.4f, 1f, 1f);
    // Chevalier noir : couleur à part pendant Art ténébreux, fond compris, pour rester visible sans mana.
    public bool DarkArtsColorOn { get; set; } = true;
    public Vector4 DarkArtsColor { get; set; } = new(1f, 0.25f, 0.55f, 1f);
    // Le fond pendant Art ténébreux, à part (vides : comme la barre, en plus transparent).
    public bool? DarkArtsBackOn { get; set; }
    public Vector4? DarkArtsBackColor { get; set; }
    public bool DarkArtsBack() => DarkArtsBackOn ?? DarkArtsColorOn;
    public Vector4 DarkArtsBackTint() => DarkArtsBackColor ?? DarkArtsColor with { W = DarkArtsColor.W * 0.45f };
    public bool ManaMark { get; set; }
    public int ManaMarkValue { get; set; } = 2400;
    public int ManaMarkWidth { get; set; } = 2;
    public int ManaMarkHeight { get; set; } = 100;
    public Vector4 ManaMarkColor { get; set; } = new(1f, 1f, 1f, 1f);
    public Vector4 BackColor { get; set; } = new(0x3B / 255f, 0x3B / 255f, 0x3F / 255f, 1f);
    public Vector4 TextColor { get; set; } = Ui.Ink;
    // Taille du texte choisie par l'utilisateur (jamais adaptée à la barre).
    public int TextSize { get; set; } = 13;
    // Style du temps (nul : celui du nom).
    public string? TimeFont { get; set; }
    public int? TimeSize { get; set; }
    public bool? TimeOutline { get; set; }
    public Vector4? TimeOutlineColor { get; set; }
    public int? TimeOutlineWidth { get; set; }

    // Échelle de la barre en % : taille, icône, contour, séparations. Le texte ne change pas.
    public int Scale { get; set; } = 100;

    // Contour : à l'extérieur de la jauge ; toujours, ou seulement ce qui est plein.
    public bool Outline { get; set; } = true;
    public float OutlineWidth { get; set; } = 1;
    public Vector4 OutlineColor { get; set; } = new(0, 0, 0, 0.9f);
    public bool OutlineFull { get; set; }

    // Ancienne bordure, remplacée par le contour : lue seulement dans les réglages d'avant, puis vide.
    public bool? Border { get; set; }
    public float BorderWidth { get; set; } = 1;
    public Vector4 BorderColor { get; set; } = new(0, 0, 0, 0.9f);

    [OnDeserializing]
    private void BeforeRead(StreamingContext _) => (Outline, OutlineWidth, OutlineColor) = (false, 2, Vector4.One); // valeurs de départ d'avant

    // La bordure devient le contour, sauf si un contour était déjà allumé. Les traits entre les cases prenaient son allure : ils la gardent.
    [OnDeserialized]
    private void AfterRead(StreamingContext _)
    {
        if (Border == true && BorderWidth > 0)
        {
            (SplitColor, SplitWidth) = (BorderColor, BorderWidth);
            if (!Outline) (Outline, OutlineWidth, OutlineColor, OutlineFull) = (true, BorderWidth, BorderColor, false);
        }

        Border = null;
    }

    // Barre continue, ou par segments (une case par part de la ressource, colorée quand elle est possédée).
    public bool Segmented { get; set; }
    // Cases fusionnées : collées, avec un trait noir entre chaque case et un seul contour autour (sinon cases séparées, chacune avec le sien).
    public bool SegmentMerged { get; set; }
    // Chevalier noir, barre de mana : trois cases de 3000 PM (le coût d'un sort) sur toute la largeur.
    public bool DrkSegments { get; set; }
    public int SegmentCount { get; set; } = 5;
    public float SegmentGap { get; set; } = 2;
    // Couleur propre à chaque case (la case i prend la couleur i) ; sinon toutes les cases ont la couleur de la barre.
    public bool SegmentColorsOn { get; set; }
    // Dégradé de la jauge (Palette du Pictomancien) au lieu de la couleur unie.
    public bool Gradient { get; set; }
    public List<Vector4> SegmentColors { get; set; } = new();
    public List<Vector4> SegmentAltColors { get; set; } = new();
    // Ordre des cases qui ont un nom (Tableaux peints), de gauche à droite ; rien : l'ordre de base.
    public List<int>? CellOrder { get; set; }

    // Segmentation d'une barre continue : de simples traits, sans couper le remplissage.
    public bool Split { get; set; }
    public int SplitCount { get; set; } = 4;
    public float SplitWidth { get; set; } = 1;
    public Vector4 SplitColor { get; set; } = new(0, 0, 0, 0.9f);
    // Part en cours de remplissage (ni vide ni pleine) dessinée plus transparente.
    public bool PartialDim { get; set; }
    public Vector4 PartialColor { get; set; } = new(1, 1, 1, 0.4f);

    // Couleur selon la valeur : sous ce pourcentage restant, la barre change de couleur.
    // Règles de couleur (seuils, effet présent) : plusieurs possibles, la première vraie gagne.
    public List<ColorRule> Rules { get; set; } = new();

    // Texte libre avec des balises : [nom] [temps] [pourcent]. Vide = nom à gauche, temps à droite.
    public string TextFormat { get; set; } = string.Empty;

    // Texture du remplissage (nom d'un fichier de TexturesBarres, sans extension). Vide = uni.
    public string Texture { get; set; } = string.Empty;

    // Barre collée à un groupe d'icônes : même largeur, juste dessous ou dessus. Position (glisser) devient un décalage.
    public Guid? FollowGroup { get; set; }
    public bool FollowAbove { get; set; }
    // Espace entre la barre et le groupe d'icônes.
    public int FollowGap { get; set; }
    // Barre collée à une autre barre (bloc) : côté 0 dessus, 1 dessous, 2 gauche, 3 droite ; écart FollowGap.
    public Guid? FollowBar { get; set; }
    public int BarSide { get; set; } = 1;
    public Vector2 FollowOffset { get; set; }

    // Excédent d'une jauge : quand la valeur dépasse le maximum de base (ex. cartouches en plus), la part en trop est dessinée d'une autre couleur.
    public bool Overflow { get; set; }
    // Le remplissage glisse doucement quand la valeur change.
    public bool Smooth { get; set; }
    public Vector4 OverflowColor { get; set; } = new(0.9f, 0.2f, 0.2f, 1f);

    // Texte : le nom (ou texte libre) et le temps se placent chacun à leur façon (0 = centré, 1 = gauche, 2 = droite).
    public int NameAlign { get; set; } = 1;
    public int NameX { get; set; }
    public int NameY { get; set; }
    public int TimeAlign { get; set; } = 2;
    public int TimeX { get; set; }
    public int TimeY { get; set; }
    public Vector4 TimeColor { get; set; } = Ui.Ink;
    public string TextFont { get; set; } = "Axis";
    public bool TextOutline { get; set; } = true;
    public Vector4 TextOutlineColor { get; set; } = new(0, 0, 0, 1);
    public int TextOutlineWidth { get; set; } = 1;

    public static List<TrackerBar> CopyAll(IEnumerable<TrackerBar> source) => source.Select(b => new TrackerBar
    {
        Name = b.Name, Enabled = b.Enabled, JobId = b.JobId, Source = b.Source, Kind = b.Kind, Id = b.Id, GaugeId = b.GaugeId,
        Position = b.Position, Width = b.Width, Height = b.Height, ShowIcon = b.ShowIcon, ShowName = b.ShowName,
        ShowTime = b.ShowTime, HideWhenIdle = b.HideWhenIdle, CombatOnly = b.CombatOnly, CalmOnly = b.CalmOnly, Alpha = b.Alpha, Reverse = b.Reverse, ShowReady = b.ShowReady, ReadyText = b.ReadyText, ReadyColor = b.ReadyColor,
        Color = b.Color, AltColor = b.AltColor, CostPreview = b.CostPreview, LucidPreview = b.LucidPreview, PreviewOpacity = b.PreviewOpacity, PolyProgress = b.PolyProgress, PolyProgressOpacity = b.PolyProgressOpacity, HeartsColorOn = b.HeartsColorOn, HeartsColor = b.HeartsColor, DarkArtsColorOn = b.DarkArtsColorOn, DarkArtsBackOn = b.DarkArtsBackOn, DarkArtsBackColor = b.DarkArtsBackColor, DarkArtsColor = b.DarkArtsColor, ManaMark = b.ManaMark, ManaMarkValue = b.ManaMarkValue, ManaMarkWidth = b.ManaMarkWidth, ManaMarkHeight = b.ManaMarkHeight, ManaMarkColor = b.ManaMarkColor, BackColor = b.BackColor, TextColor = b.TextColor, TextSize = b.TextSize, Scale = b.Scale,
        Outline = b.Outline, OutlineWidth = b.OutlineWidth, OutlineColor = b.OutlineColor, OutlineFull = b.OutlineFull,
        DrkSegments = b.DrkSegments, Segmented = b.Segmented, SegmentMerged = b.SegmentMerged, SegmentCount = b.SegmentCount, SegmentGap = b.SegmentGap, SegmentColorsOn = b.SegmentColorsOn, Gradient = b.Gradient, CellOrder = b.CellOrder?.ToList(), SegmentColors = b.SegmentColors.ToList(), SegmentAltColors = b.SegmentAltColors.ToList(),
        Split = b.Split, SplitCount = b.SplitCount, SplitWidth = b.SplitWidth, SplitColor = b.SplitColor, PartialDim = b.PartialDim, PartialColor = b.PartialColor,
        AsShapes = b.AsShapes, Shape = b.Shape, SymbolPicks = b.SymbolPicks?.ToList(), ShapeSize = b.ShapeSize, ShapeGap = b.ShapeGap, ShapeCount = b.ShapeCount, Hidden = b.Hidden == null ? null : b.Hidden with { },
        MaxDuration = b.MaxDuration, TextFormat = b.TextFormat, Texture = b.Texture, FollowGroup = b.FollowGroup, FollowAbove = b.FollowAbove, FollowGap = b.FollowGap, FollowBar = b.FollowBar, BarSide = b.BarSide, FollowOffset = b.FollowOffset, Overflow = b.Overflow, OverflowColor = b.OverflowColor, Smooth = b.Smooth,
        Rules = b.Rules.Select(r => new ColorRule { Type = r.Type, Percent = r.Percent, UseValue = r.UseValue, Value = r.Value, BuffId = r.BuffId, OnTarget = r.OnTarget, Color = r.Color }).ToList(),
        NameAlign = b.NameAlign, NameX = b.NameX, NameY = b.NameY, TimeAlign = b.TimeAlign, TimeX = b.TimeX, TimeY = b.TimeY, TimeColor = b.TimeColor, TimeFont = b.TimeFont, TimeSize = b.TimeSize, TimeOutline = b.TimeOutline, TimeOutlineColor = b.TimeOutlineColor, TimeOutlineWidth = b.TimeOutlineWidth, TextFont = b.TextFont, TextOutline = b.TextOutline, TextOutlineColor = b.TextOutlineColor, TextOutlineWidth = b.TextOutlineWidth,
    }).ToList();
}

// Dessin des barres de suivi.
public sealed class BarsOverlay
{
    // Incantation suivie pour la prévisualisation du mana (une seule fois par image, partagée par les barres de mana).
    private int castFrame = -1;
    private uint castId;
    private int castStartMp, castCost, castGain;
    private int lastEnochian;
    private bool enochianUp;
    private float lastCastTime;

    private readonly Plugin plugin;
    private readonly Fonts fonts = new();
    // Couche de textes de l'Overlay : les textes des barres y sont dessinés en dernier, devant toutes les barres et icônes.
    public List<Action> TextLayer { get; set; } = new();
    // Durée totale d'un effet : le jeu ne la donne pas, on retient la plus longue durée restante vue depuis son apparition.
    private readonly Dictionary<Guid, float> longest = new();
    // Durée maximale de buffs connus (identifiant d'effet → secondes) : Vent de tempête (Guerrier) dure 60 s au plus.
    private static readonly Dictionary<uint, float> KnownMaxDuration = new() { [2677] = 60 };
    private readonly Dictionary<Guid, float> smoothed = new();

    public BarsOverlay(Plugin plugin) => this.plugin = plugin;

    private Config Config => plugin.Config;

    // Surbrillance de la barre et de ce qui la suit.
    public Action<TrackerBar, Vector2, Vector2>? Mark { get; set; }

    // Boîte d'une barre depuis le coin de l'écran, et si elle est déjà collée à autre chose.
    public ((Vector2 Pos, Vector2 Size) Box, bool Following) BoxOf(TrackerBar bar, Func<Guid, (Vector2 Pos, Vector2 Size)?> groupBox)
    {
        var spot = Place(bar, groupBox, new HashSet<Guid>());
        return ((spot.Origin - ImGui.GetMainViewport().Pos, spot.Size), spot.Following);
    }

    private Guid? dragBar;
    private Vector2 dragRaw;

    public static readonly string[] Textures = { "Lisse", "Degrade", "Satin", "Verre", "Brosse", "Raye", "Grain", "Cristal", "Carbone" };

    // Dossier des textures personnelles : des PNG déposés par l'utilisateur, proposés dans le menu avec leur nom.
    public static string CustomFolder
    {
        get
        {
            var path = Path.Combine(Plugin.PluginInterface.GetPluginConfigDirectory(), "TexturesBarres");
            Directory.CreateDirectory(path);
            return path;
        }
    }

    public static IEnumerable<string> CustomTextures()
    {
        try { return Directory.GetFiles(CustomFolder, "*.png").Select(f => Path.GetFileNameWithoutExtension(f)).OrderBy(n => n).ToList(); }
        catch { return Array.Empty<string>(); }
    }

    // Texture intégrée au plugin (images blanches/grises, teintées par la couleur de la barre).
    public static Dalamud.Interface.Textures.TextureWraps.IDalamudTextureWrap? BarTexture(string name, bool own = false)
    {
        if (!own && Looks.Texture > 0) return Looks.BarTexture(Looks.Texture); // le thème passe par-dessus
        if (name.StartsWith("perso:"))
        {
            try { return Path.Combine(CustomFolder, name[6..] + ".png") is var file ? Weave.Know(Plugin.Textures.GetFromFile(file).GetWrapOrDefault(), file) : null; }
            catch { return null; }
        }

        if (!Textures.Contains(name)) return null;
        try
        {
            return Weave.Know(Plugin.Textures.GetFromManifestResource(typeof(BarsOverlay).Assembly, $"JolieAuras.TexturesBarres.{name}.png").GetWrapOrDefault(), $"JolieAuras.TexturesBarres.{name}.png");
        }
        catch
        {
            return null;
        }
    }

    public void Draw(IBattleChara player, IBattleChara? target, Func<Guid, (Vector2 Pos, Vector2 Size)?> groupBox, Func<Vector2, Vector2, bool> covered)
    {
        foreach (var bar in plugin.Bars)
        {
            if (!bar.Enabled || (bar.JobId != 0 && bar.JobId != player.ClassJob.RowId)) continue;
            if (Config.Locked && Overlay.Hushed(bar.CombatOnly, bar.CalmOnly)) continue;
            Overlay.Faded(bar.Alpha, TextLayer, () => DrawBar(bar, player, target, groupBox, covered));
        }
    }

    // Chevalier noir : la mana en trois parts de 3000 PM.
    private static bool DarkMana(TrackerBar bar) => bar.DrkSegments && bar.Source == BarSource.Mana && Plugin.Objects.LocalPlayer?.ClassJob.RowId == 32;

    // Nombre de formes : une par charge quand la jauge en a, sinon celui choisi.
    public static int CountOf(TrackerBar bar) =>
        DarkMana(bar) ? 3
        : bar.Source == BarSource.Gauge && Gauges.Find(bar.GaugeId) is { Unit: GaugeUnit.Count } def ? Math.Clamp((int)Gauges.MaxFor(def, Plugin.Objects.LocalPlayer?.Level ?? 100), 1, 30)
        : Math.Clamp(bar.ShapeCount, 1, 30);

    // Taille à l'écran d'une jauge libre, son échelle et sa hauteur.
    public static (Vector2 Size, float Scale, float Height) SizeOf(TrackerBar bar)
    {
        var scale = ImGuiHelpers.GlobalScale * Math.Max(10, bar.Scale) / 100f;
        var height = (bar.AsShapes ? Math.Max(4, bar.ShapeSize) : bar.Height) * scale;
        var size = new Vector2(bar.Width * scale + (bar.ShowIcon ? height : 0), height);
        if (bar.AsShapes)
        {
            height = MathF.Round(height);
            var count = CountOf(bar);
            size = new Vector2(count * height + (count - 1) * MathF.Round(bar.ShapeGap * scale) + (bar.ShowIcon ? height : 0), height);
        }

        return (size, scale, height);
    }

    // Épaisseur du contour, qui déborde de la barre.
    private static float EdgeOf(TrackerBar bar, float scale) => bar.Outline ? MathF.Max(1, MathF.Round(bar.OutlineWidth * scale)) : 0;

    // Place prise par les contours entre une barre et son groupe d'icônes : le sien, et ceux des barres rangées entre les deux.
    // L'écart choisi reste ainsi vide, comme entre les cases. Une barre masquée compte aussi : les autres ne bougent pas.
    private float EdgesBelow(TrackerBar bar, float scale)
    {
        var total = EdgeOf(bar, scale);
        foreach (var other in plugin.Bars)
        {
            if (other.Key == bar.Key || !other.Enabled || other.FollowGroup != bar.FollowGroup || other.FollowAbove != bar.FollowAbove) continue;
            if (other.JobId != 0 && bar.JobId != 0 && other.JobId != bar.JobId) continue;
            var (_, otherScale, tall) = SizeOf(other);
            // Rangée entre les deux seulement : une barre superposée ou plus loin ne pousse rien.
            if (other.FollowGap + tall / ImGuiHelpers.GlobalScale <= bar.FollowGap) total += EdgeOf(other, otherScale) * 2;
        }

        return total;
    }

    // Place d'une barre : sa position libre, collée à un groupe d'icônes (même largeur), ou collée à une autre barre (en bloc).
    private (Vector2 Origin, Vector2 Size, float Scale, float Height, bool Following) Place(TrackerBar bar, Func<Guid, (Vector2 Pos, Vector2 Size)?> groupBox, HashSet<Guid> seen)
    {
        var (size, scale, height) = SizeOf(bar);
        var origin = ImGui.GetMainViewport().Pos + bar.Position;
        var following = false;

        if (bar.FollowGroup is { } followKey && groupBox(followKey) is { } box)
        {
            following = true;
            // Une barre prend la largeur du groupe ; les formes gardent leur taille, au milieu.
            if (!bar.AsShapes) size.X = box.Size.X;
            var gapPx = bar.FollowGap * ImGuiHelpers.GlobalScale + EdgesBelow(bar, scale);
            var y = bar.FollowAbove ? box.Pos.Y - height - gapPx : box.Pos.Y + box.Size.Y + gapPx;
            origin = ImGui.GetMainViewport().Pos + new Vector2(box.Pos.X + (box.Size.X - size.X) / 2, y) + bar.FollowOffset;
        }
        else if (bar.FollowBar is { } parentKey && seen.Add(bar.Key)
                 && plugin.Bars.FirstOrDefault(b => b.Key == parentKey) is { } parent)
        {
            following = true;
            var p = Place(parent, groupBox, seen);
            var gap = bar.FollowGap * ImGuiHelpers.GlobalScale + EdgeOf(bar, scale) + EdgeOf(parent, p.Scale);
            // Alignée sur la barre parente : centrée pour dessus et dessous, au milieu pour les côtés.
            origin = bar.BarSide switch
            {
                0 => new Vector2(p.Origin.X + (p.Size.X - size.X) / 2, p.Origin.Y - size.Y - gap),
                2 => new Vector2(p.Origin.X - size.X - gap, p.Origin.Y + (p.Size.Y - size.Y) / 2),
                3 => new Vector2(p.Origin.X + p.Size.X + gap, p.Origin.Y + (p.Size.Y - size.Y) / 2),
                _ => new Vector2(p.Origin.X + (p.Size.X - size.X) / 2, p.Origin.Y + p.Size.Y + gap),
            } + bar.FollowOffset;
        }

        // Pixels entiers : deux barres de même réglage ont exactement la même taille et des bords nets.
        origin = new Vector2(MathF.Round(origin.X), MathF.Round(origin.Y));
        size = new Vector2(MathF.Round(size.X), MathF.Round(size.Y));
        return (origin, size, scale, MathF.Round(height), following);
    }

    private void DrawBar(TrackerBar bar, IBattleChara player, IBattleChara? target, Func<Guid, (Vector2 Pos, Vector2 Size)?> groupBox, Func<Vector2, Vector2, bool> covered)
    {
        using var own = Looks.Of("jauges");
        // Ce que la barre montre : part restante (0 à 1), texte à droite, icône et nom.
        float fraction;
        string time = string.Empty;
        var idle = false;
        float gaugeMax = 0;
        bool[]? painted = null; // état de chaque case, quand elles sont indépendantes
        var paintedColors = Array.Empty<Vector4>();
        var paintedCells = new List<int>(); // case de la jauge à chaque place
        float overFraction = 0;
        var progSegment = -1;
        float progPart = 0;
        float curValue = 0, maxValue = 0;
        var altState = false;
        var hearts = false;
        var costFraction = 0f;
        var gainFraction = 0f;
        float ruleValue = float.NaN; // valeur réelle pour les règles de couleur (par défaut : la valeur de la barre)
        var ready = false;
        uint iconId = 0;
        string label = bar.Name;

        switch (bar.Source)
        {
            case BarSource.Mana:
            case BarSource.Health:
            {
                var mana = bar.Source == BarSource.Mana;
                var current = mana ? player.CurrentMp : player.CurrentHp;
                var max = mana ? player.MaxMp : player.MaxHp;
                curValue = current; maxValue = max;
                fraction = max > 0 ? Math.Clamp((float)current / max, 0, 1) : 0;
                time = $"{fraction * 100:0}%";
                if (label.Length == 0) label = mana ? "Mana" : "Points de vie";
                // Pendant une incantation : part du mana que le sort va coûter (coût réel donné par le jeu).
                if (mana && bar.CostPreview && player.IsCasting && max > 0)
                {
                    // Coût et gain lus au début de l'incantation, avec le mana de ce moment-là : le jeu retire (ou rend) le mana
                    // un peu avant la fin de l'incantation ; dès que c'est fait, la prévisualisation correspondante disparaît.
                    var frame = ImGui.GetFrameCount();
                    if (castFrame != frame)
                    {
                        castFrame = frame;
                        if (player.CastActionId != castId || player.CurrentCastTime < lastCastTime)
                        {
                            castId = player.CastActionId;
                            castStartMp = (int)current;
                            castCost = 0;
                            try { unsafe { castCost = FFXIVClientStructs.FFXIV.Client.Game.ActionManager.GetActionCost(FFXIVClientStructs.FFXIV.Client.Game.ActionType.Action, castId, 0, 0, 0, 0); } } catch { castCost = 0; }
                            castGain = 0;
                            // Mage noir, sort de Glace sous Glace ombrale : gain estimé (règle de Dawntrail : 2500 / 5000 / 10000 PM selon les charges).
                            if (player.ClassJob.RowId == 25 && castId is 142 or 25793 or 154 or 3576 or 159 or 25795)
                            {
                                var ice = 0;
                                try { ice = Plugin.JobGauges.Get<Dalamud.Game.ClientState.JobGauge.Types.BLMGauge>().UmbralIceStacks; } catch { ice = 0; }
                                castGain = ice switch { 1 => 2500, 2 => 5000, >= 3 => 10000, _ => 0 };
                            }
                        }

                        lastCastTime = player.CurrentCastTime;
                    }

                    var spent = castCost > 0 && current <= castStartMp - castCost / 2;
                    var gained = castGain > 0 && current >= castStartMp + Math.Min(castGain, (int)max - castStartMp) / 2 && current > castStartMp;
                    if (castCost > 0 && !spent) costFraction = Math.Clamp((float)Math.Min(castCost, current) / max, 0, fraction);
                    if (castGain > 0 && !gained) gainFraction = Math.Clamp((float)castGain / max, 0, 1 - fraction);
                }
                else if (mana && !player.IsCasting) castId = 0;

                // Rêve lucide (effet 1204) : 550 PM toutes les 3 secondes, le mana encore à venir est prévisualisé.
                if (mana && bar.LucidPreview && max > 0)
                    foreach (var status in player.StatusList)
                        if (status.StatusId == 1204)
                        {
                            var coming = (int)MathF.Ceiling(MathF.Abs(status.RemainingTime) / 3f) * 550;
                            gainFraction = Math.Clamp(gainFraction + (float)coming / max, 0, 1 - fraction);
                            break;
                        }

                // Mage noir : couleur à part tant que des Cœurs ombraux sont disponibles.
                if (mana && bar.HeartsColorOn && player.ClassJob.RowId == 25)
                    try { hearts = Plugin.JobGauges.Get<Dalamud.Game.ClientState.JobGauge.Types.BLMGauge>().UmbralHearts > 0; } catch { hearts = false; }
                break;
            }
            case BarSource.Gauge:
            {
                var def = Gauges.Find(bar.GaugeId);
                if (def == null)
                {
                    fraction = 0;
                    idle = true;
                    if (label.Length == 0) label = "Choisis une jauge";
                    break;
                }

                // Une jauge n'existe que pour son job : ailleurs, la barre n'est pas dessinée.
                if (def.Job != player.ClassJob.RowId) return;

                float value;
                try { value = def.Read(Plugin.JobGauges); }
                catch { return; }

                try { altState = def.Alt?.Invoke(Plugin.JobGauges) ?? false; } catch { altState = false; }
                gaugeMax = Gauges.MaxFor(def, player.Level);
                try { painted = def.Cells?.Invoke(Plugin.JobGauges); } catch { painted = null; }
                if (painted is { } states)
                {
                    // Dans l'ordre choisi, sans les cases pas encore débloquées.
                    var cells = Gauges.CellOrder(bar, def).Where(c => def.CellLevels is not { } levels || player.Level >= levels[c]).ToList();
                    paintedCells = cells;
                    painted = cells.Select(c => states[c]).ToArray();
                    paintedColors = cells.Select(c => Gauges.CellColor(bar, def, c)).ToArray();
                }

                // Sage, Bile de vipère (Addersgall) : une charge toutes les 20 s, le compteur monte de 0 à 20 000 ms.
                if (def.Id == "sge.addersgall" && bar.PolyProgress && value < gaugeMax)
                {
                    try
                    {
                        var timer = Plugin.JobGauges.Get<SGEGauge>().AddersgallTimer;
                        if (timer > 0)
                        {
                            progSegment = (int)value;
                            progPart = Math.Clamp(timer / 20000f, 0, 1);
                        }
                    }
                    catch { progSegment = -1; }
                }
                // Moine blanc, Lys : un lys toutes les 20 s, le compteur monte de 0 à 20 000 ms.
                if (def.Id == "whm.lily" && bar.PolyProgress && value < gaugeMax)
                {
                    try
                    {
                        var timer = Plugin.JobGauges.Get<WHMGauge>().LilyTimer;
                        if (timer > 0)
                        {
                            progSegment = (int)value;
                            progPart = Math.Clamp(timer / 20000f, 0, 1);
                        }
                    }
                    catch { progSegment = -1; }
                }
                // Polyglottes : progression vers la prochaine charge (30 s), sur la première case vide.
                if (def.Id == "blm.polyglot" && bar.PolyProgress && value < gaugeMax)
                {
                    try
                    {
                        var blm = Plugin.JobGauges.Get<BLMGauge>();
                        var timer = blm.EnochianTimer;
                        // Le sens du compteur n'est pas documenté : on le déduit de son évolution (il monte ou il descend).
                        if (timer != lastEnochian) { if (Math.Abs(timer - lastEnochian) < 5000) enochianUp = timer > lastEnochian; lastEnochian = timer; }
                        if (timer > 0 && (blm.AstralFireStacks > 0 || blm.UmbralIceStacks > 0))
                        {
                            progSegment = (int)value;
                            progPart = Math.Clamp(enochianUp ? timer / 30000f : 1 - timer / 30000f, 0, 1);
                        }
                    }
                    catch { progSegment = -1; }
                }
                curValue = value; maxValue = gaugeMax;
                if (bar.Overflow && gaugeMax > 0) overFraction = Math.Clamp((value - gaugeMax) / gaugeMax, 0, 1);
                fraction = gaugeMax > 0 ? Math.Clamp(value / gaugeMax, 0, 1) : 0;
                idle = value <= 0;
                if (label.Length == 0) label = def.Label;
                time = def.Unit == GaugeUnit.Seconds
                    ? (value <= 0 ? string.Empty : value >= 10 ? ((int)MathF.Ceiling(value)).ToString() : value.ToString("0.0"))
                    : ((int)value).ToString();
                break;
            }
            default:
            {
                if (bar.Id == 0)
                {
                    fraction = 0;
                    idle = true;
                    if (label.Length == 0) label = "Choisis une action ou un effet";
                    break;
                }

                var entry = new Entry { Kind = bar.Kind, Id = bar.Id };
                var state = plugin.Data.Read(entry, player, target);
                curValue = state.Charges;
                iconId = state.IconId != 0 ? state.IconId : plugin.Data.IconOf(entry);
                if (label.Length == 0) label = plugin.Data.EntryName(entry);

                // Action : le temps de recharge restant. Effet : le temps restant avant qu'il disparaisse.
                var running = bar.Kind == Kind.Cooldown ? state.Remaining > 0 : state.Active;
                var remaining = running ? state.Remaining : 0;
                ruleValue = remaining;
                float total;
                if (bar.Kind == Kind.Cooldown)
                {
                    total = state.Duration;
                }
                else
                {
                    longest[bar.Key] = running ? Math.Max(longest.GetValueOrDefault(bar.Key), remaining) : 0;
                    total = longest[bar.Key];
                    // Durée maximale connue (réglée sur la barre, ou celle du buff) : la barre n'est pleine qu'à cette durée.
                    var cap = bar.MaxDuration > 0 ? bar.MaxDuration : KnownMaxDuration.GetValueOrDefault(bar.Id);
                    if (cap > 0) total = Math.Max(cap, total);
                }

                idle = !running;
                fraction = running && total > 0 ? Math.Clamp(remaining / total, 0, 1) : 0;
                if (running) time = remaining >= 10 ? ((int)MathF.Ceiling(remaining)).ToString() : remaining.ToString("0.0");

                // Disponible : prête et lançable (ni ressource manquante, ni condition). La barre devient pleine, jamais masquée.
                if (bar.ShowReady && bar.Kind == Kind.Cooldown && !running && state.Active && !state.Unavailable && !state.Unusable && !state.LackMp)
                {
                    ready = true;
                    idle = false;
                    time = bar.ReadyText ? "Prêt" : string.Empty;
                }
                break;
            }
        }

        // Joué (verrouillé) : rien à suivre, rien à montrer.
        if (Config.Locked && bar.HideWhenIdle && idle) return;

        var rawFraction = fraction;
        if (float.IsNaN(ruleValue)) ruleValue = curValue;
        if (bar.Reverse) fraction = 1 - fraction;
        // Action disponible : pleine dans les deux sens, dans sa couleur.
        if (ready) fraction = 1;
        if (bar.Smooth)
        {
            var shown = smoothed.GetValueOrDefault(bar.Key, fraction);
            shown += (fraction - shown) * MathF.Min(1, ImGui.GetIO().DeltaTime * 10f);
            smoothed[bar.Key] = shown;
            fraction = shown;
        }
        var fillColor = ready ? bar.ReadyColor : altState ? bar.AltColor : hearts ? bar.HeartsColor : bar.Color;
        // Couleur d'alerte quand la part restante passe sous le seuil (et qu'il reste quelque chose à suivre).
        // Règles de couleur : la première vraie l'emporte sur la couleur de base et sur l'alerte.
        // L'excédent se peint ensuite par-dessus, case par case depuis la première ; les autres cases gardent la couleur de la règle.
        if (!ready)
        {
            foreach (var rule in bar.Rules)
            {
                var hit = rule.Type switch
                {
                    0 => !idle && (rule.UseValue ? ruleValue <= rule.Value : rawFraction * 100f <= rule.Percent),
                    2 => !idle && (rule.UseValue ? ruleValue >= rule.Value : rawFraction * 100f >= rule.Percent),
                    _ => plugin.Data.BuffLeft(rule.BuffId, rule.OnTarget, player, target) is not null,
                };
                if (!hit) continue;
                fillColor = rule.Color;
                break;
            }
        }

        // Art ténébreux (un état de la jauge, pas un effet) : remplissage et fond colorés, visibles même à 0 PM.
        var backColor = bar.BackColor;
        var darkArts = false;
        if ((bar.DarkArtsColorOn || bar.DarkArtsBack()) && bar.Source == BarSource.Mana && player.ClassJob.RowId == 32)
            try { darkArts = Plugin.JobGauges.Get<Dalamud.Game.ClientState.JobGauge.Types.DRKGauge>().HasDarkArts; } catch { darkArts = false; }
        if (darkArts)
        {
            if (bar.DarkArtsColorOn) fillColor = bar.DarkArtsColor;
            if (bar.DarkArtsBack()) backColor = bar.DarkArtsBackTint();
            darkArts = bar.DarkArtsColorOn; // la suite ne concerne que la partie remplie
        }

        if (bar.TextFormat.Length > 0)
        {
            string Short(float v) => v >= 1_000_000 ? $"{v / 1_000_000:0.0}M" : v >= 1000 ? $"{v / 1000:0.0}k" : $"{v:0}";
            var text = bar.TextFormat
                .Replace("[nom]", label)
                .Replace("[temps]", time)
                .Replace("[pourcent]", $"{rawFraction * 100:0}%")
                .Replace("[valeur:court]", Short(curValue))
                .Replace("[max:court]", Short(maxValue))
                .Replace("[manque:court]", Short(Math.Max(0, maxValue - curValue)))
                .Replace("[valeur]", Overlay.WholeNumber(curValue))
                .Replace("[max]", Overlay.WholeNumber(maxValue))
                .Replace("[manque]", Overlay.WholeNumber(Math.Max(0, maxValue - curValue)));
            label = text;
        }

        var textScale = ImGuiHelpers.GlobalScale;
        var (origin, size, scale, height, following) = Place(bar, groupBox, new HashSet<Guid>());

        // Joué (verrouillé) : la barre s'efface tant qu'une fenêtre du jeu la recouvre, comme les groupes d'icônes.
        if (covered(origin, origin + size)) return;

        var flags = ImGuiWindowFlags.NoDecoration | ImGuiWindowFlags.NoBackground | ImGuiWindowFlags.NoMove
                    | ImGuiWindowFlags.NoSavedSettings | ImGuiWindowFlags.NoFocusOnAppearing | ImGuiWindowFlags.NoNav;
        if (Config.Locked) flags |= ImGuiWindowFlags.NoInputs;

        ImGuiHelpers.ForceNextWindowMainViewport();
        ImGui.SetNextWindowPos(origin, ImGuiCond.Always);
        ImGui.SetNextWindowSize(size, ImGuiCond.Always);
        ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, Vector2.Zero);
        ImGui.PushStyleVar(ImGuiStyleVar.WindowMinSize, Vector2.One);
        ImGui.PushStyleVar(ImGuiStyleVar.WindowBorderSize, 0f); // sinon la fenêtre rogne un pixel sur les bords

        if (ImGui.Begin($"##jolieauras-bar{bar.Key}", flags))
        {
            // Les fenêtres des barres restent tout au fond : la couche des textes passe toujours devant elles.
            ImGuiP.BringWindowToDisplayBack(ImGuiP.GetCurrentWindow());
            var draw = ImGui.GetWindowDrawList();
            var left = origin;

            if (bar.ShowIcon)
            {
                if (iconId != 0)
                {
                    var texture = Plugin.Textures.GetFromGameIcon(new GameIconLookup(iconId)).GetWrapOrEmpty();
                    var (low, high) = texture.Height > texture.Width * 1.1f ? Ui.Cut(texture) : (new Vector2(0.04f), new Vector2(0.96f));
                    if (Looks.Painting) draw.AddImage(texture.Handle, origin, origin + new Vector2(height), low, high);
                    else Looks.Fill(draw, origin, origin + new Vector2(height), origin, origin + size, ImGui.GetColorU32(Vector4.One), texture.Handle, low, high);
                }
                else
                {
                    draw.AddRectFilled(origin, origin + new Vector2(height), ImGui.GetColorU32(bar.BackColor));
                }

                left.X += height;
            }

            var end = origin + size;
            var inner = end.X - left.X;

            // Avec une bordure du thème : elle est posée à la fin, et rien ne dépasse de ses angles. box : la barre, ou la case en cours.
            var rims = new List<(Vector2 Min, Vector2 Max)>();
            var box = (Min: new Vector2(MathF.Round(origin.X), MathF.Round(origin.Y)), Max: new Vector2(MathF.Round(end.X), MathF.Round(end.Y)));
            void Solid(Vector2 min, Vector2 max, uint color) => Looks.Fill(draw, min, max, box.Min, box.Max, color);
            void Painted(ImTextureID texture, Vector2 min, Vector2 max, Vector2 from, Vector2 to, uint color) => Looks.Fill(draw, min, max, box.Min, box.Max, color, texture, from, to);

            var drk = bar.DrkSegments && bar.Source == BarSource.Mana && player.ClassJob.RowId == 32;
            // Les 1000 PM au-delà de 9000 ne permettent aucun sort de plus : à 9000, la barre est pleine.
            if (drk)
            {
                fraction = Math.Clamp(fraction * maxValue / 9000f, 0, 1);
                gainFraction = Math.Clamp(gainFraction * maxValue / 9000f, 0, 1 - fraction);
            }

            // Dégradé : étalé sur toute la largeur, il se découvre en se remplissant. Une condition vraie garde sa couleur unie.
            var blend = bar.Gradient && bar.Source == BarSource.Gauge && fillColor == bar.Color ? Gauges.Find(bar.GaugeId)?.Gradient : null;

            // Contour : dessiné avant tout le reste, il déborde de la barre.
            var around = EdgeOf(bar, scale);
            void Around(Vector2 min, Vector2 max, bool full)
            {
                if (Looks.Frames > 0) { rims.Add((min, max)); return; }
                if (around <= 0 || bar.OutlineFull && !full) return;
                draw.PushClipRect(min - new Vector2(around + 1), max + new Vector2(around + 1), false);
                Overlay.PlateBorder(min - new Vector2(around), max + new Vector2(around), around, bar.OutlineColor, draw); // collé à la jauge
                draw.PopClipRect();
            }

            if (!bar.AsShapes && (!(bar.Segmented || drk || painted != null) || bar.SegmentMerged))
                Around(new Vector2(MathF.Round(origin.X), MathF.Round(origin.Y)), new Vector2(MathF.Round(end.X), MathF.Round(end.Y)), painted != null ? painted.All(p => p != bar.Reverse) : fraction >= 0.999f);

            if (bar.AsShapes) DrawShapes();
            else if (bar.Segmented || drk || painted != null)
            {
                // Une case par part, toutes de même largeur sur la largeur réelle ; la dernière case pleine peut être partielle.
                var dynamic = bar.Source == BarSource.Gauge && gaugeMax > 0 && Gauges.Find(bar.GaugeId)?.Unit == GaugeUnit.Count;
                var count = drk ? 3 : Math.Clamp(dynamic ? (int)gaugeMax : bar.SegmentCount, 1, 30);
                // Cases séparées : l'écart choisi reste vide, le contour de chaque case s'ajoute de part et d'autre.
                var gap = bar.SegmentMerged ? 0 : MathF.Max(MathF.Round(bar.SegmentGap * scale), around > 0 ? 1 : 0) + around * 2;
                // Cases en pixels entiers sur toute la largeur : les pixels en trop vont à certaines cases (1 px de plus au maximum), de façon symétrique.
                gap = MathF.Round(gap);
                var segLeft = MathF.Round(left.X);
                var span = MathF.Round(end.X) - segLeft + gap;
                float Start(int i) => segLeft + (i * 2 <= count ? MathF.Round(span * i / count) : span - MathF.Round(span * (count - i) / count));
                var full = ImGui.GetColorU32(fillColor);
                var empty = ImGui.GetColorU32(backColor);
                var cellTexture = BarTexture(bar.Texture);
                float PartOf(int i) => painted != null && i < painted.Length ? painted[i] != bar.Reverse ? 1 : 0 : Math.Clamp(fraction * count - i, 0, 1);
                if (!bar.SegmentMerged)
                    for (var i = 0; i < count; i++)
                        Around(new Vector2(Start(i), left.Y), new Vector2(Start(i) + MathF.Max(1, Start(i + 1) - gap - Start(i)), end.Y), PartOf(i) >= 0.999f);
                // En peinture, l'encre de toutes les cases d'abord : elle déborde, et couvrirait la couleur de la voisine.
                if (Looks.Painting && bar.SegmentMerged) Looks.Ground(draw, box.Min, box.Max, empty);
                else if (Looks.Painting)
                    for (var i = 0; i < count; i++) Looks.Ground(draw, new Vector2(Start(i), left.Y), new Vector2(Start(i) + MathF.Max(1, Start(i + 1) - gap - Start(i)), end.Y), empty);
                for (var i = 0; i < count; i++)
                {
                    var x = Start(i);
                    var cell = MathF.Max(1, Start(i + 1) - gap - x);
                    if (!bar.SegmentMerged) box = (new Vector2(x, left.Y), new Vector2(x + cell, end.Y));
                    if (!Looks.Painting) Solid(new Vector2(x, left.Y), new Vector2(x + cell, end.Y), empty);
                    var part = PartOf(i);
                    if (part > 0)
                    {
                        var cellColor = bar.PartialDim && part < 0.999f && !darkArts ? ImGui.GetColorU32(bar.PartialColor) : full;
                        if (i < paintedColors.Length) cellColor = ImGui.GetColorU32(paintedColors[i]);
                        else if (bar.SegmentColorsOn)
                        {
                            cellColor = ImGui.GetColorU32(i < bar.SegmentColors.Count ? bar.SegmentColors[i] : bar.Color);
                        }
                        if (blend != null && !bar.SegmentColorsOn && !(bar.PartialDim && part < 0.999f)) Blend(draw, blend, cellTexture, new Vector2(x, left.Y), new Vector2(x + cell * part, end.Y), left.X, inner, box);
                        else if (cellTexture != null) Painted(cellTexture.Handle, new Vector2(x, left.Y), new Vector2(x + cell * part, end.Y), Vector2.Zero, new Vector2(part, 1), cellColor);
                        else Solid(new Vector2(x, left.Y), new Vector2(x + cell * part, end.Y), cellColor);
                    }
                    if (i == progSegment && progPart > 0)
                    {
                        var ghostColor = ImGui.GetColorU32(fillColor with { W = fillColor.W * Math.Clamp(bar.PolyProgressOpacity, 5, 90) / 100f });
                        var ghostEnd = new Vector2(x + cell * progPart, end.Y);
                        if (cellTexture != null) Painted(cellTexture.Handle, new Vector2(x, left.Y), ghostEnd, Vector2.Zero, new Vector2(progPart, 1), ghostColor);
                        else Solid(new Vector2(x, left.Y), ghostEnd, ghostColor);
                    }
                    var overPart = Math.Clamp(overFraction * count - i, 0, 1);
                    if (overPart > 0) Solid(new Vector2(x, left.Y), new Vector2(x + cell * overPart, end.Y), ImGui.GetColorU32(bar.OverflowColor));
                }

                // Cases fusionnées : un trait entre chaque case, noir par défaut.
                if (bar.SegmentMerged)
                {
                    var lineColor = ImGui.GetColorU32(bar.SplitColor);
                    var lineThickness = MathF.Max(1, MathF.Round(bar.SplitWidth * scale));
                    for (var i = 1; i < count; i++)
                    {
                        var x = Start(i);
                        Overlay.UprightLine(draw, x, left.Y, end.Y, lineThickness, lineColor);
                    }
                }
            }
            else
            {
                if (Looks.Painting)
                {
                    box = (left, end);
                    Looks.Ground(draw, left, end, ImGui.GetColorU32(backColor));
                }
                else Solid(left, end, ImGui.GetColorU32(backColor));
                if (fraction > 0)
                {
                    // Avec les traits : les parts entières restent pleines, la part en cours est plus transparente.
                    var solid = bar.PartialDim && bar.Split && bar.SplitCount > 1 && fraction < 0.999f
                        ? MathF.Floor(fraction * bar.SplitCount + 0.0001f) / bar.SplitCount : fraction;
                    var wrap = BarTexture(bar.Texture);
                    var solidEnd = new Vector2(left.X + inner * solid, end.Y);
                    if (solid > 0)
                    {
                        if (blend != null) Blend(draw, blend, wrap, left, solidEnd, left.X, inner, box);
                        else if (wrap != null) Painted(wrap.Handle, left, solidEnd, Vector2.Zero, new Vector2(solid, 1), ImGui.GetColorU32(fillColor));
                        else Solid(left, solidEnd, ImGui.GetColorU32(fillColor));
                    }

                    if (fraction > solid)
                    {
                        var dim = ImGui.GetColorU32(darkArts ? fillColor : bar.PartialColor);
                        var fillEnd = new Vector2(left.X + inner * fraction, end.Y);
                        var dimStart = new Vector2(solidEnd.X, left.Y);
                        if (wrap != null) Painted(wrap.Handle, dimStart, fillEnd, new Vector2(solid, 0), new Vector2(fraction, 1), dim);
                        else Solid(dimStart, fillEnd, dim);
                    }
                }
                if (progSegment >= 0 && progPart > 0 && gaugeMax > 0)
                {
                    var from = left.X + inner * fraction;
                    Solid(new Vector2(from, left.Y), new Vector2(from + inner / gaugeMax * progPart, end.Y), ImGui.GetColorU32(fillColor with { W = fillColor.W * Math.Clamp(bar.PolyProgressOpacity, 5, 90) / 100f }));
                }
                // Excédent : au-delà du maximum de base, la barre se repeint de la couleur d'excédent, par-dessus.
                if (overFraction > 0) Solid(left, new Vector2(left.X + inner * overFraction, end.Y), ImGui.GetColorU32(bar.OverflowColor));

                // Traits de séparation : espacés à égale distance, sans couper le remplissage.
                if (bar.Split && bar.SplitCount > 1)
                {
                    var line = ImGui.GetColorU32(bar.SplitColor);
                    var thickness = Math.Max(1, bar.SplitWidth * scale);
                    for (var i = 1; i < Math.Min(bar.SplitCount, 60); i++)
                    {
                        var x = left.X + inner * i / bar.SplitCount;
                        Overlay.UprightLine(draw, x, left.Y, end.Y, thickness, line);
                    }
                }
            }

            // Prévisualisation pendant l'incantation : la part que le sort va dépenser (au bout du remplissage) et celle qu'il
            // va rendre (au-delà), dans la couleur de la barre, plus transparente. La vraie valeur la remplace dès qu'elle arrive.
            if (!bar.AsShapes && (costFraction > 0 || gainFraction > 0))
            {
                var ghost = ImGui.GetColorU32(fillColor with { W = fillColor.W * Math.Clamp(bar.PreviewOpacity, 5, 90) / 100f });
                if (costFraction > 0)
                {
                    var from = MathF.Round(left.X + inner * (fraction - costFraction));
                    var to = MathF.Round(left.X + inner * fraction);
                    Solid(new Vector2(from, left.Y), new Vector2(to, end.Y), ImGui.GetColorU32(backColor));
                    Solid(new Vector2(from, left.Y), new Vector2(to, end.Y), ghost);
                }

                if (gainFraction > 0)
                {
                    var from = MathF.Round(left.X + inner * fraction);
                    var to = MathF.Round(left.X + inner * (fraction + gainFraction));
                    Solid(new Vector2(from, left.Y), new Vector2(to, end.Y), ghost);
                }
            }

            // Mage noir : petit repère sur la barre de mana à la valeur choisie (ex. 2400 PM, de quoi lancer Désespoir/Flare…).
            if (!bar.AsShapes && bar.Source == BarSource.Mana && bar.ManaMark && player.ClassJob.RowId == 25 && maxValue > 0 && bar.ManaMarkValue < maxValue)
            {
                var markX = MathF.Round(left.X + inner * bar.ManaMarkValue / maxValue);
                var markWidth = MathF.Max(1, MathF.Round(bar.ManaMarkWidth * scale));
                var markHeight = (end.Y - left.Y) * Math.Clamp(bar.ManaMarkHeight, 10, 100) / 100f;
                var top = left.Y + (end.Y - left.Y - markHeight) / 2;
                Solid(new Vector2(markX - markWidth / 2, top), new Vector2(markX - markWidth / 2 + markWidth, top + markHeight), ImGui.GetColorU32(bar.ManaMarkColor));
            }

            Looks.Row(draw, rims);

            // Une forme par part : elle se remplit de bas en haut, avec les mêmes couleurs que les cases.
            void DrawShapes()
            {
                var count = CountOf(bar);
                var gap = MathF.Round(bar.ShapeGap * scale);
                // Bords adoucis à l'intérieur du carré de la forme.
                const float inset = 0.5f;
                var side = height - inset * 2;
                if (side < 1) return;
                var wrap = BarTexture(bar.Texture);
                float PartOf(int i) => painted != null && i < painted.Length ? painted[i] != bar.Reverse ? 1 : 0 : Math.Clamp(fraction * count - i, 0, 1);
                var gauge = bar.Source == BarSource.Gauge ? Gauges.Find(bar.GaugeId) : null;
                int Figure(int i) => Shapes.Of(bar, gauge, i < paintedCells.Count ? paintedCells[i] : -1);
                if (around > 0)
                {
                    draw.PushClipRect(left - new Vector2(around * 3), end + new Vector2(around * 3), false);
                    for (var i = 0; i < count; i++)
                        if (!bar.OutlineFull || PartOf(i) >= 0.999f) Shapes.Edge(draw, Figure(i), new Vector2(left.X + i * (height + gap) + inset, left.Y + inset), side, bar.OutlineColor, around * 2);
                    draw.PopClipRect();
                }

                for (var i = 0; i < count; i++)
                {
                    var box = new Vector2(left.X + i * (height + gap), left.Y);
                    var min = box + new Vector2(inset);
                    var figure = Figure(i);

                    // Tranche de la forme, de bas en haut (0 à 1).
                    void Slice(float from, float to, Func<float, Vector4> color, bool textured = true, bool banded = false)
                    {
                        (from, to) = (Math.Clamp(from, 0, 1), Math.Clamp(to, 0, 1));
                        if (to <= from) return;
                        var top = to >= 1 ? box.Y : min.Y + side * (1 - to);
                        var bottom = from <= 0 ? box.Y + height : min.Y + side * (1 - from);
                        draw.PushClipRect(new Vector2(box.X, top), new Vector2(box.X + height, bottom), true);
                        // Une ou deux formes pour tout un dégradé : des colonnes de 2 pixels, sinon ses couleurs se mélangent.
                        if (banded && count <= 2)
                            for (var x = box.X; x < box.X + height; x += 2)
                            {
                                var tint = color(x + 1);
                                draw.PushClipRect(new Vector2(x, top), new Vector2(x + 2, bottom), true);
                                Shapes.Fill(draw, figure, min, side, _ => tint, wrap);
                                draw.PopClipRect();
                            }
                        else Shapes.Fill(draw, figure, min, side, color, textured ? wrap : null);
                        draw.PopClipRect();
                    }

                    Slice(0, 1, _ => backColor, false);
                    var part = PartOf(i);
                    var current = bar.PartialDim && part < 0.999f && !darkArts;
                    var cellColor = i < paintedColors.Length ? paintedColors[i]
                        : bar.SegmentColorsOn ? i < bar.SegmentColors.Count ? bar.SegmentColors[i] : bar.Color
                        : current ? bar.PartialColor : fillColor;
                    if (blend != null && !bar.SegmentColorsOn && !current) Slice(0, part, x => BlendAt(blend, (x - left.X) / inner), true, true);
                    else Slice(0, part, _ => cellColor);

                    if (i == progSegment && progPart > 0) Slice(0, progPart, _ => fillColor with { W = fillColor.W * Math.Clamp(bar.PolyProgressOpacity, 5, 90) / 100f });
                    Slice(0, overFraction * count - i, _ => bar.OverflowColor, false);

                    // Sort en cours : ce qu'il va dépenser et rendre, en transparence.
                    var ghost = fillColor with { W = fillColor.W * Math.Clamp(bar.PreviewOpacity, 5, 90) / 100f };
                    if (costFraction > 0)
                    {
                        Slice((fraction - costFraction) * count - i, fraction * count - i, _ => backColor, false);
                        Slice((fraction - costFraction) * count - i, fraction * count - i, _ => ghost, false);
                    }

                    if (gainFraction > 0) Slice(fraction * count - i, (fraction + gainFraction) * count - i, _ => ghost, false);
                }
            }

            TextLayer.Add(() =>
            {
            var draw = ImGui.GetWindowDrawList();
            {
                var pad = 4 * scale;
                // Le texte peut déborder de la barre s'il est décalé.
                draw.PushClipRect(left - new Vector2(60 * scale), end + new Vector2(60 * scale), false);

                void Write(string value, int align, int dx, int dy, Vector4 color, string face, int points, int edgeWidth, Vector4 edge)
                {
                    using var own = fonts.Push(face, GameFontFamily.Axis, Math.Max(8, points) * textScale, Config.ExpresswayPath);
                    var measured = ImGui.CalcTextSize(value);
                    var x = align switch
                    {
                        0 => left.X + (end.X - left.X - measured.X) / 2,
                        2 => end.X - pad - measured.X,
                        _ => left.X + pad,
                    };
                    var at = new Vector2(x + dx * scale, origin.Y + (height - measured.Y) / 2 + dy * scale);
                    if (edgeWidth > 0)
                    {
                        var outline = ImGui.GetColorU32(edge);
                        var w = edgeWidth * Math.Max(1, MathF.Round(scale));
                        foreach (var o in new[] { new Vector2(-1, 0), new Vector2(1, 0), new Vector2(0, -1), new Vector2(0, 1), new Vector2(-1, -1), new Vector2(1, -1), new Vector2(-1, 1), new Vector2(1, 1) })
                            draw.AddText(at + o * w, outline, value);
                    }

                    draw.AddText(at, ImGui.GetColorU32(color), value);
                }

                if (bar.ShowName && label.Length > 0) Write(label, bar.NameAlign, bar.NameX, bar.NameY, bar.TextColor, bar.TextFont, bar.TextSize, bar.TextOutline ? bar.TextOutlineWidth : 0, bar.TextOutlineColor);
                if (bar.ShowTime && time.Length > 0) Write(time, bar.TimeAlign, bar.TimeX, bar.TimeY, bar.TimeColor, bar.TimeFont ?? bar.TextFont, bar.TimeSize ?? bar.TextSize, bar.TimeOutline ?? bar.TextOutline ? bar.TimeOutlineWidth ?? bar.TextOutlineWidth : 0, bar.TimeOutlineColor ?? bar.TextOutlineColor);

                draw.PopClipRect();
            }
            });

            // Déverrouillé : la barre se déplace à la souris.
            if (!Config.Locked)
            {
                ImGui.SetCursorScreenPos(origin);
                ImGui.InvisibleButton($"##drag{bar.Key}", size);
                if (ImGui.IsItemHovered() || ImGui.IsItemActive()) Mark?.Invoke(bar, origin, size);
                Overlay.RightClick(() => plugin.Settings.Focus(bar));
                if (ImGui.IsItemActive() && ImGui.IsMouseDragging(ImGuiMouseButton.Left)) {
                    if (following) bar.FollowOffset += ImGui.GetIO().MouseDelta;
                    else
                    {
                        // Position libre accumulée, puis le centre de la barre s'aimante aux traits de la grille (comme les groupes).
                        if (dragBar != bar.Key) { dragBar = bar.Key; dragRaw = bar.Position + ImGui.GetMouseDragDelta(ImGuiMouseButton.Left); }
                        else dragRaw += ImGui.GetIO().MouseDelta;
                        bar.Position = Config.SnapToGrid ? Overlay.SnapToGrid(dragRaw, size, Config.GridSize) : dragRaw;
                    }
                }
                if (ImGui.IsItemDeactivated()) { dragBar = null; plugin.Save(); }
            }
        }

        ImGui.End();
        ImGui.PopStyleVar(3);
    }

    // Couleur d'un dégradé à une place de 0 à 1.
    private static Vector4 BlendAt(Vector4[] colors, float at)
    {
        var place = Math.Clamp(at, 0, 1) * (colors.Length - 1);
        var index = Math.Min((int)place, colors.Length - 2);
        return Vector4.Lerp(colors[index], colors[index + 1], place - index);
    }

    // Remplissage en dégradé entre deux coins ; « start » et « width » : la barre entière, pour que chaque couleur garde sa place.
    private static void Blend(ImDrawListPtr draw, Vector4[] colors, Dalamud.Interface.Textures.TextureWraps.IDalamudTextureWrap? texture, Vector2 min, Vector2 max, float start, float width, (Vector2 Min, Vector2 Max) box)
    {
        if (width <= 0) return;
        Vector4 At(float x) => BlendAt(colors, (x - start) / width);

        if (Looks.Painting && !Looks.Soft)
        {
            // Un seul coup de pinceau, puis chaque sommet prend la couleur de sa place.
            var first = draw.VtxBuffer.Size;
            if (texture != null) Looks.Fill(draw, min, max, box.Min, box.Max, uint.MaxValue, texture.Handle, Vector2.Zero, Vector2.One);
            else Looks.Fill(draw, min, max, box.Min, box.Max, uint.MaxValue);
            unsafe
            {
                for (var i = first; i < draw.VtxBuffer.Size; i++) 
                {
                    var here = At(draw.VtxBuffer.Data[i].Pos.X);
                    draw.VtxBuffer.Data[i].Col = ImGui.GetColorU32(here with { W = here.W * (draw.VtxBuffer.Data[i].Col >> 24) / 255f }); // un raccord peut être adouci
                }
            }

            return;
        }

        if (texture != null || Looks.Frames > 0)
        {
            // Avec une texture ou les angles du thème : de fines bandes, chacune de sa couleur.
            for (var x = min.X; x < max.X; x += 2)
            {
                var to = Math.Min(x + 2, max.X);
                var (low, high, tint) = (new Vector2(x, min.Y), new Vector2(to, max.Y), ImGui.GetColorU32(At((x + to) / 2)));
                if (texture != null) Looks.Fill(draw, low, high, box.Min, box.Max, tint, texture.Handle, new Vector2((x - start) / width, 0), new Vector2((to - start) / width, 1));
                else Looks.Fill(draw, low, high, box.Min, box.Max, tint);
            }

            return;
        }

        for (var i = 0; i < colors.Length - 1; i++)
        {
            var from = Math.Max(min.X, start + width * i / (colors.Length - 1));
            var to = Math.Min(max.X, start + width * (i + 1) / (colors.Length - 1));
            if (to <= from) continue;
            var (a, b) = (ImGui.GetColorU32(At(from)), ImGui.GetColorU32(At(to)));
            draw.AddRectFilledMultiColor(new Vector2(from, min.Y), new Vector2(to, max.Y), a, b, b, a);
        }
    }
}
