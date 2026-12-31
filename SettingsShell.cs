using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.ManagedFontAtlas;
using Dalamud.Interface.Utility;

namespace JolieAuras;

// Habillage de la fenêtre de réglages : colonne de gauche, bandeau de la page, onglets et bas de fenêtre.
public sealed partial class SettingsWindow
{
    private const string GeneralPage = "Général";
    private const string ProfilePage = "Profils";
    private const string ComfortPage = "QoL";
    private const string PlatePage = "Nameplates";
    private readonly IFontHandle sectionFont = MakeFont(Ui.SectionSize, true);

    // Nom montré dans le menu et le bandeau : cette page range aussi les noms.
    private static string TitleOf(string page) => page == PlatePage ? "Nameplates et noms" : page;

    // Une phrase sous le titre de chaque page.
    private static string About(string page) => page switch
    {
        ScenePage or BarPage => "Tes recharges, tes effets et les jauges de ton job",
        TimerPage => "Tes sorts, ceux de ta cible et le temps entre deux actions",
        ReadyPage => "Ce qui revient, et ce que tu viens de lancer",
        "Potion de combat" => "La meilleure potion de tes sacs, à portée de clic",
        AllFramesPage => "Ce qui est commun à tous les cadres",
        "Joueur" => "Ta vie et ta mana",
        "Cible" => "La vie de ce que tu vises",
        "Cible de la cible" => "Qui est visé par ta cible",
        "Groupe" => "La vie de ton groupe",
        "Alliance 1" or "Alliance 2" => "Un groupe de ton alliance",
        "Focalisation" => "La cible que tu gardes à l'œil",
        "Liste d'inimitié" => "Les ennemis en combat avec toi",
        "Buffs et débuffs" => "Tes effets, rangés comme tu veux",
        "Cooldown tracker" => "Les recharges de ton groupe",
        JobPage => "Le job au hasard",
        "Nameplates" => "La barre de vie au-dessus des ennemis",
        "Noms" => "Le nom des joueurs et des PNJ",
        "Barre d'expérience" => "Ton niveau et ton bonus de repos",
        "Journal" => "Les dégâts et les soins du combat",
        "Textes flottants" => "Les chiffres au-dessus de tes cibles",
        "Rappels" => "Ce que tu as oublié avant le combat",
        "Chronologie des boss" => "Les prochaines capacités du boss",
        ShamePage => "Un son quand une attaque évitable te touche",
        FatePage => "Le temps, l'avancement et le bonus de chaque ALÉA",
        "Barre de boss" => "Une grande barre de vie pour les boss",
        "Barres d'info" => "Heure, gils, sacs, durabilité...",
        ComfortPage => "Curseur, surbrillance de ton personnage et quêtes",
        "Messages du jeu" => "La place des annonces, et les textes rouges",
        "Masquer l'interface" => "Cacher les barres et les noms du jeu",
        "Frost UI" => "L'interface grise de Sevii",
        GeneralPage => "Couleurs, textes et textures de tout le plugin",
        ProfilePage => "Un affichage par personnage, à partager",
        _ => string.Empty,
    };

    private void MoveWindow(Vector2 size)
    {
        // Sans barre de titre, c'est le haut de la fenêtre qui la déplace.
        ImGui.SetCursorPos(Vector2.Zero);
        ImGui.InvisibleButton("##deplacer", size);
        ImGui.SetItemAllowOverlap();
        if (ImGui.IsItemActive() && ImGui.IsMouseDragging(ImGuiMouseButton.Left)) ImGui.SetWindowPos(ImGui.GetWindowPos() + ImGui.GetIO().MouseDelta);
    }

    private bool reduced; // la fenêtre est réduite à une petite barre : la grille et le déplacement restent actifs
    private Vector2 signAt; // milieu du bouton « - » de la grande fenêtre

    internal void Reopen() => (IsOpen, bringUp) = (true, true);

