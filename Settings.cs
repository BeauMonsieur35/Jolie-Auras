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
    private sealed record PageInfo(string Group, string Name, string[] Tabs, Action<int> Draw, Func<bool>? On = null, Action<bool>? SetOn = null, string Within = "", Func<bool>? Any = null);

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
        new("Mon job", ScenePage, new[] { "Groupe", "Conditions", "Toutes les icônes" }, DrawIconPage),
        new("Mon job", BarPage, new[] { "Jauge", "Couleurs" }, DrawBarPage, Within: ScenePage),
        new("Mon job", TimerPage, new[] { "Incantation", "Incantation de la cible", "GCD" }, t => DrawTimerPage(TimerOf(t)), () => TimerOf(TimerTab).Enabled, SwitchTimer,
            Any: () => Config.CastBar.Enabled || Config.TargetCast.Enabled || Config.GcdBar.Enabled),
        new("Mon job", ReadyPage, new[] { "Sort prêt", "Dernier sort" }, t => { if (t == 1) DrawLastCastPage(); else DrawSpellReadyPage(); },
            () => LastCastTab ? Config.LastCast.Enabled : Config.SpellReady.Enabled, v => { if (LastCastTab) Config.LastCast.Enabled = v; else Config.SpellReady.Enabled = v; },
            Any: () => Config.SpellReady.Enabled || Config.LastCast.Enabled),
        new("Mon job", "Potion de combat", new[] { "Icône", "Conditions" }, DrawPotionPage, () => Config.Potion?.Enabled ?? false, v => plugin.PotionGroup.Enabled = v),
        new("Mon job", "Rappels", NoTabs, _ => DrawReminderPage()),
        new("Cadres et noms", AllFramesPage, NoTabs, _ => DrawSharedFrames()),
        new("Cadres et noms", "Joueur", FrameTabs, t => DrawFramePage(Config.PlayerFrame, t), () => Config.PlayerFrame.Enabled, v => (Config.PlayerFrame.Enabled, Config.PlayerFrame.HideGame) = (v, v || Config.PlayerFrame.HideGame), AllFramesPage),
        new("Cadres et noms", "Cible", FrameTabs, t => DrawFramePage(Config.TargetFrame, t), () => Config.TargetFrame.Enabled, v => (Config.TargetFrame.Enabled, Config.TargetFrame.HideGame) = (v, v || Config.TargetFrame.HideGame), AllFramesPage),
        new("Cadres et noms", "Cible de la cible", FrameTabs, t => DrawFramePage(Config.TargetTargetFrame, t), () => Config.TargetTargetFrame.Enabled, v => (Config.TargetTargetFrame.Enabled, Config.TargetTargetFrame.HideGame) = (v, v || Config.TargetTargetFrame.HideGame), AllFramesPage),
        new("Cadres et noms", "Groupe", FrameTabs, t => DrawFramePage(Config.PartyFrames, t), () => Config.PartyFrames.Enabled, v => (Config.PartyFrames.Enabled, Config.PartyFrames.HideGame) = (v, v || Config.PartyFrames.HideGame), AllFramesPage),
        new("Cadres et noms", "Alliance 1", FrameTabs, t => DrawFramePage(Config.AllianceOne, t), () => Config.AllianceOne.Enabled, v => (Config.AllianceOne.Enabled, Config.AllianceOne.HideGame) = (v, v || Config.AllianceOne.HideGame), AllFramesPage),
        new("Cadres et noms", "Alliance 2", FrameTabs, t => DrawFramePage(Config.AllianceTwo, t), () => Config.AllianceTwo.Enabled, v => (Config.AllianceTwo.Enabled, Config.AllianceTwo.HideGame) = (v, v || Config.AllianceTwo.HideGame), AllFramesPage),
        new("Cadres et noms", "Focalisation", FrameTabs, t => DrawFramePage(Config.FocusFrame, t), () => Config.FocusFrame.Enabled, v => (Config.FocusFrame.Enabled, Config.FocusFrame.HideGame) = (v, v || Config.FocusFrame.HideGame), AllFramesPage),
        new("Cadres et noms", "Liste d'inimitié", EnemyTabs, DrawEnemyPage, () => Config.EnemyList.Enabled, v => (Config.EnemyList.Enabled, Config.EnemyList.HideGame) = (v, v || Config.EnemyList.HideGame)),
        new("Cadres et noms", "Buffs et débuffs", AuraTabs, DrawAuraPage, () => Config.Auras.Enabled, v => (Config.Auras.Enabled, Config.Auras.HideGame) = (v, v || Config.Auras.HideGame)),
        new("Cadres et noms", "Cooldown tracker", NoTabs, _ => DrawTrackerPage(), () => Config.Cooldowns.Enabled, v => Config.Cooldowns.Enabled = v),
        new("Cadres et noms", PlatePage, new[] { "Barre", "Couleurs", "Distance", "Textes", "Effets", "Incantation" }, DrawPlatePage, () => Config.Nameplates.Enabled, v => Config.Nameplates.Enabled = v,
            Any: () => Config.Nameplates.Enabled || Config.People.Enabled),
        new("Cadres et noms", "Noms", new[] { "Qui", "Textes", "Barre de vie" }, DrawPeoplePage, () => Config.People.Enabled, v => Config.People.Enabled = v, PlatePage),
        new("Combat", "Journal", NoTabs, _ => DrawMeterPage(), () => Config.MeterEnabled, v => Config.MeterEnabled = v),
        new("Combat", "Textes flottants", new[] { "Dégâts", "Soins", "Apparence", "Cacher du jeu" }, DrawFlyPage, () => Config.FlyEnabled, v => Config.FlyEnabled = v),
        new("Combat", "Chronologie des boss", NoTabs, _ => DrawBossPage(), () => Config.BossBars.Enabled, v => Config.BossBars.Enabled = v),
        new("Combat", ShamePage, NoTabs, _ => DrawDodgePage(), () => Config.DodgeSound.Enabled, v => Config.DodgeSound.Enabled = v),
        new("Interface", "Barre d'expérience", NoTabs, _ => DrawExpPage(), () => Config.ExpBar.Enabled, v => (Config.ExpBar.Enabled, Config.ExpBar.HideGame) = (v, v || Config.ExpBar.HideGame)),
        new("Interface", "Barres d'info", NoTabs, _ => DrawInfoPage(), () => Config.InfoBars.Enabled, SwitchInfoBars),
        new("Interface", FatePage, NoTabs, _ => DrawFatePage(), () => Config.FateList, v => Config.FateList = v),
        new("Interface", JobPage, NoTabs, _ => DrawJobRoll()),
        // Nouveaux modules : catégorie « Expérimental », à créer ici, tant qu'ils ne sont pas validés.
        new("Expérimental", ProcPage, NoTabs, _ => DrawProcPage(), () => Config.ProcAuras.Enabled, v => Config.ProcAuras.Enabled = v),
        new("Expérimental", AimedPage, NoTabs, _ => DrawAimedPage(), () => Config.AimedCasts.Enabled, v => Config.AimedCasts.Enabled = v),
        new("Expérimental", SourcePage, NoTabs, _ => DrawSourcePage(), () => Config.ItemSource.Enabled, v => Config.ItemSource.Enabled = v),
        new("Réglages", ComfortPage, NoTabs, _ => DrawComfortPage(), Within: GeneralPage),
        new("Réglages", "Messages du jeu", NoTabs, _ => DrawMessagesPage(), () => Config.Messages.Enabled, v => Config.Messages.Enabled = v, GeneralPage),
        new("Réglages", "Masquer l'interface", NoTabs, _ => DrawGameBarsPage(), Within: GeneralPage),
        new("Réglages", "Frost UI", NoTabs, _ => FrostInstaller.Draw(), Within: GeneralPage),
        new("Réglages", "Général", GeneralTabs, DrawGeneralPage),
        new("Réglages", ProfilePage, NoTabs, _ => DrawProfilePage()),
    };

    // L'interrupteur des pages « Barre de progression » et « Sort prêt et dernier sort » est celui de l'onglet ouvert.
    private const string ReadyPage = "Sort prêt et dernier sort", ShamePage = "Sons de la honte", FatePage = "ALÉA de la zone";
    private bool LastCastTab => pageTabs.GetValueOrDefault(ReadyPage) == 1;
    private const string TimerPage = "Barre de progression";
    private int TimerTab => pageTabs.GetValueOrDefault(TimerPage);
    private TimerBarConfig TimerOf(int tab) => tab switch { 0 => Config.CastBar, 1 => Config.TargetCast, _ => Config.GcdBar };

    private void SwitchTimer(bool on)
    {
        var bar = TimerOf(TimerTab);
        bar.Enabled = on;
        if (on && bar != Config.GcdBar) bar.HideGame = true;
    }


    private int TabOf(PageInfo info) => Math.Clamp(pageTabs.GetValueOrDefault(info.Name), 0, Math.Max(0, info.Tabs.Length - 1));

    private void DrawSettingsWindow()
    {
        var scale = ImGuiHelpers.GlobalScale;

        // Un clic sur la poignée d'un groupe amène sur la page des icônes.
        if (focused != null) { page = 0; pageTabs[Pages[0].Name] = 0; settingSearch = string.Empty; }

        // Un clic droit sur un module, à l'écran, rouvre la fenêtre en grand sur sa page.
        if (bringUp || focused != null) reduced = false;
        if (reduced) { DrawReduced(); return; }

        Ui.PushStyle();
        Ui.PushFields();
        ImGui.PushStyleVar(ImGuiStyleVar.ItemSpacing, new Vector2(8, 4) * scale);
        ImGui.SetNextWindowSize(new Vector2(1180, 820) * scale, ImGuiCond.FirstUseEver);
        if (bringUp) { ImGui.SetNextWindowFocus(); bringUp = false; }
        ImGui.SetNextWindowSizeConstraints(new Vector2(860, 480) * scale, new Vector2(4000, 4000));
        ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, Vector2.Zero);
        var shown = ImGui.Begin("Jolie-Auras###jolieaurasettings3", ref IsOpen, ImGuiWindowFlags.NoTitleBar | ImGuiWindowFlags.NoScrollbar | ImGuiWindowFlags.NoScrollWithMouse | ImGuiWindowFlags.NoCollapse);
        ImGui.PopStyleVar();
        Escape.Watch("###jolieaurasettings3", () => IsOpen = false);
        if (shown)
        {
            var size = ImGui.GetWindowSize();
            var side = MathF.Round(236 * scale);
            var banner = MathF.Round(96 * scale);
            var foot = MathF.Round(54 * scale);
            var bottom = size.Y - foot;
            page = Math.Clamp(page, 0, Pages.Length - 1);
            MoveWindow(new Vector2(size.X, banner));
            ImGui.PushStyleColor(ImGuiCol.ChildBg, Vector4.Zero);
            DrawSide(side, size.Y, banner);
            DrawBanner(side, banner);

            var finding = settingSearch.Trim().Length > 0;
            var top = banner + MathF.Round(4 * scale);
            if (!finding && OnGeneral)
            {
                top += DrawGeneralTabs(side, top);
            }
            else if (!finding && OnPlates)
            {
                DrawPlateTabs(side, top);
                top += ImGui.GetFrameHeight() * 2 + MathF.Round(24 * scale);
            }
            else if (!finding && OnFrames) top += DrawFrameTabs(side, top);
            else if (!finding && !OnScenePage && Pages[page].Tabs.Length > 1)
            {
                DrawPageTabs(side, top);
                top += ImGui.GetFrameHeight() + MathF.Round(12 * scale);
            }

            // Aperçu fixe, au-dessus des réglages : il reste visible quand on descend dans la page.
            if (!finding && Pages[page].Name == PlatePage && bottom - top > 330 * scale)
            {
                var high = MathF.Round(176 * scale);
                ImGui.SetCursorPos(new Vector2(side + 1, top));
                if (ImGui.BeginChild("apercu", new Vector2(size.X - side - 2, high), false, ImGuiWindowFlags.NoScrollbar | ImGuiWindowFlags.NoScrollWithMouse)) DrawPlateBand();
                ImGui.EndChild();
                top += high;
            }

            ImGui.SetCursorPos(new Vector2(side + 1, top));
            ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, new Vector2(20, 8) * scale);
            var visible = ImGui.BeginChild("page", new Vector2(size.X - side - 2, bottom - top), false, ImGuiWindowFlags.AlwaysUseWindowPadding);
            ImGui.PopStyleVar();
            if (visible)
            {
                if (scrollTop) { ImGui.SetScrollY(0); scrollTop = false; }
                Ui.Right = ImGui.GetWindowPos().X + ImGui.GetWindowContentRegionMax().X;
                if (finding) DrawFound();
                else DrawPage();
            }

            ImGui.EndChild();
            DrawFoot(side, bottom, foot);
            ImGui.PopStyleColor();
            Theme.Frame(logo: true); // par-dessus la colonne et le bandeau
        }

        ImGui.End();
        ImGui.PopStyleVar();
        Ui.PopFields();
        Ui.PopStyle();
        focused = null;

        // Ajouts et retraits de groupes, de barres ou d'icônes : après le dessin, les listes étaient en cours de lecture.
        if (later != null) { later(); later = null; touched = true; }
        WatchUndo();
        if (!touched) return;
        touched = false;
        plugin.SaveSoon();
    }

    // Mog ou dé, une fois chargé : le halo à gauche, le trait à droite (voir Ui.Neon).
    internal static ImTextureID? Mog(string name) => Plugin.Textures.GetFromManifestResource(typeof(SettingsWindow).Assembly, $"JolieAuras.images.{name}.png").GetWrapOrDefault()?.Handle;

    // Croix, « - » ou « + » de la fenêtre.
    private static bool WindowSign(char sign, float side, string tip)
    {
        var at = ImGui.GetCursorScreenPos();
        var pressed = ImGui.InvisibleButton("##signe" + sign, new Vector2(side));
        if (ImGui.IsItemHovered() && tip.Length > 0) ImGui.SetTooltip(tip);
        var ink = ImGui.GetColorU32(ImGui.IsItemHovered() ? Vector4.One : Ui.Muted);
        var middle = at + new Vector2(side / 2);
        var arm = side * 0.2f;
        var draw = ImGui.GetWindowDrawList();
        if (sign == 'x')
        {
            draw.AddLine(middle - new Vector2(arm), middle + new Vector2(arm), ink, 1.6f);
            draw.AddLine(middle + new Vector2(-arm, arm), middle + new Vector2(arm, -arm), ink, 1.6f);
            return pressed;
        }

        arm *= 1.3f;
        draw.AddLine(middle - new Vector2(arm, 0), middle + new Vector2(arm, 0), ink, 1.8f);
        if (sign == '+') draw.AddLine(middle - new Vector2(0, arm), middle + new Vector2(0, arm), ink, 1.8f);
        return pressed;
    }

    private void DrawMenu(float scale)
    {
        var width = ImGui.GetContentRegionAvail().X;
        var high = MathF.Round(ImGui.GetFontSize() * 1.42f);
        var draw = ImGui.GetWindowDrawList();
        var group = string.Empty;
        ImGui.PushStyleVar(ImGuiStyleVar.ItemSpacing, Vector2.Zero);
        for (var i = 0; i < Pages.Length; i++)
        {
            var info = Pages[i];
            // « Général » a son raccourci au-dessus, « Profils » le sien tout en bas.
            if (info.Within.Length > 0 || info.Name is GeneralPage or ProfilePage) continue;
            if (info.Group != group)
            {
                group = info.Group;
                ImGui.Dummy(new Vector2(1, (i == 0 ? 4 : 10) * scale));
                var title = ImGui.GetCursorScreenPos() + new Vector2(14 * scale, 0);
                using (Ui.Heading()) draw.AddText(title, ImGui.GetColorU32(Ui.MenuInk), group);
                ImGui.Dummy(new Vector2(1, ImGui.GetFontSize() + 4 * scale));
            }

            var at = ImGui.GetCursorScreenPos();
            if (ImGui.InvisibleButton("##page" + i, new Vector2(width, high))) { page = innerPages.GetValueOrDefault(info.Name, i); settingSearch = string.Empty; scrollTop = true; }
            var hot = ImGui.IsItemHovered();
            var on = (i == page || Pages[Math.Clamp(page, 0, Pages.Length - 1)].Within == info.Name) && settingSearch.Trim().Length == 0;
            // Module désactivé : son nom est grisé.
            var off = info.On != null && !(info.Any ?? info.On)();
            if (hot && !on) draw.AddRectFilled(at, at + new Vector2(width, high), ImGui.GetColorU32(Ui.Night(0.1f)));
            if (on) Theme.Pick(draw, at, new Vector2(width, high));

            draw.AddText(at + new Vector2(24 * scale, (high - ImGui.GetFontSize()) / 2), ImGui.GetColorU32(off ? Ui.Dim : Ui.Cream), TitleOf(info.Name));
        }

        ImGui.PopStyleVar();
    }

    private void DrawPage()
    {
        page = Math.Clamp(page, 0, Pages.Length - 1);
        if (OnScenePage) { DrawScenePage(); return; }
        var info = Pages[page];
        var tab = TabOf(info);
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
            var where = place.Tab == IconPlace ? $"{info.Name}, Icône" : info.Tabs.Length > 0 ? $"{info.Name}, {info.Tabs[place.Tab]}" : info.Name;
            if (where != place.Label) draw.AddText(at + new Vector2(width - 12 - ImGui.CalcTextSize(where).X, y), ImGui.GetColorU32(Ui.Muted), where);
            if (!pressed) continue;
            page = Array.IndexOf(Pages, info);
            pageTabs[info.Name] = place.Tab == IconPlace ? 0 : place.Tab;
            if (info.Name == ScenePage)
            {
                // Réglage d'une icône : celle qui est choisie, sinon la première.
                if (place.Tab is IconPlace or 1) selectedEntry ??= ChosenGroup(SceneJob())?.Entries.FirstOrDefault()?.Key;
                else selectedEntry = null;
            }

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
        Ui.Row(label, Themed(help, label.StartsWith("Bordure") && Looks.Icons + Looks.Frames > 0));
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

    // Prévient quand le thème de Jolie-UI cache ce réglage.
    private static string Themed(string help, bool hidden) => !hidden ? help : (help.Length > 0 ? help + "\n" : string.Empty) + "Le thème de Jolie-UI passe par-dessus en ce moment. Ton choix reste gardé et revient dès que tu le retires.";

    private void Texture(string current, Action<string> set, string label = "Texture")
    {
        Ui.Row(label, Themed(string.Empty, Looks.Texture > 0));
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

    // --- Textes : les mêmes réglages, dans le même ordre, pour tous les textes du plugin.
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
        // Alignement (nul : ce texte n'en a pas), et ancrage s'il en a un.
        public Align? Align;
        public Action<Align>? SetAlign;
        public FramePlace? Side;
        public Action<FramePlace>? SetSide;
        // Ce que le texte écrit : choix tout prêts et balises.
        public (string Label, string Tag)[]? Choices;
        public string Tag = string.Empty, TagHelp = string.Empty;
        public Action<string>? SetTag;
        // Style remis par « Par défaut ».
        public Func<TextLook?>? Normal;
        public bool Reset;
    }

    private const string SameFont = "Celle des réglages";

    private static string FontLabel(string font) =>
        font.Length == 0 ? SameFont : (Fonts.Choices.FirstOrDefault(c => c.Name == font).Label ?? font).Split(" (")[0];

    private static string TextSummary(TextLook look) =>
        $"{(look.OwnFont ? FontLabel(look.Font) : "Taille")}{(look.OwnSize ? $" {look.Size}{(look.Percent ? " %" : string.Empty)}" : string.Empty)}";

    // Vrai quand le style a changé.
    private bool TextFields(TextLook look)
    {
        var changed = false;
        if (look.Choices is { } choices)
        {
            Ui.Row("Contenu");
            var at = Array.FindIndex(choices, c => c.Tag == look.Tag);
            Ui.List(at < 0 ? "Personnalisé" : choices[at].Label, () =>
            {
                for (var i = 0; i < choices.Length; i++)
                    if (ImGui.Selectable($"{choices[i].Label}##{i}", i == at)) { look.SetTag!(choices[i].Tag); touched = true; }
            });
            Ui.EndRow();
            var text = look.Tag;
            if (Ui.Input("Tag", ref text, "[nom] [pourcent] [valeur]", 120, look.TagHelp)) { look.SetTag!(text); touched = true; }
        }

        if (look.OwnColor)
        {
            Ui.Row("Couleur");
            changed |= Ui.Swatch(ref look.Color);
            Ui.EndRow();
        }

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
            if (look.Font == Fonts.Expressway && (Config.ExpresswayPath.Length > 0 || Fonts.FindExpressway(Config.ExpresswayPath) == null)) ExpresswayFile();
        }

        if (look.OwnOutline)
        {
            Ui.Row("Contour");
            changed |= Ui.Switch(ref look.Outline);
            changed |= Ui.Swatch(ref look.OutlineColor);
            changed |= Ui.Box(ref look.OutlineWidth, 1, 4);
            Ui.EndRow();
        }

        if (look.OwnSize) changed |= Ui.Number("Taille", ref look.Size, look.Min, look.Max, string.Empty, look.Percent ? "%d %%" : "%d");
        if (look.Align is { } align)
        {
            if (look.Side is { } side) FramePlacing(side, look.SetSide!, align, look.SetAlign!);
            else Seg("Alignement", LongAligns, Math.Max(0, Array.IndexOf(CdAlignValues, align)), v => look.SetAlign!(CdAlignValues[v]));
        }

        if (look.Place)
        {
            changed |= Ui.Number("Décalage X", ref look.X, -look.ReachX, look.ReachX);
            var rise = -look.Y;
            if (Ui.Number("Décalage Y", ref rise, -look.ReachY, look.ReachY)) { look.Y = -rise; changed = true; }
        }

        if (!Ui.Collecting) Sample(look, ImGui.GetCursorScreenPos().X);

        if (look.Normal != null)
        {
            Ui.Row("##defaut");
            if (Ui.PlaceButton("Par défaut") && look.Normal() is { } base_)
            {
                (look.Font, look.Size, look.Color, look.X, look.Y) = (base_.Font, base_.Size, base_.Color, base_.X, base_.Y);
                (look.Outline, look.OutlineColor, look.OutlineWidth) = (base_.Outline, base_.OutlineColor, base_.OutlineWidth);
                if (look.Align != null && base_.Align is { } side) look.SetAlign!(side);
                look.Reset = changed = true;
            }

            Ui.EndRow();
        }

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
            TextEdge.Sample(() =>
            {
                if (look.Outline)
                    for (var dx = -look.OutlineWidth; dx <= look.OutlineWidth; dx++)
                        for (var dy = -look.OutlineWidth; dy <= look.OutlineWidth; dy++)
                            if (dx != 0 || dy != 0) draw.AddText(from + new Vector2(dx, dy), ImGui.GetColorU32(look.OutlineColor), text);
                draw.AddText(from, ImGui.GetColorU32(look.Color), text);
            });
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

    private TextLook LookOf(CdText text, int reach = 300) => new()
    {
        Font = text.Font, Size = text.Points, Color = text.Color, Outline = text.Outline, OutlineColor = text.OutlineColor, OutlineWidth = text.OutlineWidth,
        X = text.X, Y = text.Y, ReachX = reach, ReachY = reach, Place = reach > 0,
        Normal = () =>
        {
            var known = DefaultOf(text);
            var style = known?.Style ?? new CdText { Font = Fonts.Expressway, Points = text.Points };
            return new TextLook
            {
                Font = style.Font, Size = style.Points, Color = style.Color, Outline = style.Outline, OutlineColor = style.OutlineColor, OutlineWidth = style.OutlineWidth,
                X = style.X, Y = style.Y, Align = known?.Align,
            };
        },
    };

    private static void Keep(CdText text, TextLook look)
    {
        (text.Font, text.Points, text.Color, text.X, text.Y) = (look.Font, look.Size, look.Color, look.X, look.Y);
        (text.Outline, text.OutlineColor, text.OutlineWidth) = (look.Outline, look.OutlineColor, look.OutlineWidth);
    }

    // Ligne d'un texte dans une carte « Textes » : elle s'ouvre sur tous ses réglages.
    private bool TextRow(string label, bool? on, Action<bool>? set, TextLook look, string help = "", Align? align = null, Action<Align>? setAlign = null, Action? more = null)
    {
        if (align is { } side) (look.Align, look.SetAlign) = (side, setAlign);
        var open = Ui.OpenText(label, TextSummary(look), help, on, out var switched);
        if (switched) { set!(on != true); touched = true; }
        if (!open) return false;
        var changed = TextFields(look);
        more?.Invoke();
        Ui.CloseText();
        return changed;
    }

    private void TextRow(string label, bool? on, Action<bool>? set, CdText text, Align? align = null, Action<Align>? setAlign = null, string help = "", Action? more = null, int reach = 300)
    {
        var look = LookOf(text, reach);
        if (TextRow(label, on, set, look, help, align, setAlign, more)) Keep(text, look);
    }

    // Nombre de charges d'un effet, écrit à la place de celui du jeu. Sa taille suit les icônes tant qu'on ne la change pas.
    private void StacksRow(bool on, Action<bool> set, CdText text, Align align, Action<Align> setAlign, int icon) =>
        AutoRow("Charges", on, set, text, align, setAlign, Overlay.StackPoints(new CdText(), icon), Ui.Ink, Align.End, "Nombre de charges d'un effet qui s'empile, écrit à la place de celui du jeu.");

    // Texte dont la taille est calculée (« auto ») tant qu'on ne la change pas.
    private void AutoRow(string label, bool on, Action<bool> set, CdText text, Align align, Action<Align> setAlign, int auto, Vector4 color, Align side, string help, Action? more = null)
    {
        var look = LookOf(text);
        if (text.Points <= 0) look.Size = auto;
        look.Normal = () => new TextLook { Font = Fonts.Expressway, Size = auto, Color = color, Outline = true, OutlineColor = new Vector4(0, 0, 0, 1), OutlineWidth = 1, Align = side };
        if (!TextRow(label, on, set, look, help, align, setAlign, more)) return;
        Keep(text, look);
        if (look.Size == auto) text.Points = 0;
    }
}
