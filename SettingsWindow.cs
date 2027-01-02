using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Game.ClientState.Objects.Types;
using Dalamud.Interface.ManagedFontAtlas;
using Dalamud.Interface.Textures;
using Dalamud.Interface.Utility;

namespace JolieAuras;

public sealed partial class SettingsWindow
{
    private readonly Plugin plugin;
    private Guid? pickerGroup;
    private string search = string.Empty;
    private Guid? focused;
    private bool showAllStatuses;
    private int editJob = -1;
    private uint lastJob = uint.MaxValue;
    private Guid? pickerEntry;
    private Guid? selectedEntry;
    private Guid? selectedGroup;
    private Entry? miniDrag;
    private System.Action? later;

    public bool IsOpen;
    private bool? wasOpen;

    public SettingsWindow(Plugin plugin) => this.plugin = plugin;

    private Config Config => plugin.Config;

    public void Focus(Group group)
    {
        if (plugin.IsPotion(group)) { Show("potion"); return; }
        IsOpen = true;
        focused = group.Key;
        selectedEntry = null;
        editJob = (int)group.JobId;
        bringUp = true;
    }

    // Clic droit sur une icône déverrouillée : son groupe, avec elle choisie.
    public void Focus(Group group, Entry entry)
    {
        Focus(group);
        if (plugin.IsPotion(group)) return;
        lastJob = Plugin.Objects.LocalPlayer?.ClassJob.RowId ?? 0;
        (selectedGroup, selectedEntry) = (group.Key, entry.Key);
    }

    // Clic droit sur une jauge déverrouillée.
    public void Focus(TrackerBar bar)
    {
        lastJob = Plugin.Objects.LocalPlayer?.ClassJob.RowId ?? 0;
        (editJob, selectedBar) = ((int)bar.JobId, bar.Key);
        Show(BarPage, 0);
    }

    // Clic droit sur un autre élément déverrouillé : sa page, et le bon onglet.
    public void Show(string id)
    {
        if (id.StartsWith("info:") && Guid.TryParse(id[5..], out var info)) selectedInfo = info;
        if (PlaceOf(id) is { } place) Show(place.Page, place.Tab);
    }

    private void Show(string name, int tab)
    {
        var at = Array.FindIndex(Pages, p => p.Name == name);
        if (at < 0) return;
        (IsOpen, page, scrollTop, bringUp, focused, settingSearch) = (true, at, true, true, null, string.Empty);
        // Même page, onglet gardé : seulement si l'élément n'en demande pas un précis.
        if (tab >= 0) pageTabs[name] = tab;
    }

    // Page et onglet (-1 : celui déjà ouvert) de chaque élément qui se déplace.
    internal static (string Page, int Tab)? PlaceOf(string id)
    {
        if (id.StartsWith("info:")) return ("Barres d'info", -1);
        // Rangées d'effets d'un cadre : « effetsjoueurbuffs ». Le module Buffs et débuffs : « effets0 » à « effets3 ».
        if (id.StartsWith("effets"))
        {
            var rest = id[6..];
            if (rest.Length == 1) return ("Buffs et débuffs", rest[0] - '0');
            return PlaceOf("cadre" + rest.Replace("debuffs", string.Empty).Replace("buffs", string.Empty)) is { } frame ? (frame.Page, 3) : null;
        }

        return id switch
        {
            "cadrejoueur" => ("Joueur", -1),
            "cadregroupe" => ("Groupe", -1),
            "cadrealliance1" => ("Alliance 1", -1),
            "cadrealliance2" => ("Alliance 2", -1),
            "cadrecible" => ("Cible", -1),
            "cadrecibledecible" => ("Cible de la cible", -1),
            "cadrefocus" => ("Focalisation", -1),
            "castbar" => (TimerPage, 0),
            "castcible" => (TimerPage, 1),
            "gcdbar" => (TimerPage, 2),
            "lastcast" => (ReadyPage, 1),
            "sortpret" => (ReadyPage, 0),
            Overlay.ProcAurasId => (ProcPage, -1),
            Overlay.AimedId => (AimedPage, -1),
            "potion" => ("Potion de combat", -1),
            "cooldowns" => ("Cooldown tracker", -1),
            "inimitie" => ("Liste d'inimitié", -1),
            "experience" => ("Barre d'expérience", -1),
            "annonces" or "conseils" => ("Messages du jeu", -1),
            "boss" => ("Chronologie des boss", -1),
            "rappels" => ("Rappels", -1),
            "journal" => ("Journal", -1),
            "aleas" => (FatePage, -1),
            "icones" => (GeneralPage, PlacementTab),
            _ => null,
        };
    }

