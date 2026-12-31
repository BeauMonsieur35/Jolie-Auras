using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.GameFonts;
using Dalamud.Interface.ManagedFontAtlas;
using Dalamud.Interface.Utility;

namespace JolieAuras;

// Fenêtre de réglages : menu à gauche, une page par sujet, recherche. L'ancienne présentation reste dans SettingsWindow.cs.
public sealed partial class SettingsWindow
{
    // Within : page rangée dans une autre, choisie en haut de celle-ci au lieu du menu.
    private sealed record PageInfo(string Group, string Name, string[] Tabs, Action<int> Draw, Func<bool>? On = null, Action<bool>? SetOn = null, string Within = "");

    private const string AllFramesPage = "Tous les cadres";
    // Page ouverte la dernière fois dans chaque page qui en range d'autres.
    private readonly Dictionary<string, int> innerPages = new();

    private static readonly string[] NoTabs = Array.Empty<string>();
    private PageInfo[]? pageList;
    private int page;
    private readonly Dictionary<string, int> pageTabs = new();
    private string settingSearch = string.Empty;
    private bool touched; // un réglage a changé pendant cette image
    private bool scrollTop;
    private readonly IFontHandle titleFont = MakeFont(TitleSize, true);
    private readonly IFontHandle headFont = MakeFont(Ui.HeadSize, true);
    private readonly IFontHandle smallFont = MakeFont(16);
    private readonly Fonts previewFonts = new();

