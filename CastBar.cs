using System.Globalization;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Game.ClientState.Objects.Types;
using Dalamud.Interface.GameFonts;
using Dalamud.Interface.Textures;
using Dalamud.Interface.Utility;
using FFXIVClientStructs.FFXIV.Client.UI.Arrays;
using ActionManager = FFXIVClientStructs.FFXIV.Client.Game.ActionManager;

namespace JolieAuras;

public enum CastRuleType { TimeLeft, EffectOnMe, EffectOnTarget, Spell }

// Règle de couleur de la barre d'incantation. La première règle vraie s'applique.
public sealed class CastRule
{
    public CastRuleType Type { get; set; }
    public float Seconds { get; set; } = 1;
    // Effet ou sort choisi, reconnu à son nom : le jeu a souvent plusieurs numéros pour le même.
    public uint Id { get; set; }
    public Vector4 Color { get; set; } = new(0.9f, 0.55f, 0.15f, 1f);
}

// Réglages communs à la barre d'incantation et à la barre de GCD.
public abstract class TimerBarConfig
{
    public bool Enabled { get; set; }
    public Vector2 Position { get; set; } = new(700, 700);
    public int Width { get; set; } = 420;
    public int Height { get; set; } = 24;
    public int Alpha { get; set; } = 100;
    public bool CombatOnly { get; set; }
    public bool CalmOnly { get; set; } // seulement hors combat
    // Barre d'incantation du jeu : cachée quand la nôtre la remplace.
    public bool HideGame { get; set; } = true;

    public Vector4 Color { get; set; } = new(0.78f, 0.84f, 0.66f, 1f);
    public Vector4 BackColor { get; set; } = new(0x3B / 255f, 0x3B / 255f, 0x3F / 255f, 0.9f);
    public string Texture { get; set; } = string.Empty;
    public bool Border { get; set; } = true;
    public int BorderWidth { get; set; } = 1;
    public Vector4 BorderColor { get; set; } = new(0, 0, 0, 1);
    // La barre se vide au lieu de se remplir.
    public bool Drain { get; set; }
    // D'où part le remplissage : gauche, centre (des deux côtés à la fois) ou droite.
    public Align Origin { get; set; } = Align.Start;
    // Trait au bout du remplissage.
    public bool Spark { get; set; }
    public int SparkWidth { get; set; } = 2;
    public Vector4 SparkColor { get; set; } = Vector4.One;

    public bool ShowIcon { get; set; } = true;
    public int IconSize { get; set; } = 38;
    public bool IconRight { get; set; }
    public int IconGap { get; set; } = 3;
    // Décalage par rapport à sa place contre la barre.
    public int IconX { get; set; }
    public int IconY { get; set; }
    public int IconAlpha { get; set; } = 100;
    // Bordure unie à la place du cadre du jeu.
    public bool IconBorder { get; set; }
    public int IconBorderWidth { get; set; } = 1;
    public Vector4 IconBorderColor { get; set; } = new(0, 0, 0, 1);

    public bool ShowName { get; set; } = true;
    public Align NameAlign { get; set; } = Align.Start;
    public CdText Name { get; set; } = new() { Font = Fonts.Expressway, Points = 20 };

    public bool ShowTime { get; set; } = true;
    // 0 : restant / total, 1 : restant, 2 : écoulé / total.
    public int TimeFormat { get; set; }
    public int Decimals { get; set; } = 1;
    public Align TimeAlign { get; set; } = Align.End;
    public CdText Time { get; set; } = new() { Font = Fonts.Expressway, Points = 20 };

    // Reprend tous les réglages communs d'une autre barre, sauf sa place et le fait d'être affichée.
    public void CopyFrom(TimerBarConfig other)
    {
        foreach (var setting in typeof(TimerBarConfig).GetProperties())
            if (setting.Name is not (nameof(Enabled) or nameof(Position))) setting.SetValue(this, Copy(setting.GetValue(other)));

        // Les textes sont recopiés à part : sinon les deux barres partageraient les mêmes.
        static object? Copy(object? value)
        {
            if (value is not CdText) return value;
            var copy = new CdText();
            foreach (var part in typeof(CdText).GetProperties()) part.SetValue(copy, part.GetValue(value));
            return copy;
        }
    }
}

