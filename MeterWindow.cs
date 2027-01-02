using System.Globalization;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.ManagedFontAtlas;
using Dalamud.Interface.GameFonts;
using Dalamud.Interface.Utility;
using Dalamud.Interface.Textures;

namespace JolieAuras;

// Journal de combat : classement des dégâts ou des soins (une ligne par joueur, barre de la couleur du job), avec les totaux d'ACT envoyés par IINACT.
// Dégâts subis et compétences sont dans le journal détaillé (MeterJournal.cs).
public sealed partial class MeterWindow : IDisposable
{
    internal const float Margin = 8; // de chaque côté des barres, avant l'échelle
    private readonly Plugin plugin;
    private readonly MeterClient client = new();
    private readonly Fonts gameFonts = new();
    // -1 = combat en cours, -2 = total de la dernière instance ; sinon indice dans l'historique.
    private int shown = -1;

    public MeterWindow(Plugin plugin) => this.plugin = plugin;

    private Config Config => plugin.Config;
    public string Status => client.Status;
    public void ReadEnemies() => client.ReadEnemies();
    public void Need(bool journal, bool fights) => client.Need(journal, fights);
    public bool ActConnected => client.ActConnected;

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

    private static string Short(float v) => v >= 1_000_000 ? (v / 1_000_000).ToString("0.00", CultureInfo.InvariantCulture) + "M"
        : v >= 10_000 ? (v / 1000).ToString("0.0", CultureInfo.InvariantCulture) + "k"
        : Overlay.WholeNumber(v);

    // Ce que Jolie-UI règle par-dessus nos réglages. Le journal détaillé suit le journal, sauf pour ce qu'on lui a donné en propre.
    private bool detailed;
    private int Worn(string what, int mine)
    {
        mine = Looks.Told("journal", what, mine);
        return detailed ? Looks.Told("journaldetail", what, mine) : mine;
    }

    private int BarOpacity => Worn("barres", Config.MeterBarOpacity);
    private int BackOpacity => Worn("fond", Config.MeterOpacity);
    private int RowHigh => Worn("ligne", Config.MeterRowHeight);
    private int RowText => Worn("taille", Config.MeterFontSize);
    private int RowGap => Worn("ecart", Config.MeterRowGap);
    // Le texte des lignes. Sans police choisie, il garde celui de la fenêtre, sauf si Jolie-UI donne une taille.
    private IDisposable? PushRows() => Config.MeterFont.Length > 0 || Worn("taille", -1) >= 0 ? PushText(Config.MeterFont, RowText) : null;
    private bool Trim(string what, bool mine) => Looks.Told(detailed ? "journaldetail" : "journal", what, mine ? 1 : 0) > 0;

    // Nos valeurs, pour que Jolie-UI parte des mêmes.
    internal string Say() => $"barres={Config.MeterBarOpacity};fond={Config.MeterOpacity};ligne={Config.MeterRowHeight};taille={Config.MeterFontSize};ecart={Config.MeterRowGap}";

    // L'aperçu de Jolie-UI : trois lignes, dans la fenêtre ImGui en cours.
    internal void Sample(Vector2 min, Vector2 max, bool detail)
    {
        using var common = Looks.Of("journal");
        detailed = detail;
        using var own = detail ? Looks.Of("journaldetail") : null;
        try
        {
            var scale = ImGuiHelpers.GlobalScale;
            var draw = ImGui.GetWindowDrawList();
            var back = detail ? Math.Max(85, BackOpacity) : BackOpacity;
            if (detail && Looks.Told("journaldetail", "fond", -1) is >= 0 and var given) back = given;
            var (low, high) = (min + new Vector2(18, 8) * scale, max - new Vector2(18, 8) * scale);
            draw.PushClipRect(min, max, true);
            draw.AddRectFilled(low, high, ImGui.GetColorU32(Ui.Back(back / 100f)));
            var (at, width) = (low + new Vector2(8 * scale), high.X - low.X - 16 * scale);
            var gap = (detail ? 1 : Math.Clamp(RowGap, 0, 10)) * scale;
            using (PushRows() ?? PushText(string.Empty, Config.MeterTitleSize))
            {
                var tall = detail ? MathF.Max(Math.Max(RowHigh, 8) * scale, ImGui.GetTextLineHeight() + 6 * scale) : Math.Clamp(RowHigh, 12, 60) * scale;
                foreach (var c in Preview.Combatants.Take(3))
                {
                    if (at.Y + tall > high.Y) break;
                    DrawBar(draw, at, width, tall, c == Preview.Combatants[0] ? 1 : c == Preview.Combatants[1] ? 0.72f : 0.45f, JobTints.Of(c.Job) ?? Ui.Gold, BarOpacity / 100f);
                    var y = at.Y + (tall - ImGui.GetTextLineHeight()) / 2;
                    var side = tall - 2 * scale;
                    draw.AddImage(Jobs.Picture(JobIcon(c.Job)), at + new Vector2(2 * scale, scale), at + new Vector2(2 * scale + side, scale + side));
                    Write(draw, new Vector2(at.X + side + 6 * scale, y), c.Name);
                    var right = $"{Short(c.Damage)}   {Short(c.Dps)}";
                    Write(draw, new Vector2(at.X + width - 6 * scale - ImGui.CalcTextSize(right).X, y), right);
                    at.Y += tall + gap;
                }
            }

            draw.PopClipRect();
        }
        finally { detailed = false; }
    }