    // Activer un module cache toujours l'élément du jeu qu'il remplace ; on peut le remontrer ensuite.
    private PageInfo[] Pages => pageList ??= new PageInfo[]
    {
        new("Affichage", "Icônes", new[] { "Groupe", "Conditions", "Toutes les icônes" }, DrawIconPage),
        new("Affichage", "Jauges de job", new[] { "Jauge", "Couleurs" }, DrawBarPage),
        new("Affichage", "Incantation", new[] { "Joueur", "Cible" }, t => DrawTimerPage(CastOf(t)), () => CastOf(CastTab).Enabled, v => (CastOf(CastTab).Enabled, CastOf(CastTab).HideGame) = (v, v || CastOf(CastTab).HideGame)),
        new("Affichage", "GCD", NoTabs, _ => DrawTimerPage(Config.GcdBar), () => Config.GcdBar.Enabled, v => Config.GcdBar.Enabled = v),
        new("Affichage", "Sort prêt", NoTabs, _ => DrawSpellReadyPage(), () => Config.SpellReady.Enabled, v => Config.SpellReady.Enabled = v),
        new("Affichage", "Potion de combat", new[] { "Icône", "Conditions" }, DrawPotionPage, () => Config.Potion?.Enabled ?? false, v => plugin.PotionGroup.Enabled = v),
        new("Cadres", AllFramesPage, NoTabs, _ => DrawSharedFrames()),
        new("Cadres", "Joueur", FrameTabs, t => DrawFramePage(Config.PlayerFrame, t), () => Config.PlayerFrame.Enabled, v => (Config.PlayerFrame.Enabled, Config.PlayerFrame.HideGame) = (v, v || Config.PlayerFrame.HideGame), AllFramesPage),
        new("Cadres", "Cible", FrameTabs, t => DrawFramePage(Config.TargetFrame, t), () => Config.TargetFrame.Enabled, v => (Config.TargetFrame.Enabled, Config.TargetFrame.HideGame) = (v, v || Config.TargetFrame.HideGame), AllFramesPage),
        new("Cadres", "Cible de la cible", FrameTabs, t => DrawFramePage(Config.TargetTargetFrame, t), () => Config.TargetTargetFrame.Enabled, v => (Config.TargetTargetFrame.Enabled, Config.TargetTargetFrame.HideGame) = (v, v || Config.TargetTargetFrame.HideGame), AllFramesPage),
        new("Cadres", "Groupe", FrameTabs, t => DrawFramePage(Config.PartyFrames, t), () => Config.PartyFrames.Enabled, v => (Config.PartyFrames.Enabled, Config.PartyFrames.HideGame) = (v, v || Config.PartyFrames.HideGame), AllFramesPage),
        new("Cadres", "Alliance 1", FrameTabs, t => DrawFramePage(Config.AllianceOne, t), () => Config.AllianceOne.Enabled, v => (Config.AllianceOne.Enabled, Config.AllianceOne.HideGame) = (v, v || Config.AllianceOne.HideGame), AllFramesPage),
        new("Cadres", "Alliance 2", FrameTabs, t => DrawFramePage(Config.AllianceTwo, t), () => Config.AllianceTwo.Enabled, v => (Config.AllianceTwo.Enabled, Config.AllianceTwo.HideGame) = (v, v || Config.AllianceTwo.HideGame), AllFramesPage),
        new("Cadres", "Focalisation", FrameTabs, t => DrawFramePage(Config.FocusFrame, t), () => Config.FocusFrame.Enabled, v => (Config.FocusFrame.Enabled, Config.FocusFrame.HideGame) = (v, v || Config.FocusFrame.HideGame), AllFramesPage),
        new("Cadres", "Liste d'inimitié", EnemyTabs, DrawEnemyPage, () => Config.EnemyList.Enabled, v => (Config.EnemyList.Enabled, Config.EnemyList.HideGame) = (v, v || Config.EnemyList.HideGame)),
        new("Cadres", "Buffs et débuffs", AuraTabs, DrawAuraPage, () => Config.Auras.Enabled, v => (Config.Auras.Enabled, Config.Auras.HideGame) = (v, v || Config.Auras.HideGame)),
        new("Cadres", "Cooldown tracker", NoTabs, _ => DrawTrackerPage(), () => Config.Cooldowns.Enabled, v => Config.Cooldowns.Enabled = v),
        new("Interface", "Quêtes", NoTabs, _ => DrawQuestPage()),
        new("Interface", JobPage, NoTabs, _ => DrawJobRoll()),
        new("Interface", "Curseur", NoTabs, _ => DrawCursorPage(), () => Config.CursorRing, v => Config.CursorRing = v),
        new("Interface", "Nameplates", new[] { "Barre", "Couleurs", "Distance", "Textes", "Effets", "Incantation" }, DrawPlatePage, () => Config.Nameplates.Enabled, v => Config.Nameplates.Enabled = v),
        new("Interface", "Noms", new[] { "Qui", "Textes", "Barre de vie" }, DrawPeoplePage, () => Config.People.Enabled, v => Config.People.Enabled = v),
        new("Interface", "Barre d'expérience", NoTabs, _ => DrawExpPage(), () => Config.ExpBar.Enabled, v => (Config.ExpBar.Enabled, Config.ExpBar.HideGame) = (v, v || Config.ExpBar.HideGame)),
        new("Combat", "Journal", NoTabs, _ => DrawMeterPage(), () => Config.MeterEnabled, v => Config.MeterEnabled = v),
        new("Combat", "Textes flottants", new[] { "Dégâts", "Soins", "Apparence", "Cacher du jeu" }, DrawFlyPage, () => Config.FlyEnabled, v => Config.FlyEnabled = v),
        new("Combat", "Rappels", NoTabs, _ => DrawReminderPage()),
        new("Combat", "Chronologie des boss", new[] { "Chronologie", "Sons de la honte" }, t => { if (t == 1) DrawDodgePage(); else DrawBossPage(); },
            () => ShameTab ? Config.DodgeSound.Enabled : Config.BossBars.Enabled, v => { if (ShameTab) Config.DodgeSound.Enabled = v; else Config.BossBars.Enabled = v; }),
        // Nouveaux modules : catégorie « Expérimental », à créer ici, tant qu'ils ne sont pas validés.
        new("Expérimental", "Barre de boss", new[] { "Barre", "Textes", "Incantation", "Puissance" }, DrawBossLifePage, () => Config.BossLife.Enabled, v => Config.BossLife.Enabled = v),
        new("Expérimental", "Barres d'info", NoTabs, _ => DrawInfoPage(), () => Config.InfoBars.Enabled, SwitchInfoBars),
        new("Réglages", "Surbrillance joueur", NoTabs, _ => DrawSelfGlowPage(), () => Config.SelfGlow.Enabled, v => Config.SelfGlow.Enabled = v),
        new("Réglages", "Messages du jeu", NoTabs, _ => DrawMessagesPage(), () => Config.Messages.Enabled, v => Config.Messages.Enabled = v),
        new("Réglages", "Masquer l'interface", NoTabs, _ => DrawGameBarsPage()),
        new("Réglages", "Frost UI", NoTabs, _ => FrostInstaller.Draw()),
        new("Réglages", "Général", NoTabs, _ => DrawGeneralPage()),
        new("Réglages", "Profils", NoTabs, _ => DrawProfilePage()),
    };

    // L'interrupteur des pages « Incantation » et « Chronologie des boss » est celui de l'onglet ouvert.
    private bool ShameTab => pageTabs.GetValueOrDefault("Chronologie des boss") == 1;
    private int CastTab => pageTabs.GetValueOrDefault("Incantation");
    private TimerBarConfig CastOf(int tab) => tab == 1 ? Config.TargetCast : Config.CastBar;

    private int TabOf(PageInfo info) => Math.Clamp(pageTabs.GetValueOrDefault(info.Name), 0, Math.Max(0, info.Tabs.Length - 1));

