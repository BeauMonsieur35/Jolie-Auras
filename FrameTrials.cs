using System.Globalization;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility;

namespace JolieAuras;

// Les trois cadres à essayer de « Belle Époque » : la barre de vie devient fine et change de place, le reste du cadre garde ses réglages.
public sealed partial class Overlay
{
    private enum Trial { None, Boss, Me, Team }

    private Trial TrialOf(UnitFrameConfig config) => !Theme.Ink ? Trial.None
        : Extras.Boss && config == Config.TargetFrame ? Trial.Boss
        : Extras.Me && config == Config.PlayerFrame || Extras.BossBig && config == Config.TargetFrame || Extras.TeamBig && config is PartyFrameConfig and not AllianceFrameConfig ? Trial.Me
        : Extras.Team && config is PartyFrameConfig ? Trial.Team : Trial.None;

    // Largeur de la tache d'encre, à gauche d'un cadre d'équipe.
    private static float Blot(Vector2 size) => MathF.Round(MathF.Min(size.Y * 1.05f, size.X * 0.3f));

    // Où se dessinent la vie et la mana.
    private static (Vector2 Min, Vector2 Max, Vector2 ManaMin, Vector2 ManaMax) TrialBars(Trial trial, Vector2 min, Vector2 size, bool mana, float scale, int manaHeight)
    {
        var (max, gap) = (min + size, MathF.Max(1, MathF.Round(2 * scale)));
        var thin = MathF.Max(3, MathF.Round(trial == Trial.Boss ? MathF.Min(7 * scale, size.Y * 0.25f) : size.Y * (trial == Trial.Me ? 0.24f : 0.17f)));
        var fine = mana ? MathF.Max(2, MathF.Round(trial == Trial.Me ? MathF.Min(manaHeight * scale, size.Y * 0.1f) : size.Y * 0.08f)) : 0;
        if (trial == Trial.Boss) return (min, new(max.X, min.Y + thin), new(min.X, min.Y + thin + gap), new(max.X, min.Y + thin + gap + fine));
        var left = min.X + (trial == Trial.Team ? Blot(size) : 0);
        var low = max.Y - (mana ? fine + gap : 0);
        return (new(left, low - thin), new(max.X, low), new(left, max.Y - fine), max);
    }

    // Derrière tout le reste.
    private static void TrialBack(Trial trial, Vector2 min, Vector2 size, Vector4 color, float scale)
    {
        var draw = ImGui.GetWindowDrawList();
        var max = min + size;
        var (black, more) = (ImGui.GetColorU32(new Vector4(0.02f, 0.018f, 0.018f, 0.94f)), new Vector2(40 * scale));
        draw.PushClipRect(min - more, max + more, false);
        switch (trial)
        {
            case Trial.Me when Theme.Drawing("encre1") is { } stroke:
                var over = new Vector2(MathF.Min(26 * scale, size.X * 0.09f), size.Y * 0.3f);
                draw.AddImage(stroke, min - over, max + over, Vector2.Zero, Vector2.One, black);
                break;

            case Trial.Team when Theme.Drawing("encre2") is { } blot:
                var wide = Blot(size);
                // La couleur du job dépasse du noir, à droite.
                draw.AddImage(blot, min - new Vector2(wide * 0.02f, size.Y * 0.04f), new(min.X + wide * 1.32f, max.Y + size.Y * 0.04f), new(0.1f, 1), new(1, 0), ImGui.GetColorU32(color with { W = 0.95f }));
                draw.AddImage(blot, min - new Vector2(wide * 0.1f, size.Y * 0.08f), new(min.X + wide * 1.06f, max.Y + size.Y * 0.08f), Vector2.Zero, Vector2.One, black);
                break;
        }

        draw.PopClipRect();
    }