    public void Draw(List<(Vector2 Min, Vector2 Max)> covers, bool away)
    {
        using var own = Looks.Of("journal");
        if (!Config.MeterEnabled) return;
        detailed = true;
        try
        {
            using var detail = Looks.Of("journaldetail");
            DrawJournal();
        }
        finally { detailed = false; }

        WatchZone();
        DrawClearAsk();
        if (Config.MeterHidden)
        {
            client.Update();
            if (!away) DrawShowButton();
            return;
        }

        client.Update();
        if (away) return; // les combats continuent d'être lus

        var history = client.History;
        if (shown >= history.Count) shown = -1;
        var encounter = shown == -2 ? client.TotalEncounter() : shown < 0 ? client.Current : history[shown];
        if (shown == -2 && encounter == null && Config.MeterHideEmpty) { shown = -1; encounter = client.Current; } // sinon la fenêtre se cacherait
        if (encounter != null) encounter = WithJournalOverheal(shown == -2 ? encounter : client.Complete(encounter)); // « Total » : déjà fait combat par combat
        // Aperçu tant que les réglages sont ouverts (déverrouillé).
        if (Config.MeterPreview && !Config.Locked) encounter = Preview;

        // Joué : masquée sous les fenêtres du jeu, comme les icônes.
        var min = ImGui.GetMainViewport().Pos + Config.MeterPos;
        var max = min + Config.MeterSize;
        if (Config.Locked && covers.Any(c => min.X < c.Max.X && max.X > c.Min.X && min.Y < c.Max.Y && max.Y > c.Min.Y)) return;
        if (Config.Locked && ((Config.MeterHideEmpty && encounter == null) || Overlay.Hushed(Config.MeterCombatOnly, Config.MeterCalmOnly))) return;

        var scale = ImGuiHelpers.GlobalScale;
        var flags = ImGuiWindowFlags.NoTitleBar | ImGuiWindowFlags.NoScrollbar | ImGuiWindowFlags.NoScrollWithMouse
                    | ImGuiWindowFlags.NoCollapse | ImGuiWindowFlags.NoSavedSettings | ImGuiWindowFlags.NoFocusOnAppearing;
        if (Config.Locked) flags |= ImGuiWindowFlags.NoMove | ImGuiWindowFlags.NoResize;

        ImGuiHelpers.ForceNextWindowMainViewport();
        ImGui.SetNextWindowPos(min, Config.Locked || Moved ? ImGuiCond.Always : ImGuiCond.Appearing);
        Moved = false;
        ImGui.SetNextWindowSize(Config.MeterSize, Config.Locked || Resized ? ImGuiCond.Always : ImGuiCond.Appearing);
        Resized = false;
        ImGui.SetNextWindowSizeConstraints(new Vector2(160, 80) * scale, new Vector2(2000, 2000));

        // Même style que les réglages de JolieAuras : fond sombre, liseré fin, titres dorés ; seule l'opacité du fond change.
        var points = Math.Clamp(Config.MeterTitleSize, 10, 40);
        using var pushed = Fonts.Push(Font(points), points * ImGuiHelpers.GlobalScale);
        Ui.PushStyle();
        ImGui.PushStyleColor(ImGuiCol.WindowBg, Ui.Back(BackOpacity / 100f));
        ImGui.PushStyleColor(ImGuiCol.Border, Config.MeterWindowBorderColor);
        ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, new Vector2(Margin, 6) * scale);
        ImGui.PushStyleVar(ImGuiStyleVar.ItemSpacing, new Vector2(6, 4) * scale);
        ImGui.PushStyleVar(ImGuiStyleVar.FramePadding, new Vector2(6, 2) * scale);


