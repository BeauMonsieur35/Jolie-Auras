using System.Globalization;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.ManagedFontAtlas;
using Dalamud.Interface.GameFonts;
using Dalamud.Interface.Utility;
using Dalamud.Interface.Textures;

namespace JolieAuras;

// Journal de combat : une ligne par joueur, barre de la couleur du job, données d'IINACT.
public sealed partial class MeterWindow : IDisposable
{
    private readonly Plugin plugin;
    private readonly MeterClient client = new();
    private readonly Fonts gameFonts = new();
    // -1 = combat en cours ; sinon indice dans l'historique.
    private int shown = -1;

    public MeterWindow(Plugin plugin) => this.plugin = plugin;

    private Config Config => plugin.Config;
    public string Status => client.Status;

    private static readonly string[] Modes = { "Dégâts", "Soins", "Tank" };

    // Couleurs des jobs (celles des sites de classement), classes de base comprises.
    // Couleur selon l'élément de la compétence (colonne Aspect du jeu) : feu, glace, vent, terre, foudre, eau.
    private static readonly Dictionary<byte, Vector4> ElementColors = new()
    {
        [1] = new(1.00f, 0.55f, 0.10f, 1),   // feu : orange
        [2] = new(0.53f, 0.81f, 0.98f, 1),   // glace : bleu ciel
        [3] = new(0.56f, 0.93f, 0.56f, 1),   // vent : vert clair
        [4] = new(0.76f, 0.60f, 0.42f, 1),   // terre : marron clair
        [5] = new(0.65f, 0.30f, 0.90f, 1),   // foudre : violet
        [6] = new(0.10f, 0.22f, 0.70f, 1),   // eau : bleu foncé
        [7] = new(0.55f, 0.55f, 0.58f, 1),   // neutre : gris
        [0] = new(0.55f, 0.55f, 0.58f, 1),
    };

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
        DrawJournal();
        WatchZone();
        DrawClearAsk();
        if (Config.MeterHidden)
        {
            client.Update();
            DrawShowButton();
            return;
        }

        client.Update();

