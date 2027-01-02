using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility;

namespace JolieAuras;

// Style des fenêtres (bleu nuit et crème, coins arrondis, titres dorés, fin liseré en haut) et quelques composants maison.
internal static partial class Ui
{
    // Couleur choisie pour les titres, prise dans les réglages avant chaque image. Nulle : jaune doux dans les cadres, couleur du plugin dans le menu.
    public static Vector4? TitleColor { get; set; }
    public static Vector4 TitleInk => TitleColor ?? new(0xF0 / 255f, 0xD6 / 255f, 0x8C / 255f, 1f);
    public static Vector4 MenuInk => TitleColor ?? Gold;

    // Titres du menu, choix en cours et repères : la couleur du liseré, éclaircie si elle est trop sombre pour être lue.
    public static Vector4 Gold
    {
        get
        {
            var light = Light(StripColor);
            return (light < 0.45f ? Vector4.Lerp(StripColor, Vector4.One, (0.45f - light) / (1 - light)) : StripColor) with { W = 1 };
        }
    }
    public static readonly Vector4 Green = new(0.30f, 0.82f, 0.42f, 1f);
    public static Vector4 Muted => Clear(new(0.56f, 0.57f, 0.67f, 1f));
    // Blanc cassé (F6EED4) : la couleur de départ de tous les textes blancs, en jeu et dans les fenêtres.
    public static readonly Vector4 Ink = new(0xF6 / 255f, 0xEE / 255f, 0xD4 / 255f, 1f);
    // Textes des fenêtres, pris dans les réglages avant chaque image.
    public static Vector4 Cream { get; set; } = Ink;
    public static Vector4 Dim => Clear(new(0.35f, 0.36f, 0.46f, 1f));

    // Textes discrets : éclaircis d'autant que le fond choisi est clair, pour rester lisibles.
    private static Vector4 Clear(Vector4 color)
    {
        var more = Math.Clamp(MathF.Max(BackColor.X, MathF.Max(BackColor.Y, BackColor.Z)) - 0.047f, 0, 0.3f);
        return Vector4.Min(color + new Vector4(more, more, more, 0), Vector4.One);
    }

    public static readonly Vector4 StripDefault = new(0xD6 / 255f, 0xA3 / 255f, 0xD8 / 255f, 1f); // lilas

    // Fond des fenêtres, pris dans les réglages avant chaque image. Le gris de Frost UI.
    public static readonly Vector4 BackDefault = new(0.022f, 0.025f, 0.047f, 0.98f); // bleu nuit
    public static Vector4 BackColor { get; set; } = BackDefault;

    // Le fond (0.065), puis des tons de plus en plus clairs de la même teinte : cartes, champs et boutons.
    public static Vector4 Night(float v, float a = 1f)
    {
        var back = BackColor;
        var top = MathF.Max(back.X, MathF.Max(back.Y, back.Z));
        var hue = top < 0.004f ? Vector4.One : Vector4.Lerp(Vector4.One, back / top, 0.45f);
        var lift = (v - 0.065f) * 1.1f;
        return new Vector4(Math.Clamp(back.X + hue.X * lift, 0, 1), Math.Clamp(back.Y + hue.Y * lift, 0, 1), Math.Clamp(back.Z + hue.Z * lift, 0, 1), a);
    }

    // Infobulle : son fond prend aussi l'opacité venue de Jolie-UI.
    public static void BeginTip()
    {
        if (Theme.Grounded) ImGui.PushStyleColor(ImGuiCol.PopupBg, Back(BackColor.W));
        ImGui.BeginTooltip();
        if (Theme.Grounded) ImGui.PopStyleColor();
    }

    public static Vector4 Back(float alpha) => Night(0.065f, alpha);

