using System.Globalization;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.GameFonts;
using Dalamud.Interface.Textures;
using Dalamud.Interface.Utility;

namespace JolieAuras;

// Journal détaillé façon FFLogs : à gauche les joueurs du combat, à droite le détail de leurs compétences
// (total, part, lancers, moyennes, critiques, coups directs, débit). Tout vient des lignes du journal d'ACT.
public sealed partial class MeterWindow
{
    private static readonly string[] Modes = { "Dégâts", "Soins", "Dégâts subis", "Morts", "DoT et buffs" };
    private bool journalOpen, bringJournal;
    private int journalMode;
    private string? journalPlayer;
    private bool journalClearAsked; // premier clic sur « Tout effacer » : le deuxième confirme
    private int journalFight = -1; // -2 : dernière instance, -1 : dernier combat (en cours ou terminé), sinon rang dans l'historique
    private IReadOnlyDictionary<string, LogTotals>? journalTotals; // totaux d'ACT du combat affiché
    // Ce qui sert à classer : les soins par effectif (comme FFLogs), le reste par total.
    private static double Rank(LogSkill s, int mode) => mode == 1 ? s.Effective : s.Amount;
    private double JTotal(LogPlayer p) => ActBook.Calibrated(p, journalMode, journalTotals).Sum(s => Rank(s, journalMode));

    public void ToggleJournal()
    {
        bringJournal = journalOpen = !journalOpen;
        if (journalOpen)
        {
            journalMode = Math.Clamp(Config.MeterMode, 0, 1);
            // Sur « Total » : la même instance. Rien depuis le lancement du jeu : le plus récent des combats gardés.
            journalFight = shown == -2 ? -2 : !client.Book.HasData && client.Book.History.Count > 0 ? 0 : -1;
        }
    }

    // Clic sur une barre de la fenêtre principale : la page de ce joueur, dans le même mode (dégâts ou soins) et pour le même combat. Un deuxième clic referme.
    private void OpenJournal(string player, int mode, MeterEncounter encounter)
    {
        var fight = shown == -2 ? -2 : shown < 0 ? -1 : client.Book.FightAt(encounter.EndedAt);
        if (journalOpen && journalPlayer == player && journalMode == mode && journalFight == fight)
        {
            journalOpen = false;
            return;
        }

        bringJournal = journalOpen = true;
        journalPlayer = player;
        journalMode = mode;
        journalFight = fight;
    }

    // Soins : une couleur par type. Vert : soin direct ; bleu ciel : HoT ; orange clair : bouclier.
    private static readonly Vector4 HealColor = new(0.25f, 0.75f, 0.35f, 1), HotColor = new(0.40f, 0.78f, 1f, 1), ShieldColor = new(1f, 0.70f, 0.38f, 1);

    // Couleur d'une compétence : par type pour les soins, par élément pour les dégâts (option), sinon celle du job.
    private Vector4 SkillColor(LogSkill s, int mode, Vector4 job)
    {
        if (mode == 1) return s.Shield ? ShieldColor : s.Tick ? HotColor : HealColor;
        if (mode != 0 || !Config.MeterElementColors || s.Tick || s.Id == 0) return job;
        // « Holy » : même élément que les neutres dans les données du jeu, repérés par leur nom anglais.
        if (!Plugin.DataManager.GetExcelSheet<Lumina.Excel.Sheets.Action>(Dalamud.Game.ClientLanguage.English).TryGetRow(s.Id, out var action)) return job;
        if (action.Name.ExtractText().StartsWith("Holy", StringComparison.OrdinalIgnoreCase)) return new Vector4(1, 1, 1, 1);
        return ElementColors.TryGetValue(action.Aspect, out var color) ? color : job;
    }

    private static string FightLabel(DateTime start, string title, double seconds) => $"{(start.Date == DateTime.Today ? "" : start.ToString("dd/MM  ", CultureInfo.InvariantCulture))}{start:HH:mm}  {title}  {(int)seconds / 60:00}:{(int)seconds % 60:00}";

    private static string InstanceLabel(LogFight f) => $"Dernière instance : {f.Title}  {(int)f.Seconds / 60:00}:{(int)f.Seconds % 60:00}";