    private void ClosePicker()
    {
        (pickerGroup, pickerEntry, pickerBar, pickerCond) = (null, null, null, null);
        pickerGlow = pickerGroupIcon = false;
    }

    private bool bringUp; // la fenêtre repasse devant

    // Choisir l'icône repère d'un groupe : même liste que pour ajouter une icône, mais on ne garde que l'image.
    private bool pickerGroupIcon;

    private void OpenGroupIconPicker(Group group)
    {
        OpenPicker(group);
        pickerGroupIcon = true;
    }

    // Le sélecteur sert à ajouter une icône, à choisir une action de remplacement, ou (glow) l'effet qui déclenche la surbrillance.
    private bool pickerGlow;
    private Guid? customIconEntry; // choix d'une icône personnalisée pour cette entrée (avec pickerGroupIcon)
    private bool pickerTrack; // l'effet choisi sert au suivi de durée sur l'icône (et non à la surbrillance)
    private uint dragIcon;

    private bool pickerCombo; // l'action choisie ouvre le deuxième combo de l'icône

    public void OpenPicker(Group group, Entry? alternateFor = null, bool glow = false, bool track = false, bool combo = false)
    {
        pickerCombo = combo;
        pickerGroup = group.Key;
        pickerEntry = alternateFor?.Key;
        pickerGlow = glow;
        pickerTrack = track;
        pickerCond = null;
        customIconEntry = null;
        pickerGroupIcon = false;
        pickerBar = null;
        search = string.Empty;
    }

    // Polices agrandies à leur vraie taille (et non étirées), donc nettes.
    private readonly IFontHandle settingsFont = MakeFont(20);
    private readonly IFontHandle pickerFont = MakeFont(21);

    // Barlow pour les textes, Urbanist pour les titres : polices libres (licence OFL) fournies avec le plugin.
    // Un caractère absent vient de la police de Dalamud.
    private static readonly ushort[] Letters = { 0x20, 0x17F, 0x2010, 0x2044, 0x20AC, 0x20AC, 0 };
    // Caractères pris dans la police de Dalamud. Sans limite, elle prépare aussi des dizaines de milliers de caractères
    // chinois, japonais et coréens : 0,7 s par police, pendant lesquelles tout s'écrit dans une autre.
    // Nul (tous) seulement si le jeu est dans une de ces langues.
    internal static ushort[]? Others => Plugin.DataManager.Language is Dalamud.Game.ClientLanguage.English or Dalamud.Game.ClientLanguage.French or Dalamud.Game.ClientLanguage.German ? Signs : null;
    internal static ushort[] Latin => Letters;
    private static readonly ushort[] Signs = { 0x20, 0x24F, 0x370, 0x52F, 0x2000, 0x22FF, 0x2460, 0x27BF, 0x3000, 0x303F, 0 };
    private const float TitleSize = 26;