        if (ImGui.Begin("Journal de combat###jolieaurasmeter", flags))
        {
            Ui.Strip(BackOpacity / 100f, plain: true, corners: Trim("angles", false), motif: Trim("motif", true), torn: Trim("bords", true), grand: Looks.Told(detailed ? "journaldetail" : "journal", "motif", 1)); // ses boutons sont dans les angles
            DrawHeader(encounter, history);
            DrawRows(encounter);

            // Place et taille gardées quand on la déplace ou l'agrandit (déverrouillé).
            if (!Config.Locked)
            {
                if (ImGui.IsWindowHovered(ImGuiHoveredFlags.ChildWindows) && ImGui.IsMouseClicked(ImGuiMouseButton.Right)) plugin.Settings.Show("journal");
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
    }

    // Entrée dans une nouvelle zone : dans un donjon (ou autre contenu), on propose d'effacer le journal,
    // pendant 15 secondes après l'écran de chargement. Sans réponse, tout est gardé.
    private const double ClearAskSeconds = 15;
    private DateTime askUntil;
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
        askClear = duty && (client.History.Count > 0 || client.Current != null || client.Book.History.Count > 0 || client.Book.HasData);
        askUntil = DateTime.UtcNow.AddSeconds(ClearAskSeconds);
    }

    // Efface tout : le journal de combat et le journal détaillé (J). Un combat en cours, lui, continue.
    private void EraseAll()
    {
        client.ClearAll();
        client.Book.DeleteAll();
        shown = -1;
        journalFight = -1;
        eraseUntil = DateTime.MinValue;
    }

    public bool Resized; // taille changée dans les réglages
    public bool Moved; // déplacée avec l'élément auquel elle est attachée
    private DateTime eraseUntil; // corbeille : le premier clic demande confirmation jusqu'à cette heure

    // Bouton carré avec une icône (Font Awesome, fournie par Dalamud), centrée et à la taille du texte de la fenêtre.
    private bool IconButton(Dalamud.Interface.FontAwesomeIcon icon, string id, float square, bool gold = false, Vector4? color = null)
    {
        var pressed = gold ? Ui.GoldButton(id, new Vector2(square)) : ImGui.Button(id, new Vector2(square));
        var min = ImGui.GetItemRectMin();
        var px = Math.Max(8, (int)MathF.Round(ImGui.GetFontSize() * 0.78f));
        var iconFont = Fonts.Icons(px);

        if (!iconFont.Available) return pressed;
        using (iconFont.Push())
        {
            var text = ((char)icon).ToString();
            var at = min + (new Vector2(square) - ImGui.CalcTextSize(text)) / 2;
            at.Y -= Lift(text[0]);
            ImGui.GetWindowDrawList().AddText(new Vector2(MathF.Round(at.X), MathF.Round(at.Y)), ImGui.GetColorU32(color ?? (gold ? Ui.Gold : ImGui.GetStyle().Colors[(int)ImGuiCol.Text])), text);
        }

        return pressed;
    }