    private void DrawReduced()
    {
        var scale = ImGuiHelpers.GlobalScale;
        var high = MathF.Round(46 * scale);
        var frame = ImGui.GetFrameHeight();
        Ui.PushStyle();
        const string name = "Jolie-Auras";
        var text = ImGui.CalcTextSize(name);
        var width = MathF.Round(56 * scale) + text.X + MathF.Round(18 * scale) + frame * 2 + MathF.Round(8 * scale);
        // Son « + » se trouve là où était le « - » : la souris n'a pas à bouger.
        ImGui.SetNextWindowPos(new Vector2(MathF.Round(signAt.X - width + 8 * scale + frame * 1.5f), MathF.Round(signAt.Y - high / 2)), ImGuiCond.Appearing);
        ImGui.SetNextWindowSize(new Vector2(width, high));
        ImGui.PushStyleVar(ImGuiStyleVar.WindowMinSize, Vector2.One);
        var shown = ImGui.Begin("Jolie-Auras###jolieaurasreduit", ImGuiWindowFlags.NoDecoration | ImGuiWindowFlags.NoSavedSettings);
        ImGui.PopStyleVar();
        Escape.Watch("###jolieaurasreduit", () => IsOpen = false);
        if (shown)
        {
            var at = ImGui.GetWindowPos();
            MoveWindow(new Vector2(width, high));
            var draw = ImGui.GetWindowDrawList();
            var mog = at + new Vector2(MathF.Round(7 * scale), 0);
            Ui.Neon(draw, "mog_grand", mog, mog + new Vector2(high), Vector4.One);
            draw.AddText(new Vector2(at.X + MathF.Round(58 * scale), MathF.Round(at.Y + (high - text.Y) / 2)), ImGui.GetColorU32(Ui.Cream), name);
            var spot = at + new Vector2(width - frame - MathF.Round(8 * scale), MathF.Round((high - frame) / 2));
            ImGui.SetCursorScreenPos(spot);
            if (WindowSign('x', frame, "Fermer")) IsOpen = false;
            ImGui.SetCursorScreenPos(spot - new Vector2(frame, 0));
            if (WindowSign('+', frame, "Rouvrir les réglages")) (reduced, bringUp) = (false, true);
        }

        ImGui.End();
        Ui.PopStyle();
    }

