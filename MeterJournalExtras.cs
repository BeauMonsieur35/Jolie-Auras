using System.Globalization;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Textures;

namespace JolieAuras;

// Journal détaillé : onglets « Morts » et « DoT et buffs ».
public sealed partial class MeterWindow
{
    private const int DeathMode = 3, EffectMode = 4;
    private LogDeath? journalDeath;

    private static readonly Vector4 HitColor = new(1f, 0.45f, 0.40f, 1);

    private static string Clock(double seconds) => $"{(int)seconds / 60:00}:{(int)seconds % 60:00}";

    // Liste des morts à gauche ; à droite, les coups et soins reçus dans les 10 secondes d'avant.
    private void DrawDeaths(IReadOnlyList<LogDeath> deaths, IReadOnlyList<LogPlayer> players, bool several, float scale)
    {
        if (deaths.Count == 0) { ImGui.TextDisabled("Aucune mort dans ce combat."); return; }
        if (journalDeath == null || !deaths.Contains(journalDeath)) journalDeath = deaths[0];

        // Sur plusieurs combats, le temps depuis le début du combat ne suffit pas : on affiche l'heure.
        string When(LogDeath d) => several ? d.Clock.ToString("HH:mm:ss", CultureInfo.InvariantCulture) : Clock(d.At);
        var needed = deaths.Max(d => ImGui.CalcTextSize(d.Name).X + ImGui.CalcTextSize(When(d)).X) + 24 * scale + ImGui.GetStyle().WindowPadding.X * 2 + ImGui.GetStyle().ScrollbarSize;
        if (ImGui.BeginChild("##journaldeaths", new Vector2(Math.Clamp(needed, 200 * scale, Math.Max(200 * scale, ImGui.GetContentRegionAvail().X * 0.45f)), 0), true))
        {
            var draw = ImGui.GetWindowDrawList();
            var width = ImGui.GetContentRegionAvail().X;
            var height = MathF.Max(Math.Max(Config.MeterRowHeight, 8) * scale, ImGui.GetTextLineHeight() + 6 * scale);
            ImGui.PushStyleVar(ImGuiStyleVar.ItemSpacing, new Vector2(0, 2 * scale));
            for (var i = 0; i < deaths.Count; i++)
            {
                var d = deaths[i];
                var at = ImGui.GetCursorScreenPos();
                var color = players.FirstOrDefault(p => p.Name == d.Name) is { } player ? JobColorOf(player) : Ui.Gold;
                DrawBar(draw, at, width, height, 1, color, Config.MeterBarOpacity / 100f);
                var textY = at.Y + (height - ImGui.GetTextLineHeight()) / 2;
                var time = When(d);
                draw.PushClipRect(at, at + new Vector2(Math.Max(0, width - ImGui.CalcTextSize(time).X - 10 * scale), height), true);
                Outlined(draw, new Vector2(at.X + 4 * scale, textY), d.Name, Config.MeterTextColor, Config.MeterTextOutline, Config.MeterTextOutlineWidth, Config.MeterTextOutlineColor);
                draw.PopClipRect();
                Outlined(draw, new Vector2(at.X + width - ImGui.CalcTextSize(time).X - 4 * scale, textY), time, Config.MeterTextColor, Config.MeterTextOutline, Config.MeterTextOutlineWidth, Config.MeterTextOutlineColor);
                if (d == journalDeath) draw.AddRect(at, at + new Vector2(width, height), ImGui.GetColorU32(Ui.Gold), 0, ImDrawFlags.None, MathF.Max(1, MathF.Round(scale)));
                if (ImGui.InvisibleButton("##jd" + i, new Vector2(width, height))) journalDeath = d;
            }

            ImGui.PopStyleVar();
        }

        ImGui.EndChild();
        ImGui.SameLine();
        if (ImGui.BeginChild("##journaldeath", Vector2.Zero, false)) DrawDeath(journalDeath, scale);
        ImGui.EndChild();
    }