    private void DrawClearAsk()
    {
        if (!askClear) return;
        // Pendant le chargement, le temps ne compte pas encore.
        if (Plugin.Condition[Dalamud.Game.ClientState.Conditions.ConditionFlag.BetweenAreas] || Plugin.Condition[Dalamud.Game.ClientState.Conditions.ConditionFlag.BetweenAreas51])
        {
            askUntil = DateTime.UtcNow.AddSeconds(ClearAskSeconds);
            return;
        }

        var left = (askUntil - DateTime.UtcNow).TotalSeconds;
        if (left <= 0) { askClear = false; return; }
        var scale = ImGuiHelpers.GlobalScale;
        Ui.PushStyle();
        ImGuiHelpers.ForceNextWindowMainViewport();
        var viewport = ImGui.GetMainViewport();
        ImGui.SetNextWindowPos(viewport.Pos + viewport.Size * new Vector2(0.5f, 0.3f), ImGuiCond.Always, new Vector2(0.5f, 0.5f));
        Escape.Watch("##jolieaurasclearask", () => askClear = false);
        if (ImGui.Begin("##jolieaurasclearask", ImGuiWindowFlags.AlwaysAutoResize | ImGuiWindowFlags.NoCollapse | ImGuiWindowFlags.NoSavedSettings | ImGuiWindowFlags.NoTitleBar))
        {
            Ui.Strip();
            ImGui.TextUnformatted("Nouvelle instance : effacer le journal de combat et le journal détaillé (J) ?");
            ImGui.Spacing();
            if (ImGui.Button("Effacer##clearask", new Vector2(120 * scale, 0)))
            {
                EraseAll();
                askClear = false;
            }

            ImGui.SameLine();
            if (ImGui.Button($"Garder ({Math.Ceiling(left):0})###keepask", new Vector2(120 * scale, 0))) askClear = false;
        }

        ImGui.End();
        Ui.PopStyle();
    }

    // Module caché : il ne reste que le petit bouton « + », à la place du bouton « - » (coin haut droit).
    private void DrawShowButton()
    {
        var scale = ImGuiHelpers.GlobalScale;
        using var pushed = PushMenu();
        Ui.PushStyle();
        ImGui.PushStyleVar(ImGuiStyleVar.FramePadding, new Vector2(6, 2) * scale);
        var square = ImGui.GetFrameHeight();
        var pad = new Vector2(8, 6) * scale;
        ImGuiHelpers.ForceNextWindowMainViewport();
        ImGui.SetNextWindowPos(ImGui.GetMainViewport().Pos + Config.MeterPos + new Vector2(Config.MeterSize.X - square - pad.X * 2, 0), ImGuiCond.Always);
        ImGui.SetNextWindowSize(new Vector2(square) + pad * 2, ImGuiCond.Always);
        ImGui.PushStyleColor(ImGuiCol.WindowBg, Ui.Back(BackOpacity / 100f));
        ImGui.PushStyleColor(ImGuiCol.Border, Config.MeterWindowBorderColor);
        ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, pad);
        if (ImGui.Begin("##jolieaurasmetershow", ImGuiWindowFlags.NoDecoration | ImGuiWindowFlags.NoMove | ImGuiWindowFlags.NoSavedSettings | ImGuiWindowFlags.NoFocusOnAppearing))
        {
            if (MenuButton("+", "metershow", false, new Vector2(square)))
            {
                Config.MeterHidden = false;
                plugin.Save();
            }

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
        return Fonts.Push(Font(size), size * ImGuiHelpers.GlobalScale);
    }

    // Police de Dalamud à sa vraie taille (nette, comme les réglages), une par taille demandée.
    private static IFontHandle Font(int size) => Fonts.Plain(size);

    // Texte des menus (boutons du haut, ici et dans le journal détaillé) : celui des barres, sauf style à part.
    private (string Font, int Size, Vector4 Color, bool Outline, int Width, Vector4 Edge) MenuLook =>
        !Config.MeterMenuLikeBars && Config.MeterMenuText is { } own
            ? (own.Font, own.Points, own.Color, own.Outline, own.OutlineWidth, own.OutlineColor)
            : (Config.MeterFont, RowText, Config.MeterTextColor, Config.MeterTextOutline, Config.MeterTextOutlineWidth, Config.MeterTextOutlineColor);

    private IDisposable? PushMenu() => PushText(MenuLook.Font, MenuLook.Size);

    // Une police laisse plus de place au-dessus des lettres qu'en dessous : de combien remonter un texte pour que ses majuscules
    // soient au milieu de sa ligne. Un signe ou une icône : d'après son propre dessin.
    private static unsafe float Lift(char letter)
    {
        var font = ImGui.GetFont();
        var glyph = font.FindGlyph(letter);
        return glyph == null || font.FontSize <= 0 ? 0 : ((glyph->Y0 + glyph->Y1) / 2 - font.FontSize / 2) * ImGui.GetFontSize() / font.FontSize;
    }

