using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility;

namespace JolieAuras;

// Style sobre et épuré des réglages (fond sombre, panneaux plats, titres dorés) et quelques composants maison.
internal static partial class Ui
{
    public static Vector4 Gold => Retro ? new Vector4(1f, 0.76f, 0.10f, 1f) : new Vector4(0.96f, 0.78f, 0.28f, 1f);
    public static readonly Vector4 Green = new(0.30f, 0.82f, 0.42f, 1f);
    public static Vector4 Muted => Retro ? new Vector4(0.66f, 0.64f, 0.63f, 1f) : new Vector4(0.58f, 0.58f, 0.58f, 1f);

    // Fond des fenêtres : noir, sans teinte bleue.
    public static Vector4 Back(float alpha) => new(0.065f, 0.065f, 0.065f, alpha);

    private const int ColorCount = 40;
    private const int VarCount = 11;

    private static void Color(ImGuiCol slot, float r, float g, float b, float a = 1f) =>
        ImGui.PushStyleColor(slot, Retro ? RetroTint(slot, new Vector4(r, g, b, a)) : new Vector4(r, g, b, a));

    // À appeler avant Begin ; PopStyle après End.
    public static void PushStyle()
    {
        Color(ImGuiCol.WindowBg, 0.065f, 0.065f, 0.065f, 0.98f);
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
        Color(ImGuiCol.Text, 0.88f, 0.88f, 0.88f);
        Color(ImGuiCol.TextDisabled, 0.52f, 0.52f, 0.52f);
        Color(ImGuiCol.CheckMark, Green.X, Green.Y, Green.Z);
        Color(ImGuiCol.SliderGrab, 0.16f, 0.58f, 0.54f);
        Color(ImGuiCol.SliderGrabActive, 0.24f, 0.76f, 0.70f);
        Color(ImGuiCol.ScrollbarBg, 0f, 0f, 0f, 0f);
        Color(ImGuiCol.ScrollbarGrab, 0.22f, 0.22f, 0.22f);
        Color(ImGuiCol.TextSelectedBg, 0.16f, 0.58f, 0.54f, 0.45f);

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

        ImGui.PushStyleVar(ImGuiStyleVar.WindowRounding, Round(0, 12));
        ImGui.PushStyleVar(ImGuiStyleVar.ChildRounding, 0f);
        ImGui.PushStyleVar(ImGuiStyleVar.PopupRounding, Round(0, 8));
        ImGui.PushStyleVar(ImGuiStyleVar.FrameRounding, Round(1, 14));
        ImGui.PushStyleVar(ImGuiStyleVar.GrabRounding, Round(0, 8));
        ImGui.PushStyleVar(ImGuiStyleVar.ScrollbarRounding, Round(0, 8));
        ImGui.PushStyleVar(ImGuiStyleVar.TabRounding, 0f);
        ImGui.PushStyleVar(ImGuiStyleVar.WindowBorderSize, 1f);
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

    // Curseur avec « - » et « + » à sa droite, puis son nom. La largeur demandée comprend les boutons.
    public static bool Int(string label, ref int value, int min, int max, string format = "%d")
    {
        var shown = StartSlider(label);
        var changed = ImGui.SliderInt("##v", ref value, min, max, format);
        var step = Steps();
        if (step != 0 && Math.Clamp(value + step, min, max) is var next && next != value) { value = next; changed = true; }
        EndSlider(shown);
        return changed;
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

    private static float StepSide => Retro ? MathF.Round(ImGui.GetFontSize() * 1.15f) : ImGui.GetFontSize() + 10;

    private static bool StepButton(string sign)
    {
        ImGui.PushStyleVar(ImGuiStyleVar.FramePadding, Vector2.Zero);
        ImGui.PushButtonRepeat(true);
        var side = StepSide;
        if (Retro)
        {
            ImGui.PushStyleVar(ImGuiStyleVar.FrameBorderSize, 1f);
            ImGui.PushStyleColor(ImGuiCol.Button, Vector4.Zero);
        }

        var pressed = ImGui.Button(sign, new Vector2(side));
        if (Retro)
        {
            ImGui.PopStyleColor();
            ImGui.PopStyleVar();
        }

        ImGui.PopButtonRepeat();
        ImGui.PopStyleVar();
        return pressed;
    }

    // Curseur fin : titre centré, minimum et maximum aux extrémités, valeur dans une petite case au centre.
    public static bool Slider(string id, string label, ref int value, int min, int max, float width = 0)
    {
        var w = width > 0 ? width : ImGui.GetContentRegionAvail().X;
        var changed = false;
        ImGui.BeginGroup();

        var start = ImGui.GetCursorPosX();
        ImGui.SetCursorPosX(start + MathF.Max(0, (w - ImGui.CalcTextSize(label).X) / 2));
        ImGui.TextUnformatted(label);

        ImGui.SetNextItemWidth(w);
        if (ImGui.SliderInt($"##{id}", ref value, min, max, string.Empty)) changed = true;

        ImGui.TextColored(Muted, min.ToString());
        var box = 70f * ImGuiHelpers.GlobalScale;
        ImGui.PushID(id);
        ImGui.SameLine();
        ImGui.SetCursorPosX(start + (w - box) / 2 - StepGap - ImGui.GetFrameHeight());
        var step = StepButton("-") ? -1 : 0;
        ImGui.SameLine(0, StepGap);
        ImGui.SetNextItemWidth(box);
        var typed = value;
        if (ImGui.InputInt($"##{id}v", ref typed, 0, 0))
        {
            value = Math.Clamp(typed, min, max);
            changed = true;
        }

        ImGui.SameLine(0, StepGap);
        if (StepButton("+")) step = 1;
        ImGui.PopID();
        if (step != 0 && Math.Clamp(value + step, min, max) is var next && next != value) { value = next; changed = true; }

        ImGui.SameLine();
        ImGui.SetCursorPosX(start + w - ImGui.CalcTextSize(max.ToString()).X);
        ImGui.TextColored(Muted, max.ToString());

        ImGui.EndGroup();
        return changed;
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
