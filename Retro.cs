using System.Numerics;
using System.Reflection;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.ManagedFontAtlas;
using Dalamud.Interface.Utility;

namespace JolieAuras;

// « Style rétro » de la fenêtre de réglages : bleu nuit et crème, lignes arrondies. Mêmes pages, mêmes réglages.
internal static partial class Ui
{
    // Vrai seulement pendant le dessin de la fenêtre de réglages : les autres fenêtres gardent leur style.
    public static bool Retro { get; set; }
    public static IFontHandle? HeadFont { get; set; }

    private static readonly Vector4 Cream = new(0.976f, 0.933f, 0.875f, 1f);
    private static readonly Vector4 Night = new(0.043f, 0.051f, 0.110f, 1f);
    private static readonly Vector4[] Rainbow = { new(0.25f, 0.84f, 0.91f, 1f), new(0.37f, 0.83f, 0.54f, 1f), new(1f, 0.76f, 0.10f, 1f), new(0.94f, 0.28f, 0.31f, 1f) };

    // Un gris du style habituel, ou le bleu nuit de même clarté.
    private static Vector4 Gray(float v) => Retro ? new Vector4(v * 0.78f, v * 0.82f, v * 1.2f, 1f) : new Vector4(v, v, v, 1f);

    // Couleur d'un élément d'ImGui en style rétro, à partir de celle du style habituel.
    private static Vector4 RetroTint(ImGuiCol slot, Vector4 color)
    {
        switch (slot)
        {
            case ImGuiCol.WindowBg: return new Vector4(0.035f, 0.043f, 0.102f, 0.97f);
            case ImGuiCol.PopupBg: return new Vector4(0.047f, 0.055f, 0.125f, 0.99f);
            case ImGuiCol.Border: return Cream with { W = 0.24f };
            case ImGuiCol.Text: return Cream;
            case ImGuiCol.TextDisabled: return Muted;
            case ImGuiCol.CheckMark: return Gold;
            case ImGuiCol.SliderGrab: return Cream with { W = 0.85f };
            case ImGuiCol.SliderGrabActive: return Cream;
            case ImGuiCol.TextSelectedBg: return Gold with { W = 0.35f };
        }

        return color.X == color.Y && color.Y == color.Z ? Gray(color.X) with { W = color.W } : color;
    }

    private static float Round(float normal, float retro) => Retro ? retro * ImGuiHelpers.GlobalScale : normal;

    // Texte écrit avec la police des titres (majuscules en style rétro).
    private static IDisposable? Heading() => Retro && HeadFont is { Available: true } font ? font.Push() : null;

    // Ligne d'un réglage : bande arrondie, avec un liseré de couleurs sous la souris.
    private static bool inCard;
    private static readonly Stack<bool> KeptCards = new();

    private static void RowPill()
    {
        var min = new Vector2(MathF.Round(rowAt.X - Pad) + 1, rowAt.Y);
        var max = new Vector2(MathF.Round(Right + Pad) - 1, rowAt.Y + RowHeight);
        var draw = ImGui.GetWindowDrawList();
        var round = RowHeight / 2;
        draw.AddRectFilled(min, max, ImGui.GetColorU32(new Vector4(0.02f, 0.027f, 0.078f, 0.6f)), round);
        if (ImGui.IsWindowHovered(ImGuiHoveredFlags.AllowWhenBlockedByActiveItem) && ImGui.IsMouseHoveringRect(min, max)) RainbowEdge(draw, min, max, round);
        else draw.AddRect(min, max, ImGui.GetColorU32(Cream with { W = 0.24f }), round, ImDrawFlags.None, 1f);
    }

