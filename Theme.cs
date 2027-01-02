using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility;

namespace JolieAuras;

// Le thème de la famille, décidé par Jolie-UI quand il est installé. Ce fichier est commun aux trois plugins, à part sa liaison.
internal static partial class Theme
{
    public static bool Ink { get; private set; }
    public static bool Cyber { get; private set; }
    public static bool Steam { get; private set; }
    public static bool On => Ink || Cyber || Steam || World > 0; // les thèmes qui ont leur propre cadre, à angles droits
    public static Vector4 Second { get; private set; } = Vector4.One; // le second néon de « Cyber », la lampe de « Vapeur »

    private static readonly Dalamud.Plugin.Ipc.ICallGateSubscriber<(int Style, Vector4 Accent, Vector4 Back, Vector4 Second), object?> Changed = Plugin.PluginInterface.GetIpcSubscriber<(int Style, Vector4 Accent, Vector4 Back, Vector4 Second), object?>("JolieUI.Theme.Change");
    private static readonly Dalamud.Plugin.Ipc.ICallGateSubscriber<(int Icons, int Frames, int Texture, int Text, int Jobs, Vector4 Accent, Vector4 Second), object?> Dressed = Plugin.PluginInterface.GetIpcSubscriber<(int Icons, int Frames, int Texture, int Text, int Jobs, Vector4 Accent, Vector4 Second), object?>("JolieUI.Looks.Change");
    private static readonly Dalamud.Plugin.Ipc.ICallGateSubscriber<(int Font, int Pick, int Tips, int Boss, int Me, int Team, int Mono), object?> Lettered = Plugin.PluginInterface.GetIpcSubscriber<(int Font, int Pick, int Tips, int Boss, int Me, int Team, int Mono), object?>("JolieUI.Extras.Change");
    private static readonly Dalamud.Plugin.Ipc.ICallGateSubscriber<string, object?> Divided = Plugin.PluginInterface.GetIpcSubscriber<string, object?>("JolieUI.Modules.Change");
    private static Vector4 accent, back;
    private static bool started;

    // À appeler avant de préparer les polices.
    // Jolie-UI est là et décide du thème, même « Classique ».
    public static bool Led { get; private set; }
    public static Vector4 LedAccent => accent with { W = 1 };
    public static Vector4 LedColor => Ink || Cyber || Steam || World > 0 ? accent with { W = 1 } : Ui.Ink; // « Classique » : crème

    public static void Start()
    {
        try { Letter(Plugin.PluginInterface.GetIpcSubscriber<(int Font, int Pick, int Tips, int Boss, int Me, int Team, int Mono)>("JolieUI.Extras").InvokeFunc()); }
        catch (Dalamud.Plugin.Ipc.Exceptions.IpcError) { } // absent, ou d'une version sans choix de police : Palatino
        try { Take(Plugin.PluginInterface.GetIpcSubscriber<(int Style, Vector4 Accent, Vector4 Back, Vector4 Second)>("JolieUI.Theme").InvokeFunc()); }
        catch (Dalamud.Plugin.Ipc.Exceptions.IpcError) { } // Jolie-UI absent : il préviendra en arrivant
        try { Wear(Plugin.PluginInterface.GetIpcSubscriber<(int Icons, int Frames, int Texture, int Text, int Jobs, Vector4 Accent, Vector4 Second)>("JolieUI.Looks").InvokeFunc()); }
        catch (Dalamud.Plugin.Ipc.Exceptions.IpcError) { }
        try { Looks.Divide(Plugin.PluginInterface.GetIpcSubscriber<string>("JolieUI.Modules").InvokeFunc()); }
        catch (Dalamud.Plugin.Ipc.Exceptions.IpcError) { } // absent, ou d'une version sans ce choix : le même style partout
        started = true;
        Divided.Subscribe(Looks.Divide);
        Lettered.Subscribe(Letter);
        Changed.Subscribe(Take);
        Dressed.Subscribe(Wear);
    }

    public static void Stop()
    {
        Divided.Unsubscribe(Looks.Divide);
        Lettered.Unsubscribe(Letter);
        Changed.Unsubscribe(Take);
        Dressed.Unsubscribe(Wear);
    }

    private static void Wear((int Icons, int Frames, int Texture, int Text, int Jobs, Vector4 Accent, Vector4 Second) told)
    {
        Looks.Take(told);
        Jobs.Take(told.Jobs > 0);
    }

    private static void Letter((int Font, int Pick, int Tips, int Boss, int Me, int Team, int Mono) told)
    {
        Extras.Take(told);
        if (Faces.Wear(told.Font) && started) Rebuild();
    }

    // Style 2 : « Belle Époque » ; 3 : « Cyber » ; 4 : « Vapeur » ; à partir de 5 : les thèmes « voyage » (Realm). Tout autre : le plugin garde son allure et sa couleur.
    private static void Take((int Style, Vector4 Accent, Vector4 Back, Vector4 Second) theme)
    {
        Led = theme.Style > 0;
        (accent, back, Second) = (theme.Accent, theme.Back, theme.Second);
        plainGround = theme.Style == 1 && theme.Back != Ui.BackDefault;
        if (Ink == (theme.Style == 2) && Cyber == (theme.Style == 3) && Steam == (theme.Style == 4) && World == (Realm.At(theme.Style - 4)?.Id ?? 0)) return;
        (Ink, Cyber, Steam, World) = (theme.Style == 2, theme.Style == 3, theme.Style == 4, Realm.At(theme.Style - 4)?.Id ?? 0);
        if (started) Rebuild();
    }

