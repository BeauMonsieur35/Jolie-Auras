using System.Globalization;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.ManagedFontAtlas;
using Dalamud.Interface.Utility;

namespace JolieAuras;

// Fenêtre de dégâts : une ligne par joueur, barre de la couleur du job, données d'IINACT.
public sealed class MeterWindow : IDisposable
{
    private readonly Plugin plugin;
    private readonly MeterClient client = new();
    // -1 = combat en cours ; sinon indice dans l'historique.
    private int shown = -1;

    public MeterWindow(Plugin plugin) => this.plugin = plugin;

    private Config Config => plugin.Config;
    public string Status => client.Status;

    private static readonly string[] Modes = { "DPS", "Soins", "Subis" };

    // Couleurs des jobs (celles des sites de classement), classes de base comprises.
    private static readonly Dictionary<string, Vector4> JobColors = new()
    {
        ["PLD"] = Hex(0xA8D2E6), ["GLA"] = Hex(0xA8D2E6), ["WAR"] = Hex(0xCF2621), ["MRD"] = Hex(0xCF2621),
        ["DRK"] = Hex(0xD126CC), ["GNB"] = Hex(0x796D30), ["WHM"] = Hex(0xFFF0DC), ["CNJ"] = Hex(0xFFF0DC),
        ["SCH"] = Hex(0x8657FF), ["AST"] = Hex(0xFFE74A), ["SGE"] = Hex(0x80A0F0), ["MNK"] = Hex(0xD69C00),
        ["PGL"] = Hex(0xD69C00), ["DRG"] = Hex(0x4164CD), ["LNC"] = Hex(0x4164CD), ["NIN"] = Hex(0xAF1964),
        ["ROG"] = Hex(0xAF1964), ["SAM"] = Hex(0xE46D04), ["RPR"] = Hex(0x965A90), ["VPR"] = Hex(0x108210),
        ["BRD"] = Hex(0x91BA5E), ["ARC"] = Hex(0x91BA5E), ["MCH"] = Hex(0x6EE1D6), ["DNC"] = Hex(0xE2B0AF),
        ["BLM"] = Hex(0xA579D6), ["THM"] = Hex(0xA579D6), ["SMN"] = Hex(0x2D9B78), ["ACN"] = Hex(0x2D9B78),
        ["RDM"] = Hex(0xE87B7B), ["PCT"] = Hex(0xFC92E1), ["BLU"] = Hex(0x3366FF),
    };

    private static Vector4 Hex(uint rgb) => new(((rgb >> 16) & 0xFF) / 255f, ((rgb >> 8) & 0xFF) / 255f, (rgb & 0xFF) / 255f, 1);

    private static string Short(float v) => v >= 1_000_000 ? (v / 1_000_000).ToString("0.00", CultureInfo.InvariantCulture) + "M"
        : v >= 10_000 ? (v / 1000).ToString("0.0", CultureInfo.InvariantCulture) + "k"
        : v.ToString("0", CultureInfo.InvariantCulture);

    public void Draw(List<(Vector2 Min, Vector2 Max)> covers)
    {
        if (!Config.MeterEnabled) return;
        client.Update();

        var history = client.History;
        if (shown >= history.Count) shown = -1;
        var encounter = shown < 0 ? client.Current : history[shown];

        // Joué : masquée sous les fenêtres du jeu, comme les icônes.
        var min = ImGui.GetMainViewport().Pos + Config.MeterPos;
        var max = min + Config.MeterSize;
        if (Config.Locked && covers.Any(c => min.X < c.Max.X && max.X > c.Min.X && min.Y < c.Max.Y && max.Y > c.Min.Y)) return;
        if (Config.Locked && Config.MeterHideEmpty && encounter == null) return;

        var scale = ImGuiHelpers.GlobalScale;
        var flags = ImGuiWindowFlags.NoTitleBar | ImGuiWindowFlags.NoScrollbar | ImGuiWindowFlags.NoScrollWithMouse
                    | ImGuiWindowFlags.NoCollapse | ImGuiWindowFlags.NoSavedSettings | ImGuiWindowFlags.NoFocusOnAppearing;
        if (Config.Locked) flags |= ImGuiWindowFlags.NoMove | ImGuiWindowFlags.NoResize;

        ImGuiHelpers.ForceNextWindowMainViewport();
        ImGui.SetNextWindowPos(min, Config.Locked ? ImGuiCond.Always : ImGuiCond.Appearing);
        ImGui.SetNextWindowSize(Config.MeterSize, Config.Locked ? ImGuiCond.Always : ImGuiCond.Appearing);
        ImGui.SetNextWindowSizeConstraints(new Vector2(160, 80) * scale, new Vector2(2000, 2000));

        // Même style que les réglages de JolieAuras : fond sombre, liseré fin, titres dorés ; seule l'opacité du fond change.
        var font = Font(Math.Clamp(Config.MeterFontSize, 10, 40));
        using var pushed = font.Available ? font.Push() : null;
        Ui.PushStyle();
        ImGui.PushStyleColor(ImGuiCol.WindowBg, new Vector4(0.065f, 0.065f, 0.085f, Config.MeterOpacity / 100f));
        ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, new Vector2(8, 6) * scale);
        ImGui.PushStyleVar(ImGuiStyleVar.ItemSpacing, new Vector2(6, 4) * scale);
        ImGui.PushStyleVar(ImGuiStyleVar.FramePadding, new Vector2(6, 2) * scale);

