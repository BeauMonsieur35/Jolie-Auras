using System.Numerics;

namespace JolieAuras;

// Temps et charges écrits sur l'icône d'un buff ou d'un débuff : au départ, le style de « Mes buffs » à la taille de l'icône.
public sealed class EffectTexts
{
    // Taille d'icône pour laquelle les tailles ci-dessous sont données : agrandir l'icône agrandit ses textes.
    public int Icon { get; set; } = 44;
    public bool ShowTime { get; set; } = true;
    public CdText Time { get; set; } = new() { Font = Fonts.Expressway, Points = 20 };
    public Align TimeAlign { get; set; } = Align.Center;
    public int Low { get; set; } = 5;
    public Vector4 LowColor { get; set; } = new(1f, 0.45f, 0.38f, 1f);
    // Taille 0 : d'après l'icône.
    public bool ShowStacks { get; set; } = true;
    public CdText Stacks { get; set; } = new() { Font = Fonts.Expressway };
    public Align StacksAlign { get; set; } = Align.End;

    public static EffectTexts Like(AuraBlock block, int icon)
    {
        var ratio = icon / (float)Math.Max(1, block.Size);
        return new EffectTexts
        {
            Icon = icon, ShowTime = block.ShowTime, Time = Scaled(block.Time), TimeAlign = block.IconTimeAlign, Low = block.Low, LowColor = block.LowColor,
            ShowStacks = block.ShowStacks, Stacks = Scaled(block.Stacks), StacksAlign = block.StacksAlign,
        };

        CdText Scaled(CdText from)
        {
            var text = from.Copy();
            text.Points = from.Points <= 0 ? 0 : Math.Clamp((int)MathF.Round(from.Points * ratio), 8, 80);
            (text.X, text.Y) = ((int)MathF.Round(from.X * ratio), (int)MathF.Round(from.Y * ratio));
            return text;
        }
    }

    public EffectTexts Clone()
    {
        var copy = (EffectTexts)MemberwiseClone();
        (copy.Time, copy.Stacks) = (Whole(Time), Whole(Stacks));
        return copy;

        static CdText Whole(CdText from)
        {
            var text = from.Copy();
            (text.X, text.Y) = (from.X, from.Y);
            return text;
        }
    }
}
