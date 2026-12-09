using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Game.ClientState.Conditions;
using Dalamud.Game.ClientState.Objects.Types;
using Dalamud.Interface.GameFonts;
using Dalamud.Interface.Textures;
using Dalamud.Interface.Utility;

namespace JolieAuras;

// Ce que suit une barre : une action, un buff ou un débuff (voir Kind), ou une ressource du personnage.
public enum BarSource { Action, Mana, Health, Gauge }

// Barre de suivi (Expérimental) : une barre qui se vide, comme les barres de WeakAuras.
public sealed class TrackerBar
{
    public Guid Key { get; set; } = Guid.NewGuid();
    public string Name { get; set; } = string.Empty;
    public bool Enabled { get; set; } = true;
    public uint JobId { get; set; }
    public BarSource Source { get; set; } = BarSource.Action;
    public Kind Kind { get; set; } = Kind.Buff;
    public uint Id { get; set; }
    // Jauge de job suivie (voir Gauges.cs), quand la source est une jauge.
    public string GaugeId { get; set; } = string.Empty;

    public Vector2 Position { get; set; } = new(600, 300);
    public float Width { get; set; } = 220;
    public float Height { get; set; } = 22;
    public bool ShowIcon { get; set; } = true;
    public bool ShowName { get; set; } = true;
    public bool ShowTime { get; set; } = true;
    // Masquer quand il n'y a rien à suivre (effet absent, action prête). Sans effet pendant le placement des barres.
    public bool HideWhenIdle { get; set; } = true;
    public bool CombatOnly { get; set; }
    // Action à recharge : la barre s'affiche pleine, avec « Prêt », quand l'action est disponible (prête et utilisable).
    public bool ShowReady { get; set; }
    // Écrire « Prêt » dans la barre : facultatif, la couleur suffit souvent.
    public bool ReadyText { get; set; }
    public Vector4 ReadyColor { get; set; } = new(0.3f, 0.85f, 0.4f, 1f);
    // La barre se remplit au lieu de se vider.
    public bool Reverse { get; set; }
    public Vector4 Color { get; set; } = new(0.25f, 0.65f, 1f, 1f);
    public Vector4 BackColor { get; set; } = new(0.05f, 0.05f, 0.08f, 0.85f);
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
    public int SegmentCount { get; set; } = 5;
    public float SegmentGap { get; set; } = 2;
    public Vector4 EmptySegmentColor { get; set; } = new(0.12f, 0.12f, 0.14f, 0.9f);

    // Segmentation d'une barre continue : de simples traits, sans couper le remplissage.
    public bool Split { get; set; }
    public int SplitCount { get; set; } = 4;
    public float SplitWidth { get; set; } = 1;
    public Vector4 SplitColor { get; set; } = new(0, 0, 0, 0.6f);

    // Couleur selon la valeur : sous ce pourcentage restant, la barre change de couleur.
    public bool LowEnabled { get; set; }
    public int LowPercent { get; set; } = 30;
    public Vector4 LowColor { get; set; } = new(0.9f, 0.25f, 0.2f, 1f);

    // Texte libre avec des balises : [nom] [temps] [pourcent]. Vide = nom à gauche, temps à droite.
    public string TextFormat { get; set; } = string.Empty;

    // Texture du remplissage (nom d'un fichier de TexturesBarres, sans extension). Vide = uni.
    public string Texture { get; set; } = string.Empty;

    // Barre collée à un groupe d'icônes : même largeur, juste dessous ou dessus. Position (glisser) devient un décalage.
    public Guid? FollowGroup { get; set; }
    public bool FollowAbove { get; set; }
    // Espace entre la barre et le groupe d'icônes.
    public int FollowGap { get; set; }
    public Vector2 FollowOffset { get; set; }

    // Excédent d'une jauge : quand la valeur dépasse le maximum de base (ex. cartouches en plus), la part en trop est dessinée d'une autre couleur.
    public bool Overflow { get; set; }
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
        Color = b.Color, BackColor = b.BackColor, TextColor = b.TextColor, TextSize = b.TextSize, Scale = b.Scale,
        Border = b.Border, BorderWidth = b.BorderWidth, BorderColor = b.BorderColor,
        Segmented = b.Segmented, SegmentCount = b.SegmentCount, SegmentGap = b.SegmentGap, EmptySegmentColor = b.EmptySegmentColor,
        Split = b.Split, SplitCount = b.SplitCount, SplitWidth = b.SplitWidth, SplitColor = b.SplitColor,
        LowEnabled = b.LowEnabled, LowPercent = b.LowPercent, LowColor = b.LowColor, TextFormat = b.TextFormat, Texture = b.Texture, FollowGroup = b.FollowGroup, FollowAbove = b.FollowAbove, FollowGap = b.FollowGap, FollowOffset = b.FollowOffset, Overflow = b.Overflow, OverflowColor = b.OverflowColor,
        NameAlign = b.NameAlign, NameX = b.NameX, NameY = b.NameY, TimeAlign = b.TimeAlign, TimeX = b.TimeX, TimeY = b.TimeY, TimeColor = b.TimeColor, TextFont = b.TextFont, TextOutline = b.TextOutline, TextOutlineColor = b.TextOutlineColor, TextOutlineWidth = b.TextOutlineWidth,
    }).ToList();
}