// Barre du temps de recharge global.
public sealed class GcdBarConfig : TimerBarConfig
{
    public GcdBarConfig()
    {
        Position = new Vector2(700, 740);
        Height = 8;
        Color = new Vector4(0.96f, 0.78f, 0.28f, 1f);
        ShowIcon = false;
        IconSize = 24;
        ShowName = false;
        ShowTime = false;
    }

    // Texte écrit sur la barre (vide : « Recharge »).
    public string Text { get; set; } = string.Empty;

    // Fin du GCD où le jeu garde déjà la prochaine action en mémoire, en millisecondes : zone colorée sur le fond.
    public bool Queue { get; set; } = true;
    public int QueueMs { get; set; } = 500;
    public Vector4 QueueColor { get; set; } = new(0.86f, 0.36f, 0.36f, 1f);

    public bool HideCasting { get; set; }
    // GCD disponible : barre pleine, dans sa propre couleur, au lieu de disparaître.
    public bool ShowReady { get; set; }
    public Vector4 ReadyColor { get; set; } = new(0.35f, 0.82f, 0.45f, 1f);
}

// Barre d'incantation du joueur.
public sealed class CastBarConfig : TimerBarConfig
{
    // Fin de l'incantation où l'on peut déjà bouger sans la perdre, en millisecondes.
    public bool Slide { get; set; } = true;
    public int SlideMs { get; set; } = 500;
    public Vector4 SlideColor { get; set; } = new(0.66f, 0.66f, 0.74f, 1f);

    public bool SlideTint { get; set; } = true;
    public Vector4 SlideReached { get; set; } = new(0.35f, 0.82f, 0.45f, 1f);
    public bool RangeTint { get; set; } = true;
    public Vector4 RangeColor { get; set; } = new(0.95f, 0.55f, 0.15f, 1f);
    public bool ShowStopped { get; set; } = true;
    public Vector4 StoppedColor { get; set; } = new(0.85f, 0.22f, 0.22f, 1f);
    public List<CastRule> Rules { get; set; } = new();
}

// Barre d'incantation de la cible, à la place de celle de son cadre.
public sealed class TargetCastConfig : TimerBarConfig
{
    // Négative : pas encore placée.
    public TargetCastConfig() => Position = new Vector2(-1);

    // Aspect de départ déjà donné.
    public bool Styled { get; set; }
    public Vector4 InterruptColor { get; set; } = new(0.88f, 0.66f, 0.18f, 1f);
    public bool ShowStopped { get; set; } = true;
    public Vector4 StoppedColor { get; set; } = new(0.85f, 0.22f, 0.22f, 1f);
}

public sealed partial class Overlay
{
    private const float StoppedFor = 0.8f; // secondes d'affichage d'une incantation interrompue

    private readonly record struct Cast(byte Type, uint Id, ulong Target, float Now, float Total);

    private Cast? runningCast;
    private (Cast Cast, double At)? stoppedCast;
    private Vector2? castBarDrag, gcdBarDrag;
    private (uint Job, uint Action) castBarSample;
    private readonly InteractionCast interaction = new();
    private bool gcdOfCast;
    private float gcdBefore;

    private void DrawCastBar(IBattleChara player, List<(Vector2 Min, Vector2 Max)> covers)
    {
        var config = Config.CastBar;
        if (!config.Enabled) { runningCast = null; stoppedCast = null; return; }

        Cast? now = player.IsCasting && player.TotalCastTime > 0
            ? new Cast((byte)player.CastActionType, player.CastActionId, player.CastTargetObjectId, Math.Min(player.CurrentCastTime, player.TotalCastTime), player.TotalCastTime)
            : null;
        // Interaction (coffre, objet de quête...) : lue sur la barre du jeu.
        var other = GameCast(now != null);
        now ??= other;
        // Arrêtée bien avant la fin : interrompue. Le jeu valide déjà le sort pendant la dernière demi-seconde.
        if (now != null) stoppedCast = null;
        else if (runningCast is { } last && last.Total - last.Now > 0.6f) stoppedCast = (last, ImGui.GetTime());
        runningCast = now;

        var stopped = false;
        if (now == null && config.ShowStopped && stoppedCast is { } halted && ImGui.GetTime() - halted.At < StoppedFor)
        {
            now = halted.Cast;
            stopped = true;
        }

        if (Config.Locked)
        {
            if (now == null || (Hushed(config.CombatOnly, config.CalmOnly))) return;
        }
        // Déverrouillé : une incantation d'exemple tourne en boucle, pour placer et régler la barre.
        else now ??= new Cast(1, CastSample(player.ClassJob.RowId), player.GameObjectId, (float)(ImGui.GetTime() % 2.5), 2.5f);

        var cast = now.Value;
        var (name, icon) = CastLook(cast);
        var slide = Math.Clamp(config.SlideMs, 0, 1500) / 1000f;
        var look = new TimerLook(cast.Now, cast.Total, stopped ? "Interrompu" : name, icon, stopped ? config.StoppedColor : CastColor(config, cast, slide, player),
            // Pas de slidecast sur une interaction : bouger l'arrête.
            config.Slide && !Interaction(cast) ? Math.Clamp(1 - slide / cast.Total, 0, 1) : 1, config.SlideColor, stopped);
        DrawTimerBar("castbar", config, look, covers, ref castBarDrag);
    }