    // Le filigrane sous la barre de la cible : un filet, un losange à facettes au milieu, une pointe à chaque bout.
    private static void Filigree(Vector2 min, Vector2 max, float scale)
    {
        var draw = ImGui.GetWindowDrawList();
        var (middle, thin) = (new Vector2(MathF.Round((min.X + max.X) / 2), max.Y + MathF.Round(5 * scale)), MathF.Max(1, MathF.Round(scale)));
        uint Gold(float strong) => ImGui.GetColorU32(Ui.Gold with { W = strong });
        draw.PushClipRect(min - new Vector2(16 * scale), max + new Vector2(16 * scale), false);
        var half = MathF.Min((max.X - min.X) * 0.27f, 170 * scale);
        Vector2 P(float x, float y) => middle + new Vector2(x, y) * scale;
        foreach (var way in new[] { -1, 1 })
        {
            var (near, far) = (P(way * 30, 0), middle + new Vector2(way * half, 0));
            draw.AddRectFilledMultiColor(Vector2.Min(near, far), Vector2.Max(near, far) + new Vector2(0, thin), Gold(way < 0 ? 0 : 0.85f), Gold(way < 0 ? 0.85f : 0), Gold(way < 0 ? 0.85f : 0), Gold(way < 0 ? 0 : 0.85f));
            draw.AddLine(P(way * 30, 0), P(way * 13, -4), Gold(0.85f), thin);
            draw.AddLine(P(way * 30, 0), P(way * 13, 5), Gold(0.85f), thin);
            draw.AddLine(P(way * 13, -4), P(0, 5), Gold(0.6f), thin);
            var tip = new Vector2(way < 0 ? min.X : max.X, (min.Y + max.Y) / 2);
            var gem = MathF.Max(3, 4.5f * scale);
            draw.AddQuadFilled(tip - new Vector2(gem * 1.5f, 0), tip - new Vector2(0, gem), tip + new Vector2(gem * 1.5f, 0), tip + new Vector2(0, gem), Gold(1));
        }

        draw.AddLine(P(-13, 5), P(13, 5), Gold(0.85f), thin);
        draw.PopClipRect();
    }

    // La mana en dix segments penchés.
    private static void Ladder(Vector2 min, Vector2 max, float part, Vector4 color)
    {
        const int steps = 10;
        var draw = ImGui.GetWindowDrawList();
        var (step, lean) = ((max.X - min.X) / steps, MathF.Min((max.Y - min.Y) * 0.6f, (max.X - min.X) / steps * 0.3f));
        for (var i = 0; i < steps; i++)
        {
            var full = Math.Clamp(part * steps - i, 0, 1);
            var tint = Vector4.Lerp(color * 0.8f, Vector4.Lerp(color, Vector4.One, 0.45f), i / (steps - 1f)) with { W = 1 };
            Piece(1, new Vector4(0.1f, 0.1f, 0.12f, 0.9f));
            if (full > 0.02f) Piece(full, tint);

            void Piece(float wide, Vector4 shade)
            {
                var (a, b) = (min.X + i * step, min.X + i * step + (step - lean - MathF.Max(1, step * 0.06f)) * wide);
                draw.AddQuadFilled(new(a + lean, min.Y), new(b + lean, min.Y), new(b, max.Y), new(a, max.Y), ImGui.GetColorU32(shade));
            }
        }
    }

    private static bool Within(FramePlace place) => place is FramePlace.Inside or FramePlace.InsideTop or FramePlace.InsideBottom;

    // Le niveau, écrit à part dans « Mes textes » : il rejoint la ligne du nom.
    private static bool IsLevel(FrameText text) => text.Show && Within(text.Place) && text.Tag.Contains("[niveau]");

    // L'icône de job en grands chiffres : au début de la ligne, à la hauteur des textes.
    private static (Vector2 At, float Side) TrialIcon(UnitFrameConfig config, Vector2 min, Vector2 size, bool mana, float scale)
    {
        var zone = TrialBars(Trial.Me, min, size, mana, scale, config.ManaHeight).Min.Y - min.Y;
        var side = MathF.Round(MathF.Min(config.JobSize * scale, zone));
        return (new Vector2(min.X + MathF.Round(2 * scale), min.Y + MathF.Round((zone - side) / 2)), side);
    }

    // Où s'arrêtent les textes à droite : avant les effets posés dans le cadre, le temps qu'il y en a.
    private static float TrialEnd(UnitFrameConfig config, FrameUnit unit, Vector2 size, float scale)
    {
        var end = size.X;
        foreach (var (effects, count) in new[] { (config.Buffs, unit.Buffs.Count), (config.Debuffs, unit.Debuffs.Count) })
            if (effects.Show && effects.Apart && count > 0 && Within(effects.Place) && effects.Align == Align.Start && effects.X * scale > size.X / 2 && MathF.Abs(effects.Y * scale) < size.Y / 2)
                end = MathF.Min(end, (effects.X - 5) * scale);
        return end;
    }