    private static float Round(float points) => MathF.Round(points * ImGuiHelpers.GlobalScale);
    // Arrondis : aucun dans « Belle Époque » ni « Cyber », à peine dans « Vapeur », ceux du plugin dans « Endwalker ».
    private static float Curve(float points) => Theme.World == Realm.Stars ? Round(points) : Theme.Steam ? Round(MathF.Min(points, 3)) : Theme.On ? 0 : Round(points);

    // Couleur du liseré, prise dans les réglages avant chaque image.
    public static Vector4 StripColor { get; set; } = StripDefault;

    // Interrupteurs allumés et cases cochées : la couleur du liseré, toujours opaque.
    private static Vector4 Accent => StripColor with { W = 1 };
    private static float Light(Vector4 color) => color.X * 0.3f + color.Y * 0.59f + color.Z * 0.11f;
    private static bool Bright(Vector4 color) => Light(color) > 0.35f;

    // Fin liseré tout en haut de la fenêtre courante, coins arrondis compris. À appeler juste après Begin.
    // Une fenêtre transparente (alpha) a un liseré aussi transparent qu'elle.
    public static void Strip(float alpha = 1, bool plain = false, int first = 0, bool corners = true, bool motif = true, bool torn = true, int grand = 0)
    {
        if (alpha <= 0) return;
        if (Theme.On) { Theme.Frame(alpha, plain: plain, first: first, corners: corners, motif: motif, torn: torn, grand_: grand); return; }
        var draw = ImGui.GetWindowDrawList();
        var min = ImGui.GetWindowPos();
        var max = min + ImGui.GetWindowSize();
        var round = ImGui.GetStyle().WindowRounding;
        draw.PushClipRect(min, new Vector2(max.X, min.Y + MathF.Max(2, Round(3))), false);
        draw.AddRectFilled(min, new Vector2(max.X, min.Y + round * 2 + Round(6)), ImGui.GetColorU32(StripColor with { W = StripColor.W * alpha }), round, ImDrawFlags.RoundCornersTop);
        draw.PopClipRect();
    }

    // Petite liste ouverte au clic : bords déchirés seulement, des coins toucheraient les lignes. À appeler juste après BeginPopup ou BeginCombo.
    public static void Torn()
    {
        if (!Theme.On) return;
        var draw = ImGui.GetWindowDrawList();
        var min = ImGui.GetWindowPos();
        draw.PushClipRectFullScreen();
        if (Theme.Cyber || Theme.Steam || Theme.World > 0) Theme.Shell(draw, min, min + ImGui.GetWindowSize(), MathF.Round(5 * ImGuiHelpers.GlobalScale), ImGuiHelpers.GlobalScale, 1, false, ImGui.GetStyle().Colors[(int)ImGuiCol.PopupBg]);
        else Theme.Edges(draw, min, min + ImGui.GetWindowSize(), ImGuiHelpers.GlobalScale * 0.7f, ImGui.GetStyle().Colors[(int)ImGuiCol.PopupBg]);
        draw.PopClipRect();
    }

    // Mog et dé : la moitié gauche de l'image est le halo, à la couleur du plugin ; la droite, le trait blanc par-dessus.
    public static void Neon(ImDrawListPtr draw, string name, Vector2 min, Vector2 max, Vector4 tint)
    {
        if (SettingsWindow.Mog(name) is not { } image) return;
        // Un peu plus vif que la couleur elle-même : un halo pâle se verrait à peine.
        var color = Gold;
        var top = MathF.Max(color.X, MathF.Max(color.Y, color.Z));
        var glow = Vector4.Max(new Vector4(top, top, top, 1) - (new Vector4(top, top, top, 1) - color) * 1.4f, Vector4.Zero);
        draw.AddImage(image, min, max, Vector2.Zero, new Vector2(0.5f, 1), ImGui.GetColorU32(glow with { W = 1 } * tint));
        draw.AddImage(image, min, max, new Vector2(0.5f, 0), Vector2.One, ImGui.GetColorU32(tint));
    }