    internal static IFontHandle MakeFont(float size, bool title = false) =>
        Plugin.PluginInterface.UiBuilder.FontAtlas.NewDelegateFontHandle(e => e.OnPreBuild(tk =>
        {
            var pixels = size * ImGuiHelpers.GlobalScale;
            var file = title ? "Urbanist-ExtraBold.ttf" : "Barlow-Medium.ttf";
            var stream = System.Reflection.Assembly.GetExecutingAssembly().GetManifestResourceStream("JolieAuras.Polices." + file)!;
            var font = Theme.Face > 0 ? Faces.Make(tk, Theme.Face, title, pixels, Letters) : Theme.Font(title) is { } other
                ? tk.AddFontFromFile(other, new SafeFontConfig { SizePx = pixels, GlyphRanges = Letters })
                : tk.AddFontFromStream(stream, new SafeFontConfig { SizePx = pixels, GlyphRanges = Letters }, false, file);
            tk.AddDalamudAssetFont(Dalamud.DalamudAsset.NotoSansCjkMedium, new SafeFontConfig { SizePx = pixels, MergeFont = font, GlyphRanges = Others });
            tk.Font = font;
        }));

    public void Dispose()
    {
        settingsFont.Dispose();
        titleFont.Dispose();
        smallFont.Dispose();
        pickerFont.Dispose();
        headFont.Dispose();
        sectionFont.Dispose();
        (Ui.HeadFont, Ui.SectionFont) = (null, null);
    }

    public void Draw()
    {
        // La fenêtre attend ses polices : elle s'affiche d'un coup, sans texte qui change de taille.
        if (!Fonts.Ready(settingsFont) || !Fonts.Ready(titleFont) || !Fonts.Ready(headFont) || !Fonts.Ready(sectionFont) || !Fonts.Ready(smallFont)) return;
        (Ui.HeadFont, Ui.SectionFont) = (headFont, sectionFont);

        // Ouvrir les réglages déverrouille (grille, déplacement) ; les fermer verrouille pour jouer.
        if (wasOpen != IsOpen)
        {
            Config.Locked = !IsOpen;
            wasOpen = IsOpen;
            reduced = false;
            if (IsOpen) StartUndo();
            plugin.Save();
        }

        if (IsOpen)
        {
            using (Fonts.Push(settingsFont, 20 * ImGuiHelpers.GlobalScale))
            {
                TextEdge.Learn();
                DrawSettingsWindow();
            }
        }

        if (!reduced)
        {
            Ui.PushStyle();
            using (Fonts.Push(pickerFont, 21 * ImGuiHelpers.GlobalScale)) DrawPicker();
            Ui.PopStyle();
        }

        if (IsOpen) TextEdge.Apply("###jolieaurasettings3", "###jolieaurasreduit", "###jolieaurapicker2");
    }

    // Liste des jobs rangés par catégorie (tanks, soigneurs, DPS, jobs limités, artisanat, récolte).
    private void JobList(uint selected, bool withAll, uint skip, Action<uint> pick)
    {
        if (withAll && ImGui.Selectable("Tous les jobs", selected == 0)) pick(0);

        string? last = null;
        foreach (var (id, name, category) in plugin.Data.Jobs())
        {
            if (id == skip) continue;
            if (category != last)
            {
                last = category;
                Title(category);
            }

            var icon = Jobs.Picture(id);
            ImGui.Image(icon, new Vector2(ImGui.GetTextLineHeight() * 1.4f));
            ImGui.SameLine();
            if (ImGui.Selectable($"{name}##job{id}", selected == id)) pick(id);
        }
    }

    // Nom d'un nouveau groupe : le job, numéroté s'il existe déjà.
    private string NewGroupName(uint job)
    {
        var baseName = job == 0 ? "Groupe" : plugin.Data.JobAbbreviation(job);
        var names = plugin.Groups.Select(g => g.Name).ToHashSet();
        if (job != 0 && !names.Contains(baseName)) return baseName;

        var n = job == 0 ? plugin.Groups.Count + 1 : 2;
        while (names.Contains($"{baseName} {n}")) n++;
        return $"{baseName} {n}";
    }

