using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility;

namespace JolieAuras;

// Les icônes, les cadres et les barres vus par le thème. Il passe par-dessus les réglages du plugin au moment de dessiner, sans jamais les changer :
// sans thème, tout redevient comme choisi. Le dessin est commun à Jolie-UI et à Jolie-Auras.
internal static class Looks
{
    // 0 : les réglages du plugin.
    public static readonly string[] Styles = { "Filet", "Pans coupés", "Petits coins", "Encre" };
    public static readonly string[] Textures = { "Encre lisse", "Pinceau", "Aquarelle", "Laiton", "Craie" };
    public static readonly string[] Letters = { "Palatino partout", "Palatino sauf les chiffres" };
    // « Cyber » : à la suite des précédents.
    public static readonly string[] Chips = { "Coupe", "Viseur", "Puce", "Trait" };
    public static readonly string[] Signals = { "Rayée", "Segments", "Lisse, lumineuse", "Données" };
    public static readonly string[] Codes = { "Bahnschrift partout", "Bahnschrift sauf les chiffres" };
    // « Vapeur » : à la suite encore.
    public static readonly string[] Plates = { "Rivets", "Hublot", "Rouages", "Cuir cousu" };
    public static readonly string[] Pipes = { "Tube de verre", "Manomètre", "Cuivre martelé", "Vapeur" };
    public static readonly string[] Serifs = { "Cambria partout", "Cambria sauf les chiffres" };
    // Les thèmes « voyage » : deux bordures et une texture chacun, à la suite.
    public static readonly string[] Estates = { "Ornée", "Filet" };
    // « Belle Époque » : les textures de Jolie-Auras, à la suite de toutes les autres.
    public static readonly string[] Cloths = { "Lisse", "Dégradé", "Satin", "Verre", "Brosse", "Raye", "Grain", "Cristal", "Carbone" };
    public static readonly string[] Weaves = { "Celle du thème", "Lisse, lumineuse" };
    // « Belle Époque » : quatre contours de barres en plus, à la suite de tout le reste.
    public static readonly string[] Lines = { "Encre aux deux bouts", "Coup de pinceau derrière", "Filet et losanges", "Trait fin", "Peinture discrète", "Peinture et filet doré", "Peinture sauvage", "Aquarelle sur encre", "Aplat net sur encre", "Papier déchiré", "Peinture fondue", "Peinture en biseau", "Peinture en relief", "Peinture fine (petites barres)", "Tache d'encre", "Peinture discrète, bouts fondus", "Calligraphie", "Sillons", "Deux passages", "Effilochée", "Mèches", "Par touches" };
    public const int Ends = 27, Stroke = 28, Jewels = 29, Fine = 30, Paint = 31, Gilded = 32, Slim = 40, LastLine = 48;
    private static readonly string[] Paints = { "doux", "brosse", "sauvage", "aqua", "aplat", "papier", "fondu", "biais", "relief", "fin", "tache", "nette", "plume", "sillons", "passages", "effiloche", "meches", "touches" };
    private const int Estate = 13, LastEdge = 26, Woven = 14, LastCloth = 20;
    public static int Cloth(int choice) => choice > Textures.Length ? choice - Textures.Length + LastCloth : choice;
    private static Realm Home(int style) => Realm.All[(style - Estate) / 2];
    private const int Bolts = 9, Porthole = 10, Cogs = 11, Hide = 12, Glass = 10, Cloud = 13;
    private const int Plain = 1, Cut = 2, Corners = 3, Torn = 4, Slit = 5, Aim = 6, Chip = 7, Line = 8, Striped = 6, Data = 9;

    public static int Icons { get; private set; }
    public static int Frames { get; private set; }
    public static int Texture { get; private set; }
    public static int Text { get; private set; }
    private static Vector4 accent = Vector4.One, second = Vector4.One;

    public static void Take((int Icons, int Frames, int Texture, int Text, int Jobs, Vector4 Accent, Vector4 Second) told) =>
        (Icons, Frames, Texture, Text, accent, second) = (Math.Clamp(told.Icons, 0, LastEdge), Math.Clamp(told.Frames, 0, LastLine), Math.Clamp(told.Texture, 0, LastCloth + Cloths.Length), Math.Clamp(told.Text, 0, 6), told.Accent, told.Second);

    // Les modules de Jolie-Auras qui peuvent avoir leur propre style de cadres et de barres, réglés dans Jolie-UI.
    public static readonly (string Key, string Name)[] Modules =
    {
        ("joueur", "Mon cadre"), ("cible", "Cible"), ("ciblecible", "Cible de la cible"), ("focalisation", "Focalisation"), ("groupe", "Groupe"), ("alliance", "Alliance"), ("inimitie", "Liste d'inimitié"),
        ("nameplates", "Nameplates"), ("noms", "Noms des joueurs"), ("incantation", "Mon incantation"), ("incantationcible", "Incantation de la cible"), ("gcd", "GCD"),
        ("jauges", "Jauges et barres de suivi"), ("auras", "Buffs et débuffs en barres"), ("journal", "Journal"), ("experience", "Barre d'expérience"), ("infos", "Barres d'info"),
    };

    private static readonly Dictionary<string, int> apart = new();
    private static readonly Dictionary<string, int> details = new(); // « journal.texture » : ce qu'un module a en plus de son contour

    // « cible=32;groupe=0 » : les modules absents suivent le style commun.
    // « fondu », « encre » (rouge, vert et bleu) et « opacite » ne sont pas des modules : ils règlent toutes les barres peintes.
    public static void Divide(string told)
    {
        apart.Clear();
        details.Clear();
        (Melt, Ink, Dense) = (false, Black0, 1);
        foreach (var one in told.Split(';', StringSplitOptions.RemoveEmptyEntries))
            if (one.Split('=') is [var key, var style] && int.TryParse(style, out var number))
                switch (key)
                {
                    case "fondu": Melt = number > 0; break;
                    case "encre": Ink = number & 0xFFFFFF; break;
                    case "opacite": Dense = Math.Clamp(number, 0, 100) / 100f; break;
                    case var _ when key.Contains('.'): details[key] = number; break;
                    default: apart[key] = Math.Clamp(number, 0, LastLine); break;
                }
    }

    // Le style d'un module, le temps de le dessiner : « using var own = Looks.Of("cible"); ».
    public static IDisposable? Of(string module)
    {
        var style = apart.GetValueOrDefault(module, Frames);
        var (texture, text) = (Math.Clamp(Told(module, "texture", Texture), 0, LastCloth + Cloths.Length), Math.Clamp(Told(module, "texte", Text), 0, 6));
        if (style == Frames && texture == Texture && text == Text) return null;
        var back = new Back(Icons, Frames, Texture, Text);
        (Frames, Texture, Text) = (style, texture, text);
        return back;
    }

    // Un réglage donné par Jolie-UI pour ce module, sinon le nôtre.
    public static int Told(string module, string what, int mine) => details.Count == 0 ? mine : details.GetValueOrDefault($"{module}.{what}", mine);

    // Un style de contour précis, le temps d'un dessin ; 0 : aucun.
    public static IDisposable? As(int style)
    {
        if (style == Frames) return null;
        var back = new Back(Icons, Frames, Texture, Text);
        Frames = Math.Clamp(style, 0, LastLine);
        return back;
    }

    // Les contours encore proposés en « Belle Époque », les mêmes que dans Jolie-UI.
    public static readonly int[] Offered = { 1, Jewels, Paint, 42, 43, 44, 45, 46, 47, 48 };
    public static string NameOf(int style) => style >= Ends ? Lines[style - Ends] : Styles[style - 1];

    // Sans le thème, le temps d'un module qui garde son allure : « using var plain = Looks.Aside(); ».
    public static IDisposable Aside()
    {
        var back = new Back(Icons, Frames, Texture, Text);
        (Icons, Frames, Texture, Text) = (0, 0, 0, 0);
        return back;
    }

    private sealed class Back(int icons, int frames, int texture, int text) : IDisposable
    {
        public void Dispose() => (Icons, Frames, Texture, Text) = (icons, frames, texture, text);
    }

    private static Dalamud.Interface.Textures.TextureWraps.IDalamudTextureWrap? Picture(string name) => Plugin.Textures.GetFromManifestResource(typeof(Looks).Assembly, $"Encre.{name}.png").GetWrapOrDefault();
    // Celles de « Cyber », de « Vapeur » et des thèmes « voyage » sont tracées au pas de l'écran, et non étirées : on les reconnaît à leur image.
    private static readonly ImTextureID[] signals = new ImTextureID[LastCloth + 1];
    public static Dalamud.Interface.Textures.TextureWraps.IDalamudTextureWrap? BarTexture(int texture)
    {
        var image = texture > 0 ? Picture("texture" + texture) : null;
        if (image != null && texture is >= Striped and <= LastCloth) signals[texture] = image.Handle;
        return Weave.Know(image, $"Encre.texture{texture}.png");
    }