    // Contour blanc, dont chaque point prend ensuite la couleur de sa place.
    private static unsafe void RainbowEdge(ImDrawListPtr draw, Vector2 min, Vector2 max, float round)
    {
        var first = draw.VtxBuffer.Size;
        // Le côté est découpé, sinon la couleur sauterait d'un bout à l'autre.
        const int steps = 10;
        var (left, right) = (min.X + round, max.X - round);
        draw.PathClear();
        draw.PathArcTo(new Vector2(left, min.Y + round), round, MathF.PI / 2, MathF.PI * 1.5f, 16);
        for (var i = 1; i < steps; i++) draw.PathLineTo(new Vector2(left + (right - left) * i / steps, min.Y));
        draw.PathArcTo(new Vector2(right, min.Y + round), round, -MathF.PI / 2, MathF.PI / 2, 16);
        for (var i = 1; i < steps; i++) draw.PathLineTo(new Vector2(right + (left - right) * i / steps, max.Y));
        draw.PathStroke(0xFFFFFFFF, ImDrawFlags.Closed, 2f * ImGuiHelpers.GlobalScale);
        for (var i = first; i < draw.VtxBuffer.Size; i++)
        {
            ref var point = ref draw.VtxBuffer.Data[i];
            var part = Math.Clamp((point.Pos.X - min.X) / MathF.Max(1, max.X - min.X), 0, 1) * (Rainbow.Length - 1);
            var at = Math.Min((int)part, Rainbow.Length - 2);
            var color = ImGui.GetColorU32(Vector4.Lerp(Rainbow[at], Rainbow[at + 1], part - at));
            point.Col = (color & 0x00FFFFFF) | (point.Col & 0xFF000000);
        }
    }

    // Titre d'une carte : majuscules, puis un trait jusqu'au réglage posé à droite.
    private static float ruleFrom;

    private static void RetroTitle(string shown)
    {
        using var font = Heading();
        var text = shown.ToUpperInvariant();
        var size = ImGui.CalcTextSize(text);
        var left = rowAt.X - Pad + 2;
        ImGui.GetWindowDrawList().AddText(new Vector2(left, rowAt.Y + (RowTall - size.Y) / 2), ImGui.GetColorU32(Cream), text);
        helpEnd = ruleFrom = left + size.X;
    }

    private static float RowTall { get; set; }

    private static void RetroRule(float to)
    {
        var from = MathF.Max(ruleFrom, helpEnd) + Em * 0.6f;
        ruleFrom = 0;
        if (to - from < Em) return;
        var y = MathF.Round(rowAt.Y + RowHeight / 2);
        ImGui.GetWindowDrawList().AddLine(new Vector2(from, y), new Vector2(to, y), ImGui.GetColorU32(Cream with { W = 0.4f }), 1f);
    }

    // Liste dans une ligne arrondie : le choix en cours à droite, sans cadre.
    private static bool RetroCombo(string id, string preview, float width)
    {
        var at = ImGui.GetCursorScreenPos();
        var high = ImGui.GetFrameHeight();
        ImGui.PushStyleColor(ImGuiCol.FrameBg, Vector4.Zero);
        ImGui.PushStyleColor(ImGuiCol.FrameBgHovered, Vector4.Zero);
        ImGui.PushStyleColor(ImGuiCol.Text, Vector4.Zero);
        var open = ImGui.BeginCombo("##" + id, preview, ImGuiComboFlags.HeightLarge | ImGuiComboFlags.NoArrowButton);
        ImGui.PopStyleColor(3);
        // Dans la liste ouverte, on dessine encore sur la ligne d'où elle vient.
        var draw = open ? rowDraw : ImGui.GetWindowDrawList();
        var arm = Em * 0.2f;
        var middle = new Vector2(at.X + width - arm * 1.2f, at.Y + high / 2);
        var ink = ImGui.GetColorU32(Cream);
        draw.AddLine(middle + new Vector2(-arm, -arm * 0.5f), middle + new Vector2(0, arm * 0.6f), ink, 1.6f);
        draw.AddLine(middle + new Vector2(0, arm * 0.6f), middle + new Vector2(arm, -arm * 0.5f), ink, 1.6f);
        var size = ImGui.CalcTextSize(Shown(preview));
        var end = middle.X - arm - Em * 0.45f;
        draw.PushClipRect(at, new Vector2(end, at.Y + high), true);
        draw.AddText(new Vector2(MathF.Round(MathF.Max(at.X, end - size.X)), at.Y + (high - size.Y) / 2), ImGui.GetColorU32(Cream with { W = 0.85f }), Shown(preview));
        draw.PopClipRect();
        return open;
    }

    private static ImDrawListPtr rowDraw;

