using System.Globalization;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Game.ClientState.Conditions;
using Dalamud.Game.ClientState.Objects.Types;
using Dalamud.Interface.GameFonts;
using Dalamud.Interface.Textures;
using Dalamud.Interface.Utility;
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

    public Vector4 Color { get; set; } = new(0.78f, 0.84f, 0.66f, 1f);
    public Vector4 BackColor { get; set; } = new(0x3B / 255f, 0x3B / 255f, 0x3F / 255f, 0.9f);
    public string Texture { get; set; } = string.Empty;
    public bool Border { get; set; } = true;
    public int BorderWidth { get; set; } = 1;
    public Vector4 BorderColor { get; set; } = new(0, 0, 0, 1);

    public bool ShowTime { get; set; } = true;
    // 0 : restant / total, 1 : restant, 2 : écoulé / total.
    public int TimeFormat { get; set; }
    public CdText Time { get; set; } = new() { Font = Fonts.Expressway, Points = 20 };
}

// Barre du temps de recharge global.
public sealed class GcdBarConfig : TimerBarConfig
{
    public GcdBarConfig()
    {
        Position = new Vector2(700, 740);
        Height = 8;
        Color = new Vector4(0.96f, 0.78f, 0.28f, 1f);
        ShowTime = false;
    }

    public bool HideCasting { get; set; }
    // La barre se vide au lieu de se remplir.
    public bool Drain { get; set; }
    // GCD disponible : barre pleine, dans sa propre couleur, au lieu de disparaître.
    public bool ShowReady { get; set; }
    public Vector4 ReadyColor { get; set; } = new(0.35f, 0.82f, 0.45f, 1f);
}

// Barre d'incantation du joueur.
public sealed class CastBarConfig : TimerBarConfig
{
    public bool ShowIcon { get; set; } = true;
    public int IconSize { get; set; } = 38;
    public bool IconRight { get; set; }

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

    public bool ShowName { get; set; } = true;
    public CdText Name { get; set; } = new() { Font = Fonts.Expressway, Points = 20 };
}

public sealed partial class Overlay
{
    private const float StoppedFor = 0.8f; // secondes d'affichage d'une incantation interrompue

    private readonly record struct Cast(byte Type, uint Id, ulong Target, float Now, float Total);

    private Cast? runningCast;
    private (Cast Cast, double At)? stoppedCast;
    private Vector2? castBarDrag, gcdBarDrag;
    private (uint Job, uint Action) castBarSample;

    private void DrawCastBar(IBattleChara player, List<(Vector2 Min, Vector2 Max)> covers)
    {
        var config = Config.CastBar;
        if (!config.Enabled) { runningCast = null; stoppedCast = null; return; }

        Cast? now = player.IsCasting && player.TotalCastTime > 0
            ? new Cast((byte)player.CastActionType, player.CastActionId, player.CastTargetObjectId, Math.Min(player.CurrentCastTime, player.TotalCastTime), player.TotalCastTime)
            : null;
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
        var scale = ImGuiHelpers.GlobalScale;
        var viewport = ImGui.GetMainViewport();
        var bar = new Vector2(MathF.Round(Math.Clamp(config.Width, 50, 1000) * scale), MathF.Round(Math.Clamp(config.Height, 2, 100) * scale));
        var icon = config.ShowIcon ? MathF.Round(Math.Clamp(config.IconSize, 10, 150) * scale) : 0;
        var gap = config.ShowIcon ? MathF.Round(3 * scale) : 0;
        var size = new Vector2(bar.X + icon + gap, MathF.Max(bar.Y, icon));
        var at = viewport.Pos + new Vector2(MathF.Round(config.Position.X), MathF.Round(config.Position.Y));
        if (covers.Any(c => at.X < c.Max.X && at.X + size.X > c.Min.X && at.Y < c.Max.Y && at.Y + size.Y > c.Min.Y)) return;

        ImGuiHelpers.ForceNextWindowMainViewport();
        ImGui.SetNextWindowPos(viewport.Pos, ImGuiCond.Always);
        ImGui.SetNextWindowSize(viewport.Size, ImGuiCond.Always);
        ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, Vector2.Zero);
        if (ImGui.Begin("##joliecastbar", ImGuiWindowFlags.NoDecoration | ImGuiWindowFlags.NoBackground | ImGuiWindowFlags.NoInputs | ImGuiWindowFlags.NoSavedSettings | ImGuiWindowFlags.NoFocusOnAppearing | ImGuiWindowFlags.NoNav | ImGuiWindowFlags.NoMove | ImGuiWindowFlags.NoBringToFrontOnFocus))
        {
            ImGui.PushStyleVar(ImGuiStyleVar.Alpha, Math.Clamp(config.Alpha, 10, 100) / 100f);
            var draw = ImGui.GetWindowDrawList();
            var (name, iconId) = CastLook(cast);

            if (config.ShowIcon)
            {
                var iconAt = at + new Vector2(config.IconRight ? bar.X + gap : 0, MathF.Round((size.Y - icon) / 2));
                var picture = Plugin.Textures.GetFromGameIcon(new GameIconLookup(iconId)).GetWrapOrEmpty();
                var crop = Config.Mask ? 0.04f : 0;
                draw.AddImage(picture.Handle, iconAt, iconAt + new Vector2(icon), new Vector2(crop), new Vector2(1 - crop), ImGui.GetColorU32(Vector4.One));
                if (Config.Mask) DrawPart(iconAt, new Vector2(icon), 0, 0);
            }

            var min = at + new Vector2(config.IconRight ? 0 : icon + gap, MathF.Round((size.Y - bar.Y) / 2));
            var max = min + bar;
            var part = Math.Clamp(cast.Now / cast.Total, 0, 1);
            var slide = Math.Clamp(config.SlideMs, 0, 1500) / 1000f;
            // La zone de slidecast est sous le remplissage : on peut bouger dès qu'il la touche.
            TimerFill(config, min, max, part, stopped ? config.StoppedColor : CastColor(config, cast, slide, player), config.Slide ? Math.Clamp(1 - slide / cast.Total, 0, 1) : 1, config.SlideColor);

            var pad = 5 * scale;
            var room = bar.X - pad * 2;
            if (config.ShowTime && !stopped)
            {
                room -= CastText(config.Time, TimerText(config, cast.Now, cast.Total), min, bar, pad, true, room) + pad * 2;
            }

            if (stopped) CastText(config.Name, "Interrompu", min, bar, pad, false, room);
            else if (config.ShowName) CastText(config.Name, name, min, bar, pad, false, room);
            ImGui.PopStyleVar();
        }