    private (ulong Who, Cast Cast)? targetCast;
    private (ulong Who, Cast Cast, double At)? targetStopped;
    private Vector2? targetCastDrag;

    private void DrawTargetCast(IGameObject? target, IBattleChara player, List<(Vector2 Min, Vector2 Max)> covers)
    {
        var config = Config.TargetCast;
        if (!config.Enabled) { targetCast = null; targetStopped = null; return; }
        PlaceTargetCast(config);
        var foe = target != null && target.Address != nint.Zero ? target as IBattleChara : null;
        var who = foe?.GameObjectId ?? 0;
        Cast? now = foe is { IsCasting: true, TotalCastTime: > 0 }
            ? new Cast((byte)foe.CastActionType, foe.CastActionId, foe.CastTargetObjectId, Math.Min(foe.CurrentCastTime, foe.TotalCastTime), foe.TotalCastTime) : null;
        // Même règle que pour ma barre ; changer de cible n'interrompt rien.
        if (now != null) targetStopped = null;
        else if (targetCast is { } last && last.Who == who && last.Cast.Total - last.Cast.Now > 0.6f) targetStopped = (who, last.Cast, ImGui.GetTime());
        targetCast = now is { } running ? (who, running) : null;

        var stopped = false;
        if (now == null && config.ShowStopped && targetStopped is { } halted && halted.Who == who && ImGui.GetTime() - halted.At < StoppedFor)
        {
            now = halted.Cast;
            stopped = true;
        }

        if (Config.Locked)
        {
            if (now == null || (Hushed(config.CombatOnly, config.CalmOnly))) return;
        }
        else now ??= new Cast(1, CastSample(player.ClassJob.RowId), 0, (float)(ImGui.GetTime() % 2.5), 2.5f);

        var cast = now.Value;
        var (name, icon) = CastLook(cast);
        var color = stopped ? config.StoppedColor : foe is { IsCasting: true, IsCastInterruptible: true } ? config.InterruptColor : config.Color;
        DrawTimerBar("castcible", config, new TimerLook(cast.Now, cast.Total, stopped ? "Interrompu" : name.Length > 0 ? name : "Incantation", icon, color, 1, default, stopped), covers, ref targetCastDrag);
    }

    // Première fois : à la place et à la taille de celle du cadre Cible, et attachée à lui.
    private void PlaceTargetCast(TargetCastConfig config)
    {
        if (config.Position != new Vector2(-1)) return;
        var scale = ImGuiHelpers.GlobalScale;
        var screen = ImGui.GetMainViewport().Size;
        var frame = Config.TargetFrame;
        // Réglages déjà copiés de ma barre : gardés.
        if (!config.Styled)
        {
            (config.Height, config.IconSize) = (Math.Clamp(frame.CastHeight, 2, 100), Math.Clamp(frame.CastHeight, 10, 300));
            config.Width = Math.Clamp(frame.Width - config.IconSize - config.IconGap, 50, 1000);
            (config.Color, config.InterruptColor, config.BackColor, config.Texture) = (frame.CastColor, frame.InterruptColor, frame.Back, frame.Texture);
            (config.Border, config.BorderWidth, config.BorderColor) = (frame.Border, frame.BorderWidth, frame.BorderColor);
            (config.IconBorder, config.IconBorderWidth, config.IconBorderColor) = (frame.Border, frame.BorderWidth, frame.BorderColor);
            (config.Name.Points, config.Time.Points) = (frame.Cast.Points, frame.CastTime.Points);
        }

        config.Styled = true;
        config.Position = frame.Enabled
            ? new Vector2(Snap(frame.Position.X), Snap(frame.Position.Y) + Snap(frame.Height * scale) + Snap(frame.CastGap * scale))
            : new Vector2(Snap((screen.X - frame.Width * scale) / 2), Snap(screen.Y * 0.2f));
        if (frame.Enabled) Attach("castcible", "cadrecible");
        linkChanged = true;
    }