    private static float Whole(float value) => MathF.Floor(value + 0.5f);
    private static Vector2 Whole(Vector2 at) => new(Whole(at.X), Whole(at.Y));
    private static uint Black(float alpha) => ImGui.GetColorU32(new Vector4(0, 0, 0, alpha));
    // L'encre d'un fond peint prend la couleur « Fond » du module. Un gris sombre, celui de départ, reste l'encre noire ; sous la moitié d'opacité, elle s'efface.
    private static uint Dye(uint color, float alpha)
    {
        var c = ImGui.ColorConvertU32ToFloat4(color);
        var (high, low) = (MathF.Max(c.X, MathF.Max(c.Y, c.Z)), MathF.Min(c.X, MathF.Min(c.Y, c.Z)));
        var own = Math.Clamp(MathF.Max((high - low - 0.02f) / 0.06f, (high - 0.4f) / 0.1f), 0, 1);
        if (Ink != Black0) own = 0; // une couleur choisie dans Jolie-UI passe avant celle du module
        var ink = new Vector4((Ink >> 16 & 255) / 255f, (Ink >> 8 & 255) / 255f, (Ink & 255) / 255f, 1);
        return ImGui.GetColorU32(Vector4.Lerp(ink, c, own) with { W = alpha * Dense * Math.Clamp(c.W * 2, 0, 1) });
    }

    private static uint Soot(float alpha) => ImGui.GetColorU32(new Vector4(12 / 255f, 11 / 255f, 14 / 255f, alpha));

    // Ce que les pans coupés enlèvent à chaque angle : haut gauche, haut droite, bas gauche, bas droite. En largeur et en hauteur : une barre est penchée.
    private static (Vector2 A, Vector2 B, Vector2 C, Vector2 D) Slices(int style, Vector2 size, bool icon)
    {
        var least = MathF.Min(size.X, size.Y);
        var scale = ImGuiHelpers.GlobalScale;
        switch (style)
        {
            case Cut:
                var all = new Vector2(icon ? least * 0.156f : MathF.Min(11 * scale, least * 0.3f));
                return (all, all, all, all);
            case Chip:
                var some = new Vector2(icon ? least * 0.11f : MathF.Min(7 * scale, least * 0.25f));
                return (some, some, some, some);
            case Porthole:
                var ring = new Vector2(icon ? least * 0.255f : MathF.Min(9 * scale, least * 0.3f)); // un peu plus que l'arrondi, caché sous le métal
                return (ring, ring, ring, ring);
            case Slit when !icon && size.X > size.Y * 4:
                var lean = new Vector2(MathF.Min(size.Y * 0.45f, 14 * scale), size.Y);
                return (lean, default, default, lean);
            case Slit:
                var two = new Vector2(icon ? least * 0.18f : MathF.Min(13 * scale, least * 0.3f));
                return (two, default, default, two);
            case Estate + (Realm.Stars - 1) * 2:
                var soft = new Vector2(icon ? least * 0.09f : MathF.Min(5 * scale, least * 0.2f));
                return (soft, soft, soft, soft);
            default:
                return default;
        }
    }

    // --- Remplissages : un rectangle, privé de ce qui dépasse des pans coupés de sa boîte.
    public static void Fill(ImDrawListPtr draw, Vector2 min, Vector2 max, Vector2 boxMin, Vector2 boxMax, uint color) => Piece(draw, min, max, boxMin, boxMax, color, null, default, default, Frames, false);
    public static void Fill(ImDrawListPtr draw, Vector2 min, Vector2 max, Vector2 boxMin, Vector2 boxMax, uint color, ImTextureID texture, Vector2 from, Vector2 to) => Piece(draw, min, max, boxMin, boxMax, color, texture, from, to, Frames, false);
    public static void Icon(ImDrawListPtr draw, ImTextureID texture, Vector2 min, Vector2 max, Vector2 from, Vector2 to, uint color, int? style = null) => Piece(draw, min, max, min, max, color, texture, from, to, style ?? Icons, true);

    // --- Peinture : un coup de pinceau de couleur sur un coup de pinceau d'encre, à la place du fond et du cadre.
    // Les extrémités de la couleur s'estompent poil par poil, le milieu reste plein ; sinon, elle s'arrête franchement.
    public static bool Melt { get; set; }
    // L'encre derrière : sa couleur, 0xRRVVBB, et son opacité.
    public const int Black0 = 0x0C0B0E;
    public static int Ink { get; set; } = Black0;
    public static float Dense { get; set; } = 1;
    public static bool Painting => Frames >= Paint || Soft;

    // « Coup de pinceau derrière » : l'encre dessous, et la couleur moins haute qu'elle, fondue aux deux bouts.
    public static bool Soft => Frames == Stroke;
    private static bool Long(Vector2 min, Vector2 max) => max.X - min.X >= (max.Y - min.Y) * 1.5f;

    // Le fond d'une barre ou d'un cadre. En peinture, l'encre : elle déborde de la boîte. Un fond rendu invisible le reste.
    public static void Ground(ImDrawListPtr draw, Vector2 min, Vector2 max, uint color, int? style = null)
    {
        var look = style ?? Frames;
        if (look == Stroke && Long(min, max) && Picture("encre1")?.Handle is { } ink)
        {
            if (color >> 24 == 0) return;
            var size = max - min;
            var over = new Vector2(MathF.Min(MathF.Min(22 * ImGuiHelpers.GlobalScale, size.X * 0.08f), size.Y * 0.9f), MathF.Min(size.Y * 0.26f, 12 * ImGuiHelpers.GlobalScale));
            Widen(draw, min, max, MathF.Max(over.X, over.Y));
            draw.AddImage(ink, min - over, max + over, Vector2.Zero, Vector2.One, Dye(color, 0.96f));
            draw.PopClipRect();
            return;
        }

        if (look < Paint) { Piece(draw, min, max, min, max, color, null, default, default, look, false); return; }
        if (color >> 24 == 0 || max.X <= min.X || max.Y <= min.Y) return;
        var tall = max.Y - min.Y > (max.X - min.X) * 1.3f;
        var high = tall ? max.X - min.X : max.Y - min.Y;
        var (side, along) = (MathF.Min(high * 0.22f, 9 * ImGuiHelpers.GlobalScale), MathF.Min(Reach(min, max) * 0.3f, 12 * ImGuiHelpers.GlobalScale));
        // Les petites barres : un contour mince et régulier, qui ne bouche pas l'espace entre deux segments.
        if (look == Slim) (side, along) = (Math.Clamp(high * 0.16f, 1.2f, 2.5f) * ImGuiHelpers.GlobalScale, 2 * ImGuiHelpers.GlobalScale);
        var more = tall ? new Vector2(side, along) : new Vector2(along, side);
        Widen(draw, min, max, MathF.Max(side, along * 4));
        // Bouts fondus : l'encre va un peu plus loin que la couleur, qui y meurt.
        var (low, end) = (min - more, max + more);
        if (Melt && look is Paint or > 41)
        {
            var longer = Reach(min, max) * (look == Paint ? 0.25f : 0.1f);
            if (tall) low.Y -= longer;
            else end.X += longer;
        }

        Brush(draw, low, end, low, end, Dye(color, 1), look, "i");
        draw.PopClipRect();
    }

    // L'unité de longueur des bouts : la hauteur de la barre, moins si elle est grande ou courte.
    private static float Reach(Vector2 min, Vector2 max)
    {
        var size = max - min;
        return MathF.Max(1, MathF.Min(MathF.Min(MathF.Min(size.X, size.Y), 46 * ImGuiHelpers.GlobalScale), MathF.Max(size.X, size.Y) * 0.35f));
    }