    // Un fond venu de Jolie-UI : celui du thème, ou en « Classique » celui choisi pour toutes les fenêtres.
    private static bool plainGround;
    public static bool Grounded => On || plainGround;

    // Avant chaque image, après les couleurs choisies dans le plugin.
    public static void Apply()
    {
        Look();
        if (On) (Ui.StripColor, Ui.BackColor) = (accent, back);
        else if (Grounded) Ui.BackColor = back;
    }

    // La fenêtre des réglages garde la couleur du plugin sur le fond du thème ; ce qui s'affiche en jeu prend celle du thème. Jusqu'au prochain Apply.
    public static void Own(Vector4 color) => Ui.StripColor = color;
    // La couleur de ce qui s'affiche en jeu, même vue depuis les réglages.
    public static Vector4 Worn => On ? accent with { W = 1 } : Ui.Gold;


    // --- Police : Palatino, lue dans Windows, ou Pagella, son équivalent libre, si elle est installée. Sans elles, celles du plugin restent.
    // « Cyber » : Bahnschrift. « Vapeur » : Constantia pour les titres, Cambria pour le reste. Toutes livrées avec Windows.
    public const int Palatino = 1, Bahnschrift = 2, Cambria = 3;
    private static readonly string[][] Files =
    {
        new[] { "pala.ttf", "texgyrepagella-regular.otf" }, new[] { "palab.ttf", "texgyrepagella-bold.otf" },
        new[] { "bahnschrift.ttf" }, new[] { "bahnschrift.ttf" },
        new[] { "cambria.ttc", "cambriab.ttf" }, new[] { "constanb.ttf", "cambriab.ttf" },
    };

    // Jeu de polices livré avec le plugin, pour les fenêtres ; 0 : Font.
    public static int Face => Ink ? Faces.Worn : 0;
    public static string? Font(bool title) => On ? Find(title, Steam || World > 0 ? Cambria : Cyber ? Bahnschrift : Palatino) : null;