// Dessin des barres de suivi.
public sealed class BarsOverlay : IDisposable
{
    private readonly Plugin plugin;
    private readonly Fonts fonts = new();
    // Durée totale d'un effet : le jeu ne la donne pas, on retient la plus longue durée restante vue depuis son apparition.
    private readonly Dictionary<Guid, float> longest = new();

    public BarsOverlay(Plugin plugin) => this.plugin = plugin;

    public void Dispose() => fonts.Dispose();

    private Config Config => plugin.Config;

    public static readonly string[] Textures = { "Lisse", "Degrade", "Satin", "Verre", "Brosse", "Raye", "Grain", "Cristal", "Carbone" };

    // Texture intégrée au plugin (images blanches/grises, teintées par la couleur de la barre).
    public static Dalamud.Interface.Textures.TextureWraps.IDalamudTextureWrap? BarTexture(string name)
    {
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

    public void Draw(IBattleChara player, IBattleChara? target, Func<Guid, (Vector2 Pos, Vector2 Size)?> groupBox)
    {
        foreach (var bar in plugin.Bars)
        {
            if (!bar.Enabled || (bar.JobId != 0 && bar.JobId != player.ClassJob.RowId)) continue;
            if (Config.Locked && bar.CombatOnly && !Plugin.Condition[ConditionFlag.InCombat]) continue;
            DrawBar(bar, player, target, groupBox);
        }
    }

    private void DrawBar(TrackerBar bar, IBattleChara player, IBattleChara? target, Func<Guid, (Vector2 Pos, Vector2 Size)?> groupBox)
    {
        // Ce que la barre montre : part restante (0 à 1), texte à droite, icône et nom.
        float fraction;
        string time = string.Empty;
        var idle = false;
        float gaugeMax = 0;
        float overFraction = 0;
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
                fraction = max > 0 ? Math.Clamp((float)current / max, 0, 1) : 0;
                time = $"{fraction * 100:0}%";
                if (label.Length == 0) label = mana ? "Mana" : "Points de vie";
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

                gaugeMax = Gauges.MaxFor(def, player.Level);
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
                iconId = state.IconId != 0 ? state.IconId : plugin.Data.IconOf(entry);
                if (label.Length == 0) label = plugin.Data.EntryName(entry);

                // Action : le temps de recharge restant. Effet : le temps restant avant qu'il disparaisse.
                var running = bar.Kind == Kind.Cooldown ? state.Remaining > 0 : state.Active;
                var remaining = running ? state.Remaining : 0;
                float total;
                if (bar.Kind == Kind.Cooldown)
                {
                    total = state.Duration;
                }
                else
                {
                    longest[bar.Key] = running ? Math.Max(longest.GetValueOrDefault(bar.Key), remaining) : 0;
                    total = longest[bar.Key];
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
        if (bar.Reverse) fraction = 1 - fraction;
        // Action disponible : pleine dans les deux sens, dans sa couleur.
        if (ready) fraction = 1;
        var fillColor = ready ? bar.ReadyColor : bar.Color;
        // Couleur d'alerte quand la part restante passe sous le seuil (et qu'il reste quelque chose à suivre).
        if (!ready && bar.LowEnabled && !idle && rawFraction * 100f < bar.LowPercent) fillColor = bar.LowColor;
        if (bar.TextFormat.Length > 0)
        {
            label = bar.TextFormat
                .Replace("[nom]", label)
                .Replace("[temps]", time)
                .Replace("[pourcent]", $"{rawFraction * 100:0}%");
        }

        var textScale = ImGuiHelpers.GlobalScale;
        // Tout suit l'échelle de la barre, sauf le texte.
        var scale = textScale * Math.Max(10, bar.Scale) / 100f;
        var height = bar.Height * scale;
        var size = new Vector2(bar.Width * scale + (bar.ShowIcon ? height : 0), height);
        var origin = ImGui.GetMainViewport().Pos + bar.Position;

        // Collée à un groupe : sa largeur, juste dessous ou dessus. Si le groupe n'est pas affiché, la barre reste à sa place.
        var following = false;
        if (bar.FollowGroup is { } followKey && groupBox(followKey) is { } box)
        {
            following = true;
            size.X = box.Size.X;
            var gapPx = bar.FollowGap * ImGuiHelpers.GlobalScale;
            var y = bar.FollowAbove ? box.Pos.Y - height - gapPx : box.Pos.Y + box.Size.Y + gapPx;
            origin = ImGui.GetMainViewport().Pos + new Vector2(box.Pos.X, y) + bar.FollowOffset;
        }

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

            if (bar.Segmented)
            {
                // Une case par part, toutes de même largeur sur la largeur réelle ; la dernière case pleine peut être partielle.
                var dynamic = bar.Source == BarSource.Gauge && gaugeMax > 0 && Gauges.Find(bar.GaugeId)?.Unit == GaugeUnit.Count;
                var count = Math.Clamp(dynamic ? (int)gaugeMax : bar.SegmentCount, 1, 30);
                var gap = bar.SegmentGap * scale;
                var cell = (inner - gap * (count - 1)) / count;
                var full = ImGui.GetColorU32(fillColor);
                var empty = ImGui.GetColorU32(bar.EmptySegmentColor);
                for (var i = 0; i < count; i++)
                {
                    var x = left.X + i * (cell + gap);
                    draw.AddRectFilled(new Vector2(x, left.Y), new Vector2(x + cell, end.Y), empty);
                    var part = Math.Clamp(fraction * count - i, 0, 1);
                    if (part > 0) draw.AddRectFilled(new Vector2(x, left.Y), new Vector2(x + cell * part, end.Y), full);
                    var overPart = Math.Clamp(overFraction * count - i, 0, 1);
                    if (overPart > 0) draw.AddRectFilled(new Vector2(x, left.Y), new Vector2(x + cell * overPart, end.Y), ImGui.GetColorU32(bar.OverflowColor));
                    if (bar.Border && bar.BorderWidth > 0)
                        draw.AddRect(new Vector2(x, left.Y), new Vector2(x + cell, end.Y), ImGui.GetColorU32(bar.BorderColor with { W = 1f }), 0, ImDrawFlags.None, Math.Max(1, bar.BorderWidth * scale));
                }
            }
            else
            {
                draw.AddRectFilled(left, end, ImGui.GetColorU32(bar.BackColor));
                if (fraction > 0)
                {
                    var fillEnd = new Vector2(left.X + inner * fraction, end.Y);
                    var wrap = bar.Texture.Length > 0 ? BarTexture(bar.Texture) : null;
                    if (wrap != null) draw.AddImage(wrap.Handle, left, fillEnd, Vector2.Zero, new Vector2(fraction, 1), ImGui.GetColorU32(fillColor));
                    else draw.AddRectFilled(left, fillEnd, ImGui.GetColorU32(fillColor));
                }
                // Excédent : au-delà du maximum de base, la barre se repeint de la couleur d'excédent, par-dessus.
                if (overFraction > 0) draw.AddRectFilled(left, new Vector2(left.X + inner * overFraction, end.Y), ImGui.GetColorU32(bar.OverflowColor));

                // Traits de séparation : espacés à égale distance, sans couper le remplissage.
                if (bar.Split && bar.SplitCount > 1)
                {
                    var line = ImGui.GetColorU32(bar.SplitColor);
                    // Traits pleins, de la couleur de la bordure (noire par défaut), jamais transparents.
                    var borderOn = bar.Border && bar.BorderWidth > 0;
                    var lineColor = borderOn ? bar.BorderColor with { W = 1f } : bar.SplitColor with { W = 1f };
                    line = ImGui.GetColorU32(lineColor);
                    var thickness = Math.Max(1, (borderOn ? bar.BorderWidth : bar.SplitWidth) * scale);
                    for (var i = 1; i < Math.Min(bar.SplitCount, 60); i++)
                    {
                        var x = left.X + inner * i / bar.SplitCount;
                        draw.AddLine(new Vector2(x, left.Y), new Vector2(x, end.Y), line, thickness);
                    }
                }
            }

            // Par segments : chaque case a sa propre bordure ; sinon une bordure autour de la barre.
            if (bar.Border && bar.BorderWidth > 0 && !bar.Segmented)
                draw.AddRect(origin, end, ImGui.GetColorU32(bar.BorderColor), 0, ImDrawFlags.None, Math.Max(1, bar.BorderWidth * scale));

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

            // Déverrouillé : la barre se déplace à la souris.
            if (!Config.Locked)
            {
                ImGui.SetCursorScreenPos(origin);
                ImGui.InvisibleButton($"##drag{bar.Key}", size);
                if (ImGui.IsItemHovered()) ImGui.SetTooltip("Glisser pour déplacer cette barre");
                if (ImGui.IsItemActive() && ImGui.IsMouseDragging(ImGuiMouseButton.Left)) {
                    if (following) bar.FollowOffset += ImGui.GetIO().MouseDelta;
                    else bar.Position += ImGui.GetIO().MouseDelta;
                }
                if (ImGui.IsItemDeactivated()) plugin.Save();
            }
        }

        ImGui.End();
        ImGui.PopStyleVar(2);
    }
}