    // --- Colonne de gauche : le mog et le nom, les deux raccourcis, la recherche, puis les pages.
    private void DrawSide(float width, float height, float banner)
    {
        var scale = ImGuiHelpers.GlobalScale;
        var at = ImGui.GetWindowPos();
        var draw = ImGui.GetWindowDrawList();
        var round = ImGui.GetStyle().WindowRounding;
        draw.AddRectFilled(at + Vector2.One, at + new Vector2(width, height - 1), ImGui.GetColorU32(Ui.Night(0.045f)), round, ImDrawFlags.RoundCornersLeft);
        // Un reflet de la couleur du plugin, qui s'éteint vers le bas.
        var none = ImGui.GetColorU32(Ui.Gold with { W = 0 });
        var tint = ImGui.GetColorU32(Ui.Gold with { W = 0.07f });
        draw.AddRectFilledMultiColor(at + new Vector2(1, round), at + new Vector2(width, banner * 0.6f), none, none, tint, tint);
        draw.AddRectFilledMultiColor(at + new Vector2(1, banner * 0.6f), at + new Vector2(width, height * 0.45f), tint, tint, none, none);
        draw.AddLine(at + new Vector2(width, 1), at + new Vector2(width, height - 1), ImGui.GetColorU32(Ui.Night(0.16f)));

        var side = MathF.Round(66 * scale);
        var head = at + new Vector2(MathF.Round(7 * scale), MathF.Round(5 * scale));
        Ui.Neon(draw, "mog_grand", head, head + new Vector2(side), Vector4.One);
        using (Fonts.Push(titleFont, TitleSize * scale))
        {
            const string name = "Jolie-Auras";
            var size = ImGui.CalcTextSize(name);
            draw.AddText(new Vector2(head.X + side + MathF.Round(4 * scale), MathF.Round(head.Y + side * 0.56f - size.Y / 2)), ImGui.GetColorU32(Ui.Cream), name);
        }

        var y = side + MathF.Round(12 * scale);
        var editing = !Config.Locked;
        if (Shortcut(FontAwesomeIcon.ArrowsAlt, "Mode édition", editing, y, width, "Déplacer les modules à la souris, avec la grille.")) { Config.Locked = editing; touched = true; }
        y += MathF.Round(28 * scale);
        var general = Array.FindIndex(Pages, p => p.Name == GeneralPage);
        if (Shortcut(FontAwesomeIcon.Cog, GeneralPage, OnGeneral && settingSearch.Trim().Length == 0, y, width, string.Empty)) { page = general; settingSearch = string.Empty; scrollTop = true; }
        y += MathF.Round(34 * scale);

        var margin = MathF.Round(14 * scale);
        ImGui.SetCursorPos(new Vector2(margin, y));
        ImGui.SetNextItemWidth(width - margin * 2);
        ImGui.InputTextWithHint("##recherche", "Chercher un réglage", ref settingSearch, 40);
        y += ImGui.GetFrameHeight() + MathF.Round(6 * scale);

        ImGui.SetCursorPos(new Vector2(1, y));
        // « Profils » reste tout en bas, sous un trait.
        var last = height - MathF.Round(38 * scale);
        if (ImGui.BeginChild("menu", new Vector2(width - 2, last - y - MathF.Round(10 * scale)))) DrawMenu(scale);
        ImGui.EndChild();
        draw.AddLine(at + new Vector2(margin, last - MathF.Round(5 * scale)), at + new Vector2(width - margin, last - MathF.Round(5 * scale)), ImGui.GetColorU32(Ui.Night(0.16f)));
        var profiles = Array.FindIndex(Pages, p => p.Name == ProfilePage);
        if (Shortcut(FontAwesomeIcon.User, ProfilePage, page == profiles && settingSearch.Trim().Length == 0, last, width, string.Empty)) { page = profiles; settingSearch = string.Empty; scrollTop = true; }
    }

    private static bool Shortcut(FontAwesomeIcon icon, string label, bool on, float y, float width, string help)
    {
        var scale = ImGuiHelpers.GlobalScale;
        var high = MathF.Round(28 * scale);
        ImGui.SetCursorPos(new Vector2(1, y));
        var at = ImGui.GetCursorScreenPos();
        var pressed = ImGui.InvisibleButton("##" + label, new Vector2(width - 2, high));
        var hot = ImGui.IsItemHovered();
        var draw = ImGui.GetWindowDrawList();
        var ink = ImGui.GetColorU32(on ? Ui.Gold : hot ? Ui.Cream : Vector4.Lerp(Ui.Muted, Ui.Cream, 0.6f));
        var icons = Fonts.Icons(Math.Max(8, (int)MathF.Round(ImGui.GetFontSize() * 0.8f)));
        if (icons.Available)
        {
            using var _ = icons.Push();
            var sign = icon.ToIconString();
            var size = ImGui.CalcTextSize(sign);
            draw.AddText(new Vector2(MathF.Round(at.X + 24 * scale - size.X / 2), MathF.Round(at.Y + (high - size.Y) / 2)), ink, sign);
        }

        draw.AddText(new Vector2(at.X + MathF.Round(41 * scale), MathF.Round(at.Y + (high - ImGui.GetFontSize()) / 2)), ink, label);
        if (hot && help.Length > 0) ImGui.SetTooltip(help);
        return pressed;
    }

