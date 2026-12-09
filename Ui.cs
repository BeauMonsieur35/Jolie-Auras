using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility;

namespace JolieAuras;

// Style sobre et épuré des réglages (fond sombre, panneaux plats, titres dorés) et quelques composants maison.
internal static class Ui
{
    public static readonly Vector4 Gold = new(0.96f, 0.78f, 0.28f, 1f);
    public static readonly Vector4 Green = new(0.30f, 0.82f, 0.42f, 1f);
    public static readonly Vector4 Muted = new(0.55f, 0.56f, 0.60f, 1f);

    private const int ColorCount = 27;
    private const int VarCount = 11;

    private static void Color(ImGuiCol slot, float r, float g, float b, float a = 1f) =>
        ImGui.PushStyleColor(slot, new Vector4(r, g, b, a));

    // À appeler avant Begin ; PopStyle après End.
    public static void PushStyle()
    {
        Color(ImGuiCol.WindowBg, 0.065f, 0.065f, 0.085f, 0.98f);
        Color(ImGuiCol.ChildBg, 0.085f, 0.085f, 0.105f);
        Color(ImGuiCol.PopupBg, 0.08f, 0.08f, 0.10f, 0.98f);
        Color(ImGuiCol.Border, 0.20f, 0.20f, 0.25f);
        Color(ImGuiCol.TitleBg, 0.05f, 0.05f, 0.065f);
        Color(ImGuiCol.TitleBgActive, 0.065f, 0.065f, 0.085f);
        Color(ImGuiCol.FrameBg, 0.105f, 0.105f, 0.135f);
        Color(ImGuiCol.FrameBgHovered, 0.15f, 0.15f, 0.19f);
        Color(ImGuiCol.FrameBgActive, 0.18f, 0.18f, 0.23f);
        Color(ImGuiCol.Button, 0.125f, 0.125f, 0.16f);
        Color(ImGuiCol.ButtonHovered, 0.19f, 0.19f, 0.24f);
        Color(ImGuiCol.ButtonActive, 0.25f, 0.25f, 0.31f);
        Color(ImGuiCol.Header, 0.13f, 0.13f, 0.17f);
        Color(ImGuiCol.HeaderHovered, 0.19f, 0.19f, 0.24f);
        Color(ImGuiCol.HeaderActive, 0.24f, 0.24f, 0.30f);
        Color(ImGuiCol.Tab, 0f, 0f, 0f, 0f);
        Color(ImGuiCol.TabHovered, 0.15f, 0.15f, 0.19f);
        Color(ImGuiCol.TabActive, 0.085f, 0.085f, 0.105f);
        Color(ImGuiCol.Separator, 0.17f, 0.17f, 0.21f);
        Color(ImGuiCol.Text, 0.86f, 0.87f, 0.90f);
        Color(ImGuiCol.TextDisabled, 0.50f, 0.51f, 0.55f);
        Color(ImGuiCol.CheckMark, Green.X, Green.Y, Green.Z);
        Color(ImGuiCol.SliderGrab, 0.16f, 0.58f, 0.54f);
        Color(ImGuiCol.SliderGrabActive, 0.24f, 0.76f, 0.70f);
        Color(ImGuiCol.ScrollbarBg, 0f, 0f, 0f, 0f);
        Color(ImGuiCol.ScrollbarGrab, 0.22f, 0.22f, 0.28f);
        Color(ImGuiCol.TextSelectedBg, 0.16f, 0.58f, 0.54f, 0.45f);

        ImGui.PushStyleVar(ImGuiStyleVar.WindowRounding, 0f);
        ImGui.PushStyleVar(ImGuiStyleVar.ChildRounding, 0f);
        ImGui.PushStyleVar(ImGuiStyleVar.PopupRounding, 0f);
        ImGui.PushStyleVar(ImGuiStyleVar.FrameRounding, 1f);
        ImGui.PushStyleVar(ImGuiStyleVar.GrabRounding, 0f);
        ImGui.PushStyleVar(ImGuiStyleVar.ScrollbarRounding, 0f);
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
        ImGui.GetWindowDrawList().AddRect(ImGui.GetItemRectMin(), ImGui.GetItemRectMax(), ImGui.GetColorU32(open ? Gold : new Vector4(0.32f, 0.32f, 0.38f, 1f)), 0, ImDrawFlags.None, 1f);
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
        ImGui.SameLine();
        ImGui.SetCursorPosX(start + (w - box) / 2);
        ImGui.SetNextItemWidth(box);
        var typed = value;
        if (ImGui.InputInt($"##{id}v", ref typed, 0, 0))
        {
            value = Math.Clamp(typed, min, max);
            changed = true;
        }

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