    private void ApplyToGroup(Group group, Entry selected)
    {
        foreach (var other in group.Entries)
        {
            if (other == selected) continue;
            // Les conditions sont copiées telles quelles (les anciennes options sont déjà converties en règles).
            IconRules.Migrate(other);
            other.Rules = selected.Rules.Select(r => r.Clone()).ToList();
            other.CostMode = selected.CostMode;
            other.Fade = selected.Fade;
            other.FadeAlpha = selected.FadeAlpha;
            if (other.Kind == selected.Kind)
            {
                other.Visibility = selected.Visibility;
                other.HideLocked = selected.HideLocked;
                other.FollowCombo = selected.FollowCombo;
                other.NoAuto = selected.NoAuto;
                other.ComboDim = selected.ComboDim;
                other.KeyMode = selected.KeyMode;
                (other.GlowActive, other.GlowActiveColor) = (selected.GlowActive, selected.GlowActiveColor);
                other.HideInBuffs = selected.HideInBuffs;
                if (selected.Kind != Kind.Cooldown) other.Texts = selected.TextsFor(Config, group).Clone();
            }
        }

        touched = true;
    }

    // --- Expérimental : barres de suivi, façon WeakAuras.
    private Guid? selectedBar;
    private Guid? pickerBar;
    private Guid? pickerRule; // règle de couleur dont on choisit l'effet (avec pickerBar)

    private void OpenBarPicker(TrackerBar bar)
    {
        pickerGroup = null;
        pickerEntry = null;
        pickerGlow = false;
        pickerGroupIcon = false;
        pickerBar = bar.Key;
        pickerRule = null;
        search = string.Empty;
    }

    // Réglages d'une barre. Renvoie vrai quand elle doit être supprimée.
    private uint copySource;

    // Titre de sous-section : un trait puis un texte coloré.
    private static void Title(string text)
    {
        Ui.Section(text);
    }

