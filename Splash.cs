using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility;

namespace JolieAuras;

// La peinture derrière les textes flottants : la tache s'écrase, les gouttes giclent, puis tout sèche avant que le chiffre s'efface.
internal static class Splash
{
    public static readonly string[] Names = { "Aucun", "Éclaboussure", "Encre et couleur", "Coup de pinceau", "Gouttes", "Coup de pinceau, encre seule", "Encre obscure", "Encre obscure, critique" };
    private const int Blot = 1, Inked = 2, Stroke = 3, Drops = 4, Ink = 5, Dark = 6;
    public const int DarkCrit = 7;

    // L'encre seule n'a pas de couleur à choisir.
    public static bool Colored(int style) => style is > 0 and not (Ink or Dark);
    // « Encre obscure » va avec ses chiffres (Obscure), quelle que soit la police choisie.
    public static bool Carved(int style) => style is Dark or DarkCrit;
    private static readonly Vector4 Black = new(0.045f, 0.04f, 0.045f, 1);
    private static readonly Vector2 Atlas = new(640, 544);

    // Au-delà, l'écran serait couvert : les chiffres suivants arrivent sans peinture.
    public const int Most = 6, MostCrits = 10;

    // Le chiffre claque sur la peinture : il arrive un peu après elle, trop grand, et se pose.
    public static float Stamp(float time) => time < 0.03f ? 0 : 1 + 0.3f * MathF.Max(0, 1 - (time - 0.03f) / 0.13f);