        if (ImGui.Begin("Dégâts###jolieaurasmeter", flags))
        {
            DrawHeader(encounter, history);
            DrawRows(encounter);

            // Place et taille gardées quand on la déplace ou l'agrandit (déverrouillé).
            if (!Config.Locked)
            {
                var pos = ImGui.GetWindowPos() - ImGui.GetMainViewport().Pos;
                var size = ImGui.GetWindowSize();
                if ((pos != Config.MeterPos || size != Config.MeterSize) && !ImGui.IsMouseDown(ImGuiMouseButton.Left))
                {
                    Config.MeterPos = pos;
                    Config.MeterSize = size;
                    plugin.Save();
                }
            }
        }

        ImGui.End();
        ImGui.PopStyleVar(3);
        ImGui.PopStyleColor();
        Ui.PopStyle();
    }

    // Police de Dalamud à sa vraie taille (nette, comme les réglages), une par taille demandée.
    private readonly Dictionary<int, IFontHandle> fontHandles = new();

    private IFontHandle Font(int size)
    {
        if (!fontHandles.TryGetValue(size, out var handle))
            fontHandles[size] = handle = Plugin.PluginInterface.UiBuilder.FontAtlas.NewDelegateFontHandle(e => e.OnPreBuild(tk => tk.AddDalamudDefaultFont(size * ImGuiHelpers.GlobalScale)));
        return handle;
    }

    private void DrawHeader(MeterEncounter? encounter, List<MeterEncounter> history)
    {
        var mode = Math.Clamp(Config.MeterMode, 0, 2);

        // Trois boutons comme les onglets des réglages : celui choisi a le liseré doré.
        for (var i = 0; i < Modes.Length; i++)
        {
            if (i > 0) ImGui.SameLine();
            var pressed = i == mode ? Ui.GoldButton(Modes[i] + "##metermode" + i) : ImGui.Button(Modes[i] + "##metermode" + i);
            if (pressed && i != mode)
            {
                Config.MeterMode = i;
                plugin.Save();
            }
        }

        // Historique, à droite.
        var label = (shown < 0 ? "En cours" : $"Combat {shown + 1}") + "##meterhistory";
        ImGui.SameLine(ImGui.GetWindowContentRegionMax().X - ImGui.CalcTextSize(label.Split('#')[0]).X - ImGui.GetStyle().FramePadding.X * 2);
        if (ImGui.Button(label)) ImGui.OpenPopup("##meterhistorypopup");
        if (ImGui.IsItemHovered()) ImGui.SetTooltip("Combats précédents");

        if (ImGui.BeginPopup("##meterhistorypopup"))
        {
            if (ImGui.Selectable("Combat en cours", shown < 0)) shown = -1;
            for (var i = 0; i < history.Count; i++)
                if (ImGui.Selectable($"{history[i].Title}  {history[i].Duration}  ({Short(history[i].Dps)} DPS)##h{i}", shown == i)) shown = i;
            ImGui.EndPopup();
        }

        // Ligne du combat : titre doré, durée et total à droite (vert tant que le combat dure).
        if (encounter == null)
        {
            ImGui.TextDisabled(client.Connected ? "En attente d'un combat" : client.Status);
            ImGui.Separator();
            return;
        }

        var total = mode switch { 1 => encounter.Hps, 2 => encounter.DamageTaken, _ => encounter.Dps };
        ImGui.TextColored(Ui.Gold, encounter.Title.ToUpperInvariant());
        var info = $"{encounter.Duration}   {Short(total)}";
        ImGui.SameLine(ImGui.GetWindowContentRegionMax().X - ImGui.CalcTextSize(info).X);
        ImGui.TextColored(encounter.Active ? Ui.Green : Ui.Muted, info);
        ImGui.Separator();
    }

    private void DrawRows(MeterEncounter? encounter)
    {
        if (encounter == null) return;
        var mode = Math.Clamp(Config.MeterMode, 0, 2);
        float Value(MeterCombatant c) => mode switch { 1 => c.Hps, 2 => c.DamageTaken, _ => c.Dps };
        var rows = encounter.Combatants.Where(c => Value(c) > 0).OrderByDescending(Value).ToList();
        if (rows.Count == 0) return;

        var scale = ImGuiHelpers.GlobalScale;
        var draw = ImGui.GetWindowDrawList();
        var height = Math.Clamp(Config.MeterRowHeight, 12, 60) * scale;
        var gap = 1 * scale;
        var top = Value(rows[0]);
        var takenTotal = rows.Sum(c => c.DamageTaken);
        var me = Plugin.Objects.LocalPlayer?.Name.TextValue;

        for (var i = 0; i < rows.Count; i++)
        {
            var c = rows[i];
            var at = ImGui.GetCursorScreenPos();
            var width = ImGui.GetContentRegionAvail().X;
            if (at.Y + height > ImGui.GetWindowPos().Y + ImGui.GetWindowSize().Y) break;

            var color = JobColors.TryGetValue(c.Job, out var jc) ? jc : new Vector4(0.6f, 0.6f, 0.6f, 1);
            var value = Value(c);
            draw.AddRectFilled(at, at + new Vector2(width, height), ImGui.GetColorU32(new Vector4(0.105f, 0.105f, 0.135f, 0.85f)));
            draw.AddRectFilled(at, at + new Vector2(width * (top > 0 ? value / top : 0), height), ImGui.GetColorU32(color with { W = c.Name == me ? 0.95f : 0.7f }));
            // Liseré noir d'un pixel, comme les barres de JolieAuras.
            draw.AddRect(at, at + new Vector2(width, height), ImGui.GetColorU32(new Vector4(0, 0, 0, 1)));

            var pct = mode switch { 1 => c.HealedPct, 2 => takenTotal > 0 ? c.DamageTaken / takenTotal * 100 : 0, _ => c.DamagePct };
            var left = $"{i + 1}. {c.Name}";
            var right = $"{Short(value)}  {pct:0}%";
            var textY = at.Y + (height - ImGui.GetTextLineHeight()) / 2;
            Shadowed(draw, new Vector2(at.X + 4 * scale, textY), left);
            Shadowed(draw, new Vector2(at.X + width - 4 * scale - ImGui.CalcTextSize(right).X, textY), right);

            ImGui.InvisibleButton($"##meterrow{i}", new Vector2(width, height));
            if (ImGui.IsItemHovered())
            {
                ImGui.BeginTooltip();
                ImGui.TextColored(color, $"{c.Name}  ({c.Job})");
                ImGui.Text($"Dégâts : {Short(c.Damage)}  ({c.DamagePct:0}%)   DPS : {Short(c.Dps)}");
                ImGui.Text($"Critiques : {c.CritPct:0.0}%   Coups directs : {c.DirectPct:0.0}%   Crit. directs : {c.CritDirectPct:0.0}%");
                ImGui.Text($"Soins : {Short(c.Healed)}  ({c.HealedPct:0}%)   HPS : {Short(c.Hps)}   Surplus : {c.OverHealPct:0}%");
                ImGui.Text($"Dégâts subis : {Short(c.DamageTaken)}   Morts : {c.Deaths}");
                if (c.MaxHit.Length > 0) ImGui.Text($"Plus gros coup : {c.MaxHit}");
                ImGui.EndTooltip();
            }

            ImGui.SetCursorScreenPos(at + new Vector2(0, height + gap));
        }
    }

    private static void Shadowed(ImDrawListPtr draw, Vector2 at, string text)
    {
        var black = ImGui.GetColorU32(new Vector4(0, 0, 0, 1));
        foreach (var o in new[] { new Vector2(-1, 0), new Vector2(1, 0), new Vector2(0, -1), new Vector2(0, 1) })
            draw.AddText(at + o, black, text);
        draw.AddText(at, 0xFFFFFFFF, text);
    }

    public void Dispose()
    {
        client.Dispose();
        foreach (var handle in fontHandles.Values) handle.Dispose();
    }
}