    private void MenuWord(ImDrawListPtr draw, Vector2 at, string text, Vector4? color = null)
    {
        var look = MenuLook;
        at.Y -= Lift(text is "-" or "+" ? text[0] : 'E');
        Outlined(draw, new Vector2(MathF.Round(at.X), MathF.Round(at.Y)), text, color ?? look.Color, look.Outline, look.Width, look.Edge);
    }

    // Bouton dont le texte a le contour des barres. gold : le choix en cours, encadré et écrit en jaune.
    private bool MenuButton(string text, string id, bool gold = false, Vector2 size = default)
    {
        var label = ImGui.CalcTextSize(text);
        if (size == default) size = label + ImGui.GetStyle().FramePadding * 2;
        var pressed = gold ? Chosen("##" + id, size) : ImGui.Button("##" + id, size);
        MenuWord(ImGui.GetWindowDrawList(), ImGui.GetItemRectMin() + (size - label) / 2, text, gold ? Ui.TitleInk : null);
        return pressed;
    }

    // Le choix en cours : encadré, ou sous un coup de pinceau dans « Belle Époque ».
    private static bool Chosen(string id, Vector2 size)
    {
        if (!Theme.On) return Ui.GoldButton(id, size);
        var pressed = ImGui.Button(id, size);
        Theme.Pick(ImGui.GetWindowDrawList(), ImGui.GetItemRectMin(), size);
        return pressed;
    }