    private void DrawGcdBar(IBattleChara player, List<(Vector2 Min, Vector2 Max)> covers, bool immersed)
    {
        var config = Config.GcdBar;
        if (!config.Enabled || immersed) return;
        var (now, total) = GlobalCooldown();
        var ready = total <= 0 || now >= total;
        // Un sort incanté cache la barre jusqu'à la fin de son GCD ; un nouveau GCD (temps reparti de zéro) repart à neuf.
        if (player.IsCasting) gcdOfCast = true;
        else if (ready || now < gcdBefore) gcdOfCast = false;
        gcdBefore = now;
        if (Config.Locked)
        {
            if (Hushed(config.CombatOnly, config.CalmOnly)) return;
            // Tout début du GCD : on attend de savoir si le sort s'incante, sinon la barre clignoterait.
            if (config.HideCasting && (gcdOfCast || (!ready && now < 0.15f))) return;
            if (ready && !config.ShowReady) return;
        }
        else if (ready)
        {
            // Déverrouillé : un GCD d'exemple tourne en boucle.
            (now, total) = ((float)(ImGui.GetTime() % 2.5), 2.5f);
            ready = false;
        }

        // Icône : le sort en cours d'incantation, sinon le dernier sort du GCD utilisé.
        var job = player.ClassJob.RowId;
        var spell = player.IsCasting && (byte)player.CastActionType == 1 ? player.CastActionId : lastCast.Job == job ? lastCast.Action : 0;
        if (spell == 0 && !Config.Locked) spell = CastSample(job);
        var icon = spell != 0 ? CastLook(new Cast(1, spell, 0, 0, 0)).Icon : 0;
        var look = new TimerLook(ready ? 0 : now, ready ? 0 : total, config.Text.Length > 0 ? config.Text : "Recharge", icon, ready ? config.ReadyColor : config.Color,
            config.Queue && !ready ? Math.Clamp(1 - config.QueueMs / 1000f / total, 0, 1) : 1, config.QueueColor, false);
        DrawTimerBar("gcdbar", config, look, covers, ref gcdBarDrag);
    }

    // Ce qu'une barre affiche à cet instant (Total 0 : barre pleine, sans temps).
    private readonly record struct TimerLook(float Now, float Total, string Name, uint Icon, Vector4 Color, float Zone, Vector4 ZoneColor, bool Stopped);

    // Barre, icône et textes : même dessin pour l'incantation et le GCD.
    // La barre seule, sans son icône.
    private static (Vector2 Pos, Vector2 Size) TimerSpot(TimerBarConfig config)
    {
        var scale = ImGuiHelpers.GlobalScale;
        var bar = new Vector2(MathF.Round(Math.Clamp(config.Width, 50, 1000) * scale), MathF.Round(Math.Clamp(config.Height, 2, 100) * scale));
        var icon = config.ShowIcon ? MathF.Round(Math.Clamp(config.IconSize, 10, 300) * scale) : 0;
        var gap = config.ShowIcon ? MathF.Round(config.IconGap * scale) : 0;
        var at = new Vector2(Snap(config.Position.X), Snap(config.Position.Y));
        return (at + new Vector2(config.IconRight ? 0 : icon + gap, MathF.Round((MathF.Max(bar.Y, icon) - bar.Y) / 2)), bar);
    }