    private static string Overheal(double effective, double total) => total > 0 ? Pct(Math.Clamp(1 - effective / total, 0, 1) * 100) : "-";

    private static string Pct(double value) => value.ToString("0.0", CultureInfo.InvariantCulture) + "%";

    // Abréviation anglaise du job d'un joueur (les couleurs sont rangées ainsi) : celle d'IINACT si elle la donne, sinon celle lue dans le journal d'ACT.
    private string JobOf(LogPlayer player)
    {
        var known = client.Current?.Combatants.FirstOrDefault(c => c.Name == player.Name);
        if (known != null && known.Job.Length > 0) return known.Job.ToUpperInvariant();
        if (player.Job != 0 && Plugin.DataManager.GetExcelSheet<Lumina.Excel.Sheets.ClassJob>(Dalamud.Game.ClientLanguage.English).TryGetRow(player.Job, out var row))
            return row.Abbreviation.ExtractText().ToUpperInvariant();
        return "";
    }

    private Vector4 JobColorOf(LogPlayer player) => JobTints.Of(JobOf(player)) ?? Ui.Gold;

    private void DrawJournal()
    {
        if (!journalOpen) return;
        var book = client.Book;
        var scale = ImGuiHelpers.GlobalScale;

        Ui.PushStyle();
        ImGui.PushStyleColor(ImGuiCol.WindowBg, Ui.Back(Math.Max(0.85f, Config.MeterOpacity / 100f)));
        ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, new Vector2(10, 8) * scale);
        ImGui.PushStyleVar(ImGuiStyleVar.ItemSpacing, new Vector2(8, 4) * scale);
        ImGuiHelpers.ForceNextWindowMainViewport();
        ImGui.SetNextWindowSize(new Vector2(900, 480) * scale, ImGuiCond.FirstUseEver);
        if (bringJournal) { ImGui.SetNextWindowFocus(); bringJournal = false; } // ouvert d'un clic : Échap le referme aussitôt
        var open = true;
        bool visible;
        // La flèche d'étirage du coin ne se voit qu'en mode édition ; les bords s'étirent toujours.
        ImGui.PushStyleColor(ImGuiCol.ResizeGrip, ImGui.GetStyle().Colors[(int)ImGuiCol.ResizeGrip] with { W = Config.Locked ? 0 : 1 });
        using (PushMenu()) visible = ImGui.Begin("Journal détaillé###jolieaurasjournal", ref open, ImGuiWindowFlags.NoCollapse | ImGuiWindowFlags.NoFocusOnAppearing);
        ImGui.PopStyleColor();
        Escape.Watch("###jolieaurasjournal", () => journalOpen = false);
        if (visible)
        {
            Ui.Strip(plain: true); // le titre et les listes touchent le bord
            var menu = PushMenu();
            for (var i = 0; i < Modes.Length; i++)
            {
                if (i > 0) ImGui.SameLine();
                if (MenuButton(Modes[i], "journalmode" + i, i == journalMode) && i != journalMode) journalMode = i;
            }

            ImGui.SameLine();
            var instance = book.LastInstance();
            var past = journalFight == -2 ? instance : journalFight >= 0 && journalFight < book.History.Count ? book.History[journalFight] : null;
            if (past == null) journalFight = -1;
            var seconds = past?.Seconds ?? book.Seconds;
            journalTotals = past != null ? past.Totals : book.Totals;
            var duration = seconds > 0 ? $"{(int)seconds / 60:00}:{(int)seconds % 60:00}" : "";
            var fightLabel = past != null && journalFight == -2 ? InstanceLabel(past) : past != null ? FightLabel(past.Start, past.Title, past.Seconds) : book.HasData ? "Dernier combat : " + FightLabel(book.CurrentStart, book.CurrentTitle, seconds) : "Aucun combat";
            var comboWidth = Math.Clamp(ImGui.GetContentRegionAvail().X, 160 * scale, 420 * scale);
            var comboAt = ImGui.GetCursorScreenPos();
            var comboDraw = ImGui.GetWindowDrawList();
            var comboHeight = ImGui.GetFrameHeight();
            var comboPad = ImGui.GetStyle().FramePadding;
            ImGui.SetNextItemWidth(comboWidth);
            var listOpen = ImGui.BeginCombo("##journalfight", string.Empty);
            comboDraw.PushClipRect(comboAt, comboAt + new Vector2(comboWidth - comboHeight, comboHeight), true);
            MenuWord(comboDraw, comboAt + comboPad, fightLabel);
            comboDraw.PopClipRect();
            if (listOpen)
            {
                Ui.Torn();
                // Croix à droite de chaque combat : vrai quand on clique dessus. La liste reste ouverte.
                // Largeur tirée du texte le plus long, jamais de celle de la liste : sinon la liste s'agrandit à chaque image.
                var rowWidth = Math.Max(360 * scale, ImGui.CalcTextSize(fightLabel).X);
                if (book.HasData) rowWidth = Math.Max(rowWidth, ImGui.CalcTextSize("Dernier combat : " + FightLabel(book.CurrentStart, book.CurrentTitle, book.Seconds)).X);
                if (instance != null) rowWidth = Math.Max(rowWidth, ImGui.CalcTextSize(InstanceLabel(instance)).X);
                foreach (var h in book.History) rowWidth = Math.Max(rowWidth, ImGui.CalcTextSize(FightLabel(h.Start, h.Title, h.Seconds)).X);
                if (ImGui.IsWindowAppearing()) journalClearAsked = false;
                bool Cross(string id, string tip = "Effacer ce combat")
                {
                    ImGui.SameLine();
                    var clicked = ImGui.SmallButton("x##" + id);
                    if (ImGui.IsItemHovered()) ImGui.SetTooltip(tip);
                    return clicked;
                }

                if (ImGui.Selectable((book.HasData ? "Dernier combat : " + FightLabel(book.CurrentStart, book.CurrentTitle, book.Seconds) : "Aucun combat") + "##fight-1", journalFight == -1, ImGuiSelectableFlags.None, new Vector2(rowWidth, 0))) journalFight = -1;
                // Pas de croix sur un combat en cours : il se remplirait de nouveau aussitôt.
                if (book.HasData && !book.InCombat && Cross("delete-1")) book.Clear();
                if (instance != null && ImGui.Selectable(InstanceLabel(instance) + "##fight-2", journalFight == -2)) journalFight = -2;
                if (book.History.Count > 0 || (book.HasData && !book.InCombat))
                {
                    // Rien ne permet de revenir en arrière : il faut cliquer deux fois.
                    ImGui.PushStyleColor(ImGuiCol.Text, Ui.Gold);
                    var erase = ImGui.Selectable((journalClearAsked ? "Clique encore pour tout effacer" : "Tout effacer") + "##fightall", false, ImGuiSelectableFlags.DontClosePopups, new Vector2(rowWidth, 0));
                    ImGui.PopStyleColor();
                    erase |= Cross("deleteall", "Effacer tous les combats");
                    if (erase && journalClearAsked)
                    {
                        book.DeleteAll();
                        journalFight = -1;
                    }

                    if (erase) journalClearAsked = !journalClearAsked;
                }

                ImGui.Separator();
                for (var f = 0; f < book.History.Count; f++)
                {
                    var h = book.History[f];
                    if (ImGui.Selectable(FightLabel(h.Start, h.Title, h.Seconds) + "##fight" + f, journalFight == f, ImGuiSelectableFlags.None, new Vector2(rowWidth, 0))) journalFight = f;
                    if (!Cross("delete" + f)) continue;
                    book.Delete(h);
                    if (journalFight == f) journalFight = -1;
                    else if (journalFight > f) journalFight--;
                    break; // la liste a changé : la suite se dessine à la prochaine image
                }

                ImGui.EndCombo();
            }

            ImGui.SameLine();
            ImGui.AlignTextToFramePadding();
            var status = client.ActConnected ? $"Lignes d'ACT reçues   {duration}" : client.ActStatus;
            MenuWord(ImGui.GetWindowDrawList(), ImGui.GetCursorScreenPos() + new Vector2(0, comboPad.Y), status, Ui.Muted);
            ImGui.Dummy(new Vector2(ImGui.CalcTextSize(status).X, comboHeight));
            menu?.Dispose();
            ImGui.Separator();

            var hasData = past != null || book.HasData;
            if (!hasData)
            {
                ImGui.TextDisabled(client.ActConnected
                    ? "En attente d'un combat. Le détail se remplit à partir du premier coup."
                    : "Pas de lignes d'ACT : IINACT doit être lancé et son serveur actif (le compteur de Jolie-Auras doit être activé).");
            }
            else
            {
                using (Config.MeterFont.Length > 0 ? gameFonts.Push(Config.MeterFont, GameFontFamily.Axis, Math.Clamp(Config.MeterFontSize, 10, 40) * scale, Config.ExpresswayPath) : null)
                {
                    var everyone = past != null ? past.Players : book.Players.ToList();
                    if (journalMode == EffectMode && past == null) book.FlushEffects();
                    var players = everyone.Where(p => journalMode == EffectMode ? p.Effects.Values.Any(e => e.Active > 0.5) : ActBook.PlayerTotal(p, journalMode, journalTotals) > 0 || (journalMode == 1 && p.Avoided.Count > 0)).OrderByDescending(JTotal).ToList();
                    if (journalMode == DeathMode) DrawDeaths(past != null ? past.Deaths : book.Deaths, everyone, journalFight == -2, scale);
                    else if (players.Count == 0) ImGui.TextDisabled("Rien à afficher dans ce mode pour l'instant.");
                    else
                    {
                        var mine = Plugin.Objects.LocalPlayer?.Name.TextValue;
                        if (journalPlayer == null || players.All(p => p.Name != journalPlayer))
                            journalPlayer = players.FirstOrDefault(p => p.Name == mine)?.Name ?? players[0].Name;
                        DrawJournalPlayers(players, seconds, scale);
                        ImGui.SameLine();
                        var chosen = players.First(p => p.Name == journalPlayer);
                        if (journalMode == EffectMode) DrawEffects(chosen, seconds, scale);
                        else DrawJournalSkills(chosen, seconds, scale);
                    }
                }
            }
        }