    // middle : centre du chiffre ; from : là où il est né, d'où partent les gouttes ; text : sa taille ; time : en secondes ; progress : 0 à 1.
    public static void Draw(ImDrawListPtr draw, int style, int seed, Vector2 middle, Vector2 from, Vector2 text, Vector4 color, bool big, float time, float progress, float strength, float black = 1, float red = 1, float wide = 1)
    {
        if (style is < Blot or > DarkCrit || Plugin.Textures.GetFromManifestResource(typeof(Splash).Assembly, "Encre.taches.png").GetWrapOrDefault()?.Handle is not { } image) return;
        var dry = progress < 0.45f ? 1 : MathF.Max(0, 1 - (progress - 0.45f) / 0.38f);
        var alpha = dry * Math.Clamp(strength, 0, 1);
        if (alpha <= 0) return;
        if (style is Ink or Dark) color = Black;
        float Chance(int k) => Noise(seed, k);
        var tall = text.Y;
        var half = new Vector2(text.X * 0.5f + tall * 0.55f, tall * 0.72f) * (big ? 1.12f : 1);
        half.X *= wide;
        var tilt = (Chance(1) - 0.5f) * 0.2f;
        uint Tint(Vector4 c) => ImGui.GetColorU32(c with { W = c.W * alpha });

        // « Encre obscure » : une seule bande noire, bien droite, sans gouttes. Un critique agrandi garde à peu près la hauteur de bande d'un coup normal. Il a un second coup de pinceau, de couleur, qui traverse le noir en diagonale et en sort des deux côtés.
        if (Carved(style))
        {
            var cap = tall * Obscure.Cap;
            var band = new Vector2(text.X * 0.5f + cap * (big ? 1f : 1.29f), cap * (big ? 0.72f : 1.04f));
            band.X *= wide;
            var ink = Black with { W = Black.W * black };
            Band(ink, time / 0.14f, band, new(0.09f, -0.24f), 0);
            Band(ink, (time - 0.03f) / 0.14f, band, new(0.15f, 0.2f), 1);
            if (style == DarkCrit && time > 0.1f && Plugin.Textures.GetFromManifestResource(typeof(Splash).Assembly, "Encre.obscure-trait.png").GetWrapOrDefault()?.Handle is { } stroke)
            {
                // Une peinture usée, au grain des chiffres : trois tailles l'une sous l'autre dans l'image. Son gris assombrit la couleur, ravivée d'autant.
                var span = new Vector2(band.X * 1.14f, cap * (big ? 0.35f : 0.42f));
                var reach = span.X * Ease((time - 0.1f) / 0.14f);
                var (shrink, top) = span.Y > 45 ? (1f, 0f) : span.Y > 22 ? (2f, 128f) : (4f, 192f);
                Vector2 sheet = new(768, 224), first = new(0.5f, top + 0.5f), last = new(768 / shrink - 0.5f, top + 128 / shrink - 0.5f);
                // Il monte du bas à gauche vers le haut à droite, de la même hauteur pour un nombre court ou long.
                var lean = -MathF.Atan(cap * (big ? 0.45f : 0.55f) / band.X);
                var (right, down) = (new Vector2(MathF.Cos(lean), MathF.Sin(lean)), new Vector2(-MathF.Sin(lean), MathF.Cos(lean)));
                var begin = middle + new Vector2(band.X * 0.04f, cap * 0.03f) - right * span.X;
                var (end, thick) = (begin + right * 2 * reach, down * span.Y);
                var (a, b) = (first / sheet, last / sheet);
                draw.AddImageQuad(stroke, begin - thick, end - thick, end + thick, begin + thick, a, new(b.X, a.Y), b, new(a.X, b.Y), Tint(Vector4.Min(color * 1.12f, Vector4.One) with { W = color.W * red }));
            }

            return;

            // Tirée de gauche à droite. shift : en demi-tailles de la bande.
            void Band(Vector4 paint, float t, Vector2 size, Vector2 shift, int which)
            {
                if (t <= 0) return;
                var reach = size.X * Ease(t);
                Put(draw, image, middle + size * shift + new Vector2(reach - size.X, 0), new(reach, 0), new(0, size.Y), new(which * 320, 320), new(which * 320 + 320, 480), Tint(paint));
            }
        }

        // Les gouttes : allongées dans leur élan, puis rondes, et elles retombent un peu.
        var count = (big ? 20 : 10) * (style == Drops ? 3 : 2) / 2;
        var flight = Ease(time / 0.34f);
        for (var i = 0; i < count; i++)
        {
            var angle = (i + Chance(i * 4 + 10)) / count * MathF.Tau;
            var way = new Vector2(MathF.Cos(angle), MathF.Sin(angle));
            var far = (big ? 0.85f : 0.7f) + Chance(i * 4 + 11) * 0.75f;
            var radius = tall * (style == Drops ? 1.5f : 1) * (0.035f + 0.11f * MathF.Pow(Chance(i * 4 + 12), 2.2f)) * MathF.Min(1, time / 0.06f) * (0.45f + 0.55f * dry);
            var at = from + way * (half + new Vector2(tall * 0.3f)) * far * flight + new Vector2(0, tall * 0.7f * time * time);
            var rush = 1 + 2.4f * MathF.Max(0, 1 - time / 0.24f);
            var (along, across) = (way * radius * rush, new Vector2(-way.Y, way.X) * radius);
            Put(draw, image, at, along, across, new(0, 480), new(64, 544), Tint(style == Inked && Chance(i * 4 + 13) < 0.4f ? Black : color));
        }

        if (style == Drops) return;
        if (style is Stroke or Ink)
        {
            // Deux gestes qui se croisent un peu : le premier, d'encre seule, vers la droite ; le second revient, et porte la couleur.
            Sweep(Black, time / 0.13f, 1, 1.08f, -0.05f - tilt * 0.5f, new(-0.14f, -0.42f), 0);
            Sweep(Black, (time - 0.08f) / 0.13f, -1, 1.08f, 0.035f - tilt * 0.5f, new(0.05f, 0.14f), 1);
            // Noir, puis la couleur, puis le chiffre.
            if (style == Stroke) Sweep(color, (time - 0.13f) / 0.13f, -1, 0.8f, 0.035f - tilt * 0.5f, new(0.02f, 0.06f), 0);

            // way : 1 vers la droite, -1 vers la gauche. shift : en demi-tailles du chiffre.
            void Sweep(Vector4 paint, float t, int way, float fat, float lean, Vector2 shift, int which)
            {
                if (t <= 0) return;
                var (right, down) = (new Vector2(MathF.Cos(lean), MathF.Sin(lean)), new Vector2(-MathF.Sin(lean), MathF.Cos(lean)));
                var full = half.X * (fat > 1 ? 1.34f : 1.2f);
                var long_ = full * Ease(t);
                // Le dessin finit en pointe : son milieu visible est avant celui de l'image.
                var start = middle + right * half.X * shift.X + down * half.Y * shift.Y - right * way * full * 0.86f;
                Put(draw, image, start + right * way * long_, right * way * long_, down * half.Y * 1.3f * fat, new(which * 320, 320), new(which * 320 + 320, 480), Tint(paint));
            }

            return;
        }

        var cell = (int)(Chance(2) * 3.99f);
        if (style == Inked)
        {
            Splat(Black, cell, Pop(time / 0.15f) * 1.16f);
            Splat(color, (cell + 1) % 4, Pop((time - 0.05f) / 0.15f) * 0.9f);
        }
        else Splat(color, cell, Pop(time / 0.15f));

        // Le cœur de la tache occupe les 0,575 du dessin en largeur et les 0,55 en hauteur ; retourné au hasard.
        void Splat(Vector4 paint, int one, float grown)
        {
            if (grown <= 0) return;
            var (right, down) = (new Vector2(MathF.Cos(tilt), MathF.Sin(tilt)), new Vector2(-MathF.Sin(tilt), MathF.Cos(tilt)));
            var corner = new Vector2(one % 2 * 320, one / 2 * 160);
            Put(draw, image, middle, right * half.X / 0.575f * grown * (Chance(3) < 0.5f ? -1 : 1), down * half.Y / 0.55f * grown * (Chance(4) < 0.5f ? -1 : 1), corner, corner + new Vector2(320, 160), Tint(paint));
        }
    }

    private static void Put(ImDrawListPtr draw, ImTextureID image, Vector2 middle, Vector2 x, Vector2 y, Vector2 from, Vector2 to, uint tint)
    {
        var (a, b) = ((from + new Vector2(0.5f)) / Atlas, (to - new Vector2(0.5f)) / Atlas);
        draw.AddImageQuad(image, middle - x - y, middle + x - y, middle + x + y, middle - x + y, a, new(b.X, a.Y), b, new(a.X, b.Y), tint);
    }

    private static float Ease(float t) => 1 - MathF.Pow(1 - Math.Clamp(t, 0, 1), 3);

    // Dépasse un peu sa taille, puis s'y pose.
    private static float Pop(float t) => t <= 0 ? 0 : t < 0.6f ? 1.16f * Ease(t / 0.6f) : 1 + 0.16f * MathF.Max(0, 1 - (t - 0.6f) / 0.4f);

    private static float Noise(int seed, int k)
    {
        unchecked
        {
            var n = (uint)(seed * 374761393 + k * 668265263);
            n = (n ^ n >> 13) * 1274126177;
            return (n ^ n >> 16) / 4294967296f;
        }
    }
}