    private void DrawTimerBar(string id, TimerBarConfig config, TimerLook look, List<(Vector2 Min, Vector2 Max)> covers, ref Vector2? barDrag)
    {
        using var own = Looks.Of(id switch { "castbar" => "incantation", "castcible" => "incantationcible", _ => "gcd" });
        var scale = ImGuiHelpers.GlobalScale;
        var viewport = ImGui.GetMainViewport();
        var bar = new Vector2(MathF.Round(Math.Clamp(config.Width, 50, 1000) * scale), MathF.Round(Math.Clamp(config.Height, 2, 100) * scale));
        var icon = config.ShowIcon ? MathF.Round(Math.Clamp(config.IconSize, 10, 300) * scale) : 0;
        var gap = config.ShowIcon ? MathF.Round(config.IconGap * scale) : 0;
        var size = new Vector2(bar.X + icon + gap, MathF.Max(bar.Y, icon));
        var at = viewport.Pos + new Vector2(Snap(config.Position.X), Snap(config.Position.Y));
        var min = at + new Vector2(config.IconRight ? 0 : icon + gap, MathF.Round((size.Y - bar.Y) / 2));
        var iconAt = at + new Vector2(config.IconRight ? bar.X + gap : 0, MathF.Round((size.Y - icon) / 2)) + new Vector2(config.IconX, config.IconY);
        bool Covered(Vector2 from, Vector2 box) => covers.Any(c => from.X < c.Max.X && from.X + box.X > c.Min.X && from.Y < c.Max.Y && from.Y + box.Y > c.Min.Y);
        if (Covered(min, bar) || (config.ShowIcon && Covered(iconAt, new Vector2(icon)))) return;

        ImGuiHelpers.ForceNextWindowMainViewport();
        ImGui.SetNextWindowPos(viewport.Pos, ImGuiCond.Always);
        ImGui.SetNextWindowSize(viewport.Size, ImGuiCond.Always);
        ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, Vector2.Zero);
        if (ImGui.Begin($"##jolie{id}", ImGuiWindowFlags.NoDecoration | ImGuiWindowFlags.NoBackground | ImGuiWindowFlags.NoInputs | ImGuiWindowFlags.NoSavedSettings | ImGuiWindowFlags.NoFocusOnAppearing | ImGuiWindowFlags.NoNav | ImGuiWindowFlags.NoMove | ImGuiWindowFlags.NoBringToFrontOnFocus))
        {
            ImGui.PushStyleVar(ImGuiStyleVar.Alpha, Math.Clamp(config.Alpha, 10, 100) / 100f);
            var draw = ImGui.GetWindowDrawList();
            var max = min + bar;
            var full = look.Total <= 0;
            var part = full ? 1 : Math.Clamp(look.Now / look.Total, 0, 1);
            if (config.Drain && !full) part = 1 - part;
            // La zone de slidecast est sous le remplissage : on peut bouger dès qu'il la touche.
            TimerFill(config, min, max, part, look.Color, look.Zone, look.ZoneColor, !full);

            // Dessinée après la barre : elle peut être posée dessus.
            if (config.ShowIcon && look.Icon != 0)
            {
                var picture = Plugin.Textures.GetFromGameIcon(new GameIconLookup(look.Icon)).GetWrapOrEmpty();
                var iconEnd = iconAt + new Vector2(icon);
                var tint = new Vector4(1, 1, 1, Math.Clamp(config.IconAlpha, 10, 100) / 100f);
                var framed = Config.Mask && !config.IconBorder && Looks.Icons == 0;
                var crop = framed ? 0.04f : config.IconBorder || Looks.Icons > 0 ? 0.07f : 0;
                Looks.Icon(draw, picture.Handle, iconAt, iconEnd, new Vector2(crop), new Vector2(1 - crop), ImGui.GetColorU32(tint));
                if (framed) DrawPart(iconAt, new Vector2(icon), 0, 0, tint);
                IconRim(config.IconBorder, iconAt, iconEnd, config.IconBorderWidth * scale, config.IconBorderColor);
            }

            var pad = 5 * scale;
            var room = bar.X - pad * 2;
            if (config.ShowTime && !full && !look.Stopped)
            {
                var taken = CastText(config.Time, TimerText(config, look.Now, look.Total), min, bar, pad, config.TimeAlign, null) + pad * 2;
                // Sur la même ligne : le nom s'arrête avant le temps. Centré, il garde la même marge des deux côtés.
                if (MathF.Abs(config.Name.Y - config.Time.Y) < config.Time.Points) room -= config.NameAlign == Align.Center && config.TimeAlign != Align.Center ? taken * 2 : config.NameAlign != config.TimeAlign ? taken : 0;
            }

            if (config.ShowName || look.Stopped) CastText(config.Name, look.Name, min, bar, pad, config.NameAlign, room);
            ImGui.PopStyleVar();
        }