    // Un morceau de coup de pinceau : l'attaque au début de la boîte, le corps qui se répète sans s'étirer, et le bout irrégulier centré sur la fin du morceau.
    // L'image compte onze parts : une d'attaque, huit de corps, deux de bout.
    private static void Brush(ImDrawListPtr draw, Vector2 min, Vector2 max, Vector2 boxMin, Vector2 boxMax, uint color, int style, string layer, ImTextureID? cloth = null)
    {
        const float parts = 11, half = 0.5f / 352;
        var tall = boxMax.Y - boxMin.Y > (boxMax.X - boxMin.X) * 1.3f; // debout : du bas vers le haut
        var name = $"peint-{Paints[Math.Clamp(style - Paint, 0, Paints.Length - 1)]}-{layer}";
        var melts = Melt && layer == "c" && style is Paint or > 41;
        if (melts) name = name[..^1] + "f";
        if ((tall ? max.X - min.X : max.Y - min.Y) < 36) name += "-petit";
        if (Picture(name)?.Handle is not { } image) return;
        if (cloth is { } chosen) image = Weave.Get(name, chosen) ?? image;
        var (from, to, first, last) = tall ? (-max.Y, -min.Y, -boxMax.Y, -boxMin.Y) : (min.X, max.X, boxMin.X, boxMax.X);
        // Une barre qui se remplit par la fin : tout est retourné.
        var back = to > last - 1 && from > first + 1;
        if (back) (from, to, first, last) = (-to, -from, -last, -first);
        var (near, far) = tall ? ((min.X - boxMin.X) / (boxMax.X - boxMin.X), (max.X - boxMin.X) / (boxMax.X - boxMin.X)) : ((min.Y - boxMin.Y) / (boxMax.Y - boxMin.Y), (max.Y - boxMin.Y) / (boxMax.Y - boxMin.Y));
        var (length, reach) = (to - from, Reach(boxMin, boxMax) * (style == Slim ? 0.7f : 1));
        var starts = from <= first + 1;
        var thin = length < 3; // une tranche d'un dégradé : le corps seul
        var fit = MathF.Min(1, length / (reach * 2));
        var (head, tip) = (starts && !thin ? reach * fit : 0, thin ? 0 : reach * 2 * fit);
        // Une couleur dit une valeur : son bout est court, et la moitié de la peinture tombe pile dessus (mesuré dans les images). L'encre, elle, garde son long bout.
        var past = 0.5f; // part du bout qui dépasse de la valeur
        if (layer != "i" && !thin)
        {
            // Un morceau qui en suit un autre commence par ses poils, sur la fin du précédent.
            if (melts && !starts && length > reach) (from, head) = (MathF.Max(first, from - reach * 0.3f), reach * 0.8f);
            (tip, past) = melts ? (reach * 0.6f, 0.5f) : (reach * 1.2f, 0.62f);
            tip = MathF.Min(tip, (to - from) * 0.8f);
            head = MathF.Min(head, to - from - tip * (1 - past));
        }

        var over = tip * past;
        // Le corps, à l'aller puis au retour : son dessin est attaché à la boîte, il ne glisse pas quand la barre change.
        var stop = to + over - tip * 0.8f; // le bout apparaît en fondu par-dessus
        var (blend, strong) = (to + over - tip, (color >> 24) / 255f * 0.99f);
        if (head > 0 && from <= first + 1) Quad(from, from + head, 0, 1);
        else if (head > 0)
        {
            // Un morceau au milieu de la barre : le corps apparaît peu à peu sur la fin de l'attaque, sans raccord visible.
            var (rise, join) = (from + head * 0.45f, from + head);
            var lap = MathF.Floor(MathF.Max(0, (join - first) / reach - 1) / 8 + 0.0001f);
            float Spot(float x) => Math.Clamp((x - first) / reach - 1 - lap * 8, 0.06f, 7.94f) is var u && (int)lap % 2 == 0 ? 1 + u : 9 - u;
            Quad(from, rise, 0, 0.45f);
            // L'attaque s'efface d'autant que le corps apparaît : une couleur transparente garde partout la même force.
            const int steps = 6;
            for (var k = 0; k < steps; k++)
            {
                var (p, q) = (k / (float)steps, (k + 1) / (float)steps);
                var (a, b, pale, full) = (rise + (join - rise) * p, rise + (join - rise) * q, p * p * (3 - 2 * p), q * q * (3 - 2 * q));
                Quad(a, b, 0.45f + 0.55f * p, 0.45f + 0.55f * q, Rest(pale), Rest(full));
                Quad(a, b, Spot(a), Spot(b), pale, full);
            }
        }

        for (var at = from + head; at < stop - 0.01f;)
        {
            var place = MathF.Max(0, (at - first) / reach - 1);
            var turn = MathF.Floor(place / 8 + 0.0001f);
            var end = MathF.Min(stop, MathF.Min(at + reach * 2, first + reach * (1 + (turn + 1) * 8)));
            // Sous le bout qui apparaît, le corps s'efface d'autant : sinon une couleur transparente s'y voit en double.
            if (tip > 0) end = at < blend - 0.01f ? MathF.Min(end, blend) : MathF.Min(end, at + (stop - blend) / 6 + 0.01f);
            if (end <= at + 0.01f) break;
            float Fold(float x) => Math.Clamp(((x - first) / reach - 1) - turn * 8, 0.06f, 7.94f) is var u && (int)turn % 2 == 0 ? 1 + u : 9 - u;
            Quad(at, end, Fold(at), Fold(end), Left(at), Left(end));
            at = end;
        }

        if (tip > 0) Quad(to + over - tip, to + over, 9.04f, 11);

        // Ce qu'il faut garder du corps pour que le mélange ait partout la même force.
        float Left(float x)
        {
            if (tip <= 0 || x <= blend || strong <= 0) return 1;
            var r = Math.Clamp((x - blend) / (stop - blend), 0, 1);
            r = r * r * (3 - 2 * r);
            return Rest(r);
        }

        float Rest(float r) => strong <= 0 ? 1 : Math.Clamp((1 - (1 - strong) / (1 - strong * r)) / strong, 0, 1);

        void Quad(float a, float b, float u, float v, float near_ = 1, float far_ = 1)
        {
            var (ua, ub) = (Math.Clamp(u / parts, half, 1 - half), Math.Clamp(v / parts, half, 1 - half));
            if (back) (a, b) = (-a, -b);
            if (tall) draw.AddImageQuad(image, new(min.X, -a), new(min.X, -b), new(max.X, -b), new(max.X, -a), new(ua, near), new(ub, near), new(ub, far), new(ua, far), color);
            else draw.AddImageQuad(image, new(a, min.Y), new(b, min.Y), new(b, max.Y), new(a, max.Y), new(ua, near), new(ub, near), new(ub, far), new(ua, far), color);
            if (near_ >= 1 && far_ >= 1) return;
            var last_ = draw.VtxBuffer.Size;
            for (var i = 0; i < 4 && last_ >= 4; i++) draw.VtxBuffer.Ref(last_ - 4 + i).Col = color & 0xFFFFFF | (uint)((color >> 24) * (i is 0 or 3 ? near_ : far_)) << 24;
        }
    }

    // Un morceau de couleur posé sur le coup de pinceau : rentré en haut et en bas, et qui s'efface vers les deux bouts de la boîte.
    private static void Wash(ImDrawListPtr draw, Vector2 min, Vector2 max, Vector2 boxMin, Vector2 boxMax, uint color, ImTextureID? texture, Vector2 from, Vector2 to)
    {
        var (high, scale) = (boxMax.Y - boxMin.Y, ImGuiHelpers.GlobalScale);
        var inset = high < 5 ? 0 : Whole(Math.Clamp(high * 0.2f, 1, 9 * scale));
        float Down(float y) => boxMin.Y + inset + (y - boxMin.Y) / high * (high - inset * 2);
        var (top, low) = (Whole(Down(min.Y)), MathF.Max(Whole(Down(min.Y)) + 1, Whole(Down(max.Y))));
        var fade = MathF.Min(MathF.Min(high * 0.6f, 20 * scale), (boxMax.X - boxMin.X) * 0.12f);
        // Le fondu commence un peu hors de la boîte, sur l'encre : pas de bord net, et une vie presque vide se voit encore.
        var more = MathF.Min(MathF.Min(high * 0.35f, 10 * scale), (boxMax.X - boxMin.X) * 0.05f);
        fade += more;
        var (left, right) = (min.X <= boxMin.X + 0.5f ? boxMin.X - more : min.X, max.X >= boxMax.X - 0.5f ? boxMax.X + more : max.X);
        float Strong(float x) => Math.Clamp(MathF.Min(x - boxMin.X + more, boxMax.X + more - x) / fade, 0, 1);
        Span<float> cuts = stackalloc float[] { left, Math.Clamp(boxMin.X - more + fade, left, right), Math.Clamp(boxMax.X + more - fade, left, right), right };
        if (texture is { } picture) draw.PushTextureID(picture);
        var (white, alpha) = (ImGui.GetFontTexUvWhitePixel(), color >> 24);
        for (var i = 0; i < 3; i++)
        {
            var (a, b) = (cuts[i], cuts[i + 1]);
            if (b - a < 0.01f) continue;
            draw.PrimReserve(6, 4);
            var first = draw.VtxCurrentIdx;
            foreach (var (x, y) in stackalloc[] { (a, top), (b, top), (b, low), (a, low) })
                draw.PrimWriteVtx(new Vector2(x, y), texture != null ? new Vector2(from.X + Math.Clamp((x - min.X) / (max.X - min.X), 0, 1) * (to.X - from.X), y == top ? from.Y : to.Y) : white, color & 0xFFFFFF | (uint)(alpha * Strong(x)) << 24);
            foreach (var corner in stackalloc[] { 0, 1, 2, 0, 2, 3 }) draw.PrimWriteIdx((ushort)(first + corner));
        }

        if (texture != null) draw.PopTextureID();
    }

