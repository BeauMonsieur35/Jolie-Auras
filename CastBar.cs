using System.Globalization;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Game.ClientState.Conditions;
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
            if (now == null || (config.CombatOnly && !Plugin.Condition[ConditionFlag.InCombat])) return;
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
            if (now == null || (config.CombatOnly && !Plugin.Condition[ConditionFlag.InCombat])) return;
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
            if (config.CombatOnly && !Plugin.Condition[ConditionFlag.InCombat]) return;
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
                var framed = Config.Mask && !config.IconBorder;
                var crop = framed ? 0.04f : config.IconBorder ? 0.07f : 0;
                draw.AddImage(picture.Handle, iconAt, iconEnd, new Vector2(crop), new Vector2(1 - crop), ImGui.GetColorU32(tint));
                if (framed) DrawPart(iconAt, new Vector2(icon), 0, 0, tint);
                if (config.IconBorder)
                {
                    PlateBorder(iconAt, iconEnd, config.IconBorderWidth * scale, config.IconBorderColor);
                }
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
    private static void TimerFill(TimerBarConfig config, Vector2 min, Vector2 max, float part, Vector4 color, float zone, Vector4 zoneColor, bool spark)
    {
        var draw = ImGui.GetWindowDrawList();
        draw.AddRectFilled(min, max, ImGui.GetColorU32(config.BackColor));
        // Quand la barre se vide, le remplissage couvre la zone jusqu'au bout : elle se dessine par-dessus.
        if (zone < 1 && !config.Drain) draw.AddRectFilled(new Vector2(min.X + (max.X - min.X) * zone, min.Y), max, ImGui.GetColorU32(zoneColor));
        var end = new Vector2(min.X + (max.X - min.X) * part, max.Y);
        var fill = ImGui.GetColorU32(color);
        if (part > 0)
        {
            if (config.Texture.Length > 0 && BarsOverlay.BarTexture(config.Texture) is { } texture) draw.AddImage(texture.Handle, min, end, Vector2.Zero, new Vector2(part, 1), fill);
            else draw.AddRectFilled(min, end, fill);
        }

        if (zone < 1 && config.Drain && part > 1 - zone) draw.AddRectFilled(min, new Vector2(min.X + (max.X - min.X) * (1 - zone), max.Y), ImGui.GetColorU32(zoneColor));
        if (config.Spark && spark && part is > 0 and < 1)
        {
            var half = MathF.Max(1, config.SparkWidth * ImGuiHelpers.GlobalScale) / 2;
            draw.AddRectFilled(new Vector2(MathF.Max(min.X, end.X - half), min.Y), new Vector2(MathF.Min(max.X, end.X + half), max.Y), ImGui.GetColorU32(config.SparkColor));
        }

        if (config.Border) PlateBorder(min, max, config.BorderWidth * ImGuiHelpers.GlobalScale, config.BorderColor, draw);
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

    // Onglet « Cast et GCD ».
    private void DrawCastTab()
    {
        if (!ImGui.BeginTabBar("casttabs")) return;
        var changed = false;
        if (Ui.Tab("Barre d'incantation"))
        {
            changed |= DrawCastBarOptions();
            if (Config.CastBar.Enabled && (Config.CastBar.Name.Font == Fonts.Expressway || Config.CastBar.Time.Font == Fonts.Expressway)) ExpresswayInfo();
            ImGui.EndTabItem();
        }

        if (Ui.Tab("Barre de GCD"))
        {
            changed |= DrawGcdBarOptions();
            if (Config.GcdBar.Enabled && (Config.GcdBar.Name.Font == Fonts.Expressway || Config.GcdBar.Time.Font == Fonts.Expressway)) ExpresswayInfo();
            ImGui.EndTabItem();
        }

        ImGui.EndTabBar();
        if (changed) plugin.Save();
    }

    private bool DrawCastBarOptions()
    {
        var c = Config.CastBar;
        var changed = false;

        bool Check(string label, bool value, Action<bool> set)
        {
            if (!ImGui.Checkbox(label + "##castbar", ref value)) return value;
            set(value);
            changed = true;
            return value;
        }

        void Number(string label, int value, int min, int max, Action<int> set)
        {
            if (!Slim(label + "##castbar", ref value, min, max)) return;
            set(Math.Clamp(value, min, max));
            changed = true;
        }

        void Tint(string label, Vector4 value, Action<Vector4> set)
        {
            if (!ImGui.ColorEdit4(label + "##castbar", ref value, ImGuiColorEditFlags.NoInputs | ImGuiColorEditFlags.AlphaBar)) return;
            set(value);
            changed = true;
        }

        if (!Check("Afficher ma barre d'incantation", c.Enabled, v => c.Enabled = v)) return changed;

        changed |= TimerBarLook("castbar", c);
        changed |= TimerBarIcon("castbar", c);

        if (Check("Zone de slidecast", c.Slide, v => c.Slide = v))
        {
            SubBegin();
            Tint("Couleur de la zone", c.SlideColor, v => c.SlideColor = v);
            SubEnd();
        }

        if (c.Slide || c.SlideTint) Number("Durée du slidecast (millisecondes)", c.SlideMs, 100, 1500, v => c.SlideMs = v);

        ImGui.Spacing();
        ImGui.TextUnformatted("Couleur de la barre selon la situation");
        SubBegin();
        if (Check("Slidecast atteint", c.SlideTint, v => c.SlideTint = v)) { ImGui.SameLine(); Tint("##slide", c.SlideReached, v => c.SlideReached = v); }
        if (Check("Cible hors de portée", c.RangeTint, v => c.RangeTint = v)) { ImGui.SameLine(); Tint("##range", c.RangeColor, v => c.RangeColor = v); }
        if (Check("Incantation interrompue", c.ShowStopped, v => c.ShowStopped = v)) { ImGui.SameLine(); Tint("##stopped", c.StoppedColor, v => c.StoppedColor = v); }
        changed |= DrawCastRules(c.Rules);
        SubEnd();

        changed |= TimerBarName("castbar", "Nom du sort", c);
        return TimerBarTime("castbar", c) || changed;
    }

    private bool DrawGcdBarOptions()
    {
        var c = Config.GcdBar;
        var changed = false;
        var enabled = c.Enabled;
        if (ImGui.Checkbox("Afficher la barre de GCD##gcdbar", ref enabled)) { c.Enabled = enabled; changed = true; }
        if (!c.Enabled) return changed;

        if (ImGui.Button("Copier les réglages de la barre d'incantation##gcdbar")) { c.CopyFrom(Config.CastBar); changed = true; }
        changed |= TimerBarLook("gcdbar", c);
        changed |= TimerBarIcon("gcdbar", c);
        var queue = c.Queue;
        if (ImGui.Checkbox("Zone de mise en mémoire de la prochaine action##gcdbar", ref queue)) { c.Queue = queue; changed = true; }
        if (c.Queue)
        {
            SubBegin();
            var queueColor = c.QueueColor;
            if (ImGui.ColorEdit4("Couleur de la zone##gcdbar", ref queueColor, ImGuiColorEditFlags.NoInputs | ImGuiColorEditFlags.AlphaBar)) { c.QueueColor = queueColor; changed = true; }
            var queueMs = c.QueueMs;
            if (Slim("Durée de la zone (millisecondes)##gcdbar", ref queueMs, 100, 1500)) { c.QueueMs = Math.Clamp(queueMs, 100, 1500); changed = true; }
            SubEnd();
        }

        var casting = c.HideCasting;
        if (ImGui.Checkbox("Masquer pour les sorts à incantation##gcdbar", ref casting)) { c.HideCasting = casting; changed = true; }
        var ready = c.ShowReady;
        if (ImGui.Checkbox("Rester affichée quand le GCD est prêt##gcdbar", ref ready)) { c.ShowReady = ready; changed = true; }
        if (c.ShowReady)
        {
            ImGui.SameLine();
            var color = c.ReadyColor;
            if (ImGui.ColorEdit4("##gcdready", ref color, ImGuiColorEditFlags.NoInputs | ImGuiColorEditFlags.AlphaBar)) { c.ReadyColor = color; changed = true; }
        }

        changed |= TimerBarName("gcdbar", "Texte", c);
        return TimerBarTime("gcdbar", c) || changed;
    }

    // Taille, couleurs, texture et bordure : mêmes réglages pour les deux barres.
    private bool TimerBarLook(string id, TimerBarConfig c)
    {
        var changed = false;
        ImGui.PushID(id);
        SubBegin();
        ImGui.TextDisabled("Déverrouille pour la déplacer à la souris.");
        var width = c.Width;
        if (Slim("Largeur", ref width, 50, 1000)) { c.Width = Math.Clamp(width, 50, 1000); changed = true; }
        var height = c.Height;
        if (Slim("Hauteur", ref height, 2, 100)) { c.Height = Math.Clamp(height, 2, 100); changed = true; }
        var alpha = c.Alpha;
        if (Slim("Opacité (%)", ref alpha, 10, 100)) { c.Alpha = Math.Clamp(alpha, 10, 100); changed = true; }
        var color = c.Color;
        if (ImGui.ColorEdit4("Couleur de la barre", ref color, ImGuiColorEditFlags.NoInputs | ImGuiColorEditFlags.AlphaBar)) { c.Color = color; changed = true; }
        ImGui.SameLine();
        var back = c.BackColor;
        if (ImGui.ColorEdit4("Couleur du fond", ref back, ImGuiColorEditFlags.NoInputs | ImGuiColorEditFlags.AlphaBar)) { c.BackColor = back; changed = true; }
        ImGui.SetNextItemWidth(260);
        if (ImGui.BeginCombo("Texture", c.Texture.Length == 0 ? "Unie" : c.Texture.Replace("perso:", string.Empty)))
        {
            if (ImGui.Selectable("Unie", c.Texture.Length == 0)) { c.Texture = string.Empty; changed = true; }
            foreach (var t in BarsOverlay.Textures)
                if (ImGui.Selectable(t, c.Texture == t)) { c.Texture = t; changed = true; }
            foreach (var own in BarsOverlay.CustomTextures())
                if (ImGui.Selectable($"{own} (perso)", c.Texture == "perso:" + own)) { c.Texture = "perso:" + own; changed = true; }
            ImGui.EndCombo();
        }

        var drain = c.Drain;
        if (ImGui.Checkbox("La barre se vide au lieu de se remplir", ref drain)) { c.Drain = drain; changed = true; }
        var combat = c.CombatOnly;
        if (ImGui.Checkbox("En combat seulement", ref combat)) { c.CombatOnly = combat; changed = true; }
        SubEnd();

        var border = c.Border;
        if (ImGui.Checkbox("Bordure", ref border)) { c.Border = border; changed = true; }
        if (c.Border)
        {
            SubBegin();
            var thick = c.BorderWidth;
            if (Slim("Épaisseur", ref thick, 1, 6)) { c.BorderWidth = Math.Clamp(thick, 1, 6); changed = true; }
            var borderColor = c.BorderColor;
            if (ImGui.ColorEdit4("Couleur de la bordure", ref borderColor, ImGuiColorEditFlags.NoInputs | ImGuiColorEditFlags.AlphaBar)) { c.BorderColor = borderColor; changed = true; }
            SubEnd();
        }

        var spark = c.Spark;
        if (ImGui.Checkbox("Trait au bout du remplissage", ref spark)) { c.Spark = spark; changed = true; }
        if (c.Spark)
        {
            SubBegin();
            var sparkWidth = c.SparkWidth;
            if (Slim("Épaisseur du trait", ref sparkWidth, 1, 10)) { c.SparkWidth = Math.Clamp(sparkWidth, 1, 10); changed = true; }
            var sparkColor = c.SparkColor;
            if (ImGui.ColorEdit4("Couleur du trait", ref sparkColor, ImGuiColorEditFlags.NoInputs | ImGuiColorEditFlags.AlphaBar)) { c.SparkColor = sparkColor; changed = true; }
            SubEnd();
        }

        ImGui.PopID();
        return changed;
    }

    private bool TimerBarIcon(string id, TimerBarConfig c)
    {
        var changed = false;

        bool Check(string label, bool value, Action<bool> set)
        {
            if (!ImGui.Checkbox($"{label}##{id}", ref value)) return value;
            set(value);
            changed = true;
            return value;
        }

        void Number(string label, int value, int min, int max, Action<int> set)
        {
            if (!Slim($"{label}##{id}icon", ref value, min, max)) return;
            set(Math.Clamp(value, min, max));
            changed = true;
        }

        if (Check("Icône du sort", c.ShowIcon, v => c.ShowIcon = v))
        {
            SubBegin();
            Number("Taille de l'icône", c.IconSize, 10, 300, v => c.IconSize = v);
            if (ImGui.RadioButton($"À gauche##{id}", !c.IconRight)) { c.IconRight = false; changed = true; }
            ImGui.SameLine();
            if (ImGui.RadioButton($"À droite##{id}", c.IconRight)) { c.IconRight = true; changed = true; }
            Number("Écart avec la barre", c.IconGap, 0, 100, v => c.IconGap = v);
            Number("Décalage X", c.IconX, -500, 500, v => c.IconX = v);
            Number("Décalage Y", -c.IconY, -500, 500, v => c.IconY = -v);
            Number("Opacité de l'icône (%)", c.IconAlpha, 10, 100, v => c.IconAlpha = v);
            if (Check("Bordure unie à la place du cadre du jeu", c.IconBorder, v => c.IconBorder = v))
            {
                var edge = c.IconBorderColor;
                if (ImGui.ColorEdit4($"Couleur de la bordure de l'icône##{id}", ref edge, ImGuiColorEditFlags.NoInputs | ImGuiColorEditFlags.AlphaBar)) { c.IconBorderColor = edge; changed = true; }
                Number("Épaisseur de la bordure de l'icône", c.IconBorderWidth, 1, 6, v => c.IconBorderWidth = v);
            }

            SubEnd();
        }

        return changed;
    }

    private bool TimerBarName(string id, string label, TimerBarConfig c)
    {
        var changed = false;
        var show = c.ShowName;
        if (ImGui.Checkbox($"{label}##{id}", ref show)) { c.ShowName = show; changed = true; }
        if (!c.ShowName) return changed;
        SubBegin();
        if (c is GcdBarConfig gcd)
        {
            var text = gcd.Text;
            ImGui.SetNextItemWidth(260);
            if (ImGui.InputTextWithHint($"Texte affiché##{id}", "Recharge", ref text, 60)) { gcd.Text = text; changed = true; }
        }

        var align = c.NameAlign;
        if (AlignPick($"Place du texte##{id}", ref align)) { c.NameAlign = align; changed = true; }
        SubEnd();
        return CooldownText(id + "name", c.Name, 300) || changed;
    }

    private static bool AlignPick(string label, ref Align align)
    {
        var at = Math.Max(0, Array.IndexOf(CdAlignValues, align));
        ImGui.SetNextItemWidth(260);
        if (!ImGui.Combo(label, ref at, CdAligns, CdAligns.Length)) return false;
        align = CdAlignValues[at];
        return true;
    }

    private bool TimerBarTime(string id, TimerBarConfig c)
    {
        var changed = false;
        var show = c.ShowTime;
        if (ImGui.Checkbox($"Temps##{id}", ref show)) { c.ShowTime = show; changed = true; }
        if (!c.ShowTime) return changed;
        SubBegin();
        var format = Math.Clamp(c.TimeFormat, 0, CastTimes.Length - 1);
        ImGui.SetNextItemWidth(260);
        if (ImGui.Combo($"Affichage du temps##{id}", ref format, CastTimes, CastTimes.Length)) { c.TimeFormat = format; changed = true; }
        var decimals = c.Decimals;
        if (Slim($"Chiffres après la virgule##{id}", ref decimals, 0, 2)) { c.Decimals = Math.Clamp(decimals, 0, 2); changed = true; }
        var align = c.TimeAlign;
        if (AlignPick($"Place du temps##{id}", ref align)) { c.TimeAlign = align; changed = true; }
        SubEnd();
        return CooldownText(id + "time", c.Time, 300) || changed;
    }

    // Règles ajoutées par l'utilisateur : la première vraie s'applique, l'ordre se change avec les flèches.
    private bool DrawCastRules(List<CastRule> rules)
    {
        var changed = false;
        (int At, int Move)? edit = null;
        for (var i = 0; i < rules.Count; i++)
        {
            var rule = rules[i];
            ImGui.PushID($"castrule{i}");
            var type = (int)rule.Type;
            ImGui.SetNextItemWidth(230);
            if (ImGui.Combo("##type", ref type, CastRuleNames, CastRuleNames.Length)) { rule.Type = (CastRuleType)type; rule.Id = 0; changed = true; }
            ImGui.SameLine();
            if (rule.Type == CastRuleType.TimeLeft)
            {
                var seconds = rule.Seconds;
                ImGui.SetNextItemWidth(70);
                if (ImGui.InputFloat("s##val", ref seconds, 0, 0, "%.1f")) { rule.Seconds = Math.Max(0, seconds); changed = true; }
            }
            else changed |= CastRulePick(rule);

            ImGui.SameLine();
            var color = rule.Color;
            if (ImGui.ColorEdit4("##couleur", ref color, ImGuiColorEditFlags.NoInputs | ImGuiColorEditFlags.AlphaBar)) { rule.Color = color; changed = true; }
            ImGui.SameLine();
            if (ImGui.Button("x##retirer")) edit = (i, 0);
            ImGui.SameLine();
            if (ImGui.ArrowButton("##haut", ImGuiDir.Up) && i > 0) edit = (i, -1);
            ImGui.SameLine();
            if (ImGui.ArrowButton("##bas", ImGuiDir.Down) && i < rules.Count - 1) edit = (i, 1);
            ImGui.PopID();
        }

        if (edit is { } e)
        {
            var rule = rules[e.At];
            rules.RemoveAt(e.At);
            if (e.Move != 0) rules.Insert(e.At + e.Move, rule);
            changed = true;
        }

        if (ImGui.Button("Ajouter une condition##castbar")) { rules.Add(new CastRule()); changed = true; }
        return changed;
    }

    // Choix de l'effet ou du sort : ceux du job d'abord, tout le jeu en cherchant.
    private bool CastRulePick(CastRule rule)
    {
        var spell = rule.Type == CastRuleType.Spell;
        var name = spell ? Overlay.ActionName(rule.Id) : Overlay.StatusName(rule.Id);
        ImGui.SetNextItemWidth(220);
        if (!ImGui.BeginCombo("##quoi", rule.Id == 0 ? "Choisir" : name)) return false;
        var changed = CastRuleList(rule);
        ImGui.EndCombo();
        return changed;
    }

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