        ImGui.End();
        ImGui.PopStyleVar();
        if (Config.Locked) return;
        // Seule la barre se tire à la souris : l'icône la suit, avec son décalage.
        var barPlace = min - viewport.Pos;
        var place = config.Position;
        DragModule(id, min, bar, barPlace, ref barDrag, p => config.Position = place + p - barPlace);
    }

    // Temps écoulé et durée du GCD en cours (0 : aucun).
    private static unsafe (float Now, float Total) GlobalCooldown()
    {
        var manager = ActionManager.Instance();
        if (manager == null) return default;
        // Même lecture que l'anneau du curseur.
        foreach (var group in new[] { 57, 58 })
        {
            var gcd = manager->GetRecastGroupDetail(group);
            if (gcd != null && Convert.ToBoolean(gcd->IsActive) && gcd->Total is > 0 and <= 5) return (gcd->Elapsed, gcd->Total);
        }

        return default;
    }

    // Fond, zone colorée en bout de barre (à partir de « zone », en début de barre si elle se vide), remplissage, trait puis bordure.
    // Tout se compte depuis le départ du remplissage ; au centre, chaque morceau est dessiné des deux côtés.
    private static void TimerFill(TimerBarConfig config, Vector2 min, Vector2 max, float part, Vector4 color, float zone, Vector4 zoneColor, bool spark)
    {
        var draw = ImGui.GetWindowDrawList();
        Looks.Ground(draw, min, max, ImGui.GetColorU32(config.BackColor));
        // Quand la barre se vide, le remplissage couvre la zone jusqu'au bout : elle se dessine par-dessus.
        if (zone < 1 && !config.Drain) Piece(zone, 1, ImGui.GetColorU32(zoneColor));
        var fill = ImGui.GetColorU32(color);
        if (part > 0) Piece(0, part, fill, BarsOverlay.BarTexture(config.Texture)?.Handle);

        if (zone < 1 && config.Drain && part > 1 - zone) Piece(0, 1 - zone, ImGui.GetColorU32(zoneColor));
        if (config.Spark && spark && part is > 0 and < 1)
        {
            var half = MathF.Max(1, config.SparkWidth * ImGuiHelpers.GlobalScale) / 2;
            if (config.Origin != Align.End) Mark(config.Origin == Align.Center ? 0.5f + part / 2 : part);
            if (config.Origin != Align.Start) Mark(config.Origin == Align.Center ? 0.5f - part / 2 : 1 - part);

            void Mark(float at)
            {
                var x = min.X + (max.X - min.X) * at;
                draw.AddRectFilled(new Vector2(MathF.Max(min.X, x - half), min.Y), new Vector2(MathF.Min(max.X, x + half), max.Y), ImGui.GetColorU32(config.SparkColor));
            }
        }

        FrameEdge(config.Border, min, max, config.BorderWidth * ImGuiHelpers.GlobalScale, config.BorderColor, list: draw);

        void Piece(float from, float to, uint ink, ImTextureID? texture = null)
        {
            switch (config.Origin)
            {
                case Align.Start: Put(from, to); break;
                case Align.End: Put(1 - to, 1 - from); break;
                case Align.Center when from <= 0: Put(0.5f - to / 2, 0.5f + to / 2); break; // d'un seul tenant, sans couture au milieu
                default: Put(0.5f - to / 2, 0.5f - from / 2); Put(0.5f + from / 2, 0.5f + to / 2); break;
            }

            void Put(float left, float right)
            {
                var (a, b) = (new Vector2(min.X + (max.X - min.X) * left, min.Y), new Vector2(min.X + (max.X - min.X) * right, max.Y));
                if (texture is { } image) Looks.Fill(draw, a, b, min, max, ink, image, new Vector2(left, 0), new Vector2(right, 1));
                else Looks.Fill(draw, a, b, min, max, ink);
            }
        }
    }

    private static string TimerText(TimerBarConfig config, float now, float total)
    {
        var decimals = "F" + Math.Clamp(config.Decimals, 0, 2);
        string Tenths(float seconds) => seconds.ToString(decimals, CultureInfo.InvariantCulture).Replace('.', ',');
        var left = Tenths(MathF.Max(0, total - now));
        return config.TimeFormat switch
        {
            1 => left,
            2 => $"{Tenths(now)} / {Tenths(total)}",
            _ => $"{left} / {Tenths(total)}",
        };
    }

    // Écrit le texte au milieu de la hauteur, coupé s'il dépasse la place donnée ; renvoie sa largeur.
    private float CastText(CdText style, string text, Vector2 min, Vector2 bar, float pad, Align align, float? room)
    {
        using var font = fonts.Push(style.Font, GameFontFamily.Axis, Math.Clamp(style.Points, 8, 80), Config.ExpresswayPath);
        if (room is { } most) text = Shorten(text, MathF.Max(0, most));
        var wide = ImGui.CalcTextSize(text);
        var place = min + new Vector2(align switch { Align.Start => pad, Align.Center => (bar.X - wide.X) / 2, _ => bar.X - pad - wide.X }, (bar.Y - wide.Y) / 2) + new Vector2(style.X, style.Y);
        Outlined(new Vector2(MathF.Round(place.X), MathF.Round(place.Y)), text, style.OutlineColor, style.Outline ? style.OutlineWidth : 0, style.Color);
        return wide.X;
    }

    private Vector4 CastColor(CastBarConfig config, Cast cast, float slide, IBattleChara player)
    {
        var target = Plugin.Objects.SearchById(cast.Target);
        var left = cast.Total - cast.Now;
        // Une fois le slidecast atteint, le sort part même si la cible s'éloigne.
        if (config.SlideTint && left <= slide) return config.SlideReached;
        if (config.RangeTint && left > slide && CastTooFar(cast, player, target)) return config.RangeColor;
        foreach (var rule in config.Rules)
        {
            var match = rule.Type switch
            {
                CastRuleType.TimeLeft => left <= rule.Seconds,
                CastRuleType.EffectOnMe => HasEffect(player, rule.Id),
                CastRuleType.EffectOnTarget => HasEffect(target as IBattleChara, rule.Id),
                _ => cast.Type == 1 && rule.Id != 0 && (cast.Id == rule.Id || ActionName(cast.Id) == ActionName(rule.Id)),
            };
            if (match) return rule.Color;
        }

        return config.Color;
    }

    private static bool CastTooFar(Cast cast, IBattleChara player, IGameObject? target)
    {
        if (cast.Type != 1 || target == null || target.GameObjectId == player.GameObjectId) return false;
        if (!Plugin.DataManager.GetExcelSheet<Lumina.Excel.Sheets.Action>().TryGetRow(cast.Id, out var row) || row.Range <= 0) return false;
        var away = new Vector2(player.Position.X - target.Position.X, player.Position.Z - target.Position.Z).Length();
        return away - player.HitboxRadius - target.HitboxRadius > row.Range;
    }

    private static bool HasEffect(IBattleChara? who, uint id)
    {
        if (who == null || id == 0) return false;
        var name = StatusName(id);
        return who.StatusList.Any(s => s.StatusId == id || (s.StatusId != 0 && name.Length > 0 && StatusName(s.StatusId) == name));
    }

    public static string StatusName(uint id) =>
        Plugin.DataManager.GetExcelSheet<Lumina.Excel.Sheets.Status>().TryGetRow(id, out var row) ? row.Name.ExtractText() : string.Empty;

    public static string ActionName(uint id) =>
        Plugin.DataManager.GetExcelSheet<Lumina.Excel.Sheets.Action>().TryGetRow(id, out var row) ? row.Name.ExtractText() : string.Empty;

    // Nom et icône de ce qui est incanté : sort, objet ou monture.
    private static (string Name, uint Icon) CastLook(Cast cast)
    {
        var data = Plugin.DataManager;
        switch (cast.Type)
        {
            case 2 when data.GetExcelSheet<Lumina.Excel.Sheets.Item>().TryGetRow(cast.Id % 1_000_000, out var item):
                return (item.Name.ExtractText(), item.Icon);
            case 3 when data.GetExcelSheet<Lumina.Excel.Sheets.EventItem>().TryGetRow(cast.Id, out var key):
                return (key.Name.ExtractText(), key.Icon);
            case 13 when data.GetExcelSheet<Lumina.Excel.Sheets.Mount>().TryGetRow(cast.Id, out var mount):
                var name = mount.Singular.ExtractText();
                return (name.Length > 0 ? char.ToUpperInvariant(name[0]) + name[1..] : "Monture", mount.Icon);
            case 1 when data.GetExcelSheet<Lumina.Excel.Sheets.Action>().TryGetRow(cast.Id, out var action):
                return (action.Name.ExtractText(), action.Icon);
            case 4 when data.GetExcelSheet<Lumina.Excel.Sheets.EventAction>().TryGetRow(cast.Id, out var act) && act.Name.ExtractText() is { Length: > 0 } label:
                return (label, act.Icon);
            default:
                return GameCastLook();
        }
    }

    private static bool Interaction(Cast cast) => cast.Type is 0 or 4;

    // Incantation affichée par la barre du jeu, même si celle-ci est masquée.
    private unsafe Cast? GameCast(bool casting)
    {
        var numbers = CastBarNumberArray.Instance();
        if (numbers == null) return null;
        return interaction.Step(ImGui.GetTime(), numbers->CompletionPercentage, numbers->TotalCastTime, numbers->Interupted, casting) is { } read
            ? new Cast(0, 0, 0, read.Now, read.Total) : null;
    }

    // Nom et icône donnés par la barre du jeu.
    private static unsafe (string Name, uint Icon) GameCastLook()
    {
        var numbers = CastBarNumberArray.Instance();
        var strings = CastBarStringArray.Instance();
        var name = strings != null && strings->CastName.HasValue ? Dalamud.Game.Text.SeStringHandling.SeString.Parse(strings->CastName.AsSpan()).TextValue.Trim() : string.Empty;
        return (name.Length > 0 ? name : "Interaction", numbers != null ? numbers->CastIconId : 0);
    }

    // Exemple : le premier sort à incanter du job, sinon Retour.
    private uint CastSample(uint job)
    {
        if (castBarSample.Job == job) return castBarSample.Action;
        var sheet = Plugin.DataManager.GetExcelSheet<Lumina.Excel.Sheets.Action>();
        var found = plugin.Data.JobActions(job).Where(a => sheet.TryGetRow(a.Id, out var row) && row.Cast100ms > 0).Select(a => a.Id).FirstOrDefault();
        castBarSample = (job, found != 0 ? found : 6);
        return castBarSample.Action;
    }
}