    private void DrawDeath(LogDeath death, float scale)
    {
        ImGui.TextColored(Ui.Gold, death.Name.ToUpperInvariant());
        ImGui.SameLine();
        ImGui.TextColored(Ui.Muted, $"{death.Fight}   à {Clock(death.At)}");
        var last = death.Events.LastOrDefault(e => !e.Heal && e.Amount > 0);
        ImGui.TextUnformatted(last == null ? "Aucun coup reçu juste avant : chute ou mort instantanée."
            : $"Dernier coup : {last.Name}{(last.Source.Length > 0 ? $" de {last.Source}" : "")}, {Short((float)last.Amount)} pour {Short((float)last.Hp)} PV restants");
        ImGui.Spacing();
        if (death.Events.Count == 0) return;

        if (!ImGui.BeginTable("##deathevents", 5, ImGuiTableFlags.RowBg | ImGuiTableFlags.SizingFixedFit | ImGuiTableFlags.ScrollY)) return;
        ImGui.TableSetupScrollFreeze(0, 1);
        ImGui.TableSetupColumn("Temps");
        ImGui.TableSetupColumn("Action", ImGuiTableColumnFlags.WidthStretch);
        ImGui.TableSetupColumn("De", ImGuiTableColumnFlags.WidthStretch);
        ImGui.TableSetupColumn("Montant");
        ImGui.TableSetupColumn("PV avant");
        ImGui.TableNextRow();
        foreach (var title in new[] { "Temps", "Action", "De", "Montant", "PV avant" })
        {
            ImGui.TableNextColumn();
            ImGui.TextColored(Ui.Muted, title);
        }

        foreach (var e in death.Events)
        {
            ImGui.TableNextRow();
            ImGui.TableNextColumn();
            ImGui.TextUnformatted($"-{e.Before.ToString("0.0", CultureInfo.InvariantCulture)} s");
            ImGui.TableNextColumn();
            uint icon = 0;
            if (e.Id != 0 && e.Status) icon = Plugin.DataManager.GetExcelSheet<Lumina.Excel.Sheets.Status>().TryGetRow(e.Id, out var status) ? status.Icon : 0;
            else if (e.Id != 0) icon = Plugin.DataManager.GetExcelSheet<Lumina.Excel.Sheets.Action>().TryGetRow(e.Id, out var action) ? action.Icon : (uint)0;
            if (icon != 0)
            {
                ImGui.Image(Plugin.Textures.GetFromGameIcon(new GameIconLookup(icon)).GetWrapOrEmpty().Handle, new Vector2(ImGui.GetTextLineHeight()));
                ImGui.SameLine(0, 4 * scale);
            }

            ImGui.TextUnformatted(e.Name);
            ImGui.TableNextColumn();
            ImGui.TextColored(Ui.Muted, e.Source);
            ImGui.TableNextColumn();
            ImGui.TextColored(e.Heal ? HealColor : HitColor, (e.Heal ? "+" : "-") + Short((float)e.Amount));
            ImGui.TableNextColumn();
            ImGui.TextUnformatted(e.MaxHp > 0 ? $"{Short((float)e.Hp)}  ({e.Hp / e.MaxHp * 100:0}%)" : "-");
        }

        ImGui.EndTable();
    }

    // Effets posés par un joueur : part du combat pendant laquelle ils étaient actifs.
    private void DrawEffects(LogPlayer player, double seconds, float scale)
    {
        if (!ImGui.BeginChild("##journaleffects", Vector2.Zero, false)) { ImGui.EndChild(); return; }
        seconds = Math.Max(1, seconds);
        ImGui.TextColored(JobColorOf(player), player.Name.ToUpperInvariant());
        var effects = player.Effects.Values.Where(e => e.Active > 0.5).OrderByDescending(e => e.Active).ThenBy(e => e.Name, StringComparer.CurrentCulture).ToList();
        if (effects.Count == 0) ImGui.TextDisabled("Aucun effet posé pendant ce combat.");
        Section("Sur les ennemis (DoT et débuffs)", effects.Where(e => e.Enemy).ToList(), new Vector4(0.85f, 0.45f, 0.35f, 1));
        Section("Sur soi et le groupe (buffs)", effects.Where(e => !e.Enemy).ToList(), HotColor);
        ImGui.EndChild();

        void Section(string title, List<LogEffect> list, Vector4 color)
        {
            if (list.Count == 0) return;
            ImGui.Dummy(new Vector2(0, 2 * scale));
            var draw = ImGui.GetWindowDrawList();
            var width = ImGui.GetContentRegionAvail().X - ImGui.GetStyle().ScrollbarSize;
            var height = MathF.Max(Math.Max(Config.MeterRowHeight, 8) * scale, ImGui.GetTextLineHeight() + 6 * scale);
            var headers = new[] { "Actif %", "Temps", "Poses" };
            var column = headers.Max(h => ImGui.CalcTextSize(h).X) + 22 * scale;
            float End(int k) => width - (headers.Length - 1 - k) * column - 4 * scale;

            var head = ImGui.GetCursorScreenPos();
            draw.AddText(head, ImGui.GetColorU32(Ui.Gold), title);
            for (var k = 0; k < headers.Length; k++)
                draw.AddText(head + new Vector2(End(k) - ImGui.CalcTextSize(headers[k]).X, 0), ImGui.GetColorU32(Ui.Muted), headers[k]);
            ImGui.Dummy(new Vector2(width, ImGui.GetTextLineHeight() + 2 * scale));

            ImGui.PushStyleVar(ImGuiStyleVar.ItemSpacing, new Vector2(0, 1 * scale));
            foreach (var e in list)
            {
                var active = Math.Min(e.Active, seconds);
                var at = ImGui.GetCursorScreenPos();
                DrawBar(draw, at, width, height, (float)(active / seconds), color, Config.MeterBarOpacity / 100f);
                var textY = at.Y + (height - ImGui.GetTextLineHeight()) / 2;
                var nameX = at.X + 4 * scale;
                if (Plugin.DataManager.GetExcelSheet<Lumina.Excel.Sheets.Status>().TryGetRow(e.Id, out var row) && row.Icon != 0)
                {
                    // Les icônes d'effet du jeu sont plus hautes que larges.
                    var side = height - 2 * scale;
                    draw.AddImage(Plugin.Textures.GetFromGameIcon(new GameIconLookup(row.Icon)).GetWrapOrEmpty().Handle, at + new Vector2(2 * scale, scale), at + new Vector2(2 * scale + side * 0.75f, scale + side));
                    nameX = at.X + side * 0.75f + 6 * scale;
                }

                draw.PushClipRect(at, at + new Vector2(Math.Max(0, End(0) - column + 10 * scale), height), true);
                Outlined(draw, new Vector2(nameX, textY), e.Name, Config.MeterTextColor, Config.MeterTextOutline, Config.MeterTextOutlineWidth, Config.MeterTextOutlineColor);
                draw.PopClipRect();
                var cells = new[] { Pct(active / seconds * 100), Clock(active), e.Applied > 0 ? e.Applied.ToString(CultureInfo.InvariantCulture) : "-" };
                for (var k = 0; k < cells.Length; k++)
                    Outlined(draw, new Vector2(at.X + End(k) - ImGui.CalcTextSize(cells[k]).X, textY), cells[k], Config.MeterTextColor, Config.MeterTextOutline, Config.MeterTextOutlineWidth, Config.MeterTextOutlineColor);
                ImGui.Dummy(new Vector2(width, height));
            }

            ImGui.PopStyleVar();
        }
    }