    // Onglets d'une page : majuscules, celui qui est ouvert est entouré. Fenêtre étroite : plus serrés.
    private static bool RetroTabs(string[] names, ref int index)
    {
        var place = Right - rowLeft;
        var high = RowHeight;
        using var font = Heading();
        var labels = names.Select(n => n.ToUpperInvariant()).ToArray();
        var pad = Em * 0.85f;
        if (Wide() > place) pad = Em * 0.45f;
        if (Wide() > place) labels = names;
        float Wide() => labels.Sum(n => ImGui.CalcTextSize(n).X + pad * 2);
        var at = new Vector2(MathF.Round(Right - Wide()), rowAt.Y);
        var changed = false;
        var draw = ImGui.GetWindowDrawList();
        for (var i = 0; i < names.Length; i++)
        {
            var size = ImGui.CalcTextSize(labels[i]);
            var box = new Vector2(size.X + pad * 2, high);
            ImGui.SetCursorScreenPos(at);
            if (ImGui.InvisibleButton("onglet" + i, box) && i != index) { index = i; changed = true; }
            var hot = ImGui.IsItemHovered();
            if (i == index) draw.AddRect(at, at + box, ImGui.GetColorU32(Cream), high / 2, ImDrawFlags.None, 1.5f);
            draw.AddText(at + (box - size) / 2, ImGui.GetColorU32(i == index || hot ? Vector4.One : Muted), labels[i]);
            at.X += box.X;
        }

        return changed;
    }

    // Titre d'une catégorie du menu, suivi d'un trait.
    public static void MenuTitle(Vector2 at, float right, string name)
    {
        var draw = ImGui.GetWindowDrawList();
        using var font = Heading();
        var text = name.ToUpperInvariant();
        var size = ImGui.CalcTextSize(text);
        draw.AddText(at, ImGui.GetColorU32(Cream), text);
        var y = MathF.Round(at.Y + size.Y / 2);
        draw.AddLine(new Vector2(at.X + size.X + size.Y * 0.6f, y), new Vector2(right, y), ImGui.GetColorU32(Cream with { W = 0.3f }), 1f);
    }

    // Page du menu : bande crème quand elle est ouverte, texte éteint quand le module l'est.
    public static void MenuPage(Vector2 at, Vector2 size, string name, bool on, bool hot, bool active)
    {
        var draw = ImGui.GetWindowDrawList();
        var edge = new Vector2(MathF.Round(Em * 0.35f), 1);
        if (on) draw.AddRectFilled(at + edge, at + size - edge, ImGui.GetColorU32(Cream), size.Y / 2);
        var ink = on ? Night : hot ? Vector4.One : active ? Cream with { W = 0.82f } : Muted with { W = 0.65f };
        draw.AddText(at + new Vector2(Em * 0.95f, (size.Y - ImGui.GetFontSize()) / 2), ImGui.GetColorU32(ink), name);
    }

    private static string Shown(string label) => label.IndexOf("##", StringComparison.Ordinal) is >= 0 and var cut ? label[..cut] : label;
}

public sealed partial class SettingsWindow
{
    private static readonly ushort[] RetroRange = { 0x20, 0x17F, 0x2010, 0x2044, 0x20AC, 0x20AC, 0 };
    private IFontHandle? retroText, retroTitle, retroHead;

    // Polices libres (licence OFL) fournies avec le plugin. Un caractère absent vient de la police de Dalamud.
    private static IFontHandle RetroFont(string file, float size) => Plugin.PluginInterface.UiBuilder.FontAtlas.NewDelegateFontHandle(e => e.OnPreBuild(tk =>
    {
        var pixels = size * ImGuiHelpers.GlobalScale;
        var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("JolieAuras.Polices." + file)!;
        var font = tk.AddFontFromStream(stream, new SafeFontConfig { SizePx = pixels, GlyphRanges = RetroRange }, false, file);
        tk.AddDalamudAssetFont(Dalamud.DalamudAsset.NotoSansCjkMedium, new SafeFontConfig { SizePx = pixels, MergeFont = font });
        tk.Font = font;
    }));

    private void StartRetro()
    {
        Ui.Retro = Config.RetroStyle;
        if (!Ui.Retro) return;
        retroText ??= RetroFont("Barlow-Medium.ttf", 20);
        retroTitle ??= RetroFont("Urbanist-ExtraBold.ttf", 27);
        retroHead ??= RetroFont("Urbanist-ExtraBold.ttf", 17);
        Ui.HeadFont = retroHead;
    }

    private IDisposable? PushText()
    {
        var font = Ui.Retro && retroText is { Available: true } ? retroText : settingsFont;
        return font is { Available: true } ? font.Push() : null;
    }

    private IDisposable? PushTitle()
    {
        var font = Ui.Retro && retroTitle is { Available: true } ? retroTitle : titleFont;
        return font is { Available: true } ? font.Push() : null;
    }

    private void DropRetro()
    {
        retroText?.Dispose();
        retroTitle?.Dispose();
        retroHead?.Dispose();
    }
}