    // Le mog d'un bouton posé sur l'écran : toujours à la couleur du plugin, même quand le reste suit le thème.
    public static void Mog(ImDrawListPtr draw, Vector2 min, Vector2 max, Vector4 tint, Vector4 own)
    {
        var worn = StripColor;
        StripColor = own;
        Neon(draw, "mog", min, max, tint);
        StripColor = worn;
    }

    // Titre d'un panneau : l'icône du plugin à cheval sur l'angle, puis le nom, comme dans la grande fenêtre. À appeler juste après Begin.
    public static void PanelTitle(string title, string icon)
    {
        var scale = ImGuiHelpers.GlobalScale;
        var height = ImGui.GetFrameHeight();
        var at = ImGui.GetWindowPos();
        var draw = ImGui.GetWindowDrawList();
        draw.PushClipRectFullScreen();
        var head = at - new Vector2(MathF.Round(15 * scale), MathF.Round(17 * scale));
        Neon(draw, icon, head, head + new Vector2(MathF.Round(52 * scale)), Vector4.One);

        draw.AddText(at + new Vector2(MathF.Round(42 * scale), MathF.Round((height - ImGui.GetFontSize()) / 2)), ImGui.GetColorU32(Theme.Ink || Theme.Steam || Theme.World > 0 ? Gold : Cream), title);
        draw.PopClipRect();
    }

    // Police des titres (Urbanist), posée par la fenêtre de réglages.
    public static Dalamud.Interface.ManagedFontAtlas.IFontHandle? HeadFont { get; set; }
    public const float HeadSize = 18;

    public static IDisposable? Heading() => HeadFont == null ? null : Fonts.Push(HeadFont, HeadSize * ImGuiHelpers.GlobalScale);

    // Titres des parties d'une page : plus petits, en capitales.
    public static Dalamud.Interface.ManagedFontAtlas.IFontHandle? SectionFont { get; set; }
    public const float SectionSize = 18;

    private static IDisposable? SectionHeading() => SectionFont == null ? null : Fonts.Push(SectionFont, SectionSize * ImGuiHelpers.GlobalScale);

    // Fond d'un aperçu : sombre, avec une lueur de la couleur du plugin qui monte du bas.
    public static void Stage(ImDrawListPtr draw, Vector2 min, Vector2 max)
    {
        draw.AddRectFilled(min, max, ImGui.GetColorU32(Night(0.035f)));
        var (none, glow) = (ImGui.GetColorU32(Gold with { W = 0 }), ImGui.GetColorU32(Gold with { W = 0.13f }));
        draw.AddRectFilledMultiColor(min, max, none, none, glow, glow);
    }

    private const int ColorCount = 40;
    private const int VarCount = 11;

    private static void Color(ImGuiCol slot, float r, float g, float b, float a = 1f) =>
        ImGui.PushStyleColor(slot, r == g && g == b ? Night(r, a) : new Vector4(r, g, b, a));

