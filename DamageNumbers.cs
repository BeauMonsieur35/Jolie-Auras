using System.Globalization;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Game.Gui.FlyText;
using Dalamud.Game.Text.SeStringHandling;
using Dalamud.Interface.GameFonts;
using Dalamud.Interface.Textures;
using Dalamud.Interface.Utility;

namespace JolieAuras;

// Dégâts flottants (expérimental) : les chiffres des coups que tu portes, dessinés par JolieAuras au-dessus des ennemis,
// avec la police, les couleurs et l'animation choisies. Les chiffres du jeu remplacés sont cachés.
public sealed class DamageNumbers : IDisposable
{
    private sealed class Number
    {
        public uint TargetId;
        public Vector3 Position;
        public string Text = "";
        public uint Icon;
        public bool Crit;
        public bool Direct;
        public DateTime Start;
        public float Jitter;
    }

    private readonly Plugin plugin;
    private readonly Fonts fonts = new();
    private readonly List<Number> numbers = new();
    private readonly object sync = new();
    private readonly Random random = new();
    // Chiffres déjà dessinés par nous : le texte du jeu de même valeur, qui arrive juste après, est caché.
    private readonly List<(int Value, DateTime Time)> replaced = new();

    private Config Config => plugin.Config;

    public DamageNumbers(Plugin plugin)
    {
        this.plugin = plugin;
        MeterClient.Hit += OnHit;
        Plugin.FlyText.FlyTextCreated += OnGameFlyText;
    }

    public void Dispose()
    {
        MeterClient.Hit -= OnHit;
        Plugin.FlyText.FlyTextCreated -= OnGameFlyText;
        fonts.Dispose();
    }

    // Coup lu dans le jeu (fil principal) : seulement les tiens, et ceux de ton familier si demandé.
    private void OnHit(MeterHit hit)
    {
        if (!Config.FlyEnabled) return;
        var me = Plugin.Objects.LocalPlayer;
        if (me == null) return;
        var mine = hit.CasterId == me.EntityId;
        if (!mine && hit.FromPet && Config.FlyPets)
            mine = Plugin.Objects.SearchByEntityId(hit.CasterId) is Dalamud.Game.ClientState.Objects.Types.IBattleNpc npc && npc.OwnerId == me.EntityId;
        if (!mine) return;
        var auto = hit.ActionType == 1 && hit.ActionId is 7 or 8;
        if (auto && !Config.FlyAutoAttacks) return;

        var target = Plugin.Objects.SearchByEntityId(hit.TargetId);
        var icon = 0u;
        if (Config.FlyIcons && !auto && hit.ActionType == 1
            && Plugin.DataManager.GetExcelSheet<Lumina.Excel.Sheets.Action>().TryGetRow(hit.ActionId, out var action))
            icon = action.Icon;

        lock (sync)
        {
            numbers.Add(new Number
            {
                TargetId = hit.TargetId,
                Position = target?.Position ?? Vector3.Zero,
                Text = Format(hit.Damage, hit.Crit, hit.Direct),
                Icon = icon,
                Crit = hit.Crit,
                Direct = hit.Direct,
                Start = DateTime.UtcNow,
                Jitter = (float)(random.NextDouble() * 2 - 1),
            });
            if (numbers.Count > 60) numbers.RemoveAt(0);
            if (Config.FlyHideGame) replaced.Add(((int)hit.Damage, DateTime.UtcNow));
        }
    }

    private string Format(uint damage, bool crit, bool direct)
    {
        var text = Config.FlyShort && damage >= 10_000
            ? (damage >= 1_000_000 ? (damage / 1_000_000f).ToString("0.0", CultureInfo.InvariantCulture) + "M" : (damage / 1000f).ToString("0.#", CultureInfo.InvariantCulture) + "k")
            : damage.ToString("#,0", CultureInfo.GetCultureInfo("fr-FR")).Replace(' ', ' ');
        if (Config.FlyMarks)
        {
            if (crit && direct) text += "!!";
            else if (crit) text += "!";
            else if (direct) text += "*";
        }

        return text;
    }

    // Texte flottant du jeu : caché s'il correspond à un coup qu'on vient de dessiner (même valeur, moins de 3 s).
    private void OnGameFlyText(ref FlyTextKind kind, ref int val1, ref int val2, ref SeString text1, ref SeString text2,
        ref uint color, ref uint icon, ref uint damageTypeIcon, ref float yOffset, ref bool handled)
    {
        if (!Config.FlyEnabled || !Config.FlyHideGame) return;
        if (kind is not (FlyTextKind.Damage or FlyTextKind.DamageCrit or FlyTextKind.DamageDh or FlyTextKind.DamageCritDh
            or FlyTextKind.AutoAttackOrDot or FlyTextKind.AutoAttackOrDotCrit or FlyTextKind.AutoAttackOrDotDh or FlyTextKind.AutoAttackOrDotCritDh)) return;
        lock (sync)
        {
            replaced.RemoveAll(r => (DateTime.UtcNow - r.Time).TotalSeconds > 3);
            var value = val1;
            var index = replaced.FindIndex(r => r.Value == value);
            if (index < 0) return;
            replaced.RemoveAt(index);
            handled = true;
        }
    }