    private void DrawHeader(MeterEncounter? encounter, List<MeterEncounter> history)
    {
        using (PushMenu()) DrawHeaderButtons(history);
        var mode = Math.Clamp(Config.MeterMode, 0, 1);

        // Ligne du combat : titre doré, durée et total à droite (vert tant que le combat dure).
        if (encounter == null)
        {
            ImGui.TextDisabled(shown == -2 ? "Aucun combat en instance enregistré" : client.Connected ? "En attente d'un combat" : client.Status);
            return;
        }

        var total = mode == 1 ? encounter.Combatants.Where(c => JobTints.Of(c.Job) != null).Sum(EffectiveHps) : encounter.Dps;
        // Titre (nom du combat) à gauche, temps et total à droite : chacun avec sa police, sa taille et sa couleur.
        var info = $"{encounter.Duration}   {Short(total)}";
        var lineY = ImGui.GetCursorPosY();
        // Chacun peut être caché ; s'ils le sont tous les deux, la ligne disparaît.
        if (!Config.MeterShowTitle && !Config.MeterShowTime) return;
        var afterTitle = lineY;
        if (Config.MeterShowTitle)
            using (PushText(Config.MeterTitleFont, Config.MeterTitleSize))
            {
                OutlinedHere(encounter.Title.ToUpperInvariant(), Theme.On ? Ui.Gold : Config.MeterTitleColor, Config.MeterTitleOutline, Config.MeterTitleOutlineWidth, Config.MeterTitleOutlineColor);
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

    private void DrawHeaderButtons(List<MeterEncounter> history)
    {
        // Deux boutons comme les onglets des réglages : celui choisi est encadré, son texte en jaune.
        var mode = Math.Clamp(Config.MeterMode, 0, 1);
        for (var i = 0; i < 2; i++)
        {
            if (i > 0) ImGui.SameLine();
            var pressed = MenuButton(Modes[i], "metermode" + i, i == mode);
            if (pressed && i != mode)
            {
                Config.MeterMode = i;
                plugin.Save();
            }
        }

        // À droite : Total, menu des combats, journal détaillé (livre), tout effacer (corbeille), cacher.
        var historyText = shown < 0 ? "En cours" : $"Combat {shown + 1}";
        var square = ImGui.GetFrameHeight();
        var arrow = MathF.Round(ImGui.GetFontSize() * 0.42f);
        var arrowSpace = arrow + ImGui.GetStyle().FramePadding.X * 1.4f;
        var historyWidth = ImGui.CalcTextSize(historyText).X + arrowSpace + ImGui.GetStyle().FramePadding.X * 2;
        var historyX = ImGui.GetWindowContentRegionMax().X - historyWidth - (ImGui.GetStyle().ItemSpacing.X + square) * 3;
        // Bouton « Total », juste à gauche de l'historique : le résumé de la dernière instance (seulement s'il reste de la place après les onglets).
        var instanceWidth = ImGui.CalcTextSize("Total").X + ImGui.GetStyle().FramePadding.X * 2;
        var instanceX = historyX - instanceWidth - ImGui.GetStyle().ItemSpacing.X;
        var modesEnd = ImGui.GetItemRectMax().X - (ImGui.GetWindowPos().X + ImGui.GetStyle().WindowPadding.X);
        if (instanceX > modesEnd + ImGui.GetStyle().ItemSpacing.X)
        {
            ImGui.SameLine(instanceX);
            var onInstance = shown == -2;
            if (MenuButton("Total", "metertotal", onInstance)) shown = onInstance ? -1 : -2;
        }

        ImGui.SameLine(historyX);
        // Le texte ramène au combat en cours ; seule la flèche ouvre la liste des combats.
        // Encadré tant que c'est lui qui est montré, et pas « Total ».
        var onFight = shown != -2;
        var historySize = new Vector2(historyWidth, square);
        var historyClicked = onFight ? Chosen("##meterhistory", historySize) : ImGui.Button("##meterhistory", historySize);
        var historyMin = ImGui.GetItemRectMin();
        var historyMax = ImGui.GetItemRectMax();
        var arrowLeft = MathF.Round(historyMax.X - arrow - ImGui.GetStyle().FramePadding.X * 1.6f);
        if (historyClicked)
        {
            if (ImGui.GetIO().MousePos.X >= arrowLeft) ImGui.OpenPopup("##meterhistorypopup");
            else shown = -1;
        }

        var drawList = ImGui.GetWindowDrawList();
        // Trait fin entre les deux zones du bouton.
        drawList.AddLine(new Vector2(arrowLeft, historyMin.Y + square * 0.2f), new Vector2(arrowLeft, historyMax.Y - square * 0.2f), ImGui.GetColorU32(ImGuiCol.Border));
        var textColor = ImGui.GetColorU32(ImGuiCol.Text);
        MenuWord(drawList, historyMin + ImGui.GetStyle().FramePadding, historyText, onFight ? Ui.TitleInk : null);
        var tip = new Vector2(historyMax.X - ImGui.GetStyle().FramePadding.X - arrow / 2, MathF.Round((historyMin.Y + historyMax.Y) / 2 + arrow * 0.3f));
        drawList.AddTriangleFilled(tip + new Vector2(-arrow / 2, -arrow * 0.6f), tip + new Vector2(arrow / 2, -arrow * 0.6f), tip, textColor);
        ImGui.SameLine();
        if (IconButton(Dalamud.Interface.FontAwesomeIcon.Book, "##meterjournal", square, journalOpen)) ToggleJournal();
        ImGui.SameLine();
        // Rien ne permet de revenir en arrière : un deuxième clic confirme.
        var asked = DateTime.UtcNow < eraseUntil;
        if (IconButton(Dalamud.Interface.FontAwesomeIcon.Trash, "##meterclear", square, false, asked ? new Vector4(1f, 0.35f, 0.3f, 1f) : null))
        {
            if (asked) EraseAll();
            else eraseUntil = DateTime.UtcNow.AddSeconds(4);
        }

        ImGui.SameLine();
        if (MenuButton("-", "meterhide", false, new Vector2(square)))
        {
            Config.MeterHidden = true;
            plugin.Save();
        }


        if (ImGui.BeginPopup("##meterhistorypopup"))
        {
            Ui.Torn();
            if (ImGui.Selectable("Combat en cours", shown == -1)) shown = -1;
            for (var i = 0; i < history.Count; i++)
                if (ImGui.Selectable($"{history[i].Title}  {history[i].Duration}  ({Short(client.Complete(history[i]).Dps)} DPS)##h{i}", shown == i)) shown = i;
            ImGui.EndPopup();
        }
    }

    // Surplus de soin par joueur, calculé par le journal détaillé pour le combat affiché.
    private Dictionary<string, float> journalOverheal = new();
    private DateTime journalOverhealUntil;
    private int journalOverhealShown = int.MinValue, journalOverhealFight;

    // Le surplus d'IINACT est approximatif (HoT, attaques qui soignent leur lanceur) : celui du journal le remplace,
    // pour que la fenêtre et le journal donnent le même effectif. Sans journal pour ce combat, celui d'IINACT reste.
    private MeterEncounter WithJournalOverheal(MeterEncounter encounter)
    {
        if (DateTime.UtcNow >= journalOverhealUntil || journalOverhealShown != shown)
        {
            journalOverhealUntil = DateTime.UtcNow.AddSeconds(0.25);
            // Même combat : un joueur garde son dernier chiffre plutôt que de repasser un instant à celui d'IINACT.
            var kept = journalOverhealShown == shown && journalOverhealFight == encounter.Fight ? journalOverheal : new();
            (journalOverhealShown, journalOverhealFight) = (shown, encounter.Fight);
            journalOverheal = ReadJournalOverheal(encounter);
            foreach (var (name, over) in kept) journalOverheal.TryAdd(name, over);
        }

        if (journalOverheal.Count == 0) return encounter;
        return encounter with { Combatants = encounter.Combatants.Select(c => journalOverheal.TryGetValue(c.Name, out var over) ? c with { OverHealPct = over } : c).ToList() };
    }

    private Dictionary<string, float> ReadJournalOverheal(MeterEncounter encounter)
    {
        var result = new Dictionary<string, float>();
        var book = client.Book;
        var index = shown < 0 ? -1 : book.FightAt(encounter.EndedAt);
        var fight = shown == -2 ? book.LastInstance() : index >= 0 ? book.History[index] : null;
        if (shown == -2 && fight == null) return result;
        var players = fight != null ? fight.Players : book.Players.ToList();
        var totals = fight != null ? fight.Totals : book.Totals;
        foreach (var c in encounter.Combatants)
        {
            if (c.Healed <= 0 || players.FirstOrDefault(p => p.Name == c.Name) is not { } player) continue;
            var skills = ActBook.Calibrated(player, 1, totals);
            var total = skills.Sum(s => s.Amount);
            // Totaux trop différents : ce n'est pas le même combat.
            if (total <= 0 || Math.Abs(total - c.Healed) > c.Healed * 0.25) continue;
            result[c.Name] = (float)(Math.Clamp(1 - skills.Sum(s => s.Effective) / total, 0, 1) * 100);
        }

        return result;
    }

    // HPS effectif : le HPS d'IINACT moins la part de surplus (OverHealPct).
    private static float EffectiveHps(MeterCombatant c) => c.Hps * (1 - Math.Clamp(c.OverHealPct, 0, 100) / 100f);

    // Soin effectif total : le même calcul sur le total soigné.
    private static float EffectiveHeal(MeterCombatant c) => c.Healed * (1 - Math.Clamp(c.OverHealPct, 0, 100) / 100f);

    private void DrawRows(MeterEncounter? encounter)
    {
        if (encounter == null) return;
        var mode = Math.Clamp(Config.MeterMode, 0, 1);
        float Value(MeterCombatant c) => mode == 1 ? EffectiveHps(c) : c.Dps;
        var rows = encounter.Combatants.Where(c => Value(c) > 0 && JobTints.Of(c.Job) != null).OrderByDescending(Value).ToList();
        if (rows.Count == 0) return;

        var scale = ImGuiHelpers.GlobalScale;
        var draw = ImGui.GetWindowDrawList();
        var height = Math.Clamp(RowHigh, 12, 60) * scale;
        var gap = Math.Clamp(RowGap, 0, 10) * scale;
        var top = Value(rows[0]);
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

            var color = JobTints.Of(c.Job) ?? new Vector4(0.6f, 0.6f, 0.6f, 1);
            var value = Value(c);
            var alpha = Math.Clamp(BarOpacity, 10, 100) / 100f;
            Looks.Ground(draw, at, at + new Vector2(width, height), ImGui.GetColorU32(Config.MeterRowBg));
            var fillEnd = at + new Vector2(MathF.Round(width * (top > 0 ? value / top : 0)), height);
            // Ton personnage un peu plus vif que les autres.
            var fill = ImGui.GetColorU32(color with { W = c.Name == me ? MathF.Min(1, alpha + 0.25f) : alpha });
            var texture = BarsOverlay.BarTexture(Config.MeterTexture);
            if (texture != null) Looks.Fill(draw, at, fillEnd, at, at + new Vector2(width, height), fill, texture.Handle, Vector2.Zero, new Vector2(top > 0 ? value / top : 0, 1));
            else Looks.Fill(draw, at, fillEnd, at, at + new Vector2(width, height), fill);
            // Contour à l'intérieur de la ligne, sur des pixels entiers (comme les barres de JolieAuras).
            if (Config.MeterBorder || Looks.Frames > 0)
            {
                var edge = Math.Clamp(Config.MeterBorderWidth, 1, 4) * MathF.Max(1, MathF.Round(scale));
                Overlay.FrameEdge(Config.MeterBorder, at, at + new Vector2(width, height), edge, Config.MeterBorderColor, list: draw);
            }

            var left = Config.MeterShowRank ? $"{i + 1}. {c.Name}" : c.Name;
            using (PushRows())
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
                    draw.AddImage(Jobs.Picture(jobIcon), iconAt, iconAt + new Vector2(side));
                    nameX = iconAt.X + side + 3 * scale;
                }

                if (Config.MeterShowBarText) Write(draw, new Vector2(nameX, textY), left);
                if (Config.MeterShowBarText)
                {
                    // Dégâts, DPS et part en % (soins : total effectif, part de l'effectif, HPS effectif et surplus) : colonnes séparées par un trait dessiné, plus court que la ligne (jamais jusqu'aux bords).
                    var columns = mode == 1
                        ? new[] { Short(EffectiveHeal(c)), $"{(healTotal > 0 ? EffectiveHps(c) / healTotal * 100 : 0):0}%", Short(EffectiveHps(c)), $"{c.OverHealPct:0}%" }
                        : new[] { Short(c.Damage), Short(c.Dps), $"{c.DamagePct:0}%" };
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
                        Overlay.UprightLine(draw, lineX, middle - half, middle + half, sepWidth, ImGui.GetColorU32(new Vector4(0, 0, 0, 0.9f)));
                        x += 2 * sepGap + sepWidth;
                    }
                }
                draw.PopClipRect();
            }