    public static void Piece(ImDrawListPtr draw, Vector2 min, Vector2 max, Vector2 boxMin, Vector2 boxMax, uint color, ImTextureID? texture, Vector2 from, Vector2 to, int style, bool icon)
    {
        if (max.X <= min.X || max.Y <= min.Y) return;
        if (!icon && style >= Paint)
        {
            Widen(draw, boxMin, boxMax, Reach(boxMin, boxMax));
            Brush(draw, min, max, boxMin, boxMax, color, style, "c", texture);
            draw.PopClipRect();
            return;
        }

        if (!icon && style == Stroke && Long(boxMin, boxMax)) { Wash(draw, min, max, boxMin, boxMax, color, texture, from, to); return; }
        if (!icon && texture is { } drawn && from.X == 0 && max.X - min.X > (max.Y - min.Y) * 0.4f && Array.IndexOf(signals, drawn, Striped) is var signal and > 0) { Signal(draw, min, max, boxMin, boxMax, color, signal, style); return; }
        var cuts = Slices(style, boxMax - boxMin, icon);
        var (left, right) = (MathF.Max(cuts.A.X, cuts.C.X), MathF.Max(cuts.B.X, cuts.D.X));
        if (left + right < 1 || min.X >= boxMin.X + left && max.X <= boxMax.X - right)
        {
            if (texture is { } whole) draw.AddImage(whole, min, max, from, to, color);
            else draw.AddRectFilled(min, max, color);
            return;
        }

        Span<Vector2> shape = stackalloc Vector2[12];
        Span<Vector2> next = stackalloc Vector2[12];
        (shape[0], shape[1], shape[2], shape[3]) = (min, new Vector2(max.X, min.Y), max, new Vector2(min.X, max.Y));
        var count = 4;
        for (var corner = 0; corner < 4; corner++)
        {
            var slice = corner switch { 0 => cuts.A, 1 => cuts.B, 2 => cuts.C, _ => cuts.D };
            if (slice.X < 0.5f) continue;
            // Distance au pan coupé : positive à l'intérieur.
            var way = new Vector2(corner % 2 == 0 ? 1 : -1, corner < 2 ? 1 : -1) / slice;
            var tip = new Vector2(corner % 2 == 0 ? boxMin.X : boxMax.X, corner < 2 ? boxMin.Y : boxMax.Y);
            var kept = 0;
            for (var i = 0; i < count; i++)
            {
                var (a, b) = (shape[i], shape[(i + 1) % count]);
                var (da, db) = (Vector2.Dot(a - tip, way) - 1, Vector2.Dot(b - tip, way) - 1);
                if (da >= 0) next[kept++] = a;
                if (da >= 0 != db >= 0) next[kept++] = Vector2.Lerp(a, b, da / (da - db));
            }

            next[..kept].CopyTo(shape);
            count = kept;
            if (count < 3) return;
        }

        if (texture is { } picture) draw.PushTextureID(picture);
        var white = ImGui.GetFontTexUvWhitePixel();
        draw.PrimReserve((count - 2) * 3, count);
        var first = draw.VtxCurrentIdx;
        for (var i = 0; i < count; i++) draw.PrimWriteVtx(shape[i], texture != null ? from + (shape[i] - min) / (max - min) * (to - from) : white, color);
        for (var i = 2; i < count; i++)
        {
            draw.PrimWriteIdx((ushort)first);
            draw.PrimWriteIdx((ushort)(first + i - 1));
            draw.PrimWriteIdx((ushort)(first + i));
        }

        if (texture != null) draw.PopTextureID();
    }

    // Une barre de « Cyber », du début jusqu'à sa valeur : rayures penchées, segments, bout blanc, ou pixels qui s'envolent.
    // Une barre de « Vapeur » : bulles dans un tube, graduations et aiguille, métal martelé, ou volutes.
    private static void Signal(ImDrawListPtr draw, Vector2 min, Vector2 max, Vector2 boxMin, Vector2 boxMax, uint color, int texture, int style)
    {
        var (high, scale) = (max.Y - min.Y, ImGuiHelpers.GlobalScale);
        var shine = Picture(texture == Striped + 2 ? "texture8" : "texture9")?.Handle; // du clair en haut, sans motif
        void Part(float x, float x2, float y, float y2, uint tint, bool plain = false, string? fine = null)
        {
            if ((fine != null ? Picture(fine)?.Handle : shine) is { } image) Piece(draw, new(x, y), new(x2, y2), boxMin, boxMax, tint, plain ? null : image, new Vector2(0.01f, (y - min.Y) / high), new Vector2(0.99f, (y2 - min.Y) / high), style, false);
        }

        uint White(float strong) => ImGui.GetColorU32(new Vector4(1, 1, 1, strong * (color >> 24) / 255f));

        // Un dessin huit fois plus long que haut, répété sans s'étirer.
        void Tiled(string name, uint tint)
        {
            if (Picture(name)?.Handle is not { } image) return;
            for (var x = min.X; x < max.X; x += high * 8)
            {
                var end = MathF.Min(max.X, x + high * 8);
                Piece(draw, new(x, min.Y), new(end, max.Y), boxMin, boxMax, tint, image, new Vector2(0.001f, 0), new Vector2((end - x) / (high * 8), 1), style, false);
            }
        }

        switch (texture)
        {
            case Striped:
                Part(min.X, max.X, min.Y, max.Y, color);
                var (lean, dark) = (MathF.Min(high * 0.45f, 14 * scale), ImGui.GetColorU32(new Vector4(0.02f, 0.016f, 0.043f, 0.3f * (color >> 24) / 255f)));
                for (var x = min.X + 12 * scale; x + lean < max.X; x += 13 * scale) draw.AddLine(new(x + lean, min.Y), new(x, max.Y), dark, MathF.Max(1, 1.7f * scale));
                break;

            case Striped + 1:
                for (var x = min.X; x < max.X; x += MathF.Round(14 * scale)) Part(x, MathF.Min(max.X, x + MathF.Round(11 * scale)), min.Y, max.Y, color);
                break;

            case Striped + 2:
                Part(min.X, max.X, min.Y, max.Y, color);
                if (max.X < boxMax.X - 1) Part(max.X - MathF.Max(1, MathF.Round(MathF.Min(high * 0.14f, 4 * scale))), max.X, min.Y, max.Y, (color & 0xFF000000) | 0x00FFFFFF, true);
                break;

            case Glass:
                Part(min.X, max.X, min.Y, max.Y, color, fine: "texture10");
                for (var n = 0; n < (max.X - min.X) / (22 * scale); n++)
                {
                    // Toujours les mêmes bulles : rien ne bouge.
                    var mix = (uint)((n + 1) * 73856093);
                    mix = (mix ^ mix >> 13) * 1274126177;
                    var bubble = new Vector2(min.X + (n * 22 + 4 + mix % 15) * scale, min.Y + high * (0.4f + (mix >> 8) % 40 / 100f));
                    var size = MathF.Min(high * (0.045f + (mix >> 16) % 50 / 1000f), 3 * scale);
                    if (size > 0.6f && bubble.X + size < max.X - 2 * scale) draw.AddCircleFilled(bubble, size, White(0.16f + (mix >> 24) % 20 / 100f));
                }

                // Le bord du liquide.
                if (max.X < boxMax.X - 1 && max.X - min.X > 4 * scale) draw.AddRectFilledMultiColor(new(max.X - MathF.Min(5 * scale, high * 0.3f), min.Y), max, White(0), White(0.5f), White(0.5f), White(0));
                break;

            case Glass + 1:
                Part(min.X, max.X, min.Y, max.Y, color, fine: "texture11");
                var mark = 0;
                for (var x = min.X + 7 * scale; x < max.X - 1; x += 7 * scale)
                    draw.AddRectFilled(new(MathF.Round(x), max.Y - high * (++mark % 5 == 0 ? 0.42f : 0.22f)), new(MathF.Round(x) + MathF.Max(1, MathF.Round(scale * (mark % 5 == 0 ? 1.4f : 1))), max.Y), White(mark % 5 == 0 ? 0.7f : 0.4f));
                if (max.X < boxMax.X - 1 && max.X - min.X > 4 * scale)
                {
                    draw.AddRectFilled(new(max.X - MathF.Round(3 * scale), min.Y), max, ImGui.GetColorU32(new Vector4(0.15f, 0.06f, 0.01f, (color >> 24) / 255f)));
                    draw.AddRectFilled(new(max.X - MathF.Round(2 * scale), min.Y), max, ImGui.GetColorU32(new Vector4(1, 0.86f, 0.63f, (color >> 24) / 255f)));
                }

                break;

            case Glass + 2:
                Tiled("texture12", color);
                break;

            case Cloud:
                Part(min.X, max.X, min.Y, max.Y, color, fine: "texture11");
                Tiled("nuage", White(0.5f));
                break;

            case >= Woven:
                Tiled("texture" + texture, color);
                // La fin de la barre reste nette : un éclat, franc dans « Shadowbringers ».
                if (max.X >= boxMax.X - 1 || max.X - min.X < 4 * scale) break;
                var burst = texture == Woven + Realm.Eclipse - 1;
                draw.AddRectFilledMultiColor(new(max.X - MathF.Min((burst ? 16 : 6) * scale, high * 0.6f), min.Y), max, White(0), White(burst ? 0.9f : 0.5f), White(burst ? 0.9f : 0.5f), White(0));
                break;

            default:
                var dot = high / 5;
                // Pleine, elle reste entière.
                var columns = max.X >= boxMax.X - 1 ? 0 : (int)MathF.Min(12, (max.X - min.X) / dot * 0.7f);
                Part(min.X, max.X - columns * dot, min.Y, max.Y, color);
                for (var column = 0; column < columns; column++)
                    for (var row = 0; row < 5; row++)
                    {
                        // Toujours les mêmes trous : rien ne clignote.
                        var mix = (uint)(column * 73856093 ^ (row + 1) * 19349663);
                        mix = (mix ^ mix >> 13) * 1274126177;
                        if ((mix ^ mix >> 16) % 1000 / 1000f < (column + 1f) / (columns + 2)) continue;
                        var x = max.X - (columns - column) * dot;
                        Part(x, x + dot, min.Y + row * dot, min.Y + (row + 1) * dot, color);
                    }

                break;
        }
    }