public sealed partial class SettingsWindow
{
    private static readonly string[] CastRuleNames = { "Temps restant inférieur à", "Effet présent sur moi", "Effet présent sur la cible", "Sort lancé" };
    private static readonly string[] CastTimes = { "Restant / total", "Restant", "Écoulé / total" };
    private string castSearch = "";

    private bool CastRuleList(CastRule rule)
    {
        var spell = rule.Type == CastRuleType.Spell;
        if (ImGui.IsWindowAppearing()) { castSearch = ""; ImGui.SetKeyboardFocusHere(); }
        ImGui.SetNextItemWidth(-1);
        ImGui.InputTextWithHint("##castsearch", "Rechercher", ref castSearch, 40);

        var job = Plugin.Objects.LocalPlayer?.ClassJob.RowId ?? 0;
        var sheet = Plugin.DataManager.GetExcelSheet<Lumina.Excel.Sheets.Action>();
        var kind = rule.Type == CastRuleType.EffectOnTarget ? Kind.Debuff : Kind.Buff;
        var found = spell
            ? plugin.Data.JobActions(job).Where(a => sheet.TryGetRow(a.Id, out var row) && row.Cast100ms > 0 && GameData.Found(a.Name, castSearch))
            : plugin.Data.SearchStatuses(kind, castSearch, job, castSearch.Length > 1);
        var changed = false;
        foreach (var result in found.DistinctBy(r => r.Name).ToList())
        {
            if (!ImGui.Selectable($"{result.Name}##{result.Id}", result.Id == rule.Id)) continue;
            rule.Id = result.Id;
            changed = true;
        }

        return changed;
    }
}