            if (ImGui.InvisibleButton($"##meterrow{i}", new Vector2(width, height)) && encounter != Preview) OpenJournal(c.Name, mode, encounter);
            if (ImGui.IsItemHovered())
            {
                PlayerTooltip(c, color, healTotal > 0 ? EffectiveHps(c) / healTotal * 100 : 0);
            }

            ImGui.SetCursorScreenPos(at + new Vector2(0, height + gap));
        }
    }

    // Première ligne affichée (molette).
    private int scrollRow;

    // Numéro du job, d'après l'abréviation anglaise donnée par IINACT.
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

        return jobIds.TryGetValue(abbreviation, out var id) ? id : 0;
    }

    // Barre d'une ligne (module et journal détaillé) : fond, remplissage texturé ou plein à la couleur donnée, contour intérieur.
    private void DrawBar(ImDrawListPtr draw, Vector2 at, float width, float height, float share, Vector4 color, float alpha)
    {
        share = Math.Clamp(share, 0, 1);
        alpha = Math.Clamp(alpha, 0.1f, 1);
        Looks.Ground(draw, at, at + new Vector2(width, height), ImGui.GetColorU32(Config.MeterRowBg));
        var fillEnd = at + new Vector2(MathF.Round(width * share), height);
        var fill = ImGui.GetColorU32(color with { W = alpha });
        var texture = BarsOverlay.BarTexture(Config.MeterTexture);
        if (texture != null) Looks.Fill(draw, at, fillEnd, at, at + new Vector2(width, height), fill, texture.Handle, Vector2.Zero, new Vector2(share, 1));
        else Looks.Fill(draw, at, fillEnd, at, at + new Vector2(width, height), fill);
        if (Config.MeterBorder || Looks.Frames > 0)
        {
            var edge = Math.Clamp(Config.MeterBorderWidth, 1, 4) * MathF.Max(1, MathF.Round(ImGuiHelpers.GlobalScale));
            Overlay.FrameEdge(Config.MeterBorder, at, at + new Vector2(width, height), edge, Config.MeterBorderColor, list: draw);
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

    // Texte du journal détaillé et de l'infobulle d'un joueur : le contour des barres.
    private void Say(Vector4 color, string text) => OutlinedHere(text, color, Config.MeterTextOutline, Config.MeterTextOutlineWidth, Config.MeterTextOutlineColor);
    private void SayAt(ImDrawListPtr draw, Vector2 at, Vector4 color, string text) => Outlined(draw, at, text, color, Config.MeterTextOutline, Config.MeterTextOutlineWidth, Config.MeterTextOutlineColor);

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

    public void Dispose()
    {
        client.Dispose();
    }
}