    // Jusqu'où va le voile de recharge dans une direction, pour ne pas dépasser des pans coupés. half : la moitié de l'icône.
    public static float Reach(Vector2 half, Vector2 way, float reach)
    {
        var cuts = Slices(Icons, half * 2, true);
        var slice = (way.X < 0, way.Y < 0) switch { (true, true) => cuts.A, (false, true) => cuts.B, (true, false) => cuts.C, _ => cuts.D };
        return slice.X < 0.5f ? reach : MathF.Min(reach, (half.X + half.Y - slice.X) / MathF.Max(MathF.Abs(way.X) + MathF.Abs(way.Y), 0.0001f));
    }

    // Les sommets de l'icône, en angles depuis le haut, dans le sens des aiguilles : un par coin, ou deux s'il est coupé.
    public static float[] Angles(Vector2 half)
    {
        var cuts = Slices(Icons, half * 2, true);
        var made = new List<float>(8);
        float Flat(float slice) => MathF.Atan2(half.X - slice, half.Y);
        float Tall(float slice) => MathF.Atan2(half.X, half.Y - slice);
        Two(Flat(cuts.B.X), Tall(cuts.B.X));
        Two(MathF.PI - Tall(cuts.D.X), MathF.PI - Flat(cuts.D.X));
        Two(MathF.PI + Flat(cuts.C.X), MathF.PI + Tall(cuts.C.X));
        Two(MathF.Tau - Tall(cuts.A.X), MathF.Tau - Flat(cuts.A.X));
        return made.ToArray();

        void Two(float a, float b)
        {
            made.Add(a);
            if (b - a > 0.001f) made.Add(b);
        }
    }

    // --- Bordures
    // mark : une couleur qui veut dire quelque chose (ma cible, à purger, effet néfaste) ; elle remplace l'or.
    public static void Rim(ImDrawListPtr draw, Vector2 min, Vector2 max, float alpha = 1, Vector4? mark = null, int? style = null) => Around(draw, min, max, style ?? Icons, true, alpha, mark, false);
    public static void Frame(ImDrawListPtr draw, Vector2 min, Vector2 max, Vector4? mark = null, int? style = null) => Around(draw, min, max, style ?? Frames, false, 1, mark, false);

    // Action à faire : bord épais et halo, qui respirent.
    public static void Glow(ImDrawListPtr draw, Vector2 min, Vector2 max, Vector4? color = null, int? style = null)
    {
        var look = style ?? Icons;
        var chip = look >= Slit; // « Cyber » et « Vapeur » : la seconde couleur, sans battement
        var tint = color ?? (look >= Estate ? Home(look).Fire : chip ? second : accent);
        var wave = chip ? 0.7f : 0.5f + 0.5f * MathF.Sin((float)ImGui.GetTime() * 4);
        var unit = MathF.Min(max.X - min.X, max.Y - min.Y) / 64;
        if (look == Torn) { Blaze(draw, min, max, tint, wave, unit); return; }
        Widen(draw, min, max, 9 * unit);
        for (var i = 1; i <= 7 && (look < Estate || (look - Estate) % 2 == 1); i++) // le halo d'une bordure ornée est dans son image
        {
            var out_ = new Vector2(i * 1.2f * unit);
            if (look is Slit or Chip) Outline(draw, min, max, look, true, -out_.X, ImGui.GetColorU32(tint with { W = tint.W * 0.33f * (1 - i / 8f) }), 1.7f * unit);
            else draw.AddRect(min - out_, max + out_, ImGui.GetColorU32(tint with { W = tint.W * (0.16f + 0.24f * wave) * (1 - i / 8f) }), (look == Cut ? 11 : look == Porthole ? 19 : 2) * unit + out_.X, ImDrawFlags.RoundCornersAll, 1.7f * unit);
        }

        draw.PopClipRect();
        Around(draw, min, max, look, true, 0.8f + 0.2f * wave, tint, true);
    }

    // « Encre » : un halo étroit qui bat nettement derrière l'encre, et un trait de lumière qui en fait le tour. L'icône garde ses couleurs.
    private static void Blaze(ImDrawListPtr draw, Vector2 min, Vector2 max, Vector4 tint, float wave, float unit)
    {
        // L'or du thème est mat : plus vif quand il faut agir.
        if (tint == accent) tint = Vector4.Lerp(tint, new Vector4(1, 0.8f, 0.3f, 1), 0.7f);
        uint Shade(float strong) => ImGui.GetColorU32(tint with { W = tint.W * strong });
        Widen(draw, min, max, 10 * unit);
        for (var i = 0; i < 6; i++)
        {
            var out_ = new Vector2((1.5f + i * 1.3f) * unit);
            draw.AddRect(min - out_, max + out_, Shade((0.05f + 0.4f * wave) * MathF.Pow(1 - i / 6f, 1.5f)), 2 * unit + out_.X, ImDrawFlags.RoundCornersAll, 2 * unit);
        }

        draw.PopClipRect();
        Around(draw, min, max, Torn, true, 1, null, false);

        // À peine de lumière sur les bords de l'icône.
        var into = new Vector2(Whole(4 * unit));
        var (a, b) = (min + into, max - into);
        var (deep, lit, none) = (8 * unit, Shade(0.12f * wave), Shade(0));
        draw.AddRectFilledMultiColor(a, new(b.X, a.Y + deep), lit, lit, none, none);
        draw.AddRectFilledMultiColor(new(a.X, b.Y - deep), b, none, none, lit, lit);
        draw.AddRectFilledMultiColor(a, new(a.X + deep, b.Y), lit, none, none, lit);
        draw.AddRectFilledMultiColor(new(b.X - deep, a.Y), b, none, lit, lit, none);

        // Un filet discret : c'est le trait qui tourne qui appelle l'œil.
        draw.AddRect(a, b, Shade(0.22f), 0, ImDrawFlags.None, MathF.Max(1, Whole(1.3f * unit)));
        Chase(draw, min + new Vector2(1.2f * unit), max - new Vector2(1.2f * unit), tint, MathF.Max(1, 1.3f * unit), unit);
    }

    // Un trait de lumière fin et doux qui fait le tour de la bordure : tête claire, traîne qui s'éteint.
    private static void Chase(ImDrawListPtr draw, Vector2 min, Vector2 max, Vector4 tint, float thick, float unit)
    {
        const float turn = 2.4f; // secondes par tour
        const int steps = 16;
        var size = max - min;
        var around = 2 * (size.X + size.Y);
        Span<float> bends = stackalloc float[] { 0, size.X, size.X + size.Y, 2 * size.X + size.Y, around };
        var (piece, start) = (around * 0.3f / steps, (float)(ImGui.GetTime() % turn) / turn * around);
        Widen(draw, min, max, 5 * unit);
        for (var i = 0; i < steps; i++)
        {
            var near = 1 - (i + 0.5f) / steps; // 1 à la tête
            var to = (start - i * piece + 2 * around) % around;
            var from = to - piece;
            var color = Vector4.Lerp(tint, Vector4.One, 0.5f * near * near) with { W = tint.W * 0.95f * near };
            // À cheval sur un angle : en deux morceaux.
            if (from < 0) { Part(from + around, around); from = 0; }
            for (var k = 1; k < 4; k++) if (from < bends[k] && to > bends[k]) { Part(from, bends[k]); from = bends[k]; }
            Part(from, to);

            void Part(float a, float b) => draw.AddLine(At(a), At(b), ImGui.GetColorU32(color), thick);
        }

        draw.PopClipRect();

        Vector2 At(float way) => way < size.X ? new(min.X + way, min.Y) : way < size.X + size.Y ? new(max.X, min.Y + way - size.X)
            : way < 2 * size.X + size.Y ? new(max.X - (way - size.X - size.Y), max.Y) : new(min.X, max.Y - (way - 2 * size.X - size.Y));
    }