    // Les textes de la cible et de mon cadre, à leur place dans ces deux dispositions. Faux : ceux des réglages conviennent.
    private bool TrialTexts(Trial trial, UnitFrameConfig config, FrameUnit unit, string name, string health, string level, float left, Vector2 min, Vector2 size, Vector2 barMin, Vector2 barMax, bool hideHealth, float scale)
    {
        if (trial == Trial.Boss)
        {
            var style = config.Name.Copy();
            (style.Font, style.Points) = (Fonts.Carved, (int)MathF.Round(Math.Max(config.Name.Points, 16) * 1.2f));
            var (under, tall) = (new Vector2(min.X, barMax.Y + 9 * scale), new Vector2(size.X, style.Points * 1.3f));
            var side = 0f;
            if (config.ShowHealth && !hideHealth && health.Length > 0) side = PlateText(config.Health.Copy(), health, under, tall, 0, Align.End, 1, config.Health.Color).Width + 8 * scale;
            if (config.ShowName) PlateText(style, name, under, tall, 0, Align.Center, 1, unit.NameColor, size.X - side * 2);
            return true;
        }

        if (trial != Trial.Me) return false;
        // Une seule ligne : icône, niveau, nom, puis la vie à droite. Les décalages réglés pour la disposition habituelle ne comptent pas ici.
        var zone = new Vector2(TrialEnd(config, unit, size, scale), barMin.Y - min.Y);
        var (title, rank, big, small) = (config.Name.Copy(), config.Name.Copy(), config.Health.Copy(), config.Health.Copy());
        var fits = (int)MathF.Max(8, zone.Y * 0.95f);
        (title.X, title.Y, title.Points) = (0, 0, Math.Min(title.Points, fits));
        (rank.X, rank.Points) = (0, Math.Max(9, (int)MathF.Round(title.Points * 0.72f)));
        rank.Y = Under(title, rank);
        (big.X, big.Y, big.Font, big.Points) = (0, 0, Fonts.Narrow, (int)Math.Clamp(zone.Y * 1.05f, 12, 60));
        (small.X, small.Font, small.Points) = (0, Fonts.Narrow, (int)Math.Clamp(big.Points * 0.6f, 9, 40));
        small.Y = Under(big, small);

        var (now, most) = config.ShowHealth && !hideHealth && unit.MaxHp > 1 ? (Spaced(unit.Hp), " / " + Spaced(unit.MaxHp)) : (string.Empty, string.Empty);
        if (!config.ShowName) name = string.Empty;
        var (gap, between) = (5 * scale, 8 * scale);
        // Trop long : le maximum part d'abord, puis le niveau, et le nom n'est coupé qu'en dernier.
        var room = zone.X - left - between;
        var (nameWide, rankWide, nowWide) = (TextWidth(title, name, 1), level.Length > 0 ? TextWidth(rank, level, 1) + gap : 0, TextWidth(big, now, 1));
        if (most.Length > 0 && nameWide + rankWide + nowWide + TextWidth(small, most, 1) > room) most = string.Empty;
        if (rankWide > 0 && nameWide + rankWide + nowWide > room) (level, rankWide) = (string.Empty, 0);

        var right = 0f;
        if (most.Length > 0) right = PlateText(small, most, min, zone, 0, Align.End, 1, config.Health.Color with { W = config.Health.Color.W * 0.75f }).Width;
        if (now.Length > 0) right += PlateText(big, now, min, zone with { X = zone.X - right }, 0, Align.End, 1, config.Health.Color).Width;
        if (level.Length > 0) PlateText(rank, level, min, zone, left, Align.Start, 1, unit.NameColor with { W = unit.NameColor.W * 0.75f });
        if (name.Length > 0) PlateText(title, name, min, zone, left + rankWide, Align.Start, 1, unit.NameColor, zone.X - right - left - rankWide - between);
        return true;

        // Le petit texte posé sur la même ligne que le grand.
        static int Under(CdText large, CdText little) => (int)MathF.Round((large.Points - little.Points) * 0.33f);
        static string Spaced(float value) => value.ToString("#,0", new NumberFormatInfo { NumberGroupSeparator = " " });
    }
}
