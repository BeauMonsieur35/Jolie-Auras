using System.Numerics;
using Dalamud.Game.ClientState.JobGauge.Types;
using Dalamud.Game.ClientState.JobGauge.Enums;
using Dalamud.Bindings.ImGui;
using Dalamud.Game.ClientState.Conditions;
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

    public Vector2 Position { get; set; } = new(600, 300);
    public float Width { get; set; } = 220;
    public float Height { get; set; } = 22;
    public bool ShowIcon { get; set; }
    public bool ShowName { get; set; }
    public bool ShowTime { get; set; } = true;
    // Masquer quand il n'y a rien à suivre (effet absent, action prête). Sans effet pendant le placement des barres.
    public bool HideWhenIdle { get; set; }
    public bool CombatOnly { get; set; }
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
    public bool ManaMark { get; set; }
    public int ManaMarkValue { get; set; } = 2400;
    public int ManaMarkWidth { get; set; } = 2;
    public int ManaMarkHeight { get; set; } = 100;
    public Vector4 ManaMarkColor { get; set; } = new(1f, 1f, 1f, 1f);
    public Vector4 BackColor { get; set; } = new(0x3B / 255f, 0x3B / 255f, 0x3F / 255f, 1f);
    public Vector4 TextColor { get; set; } = Vector4.One;
    // Taille du texte choisie par l'utilisateur (jamais adaptée à la barre).
    public int TextSize { get; set; } = 13;

    // Échelle de la barre en % : taille, icône, bordure, séparations. Le texte ne change pas.
    public int Scale { get; set; } = 100;

    // Bordure.
    public bool Border { get; set; } = true;
    public float BorderWidth { get; set; } = 1;
    public Vector4 BorderColor { get; set; } = new(0, 0, 0, 0.9f);

    // Barre continue, ou par segments (une case par part de la ressource, colorée quand elle est possédée).
    public bool Segmented { get; set; }
    // Cases fusionnées : collées, avec un trait noir entre chaque case et une seule bordure autour (sinon cases séparées, chacune avec sa bordure).
    public bool SegmentMerged { get; set; }
    // Chevalier noir, barre de mana : trois cases de 3000 PM (le coût d'un sort) sur toute la largeur.
    public bool DrkSegments { get; set; }
    public int SegmentCount { get; set; } = 5;
    public float SegmentGap { get; set; } = 2;
    public Vector4 EmptySegmentColor { get; set; } = new(0.12f, 0.12f, 0.14f, 0.9f);
    // Couleur propre à chaque case (la case i prend la couleur i) ; sinon toutes les cases ont la couleur de la barre.
    public bool SegmentColorsOn { get; set; }
    public List<Vector4> SegmentColors { get; set; } = new();
    public List<Vector4> SegmentAltColors { get; set; } = new();
    // Barre de cartes : couleur de chaque carte (type de carte du jeu).
    public Dictionary<int, Vector4> CardColors { get; set; } = new();
    public bool TarotCards { get; set; }
    public bool TarotArt { get; set; }
    public bool TarotFlip { get; set; } = true;

    // Segmentation d'une barre continue : de simples traits, sans couper le remplissage.
    public bool Split { get; set; }
    public int SplitCount { get; set; } = 4;
    public float SplitWidth { get; set; } = 1;
    public Vector4 SplitColor { get; set; } = new(0, 0, 0, 0.6f);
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
    public Vector4 TimeColor { get; set; } = Vector4.One;
    public string TextFont { get; set; } = "Axis";
    public bool TextOutline { get; set; } = true;
    public Vector4 TextOutlineColor { get; set; } = new(0, 0, 0, 1);
    public int TextOutlineWidth { get; set; } = 1;

    public static List<TrackerBar> CopyAll(IEnumerable<TrackerBar> source) => source.Select(b => new TrackerBar
    {
        Name = b.Name, Enabled = b.Enabled, JobId = b.JobId, Source = b.Source, Kind = b.Kind, Id = b.Id, GaugeId = b.GaugeId,
        Position = b.Position, Width = b.Width, Height = b.Height, ShowIcon = b.ShowIcon, ShowName = b.ShowName,
        ShowTime = b.ShowTime, HideWhenIdle = b.HideWhenIdle, CombatOnly = b.CombatOnly, Reverse = b.Reverse, ShowReady = b.ShowReady, ReadyText = b.ReadyText, ReadyColor = b.ReadyColor,
        Color = b.Color, AltColor = b.AltColor, CostPreview = b.CostPreview, LucidPreview = b.LucidPreview, PreviewOpacity = b.PreviewOpacity, PolyProgress = b.PolyProgress, PolyProgressOpacity = b.PolyProgressOpacity, HeartsColorOn = b.HeartsColorOn, HeartsColor = b.HeartsColor, DarkArtsColorOn = b.DarkArtsColorOn, DarkArtsColor = b.DarkArtsColor, ManaMark = b.ManaMark, ManaMarkValue = b.ManaMarkValue, ManaMarkWidth = b.ManaMarkWidth, ManaMarkHeight = b.ManaMarkHeight, ManaMarkColor = b.ManaMarkColor, BackColor = b.BackColor, TextColor = b.TextColor, TextSize = b.TextSize, Scale = b.Scale,
        Border = b.Border, BorderWidth = b.BorderWidth, BorderColor = b.BorderColor,
        DrkSegments = b.DrkSegments, Segmented = b.Segmented, SegmentMerged = b.SegmentMerged, SegmentCount = b.SegmentCount, SegmentGap = b.SegmentGap, EmptySegmentColor = b.EmptySegmentColor, SegmentColorsOn = b.SegmentColorsOn, SegmentColors = b.SegmentColors.ToList(), SegmentAltColors = b.SegmentAltColors.ToList(), CardColors = new Dictionary<int, Vector4>(b.CardColors), TarotCards = b.TarotCards, TarotArt = b.TarotArt, TarotFlip = b.TarotFlip,
        Split = b.Split, SplitCount = b.SplitCount, SplitWidth = b.SplitWidth, SplitColor = b.SplitColor, PartialDim = b.PartialDim, PartialColor = b.PartialColor,
        MaxDuration = b.MaxDuration, TextFormat = b.TextFormat, Texture = b.Texture, FollowGroup = b.FollowGroup, FollowAbove = b.FollowAbove, FollowGap = b.FollowGap, FollowBar = b.FollowBar, BarSide = b.BarSide, FollowOffset = b.FollowOffset, Overflow = b.Overflow, OverflowColor = b.OverflowColor, Smooth = b.Smooth,
        Rules = b.Rules.Select(r => new ColorRule { Type = r.Type, Percent = r.Percent, UseValue = r.UseValue, Value = r.Value, BuffId = r.BuffId, OnTarget = r.OnTarget, Color = r.Color }).ToList(),
        NameAlign = b.NameAlign, NameX = b.NameX, NameY = b.NameY, TimeAlign = b.TimeAlign, TimeX = b.TimeX, TimeY = b.TimeY, TimeColor = b.TimeColor, TextFont = b.TextFont, TextOutline = b.TextOutline, TextOutlineColor = b.TextOutlineColor, TextOutlineWidth = b.TextOutlineWidth,
    }).ToList();
}