    // Les segments d'une même jauge, pendant qu'on les dessine.
    private static IReadOnlyList<(Vector2 Min, Vector2 Max)> row = Array.Empty<(Vector2, Vector2)>();

    // Les contours d'une jauge en segments : les losanges trop proches n'en font qu'un.
    public static void Row(ImDrawListPtr draw, IReadOnlyList<(Vector2 Min, Vector2 Max)> all)
    {
        row = all;
        foreach (var (min, max) in all) Frame(draw, min, max);
        row = Array.Empty<(Vector2, Vector2)>();
    }

    // Le losange du segment voisin est tout près, sur la même ligne : les deux se dessinent au milieu. right : le bord droit, face au bord gauche du suivant.
    private static Vector2 Joined(Vector2 at, bool right, float thin, float near)
    {
        foreach (var (min, max) in row)
        {
            var next = right ? Whole(min).X - thin : Whole(max).X + thin;
            if (MathF.Abs((Whole(min).Y + Whole(max).Y) / 2 - at.Y) < 1.5f && MathF.Abs(next - at.X) <= near) return at with { X = (next + at.X) / 2 };
        }

        return at;
    }

    // Le contour déborde un peu de l'élément, donc de sa fenêtre ; dans une liste qui défile, de quelques points seulement.
    private static void Widen(ImDrawListPtr draw, Vector2 min, Vector2 max, float by)
    {
        var more = new Vector2(by + 1);
        draw.PushClipRect(Vector2.Max(min - more, draw.GetClipRectMin() - more), Vector2.Min(max + more, draw.GetClipRectMax() + more), false);
    }

    // Le contour d'un élément coupé. inset : rentré de tant, ou sorti s'il est négatif.
    private static void Outline(ImDrawListPtr draw, Vector2 min, Vector2 max, int style, bool icon, float inset, uint color, float thick)
    {
        Span<Vector2> path = stackalloc Vector2[8];
        var count = 0;
        var (a, b, cuts) = Inside(min, max, style, icon, inset);
        Turn(cuts.A, new(a.X, a.Y + cuts.A.Y), new(a.X + cuts.A.X, a.Y), a, path);
        Turn(cuts.B, new(b.X - cuts.B.X, a.Y), new(b.X, a.Y + cuts.B.Y), new(b.X, a.Y), path);
        Turn(cuts.D, new(b.X, b.Y - cuts.D.Y), new(b.X - cuts.D.X, b.Y), b, path);
        Turn(cuts.C, new(a.X + cuts.C.X, b.Y), new(a.X, b.Y - cuts.C.Y), new(a.X, b.Y), path);
        draw.AddPolyline(ref path[0], count, color, ImDrawFlags.Closed, thick);

        void Turn(Vector2 cut, Vector2 from, Vector2 to, Vector2 tip, Span<Vector2> into)
        {
            if (cut.X < 0.5f) { into[count++] = tip; return; }
            into[count++] = from;
            into[count++] = to;
        }
    }

    private static (Vector2 A, Vector2 B, (Vector2 A, Vector2 B, Vector2 C, Vector2 D) Cuts) Inside(Vector2 min, Vector2 max, int style, bool icon, float inset)
    {
        var size = max - min;
        var cuts = Slices(style, size, icon);
        // En rentrant, un pan coupé à 45° garde le même angle : il ne perd que 0,59 de la marge. Penché, il suit la hauteur.
        Vector2 Less(Vector2 cut) => cut.X < 0.5f ? default : cut.Y >= size.Y ? cut * ((size.Y - inset * 2) / size.Y) : Vector2.Max(cut - new Vector2(inset * 0.586f), new Vector2(0.5f));
        return (min + new Vector2(inset), max - new Vector2(inset), (Less(cuts.A), Less(cuts.B), Less(cuts.C), Less(cuts.D)));
    }