    public static string? Find(bool title, int family)
    {
        var folders = new[] { Environment.GetFolderPath(Environment.SpecialFolder.Fonts), Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Microsoft", "Windows", "Fonts") };
        var files = Files[(family - 1) * 2 + (title ? 1 : 0)];
        return files.SelectMany(f => folders.Select(d => Path.Combine(d, f))).FirstOrDefault(File.Exists);
    }

    // Installée pendant que le jeu tourne, elle est prise en compte toute seule.
    private static (bool Palatino, bool Bahnschrift, bool Cambria) here = Here();
    private static (bool, bool, bool) Here() => (Find(false, Palatino) != null, Find(false, Bahnschrift) != null, Find(false, Cambria) != null);
    public static bool HasFont(int family) => family switch { Cambria => here.Cambria, Bahnschrift => here.Bahnschrift, _ => here.Palatino || Faces.Worn > 0 };
    private static long lookAt;

    private static void Look()
    {
        if (!On || Environment.TickCount64 < lookAt) return;
        lookAt = Environment.TickCount64 + 3000;
        var now = Here();
        if (now == here) return;
        here = now;
        Rebuild();
    }

    // Les mêmes polices, refaites dans l'autre style. Les anciennes servent jusqu'à ce que les nouvelles soient prêtes.
    private static void Rebuild() => Task.Run(async () =>
    {
        try { await Plugin.PluginInterface.UiBuilder.FontAtlas.BuildFontsAsync(); }
        catch (Exception exception) { Plugin.Log.Warning(exception, "Polices du thème impossibles à préparer"); }
    });

    // --- Dessin
    // Ligne choisie dans un menu : dégradé de la couleur du plugin, ou coup de pinceau.
    public static void Pick(ImDrawListPtr draw, Vector2 at, Vector2 size)
    {
        if (World > 0) { Choose(draw, at, size); return; }
        if (Cyber) { Beam(draw, at, size); return; }
        if (Steam) { Lamp(draw, at, size); return; }
        if (!Ink)
        {
            var scale = ImGuiHelpers.GlobalScale;
            var (strong, pale) = (ImGui.GetColorU32(Ui.Gold with { W = 0.32f }), ImGui.GetColorU32(Ui.Gold with { W = 0.03f }));
            draw.AddRectFilledMultiColor(at, at + size, strong, pale, pale, strong);
            draw.AddRectFilled(at, at + new Vector2(MathF.Round(3 * scale), size.Y), ImGui.GetColorU32(Ui.Gold));
            return;
        }

        // Le dessin déborde un peu de la ligne, comme un vrai trait.
        if (Extras.Pick && Picture("brosse2") is { } dark)
        {
            draw.AddImage(dark, at - new Vector2(0, size.Y * 0.22f), at + new Vector2(size.X, size.Y * 1.12f));
            return;
        }

        if (Picture("brosse") is { } brush) draw.AddImage(brush, at - new Vector2(0, size.Y * 0.12f), at + new Vector2(size.X, size.Y * 1.14f));
    }

    // --- « Cyber » : angles coupés en haut à gauche et en bas à droite, l'un au néon principal, l'autre au second.
    private static Vector4 Main => Ui.StripColor with { W = 1 };

    // Le gris des traits neutres, à peine teinté.
    public static Vector4 Wire(Vector4 neon) => Vector4.Lerp(new Vector4(0.34f, 0.35f, 0.5f, 1), neon, 0.18f) with { W = 1 };

    // Ligne choisie : dégradé, barre à gauche et quelques traits de parasites.
    private static void Beam(ImDrawListPtr draw, Vector2 at, Vector2 size)
    {
        var scale = ImGuiHelpers.GlobalScale;
        var (strong, pale) = (ImGui.GetColorU32(Main with { W = 0.5f }), ImGui.GetColorU32(Main with { W = 0.07f }));
        draw.AddRectFilledMultiColor(at, at + size, strong, pale, pale, strong);
        draw.AddRectFilled(at, at + new Vector2(MathF.Round(4 * scale), size.Y), ImGui.GetColorU32(Main));
        if (size.X < 90 * scale) return;
        var thin = MathF.Max(1, MathF.Round(scale));
        foreach (var (x, wide, y, second) in new[] { (0.48f, 0.08f, 0.08f, false), (0.58f, 0.11f, 0.2f, true), (0.62f, 0.15f, 0.76f, true), (0.74f, 0.12f, 0.9f, false), (0.86f, 0.07f, 0.48f, true) })
        {
            var from = at + new Vector2(MathF.Round(size.X * x), MathF.Round((size.Y - thin) * y));
            draw.AddRectFilled(from, from + new Vector2(MathF.Round(size.X * wide), thin), ImGui.GetColorU32((second ? Second : Main) with { W = second ? 0.5f : 0.75f }));
        }
    }

    // Une fenêtre reste rectangulaire : le cadre est posé autour, et ses angles coupés passent juste au ras des siens. wide : son épaisseur.
    public static void Shell(ImDrawListPtr draw, Vector2 min, Vector2 max, float wide, float scale, float alpha, bool grand = true, Vector4? fill = null)
    {
        var (a, b) = (min - new Vector2(wide), max + new Vector2(wide));
        if (World > 0) { Walls(draw, a, b, scale, alpha, grand); return; }
        if (Steam) { Boiler(draw, a, b, wide, scale, alpha, grand); return; }
        var back = ImGui.GetColorU32(fill ?? Ui.BackColor with { W = Ui.BackColor.W * alpha });
        var (x, y) = (new Vector2(wide, 0), new Vector2(0, wide));
        draw.AddQuadFilled(a + x * 2, new(b.X, a.Y), new(b.X, min.Y), min, back);
        draw.AddQuadFilled(a + y * 2, min, new(min.X, b.Y), new(a.X, b.Y), back);
        draw.AddQuadFilled(new(min.X, max.Y), max, b - x * 2, new(min.X, b.Y), back);
        draw.AddQuadFilled(new(max.X, min.Y), new(b.X, min.Y), b - y * 2, max, back);
        Hull(draw, a, b, wide * 2, wide, scale, alpha, grand);
    }

    // Les traits : contour discret, halo, les deux angles au néon, et l'onglet penché en haut à droite. clear : faux là où il ne faut rien dessiner.
    public static void Hull(ImDrawListPtr draw, Vector2 a, Vector2 b, float cut, float band, float scale, float alpha, bool grand = true, Func<Vector2, bool>? clear = null)
    {
        var size = b - a;
        cut = MathF.Min(cut, MathF.Min(size.X, size.Y) * 0.3f);
        uint Shade(Vector4 color, float strong) => ImGui.GetColorU32(color with { W = strong * alpha });
        bool Free(float x, float y) => clear == null || clear(new Vector2(x, y));
        var corners = new[] { new Vector2(a.X + cut, a.Y), new(b.X, a.Y), new(b.X, b.Y - cut), new(b.X - cut, b.Y), new(a.X, b.Y), new(a.X, a.Y + cut) };
        for (var i = 0; i < 6; i++)
        {
            var (from, to) = (corners[i], corners[(i + 1) % 6]);
            if (clear != null && !clear((from + to) / 2)) continue;
            for (var halo = 3; halo > 0; halo--) draw.AddLine(from, to, Shade(Main, 0.07f), halo * 3.5f * scale);
            draw.AddLine(from, to, Shade(Wire(Main), 0.9f), MathF.Max(1, scale));
        }

        var thick = MathF.Max(1, 2.2f * scale);
        var (wide, tall) = (MathF.Min(90 * scale, size.X * 0.22f), MathF.Min(46 * scale, size.Y * 0.25f));
        if (Free(a.X + cut, a.Y + cut)) Angle(new(a.X, a.Y + cut + tall), new(a.X, a.Y + cut), new(a.X + cut, a.Y), new(a.X + cut + wide, a.Y), Main);
        if (Free(b.X - cut, b.Y - cut)) Angle(new(b.X, b.Y - cut - tall), new(b.X, b.Y - cut), new(b.X - cut, b.Y), new(b.X - cut - wide, b.Y), Second);
        if (!grand || size.X < 130 * scale || size.Y < 44 * scale) return;
        if (Free(b.X - wide / 2, a.Y + band))
        {
            var tab = MathF.Min(68 * scale, size.X * 0.16f);
            Slash(b.X - tab, b.X, 0, 1);
            for (var i = 1; i < 3; i++) Slash(b.X - tab - i * 14 * scale, b.X - tab - i * 14 * scale + 8 * scale, band, 0.5f);

            // Le bord gauche penche toujours, le droit seulement pour les deux petits traits.
            void Slash(float from, float to, float lean, float strong) => draw.AddQuadFilled(new(from, a.Y), new(to, a.Y), new(to + lean, a.Y + band), new(from + band, a.Y + band), Shade(Main, strong));
        }

        if (!Free(a.X + 30 * scale, b.Y - band)) return;
        var low = b.Y - band * 0.55f;
        foreach (var (from, to) in new[] { (9f, 40f), (45f, 52f), (57f, 60f) }) draw.AddLine(new(a.X + from * scale, low), new(a.X + to * scale, low), Shade(Second, 0.6f), MathF.Max(1, 1.4f * scale));

        void Angle(Vector2 p, Vector2 q, Vector2 r, Vector2 s, Vector4 color)
        {
            draw.AddLine(p, q, Shade(color, 1), thick);
            draw.AddLine(q, r, Shade(color, 1), thick);
            draw.AddLine(r, s, Shade(color, 1), thick);
        }
    }

    // Le circuit sous un titre : un bout de néon, un trait neutre qui descend d'un cran, un point.
    public static void Circuit(ImDrawListPtr draw, Vector2 from, float wide, float scale, float alpha)
    {
        var (step, drop, thin) = (MathF.Min(100 * scale, wide * 0.25f), 6 * scale, MathF.Max(1, scale));
        var wire = ImGui.GetColorU32(Wire(Main) with { W = 0.9f * alpha });
        var (bend, end) = (from + new Vector2(wide - step, 0), from + new Vector2(wide, drop));
        draw.AddLine(from, bend, wire, thin);
        draw.AddLine(bend, bend + new Vector2(drop), wire, thin);
        draw.AddLine(bend + new Vector2(drop), end, wire, thin);
        draw.AddLine(from, from + new Vector2(MathF.Min(80 * scale, wide * 0.3f), 0), ImGui.GetColorU32(Main with { W = alpha }), MathF.Max(1, 1.6f * scale));
        draw.AddCircleFilled(end, 2.4f * scale, ImGui.GetColorU32(Second with { W = alpha }));
    }

    // --- « Vapeur » : cadre de métal riveté, lampe et tuyaux de cuivre. Main est le métal, Second la lampe.
    private static readonly Vector4 Shine = new(1, 0.96f, 0.82f, 1);

    // Un métal éclairé d'en haut à gauche : 0 dans l'ombre, 0,5 sa couleur, 1 son reflet.
    public static Vector4 Metal(Vector4 color, float light) => (light < 0.5f
        ? Vector4.Lerp(color * 0.24f, color * 0.8f, Math.Clamp(light * 2, 0, 1))
        : Vector4.Lerp(color * 0.8f, Vector4.Lerp(color, Shine, 0.62f), Math.Clamp(light * 2 - 1, 0, 1))) with { W = 1 };

    private static Vector4 Copper => Vector4.Lerp(Main, new Vector4(0.87f, 0.47f, 0.29f, 1), 0.65f) with { W = 1 };

    // Un cadre de métal, vers l'intérieur : deux biseaux par côté, des reflets le long, un filet noir de part et d'autre.
    public static void Plating(ImDrawListPtr draw, Vector2 a, Vector2 b, float thick, Vector4 color, float alpha, Func<Vector2, bool>? clear = null)
    {
        var scale = ImGuiHelpers.GlobalScale;
        thick = MathF.Max(2, MathF.Round(thick));
        var half = MathF.Ceiling(thick / 2);
        var thin = MathF.Max(1, MathF.Round(scale * 0.8f));
        uint Lit(float light, float shine) => ImGui.GetColorU32(Metal(color, light + shine) with { W = alpha });
        var dark = ImGui.GetColorU32(new Vector4(0.05f, 0.027f, 0.012f, 0.9f * alpha));
        // Lumière du bord extérieur, du milieu, du bord intérieur.
        Side(a.X, b.X, a.Y, 1, true, 0.9f, 0.52f, 0.2f);
        Side(a.X, b.X, b.Y, -1, true, 0.16f, 0.44f, 0.74f);
        Side(a.Y, b.Y, a.X, 1, false, 0.82f, 0.5f, 0.24f);
        Side(a.Y, b.Y, b.X, -1, false, 0.22f, 0.46f, 0.7f);

        void Side(float from, float to, float edge, int way, bool flat, float outer, float middle, float inner)
        {
            var step = MathF.Max(12, 46 * scale);
            var (one, two, three) = (edge, edge + half * way, edge + thick * way);
            for (var at = from; at < to; at += step)
            {
                var end = MathF.Min(to, at + step);
                if (clear != null && !clear(flat ? new((at + end) / 2, edge) : new(edge, (at + end) / 2))) continue;
                var (s, e) = (Gleam(at - from), Gleam(end - from));
                Strip(one, two, outer, middle);
                Strip(two, three, middle, inner);
                Line(edge - thin * way, edge);
                Line(three, three + thin * way);

                void Strip(float p, float q, float light, float next)
                {
                    var (l, h) = way > 0 ? (light, next) : (next, light); // du haut vers le bas, ou de la gauche vers la droite
                    var (low, high) = (MathF.Min(p, q), MathF.Max(p, q));
                    if (flat) draw.AddRectFilledMultiColor(new(at, low), new(end, high), Lit(l, s), Lit(l, e), Lit(h, e), Lit(h, s));
                    else draw.AddRectFilledMultiColor(new(low, at), new(high, end), Lit(l, s), Lit(h, s), Lit(h, e), Lit(l, e));
                }

                void Line(float p, float q)
                {
                    var (low, high) = (MathF.Min(p, q), MathF.Max(p, q));
                    draw.AddRectFilled(flat ? new(at, low) : new(low, at), flat ? new(end, high) : new(high, end), dark);
                }
            }

            float Gleam(float at) => 0.13f * MathF.Sin(at / scale * 0.031f + 0.9f);
        }
    }

    public static void Rivet(ImDrawListPtr draw, Vector2 at, float size, Vector4 color, float alpha)
    {
        if (size < 1) return;
        draw.AddCircleFilled(at + new Vector2(0, size * 0.3f), size * 1.2f, ImGui.GetColorU32(new Vector4(0, 0, 0, 0.55f * alpha)));
        draw.AddCircleFilled(at, size, ImGui.GetColorU32(Metal(color, 0.3f) with { W = alpha }));
        draw.AddCircleFilled(at - new Vector2(size * 0.14f), size * 0.74f, ImGui.GetColorU32(Metal(color, 0.58f) with { W = alpha }));
        draw.AddCircleFilled(at - new Vector2(size * 0.3f), size * 0.36f, ImGui.GetColorU32(Metal(color, 1) with { W = alpha }));
    }

    public static void Cog(ImDrawListPtr draw, Vector2 at, float size, Vector4 color, float alpha)
    {
        if (Picture("rouage") is not { } image) return;
        draw.AddImage(image, at - new Vector2(size), at + new Vector2(size), Vector2.Zero, Vector2.One, ImGui.GetColorU32(Metal(color, 0.8f) with { W = alpha }));
    }

    // Le cadre entier : métal, ferrures aux angles, engrenages qui dépassent en haut à droite. first : 1 si un dessin occupe déjà le premier angle.
    public static void Boiler(ImDrawListPtr draw, Vector2 a, Vector2 b, float thick, float scale, float alpha, bool grand = true, Func<Vector2, bool>? clear = null, int first = 0)
    {
        var size = b - a;
        if (grand && size.X > 280 * scale && size.Y > 220 * scale)
        {
            // Seulement ce qui dépasse : le bas reste derrière la fenêtre.
            draw.PushClipRect(new(a.X, a.Y - 60 * scale), new(b.X, a.Y), true);
            foreach (var (x, y, big, copper) in new[] { (84f, -5f, 20f, false), (40f, 4f, 31f, true) })
            {
                var at = new Vector2(b.X - x * scale, a.Y + y * scale);
                if (clear == null || clear(at - new Vector2(0, 16 * scale))) Cog(draw, at, big * scale, copper ? Copper : Main, alpha);
            }

            draw.PopClipRect();
        }

        Plating(draw, a, b, thick, Main, alpha, clear);
        if (Picture("ferrure") is not { } plate) return;
        var side = MathF.Min((grand ? 27 : 19) * scale, MathF.Min(size.X, size.Y) * 0.36f);
        if (side < 9 * scale) return;
        var tint = ImGui.GetColorU32(Metal(Main, 0.86f) with { W = alpha });
        for (var i = first; i < 4; i++)
        {
            var (right, low) = (i % 2 == 1, i > 1);
            // Elle dépasse d'un point du cadre.
            var tip = new Vector2(right ? b.X + scale : a.X - scale, low ? b.Y + scale : a.Y - scale);
            var into = new Vector2(right ? -1 : 1, low ? -1 : 1);
            if (clear != null && !clear(tip + into * side / 2)) continue;
            var end = tip + into * side;
            draw.AddImage(plate, Vector2.Min(tip, end), Vector2.Max(tip, end), new Vector2(right ? 1 : 0, low ? 1 : 0), new Vector2(right ? 0 : 1, low ? 0 : 1), tint);
        }
    }

    // Le grain du cuir, répété sans couture.
    private static void Hide(ImDrawListPtr draw, Vector2 min, Vector2 max, float alpha)
    {
        if (Picture("cuir") is not { } image) return;
        var tile = MathF.Round(256 * ImGuiHelpers.GlobalScale);
        var color = ImGui.GetColorU32(new Vector4(1, 1, 1, 0.14f * alpha));
        for (var y = min.Y; y < max.Y; y += tile)
            for (var x = min.X; x < max.X; x += tile)
            {
                var end = Vector2.Min(max, new Vector2(x, y) + new Vector2(tile));
                draw.AddImage(image, new(x, y), end, Vector2.Zero, (end - new Vector2(x, y)) / tile, color);
            }
    }

    // Ligne choisie : éclairée par une lampe, tenue par un rivet.
    private static void Lamp(ImDrawListPtr draw, Vector2 at, Vector2 size)
    {
        var scale = ImGuiHelpers.GlobalScale;
        var (strong, pale) = (ImGui.GetColorU32(Second with { W = 0.46f }), ImGui.GetColorU32(Second with { W = 0.05f }));
        draw.AddRectFilledMultiColor(at, at + size, strong, pale, pale, strong);
        draw.AddRect(at, at + size, ImGui.GetColorU32(Metal(Main, 0.5f) with { W = 0.8f }), 0, ImDrawFlags.None, MathF.Max(1, MathF.Round(scale)));
        var wide = MathF.Round(4 * scale);
        draw.AddRectFilled(at, at + new Vector2(wide, size.Y), ImGui.GetColorU32(Second with { W = 1 }));
        draw.AddRectFilled(at, at + new Vector2(MathF.Max(1, wide * 0.4f), size.Y), ImGui.GetColorU32(Vector4.Lerp(Second, Vector4.One, 0.6f) with { W = 1 }));
        if (size.X > 90 * scale) Rivet(draw, at + new Vector2(size.X - 9 * scale, size.Y / 2), 2.6f * scale, Main, 1);
    }

    // Un tuyau de cuivre et ses trois raccords, sous un titre.
    public static void Pipe(ImDrawListPtr draw, Vector2 from, float wide, float scale, float alpha)
    {
        Tube(from - new Vector2(0, 2 * scale), from + new Vector2(wide, 2 * scale), Copper);
        foreach (var x in new[] { 0, wide / 2, wide }) Tube(from + new Vector2(x - 3.5f * scale, -4 * scale), from + new Vector2(x + 3.5f * scale, 4 * scale), Main);

        void Tube(Vector2 a, Vector2 b, Vector4 color) => Round(draw, a, b, color, scale, alpha);
    }

    // Un cylindre couché, ou une plaque bombée : sombre, reflet, couleur, sombre.
    public static void Round(ImDrawListPtr draw, Vector2 a, Vector2 b, Vector4 color, float scale, float alpha)
    {
        var line = new Vector2(MathF.Max(1, 0.9f * scale));
        draw.AddRectFilled(a - line, b + line, ImGui.GetColorU32(new Vector4(0.05f, 0.027f, 0.012f, 0.9f * alpha)));
        var stops = new[] { (0f, 0.34f), (0.24f, 0.95f), (0.6f, 0.5f), (1f, 0.14f) };
        for (var i = 1; i < stops.Length; i++)
        {
            var ((y, light), (y2, light2)) = (stops[i - 1], stops[i]);
            var (top, low) = (ImGui.GetColorU32(Metal(color, light) with { W = alpha }), ImGui.GetColorU32(Metal(color, light2) with { W = alpha }));
            draw.AddRectFilledMultiColor(new(a.X, a.Y + (b.Y - a.Y) * y), new(b.X, a.Y + (b.Y - a.Y) * y2), top, top, low, low);
        }
    }

    public static ImTextureID? Drawing(string name) => Picture(name);
    private static ImTextureID? Picture(string name) => Plugin.Textures.GetFromManifestResource(typeof(Theme).Assembly, $"Encre.{name}.png").GetWrapOrDefault()?.Handle;

    // Cadre de la fenêtre courante : bords irréguliers et grands coins dorés, angles coupés au néon, ou métal riveté. Rien dans le thème « Classique ».
    // logo : l'icône du plugin occupe déjà le coin du haut à gauche. grand : la fenêtre a la place pour les coins entiers et un titre au milieu.
    // plain : des lignes ou un titre touchent le bord, les coins sont sans losange. first : 1 si un dessin occupe déjà le premier coin.
    public static void Frame(float alpha = 1, bool logo = false, bool grand = false, bool plain = false, int first = 0, bool corners = true, bool motif = true, bool torn = true, int grand_ = 0)
    {
        if (!On || alpha <= 0) return;
        var scale = ImGuiHelpers.GlobalScale;
        var draw = ImGui.GetWindowDrawList();
        var min = ImGui.GetWindowPos();
        var max = min + ImGui.GetWindowSize();
        if (World > 0)
        {
            if (!logo) Scenery(draw, min, max, scale, alpha);
            var wall = new Vector2(MathF.Round(5 * scale));
            draw.PushClipRectFullScreen();
            Walls(draw, min - wall, max + wall, scale, alpha);
            draw.PopClipRect();
            return;
        }

        if (Steam)
        {
            if (!logo) Hide(draw, min, max, alpha);
            var band = new Vector2(MathF.Round(6 * scale));
            draw.PushClipRectFullScreen();
            Boiler(draw, min - band, max + band, band.X, scale, alpha, first: logo ? 1 : first);
            draw.PopClipRect();
            return;
        }

        if (Cyber)
        {
            draw.PushClipRectFullScreen();
            Shell(draw, min, max, MathF.Round(7 * scale), scale, alpha);
            draw.PopClipRect();
            return;
        }

        draw.PushClipRectFullScreen(); // la fenêtre coupe sinon le motif à sa marge intérieure, loin du bord
        if (motif && grand_ > 0) Large(draw, min, max, scale, 0.4f * alpha, grand_);
        else if (motif) Motif(draw, min, max, scale, 0.34f * alpha, !logo, key: logo || grand ? 0 : ImGui.GetID("motif"));
        if (torn) Edges(draw, min, max, scale, Ui.BackColor with { W = alpha < 1 ? alpha : Ui.BackColor.W });
        // Dans une petite fenêtre, le titre et la croix touchent le bord : coins plus petits.
        for (var i = logo ? 1 : first; i < 4 && corners; i++) Corner(draw, min, max, i, scale, alpha, grand || logo ? 34 : 24, grand || logo ? 5 : 4, !plain && (grand || logo || i != 1));
        draw.PopClipRect();
    }

    // « Belle Époque » : un motif Art déco qui naît dans un ou deux angles, puis s'efface.
    // both : faux si quelque chose occupe déjà le haut. clear : faux là où il ne faut rien dessiner.
    // key : propre à chaque fenêtre, il choisit le dessin et ses angles ; 0 : les losanges, en bas à droite et en haut à gauche.
    public static void Motif(ImDrawListPtr draw, Vector2 min, Vector2 max, float scale, float strong, bool both = true, Func<Vector2, bool>? clear = null, uint key = 0)
    {
        key ^= key >> 15;
        var (kind, place) = (key % 6, key / 6 % 4);
        var least = MathF.Min(max.X - min.X, max.Y - min.Y);
        if (least < 110 * scale || Picture(kind == 0 ? "motif" : "motif" + (kind + 1)) is not { } image) return;
        var color = ImGui.GetColorU32(Ui.Gold with { W = strong });
        var (large, small) = (MathF.Min(300 * scale, least * 0.9f), least > 220 * scale ? MathF.Min(200 * scale, least * 0.5f) : 0);
        var (low, left) = (new Vector2(min.X, max.Y), new Vector2(-1, 1));
        switch (place)
        {
            case 0: From(max, -Vector2.One, large); if (both) From(min, Vector2.One, small); break;
            case 1: From(low, -left, large); if (both) From(new(max.X, min.Y), left, small); break;
            case 2: // les deux angles du bas, sans se toucher
                var half = MathF.Min(large * 0.85f, (max.X - min.X) * 0.5f);
                From(max, -Vector2.One, half);
                From(low, -left, half);
                break;
            default: From(max, -Vector2.One, MathF.Min(380 * scale, least)); break; // un seul, plus grand
        }

        // Seize carreaux, pour s'arrêter net sous une fenêtre posée par-dessus. way : vers l'intérieur de la fenêtre.
        void From(Vector2 corner, Vector2 way, float side)
        {
            for (var i = 0; i < 16 && side > 0; i++)
            {
                var (u, v) = (new Vector2(i % 4, i / 4) / 4, new Vector2(i % 4 + 1, i / 4 + 1) / 4);
                var (a, b) = (corner + u * side * way, corner + v * side * way);
                if (clear != null && !clear((a + b) / 2)) continue;
                draw.AddImage(image, a, b, Vector2.One - u, Vector2.One - v, color);
            }
        }
    }

    // Un seul grand dessin, dans l'angle du bas à droite. kind : 1 soleil, 2 éventails, 3 losanges.
    private static void Large(ImDrawListPtr draw, Vector2 min, Vector2 max, float scale, float strong, int kind)
    {
        var side = MathF.Min(520 * scale, MathF.Min(max.X - min.X, max.Y - min.Y));
        if (side < 60 * scale || Picture("grand" + Math.Clamp(kind, 1, 3)) is not { } image) return;
        draw.AddImage(image, max - new Vector2(side), max, Vector2.Zero, Vector2.One, ImGui.GetColorU32(Ui.Gold with { W = strong }));
    }

    // Un nombre propre à un nom, le même à chaque lancement.
    public static uint Key(string name) => name.Aggregate(2166136261u, (h, c) => (h ^ c) * 16777619u);

    // Le fond de nos fenêtres, à la taille d'une barre : encre et bords déchirés, ou les bords du thème. Sans thème : arrondi, avec un liseré en haut.
    public static void Plank(ImDrawListPtr draw, Vector2 min, Vector2 max, Vector4 ink, Vector4 strip)
    {
        var scale = ImGuiHelpers.GlobalScale;
        var least = MathF.Min(max.X - min.X, max.Y - min.Y);
        if (least <= 0) return;
        var color = ImGui.GetColorU32(ink);
        if (Cyber || Steam || World > 0) { Shell(draw, min, max, MathF.Round(4 * scale), scale, 1, false, ink); return; }
        if (On)
        {
            draw.AddRectFilled(min, max, color);
            Edges(draw, min, max, Math.Clamp(least * 0.024f, 0.4f * scale, scale), ink, pace: scale * 0.8f);
            return;
        }

        var round = MathF.Min(MathF.Round(5 * scale), least / 3);
        draw.AddRectFilled(min, max, color, round);
        draw.PushClipRect(min, new Vector2(max.X, min.Y + MathF.Max(2, MathF.Round(2 * scale))), true);
        draw.AddRectFilled(min, max, ImGui.GetColorU32(strip), round);
        draw.PopClipRect();
    }

    // Le papier d'encre déchiré des info-bulles : de grands bords irréguliers, sans coin doré.
    public static void Scrap()
    {
        var (draw, min, scale) = (ImGui.GetWindowDrawList(), ImGui.GetWindowPos(), ImGuiHelpers.GlobalScale);
        var max = min + ImGui.GetWindowSize();
        Motif(draw, min, max, scale, 0.22f, key: 3);
        draw.PushClipRectFullScreen();
        Edges(draw, min, max, 2.3f * scale, Ui.BackColor, pace: 1.1f * scale);
        draw.PopClipRect();
    }

    // Les quatre bords déchirés, vers l'extérieur (vers l'intérieur si unit est négatif ; pace donne alors la longueur). clear : faux là où il ne faut rien dessiner.
    public static void Edges(ImDrawListPtr draw, Vector2 min, Vector2 max, float unit, Vector4 ink, Func<Vector2, bool>? clear = null, float? pace = null)
    {
        if (Picture("bord") is not { } image) return;
        var color = ImGui.GetColorU32(ink);
        var run = pace ?? unit;
        var (x, y) = (new Vector2(1, 0), new Vector2(0, 1));
        // Le haut et le bas dépassent un peu, comme les côtés : les angles se rejoignent sans cran.
        var join = new Vector2(3 * MathF.Abs(unit), 0);
        Side(min - join, x, -y, max.X - min.X + join.X * 2, 0);
        Side(new Vector2(min.X, max.Y) - join, x, y, max.X - min.X + join.X * 2, 310);
        Side(new Vector2(min.X, min.Y), y, -x, max.Y - min.Y, 560);
        Side(new Vector2(max.X, min.Y), y, x, max.Y - min.Y, 130);

        void Side(Vector2 from, Vector2 along, Vector2 outward, float length, float start)
        {
            const float long_ = 1024, high = 6.5f, step = 64; // l'image, en unités du croquis
            const float top = 0.5f / 13, low = 1 - top; // à un demi-point de ses bords, sinon le bas de l'image revient en haut : un trait fin au-dessus du cadre
            for (var at = 0f; at < length; at += step * run)
            {
                var end = MathF.Min(length, at + step * run);
                if (clear != null && !clear(from + along * (at + end) / 2)) continue;
                // Un aller, puis un retour : le dessin se répète sans couture.
                var (u0, u1) = (Fold((start + at / run) / long_), Fold((start + end / run) / long_));
                var (a, b) = (from + along * at, from + along * end);
                draw.AddImageQuad(image, a + outward * high * unit, b + outward * high * unit, b - outward * 0.5f * MathF.Sign(unit), a - outward * 0.5f * MathF.Sign(unit), new Vector2(u0, top), new Vector2(u1, top), new Vector2(u1, low), new Vector2(u0, low), color);
            }
        }

        static float Fold(float u) => u % 2 <= 1 ? u % 2 : 2 - u % 2;
    }

    // Un coin Art déco : deux filets parallèles à pan coupé, une diagonale et un losange.
    // which : haut gauche, haut droite, bas gauche, bas droite. unit : taille d'une unité du croquis. Il rapetisse dans une petite fenêtre.
    // gem : sans losange là où se trouve la croix de fermeture.
    public static void Corner(ImDrawListPtr draw, Vector2 min, Vector2 max, int which, float unit, float alpha, float most = 34, float gap = 5, bool gem = true)
    {
        var (right, low) = (which % 2 == 1, which > 1);
        var size = MathF.Min(most * unit, MathF.Min(max.X - min.X, max.Y - min.Y) * 0.32f);
        if (size < 12 * unit) return;
        var (k, inset) = (size / 59, gap * unit);
        Vector2 P(float x, float y) => new(right ? max.X - inset - x * k : min.X + inset + x * k, low ? max.Y - inset - y * k : min.Y + inset + y * k);
        uint Gold(float strong) => ImGui.GetColorU32(Ui.Gold with { W = strong * alpha });
        var thick = MathF.Max(1, 1.3f * unit);
        void Path(float from, float cut, uint color)
        {
            draw.AddLine(P(from, 59), P(from, cut), color, thick);
            draw.AddLine(P(from, cut), P(cut, from), color, thick);
            draw.AddLine(P(cut, from), P(59, from), color, thick);
        }

        Path(0, 13, Gold(0.95f));
        Path(6, 17, Gold(0.45f));
        if (!gem) return;
        draw.AddLine(P(0, 25), P(25, 0), Gold(0.8f), thick);
        draw.AddQuadFilled(P(13, 7.5f), P(18.5f, 13), P(13, 18.5f), P(7.5f, 13), Gold(1));
    }

    // Milieu d'un filet de titre : un losange entre deux pointes, le trait s'arrêtant de part et d'autre.
    // half : demi-longueur du filet, qui s'éteint à gauche.
    public static void Jewel(ImDrawListPtr draw, Vector2 at, float half, float scale, float alpha)
    {
        var (none, full_, pale) = (ImGui.GetColorU32(Ui.Gold with { W = 0 }), ImGui.GetColorU32(Ui.Gold with { W = 0.85f * alpha }), ImGui.GetColorU32(Ui.Gold with { W = 0.5f * alpha }));
        var thin = MathF.Max(1, 1.2f * scale) / 2;
        draw.AddRectFilledMultiColor(at - new Vector2(half, thin), at + new Vector2(-22 * scale, thin), none, full_, full_, none);
        draw.AddRectFilled(at + new Vector2(22 * scale, -thin), at + new Vector2(half, thin), pale);
        var gold = ImGui.GetColorU32(Ui.Gold with { W = alpha });
        void Gem(float size, bool full)
        {
            var (a, b, c, d) = (at - new Vector2(0, size), at + new Vector2(size, 0), at + new Vector2(0, size), at - new Vector2(size, 0));
            if (full) draw.AddQuadFilled(a, b, c, d, gold);
            else draw.AddQuad(a, b, c, d, gold, MathF.Max(1, 0.9f * scale));
        }

        Gem(7 * scale, false);
        Gem(3 * scale, true);
        foreach (var side in new[] { -1f, 1f })
            draw.AddTriangle(at + new Vector2(20 * side, 0) * scale, at + new Vector2(12 * side, -4) * scale, at + new Vector2(12 * side, 4) * scale, gold, MathF.Max(1, 0.8f * scale));
    }

}