// Dessin des barres de suivi.
public sealed class BarsOverlay : IDisposable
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

    public void Dispose() => fonts.Dispose();

    private Config Config => plugin.Config;

    private Guid? dragBar;
    private Vector2 dragRaw;

    // Grille centrée sur l'écran : le centre de la barre s'aimante aux traits.
    private Vector2 SnapToGrid(Vector2 pos, Vector2 size)
    {
        var screen = ImGui.GetMainViewport().Size;
        var step = Math.Max(10, Config.GridSize);
        var threshold = 10 * ImGuiHelpers.GlobalScale;

        float Snap(float center, float middle)
        {
            var line = middle + MathF.Round((center - middle) / step) * step;
            return MathF.Abs(center - line) <= threshold ? line : center;
        }

        var center = pos + size / 2;
        return new Vector2(Snap(center.X, screen.X / 2), Snap(center.Y, screen.Y / 2)) - size / 2;
    }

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

    // Animation de retournement des cartes : une carte qui arrive se retourne face visible, une carte jouée se retourne face cachée avant de disparaître.
    private const double FlipSeconds = 0.35;
    private sealed class CardAnim
    {
        public int Type;
        public double EnterStart;
        public double LeaveStart = -1;
    }
    private readonly Dictionary<TrackerBar, List<CardAnim>> cardAnims = new();

    private List<CardAnim> TarotAnim(TrackerBar bar, List<int> present)
    {
        var now = ImGui.GetTime();
        var fresh = !cardAnims.TryGetValue(bar, out var list);
        if (fresh || list == null) { list = new List<CardAnim>(); cardAnims[bar] = list; fresh = true; }
        if (!bar.TarotFlip)
        {
            list.Clear();
            foreach (var type in present) list.Add(new CardAnim { Type = type, EnterStart = -100 });
            return list;
        }

        foreach (var a in list)
            if (a.LeaveStart < 0 && !present.Contains(a.Type)) a.LeaveStart = now;
        foreach (var type in present)
            if (!list.Any(a => a.Type == type && a.LeaveStart < 0))
                list.Add(new CardAnim { Type = type, EnterStart = fresh ? -100 : now });
        list.RemoveAll(a => a.LeaveStart >= 0 && now - a.LeaveStart > FlipSeconds + 0.2);
        return list;
    }

    // Fausse carte de tarot dessinée : fond sombre, double cadre doré, symbole de la carte au centre, petits motifs aux coins.
    private void DrawTarot(ImDrawListPtr draw, float cellX, float top, float cellW, float h, int type, bool lit, Vector4 tint, bool art = false)
    {
        // Illustration complète de la carte, avec un cadre fin et sobre.
        if (art)
        {
            var picture = CardTexture(type, true);
            if (picture != null)
            {
                var pw = cellW; // l'illustration remplit exactement la largeur et la hauteur demandées
                var ph = h;
                var px = MathF.Round(cellX);
                var py = MathF.Round(top);
                var pa = new Vector2(px, py);
                var pb = new Vector2(px + pw, py + ph);
                var corner = MathF.Max(2, pw * 0.05f);
                draw.AddImageRounded(picture.Handle, pa, pb, Vector2.Zero, Vector2.One, 0xFFFFFFFF, corner);
                draw.AddRect(pa - new Vector2(0.5f), pb + new Vector2(0.5f), ImGui.GetColorU32(new Vector4(0.05f, 0.04f, 0.08f, 0.95f)), corner, ImDrawFlags.None, 2);
                draw.AddRect(pa + new Vector2(0.5f), pb - new Vector2(0.5f), ImGui.GetColorU32(new Vector4(0.85f, 0.72f, 0.4f, 0.9f)), corner, ImDrawFlags.None, 1);
                return;
            }
        }

        var named = h >= 56;
        var symH = named ? h * 0.68f : h;
        var w = MathF.Min(cellW, h * 0.64f);
        var x0 = MathF.Round(cellX + (cellW - w) / 2);
        var a = new Vector2(x0, top);
        var b = new Vector2(x0 + w, top + h);
        var round = MathF.Max(2, w * 0.1f);
        var line = MathF.Max(1, MathF.Round(w * 0.04f));
        var gold = lit ? new Vector4(0.9f, 0.74f, 0.35f, 1f) : new Vector4(0.45f, 0.4f, 0.3f, 0.5f);
        var dark = lit ? new Vector4(0.07f, 0.06f, 0.12f, 0.96f) : new Vector4(0.05f, 0.05f, 0.07f, 0.45f);
        draw.AddRectFilled(a, b, ImGui.GetColorU32(dark), round);
        if (lit) draw.AddRectFilled(a + new Vector2(line * 3), new Vector2(b.X - line * 3, a.Y + symH - line * 3), ImGui.GetColorU32(tint with { W = tint.W * 0.22f }), round * 0.5f);
        draw.AddRect(a, b, ImGui.GetColorU32(gold), round, ImDrawFlags.None, line);
        var pad = line * 2.5f;
        draw.AddRect(a + new Vector2(pad), b - new Vector2(pad), ImGui.GetColorU32(gold with { W = gold.W * 0.7f }), round * 0.6f, ImDrawFlags.None, 1);
        if (!lit) return;

        var c = new Vector2((a.X + b.X) / 2, a.Y + symH / 2);
        var r = MathF.Min(w * 0.3f, symH * 0.26f);
        var col = ImGui.GetColorU32(tint with { W = 1f });
        var thick = MathF.Max(1.5f, r * 0.22f);
        // Petits losanges aux quatre coins.
        var m = pad + line * 3;
        foreach (var corner in new[] { new Vector2(a.X + m, a.Y + m), new Vector2(b.X - m, a.Y + m), new Vector2(a.X + m, a.Y + symH - m), new Vector2(b.X - m, a.Y + symH - m) })
        {
            var s = MathF.Max(1.5f, w * 0.045f);
            draw.AddQuadFilled(corner + new Vector2(0, -s), corner + new Vector2(s, 0), corner + new Vector2(0, s), corner + new Vector2(-s, 0), ImGui.GetColorU32(gold));
        }
        // Dessin des symboles : coordonnées d'une carte de 100 de large, ramenées à la taille réelle.
        var k = w / 100f;
        Vector2 P(float x, float y) => c + new Vector2((x - 50) * k, (y - 67) * k);
        var back = ImGui.GetColorU32(new Vector4(dark.X * 0.78f + tint.X * 0.22f, dark.Y * 0.78f + tint.Y * 0.22f, dark.Z * 0.78f + tint.Z * 0.22f, 1f));
        void Fan(float[] pts, uint color)
        {
            // Éventail de triangles autour du premier point ; le dernier triangle referme la forme sur le deuxième point.
            for (var i = 2; i + 1 < pts.Length; i += 2)
            {
                var next = i + 2 < pts.Length ? i + 2 : 2;
                draw.AddTriangleFilled(P(pts[0], pts[1]), P(pts[i], pts[i + 1]), P(pts[next], pts[next + 1]), color);
            }
        }
        float[] Burst(int n, float r1, float r2)
        {
            var list = new List<float> { 50, 64 };
            for (var i = 0; i < n * 2; i++)
            {
                var ang = i * MathF.PI / n - MathF.PI / 2;
                var rr = i % 2 == 1 ? r2 : r1;
                list.Add(50 + MathF.Cos(ang) * rr);
                list.Add(64 + MathF.Sin(ang) * rr);
            }
            list.Add(list[2]);
            list.Add(list[3]);
            return list.ToArray();
        }
        void Rect(float x0, float y0, float x1, float y1, uint color, float rounding = 0) => draw.AddRectFilled(P(x0, y0), P(x1, y1), color, rounding * k);
        void Seg(float x0, float y0, float x1, float y1, uint color, float width) => draw.AddLine(P(x0, y0), P(x1, y1), color, MathF.Max(1, width * k));
        // Symbole : l'image de la carte, teintée, à son rapport largeur/hauteur ; sinon l'ancien dessin.
        var texture = CardTexture(type);
        if (texture != null)
        {
            var factor = type == (int)CardType.Lord || type == (int)CardType.Lady ? 0.74f : type == (int)CardType.Arrow ? 0.78f : type == (int)CardType.Bole ? 0.76f : 0.88f;
            var boxW = w * factor;
            var boxH = symH * factor;
            var ratio = MathF.Min(boxW / texture.Width, boxH / texture.Height);
            var half = new Vector2(texture.Width * ratio, texture.Height * ratio) / 2;
            draw.AddImage(texture.Handle, c - half, c + half, Vector2.Zero, Vector2.One, col);
        }
        else switch (type)
        {
            case (int)CardType.Balance: // épée
                Fan(new float[] { 50, 60, 50, 28, 57, 38, 57, 82, 43, 82, 43, 38 }, col);
                Seg(50, 38, 50, 80, back, 1.5f);
                Rect(32, 82, 68, 89, col, 3);
                Rect(46.5f, 89, 53.5f, 101, col);
                draw.AddCircleFilled(P(50, 104), 4.5f * k, col, 14);
                break;
            case (int)CardType.Spire: // bouclier magique
                Fan(new float[] { 50, 64, 50, 30, 75, 40, 75, 64, 73, 78, 65, 90, 50, 100, 35, 90, 27, 78, 25, 64, 25, 40 }, col);
                Fan(new float[] { 50, 64, 50, 46, 54, 60, 68, 64, 54, 68, 50, 82, 46, 68, 32, 64, 46, 60 }, back);
                break;
            case (int)CardType.Spear: // arc large, flèche vers le haut, corde en V, petites étoiles
            {
                var light = ImGui.GetColorU32(new Vector4(tint.X * 0.4f + 0.6f, tint.Y * 0.4f + 0.6f, tint.Z * 0.4f + 0.6f, 1f));
                var prevBow = P(22, 72);
                var prevStripe = P(22, 70);
                for (var i = 1; i <= 20; i++)
                {
                    var t = i / 20f;
                    var bx = (1 - t) * (1 - t) * 22 + 2 * (1 - t) * t * 50 + t * t * 78;
                    var by = (1 - t) * (1 - t) * 72 + 2 * (1 - t) * t * 36 + t * t * 72;
                    var nextBow = P(bx, by);
                    var nextStripe = P(bx, by - 1.5f);
                    // Le milieu de l'arc est plus épais que les pointes.
                    draw.AddLine(prevBow, nextBow, col, MathF.Max(1.5f, (3 + 5 * MathF.Sin(t * MathF.PI)) * k));
                    draw.AddLine(prevStripe, nextStripe, light, MathF.Max(1f, 1.2f * k));
                    prevBow = nextBow;
                    prevStripe = nextStripe;
                }
                Seg(22, 72, 50, 100, col, 1.8f);
                Seg(50, 100, 78, 72, col, 1.8f);
                Seg(50, 36, 50, 100, col, 2.4f);
                draw.AddTriangleFilled(P(50, 24), P(42, 38), P(58, 38), col);
                Seg(50, 98, 44, 92, col, 2.2f);
                Seg(50, 98, 56, 92, col, 2.2f);
                Seg(50, 104, 44, 98, col, 2.2f);
                Seg(50, 104, 56, 98, col, 2.2f);
                void Sparkle(float sx, float sy, float s) => Fan(new float[] { sx, sy, sx, sy - s, sx + s * 0.28f, sy - s * 0.28f, sx + s, sy, sx + s * 0.28f, sy + s * 0.28f, sx, sy + s, sx - s * 0.28f, sy + s * 0.28f, sx - s, sy, sx - s * 0.28f, sy - s * 0.28f }, light);
                Sparkle(30, 42, 5);
                Sparkle(72, 40, 4);
                Sparkle(27, 94, 4);
                Sparkle(75, 96, 5);
                Sparkle(63, 84, 3.5f);
                break;
            }
            case (int)CardType.Bole: // rempart
                Rect(24, 44, 37, 58, col);
                Rect(43.5f, 44, 56.5f, 58, col);
                Rect(63, 44, 76, 58, col);
                Rect(24, 58, 76, 100, col);
                Rect(42, 82, 58, 100, back);
                draw.AddCircleFilled(P(50, 82), 8 * k, back, 14);
                break;
            case (int)CardType.Lady: // caducée ailé : boule, ailes, bâton, deux serpents entrelacés
            {
                Seg(50, 40, 50, 106, col, 3.5f);
                draw.AddCircleFilled(P(50, 33), 5.5f * k, col, 16);
                Rect(44, 42, 56, 46, col, 1);
                // Ailes : quatre plumes de chaque côté, de plus en plus courtes vers le bas.
                var tipsX = new[] { 12f, 10f, 15f, 22f };
                var tipsY = new[] { 38f, 46f, 54f, 62f };
                var baseY = new[] { 44f, 48f, 52f, 56f };
                for (var i = 0; i < 4; i++)
                {
                    draw.AddTriangleFilled(P(46, baseY[i]), P(46, baseY[i] + 5), P(tipsX[i], tipsY[i]), col);
                    draw.AddTriangleFilled(P(54, baseY[i]), P(54, baseY[i] + 5), P(100 - tipsX[i], tipsY[i]), col);
                }
                // Deux serpents qui s'enroulent en sens contraire autour du bâton.
                for (var side = -1; side <= 1; side += 2)
                {
                    var prevS = P(50 + side * 12, 58);
                    for (var i = 1; i <= 40; i++)
                    {
                        var t = i / 40f;
                        var next = P(50 + side * 12 * MathF.Cos(t * 4 * MathF.PI), 58 + 46 * t);
                        draw.AddLine(prevS, next, col, MathF.Max(1.5f, (4.2f - 2f * t) * k));
                        prevS = next;
                    }
                    draw.AddCircleFilled(P(50 + side * 12, 58), 3 * k, col, 10);
                }
                break;
            }
            case (int)CardType.Arrow: // nuage et vent, en traits
            {
                var lw = 3.5f;
                void Arc(float cx, float cy, float rr, float a0, float a1)
                {
                    var prevPoint = P(cx + rr * MathF.Cos(a0 * MathF.PI / 180), cy + rr * MathF.Sin(a0 * MathF.PI / 180));
                    for (var i = 1; i <= 14; i++)
                    {
                        var ang = (a0 + (a1 - a0) * i / 14f) * MathF.PI / 180;
                        var nextPoint = P(cx + rr * MathF.Cos(ang), cy + rr * MathF.Sin(ang));
                        draw.AddLine(prevPoint, nextPoint, col, MathF.Max(1.5f, lw * k));
                        prevPoint = nextPoint;
                    }
                }
                // Nuage à trois bosses.
                Seg(20, 64, 31, 64, col, lw);
                Arc(38, 60, 8, 180, 300);
                Arc(54, 48, 12, 200, 340);
                Arc(68, 56, 8, 250, 370);
                // Trois rafales qui finissent en volute.
                Seg(20, 74, 58, 74, col, lw);
                Arc(58, 69, 5, 90, -180);
                Seg(34, 84, 72, 84, col, lw);
                Arc(72, 77, 7, 90, -160);
                Seg(24, 96, 52, 96, col, lw);
                Arc(52, 102, 6, -90, 180);
                // Petites poussières.
                draw.AddCircle(P(80, 36), 4 * k, col, 12, MathF.Max(1.5f, 2.5f * k));
                draw.AddCircle(P(80, 98), 4 * k, col, 12, MathF.Max(1.5f, 2.5f * k));
                draw.AddCircleFilled(P(86, 52), 2.5f * k, col, 10);
                draw.AddCircleFilled(P(26, 78), 2.5f * k, col, 10);
                draw.AddCircleFilled(P(38, 108), 2.5f * k, col, 10);
                break;
            }
            case (int)CardType.Lord: // explosion magique
                Fan(Burst(10, 33, 16), col);
                Fan(Burst(10, 18, 9), ImGui.GetColorU32(new Vector4(1f, 0.95f, 0.81f, 1f)));
                break;
            case (int)CardType.Ewer: // explosion curative
                draw.AddCircleFilled(P(50, 64), 30 * k, ImGui.GetColorU32(tint with { W = 0.35f }), 28);
                draw.AddCircleFilled(P(50, 64), 22 * k, col, 24);
                Rect(45, 50, 55, 78, back, 2);
                Rect(36, 59, 64, 69, back, 2);
                for (var i = 0; i < 8; i++)
                {
                    var ang = i * MathF.PI / 4;
                    draw.AddCircleFilled(P(50 + MathF.Cos(ang) * 34, 64 + MathF.Sin(ang) * 34), MathF.Max(1.5f, 3.2f * k), col, 10);
                }
                break;
            default:
                draw.AddCircleFilled(c, r * 0.7f, col, 20);
                break;
        }

        // Trait doré puis nom de la carte (Expressway), même taille pour toutes les cartes, dessiné dans la couche de texte.
        if (named)
        {
            var lineY = a.Y + symH;
            draw.AddLine(new Vector2(a.X + pad * 2, lineY), new Vector2(b.X - pad * 2, lineY), ImGui.GetColorU32(gold with { W = 0.7f }), 1);
            var name = CardName(type);
            var fontSize = MathF.Max(9, w * 0.17f);
            if (name.Length > 0 && fontSize >= 7)
            {
                var centerX = c.X;
                var middleY = (lineY + b.Y - pad) / 2;
                TextLayer.Add(() =>
                {
                    var layer = ImGui.GetWindowDrawList();
                    using (fonts.Push(Fonts.Expressway, GameFontFamily.Axis, fontSize, Config.ExpresswayPath))
                    {
                        var size = ImGui.CalcTextSize(name);
                        layer.AddText(new Vector2(centerX - size.X / 2, middleY - size.Y / 2), col, name);
                    }
                });
            }
        }
    }

    private static readonly Dictionary<int, string> cardTextureNames = new()
    {
        [(int)CardType.Balance] = "balance",
        [(int)CardType.Arrow] = "fleche",
        [(int)CardType.Spire] = "tour",
        [(int)CardType.Lord] = "roi",
        [(int)CardType.Bole] = "tronc",
        [(int)CardType.Ewer] = "aiguiere",
        [(int)CardType.Spear] = "epieu",
        [(int)CardType.Lady] = "reine",
        [-1] = "dos",
    };
    private static Dalamud.Interface.Textures.TextureWraps.IDalamudTextureWrap? CardTexture(int type, bool art = false)
    {
        if (!cardTextureNames.TryGetValue(type, out var file)) return null;
        try
        {
            var wrap = Plugin.Textures.GetFromManifestResource(typeof(BarsOverlay).Assembly, $"JolieAuras.TexturesCartes.{(art ? "art_" : "")}{file}.png").GetWrapOrDefault();
            return wrap;
        }
        catch { return null; }
    }

    private static readonly Dictionary<int, string> cardNames = new();
    private static string CardName(int type)
    {
        if (cardNames.TryGetValue(type, out var cached)) return cached;
        var name = "";
        try
        {
            var known = Gauges.AstCards.FirstOrDefault(c => c.Type == type);
            if (type == (int)CardType.Lord) name = "Roi";
            else if (type == (int)CardType.Lady) name = "Reine";
            else if (known.Action != 0) name = Plugin.DataManager.GetExcelSheet<Lumina.Excel.Sheets.Action>().GetRow(known.Action).Name.ToString();
        }
        catch { name = ""; }
        cardNames[type] = name;
        return name;
    }

    // Texture intégrée au plugin (images blanches/grises, teintées par la couleur de la barre).
    public static Dalamud.Interface.Textures.TextureWraps.IDalamudTextureWrap? BarTexture(string name)
    {
        if (name.StartsWith("perso:"))
        {
            try { return Plugin.Textures.GetFromFile(Path.Combine(CustomFolder, name[6..] + ".png")).GetWrapOrDefault(); }
            catch { return null; }
        }

        if (!Textures.Contains(name)) return null;
        try
        {
            return Plugin.Textures.GetFromManifestResource(typeof(BarsOverlay).Assembly, $"JolieAuras.TexturesBarres.{name}.png").GetWrapOrDefault();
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
            if (Config.Locked && bar.CombatOnly && !Plugin.Condition[ConditionFlag.InCombat]) continue;
            DrawBar(bar, player, target, groupBox, covered);
        }
    }

    // Place d'une barre : sa position libre, collée à un groupe d'icônes (même largeur), ou collée à une autre barre (en bloc).
    private (Vector2 Origin, Vector2 Size, float Scale, float Height, bool Following) Place(TrackerBar bar, Func<Guid, (Vector2 Pos, Vector2 Size)?> groupBox, HashSet<Guid> seen)
    {
        var scale = ImGuiHelpers.GlobalScale * Math.Max(10, bar.Scale) / 100f;
        // Barre de cartes : taille fixe de base (cartes de 57 x 100) multipliée par l'échelle ; largeur et hauteur ne servent plus.
        var cardsBar = bar.TarotCards && bar.Source == BarSource.Gauge && Gauges.Find(bar.GaugeId)?.CellCards != null;
        var height = (cardsBar ? 100 : bar.Height) * scale;
        var size = new Vector2((cardsBar ? 4 * 57 + 3 * 3 : bar.Width) * scale + (bar.ShowIcon ? height : 0), height);
        var origin = ImGui.GetMainViewport().Pos + bar.Position;
        var following = false;

        if (bar.FollowGroup is { } followKey && groupBox(followKey) is { } box)
        {
            following = true;
            size.X = box.Size.X;
            var gapPx = bar.FollowGap * ImGuiHelpers.GlobalScale;
            var y = bar.FollowAbove ? box.Pos.Y - height - gapPx : box.Pos.Y + box.Size.Y + gapPx;
            origin = ImGui.GetMainViewport().Pos + new Vector2(box.Pos.X, y) + bar.FollowOffset;
        }
        else if (bar.FollowBar is { } parentKey && seen.Add(bar.Key)
                 && plugin.Bars.FirstOrDefault(b => b.Key == parentKey) is { } parent)
        {
            following = true;
            var p = Place(parent, groupBox, seen);
            var gap = bar.FollowGap * ImGuiHelpers.GlobalScale;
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
        // Ce que la barre montre : part restante (0 à 1), texte à droite, icône et nom.
        float fraction;
        string time = string.Empty;
        var idle = false;
        float gaugeMax = 0;
        bool[]? cells = null;
        int[]? cellCards = null;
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
                try { cells = def.Cells?.Invoke(Plugin.JobGauges); } catch { cells = null; }
                try { cellCards = def.CellCards?.Invoke(Plugin.JobGauges); } catch { cellCards = null; }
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
        if (bar.DarkArtsColorOn && bar.Source == BarSource.Mana && player.ClassJob.RowId == 32)
            try { darkArts = Plugin.JobGauges.Get<Dalamud.Game.ClientState.JobGauge.Types.DRKGauge>().HasDarkArts; } catch { darkArts = false; }
        if (darkArts)
        {
            fillColor = bar.DarkArtsColor;
            backColor = bar.DarkArtsColor with { W = bar.DarkArtsColor.W * 0.45f };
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
                .Replace("[valeur]", $"{curValue:0}")
                .Replace("[max]", $"{maxValue:0}")
                .Replace("[manque]", $"{Math.Max(0, maxValue - curValue):0}");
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
                    draw.AddImage(texture.Handle, origin, origin + new Vector2(height), new Vector2(0.04f), new Vector2(0.96f));
                }
                else
                {
                    draw.AddRectFilled(origin, origin + new Vector2(height), ImGui.GetColorU32(bar.BackColor));
                }

                left.X += height;
            }

            var end = origin + size;
            var inner = end.X - left.X;

            var drk = bar.DrkSegments && bar.Source == BarSource.Mana && player.ClassJob.RowId == 32;
            // Les 1000 PM au-delà de 9000 ne permettent aucun sort de plus : à 9000, la barre est pleine.
            if (drk)
            {
                fraction = Math.Clamp(fraction * maxValue / 9000f, 0, 1);
                gainFraction = Math.Clamp(gainFraction * maxValue / 9000f, 0, 1 - fraction);
            }

            if (bar.Segmented || drk || (bar.TarotCards && cellCards != null))
            {
                // Une case par part, toutes de même largeur sur la largeur réelle ; la dernière case pleine peut être partielle.
                var dynamic = bar.Source == BarSource.Gauge && gaugeMax > 0 && Gauges.Find(bar.GaugeId)?.Unit == GaugeUnit.Count;
                var count = drk ? 3 : Math.Clamp(dynamic ? (int)gaugeMax : bar.SegmentCount, 1, 30);
                var borderPx = bar.Border && bar.BorderWidth > 0 ? MathF.Max(1, MathF.Round(bar.BorderWidth * scale)) : 0;
                var gap = bar.SegmentMerged ? 0 : MathF.Max(bar.SegmentGap * scale, borderPx > 0 ? 1 : 0);
                // Cases et espaces en pixels entiers, tous identiques, l'ensemble centré : le dessin reste symétrique.
                gap = MathF.Round(gap);
                var cell = MathF.Max(1, MathF.Floor((inner - gap * (count - 1)) / count));
                var segLeft = left.X + MathF.Floor((inner - (cell * count + gap * (count - 1))) / 2);
                var full = ImGui.GetColorU32(fillColor);
                var empty = ImGui.GetColorU32(backColor);
                var cellTexture = bar.Texture.Length > 0 ? BarTexture(bar.Texture) : null;
                // Barre de cartes : seules les cartes tirées s'affichent, collées au centre ; une carte jouée disparaît et les autres se regroupent.
                var tarotMode = bar.TarotCards && cellCards != null;
                if (tarotMode)
                {
                    var present = new List<int>();
                    for (var i = 0; i < count && i < cellCards!.Length; i++)
                        if (cellCards[i] != 0 && (cells == null || (i < cells.Length && cells[i]))) present.Add(cellCards[i]);
                    var cardH = end.Y - left.Y;
                    var cardW = 57 * scale; // taille de base 57 x 100, multipliée par l'échelle de la barre
                    var cardGap = MathF.Round(MathF.Max(gap, 3 * scale));
                    var groupLeft = left.X; // alignées à gauche, comme un groupe d'icônes ; une carte jouée disparaît et les autres se regroupent
                    var shown = TarotAnim(bar, present);
                    var nowTime = ImGui.GetTime();
                    for (var k = 0; k < shown.Count; k++)
                    {
                        var anim = shown[k];
                        // Retournement : la carte se réduit à zéro en largeur, change de face au milieu, puis reprend sa largeur.
                        var leaving = anim.LeaveStart >= 0;
                        var progress = (float)Math.Clamp((nowTime - (leaving ? anim.LeaveStart : anim.EnterStart)) / FlipSeconds, 0, 1);
                        var faceUp = leaving ? progress < 0.5f : progress >= 0.5f;
                        var squeeze = MathF.Abs(MathF.Cos(progress * MathF.PI));
                        var drawW = MathF.Max(0, cardW * squeeze);
                        if (drawW < 1.5f) continue;
                        var knownCard = Gauges.AstCards.FirstOrDefault(c => c.Type == anim.Type);
                        var tint = bar.CardColors.TryGetValue(anim.Type, out var chosenTint) ? chosenTint : knownCard.Default;
                        var slotX = groupLeft + k * (cardW + cardGap);
                        DrawTarot(draw, slotX + (cardW - drawW) / 2, left.Y, drawW, cardH, faceUp ? anim.Type : -1, true, tint, true);
                    }
                }
                for (var i = 0; i < (tarotMode ? 0 : count); i++)
                {
                    var x = segLeft + i * (cell + gap);
                    draw.AddRectFilled(new Vector2(x, left.Y), new Vector2(x + cell, end.Y), empty);
                    // Jauge par cases (cartes) : chaque case est allumée ou éteinte selon sa propre carte.
                    var part = cells != null ? (i < cells.Length && cells[i] ? 1f : 0f) : Math.Clamp(fraction * count - i, 0, 1);
                    if (part > 0)
                    {
                        var cellColor = bar.PartialDim && part < 0.999f && !darkArts ? ImGui.GetColorU32(bar.PartialColor) : full;
                        if (cellCards != null && i < cellCards.Length && cellCards[i] != 0)
                        {
                            var known = Gauges.AstCards.FirstOrDefault(c => c.Type == cellCards[i]);
                            cellColor = ImGui.GetColorU32(bar.CardColors.TryGetValue(cellCards[i], out var chosenCard) ? chosenCard : known.Default);
                        }
                        else if (bar.SegmentColorsOn)
                        {
                            cellColor = ImGui.GetColorU32(i < bar.SegmentColors.Count ? bar.SegmentColors[i] : bar.Color);
                        }
                        if (cellTexture != null) draw.AddImage(cellTexture.Handle, new Vector2(x, left.Y), new Vector2(x + cell * part, end.Y), Vector2.Zero, new Vector2(part, 1), cellColor);
                        else draw.AddRectFilled(new Vector2(x, left.Y), new Vector2(x + cell * part, end.Y), cellColor);
                    }
                    if (i == progSegment && progPart > 0)
                    {
                        var ghostColor = ImGui.GetColorU32(fillColor with { W = fillColor.W * Math.Clamp(bar.PolyProgressOpacity, 5, 90) / 100f });
                        var ghostEnd = new Vector2(x + cell * progPart, end.Y);
                        if (cellTexture != null) draw.AddImage(cellTexture.Handle, new Vector2(x, left.Y), ghostEnd, Vector2.Zero, new Vector2(progPart, 1), ghostColor);
                        else draw.AddRectFilled(new Vector2(x, left.Y), ghostEnd, ghostColor);
                    }
                    var overPart = Math.Clamp(overFraction * count - i, 0, 1);
                    if (overPart > 0) draw.AddRectFilled(new Vector2(x, left.Y), new Vector2(x + cell * overPart, end.Y), ImGui.GetColorU32(bar.OverflowColor));
                    if (bar.Border && bar.BorderWidth > 0 && !bar.SegmentMerged)
                        draw.AddRect(new Vector2(x, left.Y) + new Vector2(borderPx / 2 - 0.5f), new Vector2(MathF.Round(x + cell), end.Y) - new Vector2(borderPx / 2 - 0.5f), ImGui.GetColorU32(bar.BorderColor), 0, ImDrawFlags.None, borderPx);
                }

                // Cases fusionnées : un trait entre chaque case, noir et de la même épaisseur que la bordure.
                if (bar.SegmentMerged)
                {
                    var lineColor = ImGui.GetColorU32(bar.Border ? bar.BorderColor : bar.SplitColor);
                    var lineThickness = MathF.Max(1, MathF.Round((bar.Border && bar.BorderWidth > 0 ? bar.BorderWidth : bar.SplitWidth) * scale));
                    for (var i = 1; i < count; i++)
                    {
                        var x = segLeft + i * cell;
                        draw.AddLine(new Vector2(x, left.Y), new Vector2(x, end.Y), lineColor, lineThickness);
                    }
                }
            }
            else
            {
                draw.AddRectFilled(left, end, ImGui.GetColorU32(backColor));
                if (fraction > 0)
                {
                    // Avec les traits : les parts entières restent pleines, la part en cours est plus transparente.
                    var solid = bar.PartialDim && bar.Split && bar.SplitCount > 1 && fraction < 0.999f
                        ? MathF.Floor(fraction * bar.SplitCount + 0.0001f) / bar.SplitCount : fraction;
                    var wrap = bar.Texture.Length > 0 ? BarTexture(bar.Texture) : null;
                    var solidEnd = new Vector2(left.X + inner * solid, end.Y);
                    if (solid > 0)
                    {
                        if (wrap != null) draw.AddImage(wrap.Handle, left, solidEnd, Vector2.Zero, new Vector2(solid, 1), ImGui.GetColorU32(fillColor));
                        else draw.AddRectFilled(left, solidEnd, ImGui.GetColorU32(fillColor));
                    }

                    if (fraction > solid)
                    {
                        var dim = ImGui.GetColorU32(darkArts ? fillColor : bar.PartialColor);
                        var fillEnd = new Vector2(left.X + inner * fraction, end.Y);
                        var dimStart = new Vector2(solidEnd.X, left.Y);
                        if (wrap != null) draw.AddImage(wrap.Handle, dimStart, fillEnd, new Vector2(solid, 0), new Vector2(fraction, 1), dim);
                        else draw.AddRectFilled(dimStart, fillEnd, dim);
                    }
                }
                if (progSegment >= 0 && progPart > 0 && gaugeMax > 0)
                {
                    var from = left.X + inner * fraction;
                    draw.AddRectFilled(new Vector2(from, left.Y), new Vector2(from + inner / gaugeMax * progPart, end.Y), ImGui.GetColorU32(fillColor with { W = fillColor.W * Math.Clamp(bar.PolyProgressOpacity, 5, 90) / 100f }));
                }
                // Excédent : au-delà du maximum de base, la barre se repeint de la couleur d'excédent, par-dessus.
                if (overFraction > 0) draw.AddRectFilled(left, new Vector2(left.X + inner * overFraction, end.Y), ImGui.GetColorU32(bar.OverflowColor));

                // Traits de séparation : espacés à égale distance, sans couper le remplissage.
                if (bar.Split && bar.SplitCount > 1)
                {
                    var line = ImGui.GetColorU32(bar.SplitColor);
                    // Traits pleins, de la couleur de la bordure (noire par défaut), jamais transparents.
                    var borderOn = bar.Border && bar.BorderWidth > 0;
                    var lineColor = borderOn ? bar.BorderColor : bar.SplitColor;
                    line = ImGui.GetColorU32(lineColor);
                    var thickness = Math.Max(1, (borderOn ? bar.BorderWidth : bar.SplitWidth) * scale);
                    for (var i = 1; i < Math.Min(bar.SplitCount, 60); i++)
                    {
                        var x = left.X + inner * i / bar.SplitCount;
                        draw.AddLine(new Vector2(x, left.Y), new Vector2(x, end.Y), line, thickness);
                    }
                }
            }

            // Prévisualisation pendant l'incantation : la part que le sort va dépenser (au bout du remplissage) et celle qu'il
            // va rendre (au-delà), dans la couleur de la barre, plus transparente. La vraie valeur la remplace dès qu'elle arrive.
            if (costFraction > 0 || gainFraction > 0)
            {
                var ghost = ImGui.GetColorU32(fillColor with { W = fillColor.W * Math.Clamp(bar.PreviewOpacity, 5, 90) / 100f });
                if (costFraction > 0)
                {
                    var from = MathF.Round(left.X + inner * (fraction - costFraction));
                    var to = MathF.Round(left.X + inner * fraction);
                    draw.AddRectFilled(new Vector2(from, left.Y), new Vector2(to, end.Y), ImGui.GetColorU32(backColor));
                    draw.AddRectFilled(new Vector2(from, left.Y), new Vector2(to, end.Y), ghost);
                }

                if (gainFraction > 0)
                {
                    var from = MathF.Round(left.X + inner * fraction);
                    var to = MathF.Round(left.X + inner * (fraction + gainFraction));
                    draw.AddRectFilled(new Vector2(from, left.Y), new Vector2(to, end.Y), ghost);
                }
            }

            // Mage noir : petit repère sur la barre de mana à la valeur choisie (ex. 2400 PM, de quoi lancer Désespoir/Flare…).
            if (bar.Source == BarSource.Mana && bar.ManaMark && player.ClassJob.RowId == 25 && maxValue > 0 && bar.ManaMarkValue < maxValue)
            {
                var markX = MathF.Round(left.X + inner * bar.ManaMarkValue / maxValue);
                var markWidth = MathF.Max(1, MathF.Round(bar.ManaMarkWidth * scale));
                var markHeight = (end.Y - left.Y) * Math.Clamp(bar.ManaMarkHeight, 10, 100) / 100f;
                var top = left.Y + (end.Y - left.Y - markHeight) / 2;
                draw.AddRectFilled(new Vector2(markX - markWidth / 2, top), new Vector2(markX - markWidth / 2 + markWidth, top + markHeight), ImGui.GetColorU32(bar.ManaMarkColor));
            }

            // Par segments : chaque case a sa propre bordure ; sinon une bordure autour de la barre.
            if (bar.Border && bar.BorderWidth > 0 && (!(bar.Segmented || drk || (bar.TarotCards && cellCards != null)) || bar.SegmentMerged))
            {
                // Bordure à l'intérieur de la barre, sur des pixels entiers : elle ne déborde plus sur la barre voisine.
                var edge = MathF.Max(1, MathF.Round(bar.BorderWidth * scale));
                draw.AddRect(new Vector2(MathF.Round(origin.X), MathF.Round(origin.Y)) + new Vector2(edge / 2 - 0.5f), new Vector2(MathF.Round(end.X), MathF.Round(end.Y)) - new Vector2(edge / 2 - 0.5f), ImGui.GetColorU32(bar.BorderColor), 0, ImDrawFlags.None, edge);
            }

            TextLayer.Add(() =>
            {
            var draw = ImGui.GetWindowDrawList();
            using (fonts.Push(bar.TextFont, GameFontFamily.Axis, Math.Max(8, bar.TextSize) * textScale, Config.ExpresswayPath))
            {
                var pad = 4 * scale;
                var edge = bar.TextOutline ? bar.TextOutlineColor : new Vector4(0, 0, 0, 0);
                var edgeWidth = bar.TextOutline ? bar.TextOutlineWidth : 0;
                // Le texte peut déborder de la barre s'il est décalé.
                draw.PushClipRect(left - new Vector2(60 * scale), end + new Vector2(60 * scale), false);

                void Write(string value, int align, int dx, int dy, Vector4 color)
                {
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

                if (bar.ShowName && label.Length > 0) Write(label, bar.NameAlign, bar.NameX, bar.NameY, bar.TextColor);
                if (bar.ShowTime && time.Length > 0) Write(time, bar.TimeAlign, bar.TimeX, bar.TimeY, bar.TimeColor);

                draw.PopClipRect();
            }
            });

            // Déverrouillé : la barre se déplace à la souris.
            if (!Config.Locked)
            {
                ImGui.SetCursorScreenPos(origin);
                ImGui.InvisibleButton($"##drag{bar.Key}", size);
                if (ImGui.IsItemHovered()) ImGui.SetTooltip("Glisser pour déplacer cette barre");
                if (ImGui.IsItemActive() && ImGui.IsMouseDragging(ImGuiMouseButton.Left)) {
                    if (following) bar.FollowOffset += ImGui.GetIO().MouseDelta;
                    else
                    {
                        // Position libre accumulée, puis le centre de la barre s'aimante aux traits de la grille (comme les groupes).
                        if (dragBar != bar.Key) { dragBar = bar.Key; dragRaw = bar.Position + ImGui.GetMouseDragDelta(ImGuiMouseButton.Left); }
                        else dragRaw += ImGui.GetIO().MouseDelta;
                        bar.Position = Config.SnapToGrid ? SnapToGrid(dragRaw, size) : dragRaw;
                    }
                }
                if (ImGui.IsItemDeactivated()) { dragBar = null; plugin.Save(); }
            }
        }

        ImGui.End();
        ImGui.PopStyleVar(2);
    }
}