    private void DrawSettingsWindow()
    {
        var scale = ImGuiHelpers.GlobalScale;

        // Un clic sur la poignée d'un groupe amène sur la page des icônes.
        if (focused != null) { page = 0; pageTabs[Pages[0].Name] = 0; settingSearch = string.Empty; }

        Ui.PushStyle();
        Ui.PushFields();
        ImGui.PushStyleVar(ImGuiStyleVar.ItemSpacing, new Vector2(8, 4) * scale);
        ImGui.SetNextWindowSize(new Vector2(1160, 800) * scale, ImGuiCond.FirstUseEver);
        if (bringUp) { ImGui.SetNextWindowFocus(); bringUp = false; }
        ImGui.SetNextWindowSizeConstraints(new Vector2(820, 420) * scale, new Vector2(4000, 4000));
        ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, Vector2.Zero);
        var shown = ImGui.Begin("Jolie-Auras###jolieaurasettings3", ref IsOpen, ImGuiWindowFlags.NoTitleBar | ImGuiWindowFlags.NoScrollbar | ImGuiWindowFlags.NoScrollWithMouse | ImGuiWindowFlags.NoCollapse);
        ImGui.PopStyleVar();
        Escape.Watch("###jolieaurasettings3", () => IsOpen = false);
        var (windowAt, windowSize) = (ImGui.GetWindowPos(), ImGui.GetWindowSize());
        if (shown)
        {
            Ui.Strip();
            var top = MathF.Round(48 * scale);
            var side = MathF.Round(186 * scale);
            DrawTopBar(top);

            var size = ImGui.GetWindowSize();

            ImGui.PushStyleColor(ImGuiCol.ChildBg, Vector4.Zero);
            ImGui.SetCursorPos(new Vector2(1, top + 1));
            if (ImGui.BeginChild("menu", new Vector2(side - 2, size.Y - top - 2))) DrawMenu(scale);
            ImGui.EndChild();

            ImGui.SetCursorPos(new Vector2(side + 1, top + 1));
            ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, new Vector2(16, 12) * scale);
            var visible = ImGui.BeginChild("page", new Vector2(size.X - side - 2, size.Y - top - 2), false, ImGuiWindowFlags.AlwaysUseWindowPadding);
            ImGui.PopStyleVar();
            if (visible)
            {
                if (scrollTop) { ImGui.SetScrollY(0); scrollTop = false; }
                Ui.Right = ImGui.GetWindowPos().X + ImGui.GetWindowContentRegionMax().X;
                if (settingSearch.Trim().Length > 0) DrawFound();
                else DrawPage();
            }