    // Mini-barre d'actions : les icônes du groupe, à régler une par une sans passer par le jeu.
    // « bare » : nouvelle présentation, dans une carte sans titre.
    private void DrawMiniBar(Group group, bool bare = false)
    {
        if (!bare)
        {
            Ui.Section("Icônes du groupe");
            ImGui.TextColored(Ui.Muted, "Clic : régler à droite. Glisser : ordonner. Clic droit : menu.");
        }

        var player = Plugin.Objects.LocalPlayer;
        var target = Plugin.Targets.Target as IBattleChara;
        var size = new Vector2(ImGui.GetFontSize() * 2.6f);
        var spacing = ImGui.GetStyle().ItemSpacing.X;
        var rects = new List<(Vector2 Min, Vector2 Max, int Index)>();
        var draw = ImGui.GetWindowDrawList();
        var width = bare ? Ui.Right - ImGui.GetCursorScreenPos().X : ImGui.GetContentRegionAvail().X;
        var used = 0f;

        for (var i = 0; i < group.Entries.Count; i++)
        {
            var entry = group.Entries[i];
            if (used + size.X > width && used > 0) used = 0;
            else if (i > 0) ImGui.SameLine();
            used += size.X + spacing;

            var iconId = player != null && !entry.IsItem ? plugin.Data.Read(entry, player, target).IconId : plugin.Data.IconOf(entry, group.JobId);
            if (iconId == 0) iconId = plugin.Data.IconOf(entry, group.JobId);
            if (entry.CustomIcon != 0) iconId = entry.CustomIcon;
            var texture = Plugin.Textures.GetFromGameIcon(new GameIconLookup(iconId)).GetWrapOrEmpty();
            var pos = ImGui.GetCursorScreenPos();
            var (low, high) = Ui.Cut(texture);
            ImGui.Image(texture.Handle, size, low, high);

            ImGui.SetCursorScreenPos(pos);
            // Au relâchement, et seulement sans glisser : choisir une icône remplace cette rangée par ses réglages.
            if (ImGui.InvisibleButton($"##mini{entry.Key}", size) && miniDrag == null) selectedEntry = entry.Key;
            if (ImGui.IsItemActive() && ImGui.IsMouseDragging(ImGuiMouseButton.Left)) { miniDrag = entry; dragIcon = iconId; }
            if (ImGui.IsItemHovered() && miniDrag == null) ImGui.SetTooltip(plugin.Data.EntryName(entry) + "\nGlisser : ordonner. Clic droit : retirer.");

            // Clic droit : retire l'icône directement.
            if (ImGui.IsItemClicked(ImGuiMouseButton.Right))
            {
                var removed = entry;
                later = () => group.Entries.Remove(removed);
                if (selectedEntry == entry.Key) selectedEntry = null;
            }

            // L'icône qu'on déplace s'estompe sur place : elle est montrée sous le curseur.
            if (miniDrag == entry) draw.AddRectFilled(pos, pos + size, ImGui.GetColorU32(new Vector4(0, 0, 0, 0.6f)));

            rects.Add((pos, pos + size, i));
            if (selectedEntry == entry.Key)
                draw.AddRect(pos, pos + size, ImGui.GetColorU32(Ui.Gold), 0, ImDrawFlags.None, 2.5f);
        }

        if (group.Entries.Count > 0 && used + size.X <= width) ImGui.SameLine();
        if (ImGui.Button($"+##mini{group.Key}", size)) OpenPicker(group);

        // L'icône déplacée suit le curseur, et la case visée est encadrée.
        if (miniDrag != null && ImGui.IsMouseDown(ImGuiMouseButton.Left) && group.Entries.Contains(miniDrag))
        {
            var mouse = ImGui.GetMousePos();
            foreach (var (min, max, _) in rects)
            {
                if (mouse.X < min.X || mouse.X > max.X || mouse.Y < min.Y || mouse.Y > max.Y) continue;
                draw.AddRect(min, max, ImGui.GetColorU32(new Vector4(1f, 0.85f, 0.3f, 1f)), 0, ImDrawFlags.None, 2.5f);
                break;
            }

            var texture = Plugin.Textures.GetFromGameIcon(new GameIconLookup(dragIcon)).GetWrapOrEmpty();
            var top = mouse - size / 2;
            var front = ImGui.GetForegroundDrawList();
            var (low, high) = Ui.Cut(texture);
            front.AddImage(texture.Handle, top, top + size, low, high, ImGui.GetColorU32(new Vector4(1, 1, 1, 0.85f)));
            front.AddRect(top, top + size, ImGui.GetColorU32(new Vector4(1f, 0.85f, 0.3f, 1f)), 0, ImDrawFlags.None, 2f);
        }

        // Glisser une icône sur une autre : elle prend sa place.
        if (miniDrag != null && !ImGui.IsMouseDown(ImGuiMouseButton.Left))
        {
            var mouse = ImGui.GetMousePos();
            foreach (var (min, max, index) in rects)
            {
                if (mouse.X < min.X || mouse.X > max.X || mouse.Y < min.Y || mouse.Y > max.Y) continue;
                var from = group.Entries.IndexOf(miniDrag);
                if (from >= 0 && from != index)
                {
                    group.Entries.RemoveAt(from);
                    group.Entries.Insert(index, miniDrag);
                    plugin.Save();
                }

                break;
            }

            miniDrag = null;
        }

    }

    private bool pickerExtra; // l effet choisi s ajoute aux effets suivis au lieu de remplacer le premier
    private IconCond? pickerCond; // condition « effet présent » dont on choisit l'effet