        var history = client.History;
        if (shown >= history.Count) shown = -1;
        var encounter = shown == -2 ? client.TotalEncounter() : shown < 0 ? client.Current : history[shown];
        // Aperçu tant que les réglages sont ouverts (déverrouillé).
        if (Config.MeterPreview && !Config.Locked) encounter = Preview;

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
        var font = Font(Math.Clamp(Config.MeterTitleSize, 10, 40));
        using var pushed = font.Available ? font.Push() : null;
        Ui.PushStyle();
        ImGui.PushStyleColor(ImGuiCol.WindowBg, new Vector4(0.065f, 0.065f, 0.085f, Config.MeterOpacity / 100f));
        ImGui.PushStyleColor(ImGuiCol.Border, Config.MeterWindowBorderColor);
        ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, new Vector2(8, 6) * scale);
        ImGui.PushStyleVar(ImGuiStyleVar.ItemSpacing, new Vector2(6, 4) * scale);
        ImGui.PushStyleVar(ImGuiStyleVar.FramePadding, new Vector2(6, 2) * scale);


        if (ImGui.Begin("Journal de combat###jolieaurasmeter", flags))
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
        ImGui.PopStyleColor(2);
        Ui.PopStyle();

        if (detailPlayer != null && encounter != null) DrawDetail(encounter);
    }

    // Entrée dans une nouvelle zone : dans un donjon (ou autre contenu), on propose d'effacer le journal.
    private uint lastZone;
    private bool askClear;

    private void WatchZone()
    {
        var zone = Plugin.ClientState.TerritoryType;
        if (zone == 0 || zone == lastZone) return;
        var first = lastZone == 0;
        lastZone = zone;
        if (first) return;
        var duty = Plugin.DataManager.GetExcelSheet<Lumina.Excel.Sheets.TerritoryType>().TryGetRow(zone, out var row) && row.ContentFinderCondition.RowId != 0;
        if (duty && (client.History.Count > 0 || client.Current != null)) askClear = true;
    }

    private void DrawClearAsk()
    {
        if (!askClear) return;
        var scale = ImGuiHelpers.GlobalScale;
        Ui.PushStyle();
        ImGuiHelpers.ForceNextWindowMainViewport();
        var viewport = ImGui.GetMainViewport();
        ImGui.SetNextWindowPos(viewport.Pos + viewport.Size * new Vector2(0.5f, 0.3f), ImGuiCond.Always, new Vector2(0.5f, 0.5f));
        if (ImGui.Begin("##jolieaurasclearask", ImGuiWindowFlags.AlwaysAutoResize | ImGuiWindowFlags.NoCollapse | ImGuiWindowFlags.NoSavedSettings | ImGuiWindowFlags.NoTitleBar))
        {
            ImGui.TextUnformatted("Nouvelle instance : effacer le journal de combat ?");
            ImGui.Spacing();
            if (ImGui.Button("Effacer##clearask", new Vector2(120 * scale, 0)))
            {
                client.ClearAll();
                shown = -1;
                detailPlayer = null;
                askClear = false;
            }

            ImGui.SameLine();
            if (ImGui.Button("Garder##clearask", new Vector2(120 * scale, 0))) askClear = false;
        }

        ImGui.End();
        Ui.PopStyle();
    }

    // Module caché : il ne reste que le petit bouton « + », à la place du bouton « - » (coin haut droit).
    private void DrawShowButton()
    {
        var scale = ImGuiHelpers.GlobalScale;
        using var pushed = PushText(Config.MeterTitleFont, Config.MeterTitleSize);
        Ui.PushStyle();
        ImGui.PushStyleVar(ImGuiStyleVar.FramePadding, new Vector2(6, 2) * scale);
        var square = ImGui.GetFrameHeight();
        var pad = new Vector2(8, 6) * scale;
        ImGuiHelpers.ForceNextWindowMainViewport();
        ImGui.SetNextWindowPos(ImGui.GetMainViewport().Pos + Config.MeterPos + new Vector2(Config.MeterSize.X - square - pad.X * 2, 0), ImGuiCond.Always);
        ImGui.SetNextWindowSize(new Vector2(square) + pad * 2, ImGuiCond.Always);
        ImGui.PushStyleColor(ImGuiCol.WindowBg, new Vector4(0.065f, 0.065f, 0.085f, Config.MeterOpacity / 100f));
        ImGui.PushStyleColor(ImGuiCol.Border, Config.MeterWindowBorderColor);
        ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, pad);
        if (ImGui.Begin("##jolieaurasmetershow", ImGuiWindowFlags.NoDecoration | ImGuiWindowFlags.NoMove | ImGuiWindowFlags.NoSavedSettings | ImGuiWindowFlags.NoFocusOnAppearing))
        {
            if (ImGui.Button("+##metershow", new Vector2(square)))
            {
                Config.MeterHidden = false;
                plugin.Save();
            }

            if (ImGui.IsItemHovered()) ImGui.SetTooltip("Afficher le journal de combat");
        }

        ImGui.End();
        ImGui.PopStyleVar(2);
        ImGui.PopStyleColor(2);
        Ui.PopStyle();
    }

    // Police d'un texte de la fenêtre : celle de Dalamud (nette) ou une police du jeu / Expressway.
    private IDisposable? PushText(string font, int size)
    {
        size = Math.Clamp(size, 10, 40);
        if (font.Length > 0) return gameFonts.Push(font, GameFontFamily.Axis, size * ImGuiHelpers.GlobalScale, Config.ExpresswayPath);
        var handle = Font(size);
        return handle.Available ? handle.Push() : null;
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
        // Historique, bouton « effacer » puis bouton « cacher », à droite.
        var historyText = shown < 0 ? "En cours" : $"Combat {shown + 1}"; // sur « Total », ce bouton ramène directement à « En cours »
        var square = ImGui.GetFrameHeight();
        var historyWidth = ImGui.CalcTextSize(historyText).X + ImGui.GetStyle().FramePadding.X * 2;
        var historyX = ImGui.GetWindowContentRegionMax().X - historyWidth - (ImGui.GetStyle().ItemSpacing.X + square) * 3;
        // Bouton « Total », juste à gauche de l'historique : le journal passe sur le cumul de tous les combats enregistrés (seulement s'il reste de la place après les onglets).
        var modesEnd = ImGui.GetItemRectMax().X - (ImGui.GetWindowPos().X + ImGui.GetStyle().WindowPadding.X);
        var instanceWidth = ImGui.CalcTextSize("Total").X + ImGui.GetStyle().FramePadding.X * 2;
        var instanceX = historyX - instanceWidth - ImGui.GetStyle().ItemSpacing.X;
        if (instanceX > modesEnd + ImGui.GetStyle().ItemSpacing.X)
        {
            ImGui.SameLine(instanceX);
            var onInstance = shown == -2;
            if (onInstance ? Ui.GoldButton("Total##metertotal") : ImGui.Button("Total##metertotal")) shown = onInstance ? -1 : -2;
            if (ImGui.IsItemHovered()) ImGui.SetTooltip(onInstance ? "Revenir au combat en cours" : "Dégâts, soins et dégâts subis de tous les combats enregistrés");
        }

        ImGui.SameLine(historyX);
        if (ImGui.Button(historyText + "##meterhistory"))
        {
            if (shown == -2) shown = -1; // depuis « Total » : retour direct, sans choisir un combat
            else ImGui.OpenPopup("##meterhistorypopup");
        }

        if (ImGui.IsItemHovered()) ImGui.SetTooltip(shown == -2 ? "Revenir au combat en cours" : "Combats précédents");
        ImGui.SameLine();
        if (journalOpen ? Ui.GoldButton("J##meterjournal", new Vector2(square)) : ImGui.Button("J##meterjournal", new Vector2(square))) ToggleJournal();
        if (ImGui.IsItemHovered()) ImGui.SetTooltip("Journal détaillé : compétences, lancers, critiques… d'après les lignes d'ACT");
        ImGui.SameLine();
        if (ImGui.Button("x##meterclear", new Vector2(square)))
        {
            client.Clear();
            shown = -1;
            detailPlayer = null;
        }

        if (ImGui.IsItemHovered()) ImGui.SetTooltip("Effacer l'affichage actuel (le prochain combat s'affichera normalement)");
        ImGui.SameLine();
        if (ImGui.Button("-##meterhide", new Vector2(square)))
        {
            Config.MeterHidden = true;
            plugin.Save();
        }

        if (ImGui.IsItemHovered()) ImGui.SetTooltip("Cacher le journal de combat (le bouton + la réaffiche)");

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
            return;
        }

        var total = mode switch { 1 => encounter.Combatants.Where(c => JobColors.ContainsKey(c.Job)).Sum(EffectiveHps), 2 => encounter.DamageTaken, _ => encounter.Dps };
        // Titre (nom du combat) à gauche, temps et total à droite : chacun avec sa police, sa taille et sa couleur.
        var info = $"{encounter.Duration}   {Short(total)}";
        var lineY = ImGui.GetCursorPosY();
        // Chacun peut être caché ; s'ils le sont tous les deux, la ligne disparaît.
        if (!Config.MeterShowTitle && !Config.MeterShowTime) return;
        var afterTitle = lineY;
        if (Config.MeterShowTitle)
            using (PushText(Config.MeterTitleFont, Config.MeterTitleSize))
            {
                OutlinedHere(encounter.Title.ToUpperInvariant(), Config.MeterTitleColor, Config.MeterTitleOutline, Config.MeterTitleOutlineWidth, Config.MeterTitleOutlineColor);
                afterTitle = ImGui.GetCursorPosY();
            }

        if (Config.MeterShowTime)
            using (PushText(Config.MeterTimeFont, Config.MeterTimeSize))
            {
                ImGui.SetCursorPos(new Vector2(ImGui.GetWindowContentRegionMax().X - ImGui.CalcTextSize(info).X, lineY));
                OutlinedHere(info, encounter.Active ? Config.MeterTimeColor : Config.MeterTimeEndedColor, Config.MeterTimeOutline, Config.MeterTimeOutlineWidth, Config.MeterTimeOutlineColor);
            }

        ImGui.SetCursorPosY(MathF.Max(afterTitle, ImGui.GetCursorPosY()));
    }

    // HPS effectif : le HPS d'IINACT moins la part de surplus (OverHealPct) qu'IINACT donne aussi.
    private static float EffectiveHps(MeterCombatant c) => c.Hps * (1 - Math.Clamp(c.OverHealPct, 0, 100) / 100f);

    private void DrawRows(MeterEncounter? encounter)
    {
        if (encounter == null) return;
        var mode = Math.Clamp(Config.MeterMode, 0, 2);
        float Value(MeterCombatant c) => mode switch { 1 => EffectiveHps(c), 2 => c.DamageTaken, _ => c.Dps };
        var rows = encounter.Combatants.Where(c => Value(c) > 0 && JobColors.ContainsKey(c.Job)).OrderByDescending(Value).ToList();
        if (rows.Count == 0) return;

        var scale = ImGuiHelpers.GlobalScale;
        var draw = ImGui.GetWindowDrawList();
        var height = Math.Clamp(Config.MeterRowHeight, 12, 60) * scale;
        var gap = Math.Clamp(Config.MeterRowGap, 0, 10) * scale;
        var top = Value(rows[0]);
        var takenTotal = rows.Sum(c => c.DamageTaken);
        var healTotal = rows.Sum(EffectiveHps);
        var me = Plugin.Objects.LocalPlayer?.Name.TextValue;

        // Molette sur la fenêtre : fait défiler les joueurs qui ne tiennent pas (une ligne par cran).
        var room = ImGui.GetWindowPos().Y + ImGui.GetWindowSize().Y - ImGui.GetCursorScreenPos().Y;
        var visible = Math.Max(1, (int)((room + gap) / (height + gap)));
        if (ImGui.IsWindowHovered(ImGuiHoveredFlags.ChildWindows) && ImGui.GetIO().MouseWheel != 0)
            scrollRow -= Math.Sign(ImGui.GetIO().MouseWheel);
        scrollRow = Math.Clamp(scrollRow, 0, Math.Max(0, rows.Count - visible));

        for (var i = scrollRow; i < rows.Count; i++)
        {
            var c = rows[i];
            var at = ImGui.GetCursorScreenPos();
            var width = ImGui.GetContentRegionAvail().X;
            if (at.Y + height > ImGui.GetWindowPos().Y + ImGui.GetWindowSize().Y) break;

            var color = JobColors.TryGetValue(c.Job, out var jc) ? jc : new Vector4(0.6f, 0.6f, 0.6f, 1);
            var value = Value(c);
            var alpha = Math.Clamp(Config.MeterBarOpacity, 10, 100) / 100f;
            draw.AddRectFilled(at, at + new Vector2(width, height), ImGui.GetColorU32(Config.MeterRowBg));
            var fillEnd = at + new Vector2(MathF.Round(width * (top > 0 ? value / top : 0)), height);
            // Ton personnage un peu plus vif que les autres.
            var fill = ImGui.GetColorU32(color with { W = c.Name == me ? MathF.Min(1, alpha + 0.25f) : alpha });
            var texture = Config.MeterTexture.Length > 0 ? BarsOverlay.BarTexture(Config.MeterTexture) : null;
            if (texture != null) draw.AddImage(texture.Handle, at, fillEnd, Vector2.Zero, new Vector2(top > 0 ? value / top : 0, 1), fill);
            else draw.AddRectFilled(at, fillEnd, fill);
            // Contour à l'intérieur de la ligne, sur des pixels entiers (comme les barres de JolieAuras).
            if (Config.MeterBorder)
            {
                var edge = Math.Clamp(Config.MeterBorderWidth, 1, 4) * MathF.Max(1, MathF.Round(scale));
                draw.AddRect(at + new Vector2(edge / 2 - 0.5f), at + new Vector2(width, height) - new Vector2(edge / 2 - 0.5f), ImGui.GetColorU32(Config.MeterBorderColor), 0, ImDrawFlags.None, edge);
            }

            var shieldShown = c.DamageShield >= 0 ? Short(c.DamageShield) : "-"; // donné par IINACT
            var pct = mode switch { 1 => healTotal > 0 ? EffectiveHps(c) / healTotal * 100 : 0, 2 => takenTotal > 0 ? c.DamageTaken / takenTotal * 100 : 0, _ => c.DamagePct };
            var left = Config.MeterShowRank ? $"{i + 1}. {c.Name}" : c.Name;
            // Dégâts totaux, DPS et part en % (soins : total, HPS et part ; subis : total et part).
            var right = mode switch
            {
                1 => $"{pct:0}%   |   {Short(EffectiveHps(c))}   |   {c.OverHealPct:0}%",
                2 => $"{Short(c.DamageTaken)}   {pct:0}%",
                _ => $"{Short(c.Damage)}   {Short(c.Dps)}   {pct:0}%",
            };
            using (Config.MeterFont.Length > 0 ? gameFonts.Push(Config.MeterFont, GameFontFamily.Axis, Math.Clamp(Config.MeterFontSize, 10, 40) * scale, Config.ExpresswayPath) : null)
            {
                var textY = at.Y + (height - ImGui.GetTextLineHeight()) / 2;
                draw.PushClipRect(at, at + new Vector2(width, height), true);
                // Icône du job devant le nom (si demandée).
                var nameX = at.X + 4 * scale;
                var jobIcon = Config.MeterJobIcons ? JobIcon(c.Job) : 0;
                if (jobIcon != 0)
                {
                    var side = height - 2 * scale;
                    var iconAt = new Vector2(at.X + 2 * scale, at.Y + scale);
                    draw.AddImage(Plugin.Textures.GetFromGameIcon(new GameIconLookup(jobIcon)).GetWrapOrEmpty().Handle, iconAt, iconAt + new Vector2(side));
                    nameX = iconAt.X + side + 3 * scale;
                }

                if (Config.MeterShowBarText) Write(draw, new Vector2(nameX, textY), left);
                if (Config.MeterShowBarText)
                {
                    // Colonnes séparées par un trait dessiné, plus court que la ligne (jamais jusqu'aux bords).
                    var columns = mode switch
                    {
                        1 => new[] { $"{pct:0}%", Short(EffectiveHps(c)), $"{c.OverHealPct:0}%" },
                        2 => new[] { Short(c.DamageTaken), $"{pct:0}%" },
                        _ => new[] { Short(c.Damage), Short(c.Dps), $"{pct:0}%" },
                    };
                    var sepGap = 8 * scale;
                    var sepWidth = MathF.Max(1, MathF.Round(scale));
                    var total = columns.Sum(t => ImGui.CalcTextSize(t).X) + (columns.Length - 1) * (2 * sepGap + sepWidth);
                    var x = at.X + width - 4 * scale - total;
                    var middle = at.Y + height / 2;
                    var half = height * 0.28f;
                    for (var k = 0; k < columns.Length; k++)
                    {
                        Write(draw, new Vector2(x, textY), columns[k]);
                        x += ImGui.CalcTextSize(columns[k]).X;
                        if (k == columns.Length - 1) break;
                        var lineX = MathF.Round(x + sepGap);
                        draw.AddLine(new Vector2(lineX, middle - half), new Vector2(lineX, middle + half), ImGui.GetColorU32(new Vector4(0, 0, 0, 0.9f)), sepWidth);
                        x += 2 * sepGap + sepWidth;
                    }
                }
                draw.PopClipRect();
            }

            if (ImGui.InvisibleButton($"##meterrow{i}", new Vector2(width, height))) detailPlayer = detailPlayer == c.Name ? null : c.Name;
            if (ImGui.IsItemHovered())
            {
                ImGui.BeginTooltip();
                ImGui.TextColored(color, $"{c.Name}  ({c.Job})");
                ImGui.Text($"Dégâts : {Short(c.Damage)}  ({c.DamagePct:0}%)   DPS : {Short(c.Dps)}");
                ImGui.Text($"Critiques : {c.CritPct:0.0}%   Coups directs : {c.DirectPct:0.0}%   Crit. directs : {c.CritDirectPct:0.0}%");
                ImGui.Text($"Soins : {Short(c.Healed)}  ({c.HealedPct:0}%)   HPS effectif : {Short(EffectiveHps(c))}   HPS d'IINACT : {Short(c.Hps)}   Surplus : {c.OverHealPct:0}%");
                ImGui.Text($"Boucliers : {shieldShown}  (estimation d'IINACT, à part : ne compte pas dans le classement)");
                ImGui.Text($"Dégâts subis : {Short(c.DamageTaken)}   Morts : {c.Deaths}");
                if (c.MaxHit.Length > 0) ImGui.Text($"Plus gros coup : {c.MaxHit}");
                ImGui.TextColored(Ui.Muted, "Clic : détail par compétence");
                ImGui.EndTooltip();
            }

            ImGui.SetCursorScreenPos(at + new Vector2(0, height + gap));
        }
    }

    // ---- Fenêtre de détail par compétence (clic sur un joueur). ----

    private string? detailPlayer;

    // Première ligne affichée (molette).
    private int scrollRow;

    private void DrawDetail(MeterEncounter encounter)
    {
        var combatant = encounter.Combatants.FirstOrDefault(c => c.Name == detailPlayer);
        var detailMode = Math.Clamp(Config.MeterMode, 0, 2);
        var skills = encounter == Preview ? PreviewSkills : client.SkillsOf(detailPlayer!, encounter, detailMode);
        var scale = ImGuiHelpers.GlobalScale;

        Ui.PushStyle();
        ImGui.PushStyleColor(ImGuiCol.WindowBg, new Vector4(0.065f, 0.065f, 0.085f, Math.Max(0.85f, Config.MeterOpacity / 100f)));
        ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, new Vector2(10, 8) * scale);
        ImGui.PushStyleVar(ImGuiStyleVar.ItemSpacing, new Vector2(8, 4) * scale);
        ImGuiHelpers.ForceNextWindowMainViewport();
        ImGui.SetNextWindowSize(new Vector2(420, 320) * scale, ImGuiCond.FirstUseEver);
        var open = true;
        if (ImGui.Begin($"Détail : {detailPlayer}###jolieaurasmeterdetail", ref open, ImGuiWindowFlags.NoCollapse | ImGuiWindowFlags.NoFocusOnAppearing))
        {
            var color = combatant != null && JobColors.TryGetValue(combatant.Job, out var jc) ? jc : Ui.Gold;
            ImGui.TextColored(color, detailPlayer!.ToUpperInvariant());
            if (combatant != null)
            {
                ImGui.SameLine();
                var summary = detailMode switch
                {
                    1 => $"{Short(EffectiveHps(combatant))} HPS effectif   {Short(combatant.Healed)} soins   boucliers {(combatant.DamageShield >= 0 ? Short(combatant.DamageShield) : "-")} (à part)",
                    2 => $"{Short(combatant.DamageTaken)} dégâts subis",
                    _ => $"{Short(combatant.Damage)} dégâts   {Short(combatant.Dps)} DPS",
                };
                ImGui.TextColored(Ui.Muted, $"{summary}   {encounter.Title}  {encounter.Duration}");
            }

            ImGui.Separator();

            var total = detailMode switch { 1 => combatant?.Healed, 2 => combatant?.DamageTaken, _ => combatant?.Damage } ?? skills.Sum(s => s.Damage);
            var seconds = Math.Max(1, encounter.Seconds);
            if (skills.Count == 0)
                ImGui.TextDisabled(detailMode switch { 1 => "Aucun soin lu pour ce joueur (le détail est lu à partir du premier soin après le chargement de JolieAuras).", 2 => "Aucun dégât subi lu pour ce joueur.", _ => "Aucune compétence lue pour ce joueur (le détail est lu à partir du premier coup après le chargement de JolieAuras)." });

            // Une barre par compétence, longueur = sa part des dégâts du joueur, couleur du job, texture et contour du module.
            var headers = detailMode switch { 1 => new[] { "%", "HPS" }, 2 => new[] { "Subis", "%", "par s" }, _ => new[] { "Dégâts", "%", "DPS" } };
            var fullWidth = ImGui.GetContentRegionAvail().X - ImGui.GetStyle().ScrollbarSize;
            // Soins : part en % puis HPS (mêmes colonnes que la liste des joueurs, sans le total) ; sinon total, part et débit.
            string[] CellsOf(SkillRow s) => detailMode == 1
                ? new[] { total > 0 ? $"{s.Damage / total * 100:0}%" : "-", Short(s.Damage / seconds) }
                : new[] { Short(s.Damage), total > 0 ? $"{s.Damage / total * 100:0.0}%" : "-", Short(s.Damage / seconds) };
            var widths = new float[headers.Length];
            // Fin (droite) de la colonne de chiffres k : les colonnes prennent la largeur de leur contenu, le nom prend le reste.
            float ColumnEnd(int k)
            {
                var x = fullWidth;
                for (var j = headers.Length - 1; j > k; j--) x -= widths[j];
                return x - 4 * scale;
            }

            using (Config.MeterFont.Length > 0 ? gameFonts.Push(Config.MeterFont, GameFontFamily.Axis, Math.Clamp(Config.MeterFontSize, 10, 40) * scale, Config.ExpresswayPath) : null)
            {
                var allCells = skills.Select(CellsOf).ToList();
                for (var k = 0; k < headers.Length; k++)
                    widths[k] = MathF.Max(ImGui.CalcTextSize(headers[k]).X, allCells.Count > 0 ? allCells.Max(c => ImGui.CalcTextSize(c[k]).X) : 0) + 18 * scale;
                // En-têtes des colonnes.
                var head = ImGui.GetCursorScreenPos();
                var headDraw = ImGui.GetWindowDrawList();
                headDraw.AddText(head + new Vector2(4 * scale, 0), ImGui.GetColorU32(Ui.Muted), "Compétence");
                for (var k = 0; k < headers.Length; k++)
                    headDraw.AddText(head + new Vector2(ColumnEnd(k) - ImGui.CalcTextSize(headers[k]).X, 0), ImGui.GetColorU32(Ui.Muted), headers[k]);
                // Soins : un trait entre les colonnes, plus court que la ligne.
                for (var k = 0; k < headers.Length - 1; k++)
                    {
                        var sepX = MathF.Round(head.X + ColumnEnd(k) + 9 * scale);
                        var sepMid = head.Y + ImGui.GetTextLineHeight() / 2;
                        headDraw.AddLine(new Vector2(sepX, sepMid - ImGui.GetTextLineHeight() * 0.3f), new Vector2(sepX, sepMid + ImGui.GetTextLineHeight() * 0.3f), ImGui.GetColorU32(new Vector4(0, 0, 0, 0.9f)), MathF.Max(1, MathF.Round(scale)));
                    }
                ImGui.Dummy(new Vector2(fullWidth, ImGui.GetTextLineHeight() + 2 * scale));

                if (ImGui.BeginChild("##skillrows", Vector2.Zero, false))
                {
                    var draw = ImGui.GetWindowDrawList();
                    var height = Math.Max(Config.MeterRowHeight, 8) * scale;
                    var gap = Math.Max(0, Config.MeterRowGap) * scale;

                    void Row(uint icon, string name, string[] cells, float share, Vector4 barColor, Vector4? textColor = null)
                    {
                        var at = ImGui.GetCursorScreenPos();
                        DrawBar(draw, at, fullWidth, height, share, barColor, Config.MeterBarOpacity / 100f);
                        draw.PushClipRect(at, at + new Vector2(fullWidth, height), true);
                        var textY = at.Y + (height - ImGui.GetTextLineHeight()) / 2;
                        var nameX = at.X + 4 * scale;
                        if (icon != 0)
                        {
                            var side = height - 2 * scale;
                            var iconAt = new Vector2(at.X + 2 * scale, at.Y + scale);
                            draw.AddImage(Plugin.Textures.GetFromGameIcon(new GameIconLookup(icon)).GetWrapOrEmpty().Handle, iconAt, iconAt + new Vector2(side));
                            nameX = iconAt.X + side + 3 * scale;
                        }

                        var color = textColor ?? Config.MeterTextColor;
                        Outlined(draw, new Vector2(nameX, textY), name, color, Config.MeterTextOutline, Config.MeterTextOutlineWidth, Config.MeterTextOutlineColor);
                        for (var k = 0; k < cells.Length; k++)
                            Outlined(draw, new Vector2(at.X + ColumnEnd(k) - ImGui.CalcTextSize(cells[k]).X, textY), cells[k], color, Config.MeterTextOutline, Config.MeterTextOutlineWidth, Config.MeterTextOutlineColor);
                        for (var k = 0; k < cells.Length - 1; k++)
                            {
                                var sepX = MathF.Round(at.X + ColumnEnd(k) + 9 * scale);
                                draw.AddLine(new Vector2(sepX, at.Y + height * 0.22f), new Vector2(sepX, at.Y + height * 0.78f), ImGui.GetColorU32(new Vector4(0, 0, 0, 0.9f)), MathF.Max(1, MathF.Round(scale)));
                            }
                        draw.PopClipRect();
                        ImGui.Dummy(new Vector2(fullWidth, height));
                        if (gap > 0) ImGui.Dummy(new Vector2(fullWidth, gap - ImGui.GetStyle().ItemSpacing.Y));
                    }

                    ImGui.PushStyleVar(ImGuiStyleVar.ItemSpacing, Vector2.Zero);
                    foreach (var s in skills.OrderByDescending(s => s.Damage))
                    {
                        var icon = s.ActionId != 0 && Plugin.DataManager.GetExcelSheet<Lumina.Excel.Sheets.Action>().TryGetRow(s.ActionId, out var action) ? (uint)action.Icon : 0;
                        var skillColor = color;
                        if (detailMode == 0 && Config.MeterElementColors && s.ActionId != 0 && Plugin.DataManager.GetExcelSheet<Lumina.Excel.Sheets.Action>().TryGetRow(s.ActionId, out var elementRow)
                            && ElementColors.TryGetValue(elementRow.Aspect, out var elementColor)) skillColor = elementColor;
                        // « Holy » : même élément que les neutres dans les données du jeu, repérés par leur nom anglais.
                        if (detailMode == 0 && Config.MeterElementColors && s.ActionId != 0 && Plugin.DataManager.GetExcelSheet<Lumina.Excel.Sheets.Action>(Dalamud.Game.ClientLanguage.English).TryGetRow(s.ActionId, out var englishRow)
                            && englishRow.Name.ExtractText().StartsWith("Holy", StringComparison.OrdinalIgnoreCase)) skillColor = new Vector4(1, 1, 1, 1);
                        Row(icon, s.Name, CellsOf(s), total > 0 ? (float)(s.Damage / total) : 0, skillColor);
                    }


                    // Estimations de bouclier : la valeur d'IINACT, à part des soins (il ne la détaille pas par compétence).
                    if (detailMode == 1 && combatant != null)
                    {
                        ImGui.Dummy(new Vector2(0, 4 * scale));
                        ImGui.TextColored(Ui.Muted, $"Estimations de bouclier : {(combatant.DamageShield >= 0 ? Short(combatant.DamageShield) : "-")}");
                    }

                    ImGui.PopStyleVar();
                }

                ImGui.EndChild();
            }
        }

        ImGui.End();
        ImGui.PopStyleVar(2);
        ImGui.PopStyleColor();
        Ui.PopStyle();
        if (!open) detailPlayer = null;
    }

    private static void Cell(string text, Vector4? color = null)
    {
        ImGui.TableNextColumn();
        // Chiffres alignés à droite de leur colonne.
        var x = ImGui.GetCursorPosX() + ImGui.GetColumnWidth() - ImGui.CalcTextSize(text).X - ImGui.GetStyle().CellPadding.X;
        if (x > ImGui.GetCursorPosX()) ImGui.SetCursorPosX(x);
        if (color is { } c) ImGui.TextColored(c, text);
        else ImGui.TextUnformatted(text);
    }

    private static readonly List<SkillRow> PreviewSkills = new()
    {
        new(3623, "Lame d'ombre", 520_000, 18, 5, 6, 48_210, false),
        new(7392, "Sang sanglant", 310_000, 12, 3, 4, 31_400, false),
        new(3617, "Tranchage", 240_000, 30, 7, 9, 9_800, false),
        new(3639, "Terre salée (DoT)", 180_000, 20, 0, 0, 9_000, true),
        new(7, "Attaque", 150_000, 60, 14, 18, 4_100, false),
    };

    // Icône de job du jeu (62100 + numéro du job), d'après l'abréviation anglaise donnée par IINACT.
    private static Dictionary<string, uint>? jobIds;

    private static uint JobIcon(string abbreviation)
    {
        if (jobIds == null)
        {
            jobIds = new Dictionary<string, uint>();
            foreach (var row in Plugin.DataManager.GetExcelSheet<Lumina.Excel.Sheets.ClassJob>(Dalamud.Game.ClientLanguage.English))
            {
                var abbr = row.Abbreviation.ExtractText().ToUpperInvariant();
                if (abbr.Length > 0 && row.RowId > 0) jobIds.TryAdd(abbr, row.RowId);
            }
        }

        return jobIds.TryGetValue(abbreviation, out var id) ? 62100 + id : 0;
    }

    // Barre d'une ligne (module et détail) : fond, remplissage texturé ou plein à la couleur donnée, contour intérieur.
    private void DrawBar(ImDrawListPtr draw, Vector2 at, float width, float height, float share, Vector4 color, float alpha)
    {
        share = Math.Clamp(share, 0, 1);
        alpha = Math.Clamp(alpha, 0.1f, 1);
        draw.AddRectFilled(at, at + new Vector2(width, height), ImGui.GetColorU32(Config.MeterRowBg));
        var fillEnd = at + new Vector2(MathF.Round(width * share), height);
        var fill = ImGui.GetColorU32(color with { W = alpha });
        var texture = Config.MeterTexture.Length > 0 ? BarsOverlay.BarTexture(Config.MeterTexture) : null;
        if (texture != null) draw.AddImage(texture.Handle, at, fillEnd, Vector2.Zero, new Vector2(share, 1), fill);
        else draw.AddRectFilled(at, fillEnd, fill);
        if (Config.MeterBorder)
        {
            var edge = Math.Clamp(Config.MeterBorderWidth, 1, 4) * MathF.Max(1, MathF.Round(ImGuiHelpers.GlobalScale));
            draw.AddRect(at + new Vector2(edge / 2 - 0.5f), at + new Vector2(width, height) - new Vector2(edge / 2 - 0.5f), ImGui.GetColorU32(Config.MeterBorderColor), 0, ImDrawFlags.None, edge);
        }
    }

    // Texte des lignes : couleur et contour choisis.
    private void Write(ImDrawListPtr draw, Vector2 at, string text) =>
        Outlined(draw, at, text, Config.MeterTextColor, Config.MeterTextOutline, Config.MeterTextOutlineWidth, Config.MeterTextOutlineColor);

    // Texte avec contour : le contour est repeint autour, à l'épaisseur voulue (1 à 4 pixels).
    private static void Outlined(ImDrawListPtr draw, Vector2 at, string text, Vector4 color, bool outline, int width, Vector4 outlineColor)
    {
        if (outline)
        {
            var w = Math.Clamp(width, 1, 4) * MathF.Max(1, MathF.Round(ImGuiHelpers.GlobalScale));
            var edge = ImGui.GetColorU32(outlineColor);
            for (var dx = -w; dx <= w; dx++)
            for (var dy = -w; dy <= w; dy++)
                if (dx != 0 || dy != 0) draw.AddText(at + new Vector2(dx, dy), edge, text);
        }

        draw.AddText(at, ImGui.GetColorU32(color), text);
    }

    // Même chose à la place du curseur ImGui (titre, temps), qui avance ensuite comme un texte normal.
    private static void OutlinedHere(string text, Vector4 color, bool outline, int width, Vector4 outlineColor)
    {
        Outlined(ImGui.GetWindowDrawList(), ImGui.GetCursorScreenPos(), text, color, outline, width, outlineColor);
        ImGui.Dummy(ImGui.CalcTextSize(text));
    }


    // Aperçu : un faux combat de huit joueurs, pour régler l'apparence sans combattre.
    private static readonly MeterEncounter Preview = new("Aperçu", "02:34", 154, 48210, 7_424_000, 9100, 1_400_000, 820_000, 1, true, new List<MeterCombatant>
    {
        new("Jolie Coeur", "DRK", 1_520_000, 9870, 20.5f, 24.1f, 31.0f, 8.2f, 90_000, 584, 6, 12, 410_000, 0, "Lame d'ombre-48210"),
        new("Ninja Tonnerre", "NIN", 1_480_000, 9610, 19.9f, 26.3f, 33.5f, 9.1f, 0, 0, 0, 0, 52_000, 0, ""),
        new("Sam Ourai", "SAM", 1_310_000, 8506, 17.6f, 25.0f, 30.2f, 7.6f, 0, 0, 0, 0, 61_000, 1, ""),
        new("Barde Mélodie", "BRD", 990_000, 6428, 13.3f, 22.4f, 40.1f, 9.9f, 30_000, 195, 2, 40, 38_000, 0, ""),
        new("Pinceau Rose", "PCT", 1_050_000, 6818, 14.1f, 23.0f, 29.8f, 7.1f, 0, 0, 0, 0, 44_000, 0, ""),
        new("Pal Adin", "PLD", 520_000, 3376, 7.0f, 18.2f, 22.0f, 4.0f, 120_000, 779, 9, 20, 220_000, 0, ""),
        new("Blanche Fleur", "WHM", 330_000, 2142, 4.4f, 19.0f, 21.5f, 4.2f, 640_000, 4155, 46, 35, 30_000, 0, ""),
        new("Astro Étoile", "AST", 224_000, 1454, 3.0f, 18.6f, 20.9f, 3.9f, 520_000, 3376, 37, 28, 28_000, 0, ""),
    });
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
        gameFonts.Dispose();
        foreach (var handle in fontHandles.Values) handle.Dispose();
    }
}