    // --- Bandeau : titre et phrase de la page, interrupteur du module, croix, et le trait lumineux.
    private void DrawBanner(float left, float height)
    {
        var scale = ImGuiHelpers.GlobalScale;
        var window = ImGui.GetWindowPos();
        var width = ImGui.GetWindowSize().X;
        var at = window + new Vector2(left + 1, 0);
        var end = window.X + width - 1;
        var draw = ImGui.GetWindowDrawList();
        var line = MathF.Round(height - 6 * scale);

        // Rien tout en haut : le coin arrondi de la fenêtre reste net.
        Glow(draw, at.X, end, window.Y + ImGui.GetStyle().WindowRounding, window.Y + line);

        var finding = settingSearch.Trim().Length > 0;
        var info = Pages[page];
        var title = finding ? "Recherche" : TitleOf(info.Within.Length > 0 ? info.Within : info.Name);
        var x = at.X + MathF.Round(24 * scale);
        float low;
        using (Fonts.Push(titleFont, TitleSize * scale))
        {
            draw.AddText(new Vector2(x, window.Y + MathF.Round(16 * scale)), ImGui.GetColorU32(Ui.Cream), title);
            low = window.Y + MathF.Round(16 * scale) + ImGui.GetFontSize();
        }

        draw.AddText(new Vector2(x, low + MathF.Round(3 * scale)), ImGui.GetColorU32(Ui.Muted), finding ? $"« {settingSearch.Trim()} »" : About(info.Name));

        var frame = ImGui.GetFrameHeight();
        var spot = new Vector2(end - frame - MathF.Round(13 * scale), window.Y + MathF.Round(13 * scale));
        ImGui.SetCursorScreenPos(spot);
        if (WindowSign('x', frame, "Fermer")) IsOpen = false;
        spot.X -= frame;
        signAt = spot + new Vector2(frame / 2);
        ImGui.SetCursorScreenPos(spot);
        if (WindowSign('-', frame, "Réduire, pour voir la grille et les modules")) reduced = true;

        if (finding || info.On == null) return;
        ImGui.SetCursorScreenPos(new Vector2(x, spot.Y - 1));
        Ui.Right = spot.X - MathF.Round(16 * scale);
        Ui.Row("##module");
        var on = info.On();
        if (Ui.Switch(ref on)) { info.SetOn!(on); touched = true; }
        Ui.Word(on ? "Activé" : "Désactivé", on ? Ui.Cream : Ui.Muted);
        ImGui.PopID();
    }

    // Bandeau : un reflet qui descend jusqu'au trait de lumière. Le trait, de plus en plus vif vers la droite, y monte en une longue vague.
    private static void Glow(ImDrawListPtr draw, float from, float to, float top, float y)
    {
        var scale = ImGuiHelpers.GlobalScale;
        var wide = to - from;
        var columns = Math.Clamp((int)(wide / (6 * scale)), 24, 300);
        var rise = MathF.Round(18 * scale);
        var half = MathF.Max(1, 1.5f * scale) / 2;

        float Wave(float part)
        {
            var t = Math.Clamp((part - 0.5f) / 0.36f, 0, 1);
            return y - rise * t * t * t * (t * (6 * t - 15) + 10);
        }

        static float Light(float part) => part < 0.8f ? part * 0.75f : 0.6f + (part - 0.8f) * 2;

        // Le reflet, puis la lueur en dégradé, puis le trait et ses bords adoucis.
        Ribbon([0, 1], [0, 0.16f], (part, row) => row == 0 ? top : Wave(part), false);
        float[] far = [-18, -12, -7.5f, -4, 0, 4, 7.5f, 12, 18];
        Ribbon(far, [0, 0.03f, 0.1f, 0.22f, 0.36f, 0.22f, 0.1f, 0.03f, 0], (part, row) => Wave(part) + far[row] * scale, true);
        float[] near = [-half - 0.8f, -half, half, half + 0.8f];
        Ribbon(near, [0, 0.95f, 0.95f, 0], (part, row) => Wave(part) + near[row], true);

        // Une bande de couleur d'un seul tenant : aucune couture entre ses morceaux.
        void Ribbon(float[] rows, float[] alphas, Func<float, int, float> height, bool lit)
        {
            var count = rows.Length;
            var white = ImGui.GetFontTexUvWhitePixel();
            draw.PrimReserve(columns * (count - 1) * 6, (columns + 1) * count);
            var first = draw.VtxCurrentIdx;
            for (var c = 0; c <= columns; c++)
            {
                var part = c / (float)columns;
                for (var r = 0; r < count; r++)
                    draw.PrimWriteVtx(new Vector2(from + wide * part, height(part, r)), white, ImGui.GetColorU32(Ui.Gold with { W = alphas[r] * (lit ? Light(part) : 1) }));
            }

            for (var c = 0; c < columns; c++)
                for (var r = 0; r < count - 1; r++)
                {
                    var corner = (uint)(first + c * count + r);
                    foreach (var add in new[] { 0, count, count + 1, 0, count + 1, 1 }) draw.PrimWriteIdx((ushort)(corner + add));
                }
        }
    }