    public void Draw()
    {
        if (!Config.FlyEnabled) return;
        List<Number> shown;
        lock (sync)
        {
            var life = Math.Clamp(Config.FlyDuration, 3, 40) / 10f;
            numbers.RemoveAll(n => (DateTime.UtcNow - n.Start).TotalSeconds > life);
            shown = numbers.ToList();
        }

        if (shown.Count == 0 && !(Config.FlyPreview && plugin.Settings.IsOpen)) return;
        var scale = ImGuiHelpers.GlobalScale;
        var draw = ImGui.GetBackgroundDrawList();
        var size = Math.Clamp(Config.FlySize, 10, 80) * scale;
        var critSize = size * Math.Clamp(Config.FlyCritSize, 100, 250) / 100f;
        var duration = Math.Clamp(Config.FlyDuration, 3, 40) / 10f;

        // Police chargée à la plus grande taille (critiques) : les autres chiffres sont réduits, donc restent nets.
        using var font = fonts.Push(Config.FlyFont.Length > 0 ? Config.FlyFont : Fonts.Expressway, GameFontFamily.Axis, critSize, Config.ExpresswayPath);

        // Aperçu : quelques chiffres au-dessus de ta cible (ou de toi) tant que les réglages sont ouverts.
        if (Config.FlyPreview && plugin.Settings.IsOpen)
        {
            var anchor = Plugin.Targets.Target ?? Plugin.Objects.LocalPlayer;
            if (anchor != null && Plugin.GameGui.WorldToScreen(anchor.Position + new Vector3(0, Config.FlyHeight / 10f, 0), out var at))
            {
                var t = (float)(DateTime.UtcNow.TimeOfDay.TotalSeconds % 2.0) / 2f;
                DrawNumber(draw, at + new Vector2(-90 * scale, 0), Format(12_345, false, false), 0, false, false, t, size, critSize);
                DrawNumber(draw, at, Format(48_210, true, false), 0, true, false, (t + 0.33f) % 1, size, critSize);
                DrawNumber(draw, at + new Vector2(90 * scale, 0), Format(31_400, false, true), 0, false, true, (t + 0.66f) % 1, size, critSize);
            }
        }

        foreach (var n in shown)
        {
            // L'ennemi bouge : on suit sa position tant qu'il existe.
            var target = Plugin.Objects.SearchByEntityId(n.TargetId);
            if (target != null) n.Position = target.Position;
            if (n.Position == Vector3.Zero) continue;
            if (!Plugin.GameGui.WorldToScreen(n.Position + new Vector3(0, Config.FlyHeight / 10f, 0), out var at)) continue;
            var progress = (float)((DateTime.UtcNow - n.Start).TotalSeconds / duration);
            DrawNumber(draw, at + new Vector2(n.Jitter * Config.FlySpread * scale, 0), n.Text, n.Icon, n.Crit, n.Direct, progress, size, critSize);
        }
    }

    // Un chiffre : il monte, grossit un instant au départ (critique), puis s'efface.
    private void DrawNumber(ImDrawListPtr draw, Vector2 at, string text, uint icon, bool crit, bool direct, float progress, float size, float critSize)
    {
        var scale = ImGuiHelpers.GlobalScale;
        progress = Math.Clamp(progress, 0, 1);
        var color = crit && direct ? Config.FlyCritDirectColor : crit ? Config.FlyCritColor : direct ? Config.FlyDirectColor : Config.FlyColor;
        var alpha = progress < 0.65f ? 1f : 1f - (progress - 0.65f) / 0.35f;
        var pop = crit ? 1f + 0.35f * MathF.Max(0, 1 - progress / 0.12f) : 1f;
        var height = (crit ? critSize : size) * pop;
        var font = ImGui.GetFont();
        var textSize = ImGui.CalcTextSize(text) * (height / ImGui.GetFontSize());
        var rise = Config.FlyRise * scale * EaseOut(progress);
        var pos = new Vector2(at.X - textSize.X / 2, at.Y - textSize.Y / 2 - rise);

        if (icon != 0)
        {
            var side = height * 0.9f;
            var iconAt = new Vector2(pos.X - side - 4 * scale, pos.Y + (textSize.Y - side) / 2);
            draw.AddImage(Plugin.Textures.GetFromGameIcon(new GameIconLookup(icon)).GetWrapOrEmpty().Handle, iconAt, iconAt + new Vector2(side),
                Vector2.Zero, Vector2.One, ImGui.GetColorU32(new Vector4(1, 1, 1, alpha)));
        }

        if (Config.FlyOutline)
        {
            var w = Math.Clamp(Config.FlyOutlineWidth, 1, 4) * MathF.Max(1, MathF.Round(scale));
            var edge = ImGui.GetColorU32(Config.FlyOutlineColor with { W = Config.FlyOutlineColor.W * alpha });
            for (var dx = -w; dx <= w; dx++)
            for (var dy = -w; dy <= w; dy++)
                if (dx != 0 || dy != 0) draw.AddText(font, height, pos + new Vector2(dx, dy), edge, text);
        }

        draw.AddText(font, height, pos, ImGui.GetColorU32(color with { W = color.W * alpha }), text);
    }

    private static float EaseOut(float t) => 1 - (1 - t) * (1 - t);
}