    private void DrawPicker()
    {
        // Une barre de suivi choisit son action ou son effet avec la même liste : un groupe factice lui sert de support.
        var bar = pickerBar is { } barKey ? plugin.Bars.FirstOrDefault(b => b.Key == barKey) : null;
        var group = bar != null ? new Group { Name = "barre", JobId = bar.JobId } : plugin.Placed.FirstOrDefault(g => g.Key == pickerGroup);
        if (group == null) return;

        var open = true;
        pickerJob = group.JobId != 0 ? group.JobId : Plugin.Objects.LocalPlayer?.ClassJob.RowId ?? 0;
        ImGui.SetNextWindowSize(new Vector2(560, 680), ImGuiCond.FirstUseEver);
        var forEntry = pickerEntry is { } key ? group.Entries.FirstOrDefault(e => e.Key == key) : null;
        var title = forEntry != null
            ? (pickerGlow ? (pickerTrack ? $"Effet à suivre sur l'icône : {plugin.Data.EntryName(forEntry)}" : $"Effet de surbrillance : {plugin.Data.EntryName(forEntry)}") : $"{(pickerCombo ? "Deuxième combo" : "Action de remplacement")} : {plugin.Data.EntryName(forEntry)}")
            : bar != null ? "Barre de suivi : action ou effet"
            : pickerGroupIcon ? (customIconEntry != null ? "Icône personnalisée" : $"Icône repère de : {group.Name}") : $"Ajouter à : {group.Name}";
        Escape.Watch("###jolieaurapicker2", ClosePicker);
        if (ImGui.Begin($"{title}###jolieaurapicker2", ref open))
        {
            Ui.Strip();
            ImGui.InputTextWithHint("##search", "Nom du sort ou de l'effet", ref search, 60);

            if (ImGui.BeginTabBar("kinds"))
            {
                var glowFor = pickerGlow ? forEntry : null;
                if (glowFor == null) DrawTab(group, "Recharge", Kind.Cooldown, forEntry);
                if (forEntry == null || glowFor != null)
                {
                    DrawTab(group, "Buff sur moi", Kind.Buff, null, glowFor);
                    DrawTab(group, "Débuff sur la cible", Kind.Debuff, null, glowFor);
                }
                ImGui.EndTabBar();
            }
        }

        ImGui.End();
        if (!open) ClosePicker();
    }

    private uint pickerJob;