    // --- Onglets de la page, sous le bandeau.
    private void DrawPageTabs(float left, float top)
    {
        var info = Pages[page];
        var tab = TabOf(info);
        ImGui.SetCursorPos(new Vector2(left + MathF.Round(24 * ImGuiHelpers.GlobalScale), top));
        Ui.Row("##onglets");
        Ui.FromLeft = true;
        if (Ui.PageTabs(info.Tabs, ref tab)) { pageTabs[info.Name] = tab; scrollTop = true; }
        Ui.FromLeft = false;
        ImGui.PopID();
    }

    private bool OnGeneral => Pages[page].Name == GeneralPage || Pages[page].Within == GeneralPage;

    // « Général » : trois familles. Les deux premières se partagent ses onglets, la dernière montre les pages qu'il range.
    private static readonly string[] GeneralFamilies = { "Apparence", "Placement", "Jeu" };
    private const int PlacementTab = 4; // premier onglet de « Placement »
    private readonly int[] familyTabs = { 0, PlacementTab }; // onglet ouvert la dernière fois dans les deux premières
    private string gamePage = ComfortPage; // et la page, dans « Jeu »

    // Rend la hauteur prise.
    private float DrawGeneralTabs(float left, float top)
    {
        var scale = ImGuiHelpers.GlobalScale;
        var start = left + MathF.Round(24 * scale);
        var general = Array.FindIndex(Pages, p => p.Name == GeneralPage);
        var tab = TabOf(Pages[general]);
        var family = page != general ? 2 : tab >= PlacementTab ? 1 : 0;
        if (family == 2) gamePage = Pages[page].Name;
        else familyTabs[family] = tab;

        var at = new Vector2(start, top + MathF.Round(4 * scale));
        var chosen = -1;
        for (var i = 0; i < GeneralFamilies.Length; i++)
        {
            ImGui.SetCursorPos(at);
            if (Ui.Chip(GeneralFamilies[i], null, i == family)) chosen = i;
            at.X += Ui.ChipWidth(GeneralFamilies[i], false) + MathF.Round(6 * scale);
        }

        var high = Ui.ChipHeight + MathF.Round(12 * scale);
        var first = family == 1 ? PlacementTab : 0;
        var names = family switch { 0 => GeneralTabs[..PlacementTab], 1 => GeneralTabs[PlacementTab..], _ => Pages.Where(p => p.Within == GeneralPage).Select(p => p.Name).ToArray() };
        var open = family == 2 ? Array.IndexOf(names, Pages[page].Name) : tab - first;
        ImGui.SetCursorPos(new Vector2(start, top + high));
        Ui.Row("##onglets" + family);
        Ui.FromLeft = true;
        var changed = Ui.PageTabs(names, ref open);
        Ui.FromLeft = false;
        ImGui.PopID();

        if (chosen >= 0 && chosen != family)
        {
            page = chosen == 2 ? Array.FindIndex(Pages, p => p.Name == gamePage) : general;
            if (chosen < 2) pageTabs[GeneralPage] = familyTabs[chosen];
            scrollTop = true;
        }
        else if (changed)
        {
            if (family == 2) page = Array.FindIndex(Pages, p => p.Name == names[open]);
            else pageTabs[GeneralPage] = first + open;
            scrollTop = true;
        }

        return high + ImGui.GetFrameHeight() + MathF.Round(12 * scale);
    }