    // À appeler avant Begin ; PopStyle après End.
    public static void PushStyle()
    {
        Color(ImGuiCol.WindowBg, 0.065f, 0.065f, 0.065f, BackColor.W);
        Color(ImGuiCol.ChildBg, 0.085f, 0.085f, 0.085f);
        Color(ImGuiCol.PopupBg, 0.08f, 0.08f, 0.08f, 0.98f);
        Color(ImGuiCol.Border, 0.20f, 0.20f, 0.20f);
        Color(ImGuiCol.TitleBg, 0.05f, 0.05f, 0.05f);
        Color(ImGuiCol.TitleBgActive, 0.065f, 0.065f, 0.065f);
        Color(ImGuiCol.FrameBg, 0.105f, 0.105f, 0.105f);
        Color(ImGuiCol.FrameBgHovered, 0.15f, 0.15f, 0.15f);
        Color(ImGuiCol.FrameBgActive, 0.18f, 0.18f, 0.18f);
        Color(ImGuiCol.Button, 0.125f, 0.125f, 0.125f);
        Color(ImGuiCol.ButtonHovered, 0.19f, 0.19f, 0.19f);
        Color(ImGuiCol.ButtonActive, 0.25f, 0.25f, 0.25f);
        Color(ImGuiCol.Header, 0.13f, 0.13f, 0.13f);
        Color(ImGuiCol.HeaderHovered, 0.19f, 0.19f, 0.19f);
        Color(ImGuiCol.HeaderActive, 0.24f, 0.24f, 0.24f);
        Color(ImGuiCol.Tab, 0f, 0f, 0f, 0f);
        Color(ImGuiCol.TabHovered, 0.15f, 0.15f, 0.15f);
        Color(ImGuiCol.TabActive, 0.085f, 0.085f, 0.085f);
        Color(ImGuiCol.Separator, 0.17f, 0.17f, 0.17f);
        ImGui.PushStyleColor(ImGuiCol.Text, Cream with { W = 1 });
        Color(ImGuiCol.TextDisabled, Muted.X, Muted.Y, Muted.Z);
        ImGui.PushStyleColor(ImGuiCol.CheckMark, Accent);
        Color(ImGuiCol.SliderGrab, Cream.X, Cream.Y, Cream.Z, 0.85f);
        Color(ImGuiCol.SliderGrabActive, Cream.X, Cream.Y, Cream.Z);
        Color(ImGuiCol.ScrollbarBg, 0f, 0f, 0f, 0f);
        Color(ImGuiCol.ScrollbarGrab, 0.22f, 0.22f, 0.22f);
        Color(ImGuiCol.TextSelectedBg, Gold.X, Gold.Y, Gold.Z, 0.35f);

        // Le reste du thème d'ImGui est bleu par défaut.
        Color(ImGuiCol.TitleBgCollapsed, 0.05f, 0.05f, 0.05f);
        Color(ImGuiCol.TabUnfocused, 0f, 0f, 0f, 0f);
        Color(ImGuiCol.TabUnfocusedActive, 0.085f, 0.085f, 0.085f);
        Color(ImGuiCol.ScrollbarGrabHovered, 0.30f, 0.30f, 0.30f);
        Color(ImGuiCol.ScrollbarGrabActive, 0.38f, 0.38f, 0.38f);
        Color(ImGuiCol.SeparatorHovered, 0.40f, 0.40f, 0.40f);
        Color(ImGuiCol.SeparatorActive, Gold.X, Gold.Y, Gold.Z);
        Color(ImGuiCol.ResizeGrip, 0.25f, 0.25f, 0.25f);
        Color(ImGuiCol.ResizeGripHovered, 0.40f, 0.40f, 0.40f);
        Color(ImGuiCol.ResizeGripActive, Gold.X, Gold.Y, Gold.Z);
        Color(ImGuiCol.TableHeaderBg, 0.13f, 0.13f, 0.13f);
        Color(ImGuiCol.MenuBarBg, 0.085f, 0.085f, 0.085f);
        Color(ImGuiCol.NavHighlight, 0.45f, 0.45f, 0.45f);

        ImGui.PushStyleVar(ImGuiStyleVar.WindowRounding, Curve(10));
        ImGui.PushStyleVar(ImGuiStyleVar.ChildRounding, 0f);
        ImGui.PushStyleVar(ImGuiStyleVar.PopupRounding, Curve(8));
        ImGui.PushStyleVar(ImGuiStyleVar.FrameRounding, Curve(6));
        ImGui.PushStyleVar(ImGuiStyleVar.GrabRounding, Curve(4));
        ImGui.PushStyleVar(ImGuiStyleVar.ScrollbarRounding, Curve(6));
        ImGui.PushStyleVar(ImGuiStyleVar.TabRounding, 0f);
        ImGui.PushStyleVar(ImGuiStyleVar.WindowBorderSize, Theme.On ? 0f : 1f);
        ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, new Vector2(14, 12));
        ImGui.PushStyleVar(ImGuiStyleVar.FramePadding, new Vector2(8, 5));
        ImGui.PushStyleVar(ImGuiStyleVar.ItemSpacing, new Vector2(10, 8));
    }

    public static void PopStyle()
    {
        ImGui.PopStyleVar(VarCount);
        ImGui.PopStyleColor(ColorCount);
    }

    // Onglet avec un petit encadré pour bien le distinguer des voisins.
    public static bool Tab(string label, ImGuiTabItemFlags flags = ImGuiTabItemFlags.None)
    {
        var open = ImGui.BeginTabItem(label, flags);
        ImGui.GetWindowDrawList().AddRect(ImGui.GetItemRectMin(), ImGui.GetItemRectMax(), ImGui.GetColorU32(open ? Gold : new Vector4(0.33f, 0.33f, 0.33f, 1f)), 0, ImDrawFlags.None, 1f);
        return open;
    }

    // Titre de section : petit, doré, en majuscules, avec un filet dessous.
    public static void Section(string text)
    {
        ImGui.Spacing();
        ImGui.PushStyleColor(ImGuiCol.Text, Gold);
        ImGui.TextUnformatted(text.ToUpperInvariant());
        ImGui.PopStyleColor();
        ImGui.Separator();
    }

    // Même chose pour un nombre à virgule : un dixième par clic.
    public static bool Float(string label, ref float value, float min, float max, string format = "%.3f")
    {
        var shown = StartSlider(label);
        var changed = ImGui.SliderFloat("##v", ref value, min, max, format);
        var step = Steps();
        if (step != 0 && Math.Clamp(MathF.Round(value * 10 + step) / 10, min, max) is var next && next != value) { value = next; changed = true; }
        EndSlider(shown);
        return changed;
    }

    private static float StepGap => 2 * ImGuiHelpers.GlobalScale;

    private static string StartSlider(string label)
    {
        var width = ImGui.CalcItemWidth() - (ImGui.GetFrameHeight() + StepGap) * 2;
        ImGui.BeginGroup();
        ImGui.PushID(label);
        ImGui.SetNextItemWidth(MathF.Max(50 * ImGuiHelpers.GlobalScale, width));
        var cut = label.IndexOf("##", StringComparison.Ordinal);
        return cut < 0 ? label : label[..cut];
    }

    private static void EndSlider(string shown)
    {
        if (shown.Length > 0)
        {
            ImGui.SameLine(0, ImGui.GetStyle().ItemInnerSpacing.X);
            ImGui.AlignTextToFramePadding();
            ImGui.TextUnformatted(shown);
        }

        ImGui.PopID();
        ImGui.EndGroup();
    }

    // Boutons « - » et « + » à la suite du curseur : -1, 1, ou 0 sans clic. Bouton maintenu : la valeur défile.
    private static int Steps()
    {
        ImGui.SameLine(0, StepGap);
        var step = StepButton("-") ? -1 : 0;
        ImGui.SameLine(0, StepGap);
        return StepButton("+") ? 1 : step;
    }

    private static bool StepButton(string sign)
    {
        ImGui.PushStyleVar(ImGuiStyleVar.FramePadding, Vector2.Zero);
        ImGui.PushButtonRepeat(true);
        var side = ImGui.GetFontSize() + 10;
        var pressed = ImGui.Button(sign, new Vector2(side));
        ImGui.PopButtonRepeat();
        ImGui.PopStyleVar();
        return pressed;
    }

    // Bouton principal : liseré doré.
    public static bool GoldButton(string label, Vector2 size = default)
    {
        ImGui.PushStyleColor(ImGuiCol.Border, Gold);
        ImGui.PushStyleColor(ImGuiCol.Text, Gold);
        ImGui.PushStyleVar(ImGuiStyleVar.FrameBorderSize, 1f);
        var pressed = ImGui.Button(label, size);
        ImGui.PopStyleVar();
        ImGui.PopStyleColor(2);
        return pressed;
    }
}