    private void DrawTab(Group group, string label, Kind kind, Entry? alternateFor, Entry? glowFor = null)
    {
        if (!Ui.Tab(label)) return;

        var suggest = search.Length < 2;
        if (suggest) ImGui.TextUnformatted("Le job du groupe et son rôle. " + (kind == Kind.Cooldown ? "Tape deux lettres pour chercher dans tout le jeu." : "Tape deux lettres pour chercher."));

        if (kind != Kind.Cooldown)
            ImGui.Checkbox("Tout afficher (hors de mon job)", ref showAllStatuses);

        var job = pickerJob;
        // Actions : du job, non assignables, de rôle, puis les autres ; chaque liste par niveau (une lignée compte au niveau de sa version de base).
        var ordered = kind == Kind.Cooldown
            ? plugin.Data.PickActions(job, suggest ? string.Empty : search)
            : (suggest
                    ? showAllStatuses ? new List<SearchResult>() : plugin.Data.JobStatuses(job).Where(r => plugin.Data.Matches(kind, r))
                    : plugin.Data.SearchStatuses(kind, search, job, showAllStatuses))
                .Select(r => (Result: r, Level: 0u, Shelf: GameData.Shelf.Job)).ToList();
        if (!suggest && ordered.Count == 0) ImGui.TextDisabled("Aucun résultat.");
        GameData.Shelf? section = null;
        foreach (var (result, level, shelf) in ordered)
        {
            if (kind == Kind.Cooldown && section != shelf)
            {
                section = shelf;
                ImGui.Spacing();
                ImGui.TextColored(Ui.Gold, shelf switch
                {
                    GameData.Shelf.Job => $"Actions de {plugin.Data.JobName(job)}",
                    GameData.Shelf.Extra => "Actions non assignables",
                    GameData.Shelf.Role => "Actions de rôle et communes",
                    _ => "Autres jobs et autres actions",
                });
                ImGui.Separator();
            }

            var texture = Plugin.Textures.GetFromGameIcon(new GameIconLookup(result.IconId)).GetWrapOrEmpty();
            var (low, high) = Ui.Cut(texture);
            ImGui.Image(texture.Handle, new Vector2(34), low, high);
            ImGui.SameLine();
            var line = kind == Kind.Cooldown && level > 0 ? $"Nv {level}  {result.Name}" : result.Name;
            if (shelf == GameData.Shelf.Other && plugin.Data.ActionJobs(result.Id) is { Length: > 0 } jobs) line += $"  ({jobs})";
            if (ImGui.Selectable($"{line}##{result.Id}"))
            {
                if (pickerBar is { } chosenBar)
                {
                    // L'onglet choisi donne le type : recharge, buff sur moi ou débuff sur la cible.
                    var tracked = plugin.Bars.FirstOrDefault(b => b.Key == chosenBar);
                    if (tracked != null && pickerRule is { } ruleKey && tracked.Rules.FirstOrDefault(r => r.Key == ruleKey) is { } chosenRule)
                    {
                        chosenRule.BuffId = result.Id;
                        chosenRule.OnTarget = kind == Kind.Debuff;
                    }
                    else if (tracked != null)
                    {
                        tracked.Source = BarSource.Action;
                        tracked.Kind = kind;
                        tracked.Id = result.Id;
                    }

                    pickerBar = null;
                    pickerRule = null;
                }
                else if (pickerGroupIcon)
                {
                    if (customIconEntry is { } customKey && group.Entries.FirstOrDefault(e => e.Key == customKey) is { } customEntry) customEntry.CustomIcon = result.IconId;
                    else group.Icon = result.IconId;
                    customIconEntry = null;
                    pickerGroup = null;
                    pickerGroupIcon = false;
                }
                else if (pickerCond != null)
                {
                    // L'onglet choisi donne le côté : buff sur moi, débuff sur la cible.
                    pickerCond.EffectId = result.Id;
                    pickerCond.OnTarget = kind == Kind.Debuff;
                    pickerCond = null;
                    pickerGroup = null;
                    pickerEntry = null;
                    pickerGlow = false;
                }
                else if (glowFor != null)
                {
                    // De base, l'icône s'allume pendant l'effet choisi ; pas si la surbrillance a été coupée pour les autres effets.
                    var none = !IconRules.Tracks(glowFor).Any();
                    var tint = IconRules.TrackGlow(glowFor);
                    if (pickerTrack && !pickerExtra && glowFor.TrackBuff != 0) IconRules.DropTrackGlow(glowFor, glowFor.TrackBuff, glowFor.TrackBuffOnTarget);
                    if (pickerTrack && pickerExtra)
                    {
                        if (glowFor.TrackBuff == 0) { glowFor.TrackBuff = result.Id; glowFor.TrackBuffOnTarget = kind == Kind.Debuff; }
                        else if (!glowFor.ExtraTracks.Any(t => t.Id == result.Id && t.OnTarget == (kind == Kind.Debuff))) glowFor.ExtraTracks.Add(new TrackedEffect { Id = result.Id, OnTarget = kind == Kind.Debuff });
                        pickerExtra = false;
                    }
                    else if (pickerTrack)
                    {
                        glowFor.TrackBuff = result.Id;
                        glowFor.TrackBuffOnTarget = kind == Kind.Debuff;
                    }
                    else
                    {
                        glowFor.GlowBuff = result.Id;
                        glowFor.GlowBuffOnTarget = kind == Kind.Debuff;
                    }

                    if (pickerTrack && (none || tint != null)) IconRules.SetTrackGlow(glowFor, tint ?? Vector4.One);
                    pickerGroup = null;
                    pickerEntry = null;
                    pickerGlow = false;
                }
                else if (alternateFor != null)
                {
                    // N'importe quelle étape convient : on retient celle qui ouvre le combo.
                    if (pickerCombo) alternateFor.SecondCombo = plugin.Data.ComboStart(result.Id);
                    else alternateFor.Alternate = result.Id;
                    pickerGroup = null;
                    pickerEntry = null;
                }
                else
                {
                    group.Entries.Add(new Entry { Kind = kind, Id = result.Id });
                }

                plugin.Save();
            }
        }

        ImGui.EndTabItem();
    }
}