    private bool OnPlates => Pages[page].Name == PlatePage || Pages[page].Within == PlatePage;

    // « Nameplates » et « Noms » d'abord, puis dessous les onglets de celle qui est ouverte.
    private void DrawPlateTabs(float left, float top)
    {
        var scale = ImGuiHelpers.GlobalScale;
        var plates = Pages.Where(p => p.Name == PlatePage || p.Within == PlatePage).ToArray();
        var at = Array.IndexOf(plates, Pages[page]);
        ImGui.SetCursorPos(new Vector2(left + MathF.Round(24 * scale), top));
        Ui.Row("##lesquelles");
        Ui.FromLeft = true;
        var other = Ui.PageTabs(plates.Select(p => p.Name).ToArray(), ref at);
        Ui.FromLeft = false;
        ImGui.PopID();
        DrawPageTabs(left, top + ImGui.GetFrameHeight() + MathF.Round(12 * scale));
        if (other) (page, innerPages[PlatePage], scrollTop) = (Array.IndexOf(Pages, plates[at]), Array.IndexOf(Pages, plates[at]), true);
    }

    private bool OnFrames => Pages[page].Name == AllFramesPage || Pages[page].Within == AllFramesPage;

    // Les pastilles des cadres, par famille. Le premier de chaque famille est précédé d'un trait.
    private static readonly string[][] FrameFamilies =
    {
        new[] { AllFramesPage }, new[] { "Joueur", "Cible", "Cible de la cible", "Focalisation" }, new[] { "Groupe", "Alliance 1", "Alliance 2" },
    };

    // Une ligne de pastilles, ou deux si la fenêtre est étroite (groupe et alliances dessous), puis les onglets du cadre ouvert. Rend la hauteur prise.
    private float DrawFrameTabs(float left, float top)
    {
        var scale = ImGuiHelpers.GlobalScale;
        var start = left + MathF.Round(24 * scale);
        var gap = MathF.Round(6 * scale);
        var between = MathF.Round(21 * scale); // entre deux familles, avec le trait au milieu
        var line = Ui.ChipHeight + MathF.Round(8 * scale);
        static string Label(string name) => name == AllFramesPage ? "Communs" : name;
        float Wide(string[] family) => family.Sum(n => Ui.ChipWidth(Label(n), n != AllFramesPage)) + gap * (family.Length - 1);
        var fits = FrameFamilies.Sum(Wide) + between * (FrameFamilies.Length - 1) <= ImGui.GetWindowSize().X - start - MathF.Round(24 * scale);
        var at = new Vector2(start, top + MathF.Round(4 * scale));
        var chosen = -1;
        for (var f = 0; f < FrameFamilies.Length; f++)
        {
            if (f == FrameFamilies.Length - 1 && !fits) at = new Vector2(start, at.Y + line);
            else if (f > 0)
            {
                var x = ImGui.GetWindowPos().X + at.X - gap + MathF.Round(between / 2);
                var y = ImGui.GetWindowPos().Y + at.Y;
                ImGui.GetWindowDrawList().AddLine(new Vector2(x, y + Ui.ChipHeight * 0.2f), new Vector2(x, y + Ui.ChipHeight * 0.8f), ImGui.GetColorU32(Ui.Night(0.27f)), MathF.Max(1, scale));
                at.X += between - gap;
            }

            foreach (var name in FrameFamilies[f])
            {
                var index = Array.FindIndex(Pages, p => p.Name == name);
                ImGui.SetCursorPos(at);
                if (Ui.Chip(Label(name), Pages[index].On?.Invoke(), index == page)) chosen = index;
                at.X += Ui.ChipWidth(Label(name), name != AllFramesPage) + gap;
            }
        }

        var high = at.Y + line - top;
        // Avant de changer de page : ces onglets sont ceux de la page encore ouverte.
        if (Pages[page].Tabs.Length > 1)
        {
            DrawPageTabs(left, top + high);
            high += ImGui.GetFrameHeight() + MathF.Round(12 * scale);
        }

        if (chosen >= 0 && chosen != page) (page, innerPages[AllFramesPage], scrollTop) = (chosen, chosen, true);
        return high;
    }