        ImGui.End();
        ImGui.PopStyleVar();
        if (!Config.Locked) DragModule("castbar", at, size, config.Position, ref castBarDrag, p => config.Position = p);
    }

    private void DrawGcdBar(IBattleChara player, List<(Vector2 Min, Vector2 Max)> covers, bool immersed)
    {
        var config = Config.GcdBar;
        if (!config.Enabled || immersed) return;
        var (now, total) = GlobalCooldown();
        var ready = total <= 0 || now >= total;
        if (Config.Locked)
        {
            if (config.CombatOnly && !Plugin.Condition[ConditionFlag.InCombat]) return;
            if (config.HideCasting && player.IsCasting) return;
            if (ready && !config.ShowReady) return;
        }
        else if (ready)
        {
            // Déverrouillé : un GCD d'exemple tourne en boucle.
            (now, total) = ((float)(ImGui.GetTime() % 2.5), 2.5f);
            ready = false;
        }

        var scale = ImGuiHelpers.GlobalScale;
        var viewport = ImGui.GetMainViewport();
        var size = new Vector2(MathF.Round(Math.Clamp(config.Width, 50, 1000) * scale), MathF.Round(Math.Clamp(config.Height, 2, 100) * scale));
        var at = viewport.Pos + new Vector2(MathF.Round(config.Position.X), MathF.Round(config.Position.Y));
        if (covers.Any(c => at.X < c.Max.X && at.X + size.X > c.Min.X && at.Y < c.Max.Y && at.Y + size.Y > c.Min.Y)) return;

        ImGuiHelpers.ForceNextWindowMainViewport();
        ImGui.SetNextWindowPos(viewport.Pos, ImGuiCond.Always);
        ImGui.SetNextWindowSize(viewport.Size, ImGuiCond.Always);
        ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, Vector2.Zero);
        if (ImGui.Begin("##joliegcdbar", ImGuiWindowFlags.NoDecoration | ImGuiWindowFlags.NoBackground | ImGuiWindowFlags.NoInputs | ImGuiWindowFlags.NoSavedSettings | ImGuiWindowFlags.NoFocusOnAppearing | ImGuiWindowFlags.NoNav | ImGuiWindowFlags.NoMove | ImGuiWindowFlags.NoBringToFrontOnFocus))
        {
            ImGui.PushStyleVar(ImGuiStyleVar.Alpha, Math.Clamp(config.Alpha, 10, 100) / 100f);
            var part = ready ? 1 : Math.Clamp(now / total, 0, 1);
            if (config.Drain && !ready) part = 1 - part;
            TimerFill(config, at, at + size, part, ready ? config.ReadyColor : config.Color, 1, default);
            if (config.ShowTime && !ready) CastText(config.Time, TimerText(config, now, total), at, size, 5 * scale, true, size.X);
            ImGui.PopStyleVar();
        }

        ImGui.End();
        ImGui.PopStyleVar();
        if (!Config.Locked) DragModule("gcdbar", at, size, config.Position, ref gcdBarDrag, p => config.Position = p);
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

    // Fond, zone colorée en bout de barre (à partir de « zone »), remplissage puis bordure.
    private static void TimerFill(TimerBarConfig config, Vector2 min, Vector2 max, float part, Vector4 color, float zone, Vector4 zoneColor)
    {
        var draw = ImGui.GetWindowDrawList();
        draw.AddRectFilled(min, max, ImGui.GetColorU32(config.BackColor));
        if (zone < 1) draw.AddRectFilled(new Vector2(min.X + (max.X - min.X) * zone, min.Y), max, ImGui.GetColorU32(zoneColor));
        var end = new Vector2(min.X + (max.X - min.X) * part, max.Y);
        var fill = ImGui.GetColorU32(color);
        if (part > 0)
        {
            if (config.Texture.Length > 0 && BarsOverlay.BarTexture(config.Texture) is { } texture) draw.AddImage(texture.Handle, min, end, Vector2.Zero, new Vector2(part, 1), fill);
            else draw.AddRectFilled(min, end, fill);
        }

        if (!config.Border) return;
        var thick = MathF.Max(1, MathF.Round(config.BorderWidth * ImGuiHelpers.GlobalScale));
        draw.AddRect(min - new Vector2(thick / 2), max + new Vector2(thick / 2), ImGui.GetColorU32(config.BorderColor), 0, ImDrawFlags.None, thick);
    }

    private static string Tenths(float seconds) => seconds.ToString("0.0", CultureInfo.InvariantCulture).Replace('.', ',');

    private static string TimerText(TimerBarConfig config, float now, float total)
    {
        var left = Tenths(MathF.Max(0, total - now));
        return config.TimeFormat switch
        {
            1 => left,
            2 => $"{Tenths(now)} / {Tenths(total)}",
            _ => $"{left} / {Tenths(total)}",
        };
    }

    // Écrit le texte au milieu de la hauteur, à gauche ou à droite ; donne sa largeur.
    private float CastText(CdText style, string text, Vector2 min, Vector2 bar, float pad, bool right, float room)
    {
        using var font = fonts.Push(style.Font, GameFontFamily.Axis, Math.Clamp(style.Points, 8, 80), Config.ExpresswayPath);
        if (!right) text = Shorten(text, MathF.Max(0, room));
        var wide = ImGui.CalcTextSize(text);
        var place = min + new Vector2(right ? bar.X - pad - wide.X : pad, (bar.Y - wide.Y) / 2) + new Vector2(style.X, style.Y);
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
            default:
                return ("Incantation", 0);
        }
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

        Ui.Section("Barre d'incantation");
        if (!Check("Afficher ma barre d'incantation", c.Enabled, v => c.Enabled = v)) return changed;

        changed |= TimerBarLook("castbar", c);

        if (Check("Icône du sort", c.ShowIcon, v => c.ShowIcon = v))
        {
            SubBegin();
            Number("Taille de l'icône", c.IconSize, 10, 150, v => c.IconSize = v);
            if (ImGui.RadioButton("À gauche##castbar", !c.IconRight)) { c.IconRight = false; changed = true; }
            ImGui.SameLine();
            if (ImGui.RadioButton("À droite##castbar", c.IconRight)) { c.IconRight = true; changed = true; }
            SubEnd();
        }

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

        if (Check("Nom du sort", c.ShowName, v => c.ShowName = v)) changed |= CooldownText("castname", c.Name);
        return TimerBarTime("castbar", c) || changed;
    }

    private bool DrawGcdBarOptions()
    {
        var c = Config.GcdBar;
        var changed = false;
        Ui.Section("Barre de GCD");
        var enabled = c.Enabled;
        if (ImGui.Checkbox("Afficher la barre de GCD##gcdbar", ref enabled)) { c.Enabled = enabled; changed = true; }
        if (!c.Enabled) return changed;

        changed |= TimerBarLook("gcdbar", c);
        var casting = c.HideCasting;
        if (ImGui.Checkbox("Masquer pendant une incantation##gcdbar", ref casting)) { c.HideCasting = casting; changed = true; }
        var drain = c.Drain;
        if (ImGui.Checkbox("La barre se vide au lieu de se remplir##gcdbar", ref drain)) { c.Drain = drain; changed = true; }
        var ready = c.ShowReady;
        if (ImGui.Checkbox("Rester affichée quand le GCD est prêt##gcdbar", ref ready)) { c.ShowReady = ready; changed = true; }
        if (c.ShowReady)
        {
            ImGui.SameLine();
            var color = c.ReadyColor;
            if (ImGui.ColorEdit4("##gcdready", ref color, ImGuiColorEditFlags.NoInputs | ImGuiColorEditFlags.AlphaBar)) { c.ReadyColor = color; changed = true; }
        }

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

        ImGui.PopID();
        return changed;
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
        SubEnd();
        return CooldownText(id + "time", c.Time) || changed;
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

        ImGui.EndCombo();
        return changed;
    }
}