    // Info-bulle d'un joueur : un titre, puis des blocs « nom à gauche, valeur à droite ».
    private void PlayerTooltip(MeterCombatant c, Vector4 color, float healShare)
    {
        var scale = Dalamud.Interface.Utility.ImGuiHelpers.GlobalScale;
        var blocks = new List<(string Title, List<(string Label, string Value)> Lines)>();
        if (c.Damage > 0)
        {
            var lines = new List<(string, string)>
            {
                ("Total", $"{Short(c.Damage)}  ({c.DamagePct:0}%)"), ("DPS", Short(c.Dps)),
                ("Critiques", $"{c.CritPct:0.0}%"), ("Coups directs", $"{c.DirectPct:0.0}%"), ("Critiques directs", $"{c.CritDirectPct:0.0}%"),
            };
            // IINACT écrit « Nom-1234 » : le nom et le montant sont séparés.
            var cut = c.MaxHit.LastIndexOf('-');
            if (cut > 0 && float.TryParse(c.MaxHit[(cut + 1)..], NumberStyles.Float, CultureInfo.InvariantCulture, out var max)) lines.Add(("Plus gros coup", $"{Short(max)}  {c.MaxHit[..cut]}"));
            else if (c.MaxHit.Length > 0) lines.Add(("Plus gros coup", c.MaxHit));
            blocks.Add(("Dégâts", lines));
        }

        if (c.Healed > 0)
        {
            var lines = new List<(string, string)> { ("Total effectif", $"{Short(EffectiveHeal(c))}  ({healShare:0}%)"), ("Total brut", Short(c.Healed)), ("HPS effectif", Short(EffectiveHps(c))), ("Overheal", $"{c.OverHealPct:0}%") };
            if (c.DamageShield > 0) lines.Add(("Boucliers", Short(c.DamageShield)));
            blocks.Add(("Soins", lines));
        }

        blocks.Add(("Survie", new List<(string, string)> { ("Dégâts subis", Short(c.DamageTaken)), ("Morts", c.Deaths.ToString(CultureInfo.InvariantCulture)) }));

        var all = blocks.SelectMany(b => b.Lines).ToList();
        var labels = all.Max(l => ImGui.CalcTextSize(l.Label).X);
        var width = Math.Max(labels + 28 * scale + all.Max(l => ImGui.CalcTextSize(l.Value).X), ImGui.CalcTextSize($"{c.Name}   {c.Job}").X);

        ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, new Vector2(12, 10) * scale);
        ImGui.BeginTooltip();
        var left = ImGui.GetCursorPosX();
        ImGui.TextColored(color, c.Name);
        ImGui.SameLine(left + width - ImGui.CalcTextSize(c.Job).X);
        ImGui.TextColored(Ui.Muted, c.Job);
        foreach (var (title, lines) in blocks)
        {
            ImGui.Separator();
            ImGui.TextColored(Ui.Gold, title);
            foreach (var (label, value) in lines)
            {
                ImGui.TextColored(Ui.Muted, label);
                ImGui.SameLine(left + width - ImGui.CalcTextSize(value).X);
                ImGui.TextUnformatted(value);
            }
        }

        ImGui.EndTooltip();
        ImGui.PopStyleVar();
    }
}