    // --- Bas de la fenêtre.
    private void DrawFoot(float left, float top, float height)
    {
        var scale = ImGuiHelpers.GlobalScale;
        var window = ImGui.GetWindowPos();
        var size = ImGui.GetWindowSize();
        var draw = ImGui.GetWindowDrawList();
        draw.AddRectFilled(window + new Vector2(left + 1, top), window + size - Vector2.One, ImGui.GetColorU32(Ui.Night(0.05f)), ImGui.GetStyle().WindowRounding, ImDrawFlags.RoundCornersBottomRight);
        draw.AddLine(window + new Vector2(left + 1, top), window + new Vector2(size.X - 1, top), ImGui.GetColorU32(Ui.Night(0.16f)));

        var high = ImGui.GetFrameHeight() + MathF.Round(4 * scale);
        float Wide(string text) => ImGui.CalcTextSize(text).X + MathF.Round(34 * scale);
        ImGui.SetCursorPos(new Vector2(left + MathF.Round(20 * scale), top + MathF.Round((height - high) / 2)));
        ImGui.PushStyleVar(ImGuiStyleVar.FrameBorderSize, 1f);
        ImGui.PushStyleColor(ImGuiCol.Border, Ui.Night(0.27f));
        ImGui.PushStyleColor(ImGuiCol.Button, Ui.Night(0.10f));

        var info = Pages[page];
        var ready = settingSearch.Trim().Length == 0 && HasDefault(info);
        ImGui.BeginDisabled(!ready);
        if (ImGui.Button("Page par défaut", new Vector2(Wide("Page par défaut"), high))) ImGui.OpenPopup("defaut");
        ImGui.EndDisabled();
        if (!ready && ImGui.IsItemHovered(ImGuiHoveredFlags.AllowWhenDisabled)) ImGui.SetTooltip("Pas de réglages de départ pour cette page.");
        ImGui.SameLine();
        ImGui.BeginDisabled(!CanUndo);
        if (ImGui.Button("Annuler", new Vector2(Wide("Annuler"), high))) later = UndoLast;
        ImGui.EndDisabled();
        if (ImGui.IsItemHovered(ImGuiHoveredFlags.AllowWhenDisabled)) ImGui.SetTooltip("Revient sur le dernier changement, depuis l'ouverture de cette fenêtre.");
        ImGui.PopStyleColor(2);
        ImGui.PopStyleVar();

        ImGui.SetCursorPos(new Vector2(size.X - Wide("Terminé") - MathF.Round(20 * scale), top + MathF.Round((height - high) / 2)));
        if (Ui.GoldButton("Terminé", new Vector2(Wide("Terminé"), high))) IsOpen = false;

        ImGui.PushStyleColor(ImGuiCol.Border, Ui.Gold with { W = 0.7f });
        var open = ImGui.BeginPopup("defaut");
        ImGui.PopStyleColor();
        if (!open) return;
        var tab = info.Name is TimerPage or ReadyPage ? $", onglet {info.Tabs[TabOf(info)]}" : string.Empty;
        ImGui.TextUnformatted($"Remettre la page « {info.Name}{tab} » comme au départ ?");
        ImGui.PushStyleColor(ImGuiCol.Text, Ui.Muted);
        ImGui.TextUnformatted(info.Tabs.Length > 1 && tab.Length == 0 ? "Tous ses onglets sont remis. Sa place à l'écran est gardée." : "Sa place à l'écran est gardée.");
        ImGui.PopStyleColor();
        if (Ui.GoldButton("Oui, remettre")) { ResetPage(info); ImGui.CloseCurrentPopup(); }
        ImGui.SameLine();
        if (ImGui.Button("Non")) ImGui.CloseCurrentPopup();
        ImGui.EndPopup();
    }
}