        ImGui.End();
        ImGui.PopStyleVar(2);
        ImGui.PopStyleColor();
        Ui.PopStyle();
        if (!open) journalOpen = false;
    }

    // Liste des joueurs : une barre par joueur, longueur = part du meilleur.
    private void DrawJournalPlayers(List<LogPlayer> players, double seconds, float scale)
    {
        // Assez large pour le plus long nom et ses chiffres ; par paliers, pour ne pas bouger à chaque coup.
        seconds = Math.Max(1, seconds);
        var names = journalMode == EffectMode; // effets : les noms seuls, sans chiffres
        string Numbers(double total) => names ? "" : $"{Short((float)total)}  {Short((float)(total / seconds))}/s";
        var needed = players.Max(p => ImGui.CalcTextSize(p.Name).X + ImGui.CalcTextSize(Numbers(JTotal(p))).X) + 24 * scale + ImGui.GetStyle().WindowPadding.X * 2 + ImGui.GetStyle().ScrollbarSize;
        var step = 20 * scale;
        var panel = Math.Clamp(MathF.Ceiling(needed / step) * step, 230 * scale, Math.Max(230 * scale, ImGui.GetContentRegionAvail().X * 0.45f));
        if (!ImGui.BeginChild("##journalplayers", new Vector2(panel, 0), true)) { ImGui.EndChild(); return; }
        var draw = ImGui.GetWindowDrawList();
        var width = ImGui.GetContentRegionAvail().X;
        var height = MathF.Max(Math.Max(Config.MeterRowHeight, 8) * scale, ImGui.GetTextLineHeight() + 6 * scale);
        var best = Math.Max(1, players.Max(JTotal));
        ImGui.PushStyleVar(ImGuiStyleVar.ItemSpacing, new Vector2(0, 2 * scale));
        foreach (var p in players)
        {
            var total = JTotal(p);
            var at = ImGui.GetCursorScreenPos();
            DrawBar(draw, at, width, height, names ? 1 : (float)(total / best), JobColorOf(p), Config.MeterBarOpacity / 100f);
            var textY = at.Y + (height - ImGui.GetTextLineHeight()) / 2;
            var right = Numbers(total);
            // Fenêtre trop étroite : le nom est coupé, il ne passe jamais sous les chiffres.
            draw.PushClipRect(at, at + new Vector2(Math.Max(0, width - ImGui.CalcTextSize(right).X - 10 * scale), height), true);
            Outlined(draw, new Vector2(at.X + 4 * scale, textY), p.Name, Config.MeterTextColor, Config.MeterTextOutline, Config.MeterTextOutlineWidth, Config.MeterTextOutlineColor);
            draw.PopClipRect();
            draw.PushClipRect(at, at + new Vector2(width, height), true);
            Outlined(draw, new Vector2(at.X + width - ImGui.CalcTextSize(right).X - 4 * scale, textY), right, Config.MeterTextColor, Config.MeterTextOutline, Config.MeterTextOutlineWidth, Config.MeterTextOutlineColor);
            draw.PopClipRect();
            if (p.Name == journalPlayer)
                draw.AddRect(at, at + new Vector2(width, height), ImGui.GetColorU32(Ui.Gold), 0, ImDrawFlags.None, MathF.Max(1, MathF.Round(scale)));
            if (ImGui.InvisibleButton("##jp" + p.Name, new Vector2(width, height))) journalPlayer = p.Name;
        }

        ImGui.PopStyleVar();
        ImGui.EndChild();
    }

    // Détail d'un joueur : une barre par compétence avec ses colonnes, puis une ligne de total.
    private void DrawJournalSkills(LogPlayer player, double seconds, float scale)
    {
        if (!ImGui.BeginChild("##journalskills", Vector2.Zero, false, ImGuiWindowFlags.HorizontalScrollbar)) { ImGui.EndChild(); return; }
        var mode = journalMode;
        seconds = Math.Max(1, seconds);
        var skills = ActBook.Calibrated(player, mode, journalTotals).OrderByDescending(s => Rank(s, mode)).ThenByDescending(s => s.Amount).ToList();
        var total = skills.Sum(s => s.Amount);
        var ranked = skills.Sum(s => Rank(s, mode));
        var rateName = mode == 1 ? "HPS" : mode == 2 ? "par s" : "DPS";
        Say(JobColorOf(player), player.Name.ToUpperInvariant());
        ImGui.SameLine();
        Say(Ui.Muted, mode == 1
            ? $"{Short((float)ranked)} effectif   {Short((float)(ranked / seconds))} HPS effectif   ({Short((float)total)} brut)"
            : $"{Short((float)total)}   {Short((float)(total / seconds))} {rateName}");

        var headers = mode switch
        {
            1 => new[] { "Total", "Effectif", "Overheal %", "%", "Lancers", "Moy./lancer", "Touches", "Moy./touche", "Crit %", rateName },
            2 => new[] { "Total", "%", "Touches", "Moy./touche", rateName },
            _ => new[] { "Total", "%", "Lancers", "Moy./lancer", "Touches", "Moy./touche", "Crit %", "Direct %", rateName },
        };

        string[] CellsOf(LogSkill s)
        {
            var share = ranked > 0 ? Pct(Rank(s, mode) / ranked * 100) : "-";
            var hits = Math.Max(1, s.Hits);
            // Total donné par ACT sans le nombre de touches (boucliers).
            var touches = s.Hits == 0 ? "-" : s.Hits.ToString(CultureInfo.InvariantCulture);
            var crit = s.Tick ? "-" : Pct(s.Crits * 100.0 / hits);
            var direct = s.Tick ? "-" : Pct(s.Directs * 100.0 / hits);
            var casts = s.Tick || s.Casts == 0 ? "-" : s.Casts.ToString(CultureInfo.InvariantCulture);
            var perCast = s.Tick || s.Casts == 0 ? "-" : Short((float)(s.Amount / s.Casts));
            var average = s.Hits == 0 ? "-" : Short((float)(s.Amount / hits));
            var rate = Short((float)(s.Amount / seconds));
            return mode switch
            {
                1 => new[] { Short((float)s.Amount), Short((float)s.Effective), s.Hits == 0 || s.Shield ? "-" : Overheal(s.Effective, s.Amount), share, casts, perCast, touches, average, crit, rate },
                2 => new[] { Short((float)s.Amount), share, touches, average, rate },
                _ => new[] { Short((float)s.Amount), share, casts, perCast, touches, average, crit, direct, rate },
            };
        }

        var cellRows = skills.Select(CellsOf).ToList();

        // Dégâts évités par ses réductions : à part, car ACT ne les compte pas dans les soins.
        var avoided = mode == 1 ? player.Avoided.Values.OrderByDescending(s => s.Amount).ToList() : new List<LogSkill>();
        var avoidedTotal = avoided.Sum(s => s.Amount);
        string[] AvoidedCells(double amount, int hits) => new[]
        {
            Short((float)amount), "-", "-", avoidedTotal > 0 ? Pct(amount / avoidedTotal * 100) : "-", "-", "-",
            hits.ToString(CultureInfo.InvariantCulture), Short((float)(amount / Math.Max(1, hits))), "-", Short((float)(amount / seconds)),
        };
        var avoidedRows = avoided.Select(s => AvoidedCells(s.Amount, s.Hits)).ToList();
        var totalCells = mode switch
        {
            1 => new[] { Short((float)total), Short((float)skills.Sum(s => s.Effective)), Overheal(skills.Sum(s => s.Effective), total), "100%", skills.Sum(s => s.Casts).ToString(CultureInfo.InvariantCulture), "", skills.Sum(s => s.Hits).ToString(CultureInfo.InvariantCulture), "", "", Short((float)(total / seconds)) },
            2 => new[] { Short((float)total), "100%", skills.Sum(s => s.Hits).ToString(CultureInfo.InvariantCulture), "", Short((float)(total / seconds)) },
            _ => new[] { Short((float)total), "100%", skills.Sum(s => s.Casts).ToString(CultureInfo.InvariantCulture), "", skills.Sum(s => s.Hits).ToString(CultureInfo.InvariantCulture), "", "", "", Short((float)(total / seconds)) },
        };

        var fullWidth = ImGui.GetContentRegionAvail().X - ImGui.GetStyle().ScrollbarSize;
        var widths = new float[headers.Length];
        for (var k = 0; k < headers.Length; k++)
        {
            var wide = Math.Max(ImGui.CalcTextSize(headers[k]).X, ImGui.CalcTextSize(totalCells[k]).X);
            foreach (var c in cellRows.Concat(avoidedRows)) wide = Math.Max(wide, ImGui.CalcTextSize(c[k]).X);
            widths[k] = wide;
        }

        // Fenêtre étroite : les colonnes se resserrent d'abord ; si ça ne suffit pas, le tableau défile sur le côté. Rien ne se chevauche.
        var rowHeight = MathF.Max(Math.Max(Config.MeterRowHeight, 8) * scale, ImGui.GetTextLineHeight() + 6 * scale);
        var longest = skills.Concat(avoided).Select(s => ImGui.CalcTextSize(s.Name).X).Append(ImGui.CalcTextSize("Compétence").X).Max();
        var nameSpace = rowHeight + 8 * scale + Math.Min(longest, ImGui.GetFontSize() * 10);
        var gap = Math.Clamp((fullWidth - nameSpace - widths.Sum()) / widths.Length, 9 * scale, 18 * scale);
        for (var k = 0; k < widths.Length; k++) widths[k] += gap;
        fullWidth = Math.Max(fullWidth, nameSpace + widths.Sum());

        float ColumnEnd(int k)
        {
            var x = fullWidth;
            for (var j = headers.Length - 1; j > k; j--) x -= widths[j];
            return x - 4 * scale;
        }

        var head = ImGui.GetCursorScreenPos();
        var headDraw = ImGui.GetWindowDrawList();
        SayAt(headDraw, head + new Vector2(4 * scale, 0), Ui.Muted, "Compétence");
        for (var k = 0; k < headers.Length; k++)
            SayAt(headDraw, head + new Vector2(ColumnEnd(k) - ImGui.CalcTextSize(headers[k]).X, 0), Ui.Muted, headers[k]);
        ImGui.Dummy(new Vector2(fullWidth, ImGui.GetTextLineHeight() + 2 * scale));

        if (ImGui.BeginChild("##journalrows", new Vector2(fullWidth + ImGui.GetStyle().ScrollbarSize, 0), false))
        {
            var draw = ImGui.GetWindowDrawList();
            var height = rowHeight;
            var color = JobColorOf(player);
            var textColor = Config.MeterTextColor;

            void Row(uint icon, string name, string[] cells, float share, Vector4 barColor, bool bar)
            {
                var at = ImGui.GetCursorScreenPos();
                if (bar) DrawBar(draw, at, fullWidth, height, share, barColor, Config.MeterBarOpacity / 100f);
                draw.PushClipRect(at, at + new Vector2(fullWidth, height), true);
                var textY = at.Y + (height - ImGui.GetTextLineHeight()) / 2;
                var nameX = at.X + 4 * scale;
                if (icon != 0)
                {
                    var side = height - 2 * scale;
                    var iconAt = new Vector2(at.X + 2 * scale, at.Y + scale);
                    Looks.Icon(draw, Plugin.Textures.GetFromGameIcon(new GameIconLookup(icon)).GetWrapOrEmpty().Handle, iconAt, iconAt + new Vector2(side), Vector2.Zero, Vector2.One, ImGui.GetColorU32(Vector4.One));
                    Looks.Rim(draw, iconAt, iconAt + new Vector2(side));
                    nameX = iconAt.X + side + 3 * scale;
                }

                // Nom trop long : coupé avant la première colonne, jamais sous les chiffres.
                draw.PushClipRect(at, new Vector2(at.X + ColumnEnd(0) - ImGui.CalcTextSize(cells[0]).X - 4 * scale, at.Y + height), true);
                Outlined(draw, new Vector2(nameX, textY), name, textColor, Config.MeterTextOutline, Config.MeterTextOutlineWidth, Config.MeterTextOutlineColor);
                draw.PopClipRect();
                for (var k = 0; k < cells.Length; k++)
                    Outlined(draw, new Vector2(at.X + ColumnEnd(k) - ImGui.CalcTextSize(cells[k]).X, textY), cells[k], textColor, Config.MeterTextOutline, Config.MeterTextOutlineWidth, Config.MeterTextOutlineColor);
                draw.PopClipRect();
                ImGui.Dummy(new Vector2(fullWidth, height));
            }

            ImGui.PushStyleVar(ImGuiStyleVar.ItemSpacing, new Vector2(0, 1 * scale));
            for (var i = 0; i < skills.Count; i++)
            {
                var s = skills[i];
                uint icon = 0;
                if (s.Id != 0)
                {
                    if (s.Tick && !s.FromAction) { if (Plugin.DataManager.GetExcelSheet<Lumina.Excel.Sheets.Status>().TryGetRow(s.Id, out var status)) icon = status.Icon; }
                    else if (Plugin.DataManager.GetExcelSheet<Lumina.Excel.Sheets.Action>().TryGetRow(s.Id, out var action)) icon = action.Icon;
                }

                Row(icon, s.Name, cellRows[i], ranked > 0 ? (float)(Rank(s, mode) / ranked) : 0, SkillColor(s, mode, color), true);
            }

            if (skills.Count > 0) Row(0, "Total", totalCells, 0, color, false);
            if (avoided.Count > 0)
            {
                ImGui.Dummy(new Vector2(fullWidth, 6 * scale));
                Say(Ui.Gold, "Dégâts réduits (estimation, en plus des soins)");
                if (ImGui.IsItemHovered()) ImGui.SetTooltip("Dégâts que le groupe n'a pas subis grâce aux réductions de ce joueur, calculés comme sur FFLogs.\nACT ne donne pas ce chiffre : il n'est donc pas ajouté au total des soins.\nTouches : nombre de coups réduits.");
                for (var i = 0; i < avoided.Count; i++)
                {
                    uint icon = Plugin.DataManager.GetExcelSheet<Lumina.Excel.Sheets.Status>().TryGetRow(avoided[i].Id, out var status) ? status.Icon : 0;
                    Row(icon, avoided[i].Name, avoidedRows[i], avoidedTotal > 0 ? (float)(avoided[i].Amount / avoidedTotal) : 0, color * new Vector4(0.7f, 0.7f, 0.7f, 1), true);
                }

                Row(0, "Total réduit", AvoidedCells(avoidedTotal, avoided.Sum(s => s.Hits)), 0, color, false);
            }

            ImGui.PopStyleVar();
        }

        ImGui.EndChild();
        ImGui.EndChild();
    }
}