            ImGui.EndChild();
            ImGui.PopStyleColor();
        }

        ImGui.End();
        if (shown && Pages[page].Name == "Nameplates" && settingSearch.Trim().Length == 0) DrawPlatePanel(windowAt, windowSize);
        ImGui.PopStyleVar();
        Ui.PopFields();
        Ui.PopStyle();
        focused = null;

        // Ajouts et retraits de groupes, de barres ou d'icônes : après le dessin, les listes étaient en cours de lecture.
        if (later != null) { later(); later = null; touched = true; }
        if (!touched) return;
        touched = false;
        plugin.SaveSoon();
    }

    private void DrawTopBar(float height)
    {
        var scale = ImGuiHelpers.GlobalScale;
        var at = ImGui.GetWindowPos();
        var width = ImGui.GetWindowSize().X;
        var frame = ImGui.GetFrameHeight();
        var y = MathF.Round((height - frame) / 2);

        // Sans barre de titre, c'est ce bandeau qui déplace la fenêtre.
        ImGui.SetCursorPos(Vector2.Zero);
        ImGui.InvisibleButton("##deplacer", new Vector2(width, height));
        ImGui.SetItemAllowOverlap();
        if (ImGui.IsItemActive() && ImGui.IsMouseDragging(ImGuiMouseButton.Left)) ImGui.SetWindowPos(at + ImGui.GetIO().MouseDelta);
        // Le mog du plugin, à cheval sur l'angle de la fenêtre, puis son nom.
        var draw = ImGui.GetWindowDrawList();
        var side = MathF.Round(76 * scale);
        var head = at - new Vector2(MathF.Round(22 * scale), MathF.Round(24 * scale));
        if (Mog("mog_grand") is { } mog)
        {
            // Il dépasse de la fenêtre : sans cela, il serait coupé à son bord.
            draw.PushClipRectFullScreen();
            draw.AddImage(mog, head, head + new Vector2(side));
            draw.PopClipRect();
        }

        using (Fonts.Push(titleFont, TitleSize * ImGuiHelpers.GlobalScale))
            draw.AddText(at + new Vector2(56 * scale, (height - ImGui.GetFontSize()) / 2), ImGui.GetColorU32(Ui.Cream), "Jolie-Auras");

        var x = width - frame - 10 * scale;
        ImGui.SetCursorPos(new Vector2(x, y));
        if (CloseCross(frame)) IsOpen = false;

        ImGui.SetCursorScreenPos(new Vector2(at.X, at.Y + (height - frame) / 2));
        Ui.Right = at.X + x - 12 * scale;
        Ui.Row("##haut");
        var locked = Config.Locked;
        if (Ui.Switch(ref locked)) { Config.Locked = locked; touched = true; }
        Ui.Word("Verrouiller", ImGui.GetStyle().Colors[(int)ImGuiCol.Text]);
        Ui.Search(ref settingSearch, "Chercher un réglage", 250 * scale);
        ImGui.PopID();
    }

    // Tête de mog sur fond transparent, une fois chargée.
    internal static ImTextureID? Mog(string name = "mog") => Plugin.Textures.GetFromManifestResource(typeof(SettingsWindow).Assembly, $"JolieAuras.images.{name}.png").GetWrapOrDefault()?.Handle;

    private static bool CloseCross(float side)
    {
        var at = ImGui.GetCursorScreenPos();
        var pressed = ImGui.InvisibleButton("##fermer", new Vector2(side));
        var ink = ImGui.GetColorU32(ImGui.IsItemHovered() ? Vector4.One : Ui.Muted);
        var middle = at + new Vector2(side / 2);
        var arm = side * 0.2f;
        var draw = ImGui.GetWindowDrawList();
        draw.AddLine(middle - new Vector2(arm), middle + new Vector2(arm), ink, 1.6f);
        draw.AddLine(middle + new Vector2(-arm, arm), middle + new Vector2(arm, -arm), ink, 1.6f);
        return pressed;
    }

    private void DrawMenu(float scale)
    {
        var width = ImGui.GetContentRegionAvail().X;
        var high = MathF.Round(ImGui.GetFontSize() * 1.6f);
        var draw = ImGui.GetWindowDrawList();
        var group = string.Empty;
        ImGui.PushStyleVar(ImGuiStyleVar.ItemSpacing, Vector2.Zero);
        for (var i = 0; i < Pages.Length; i++)
        {
            var info = Pages[i];
            if (info.Within.Length > 0) continue;
            if (info.Group != group)
            {
                group = info.Group;
                // Titre de catégorie : en couleur et souligné, pour ne pas le confondre avec un module désactivé (grisé).
                ImGui.Dummy(new Vector2(1, (i == 0 ? 8 : 14) * scale));
                var title = ImGui.GetCursorScreenPos() + new Vector2(14 * scale, 0);
                using (Ui.Heading())
                {
                    var size = ImGui.CalcTextSize(group);
                    var line = MathF.Round(title.Y + size.Y + 1 * scale);
                    draw.AddText(title, ImGui.GetColorU32(Ui.Gold), group);
                    draw.AddLine(new Vector2(title.X, line), new Vector2(title.X + size.X, line), ImGui.GetColorU32(Ui.Gold with { W = 0.75f }), MathF.Max(1, MathF.Round(1.5f * scale)));
                }

                ImGui.Dummy(new Vector2(1, ImGui.GetFontSize() + 9 * scale));
            }

            var at = ImGui.GetCursorScreenPos();
            if (ImGui.InvisibleButton("##page" + i, new Vector2(width, high))) { page = innerPages.GetValueOrDefault(info.Name, i); settingSearch = string.Empty; scrollTop = true; }
            var hot = ImGui.IsItemHovered();
            var on = (i == page || Pages[Math.Clamp(page, 0, Pages.Length - 1)].Within == info.Name) && settingSearch.Trim().Length == 0;
            // Module désactivé : son nom est grisé.
            var off = info.On != null && !info.On();
            if (on || hot) draw.AddRectFilled(at, at + new Vector2(width - 4 * scale, high), ImGui.GetColorU32(Ui.Night(on ? 0.15f : 0.1f)), 8 * scale, ImDrawFlags.RoundCornersRight);
            if (on) draw.AddRectFilled(at, at + new Vector2(MathF.Round(3 * scale), high), ImGui.GetColorU32(Ui.Gold));
            draw.AddText(at + new Vector2(14 * scale, (high - ImGui.GetFontSize()) / 2), ImGui.GetColorU32(on ? Ui.Gold : off ? Ui.Dim : Ui.Cream), info.Name);
        }

        ImGui.PopStyleVar();
    }

    // Boutons du haut : la page elle-même (réglages communs), puis celles qu'elle range. Un module désactivé est grisé.
    private void InnerPages()
    {
        var parent = Pages[page].Within.Length > 0 ? Pages[page].Within : Pages[page].Name;
        if (!Pages.Any(p => p.Within == parent)) return;
        innerPages[parent] = page;
        var scale = ImGuiHelpers.GlobalScale;
        var (high, pad, gap) = (ImGui.GetFrameHeight(), MathF.Round(11 * scale), MathF.Round(7 * scale));
        var start = ImGui.GetCursorScreenPos();
        var at = start;
        var draw = ImGui.GetWindowDrawList();
        for (var i = 0; i < Pages.Length; i++)
        {
            var info = Pages[i];
            if (info.Name != parent && info.Within != parent) continue;
            var label = info.Name == parent ? "Réglages communs" : info.Name;
            var text = ImGui.CalcTextSize(label);
            var size = new Vector2(text.X + pad * 2, high);
            if (at.X > start.X && at.X + size.X > Ui.Right) at = new Vector2(start.X, at.Y + high + gap);
            ImGui.SetCursorScreenPos(at);
            if (ImGui.InvisibleButton("##interne" + i, size) && i != page) { page = i; innerPages[parent] = i; scrollTop = true; }
            var on = i == page;
            var off = info.On != null && !info.On();
            draw.AddRectFilled(at, at + size, ImGui.GetColorU32(on ? Ui.Gold : Ui.Night(ImGui.IsItemHovered() ? 0.21f : 0.155f)), 7 * scale);
            draw.AddText(at + (size - text) / 2, ImGui.GetColorU32(on ? Ui.Night(0.1f) : off ? Ui.Dim : Ui.Cream), label);
            at.X += size.X + gap;
        }

        ImGui.SetCursorScreenPos(new Vector2(start.X, at.Y));
        ImGui.Dummy(new Vector2(1, high + MathF.Round(8 * scale)));
    }

    private void DrawPage()
    {
        page = Math.Clamp(page, 0, Pages.Length - 1);
        InnerPages();
        var info = Pages[page];
        var tab = TabOf(info);
        var before = tab;
        var on = info.On?.Invoke() ?? false;
        if (Ui.Head(info.Name, Fonts.Push(titleFont, TitleSize * ImGuiHelpers.GlobalScale), ref on, info.On != null, info.Tabs, ref tab)) { info.SetOn!(on); touched = true; }
        if (tab != before) { pageTabs[info.Name] = tab; scrollTop = true; }
        Ui.Page = info.Name;
        Ui.PageTab = tab;
        ImGui.PushID(info.Name + tab);
        info.Draw(tab);
        ImGui.PopID();
    }

    // --- Recherche : toutes les pages sont dessinées une fois hors de vue pour relever le nom des réglages.
    private void Collect()
    {
        Ui.Places.Clear();
        Ui.Collecting = true;
        var right = Ui.Right;
        var at = ImGui.GetCursorPos();
        if (ImGui.BeginChild("releve", new Vector2(4), false, ImGuiWindowFlags.NoInputs | ImGuiWindowFlags.NoScrollbar))
            foreach (var info in Pages)
                for (var tab = 0; tab < Math.Max(1, info.Tabs.Length); tab++)
                {
                    Ui.Page = info.Name;
                    Ui.PageTab = tab;
                    Ui.Places.Add(new Ui.Place(info.Tabs.Length > 0 ? $"{info.Name}, {info.Tabs[tab]}" : info.Name, info.Name, tab, string.Empty));
                    ImGui.SetCursorPos(Vector2.Zero);
                    Ui.Right = ImGui.GetCursorScreenPos().X + 1200;
                    ImGui.PushID(info.Name + tab);
                    info.Draw(tab);
                    ImGui.PopID();
                }

        ImGui.EndChild();
        ImGui.SetCursorPos(at);
        Ui.Right = right;
        Ui.Collecting = false;
    }

    private string collectedFor = string.Empty;

    private void DrawFound()
    {
        var text = settingSearch.Trim();
        if (collectedFor.Length == 0 || !text.StartsWith(collectedFor, StringComparison.OrdinalIgnoreCase)) Collect();
        collectedFor = text;
        var words = text.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var results = Ui.Places.Where(p => words.All(w => GameData.Found(p.Label, w) || GameData.Found(p.Page, w))).Distinct().Take(60).ToList();
        if (results.Count == 0) { Ui.Note("Aucun réglage trouvé."); return; }
        var high = ImGui.GetFrameHeight() + 4;
        var draw = ImGui.GetWindowDrawList();
        for (var i = 0; i < results.Count; i++)
        {
            var place = results[i];
            var info = Pages.First(p => p.Name == place.Page);
            var at = ImGui.GetCursorScreenPos();
            var width = Ui.Right - at.X;
            var pressed = ImGui.InvisibleButton("##resultat" + i, new Vector2(width, high));
            draw.AddRectFilled(at, at + new Vector2(width, high), ImGui.GetColorU32(new Vector4(1, 1, 1, ImGui.IsItemHovered() ? 0.09f : 0.03f)));
            var y = (high - ImGui.GetFontSize()) / 2;
            draw.AddText(at + new Vector2(12, y), ImGui.GetColorU32(ImGuiCol.Text), place.Label);
            var where = info.Tabs.Length > 0 ? $"{info.Name}, {info.Tabs[place.Tab]}" : info.Name;
            if (where != place.Label) draw.AddText(at + new Vector2(width - 12 - ImGui.CalcTextSize(where).X, y), ImGui.GetColorU32(Ui.Muted), where);
            if (!pressed) continue;
            page = Array.IndexOf(Pages, info);
            pageTabs[info.Name] = place.Tab;
            settingSearch = collectedFor = string.Empty;
            scrollTop = true;
            Ui.ShowPlace(place);
            return;
        }
    }

    // --- Lignes : la valeur est lue, puis rendue à la configuration quand elle change.
    private void Num(string label, int value, int min, int max, Action<int> set, string help = "", string format = "%d")
    {
        if (!Ui.Number(label, ref value, min, max, help, format)) return;
        set(Math.Clamp(value, min, max));
        touched = true;
    }

    private void Tog(string label, bool on, Action<bool> set, string help = "")
    {
        if (!Ui.Toggle(label, ref on, help)) return;
        set(on);
        touched = true;
    }

    // Carte avec interrupteur : son contenu ne se montre que lorsqu'elle est active.
    private bool TogCard(string title, bool on, Action<bool> set, string help = "")
    {
        if (Ui.Card(title, ref on, help)) { set(on); touched = true; }
        return on || Ui.Collecting;
    }

    private void Pick(string label, string[] names, int value, Action<int> set, string help = "")
    {
        value = Math.Clamp(value, 0, names.Length - 1);
        Ui.Row(label, help);
        Choice(names, value, set);
        Ui.EndRow();
    }

    private void Choice(string[] names, int value, Action<int> set, float width = 0, string id = "liste") => Ui.List(names[Math.Clamp(value, 0, names.Length - 1)], () =>
    {
        for (var i = 0; i < names.Length; i++)
            if (ImGui.Selectable($"{names[i]}##{i}", i == value)) { set(i); touched = true; }
    }, width, id);

    private void Seg(string label, string[] names, int value, Action<int> set, string help = "")
    {
        Ui.Row(label, help);
        if (Ui.Segments(ref value, names)) { set(value); touched = true; }
        Ui.EndRow();
    }

    // Couleurs d'un même sujet sur une seule ligne.
    private void Tints(string label, string help, params (string Name, Vector4 Value, Action<Vector4> Set)[] colors)
    {
        Ui.Row(label, help);
        Ui.NoSwitch();
        for (var i = colors.Length - 1; i >= 0; i--) Tint(colors[i].Value, colors[i].Set, "c" + i, colors[i].Name);
        Ui.EndRow();
    }

    private void One(string label, Vector4 value, Action<Vector4> set, string help = "") => Tints(label, help, (string.Empty, value, set));

    private void Tint(Vector4 value, Action<Vector4> set, string id = "couleur", string name = "")
    {
        if (!Ui.Swatch(ref value, id, name)) return;
        set(value);
        touched = true;
    }

    // Temps qui change de couleur juste avant la fin d'un effet.
    private void EndingRow(int seconds, Action<int> set, Vector4 color, Action<Vector4> setColor)
    {
        Ui.Row("Bientôt fini sous");
        Ui.NoSwitch();
        Tint(color, setColor);
        if (Ui.Box(ref seconds, 0, 30, "%d s")) { set(seconds); touched = true; }
        Ui.EndRow();
    }

    // Une couleur qui s'active.
    private void TogTint(string label, bool on, Action<bool> set, Vector4 color, Action<Vector4> setColor, string help = "")
    {
        Ui.Row(label, help);
        if (Ui.Switch(ref on)) { set(on); touched = true; }
        Tint(color, setColor);
        Ui.EndRow();
    }

    // Bordure ou trait : épaisseur, couleur et interrupteur sur la même ligne.
    private void Edge(string label, bool? on, Action<bool>? set, int width, int max, Action<int> setWidth, Vector4 color, Action<Vector4> setColor, string help = "")
    {
        Ui.Row(label, help);
        if (on is { } active && Ui.Switch(ref active)) { set!(active); touched = true; }
        Tint(color, setColor);
        if (Ui.Box(ref width, 1, max)) { setWidth(width); touched = true; }
        Ui.EndRow();
    }

    private void Edge(string label, bool? on, Action<bool>? set, float width, float max, Action<float> setWidth, Vector4 color, Action<Vector4> setColor)
    {
        Ui.Row(label);
        if (on is { } active && Ui.Switch(ref active)) { set!(active); touched = true; }
        Tint(color, setColor);
        if (Ui.Box(ref width, 1, max, "%.1f", 0.1f)) { setWidth(width); touched = true; }
        Ui.EndRow();
    }

    private void Texture(string current, Action<string> set, string label = "Texture")
    {
        Ui.Row(label);
        Ui.List(current.Length == 0 ? "Unie" : current.Replace("perso:", string.Empty), () =>
        {
            void One(string shown, string value)
            {
                if (!ImGui.Selectable(shown, current == value)) return;
                set(value);
                touched = true;
            }

            One("Unie", string.Empty);
            foreach (var t in BarsOverlay.Textures) One(t, t);
            foreach (var own in BarsOverlay.CustomTextures()) One($"{own} (perso)", "perso:" + own);
            ImGui.Separator();
            if (!ImGui.Selectable("Ajouter mes images PNG...")) return;
            try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(BarsOverlay.CustomFolder) { UseShellExecute = true }); } catch { }
        });
        Ui.EndRow();
    }

    // Remet en ordre une liste après un clic sur les flèches ou la croix (0 : retirer).
    private void Reorder<T>(List<T> list, (int At, int Move)? edit)
    {
        if (edit is not { } e) return;
        var item = list[e.At];
        list.RemoveAt(e.At);
        if (e.Move != 0) list.Insert(Math.Clamp(e.At + e.Move, 0, list.Count), item);
        touched = true;
    }

    // --- Style d'un texte : la même petite fenêtre pour tous les textes du plugin.
    private sealed class TextLook
    {
        public string Font = string.Empty;
        public bool OwnFont = true, OwnSize = true, OwnColor = true, OwnOutline = true, DalamudFont, Percent, Place = true;
        public int Size, Min = 8, Max = 80;
        public Vector4 Color;
        public bool Outline;
        public Vector4 OutlineColor;
        public int OutlineWidth = 1;
        public int X, Y, ReachX = 40, ReachY = 40;
        // Police et couleur remises par « Par défaut » (vide : pas de bouton).
        public string BaseFont = string.Empty;
        public Vector4 BaseColor = Vector4.One;
        public bool Reset;
    }

    private const string SameFont = "Celle des réglages";

    private static string FontLabel(string font) =>
        font.Length == 0 ? SameFont : (Fonts.Choices.FirstOrDefault(c => c.Name == font).Label ?? font).Split(" (")[0];

    // Bouton dans une ligne ; vrai quand le style a changé.
    private bool Style(TextLook look, string id = "style")
    {
        ImGui.PushID(id);
        if (Ui.Pill($"{(look.OwnFont ? FontLabel(look.Font) : "Taille")}{(look.OwnSize ? $" {look.Size}{(look.Percent ? " %" : string.Empty)}" : string.Empty)}")) ImGui.OpenPopup("style");
        var changed = false;
        ImGui.PushStyleColor(ImGuiCol.Border, Ui.Gold with { W = 0.7f });
        var open = ImGui.BeginPopup("style");
        ImGui.PopStyleColor();
        if (open)
        {
            var kept = Ui.Keep();
            var left = ImGui.GetCursorScreenPos().X;
            Ui.Right = left + ImGui.GetFontSize() * 20;
            if (look.OwnFont)
            {
                Ui.Row("Police");
                Ui.List(FontLabel(look.Font), () =>
                {
                    if (look.DalamudFont && ImGui.Selectable(SameFont, look.Font.Length == 0)) { look.Font = string.Empty; changed = true; }
                    foreach (var (name, label) in Fonts.Choices)
                        if (ImGui.Selectable(label, name == look.Font)) { look.Font = name; changed = true; }
                });
                Ui.EndRow();
            }

            if (look.OwnSize) changed |= Ui.Number("Taille", ref look.Size, look.Min, look.Max, string.Empty, look.Percent ? "%d %%" : "%d");
            if (look.OwnColor)
            {
                Ui.Row("Couleur");
                Ui.NoSwitch();
                changed |= Ui.Swatch(ref look.Color);
                Ui.EndRow();
            }

            if (look.OwnOutline)
            {
                Ui.Row("Contour");
                changed |= Ui.Switch(ref look.Outline);
                changed |= Ui.Swatch(ref look.OutlineColor);
                changed |= Ui.Box(ref look.OutlineWidth, 1, 4);
                Ui.EndRow();
            }

            if (look.Place)
            {
                changed |= Ui.Number("Décalage X", ref look.X, -look.ReachX, look.ReachX);
                var rise = -look.Y;
                if (Ui.Number("Décalage Y", ref rise, -look.ReachY, look.ReachY)) { look.Y = -rise; changed = true; }
            }

            Sample(look, left);
            if (look.Font == Fonts.Expressway) ExpresswayFile();
            if (look.BaseFont.Length > 0 && ImGui.Button("Police et couleur par défaut"))
            {
                look.Font = look.BaseFont;
                look.Color = look.BaseColor;
                look.Reset = true;
                changed = true;
            }

            Ui.Return(kept);
            ImGui.EndPopup();
        }

        ImGui.PopID();
        if (changed) touched = true;
        return changed;
    }

    // Aperçu du texte sur un fond de paysage.
    private void Sample(TextLook look, float left)
    {
        var at = ImGui.GetCursorScreenPos();
        var size = new Vector2(Ui.Right - left, ImGui.GetFontSize() * 3);
        var draw = ImGui.GetWindowDrawList();
        draw.AddRectFilled(at, at + size, ImGui.GetColorU32(new Vector4(0.42f, 0.44f, 0.36f, 1f)));
        var pixels = Math.Clamp(look.Percent ? 24f * look.Size / 100 : look.Size * ImGuiHelpers.GlobalScale, 8, 80);
        using (look.OwnFont && look.Font.Length > 0 ? previewFonts.Push(look.Font, GameFontFamily.Axis, pixels, Config.ExpresswayPath) : look.OwnFont ? Fonts.Stretch(settingsFont, pixels) : null)
        {
            const string text = "Exemple 12,3";
            var from = at + (size - ImGui.CalcTextSize(text)) / 2;
            from = new Vector2(MathF.Round(from.X), MathF.Round(from.Y));
            draw.PushClipRect(at, at + size, true);
            if (look.Outline)
                for (var dx = -look.OutlineWidth; dx <= look.OutlineWidth; dx++)
                    for (var dy = -look.OutlineWidth; dy <= look.OutlineWidth; dy++)
                        if (dx != 0 || dy != 0) draw.AddText(from + new Vector2(dx, dy), ImGui.GetColorU32(look.OutlineColor), text);
            draw.AddText(from, ImGui.GetColorU32(look.Color), text);
            draw.PopClipRect();
        }

        ImGui.Dummy(size);
    }

    private void ExpresswayFile()
    {
        if (Fonts.FindExpressway(Config.ExpresswayPath) == null) Ui.Note("Expressway n'est pas sur ton PC : Overpass, une police libre très proche, la remplace.");
        var path = Config.ExpresswayPath;
        if (Ui.Input("Fichier", ref path, "Trouvé tout seul", 260, "Chemin du fichier Expressway, seulement si le plugin ne le trouve pas.")) { Config.ExpresswayPath = path; touched = true; }
    }

    private bool Style(CdText text, int reachX = 40, int reachY = 0, string id = "style")
    {
        var look = new TextLook
        {
            Font = text.Font, Size = text.Points, Color = text.Color, Outline = text.Outline, OutlineColor = text.OutlineColor, OutlineWidth = text.OutlineWidth,
            X = text.X, Y = text.Y, ReachX = reachX, ReachY = reachY > 0 ? reachY : reachX, Place = reachX > 0,
        };
        if (!Style(look, id)) return false;
        (text.Font, text.Points, text.Color, text.X, text.Y) = (look.Font, look.Size, look.Color, look.X, look.Y);
        (text.Outline, text.OutlineColor, text.OutlineWidth) = (look.Outline, look.OutlineColor, look.OutlineWidth);
        return true;
    }

    // Ligne de texte complète : interrupteur, style, et place si besoin.
    private bool TextRow(string label, bool? on, Action<bool>? set, TextLook look, string help = "", Align? align = null, Action<Align>? setAlign = null)
    {
        Ui.Row(label, help);
        if (on is not { } active) Ui.NoSwitch();
        else if (Ui.Switch(ref active)) { set!(active); touched = true; }
        if (align != null) Ui.PillWidth = 7.4f;
        var changed = Style(look);
        Ui.PillWidth = 9;
        if (align is { } a) AlignSegments(a, setAlign!);
        Ui.EndRow();
        return changed;
    }

    private void TextRow(string label, bool? on, Action<bool>? set, CdText text, int reach = 40, int reachY = 0, Align? align = null, Action<Align>? setAlign = null)
    {
        Ui.Row(label);
        if (on is not { } active) Ui.NoSwitch();
        else if (Ui.Switch(ref active)) { set!(active); touched = true; }
        if (align != null) Ui.PillWidth = 7.4f;
        Style(text, reach, reachY);
        Ui.PillWidth = 9;
        if (align is { } a) AlignSegments(a, setAlign!);
        Ui.EndRow();
    }

    private static readonly string[] ShortAligns = { "G", "C", "D" };

    private void AlignSegments(Align align, Action<Align> set)
    {
        var at = Math.Max(0, Array.IndexOf(CdAlignValues, align));
        if (!Ui.Segments(ref at, ShortAligns, ImGui.GetFontSize() * 4.4f, "place")) return;
        set(CdAlignValues[at]);
        touched = true;
    }
}