    private static void Around(ImDrawListPtr draw, Vector2 min, Vector2 max, int style, bool icon, float alpha, Vector4? mark, bool strong)
    {
        if (style == 0 || alpha <= 0) return;
        (min, max) = (Whole(min), Whole(max));
        var size = max - min;
        var least = MathF.Min(size.X, size.Y);
        if (least < 3) return;
        var scale = ImGuiHelpers.GlobalScale;
        var unit = icon ? least / 64 : scale;
        // Le noir puis le trait, vers l'intérieur : la place de l'élément ne change pas. Plus fins sur une petite barre.
        var ink = MathF.Max(1, Whole(icon ? 3 * unit : MathF.Min(2 * scale, least / 9)));
        var line = MathF.Max(1, Whole(strong ? 2.8f * unit : mark != null && !icon ? MathF.Min(2 * scale, least / 9) : unit));
        var tint = mark ?? accent;
        uint Gold(float strength) => ImGui.GetColorU32(tint with { W = tint.W * alpha * (mark != null ? 1 : strength) });

        Widen(draw, min, max, (style >= Paint ? 46 : style >= Estate ? 17 : style == Cogs ? 13 : style == Chip ? 7 : 4) * unit);
        switch (style)
        {
            case Cut:
                var slice = Slices(style, size, icon).A.X;
                Octagon(ink / 2, Black(alpha), ink);
                Octagon(ink + line / 2, Gold(0.75f), line);

                void Octagon(float inset, uint color, float thick)
                {
                    // En rentrant, un pan coupé garde le même angle : il ne perd que 0,59 de la marge.
                    var (a, b, c) = (min + new Vector2(inset), max - new Vector2(inset), MathF.Max(0.5f, slice - inset * 0.586f));
                    Span<Vector2> path = stackalloc Vector2[] { new(a.X + c, a.Y), new(b.X - c, a.Y), new(b.X, a.Y + c), new(b.X, b.Y - c), new(b.X - c, b.Y), new(a.X + c, b.Y), new(a.X, b.Y - c), new(a.X, a.Y + c) };
                    draw.AddPolyline(ref path[0], path.Length, color, ImDrawFlags.Closed, thick);
                }

                break;

            case Corners:
                Square(0, ink, Black(alpha));
                if (strong || mark != null) Square(ink, strong ? line : 1, Gold(0.8f));
                // Un angle doré : deux bras, un pan coupé et un losange.
                var arm = icon ? 16 * unit : MathF.Min(24 * scale, least * 0.42f);
                if (arm < 8) break;
                var thin = MathF.Max(1, (icon ? 1.5f : 1.2f) * (icon ? unit : scale));
                for (var i = 0; i < 4; i++)
                {
                    var (right, low) = (i % 2 == 1, i > 1);
                    var inset = ink + thin / 2;
                    Vector2 P(float x, float y) => new(right ? max.X - inset - x : min.X + inset + x, low ? max.Y - inset - y : min.Y + inset + y);
                    var bend = arm * 0.3f;
                    draw.AddLine(P(0, arm), P(0, bend), Gold(0.95f), thin);
                    draw.AddLine(P(0, bend), P(bend, 0), Gold(0.95f), thin);
                    draw.AddLine(P(bend, 0), P(arm, 0), Gold(0.95f), thin);
                    var (at, gem) = (bend * 1.05f, MathF.Max(1.5f, arm * 0.17f));
                    draw.AddQuadFilled(P(at, at - gem), P(at + gem, at), P(at, at + gem), P(at - gem, at), Gold(1));
                }

                break;

            case Torn when icon:
                if (Picture("anneau") is not { } ring || Picture("trait") is not { } stroke) break;
                // L'image déborde d'un seizième ; retournée selon la place, pour que deux voisines ne se ressemblent pas.
                var room = size / 16;
                var (u, v) = (((int)(min.X / size.X) & 1) != 0 ? new Vector2(1, 0) : new Vector2(0, 1), ((int)(min.Y / size.Y) & 1) != 0 ? new Vector2(1, 0) : new Vector2(0, 1));
                draw.AddImage(ring.Handle, min - room, max + room, new Vector2(u.X, v.X), new Vector2(u.Y, v.Y), Soot(alpha));
                if (strong || mark != null) draw.AddImage(stroke.Handle, min - room, max + room, new Vector2(u.X, v.X), new Vector2(u.Y, v.Y), Gold(1));
                break;

            case Torn:
                // Discret : un filet noir net, et un bord à peine irrégulier qui dépasse de moins de deux points. Rien ne mord sur la barre.
                var fine = MathF.Max(1, Whole(scale));
                Theme.Edges(draw, min, max, MathF.Min(0.28f * scale, least * 0.016f), new Vector4(12 / 255f, 11 / 255f, 11 / 255f, 0.75f * alpha), pace: scale * 0.5f);
                Square(0, fine, Black(0.85f * alpha));
                if (mark != null) Square(fine, line, Gold(1));
                break;

            // Une barre : le même trait que « Filet et losanges », sans les losanges.
            case Plain when !icon:
                Inked();
                break;

            case >= Paint:
                Painted();
                break;

            case >= Ends:
                Inked();
                break;

            case >= Estate:
                Wall();
                break;

            case >= Bolts:
                Brass();
                break;

            case >= Slit:
                Neon();
                break;

            default:
                Square(0, ink, Black(alpha));
                Square(ink, line, Gold(0.65f));
                break;
        }

        draw.PopClipRect();

        // La peinture a déjà son fond : rien qu'un filet doré dessous, s'il est choisi, ou un trait de la couleur qui veut dire quelque chose.
        void Painted()
        {
            var flat = size.X >= size.Y * 1.5f;
            if (mark != null)
            {
                if (flat)
                {
                    var high = MathF.Max(3, Whole(MathF.Min(least * 0.2f, 6 * scale)));
                    Vector2 low = new(min.X, max.Y - high * 0.35f), end = new(max.X, max.Y + high * 0.65f);
                    Brush(draw, low, end, low, end, Gold(1), style, "c");
                }
                else Square(0, line, Gold(1));
                return;
            }

            if (style != Gilded || !flat) return;
            var fine = MathF.Max(1, Whole(scale));
            var y = max.Y + MathF.Max(1, Whole(MathF.Min(least * 0.1f, 4 * scale)));
            draw.AddRectFilled(new(min.X, y), new(max.X, y + fine), Gold(0.85f));
        }

        // Un trait noir net, et de l'encre seulement autour de la barre : rien ne mord dessus.
        void Inked()
        {
            var flat = size.X >= size.Y * 1.5f;
            // Le coup de pinceau est déjà dessous (Ground).
            if (style == Ends && Picture("bout")?.Handle is { } end)
            {
                var (out_, tall) = (MathF.Min(least * 0.6f, 18 * scale), MathF.Min(least * 0.14f, 4 * scale));
                Vector2 low = new(0.1f, 0.02f), high = new(0.72f, 0.98f);
                draw.AddImage(end, new(min.X - out_, min.Y - tall), new(min.X, max.Y + tall), low, high, Soot(alpha));
                draw.AddImage(end, new(max.X, min.Y - tall), new(max.X + out_, max.Y + tall), new(high.X, high.Y), new(low.X, low.Y), Soot(alpha)); // retourné
            }

            var thin = MathF.Max(1, Whole(scale));
            if (style != Stroke || !flat) Square(0, thin, Soot(alpha));
            if (mark != null) Square(thin, line, Gold(1));
            if (style is not (Jewels or Plain)) return;
            if (mark == null) Square(-thin, thin, Gold(0.8f));
            if (!flat || style == Plain) return;
            var gem = Math.Clamp(least * 0.2f, 2.5f * scale, 5 * scale);
            foreach (var x in new[] { min.X - thin, max.X + thin })
            {
                var at = Joined(new Vector2(x, (min.Y + max.Y) / 2), x > min.X, thin, gem * 3);
                draw.AddQuadFilled(at - new Vector2(0, gem + thin), at + new Vector2(gem + thin, 0), at + new Vector2(0, gem + thin), at - new Vector2(gem + thin, 0), Soot(alpha));
                draw.AddQuadFilled(at - new Vector2(0, gem), at + new Vector2(gem, 0), at + new Vector2(0, gem), at - new Vector2(gem, 0), Gold(1));
            }
        }

        // Les thèmes « voyage » : la case de leur image, ou un filet aux angles marqués.
        void Wall()
        {
            var home = Home(style);
            var warm = mark is { } given && given == home.Fire;
            var drawn = (style - Estate) % 2 == 0 && !(home.Id == Realm.Banner && !icon && mark == null); // la laque près d'une vie basse se lirait mal
            if (drawn && Picture("conte" + home.Id) is { } art)
            {
                // Trois cases de 120 : normale, prête, et blanche pour prendre une couleur.
                var cell = warm ? 120 : mark != null ? 240 : 0;
                var shade = ImGui.GetColorU32((mark != null && !warm ? tint : Vector4.One) with { W = alpha });
                Vector2 Uv(float x, float y) => new((cell + x) / 960, (420 + y) / 540);
                if (icon) { draw.AddImage(art.Handle, min - size / 4, max + size / 4, Uv(0.5f, 0.5f), Uv(119.5f, 119.5f), shade); return; }
                // Une barre : les quatre angles gardent leur forme, le reste s'étire.
                var k = MathF.Min(0.45f * scale, least / 52);
                Span<float> xs = stackalloc float[] { Whole(min.X - 20 * k), Whole(min.X + 26 * k), Whole(max.X - 26 * k), Whole(max.X + 20 * k) };
                Span<float> ys = stackalloc float[] { Whole(min.Y - 20 * k), Whole(min.Y + 26 * k), Whole(max.Y - 26 * k), Whole(max.Y + 20 * k) };
                Span<float> from = stackalloc float[] { 0.5f, 47, 74 };
                Span<float> to = stackalloc float[] { 46, 51, 119.5f };
                for (var i = 0; i < 3; i++)
                    for (var j = 0; j < 3; j++)
                        if ((i != 1 || j != 1) && xs[i + 1] > xs[i] && ys[j + 1] > ys[j]) draw.AddImage(art.Handle, new(xs[i], ys[j]), new(xs[i + 1], ys[j + 1]), Uv(from[i], from[j]), Uv(to[i], to[j]), shade);
                return;
            }

            var color = ImGui.GetColorU32((mark ?? home.Accent) with { W = alpha * (mark != null ? 1 : 0.85f) });
            Square(0, ink, ImGui.GetColorU32(home.Dark with { W = alpha }));
            Square(ink, line, color);
            var gem = MathF.Max(1.5f, icon ? 3.4f * unit : MathF.Min(3 * scale, least * 0.13f));
            for (var i = 0; i < 4; i++)
            {
                var at = new Vector2(i % 2 == 1 ? max.X - ink : min.X + ink, i > 1 ? max.Y - ink : min.Y + ink);
                if (home.Id == Realm.Steps) draw.AddRectFilled(at - new Vector2(gem * 0.8f), at + new Vector2(gem * 0.8f), mark != null ? color : ImGui.GetColorU32(home.Second with { W = alpha }));
                else draw.AddQuadFilled(at - new Vector2(0, gem), at + new Vector2(gem, 0), at + new Vector2(0, gem), at - new Vector2(gem, 0), color);
            }
        }

        // « Vapeur » : du métal, à la couleur de la lampe quand il faut agir, ou de ce qu'il signale.
        void Brass()
        {
            var metal = tint with { W = 1 };
            var thick = MathF.Max(2, Whole(icon ? (strong ? 4.4f : 3.6f) * unit : MathF.Min((mark != null ? 2.6f : 2.2f) * scale, least / 7)));
            var inset = new Vector2(MathF.Max(1, Whole(icon ? unit : 0)));
            switch (style)
            {
                case Porthole:
                    var round = icon ? least * 0.3f : MathF.Min(12 * scale, least * 0.4f);
                    void Ring(float from, float wide, uint color)
                    {
                        var half = new Vector2(from + wide / 2);
                        draw.AddRect(min + half, max - half, color, MathF.Max(1, round - half.X), ImDrawFlags.RoundCornersAll, wide);
                    }

                    var bold = thick * (icon ? 1.3f : 1);
                    Ring(0, bold + 2 * inset.X, Black(alpha));
                    Ring(inset.X, bold, ImGui.GetColorU32(Theme.Metal(metal, 0.3f) with { W = alpha }));
                    Ring(inset.X, bold * 0.66f, ImGui.GetColorU32(Theme.Metal(metal, 0.56f) with { W = alpha }));
                    Ring(inset.X + bold * 0.16f, bold * 0.28f, ImGui.GetColorU32(Theme.Metal(metal, 0.92f) with { W = alpha }));
                    if (!icon) break;
                    foreach (var at in new[] { new Vector2(0.5f, 0), new(0.5f, 1), new(0, 0.5f), new(1, 0.5f) })
                        Theme.Rivet(draw, min + size * at - (at * 2 - Vector2.One) * new Vector2(at.X == 0.5f ? 0 : 1, at.Y == 0.5f ? 0 : 1) * (inset.X + bold / 2), 2.3f * unit, metal, alpha);
                    break;

                case Hide:
                    var wide = icon ? (strong ? 7.2f : 6.4f) * unit : MathF.Max(2, MathF.Min(4 * scale, least * 0.17f));
                    var (skin, thread) = (new Vector4(0.37f, 0.23f, 0.125f, 1), Theme.Metal(metal, 0.85f));
                    if (strong) (skin, thread) = (metal, new Vector4(0.28f, 0.15f, 0.07f, 1));
                    Square(0, MathF.Max(2, Whole(wide + 2 * inset.X)), Black(alpha));
                    Square(1, MathF.Max(1, Whole(wide)), ImGui.GetColorU32(skin with { W = alpha }));
                    Stitch(1 + wide / 2, ImGui.GetColorU32(thread with { W = alpha }), MathF.Max(1, icon ? 1.4f * unit : scale), icon ? 5 * unit : 6 * scale);
                    break;

                case Cogs:
                    // Les engrenages ne montrent que ce qui dépasse.
                    if (icon) for (var i = 0; i < 4; i++)
                    {
                        var corner = new Vector2(i % 2 == 1 ? max.X - 4 * unit : min.X + 4 * unit, i > 1 ? max.Y - 4 * unit : min.Y + 4 * unit);
                        Outside(corner, 13 * unit, true);
                        Outside(corner, 13 * unit, false);
                    }
                    else foreach (var x in new[] { min.X + 2 * scale, max.X - 2 * scale }) Outside(new(x, (min.Y + max.Y) / 2), MathF.Min(least * 0.42f, 11 * scale), false);
                    Plate();
                    break;

                default:
                    Plate();
                    if (icon)
                    {
                        for (var i = 0; i < 4; i++)
                        {
                            var in_ = inset.X + thick / 2 + 0.6f * unit;
                            Theme.Rivet(draw, new(i % 2 == 1 ? max.X - in_ : min.X + in_, i > 1 ? max.Y - in_ : min.Y + in_), 2.9f * unit, metal, alpha);
                        }

                        break;
                    }

                    // Des embouts aux deux extrémités d'une barre.
                    if (least < 9 * scale || size.X < size.Y * 2.2f) break;
                    var cap = MathF.Round(MathF.Min(7 * scale, least * 0.36f));
                    foreach (var x in new[] { min.X - MathF.Round(cap * 0.45f), max.X - cap + MathF.Round(cap * 0.45f) })
                    {
                        var (a, b) = (new Vector2(x, min.Y - MathF.Round(scale)), new Vector2(x + cap, max.Y + MathF.Round(scale)));
                        Theme.Round(draw, a, b, metal, scale * 0.9f, alpha);
                        if (cap >= 5) foreach (var groove in new[] { 0.34f, 0.67f }) draw.AddRectFilled(new(MathF.Round(a.X + cap * groove), a.Y), new(MathF.Round(a.X + cap * groove) + 1, b.Y), Black(0.45f * alpha));
                    }

                    break;
            }

            void Plate()
            {
                if (icon) Square(0, MathF.Max(1, inset.X), Black(alpha));
                Theme.Plating(draw, min + (icon ? inset : Vector2.Zero), max - (icon ? inset : Vector2.Zero), thick, metal, alpha);
            }

            void Outside(Vector2 at, float big, bool flat)
            {
                var up = at.Y < (min.Y + max.Y) / 2;
                var left = at.X < (min.X + max.X) / 2;
                var reach = new Vector2(big + 2);
                var (a, b) = (at - reach, at + reach);
                if (flat) { if (up) b.Y = min.Y; else a.Y = max.Y; }
                else
                {
                    if (left) b.X = min.X; else a.X = max.X;
                    if (icon) (a.Y, b.Y) = (MathF.Max(a.Y, min.Y), MathF.Min(b.Y, max.Y)); // le reste est déjà dessiné
                }

                draw.PushClipRect(a, b, true);
                Theme.Cog(draw, at, big, metal, alpha);
                draw.PopClipRect();
            }

            void Stitch(float in_, uint color, float pen, float run)
            {
                foreach (var flat in new[] { true, false })
                {
                    var (from, length) = (flat ? min.X + in_ : min.Y + in_, (flat ? size.X : size.Y) - in_ * 2);
                    var count = Math.Max(1, (int)(length / (run * 1.7f)));
                    var step = length / count;
                    for (var i = 0; i < count; i++)
                    {
                        var (s, e) = (from + step * (i + 0.21f), from + step * (i + 0.79f));
                        foreach (var far in new[] { false, true })
                        {
                            var line = flat ? (far ? max.Y - in_ : min.Y + in_) : far ? max.X - in_ : min.X + in_;
                            draw.AddLine(flat ? new(s, line) : new(line, s), flat ? new(e, line) : new(line, e), color, pen);
                        }
                    }
                }
            }
        }

        // « Cyber » : les deux néons, sauf quand la couleur veut dire quelque chose.
        void Neon()
        {
            uint Main(float strength = 1) => Gold(strength);
            var other = ImGui.GetColorU32((mark ?? second) with { W = alpha });
            var bold = MathF.Max(1, Whole(icon ? 2.7f * unit : MathF.Min(2.4f * scale, MathF.Max(1, least / 9))));
            var thin = MathF.Max(1, Whole(1.3f * (icon ? unit : scale)));
            var dark = MathF.Max(1, Whole(icon ? 2.6f * unit : thin));
            var arm = icon ? least * 0.42f : MathF.Min(50 * scale, size.X * 0.22f);
            switch (style)
            {
                case Slit:
                    Outline(draw, min, max, style, icon, dark / 2, Black(alpha), dark);
                    if (strong || mark != null) Outline(draw, min, max, style, icon, dark + bold / 2, Main(), bold);
                    else Outline(draw, min, max, style, icon, dark + thin / 2, ImGui.GetColorU32(Theme.Wire(accent) with { W = alpha }), thin);
                    if (mark != null && !strong) break;
                    var (a, b, cuts) = Inside(min, max, style, icon, dark + bold / 2);
                    var tall = cuts.A.Y >= b.Y - a.Y ? 0 : icon ? least * 0.42f : MathF.Min(26 * scale, size.Y * 0.45f);
                    var head = strong ? ImGui.GetColorU32(Vector4.One with { W = alpha }) : Main();
                    Elbow(new(a.X, a.Y + MathF.Max(tall, cuts.A.Y)), new(a.X, a.Y + cuts.A.Y), new(a.X + cuts.A.X, a.Y), new(a.X + MathF.Max(arm, cuts.A.X), a.Y), head);
                    if (!icon) Elbow(new(b.X, b.Y - MathF.Max(tall, cuts.D.Y)), new(b.X, b.Y - cuts.D.Y), new(b.X - cuts.D.X, b.Y), new(b.X - MathF.Max(arm, cuts.D.X), b.Y), other);
                    break;

                case Aim:
                    Square(0, dark, Black(alpha));
                    if (strong || mark != null) Square(dark, thin, Main());
                    var reach = icon ? least * 0.28f : MathF.Min(22 * scale, least * 0.45f);
                    var out_ = icon ? bold / 2 : -bold / 2; // autour d'une icône, sur le bord d'une barre
                    for (var i = 0; i < 4; i++)
                    {
                        var (right, low) = (i % 2 == 1, i > 1);
                        Vector2 P(float x, float y) => new(right ? max.X + out_ - x : min.X - out_ + x, low ? max.Y + out_ - y : min.Y - out_ + y);
                        var (color, thick) = right == low ? (Main(), bold) : (other, MathF.Max(1, bold * 0.6f));
                        draw.AddLine(P(0, reach), P(0, -thick / 2), color, thick);
                        draw.AddLine(P(-thick / 2, 0), P(reach, 0), color, thick);
                    }

                    break;

                case Chip:
                    Outline(draw, min, max, style, icon, dark / 2, Black(alpha), dark);
                    Outline(draw, min, max, style, icon, dark + (strong ? bold : thin) / 2, Main(), strong ? bold : thin);
                    if (!icon) break;
                    for (var i = 0; i < 3; i++)
                    {
                        var (x, y) = (min.X + size.X * (0.3f + i * 0.2f), min.Y + size.Y * (0.3f + i * 0.2f));
                        foreach (var (p, q) in new[] { (new Vector2(x, min.Y - 5.5f * unit), new Vector2(x, min.Y - 1.5f * unit)), (new(x, max.Y + 1.5f * unit), new(x, max.Y + 5.5f * unit)), (new(min.X - 5.5f * unit, y), new(min.X - 1.5f * unit, y)), (new(max.X + 1.5f * unit, y), new(max.X + 5.5f * unit, y)) })
                            draw.AddLine(p, q, other, MathF.Max(1, 2.3f * unit));
                    }

                    break;

                default:
                    Square(0, dark, Black(alpha));
                    Square(dark, strong ? bold : thin, Main());
                    draw.AddRectFilled(new(min.X, max.Y - MathF.Max(2, bold)), max, other);
                    break;
            }

            void Elbow(Vector2 p, Vector2 q, Vector2 r, Vector2 s, uint color)
            {
                Span<Vector2> path = stackalloc Vector2[] { p, q, r, s };
                draw.AddPolyline(ref path[0], 4, color, ImDrawFlags.None, bold);
            }
        }

        void Square(float inset, float thick, uint color)
        {
            var half = new Vector2(Whole(inset) + (thick - 1) / 2);
            draw.AddRect(min + half, max - half, color, 0, ImDrawFlags.None, thick);
        }
    }
}
