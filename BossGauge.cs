using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility;
using FFXIVClientStructs.FFXIV.Component.GUI;

namespace JolieAuras;

// Barre de puissance du boss (« Puissance magique de… ») : la jauge de mission du jeu, reprise dans le cadre du boss en Fil d'or.
public sealed partial class Overlay
{
    internal static readonly (string Label, string Tag)[] GaugeNames = { ("Nom", "[nom]"), ("Nom et valeur", "[nom] [valeur]") };
    internal static readonly (string Label, string Tag)[] GaugeValues = { ("Valeur", "[valeur]"), ("En %", "[pourcent]") };
    internal const string GaugeHelp = "Écris ce que tu veux autour des tags.\n[nom] : le nom que donne le jeu.\n[valeur] : la valeur affichée par le jeu.\n[pourcent] : la part remplie.";

    private static double gaugeAt = -10;
    // La nôtre est à l'écran : celle du jeu peut se cacher.
    internal static bool GaugeShown => ImGui.GetTime() - gaugeAt < 0.3;

    private readonly BossLifeConfig gaugeSkin = new() { Style = BossStyle.Thread, ShowTrail = false };

    // Jauge de mission du jeu. L'autre visage de cette fenêtre, un compte à rebours, est laissé au jeu.
    private static unsafe (string Name, string Value, float Part)? ReadGauge()
    {
        var addon = Addons.Find("_ContentGauge");
        if (addon == null || !addon->IsVisible || addon->RootNode == null) return null;
        AtkResNode* clock = addon->GetNodeById(2), gauge = addon->GetNodeById(8), bar = addon->GetNodeById(14);
        if (gauge == null || !gauge->IsVisible() || (clock != null && clock->IsVisible()) || bar == null || (int)bar->Type < 1000) return null;
        var inside = (AtkComponentGaugeBar*)((AtkComponentNode*)bar)->Component;
        if (inside == null || inside->GetComponentType() != ComponentType.GaugeBar || inside->MaxValue <= inside->MinValue) return null;
        var part = Math.Clamp((inside->Values[0].ValueInt - inside->MinValue) / (float)(inside->MaxValue - inside->MinValue), 0, 1);
        return (Read(9), Read(10), part);

        string Read(uint id)
        {
            var node = addon->GetNodeById(id);
            return node == null || node->Type != NodeType.Text || !node->IsVisible() ? string.Empty
                : new Lumina.Text.ReadOnly.ReadOnlySeStringSpan(((AtkTextNode*)node)->NodeText.AsSpan()).ExtractText().Trim();
        }
    }

    // top et low : haut de la première barre de vie et de la dernière.
    private void DrawBossGauge(BossLifeConfig c, bool sample, float left, float top, float low, Vector2 size)
    {
        if (!c.Power || (sample ? ("Puissance magique d'Ozma", "45", 0.45f) : ReadGauge()) is not var (name, value, part)) return;
        if (!sample) gaugeAt = ImGui.GetTime();
        var scale = ImGuiHelpers.GlobalScale;
        var box = new Vector2(MathF.Round(c.PowerWidth * scale), MathF.Max(2, MathF.Round(c.PowerHeight * scale)));
        var rest = c.AtRest();
        var y = c.PowerAbove ? Above(rest, top, size.Y, box.Y, scale) : Below(rest, low, size.Y, box.Y, scale);
        var min = new Vector2(Snap(left + (size.X - box.X) / 2), Snap(y + c.PowerY * scale));

        var skin = gaugeSkin;
        (skin.Color, skin.BackColor, skin.Texture, skin.Relief) = (c.PowerColor, c.BackColor, c.PowerTexture, c.Relief);
        (skin.Border, skin.BorderWidth, skin.BorderColor) = (c.Border, c.BorderWidth, c.BorderColor);
        (skin.Frame, skin.FrameColor, skin.Tips, skin.TipSize) = (c.Frame, c.FrameColor, c.Tips, c.TipSize * 4 / 5);
        BossSkin(ImGui.GetWindowDrawList(), skin, min, min + box, Shared.Smooth && !sample ? Glide(skin, 0, 0, part) : part, -1, scale);

        Text(c.ShowPowerName, c.PowerName, c.PowerNameTag, c.PowerNameAlign);
        Text(c.ShowPowerValue, c.PowerValue, c.PowerValueTag, c.PowerValueAlign);

        void Text(bool on, CdText style, string tag, Align align)
        {
            if (!on) return;
            var percent = $"{MathF.Round(part * 100):0} %";
            var text = tag.Replace("[nom]", name).Replace("[valeur]", value.Length > 0 ? value : percent).Replace("[pourcent]", percent).Trim();
            if (text.Length > 0) PlateText(style, text, min, box, 4 * scale, align, 1, style.Color);
        }
    }

    // Au-dessus du nom du boss, sans le toucher.
    private static float Above(BossLifeConfig c, float top, float tall, float box, float scale)
    {
        var edge = c is { Style: BossStyle.Crown, Tips: true } ? top - CrownTop * BossPart(c, tall) : top - 6 * scale;
        if (c.ShowName) edge = MathF.Min(edge, top + tall / 2 + c.Name.Y - c.Name.Points / 2f + 4 * scale - CrownLift(c, tall, scale));
        if (c.ShowPowerName && c.PowerName.Y > 0) edge -= MathF.Max(0, c.PowerName.Y + c.PowerName.Points / 2f - box / 2);
        return edge - box * 0.7f - 6 * scale;
    }

    // Sous l'incantation et ses textes, même quand le boss ne prépare rien : la barre ne bouge pas.
    private static float Below(BossLifeConfig c, float top, float tall, float box, float scale)
    {
        var edge = top + tall + 6 * scale;
        foreach (var (on, text) in new[] { (c.ShowName, c.Name), (c.ShowLeft, c.Left), (c.ShowRight, c.Right) })
            if (on) edge = MathF.Max(edge, top + tall / 2 + text.Y + text.Points / 2f);
        if (c.ShowCast)
        {
            var high = c.CastHeight * scale;
            var from = top + tall + c.CastY * scale + CrownDrop(c, scale);
            edge = MathF.Max(edge, from + high * (c.Style == BossStyle.Thread ? 1.28f : 1) + 6 * scale);
            foreach (var (on, text) in new[] { (c.ShowCastName, c.CastName), (c.ShowCastTime, c.CastTime) })
                if (on) edge = MathF.Max(edge, from + high / 2 + text.Y + text.Points / 2f);
        }

        // Ses propres textes dépassent en haut.
        var over = 0f;
        foreach (var (on, text) in new[] { (c.ShowPowerName, c.PowerName), (c.ShowPowerValue, c.PowerValue) })
            if (on) over = MathF.Max(over, text.Points / 2f - text.Y - box / 2);
        return edge + over + 7 * scale;
    }
}
