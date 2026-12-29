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
        IsOpen = true;
        focused = group.Key;
        editJob = (int)group.JobId;
        bringUp = true;
    }

    // Clic droit sur une icône déverrouillée : son groupe, avec elle choisie.
    public void Focus(Group group, Entry entry)
    {
        Focus(group);
        lastJob = Plugin.Objects.LocalPlayer?.ClassJob.RowId ?? 0;
        (selectedGroup, selectedEntry) = (group.Key, entry.Key);
    }

    // Clic droit sur une jauge déverrouillée.
    public void Focus(TrackerBar bar)
    {
        barLastJob = Plugin.Objects.LocalPlayer?.ClassJob.RowId ?? 0;
        (barJob, selectedBar) = ((int)bar.JobId, bar.Key);
        Show("Jauges de job", 0);
    }

    // Clic droit sur un autre élément déverrouillé : sa page, et le bon onglet.
    public void Show(string id)
    {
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
            "castbar" => ("Incantation", 0),
            "castcible" => ("Incantation", 1),
            "gcdbar" or "lastcast" => ("GCD", -1),
            "sortpret" => ("Sort prêt", -1),
            "cooldowns" => ("Cooldown tracker", -1),
            "inimitie" => ("Liste d'inimitié", -1),
            "experience" => ("Barre d'expérience", -1),
            "annonces" or "conseils" => ("Messages du jeu", -1),
            "boss" => ("Chronologie des boss", -1),
            "rappels" => ("Rappels", -1),
            "journal" => ("Journal", -1),
            "aleas" => ("Carte et quêtes", -1),
            _ => null,
        };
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
    private IFontHandle? settingsFont;
    private IFontHandle? pickerFont;

    internal static IFontHandle MakeFont(float size) =>
        Plugin.PluginInterface.UiBuilder.FontAtlas.NewDelegateFontHandle(e => e.OnPreBuild(tk => tk.AddDalamudDefaultFont(size * ImGuiHelpers.GlobalScale)));

    public void Dispose()
    {
        settingsFont?.Dispose();
        titleFont?.Dispose();
        smallFont?.Dispose();
        previewFonts.Dispose();
        DropRetro();
        pickerFont?.Dispose();
    }

    public void Draw()
    {
        settingsFont ??= MakeFont(19);
        pickerFont ??= MakeFont(21);

        // Ouvrir les réglages déverrouille (grille, déplacement) ; les fermer verrouille pour jouer.
        if (wasOpen != IsOpen)
        {
            Config.Locked = !IsOpen;
            wasOpen = IsOpen;
            plugin.Save();
        }

        if (IsOpen)
        {
            if (!Config.OldSettings) StartRetro();
            try
            {
                using (PushText())
                {
                    if (Config.OldSettings) DrawSettings();
                    else DrawSettingsWindow();
                }
            }
            finally
            {
                Ui.Retro = false;
            }
        }

        Ui.PushStyle();
        using (pickerFont.Available ? pickerFont.Push() : null) DrawPicker();
        Ui.PopStyle();
    }

    private void DrawSettings()
    {
        ImGui.SetNextWindowSize(new Vector2(760, 700), ImGuiCond.FirstUseEver);
        Ui.PushStyle();
        if (ImGui.Begin("JolieAuras###jolieaurasettings2", ref IsOpen))
        {
            var locked = Config.Locked;
            if (ImGui.Checkbox("Verrouiller (à cocher pour jouer)", ref locked))
            {
                Config.Locked = locked;
                plugin.Save();
            }

            ImGui.SameLine();
            if (ImGui.Button("Nouveau design")) { Config.OldSettings = false; plugin.Save(); }

            if (ImGui.BeginTabBar("reglages"))
            {
                // Un clic sur la poignée d'un groupe ramène sur l'onglet des groupes.
                var flags = focused != null ? ImGuiTabItemFlags.SetSelected : ImGuiTabItemFlags.None;
                if (Ui.Tab("Icônes", flags))
                {
                    DrawGroups();
                    ImGui.EndTabItem();
                }

                if (Ui.Tab("Barres"))
                {
                    DrawExperimental();
                    ImGui.EndTabItem();
                }

                if (Ui.Tab("Cooldown tracker"))
                {
                    DrawCooldownTracker();
                    ImGui.EndTabItem();
                }

                if (Ui.Tab("Cast et GCD"))
                {
                    DrawCastTab();
                    ImGui.EndTabItem();
                }

                if (Ui.Tab("Nameplates"))
                {
                    DrawNameplateTab();
                    ImGui.EndTabItem();
                }

                if (Ui.Tab("Journal de combat"))
                {
                    DrawMeterOptions();
                    ImGui.EndTabItem();
                }

                if (Ui.Tab("Textes flottants"))
                {
                    DrawFlyOptions();
                    ImGui.EndTabItem();
                }

                if (Ui.Tab("Options"))
                {
                    DrawOptions();
                    ImGui.EndTabItem();
                }

                if (Ui.Tab("Profils"))
                {
                    DrawProfiles();
                    ImGui.EndTabItem();
                }

                ImGui.EndTabBar();
            }

            // Une seule image suffit à ramener sur l'onglet des groupes : sinon il reste forcé et les autres onglets clignotent.
            focused = null;
        }

        ImGui.End();
        Ui.PopStyle();
    }

    private void DrawGroups()
    {
        // Le sélecteur suit ton job : à l'ouverture, puis à chaque changement de job en jeu.
        var current = Plugin.Objects.LocalPlayer?.ClassJob.RowId ?? 0;
        if (editJob < 0 || current != lastJob)
        {
            lastJob = current;
            editJob = (int)current;
        }
        var job = (uint)editJob;

        ImGui.SetNextItemWidth(220);
        if (ImGui.BeginCombo("Job des groupes", plugin.Data.JobName(job)))
        {
            JobList(job, true, 0, id => editJob = (int)id);
            ImGui.EndCombo();
        }


        ImGui.TextDisabled($"Profil : {plugin.Profile.Name}. Un groupe ne s'affiche qu'avec son job.");

        // Les groupes du job, puis ceux valables pour tous les jobs.
        var available = plugin.Groups.Where(g => g.JobId == job || (job != 0 && g.JobId == 0)).ToList();
        if (focused != null && available.Any(g => g.Key == focused)) selectedGroup = focused;
        var group = available.FirstOrDefault(g => g.Key == selectedGroup) ?? available.FirstOrDefault();
        if (group != null && group.Key != selectedGroup) { selectedGroup = group.Key; selectedEntry = null; }
        focused = null;

        Group? delete = null;
        if (group == null)
        {
            ImGui.Spacing();
            ImGui.TextDisabled("Aucun groupe pour ce job.");
            if (ImGui.Button("Créer un groupe"))
            {
                var first = Group.Create(NewGroupName(job), job, plugin.Groups);
                plugin.Groups.Add(first);
                selectedGroup = first.Key;
                plugin.Save();
            }
        }
        else
        {
            var avail = ImGui.GetContentRegionAvail();
            var gap = ImGui.GetStyle().ItemSpacing.X;
            var leftWidth = (avail.X - gap) * 0.5f;

            if (ImGui.BeginChild("##panneauGroupe", new Vector2(leftWidth, avail.Y), true))
            {
                if (DrawGroupPanel(group, available)) delete = group;
            }

            ImGui.EndChild();
            ImGui.SameLine();
            if (ImGui.BeginChild("##panneauIcone", new Vector2(0, avail.Y), true))
                DrawIconPanel(group);
            ImGui.EndChild();
        }

        if (later != null)
        {
            later();
            later = null;
            plugin.Save();
        }

        if (delete == null) return;

        plugin.Groups.Remove(delete);
        foreach (var child in plugin.Groups.Where(g => g.Parent == delete.Key))
        {
            child.Parent = null;
            child.Position = delete.Position;
        }

        plugin.Save();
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

            // Icône de classe du jeu : 62100 + identifiant du job.
            var icon = Plugin.Textures.GetFromGameIcon(new GameIconLookup(62100 + id)).GetWrapOrEmpty();
            ImGui.Image(icon.Handle, new Vector2(ImGui.GetTextLineHeight() * 1.4f));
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


    // Panneau de gauche : le groupe choisi (sélecteur, icône repère, icônes, disposition, comportement).
    private bool DrawGroupPanel(Group group, List<Group> available)
    {
        Ui.Section("Groupe");

        var iconSide = ImGui.GetFrameHeight();
        var sp = ImGui.GetStyle().ItemSpacing.X;
        var fp = ImGui.GetStyle().FramePadding.X * 2;
        var reserved = (ImGui.CalcTextSize("Renommer").X + fp) + iconSide + (ImGui.CalcTextSize("Supprimer").X + fp) + sp * 3;
        ImGui.SetNextItemWidth(Math.Max(80, ImGui.GetContentRegionAvail().X - reserved));
        var title = group.Enabled ? group.Name : $"{group.Name} (désactivé)";
        if (ImGui.BeginCombo("##groupe", title))
        {
            foreach (var g in available)
            {
                var label = g.JobId == 0 ? $"{g.Name} (tous les jobs)" : g.Name;
                if (!ImGui.Selectable($"{label}###sel{g.Key}", g.Key == group.Key)) continue;
                selectedGroup = g.Key;
                selectedEntry = null;
            }

            ImGui.EndCombo();
        }
        // Clic droit sur le sélecteur : désactiver, dupliquer ou supprimer le groupe.
        if (ImGui.IsItemHovered()) ImGui.SetTooltip("Clic droit : désactiver, dupliquer, supprimer");
        Group? delete = null;
        if (ImGui.BeginPopupContextItem($"##head{group.Key}"))
        {
            if (ImGui.MenuItem(group.Enabled ? "Désactiver le groupe" : "Activer le groupe")) { group.Enabled = !group.Enabled; plugin.Save(); }
            if (ImGui.MenuItem("Dupliquer le groupe"))
            {
                later = () =>
                {
                    var copy = Group.CopyAll(new[] { group }).First();
                    copy.Name = $"{group.Name} (copie)";
                    copy.Parent = null;
                    (copy.Position, copy.AutoPlace) = (group.Position + new Vector2(30, 30), false);
                    plugin.Groups.Add(copy);
                };
            }
            ImGui.Separator();
            if (ImGui.MenuItem("Supprimer le groupe (Maj + clic)") && ImGui.GetIO().KeyShift) delete = group;
            ImGui.EndPopup();
        }

        // À droite du sélecteur : renommer, nouveau groupe (+), supprimer.
        var pad = ImGui.GetStyle().FramePadding.X * 2;
        ImGui.SameLine();
        if (ImGui.Button("Renommer##groupe")) ImGui.OpenPopup("renommer");
        if (ImGui.BeginPopup("renommer"))
        {
            var name = group.Name;
            ImGui.SetNextItemWidth(260);
            if (ImGui.InputText("##nom", ref name, 40)) { group.Name = name; plugin.Save(); }
            if (ImGui.IsItemDeactivated() && ImGui.IsKeyPressed(ImGuiKey.Enter)) ImGui.CloseCurrentPopup();
            ImGui.EndPopup();
        }

        ImGui.SameLine();
        if (ImGui.Button("+##nouveau", new Vector2(iconSide)))
        {
            var created = Group.Create(NewGroupName(group.JobId), group.JobId, plugin.Groups);
            later = () => plugin.Groups.Add(created);
            selectedGroup = created.Key;
            selectedEntry = null;
        }
        if (ImGui.IsItemHovered()) ImGui.SetTooltip("Créer un nouveau groupe");

        ImGui.SameLine();
        ImGui.PushStyleColor(ImGuiCol.Button, new Vector4(0.62f, 0.14f, 0.14f, 1f));
        ImGui.PushStyleColor(ImGuiCol.ButtonHovered, new Vector4(0.80f, 0.20f, 0.20f, 1f));
        ImGui.PushStyleColor(ImGuiCol.ButtonActive, new Vector4(0.90f, 0.25f, 0.25f, 1f));
        var deleteClicked = ImGui.Button("Supprimer##groupe");
        ImGui.PopStyleColor(3);
        if (deleteClicked && ImGui.GetIO().KeyShift) delete = group;
        if (ImGui.IsItemHovered()) ImGui.SetTooltip("Maj + clic pour supprimer le groupe");

        ImGui.PushID(group.Key.ToString());
        if (DrawGroupSettings(group)) delete = group;
        ImGui.PopID();
        return delete != null;
    }

    // Panneau de droite : réglages de l'icône choisie.
    private void DrawIconPanel(Group group)
    {
        var selected = group.Entries.FirstOrDefault(e => e.Key == selectedEntry);
        if (selected == null)
        {
            Ui.Section("Icône");
            ImGui.TextDisabled("Clique sur une icône du groupe pour régler son affichage.");
            return;
        }

        var texture = Plugin.Textures.GetFromGameIcon(new GameIconLookup(selected.CustomIcon != 0 ? selected.CustomIcon : plugin.Data.IconOf(selected, group.JobId))).GetWrapOrEmpty();
        ImGui.Image(texture.Handle, new Vector2(ImGui.GetFrameHeight() * 1.6f));
        if (ImGui.IsItemHovered())
        {
            ImGui.SetMouseCursor(ImGuiMouseCursor.Hand);
            ImGui.SetTooltip(selected.CustomIcon != 0 ? "Clique pour changer l'icône.\nClic droit : remettre l'icône normale." : "Clique pour changer l'icône.");
        }

        if (ImGui.IsItemClicked(ImGuiMouseButton.Left)) { OpenGroupIconPicker(group); customIconEntry = selected.Key; }
        if (ImGui.IsItemClicked(ImGuiMouseButton.Right) && selected.CustomIcon != 0) { selected.CustomIcon = 0; plugin.Save(); }
        ImGui.SameLine();
        ImGui.BeginGroup();
        ImGui.TextUnformatted(plugin.Data.EntryName(selected));
        ImGui.TextColored(Ui.Muted, "Options de cette icône");
        ImGui.EndGroup();

        ImGui.PushID(selected.Key.ToString());
        DrawEntryEditor(group, selected, true);

        ImGui.Spacing();
        ImGui.Separator();
        if (Ui.GoldButton("Appliquer à tout le groupe"))
        {
            ApplyToGroup(group, selected);
            plugin.Save();
        }

        ImGui.SameLine();
        ImGui.TextColored(Ui.Muted, "Copie les réglages de base, jamais l'action ni l'icône.");
        ImGui.PopID();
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
            }
        }

        touched = true;
    }

    // --- Expérimental : barres de suivi, façon WeakAuras.
    private int barJob = -1;
    private uint barLastJob = uint.MaxValue;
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

    private static readonly string[] BarSources = { "Une action, un buff ou un débuff", "Ma mana", "Mes points de vie", "Une jauge de mon job" };

    private void DrawExperimental()
    {
        ImGui.TextColored(new Vector4(1f, 0.7f, 0.3f, 1f), "Fonction en test : elle peut changer ou bouger d'une version à l'autre.");
        ImGui.TextWrapped("Barres de suivi qui se vident, comme dans WeakAuras : le temps restant d'une recharge, d'un buff sur toi ou d'un débuff sur ta cible, ou ta mana et tes points de vie. Déverrouille pour les déplacer à la souris.");
        ImGui.Separator();

        var current = Plugin.Objects.LocalPlayer?.ClassJob.RowId ?? 0;
        if (barJob < 0 || current != barLastJob)
        {
            barLastJob = current;
            barJob = (int)current;
        }

        var job = (uint)barJob;
        ImGui.SetNextItemWidth(220);
        if (ImGui.BeginCombo("Job des barres##bars", plugin.Data.JobName(job)))
        {
            JobList(job, true, 0, id => barJob = (int)id);
            ImGui.EndCombo();
        }


        string BarTitle(TrackerBar b)
        {
            var title = b.Name.Length > 0 ? b.Name
                : b.Source == BarSource.Mana ? "Mana"
                : b.Source == BarSource.Health ? "Points de vie"
                : b.Source == BarSource.Gauge ? Gauges.Find(b.GaugeId)?.Label ?? "Jauge"
                : b.Id != 0 ? plugin.Data.EntryName(new Entry { Kind = b.Kind, Id = b.Id }) : "Barre vide";
            return b.Enabled ? title : $"{title} (désactivée)";
        }

        var bars = plugin.Bars.Where(b => b.JobId == job).ToList();
        var bar = bars.FirstOrDefault(b => b.Key == selectedBar) ?? bars.FirstOrDefault();
        if (bar != null) selectedBar = bar.Key;

        if (bar == null)
        {
            ImGui.Spacing();
            ImGui.TextDisabled("Aucune barre pour ce job.");
            if (ImGui.Button("Créer une barre"))
            {
                var first = new TrackerBar { JobId = job };
                plugin.Bars.Add(first);
                selectedBar = first.Key;
                plugin.Save();
            }

            return;
        }

        // En-tête : sélecteur de barre, renommer, dupliquer, nouvelle barre (+), supprimer.
        TrackerBar? delete = null;
        var style = ImGui.GetStyle();
        var pad = style.FramePadding.X * 2;
        var side = ImGui.GetFrameHeight();
        var reserved = ImGui.CalcTextSize("Renommer").X + pad + ImGui.CalcTextSize("Dupliquer").X + pad + side + ImGui.CalcTextSize("Supprimer").X + pad + style.ItemSpacing.X * 4;
        ImGui.Spacing();
        ImGui.SetNextItemWidth(Math.Max(100, ImGui.GetContentRegionAvail().X - reserved));
        if (ImGui.BeginCombo("##barre", BarTitle(bar)))
        {
            foreach (var b in bars)
                if (ImGui.Selectable($"{BarTitle(b)}###sb{b.Key}", b.Key == bar.Key)) selectedBar = b.Key;
            ImGui.EndCombo();
        }

        ImGui.SameLine();
        if (ImGui.Button("Renommer##barre")) ImGui.OpenPopup("renommerbarre");
        if (ImGui.BeginPopup("renommerbarre"))
        {
            var barName = bar.Name;
            ImGui.SetNextItemWidth(260);
            if (ImGui.InputText("##nombarre", ref barName, 40)) { bar.Name = barName; plugin.Save(); }
            if (ImGui.IsItemDeactivated() && ImGui.IsKeyPressed(ImGuiKey.Enter)) ImGui.CloseCurrentPopup();
            ImGui.EndPopup();
        }

        ImGui.SameLine();
        if (ImGui.Button("Dupliquer##barre"))
        {
            var copy = TrackerBar.CopyAll(new[] { bar })[0];
            copy.Position = bar.Position + new Vector2(0, bar.Height + 6);
            later = () => plugin.Bars.Add(copy);
            selectedBar = copy.Key;
        }

        ImGui.SameLine();
        if (ImGui.Button("+##nouvellebarre", new Vector2(side)))
        {
            var created = new TrackerBar { JobId = job };
            later = () => plugin.Bars.Add(created);
            selectedBar = created.Key;
        }
        if (ImGui.IsItemHovered()) ImGui.SetTooltip("Créer une nouvelle barre");

        ImGui.SameLine();
        ImGui.PushStyleColor(ImGuiCol.Button, new Vector4(0.62f, 0.14f, 0.14f, 1f));
        ImGui.PushStyleColor(ImGuiCol.ButtonHovered, new Vector4(0.80f, 0.20f, 0.20f, 1f));
        ImGui.PushStyleColor(ImGuiCol.ButtonActive, new Vector4(0.90f, 0.25f, 0.25f, 1f));
        var deleteClicked = ImGui.Button("Supprimer##barre");
        ImGui.PopStyleColor(3);
        if (deleteClicked && ImGui.GetIO().KeyShift) delete = bar;
        if (ImGui.IsItemHovered()) ImGui.SetTooltip("Maj + clic pour supprimer la barre");

        // Deux panneaux, comme pour les groupes : à gauche ce que suit la barre et sa place, à droite son apparence.
        var avail = ImGui.GetContentRegionAvail();
        var leftWidth = (avail.X - style.ItemSpacing.X) * 0.5f;
        ImGui.PushID(bar.Key.ToString());
        if (ImGui.BeginChild("##panneauBarre", new Vector2(leftWidth, avail.Y), true)) DrawBarSettings(bar, 0);
        ImGui.EndChild();
        ImGui.SameLine();
        if (ImGui.BeginChild("##panneauApparence", new Vector2(0, avail.Y), true)) DrawBarSettings(bar, 1);
        ImGui.EndChild();
        ImGui.PopID();

        if (later != null)
        {
            later();
            later = null;
            plugin.Save();
        }

        if (delete != null)
        {
            plugin.Bars.Remove(delete);
            selectedBar = null;
            plugin.Save();
        }
    }

    // Réglages d'une barre. Renvoie vrai quand elle doit être supprimée.
    private sealed record BarRule(ColorRule Rule, int Move);

    private static readonly string[] Aligns = { "Centré", "À gauche", "À droite" };

    // Position d'un texte : alignement, puis décalage horizontal et vertical.
    private static bool TextPlace(string id, ref int align, ref int x, ref int y)
    {
        var changed = false;
        if (ImGui.BeginCombo($"Alignement##{id}a", Aligns[Math.Clamp(align, 0, 2)]))
        {
            for (var i = 0; i < Aligns.Length; i++)
                if (ImGui.Selectable(Aligns[i], i == align)) { align = i; changed = true; }
            ImGui.EndCombo();
        }

        changed |= Ui.Int($"Décalage X##{id}x", ref x, -150, 150);
        var rise = -y;
        if (Ui.Int($"Décalage Y##{id}y", ref rise, -60, 60)) { y = -rise; changed = true; }
        return changed;
    }

    private bool DrawBarSettings(TrackerBar bar, int part)
    {
        var changed = false;

        if (part == 0)
        {
        // --- Général : ce que la barre suit.
        Ui.Section("Général");
        var enabled = bar.Enabled;
        if (ImGui.Checkbox("Barre activée", ref enabled)) { bar.Enabled = enabled; changed = true; }

        var source = (int)bar.Source;
        if (ImGui.BeginCombo("Suivre", BarSources[source]))
        {
            for (var s = 0; s < BarSources.Length; s++)
            {
                if (!ImGui.Selectable(BarSources[s], s == source)) continue;
                bar.Source = (BarSource)s;
                changed = true;
            }

            ImGui.EndCombo();
        }

        if (bar.Source == BarSource.Action)
        {
            var what = bar.Id != 0 ? plugin.Data.EntryName(new Entry { Kind = bar.Kind, Id = bar.Id }) : "aucun";
            var kind = bar.Kind switch { Kind.Cooldown => "recharge", Kind.Buff => "buff sur moi", _ => "débuff sur la cible" };
            ImGui.TextUnformatted(bar.Id != 0 ? $"Suivi : {what} ({kind})" : "Rien de choisi pour l'instant.");
            if (ImGui.Button(bar.Id != 0 ? "Changer##what" : "Choisir une action ou un effet##what")) OpenBarPicker(bar);
        }

        if (bar.Source == BarSource.Gauge)
        {
            // Seules les jauges du job de la barre (ou, pour « tous les jobs », de ton job actuel) sont proposées.
            var gaugeJob = bar.JobId != 0 ? bar.JobId : Plugin.Objects.LocalPlayer?.ClassJob.RowId ?? 0;
            var available = Gauges.For(gaugeJob).ToList();
            if (available.Count == 0)
            {
                ImGui.TextDisabled(gaugeJob == 0 ? "Choisis un job (ou connecte-toi) pour voir ses jauges." : "Ce job n'a pas de jauge proposée.");
            }
            else
            {
                var current = Gauges.Find(bar.GaugeId);
                if (ImGui.BeginCombo("Jauge##bar", current != null && current.Job == gaugeJob ? current.Label : "Choisir une jauge"))
                {
                    foreach (var def in available)
                    {
                        if (!ImGui.Selectable(def.Label, def.Id == bar.GaugeId)) continue;
                        Gauges.Choose(bar, def);
                        changed = true;
                    }

                    ImGui.EndCombo();
                }
            }
        }

        if (bar.Source == BarSource.Action && bar.Kind != Kind.Cooldown)
        {
            var maxDuration = bar.MaxDuration;
            if (Ui.Slider("barmaxdur", "Durée max de l'effet (s, 0 = auto)", ref maxDuration, 0, 120)) { bar.MaxDuration = maxDuration; changed = true; }
        }

        var icon = bar.ShowIcon;
        if (ImGui.Checkbox("Afficher l'icône##bar", ref icon)) { bar.ShowIcon = icon; changed = true; }

        // --- Taille et place.
        Ui.Section("Taille et place");
        var width = (int)bar.Width;
            if (Ui.Int("Largeur##bar", ref width, 60, 600)) { bar.Width = width; changed = true; }
        var height = (int)bar.Height;
            if (Ui.Int("Hauteur##bar", ref height, 2, 80)) { bar.Height = height; changed = true; }
        var scale = bar.Scale;
        if (Ui.Int("Échelle (%)##bar", ref scale, 50, 300)) { bar.Scale = scale; changed = true; }
        if (ImGui.IsItemHovered()) ImGui.SetTooltip("Agrandit ou réduit la barre, l'icône, la bordure et les séparations. Le texte garde sa taille.");

        var followed = plugin.Groups.FirstOrDefault(g => g.Key == bar.FollowGroup);
        if (ImGui.BeginCombo("Coller à un groupe d'icônes##bar", followed?.Name ?? "Non"))
        {
            if (ImGui.Selectable("Non", followed == null)) { bar.FollowGroup = null; bar.FollowOffset = Vector2.Zero; changed = true; }
            foreach (var g in plugin.Groups.Where(g => g.JobId == bar.JobId || g.JobId == 0 || bar.JobId == 0))
                if (ImGui.Selectable($"{g.Name}###f{g.Key}", g.Key == bar.FollowGroup)) { bar.FollowGroup = g.Key; bar.FollowBar = null; changed = true; }
            ImGui.EndCombo();
        }

        if (followed != null)
        {
            var above = bar.FollowAbove;
            if (ImGui.Checkbox("Au-dessus du groupe (sinon en dessous)##bar", ref above)) { bar.FollowAbove = above; changed = true; }
            ImGui.SameLine();
            if (ImGui.Button("Recentrer##bar")) { bar.FollowOffset = Vector2.Zero; changed = true; }
            var followGap = bar.FollowGap;
            if (Ui.Int("Espace avec les icônes##bar", ref followGap, 0, 100)) { bar.FollowGap = followGap; changed = true; }
        }

        // Collée à une autre barre : les barres forment un bloc qui bouge avec la barre de départ.
        if (bar.FollowGroup == null)
        {
            var parentBar = plugin.Bars.FirstOrDefault(b => b.Key == bar.FollowBar);
            if (ImGui.BeginCombo("Coller à une autre barre##bar", parentBar != null ? (parentBar.Name.Length > 0 ? parentBar.Name : "Barre") : "Non"))
            {
                if (ImGui.Selectable("Non", parentBar == null)) { bar.FollowBar = null; bar.FollowOffset = Vector2.Zero; changed = true; }
                var index = 0;
                foreach (var other in plugin.Bars)
                {
                    index++;
                    if (other.Key == bar.Key) continue;
                    var otherName = other.Name.Length > 0 ? other.Name : $"Barre {index}";
                    if (ImGui.Selectable($"{otherName}###b{other.Key}", other.Key == bar.FollowBar)) { bar.FollowBar = other.Key; changed = true; }
                }

                ImGui.EndCombo();
            }

            if (parentBar != null)
            {
                string[] sides = { "Au-dessus", "En dessous", "À gauche", "À droite" };
                if (ImGui.BeginCombo("Côté##barside", sides[Math.Clamp(bar.BarSide, 0, 3)]))
                {
                    for (var s = 0; s < sides.Length; s++)
                        if (ImGui.Selectable(sides[s], s == bar.BarSide)) { bar.BarSide = s; changed = true; }
                    ImGui.EndCombo();
                }

                var barGap = bar.FollowGap;
                if (Ui.Int("Espace entre les barres##bar", ref barGap, 0, 100)) { bar.FollowGap = barGap; changed = true; }
                if (ImGui.Button("Recentrer##barfollow")) { bar.FollowOffset = Vector2.Zero; changed = true; }
            }
        }

        }

        if (part == 1)
        {
        // --- Remplissage : couleurs, texture, alerte, état prêt.
        Ui.Section("Apparence");
        var color = bar.Color;
        if (ImGui.ColorEdit4("Couleur de la barre##bar", ref color, ImGuiColorEditFlags.NoInputs | ImGuiColorEditFlags.AlphaBar)) { bar.Color = color; changed = true; }
        if (bar.Source == BarSource.Gauge && Gauges.Find(bar.GaugeId) is { Alt: not null } twoState)
        {
            ImGui.SameLine();
            var altColor = bar.AltColor;
            if (ImGui.ColorEdit4($"Couleur {twoState.AltLabel}##bar", ref altColor, ImGuiColorEditFlags.NoInputs | ImGuiColorEditFlags.AlphaBar)) { bar.AltColor = altColor; changed = true; }
        }
        // Mage noir (Polyglottes) et Sage (Addersgall) : la prochaine charge se remplit petit à petit (plus transparente).
        if (bar.Source == BarSource.Gauge && bar.GaugeId is "blm.polyglot" or "sge.addersgall" or "whm.lily")
        {
            var progress = bar.PolyProgress;
            if (ImGui.Checkbox("Montrer la progression vers la prochaine charge##bar", ref progress)) { bar.PolyProgress = progress; changed = true; }
            if (progress)
            {
                var progressOpacity = bar.PolyProgressOpacity;
                if (Ui.Slider("polyopacity", "Opacité de la progression (%)", ref progressOpacity, 5, 90)) { bar.PolyProgressOpacity = progressOpacity; changed = true; }
            }
        }

        // Mana : prévisualisation du coût du sort en cours d'incantation (tous les jobs).
        if (bar.Source == BarSource.Mana)
        {
            var preview = bar.CostPreview;
            if (ImGui.Checkbox("Prévisualiser le mana dépensé et gagné pendant une incantation##bar", ref preview)) { bar.CostPreview = preview; changed = true; }
            if (preview)
            {
                var previewOpacity = bar.PreviewOpacity;
                if (Ui.Slider("previewopacity", "Opacité de la prévisualisation (%)", ref previewOpacity, 5, 90)) { bar.PreviewOpacity = previewOpacity; changed = true; }
                ImGui.TextDisabled("Gain (Mage noir, sorts de Glace) : estimation selon les charges de Glace ombrale.");
            }
        }

        if (bar.Source == BarSource.Mana)
        {
            var lucid = bar.LucidPreview;
            if (ImGui.Checkbox("Prévisualiser le mana rendu par Rêve lucide##bar", ref lucid)) { bar.LucidPreview = lucid; changed = true; }
        }

        // Mage noir : repère sur la barre de mana.
        if (bar.Source == BarSource.Mana && (bar.JobId == 25 || bar.JobId == 0 && Plugin.Objects.LocalPlayer?.ClassJob.RowId == 25))
        {
            var mark = bar.ManaMark;
            var heartsOn = bar.HeartsColorOn;
            if (ImGui.Checkbox("Autre couleur quand j'ai des Cœurs ombraux##bar", ref heartsOn)) { bar.HeartsColorOn = heartsOn; changed = true; }
            if (heartsOn)
            {
                ImGui.SameLine();
                var heartsColor = bar.HeartsColor;
                if (ImGui.ColorEdit4("Couleur avec Cœurs ombraux##bar", ref heartsColor, ImGuiColorEditFlags.NoInputs | ImGuiColorEditFlags.AlphaBar)) { bar.HeartsColor = heartsColor; changed = true; }
            }

            if (ImGui.Checkbox("Repère de mana (Mage noir)##bar", ref mark)) { bar.ManaMark = mark; changed = true; }
            if (mark)
            {
                var markValue = bar.ManaMarkValue;
                ImGui.SetNextItemWidth(120 * ImGuiHelpers.GlobalScale);
                if (ImGui.InputInt("Valeur du repère (PM)##bar", ref markValue, 100, 1000)) { bar.ManaMarkValue = Math.Clamp(markValue, 0, 10000); changed = true; }
                var markWidth = bar.ManaMarkWidth;
                if (Ui.Slider("manamarkw", "Largeur du repère", ref markWidth, 1, 10)) { bar.ManaMarkWidth = markWidth; changed = true; }
                var markHeight = bar.ManaMarkHeight;
                if (Ui.Slider("manamarkh", "Hauteur du repère (% de la barre)", ref markHeight, 10, 100)) { bar.ManaMarkHeight = markHeight; changed = true; }
                var markColor = bar.ManaMarkColor;
                if (ImGui.ColorEdit4("Couleur du repère##bar", ref markColor, ImGuiColorEditFlags.NoInputs | ImGuiColorEditFlags.AlphaBar)) { bar.ManaMarkColor = markColor; changed = true; }
            }
        }

        var back = bar.BackColor;
        if (ImGui.ColorEdit4("Couleur du fond##bar", ref back, ImGuiColorEditFlags.NoInputs | ImGuiColorEditFlags.AlphaBar)) { bar.BackColor = back; changed = true; }
        var border = bar.Outline;
        if (ImGui.Checkbox("Contour##bar", ref border)) { bar.Outline = border; changed = true; }
        if (bar.Outline)
        {
            var borderWidth = bar.OutlineWidth;
            if (Ui.Float("Épaisseur##border", ref borderWidth, 1, 6, "%.1f")) { bar.OutlineWidth = borderWidth; changed = true; }
            var borderColor = bar.OutlineColor;
            if (ImGui.ColorEdit4("Couleur##border", ref borderColor, ImGuiColorEditFlags.NoInputs | ImGuiColorEditFlags.AlphaBar)) { bar.OutlineColor = borderColor; changed = true; }
        }
        if (ImGui.BeginCombo("Texture##bar", bar.Texture.Length == 0 ? "Unie" : bar.Texture.Replace("perso:", string.Empty) + (bar.Texture.StartsWith("perso:") ? " (perso)" : string.Empty)))
        {
            if (ImGui.Selectable("Unie", bar.Texture.Length == 0)) { bar.Texture = string.Empty; changed = true; }
            foreach (var t in BarsOverlay.Textures)
                if (ImGui.Selectable(t, bar.Texture == t)) { bar.Texture = t; changed = true; }
            foreach (var custom in BarsOverlay.CustomTextures())
                if (ImGui.Selectable($"{custom} (perso)", bar.Texture == "perso:" + custom)) { bar.Texture = "perso:" + custom; changed = true; }
            ImGui.EndCombo();
        }

        if (ImGui.Button("Ouvrir le dossier des textures perso##tex"))
            try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(BarsOverlay.CustomFolder) { UseShellExecute = true }); } catch { }
        if (ImGui.IsItemHovered()) ImGui.SetTooltip("Dépose-y des images PNG : elles apparaissent dans le menu Texture (blanches ou grises, elles sont teintées par la couleur de la barre).");

        var smooth = bar.Smooth;
        if (ImGui.Checkbox("Remplissage en douceur##bar", ref smooth)) { bar.Smooth = smooth; changed = true; }

        var reverse = bar.Reverse;
        if (ImGui.Checkbox("La barre se remplit au lieu de se vider##bar", ref reverse)) { bar.Reverse = reverse; changed = true; }



        // Règles de couleur : sous un seuil, ou quand un effet est présent. La première vraie s'applique.
        ImGui.Spacing();
        ImGui.TextUnformatted("Règles de couleur");
        ImGui.TextColored(Ui.Muted, "La première règle vraie change la couleur de la barre.");
        BarRule? ruleAction = null;
        foreach (var rule in bar.Rules)
        {
            ImGui.PushID(rule.Key.ToString());
            var typeLabels = new[] { "Si inférieur ou égal à", "Effet présent", "Si supérieur ou égal à" };
            ImGui.SetNextItemWidth(200);
            if (ImGui.BeginCombo("##type", typeLabels[rule.Type]))
            {
                for (var i = 0; i < typeLabels.Length; i++)
                    if (ImGui.Selectable(typeLabels[i], i == rule.Type)) { rule.Type = i; changed = true; }
                ImGui.EndCombo();
            }

            ImGui.SameLine();
            if (rule.Type != 1)
            {
                // Seuil en % de la barre ou en valeur réelle (secondes, jauge, mana, points de vie).
                if (rule.UseValue)
                {
                    var value = rule.Value;
                    ImGui.SetNextItemWidth(90);
                    if (ImGui.InputFloat("##val", ref value, 0, 0, "%.1f")) { rule.Value = Math.Max(0, value); changed = true; }
                }
                else
                {
                    var percent = rule.Percent;
                    ImGui.SetNextItemWidth(90);
                    if (ImGui.InputInt("##pct", ref percent, 0, 0)) { rule.Percent = Math.Clamp(percent, 0, 100); changed = true; }
                }

                ImGui.SameLine();
                ImGui.SetNextItemWidth(80);
                if (ImGui.BeginCombo("##unit", rule.UseValue ? "valeur" : "%"))
                {
                    if (ImGui.Selectable("%", !rule.UseValue)) { rule.UseValue = false; changed = true; }
                    if (ImGui.Selectable("valeur", rule.UseValue)) { rule.UseValue = true; changed = true; }
                    ImGui.EndCombo();
                }
            }
            else
            {
                var what = rule.BuffId != 0 ? plugin.Data.EntryName(new Entry { Kind = Kind.Buff, Id = rule.BuffId }) : "choisir un effet";
                if (ImGui.Button($"{what}##effet")) { OpenBarPicker(bar); pickerRule = rule.Key; }
            }

            ImGui.SameLine();
            ImGui.TextUnformatted("couleur =");
            ImGui.SameLine();
            var ruleColor = rule.Color;
            if (ImGui.ColorEdit4("##couleur", ref ruleColor, ImGuiColorEditFlags.NoInputs | ImGuiColorEditFlags.AlphaBar)) { rule.Color = ruleColor; changed = true; }
            ImGui.SameLine();
            if (ImGui.Button("x##retirer")) ruleAction = new BarRule(rule, 0);
            ImGui.SameLine();
            if (ImGui.ArrowButton("##haut", ImGuiDir.Up)) ruleAction = new BarRule(rule, -1);
            ImGui.SameLine();
            if (ImGui.ArrowButton("##bas", ImGuiDir.Down)) ruleAction = new BarRule(rule, 1);
            ImGui.PopID();
        }

        if (ruleAction != null)
        {
            var at = bar.Rules.IndexOf(ruleAction.Rule);
            if (ruleAction.Move == 0) bar.Rules.RemoveAt(at);
            else
            {
                var to = Math.Clamp(at + ruleAction.Move, 0, bar.Rules.Count - 1);
                bar.Rules.RemoveAt(at);
                bar.Rules.Insert(to, ruleAction.Rule);
            }

            changed = true;
        }

        if (ImGui.Button("+ Ajouter une règle##regle")) { bar.Rules.Add(new ColorRule()); changed = true; }
        if (bar.Source == BarSource.Gauge)
        {
            var overflow = bar.Overflow;
            if (ImGui.Checkbox("Montrer l'excédent d'une autre couleur##bar", ref overflow)) { bar.Overflow = overflow; changed = true; }
            if (ImGui.IsItemHovered()) ImGui.SetTooltip("Au-delà du maximum de base, la part en trop repeint les cases (ou la barre) de la couleur d'excédent, sur le fond de la couleur de base.");
            if (bar.Overflow)
            {
                var overflowColor = bar.OverflowColor;
                if (ImGui.ColorEdit4("Couleur de l'excédent##bar", ref overflowColor, ImGuiColorEditFlags.NoInputs | ImGuiColorEditFlags.AlphaBar)) { bar.OverflowColor = overflowColor; changed = true; }
            }
        }

        if (bar.Source == BarSource.Action && bar.Kind == Kind.Cooldown)
        {
            var showReady = bar.ShowReady;
            if (ImGui.Checkbox("Barre pleine quand l'action est disponible##bar", ref showReady)) { bar.ShowReady = showReady; changed = true; }
            if (bar.ShowReady)
            {
                var readyText = bar.ReadyText;
                if (ImGui.Checkbox("Écrire « Prêt » dans la barre##bar", ref readyText)) { bar.ReadyText = readyText; changed = true; }
                var readyColor = bar.ReadyColor;
                if (ImGui.ColorEdit4("Couleur quand l'action est disponible##bar", ref readyColor, ImGuiColorEditFlags.NoInputs | ImGuiColorEditFlags.AlphaBar)) { bar.ReadyColor = readyColor; changed = true; }
            }
        }

        // --- Segments : barre continue avec traits, ou une case par part.
        Ui.Section("Segments");
        var drkMana = bar.Source == BarSource.Mana && (bar.JobId == 32 || bar.JobId == 0 && Plugin.Objects.LocalPlayer?.ClassJob.RowId == 32);
        if (drkMana)
        {
            var darkOn = bar.DarkArtsColorOn;
            if (ImGui.Checkbox("Autre couleur avec Art ténébreux##bar", ref darkOn)) { bar.DarkArtsColorOn = darkOn; changed = true; }
            if (darkOn)
            {
                ImGui.SameLine();
                var darkColor = bar.DarkArtsColor;
                if (ImGui.ColorEdit4("Couleur avec Art ténébreux##bar", ref darkColor, ImGuiColorEditFlags.NoInputs | ImGuiColorEditFlags.AlphaBar)) { bar.DarkArtsColor = darkColor; changed = true; }
            }
        }
        if (drkMana)
        {
            var drkSegments = bar.DrkSegments;
            if (ImGui.Checkbox("Segments de 3000 PM (Chevalier noir)##bar", ref drkSegments))
            {
                bar.DrkSegments = drkSegments;
                if (drkSegments) bar.PartialDim = true;
                changed = true;
            }
        }
        var segmented = bar.Segmented;
        if (ImGui.Checkbox("Barre par segments (une case par part)##bar", ref segmented)) { bar.Segmented = segmented; changed = true; }
        if (bar.Segmented || drkMana && bar.DrkSegments)
        {
            var merged = bar.SegmentMerged;
            if (ImGui.RadioButton("Cases séparées##seg", !merged)) { bar.SegmentMerged = false; changed = true; }
            ImGui.SameLine();
            if (ImGui.RadioButton("Cases fusionnées (trait noir)##seg", merged)) { bar.SegmentMerged = true; changed = true; }
            var count = bar.SegmentCount;
            if (!(drkMana && bar.DrkSegments) && Ui.Int("Nombre de cases##bar", ref count, 1, 30)) { bar.SegmentCount = count; changed = true; }
            var gap = bar.SegmentGap;
            if (!bar.SegmentMerged && Ui.Float("Espace entre les cases##bar", ref gap, 0, 10, "%.1f")) { bar.SegmentGap = gap; changed = true; }
            // Une couleur par case : chaque case se règle seule.
            var own = bar.SegmentColorsOn;
            if (ImGui.Checkbox("Une couleur par case##seg", ref own)) { bar.SegmentColorsOn = own; changed = true; }
            if (bar.SegmentColorsOn)
            {
                var gaugeDef = bar.Source == BarSource.Gauge ? Gauges.Find(bar.GaugeId) : null;
                var cells = drkMana && bar.DrkSegments ? 3
                    : gaugeDef?.Unit == GaugeUnit.Count ? (int)Gauges.MaxFor(gaugeDef, Plugin.Objects.LocalPlayer?.Level ?? 100)
                    : bar.SegmentCount;
                cells = Math.Clamp(cells, 1, 30);
                while (bar.SegmentColors.Count < cells) bar.SegmentColors.Add(bar.Color);
                while (bar.SegmentAltColors.Count < cells) bar.SegmentAltColors.Add(bar.AltColor);
                for (var i = 0; i < cells; i++)
                {
                    var cellColor = bar.SegmentColors[i];
                    var title = $"Case {i + 1}";
                    ImGui.TextUnformatted(title);
                    ImGui.SameLine(130);
                    if (ImGui.ColorEdit4($"##segcolor{i}", ref cellColor, ImGuiColorEditFlags.NoInputs | ImGuiColorEditFlags.AlphaBar)) { bar.SegmentColors[i] = cellColor; changed = true; }
                    if (i % 4 != 3 && i < cells - 1) ImGui.SameLine();
                }
            }
        }
        else
        {
            var split = bar.Split;
            if (ImGui.Checkbox("Traits de séparation##bar", ref split)) { bar.Split = split; changed = true; }
            if (bar.Split)
            {
                var parts = bar.SplitCount;
                if (Ui.Int("Nombre de parts##bar", ref parts, 2, 30)) { bar.SplitCount = parts; changed = true; }
                var lineWidth = bar.SplitWidth;
                if (Ui.Float("Épaisseur des traits##bar", ref lineWidth, 1, 6, "%.1f")) { bar.SplitWidth = lineWidth; changed = true; }
                var lineColor = bar.SplitColor;
                if (ImGui.ColorEdit4("Couleur des traits##bar", ref lineColor, ImGuiColorEditFlags.NoInputs | ImGuiColorEditFlags.AlphaBar)) { bar.SplitColor = lineColor; changed = true; }
            }
        }

        if (bar.Segmented || drkMana && bar.DrkSegments || (bar.Split && bar.SplitCount > 1))
        {
            var dim = bar.PartialDim;
            if (ImGui.Checkbox("Part en cours de remplissage plus transparente##bar", ref dim)) { bar.PartialDim = dim; changed = true; }
            if (bar.PartialDim)
            {
                var dimColor = bar.PartialColor;
                if (ImGui.ColorEdit4("Couleur de la part en cours##bar", ref dimColor, ImGuiColorEditFlags.NoInputs | ImGuiColorEditFlags.AlphaBar)) { bar.PartialColor = dimColor; changed = true; }
            }
        }

        // --- Texte : police, taille, contour, puis le nom et le temps chacun à sa place.
        Ui.Section("Texte");
        var font = bar.TextFont;
        if (FontCombo("bartext", ref font)) { bar.TextFont = font; changed = true; }
        var textSize = bar.TextSize;
        if (Ui.Int("Taille##bartext", ref textSize, 8, 40)) { bar.TextSize = textSize; changed = true; }
        var outline = bar.TextOutline;
        var outlineColor = bar.TextOutlineColor;
        var outlineWidth = bar.TextOutlineWidth;
        if (OutlineEdit("bartext", "Contour du texte", ref outline, "Couleur du contour", ref outlineColor, ref outlineWidth))
        {
            bar.TextOutline = outline;
            bar.TextOutlineColor = outlineColor;
            bar.TextOutlineWidth = outlineWidth;
            changed = true;
        }

        var format = bar.TextFormat;
        if (ImGui.InputTextWithHint("Texte libre##bar", "[nom] [temps] [valeur] [max]", ref format, 80)) { bar.TextFormat = format; changed = true; }
        if (ImGui.IsItemHovered()) ImGui.SetTooltip("Laisse vide pour le texte habituel. Balises : [nom] [temps] [pourcent] [valeur] [max] [manque] ; ajoute :court pour 8.4k (ex. [valeur:court]).");

        ImGui.Spacing();
        var showName = bar.ShowName;
        if (ImGui.Checkbox("Afficher le nom##bar", ref showName)) { bar.ShowName = showName; changed = true; }
        if (bar.ShowName)
        {
            var nameAlign = bar.NameAlign; var nameX = bar.NameX; var nameY = bar.NameY;
            if (TextPlace("nom", ref nameAlign, ref nameX, ref nameY)) { bar.NameAlign = nameAlign; bar.NameX = nameX; bar.NameY = nameY; changed = true; }
            var text = bar.TextColor;
            if (ImGui.ColorEdit4("Couleur du nom##bar", ref text, ImGuiColorEditFlags.NoInputs | ImGuiColorEditFlags.AlphaBar)) { bar.TextColor = text; changed = true; }
        }

        ImGui.Spacing();
        var showTime = bar.ShowTime;
        if (ImGui.Checkbox("Afficher le Timer/Stacks##bar", ref showTime)) { bar.ShowTime = showTime; changed = true; }
        if (bar.ShowTime)
        {
            var timeAlign = bar.TimeAlign; var timeX = bar.TimeX; var timeY = bar.TimeY;
            if (TextPlace("temps", ref timeAlign, ref timeX, ref timeY)) { bar.TimeAlign = timeAlign; bar.TimeX = timeX; bar.TimeY = timeY; changed = true; }
            var timeColor = bar.TimeColor;
            if (ImGui.ColorEdit4("Couleur du Timer/Stacks##bar", ref timeColor, ImGuiColorEditFlags.NoInputs | ImGuiColorEditFlags.AlphaBar)) { bar.TimeColor = timeColor; changed = true; }
        }
            ImGui.Spacing();
            ImGui.Separator();
            if (Ui.GoldButton("Appliquer le style aux autres barres de ce job##style"))
            {
                foreach (var other in plugin.Bars.Where(b => b.JobId == bar.JobId && b != bar))
                {
                    other.Width = bar.Width; other.Height = bar.Height; other.Scale = bar.Scale;
                    other.Outline = bar.Outline; other.OutlineWidth = bar.OutlineWidth; other.OutlineColor = bar.OutlineColor;
                    other.BackColor = bar.BackColor; other.Texture = bar.Texture;
                    other.SegmentMerged = bar.SegmentMerged; other.SegmentGap = bar.SegmentGap;
                    other.TextSize = bar.TextSize; other.TextFont = bar.TextFont;
                    other.TextOutline = bar.TextOutline; other.TextOutlineColor = bar.TextOutlineColor; other.TextOutlineWidth = bar.TextOutlineWidth;
                }

                changed = true;
            }

            ImGui.TextColored(Ui.Muted, "Taille, bordure, fond, texture et texte. Jamais la couleur, ni ce que la barre suit.");

        }

        if (part == 0)
        {
        // --- Visibilité.
        Ui.Section("Visibilité");
        if (bar.Source is BarSource.Action or BarSource.Gauge)
        {
            var hide = bar.HideWhenIdle;
            if (ImGui.Checkbox("Masquer quand rien à suivre (effet absent, action prête, jauge vide)##bar", ref hide)) { bar.HideWhenIdle = hide; changed = true; }
        }

        var combat = bar.CombatOnly;
        if (ImGui.Checkbox("Seulement en combat##bar", ref combat)) { bar.CombatOnly = combat; changed = true; }

        }

        if (changed) plugin.Save();
        return false;
    }

    private void DrawProfiles()
    {
        var known = plugin.CharacterId != 0 && Config.Characters.TryGetValue(plugin.CharacterId, out var character);
        ImGui.TextUnformatted($"Personnage : {(known ? Config.Characters[plugin.CharacterId] : "non connecté")}");
        ImGui.TextWrapped("Un profil contient des groupes. Plusieurs personnages peuvent utiliser le même profil ; chaque personnage a son profil actif.");
        ImGui.Separator();

        if (ImGui.BeginCombo("Profil de ce personnage", plugin.Profile.Name))
        {
            foreach (var profile in Config.Profiles.ToList())
                if (ImGui.Selectable($"{profile.Name}##{profile.Key}", profile == plugin.Profile)) plugin.Assign(profile);
            ImGui.EndCombo();
        }

        var current = plugin.Profile;
        if (ImGui.Button("Nouveau profil"))
        {
            var job = Plugin.Objects.LocalPlayer?.ClassJob.RowId ?? 0;
            var created = new Profile
            {
                Name = $"Profil {Config.Profiles.Count + 1}",
                Groups = new List<Group> { Group.Create(job == 0 ? "Groupe 1" : plugin.Data.JobAbbreviation(job), job) },
            };
            Config.Profiles.Add(created);
            plugin.Assign(created);
        }

        ImGui.SameLine();
        if (ImGui.Button("Renommer##profil")) ImGui.OpenPopup("renommerprofil");
        if (ImGui.BeginPopup("renommerprofil"))
        {
            var name = current.Name;
            ImGui.SetNextItemWidth(260);
            if (ImGui.IsWindowAppearing()) ImGui.SetKeyboardFocusHere();
            if (ImGui.InputText("##nomprofil", ref name, 40)) { current.Name = name; plugin.Save(); }
            if (ImGui.IsItemDeactivated() && ImGui.IsKeyPressed(ImGuiKey.Enter)) ImGui.CloseCurrentPopup();
            ImGui.EndPopup();
        }

        ImGui.SameLine();
        if (ImGui.Button("Dupliquer"))
        {
            var copy = new Profile { Name = $"{current.Name} (copie)", Groups = Group.CopyAll(current.Groups), Bars = TrackerBar.CopyAll(current.Bars) };
            Config.Profiles.Add(copy);
            plugin.Assign(copy);
        }

        ImGui.SameLine();
        ImGui.BeginDisabled(Config.Profiles.Count <= 1);
        if (ImGui.Button("Supprimer (Ctrl + clic)") && ImGui.GetIO().KeyCtrl)
        {
            Config.Profiles.Remove(current);
            foreach (var id in Config.Assignments.Where(a => a.Value == current.Key).Select(a => a.Key).ToList())
                Config.Assignments.Remove(id);
            if (Config.DefaultProfile == current.Key) Config.DefaultProfile = Config.Profiles[0].Key;
            plugin.Save();
        }

        ImGui.EndDisabled();

        ImGui.Separator();
        ImGui.TextUnformatted("Personnages qui utilisent ce profil :");
        var users = Config.Assignments.Where(a => a.Value == current.Key)
            .Select(a => Config.Characters.TryGetValue(a.Key, out var n) ? n : a.Key.ToString())
            .ToList();
        if (Config.DefaultProfile == current.Key) users.Add("tous ceux sans choix");
        foreach (var user in users) ImGui.BulletText(user);
    }

    private void DrawOptions()
    {
        if (!ImGui.BeginTabBar("optionsTabs")) return;

        if (Ui.Tab("Général"))
        {
            DrawGeneral();
            ImGui.EndTabItem();
        }

        if (Ui.Tab("Recharge et surbrillance"))
        {
            DrawStyle();
            ImGui.EndTabItem();
        }

        if (Ui.Tab("Textes"))
        {
            DrawTexts();
            ImGui.EndTabItem();
        }

        if (Ui.Tab("Curseur"))
        {
            DrawCursor();
            ImGui.EndTabItem();
        }

        if (Ui.Tab("Outils"))
        {
            DrawTools();
            ImGui.EndTabItem();
        }

        ImGui.EndTabBar();
    }

    private void DrawFlyOptions()
    {
        var changed = false;
        Ui.Section("Textes flottants (expérimental)");
        ImGui.TextWrapped("Les chiffres de tes coups et de tes soins sont dessinés par JolieAuras au-dessus de la cible, avec ta police, tes couleurs et ton animation.");
        var on = Config.FlyEnabled;
        if (ImGui.Checkbox("Activer les textes flottants##fly", ref on)) { Config.FlyEnabled = on; changed = true; }
        var preview = Config.FlyPreview;
        if (ImGui.Checkbox("Aperçu au-dessus de ta cible (tant que les réglages sont ouverts)##fly", ref preview)) { Config.FlyPreview = preview; changed = true; }
        var hide = Config.FlyHideGame;
        if (ImGui.Checkbox("Cacher les chiffres du jeu remplacés##fly", ref hide)) { Config.FlyHideGame = hide; changed = true; }

        ImGui.Spacing();
        var flyTabs = ImGui.BeginTabBar("flytabs");
        if (flyTabs && Ui.Tab("Dégâts##fly"))
        {
        Ui.Section("Coups");
        var damageSize = Config.FlyDamageSize > 0 ? Config.FlyDamageSize : Config.FlySize;
        if (Ui.Slider("flydamagesize", "Taille du texte des dégâts", ref damageSize, 10, 80)) { Config.FlyDamageSize = damageSize; changed = true; }
        var pets = Config.FlyPets;
        if (ImGui.Checkbox("Inclure ton familier##fly", ref pets)) { Config.FlyPets = pets; changed = true; }
        var autos = Config.FlyAutoAttacks;
        if (ImGui.Checkbox("Afficher les dégâts des attaques automatiques (décoché : retirés, aussi ceux du jeu)##fly", ref autos)) { Config.FlyAutoAttacks = autos; changed = true; }
        var minDamage = Config.FlyMinDamage;
        ImGui.SetNextItemWidth(160 * ImGuiHelpers.GlobalScale);
        if (ImGui.InputInt("Cacher les coups sous ce montant (0 = tous affichés)##fly", ref minDamage, 1000, 10000)) { Config.FlyMinDamage = Math.Max(0, minDamage); changed = true; }

        Ui.Section("Types de coups affichés");
        var showNormal = Config.FlyShowNormal;
        if (ImGui.Checkbox("Coups normaux##flyshow", ref showNormal)) { Config.FlyShowNormal = showNormal; changed = true; }
        ImGui.SameLine();
        var showCrit = Config.FlyShowCrit;
        if (ImGui.Checkbox("Critiques##flyshow", ref showCrit)) { Config.FlyShowCrit = showCrit; changed = true; }
        ImGui.SameLine();
        var showDirect = Config.FlyShowDirect;
        if (ImGui.Checkbox("Coups directs##flyshow", ref showDirect)) { Config.FlyShowDirect = showDirect; changed = true; }
        ImGui.SameLine();
        var showCritDirect = Config.FlyShowCritDirect;
        if (ImGui.Checkbox("Critiques directs##flyshow", ref showCritDirect)) { Config.FlyShowCritDirect = showCritDirect; changed = true; }
        ImGui.TextDisabled("Décoché : ce type de coup ne s'affiche plus du tout (ni JolieAuras, ni le jeu).");

        Ui.Section("Couleurs des dégâts");
        var normal = Config.FlyColor;
        if (ImGui.ColorEdit4("Normal##fly", ref normal, ImGuiColorEditFlags.NoInputs | ImGuiColorEditFlags.AlphaBar)) { Config.FlyColor = normal; changed = true; }
        ImGui.SameLine();
        var crit = Config.FlyCritColor;
        if (ImGui.ColorEdit4("Critique##fly", ref crit, ImGuiColorEditFlags.NoInputs | ImGuiColorEditFlags.AlphaBar)) { Config.FlyCritColor = crit; changed = true; }
        ImGui.SameLine();
        var direct = Config.FlyDirectColor;
        if (ImGui.ColorEdit4("Coup direct##fly", ref direct, ImGuiColorEditFlags.NoInputs | ImGuiColorEditFlags.AlphaBar)) { Config.FlyDirectColor = direct; changed = true; }
        ImGui.SameLine();
        var critDirect = Config.FlyCritDirectColor;
        if (ImGui.ColorEdit4("Critique direct##fly", ref critDirect, ImGuiColorEditFlags.NoInputs | ImGuiColorEditFlags.AlphaBar)) { Config.FlyCritDirectColor = critDirect; changed = true; }

        Ui.Section("Dégâts sur la durée (DoT)");
        var dots = Config.FlyTicks;
        if (ImGui.Checkbox("Afficher mes DoT (ticks sur la durée)##fly", ref dots)) { Config.FlyTicks = dots; changed = true; }
        var hideDots = Config.FlyHideGameDots;
        if (ImGui.Checkbox("Cacher les DoT et autres dégâts du jeu (aussi ceux sur toi)##fly", ref hideDots)) { Config.FlyHideGameDots = hideDots; changed = true; }

        Ui.Section("Dégâts subis");
        var hideTaken = Config.FlyHideGameTaken;
        if (ImGui.Checkbox("Cacher les dégâts que je subis (texte du jeu)##fly", ref hideTaken)) { Config.FlyHideGameTaken = hideTaken; changed = true; }
        var hideMiss = Config.FlyHideGameMiss;
        if (ImGui.Checkbox("Cacher « Esquive », « Raté », « Renvoi », « Interrompu »…##fly", ref hideMiss)) { Config.FlyHideGameMiss = hideMiss; changed = true; }

            ImGui.EndTabItem();
        }

        if (flyTabs && Ui.Tab("Soins##fly"))
        {
        Ui.Section("Soins");
        var healSize = Config.FlyHealSize > 0 ? Config.FlyHealSize : Config.FlySize;
        if (Ui.Slider("flyhealsize", "Taille du texte des soins et boucliers", ref healSize, 10, 80)) { Config.FlyHealSize = healSize; changed = true; }
        var heals = Config.FlyHeals;
        if (ImGui.Checkbox("Afficher tes soins au-dessus de la cible soignée##fly", ref heals)) { Config.FlyHeals = heals; changed = true; }
        if (heals)
        {
            var healsOthers = Config.FlyHealsOnOthers;
            if (ImGui.Checkbox("Aussi les soins sur les autres (décoché : seulement sur toi)##fly", ref healsOthers)) { Config.FlyHealsOnOthers = healsOthers; changed = true; }
            var healPlus = Config.FlyHealPlus;
            if (ImGui.Checkbox("Signe + devant le chiffre##fly", ref healPlus)) { Config.FlyHealPlus = healPlus; changed = true; }
            var minHeal = Config.FlyMinHeal;
            ImGui.SetNextItemWidth(160 * ImGuiHelpers.GlobalScale);
            if (ImGui.InputInt("Cacher les soins sous ce montant (0 = tous affichés)##fly", ref minHeal, 500, 5000)) { Config.FlyMinHeal = Math.Max(0, minHeal); changed = true; }
            var healColor = Config.FlyHealColor;
            if (ImGui.ColorEdit4("Couleur des soins##fly", ref healColor, ImGuiColorEditFlags.NoInputs | ImGuiColorEditFlags.AlphaBar)) { Config.FlyHealColor = healColor; changed = true; }
            ImGui.TextDisabled("Les chiffres de soin du jeu remplacés sont cachés si « Cacher les chiffres du jeu remplacés » est coché.");

            Ui.Section("Soins sur la durée (HoT)");
            var hots = Config.FlyHots;
            if (ImGui.Checkbox("Afficher mes HoT (soins sur la durée)##fly", ref hots)) { Config.FlyHots = hots; changed = true; }

            Ui.Section("Boucliers");
            var shields = Config.FlyShields;
            if (ImGui.Checkbox("Pourcentage de bouclier que tu poses (PV max), entre parenthèses##fly", ref shields)) { Config.FlyShields = shields; changed = true; }
            if (shields)
            {
                ImGui.SameLine();
                var shieldColor = Config.FlyShieldColor;
                if (ImGui.ColorEdit4("Couleur des boucliers##fly", ref shieldColor, ImGuiColorEditFlags.NoInputs | ImGuiColorEditFlags.AlphaBar)) { Config.FlyShieldColor = shieldColor; changed = true; }
            }
        }

        Ui.Section("Soins reçus");
        var hideHealsTaken = Config.FlyHideGameHealsTaken;
        if (ImGui.Checkbox("Cacher les soins reçus sur moi qui ne viennent pas de moi##fly", ref hideHealsTaken)) { Config.FlyHideGameHealsTaken = hideHealsTaken; changed = true; }

            ImGui.EndTabItem();
        }

        if (flyTabs && Ui.Tab("Autres##fly"))
        {
        Ui.Section("Chiffres");
        var delay = Config.FlyDelay;
        if (Ui.Slider("flydelay", "Délai avant d'afficher le chiffre (dixièmes de seconde)", ref delay, 0, 20)) { Config.FlyDelay = delay; changed = true; }
        var shortNumbers = Config.FlyShort;
        if (ImGui.Checkbox("Chiffres abrégés (12,3k)##fly", ref shortNumbers)) { Config.FlyShort = shortNumbers; changed = true; }
        var marks = Config.FlyMarks;
        if (ImGui.Checkbox("Marques : ! critique, * coup direct, !! les deux##fly", ref marks)) { Config.FlyMarks = marks; changed = true; }
        var icons = Config.FlyIcons;
        if (ImGui.Checkbox("Icône de la compétence à côté du chiffre##fly", ref icons)) { Config.FlyIcons = icons; changed = true; }
        var names = Config.FlyNames;
        if (ImGui.Checkbox("Nom de la compétence à côté du chiffre##fly", ref names)) { Config.FlyNames = names; changed = true; }
        if (names)
        {
            ImGui.SameLine();
            var nameColor = Config.FlyNameColor;
            if (ImGui.ColorEdit4("Couleur du nom##fly", ref nameColor, ImGuiColorEditFlags.NoInputs | ImGuiColorEditFlags.AlphaBar)) { Config.FlyNameColor = nameColor; changed = true; }
        }

        Ui.Section("Autres textes du jeu à cacher");
        var hideStatus = Config.FlyHideGameStatus;
        if (ImGui.Checkbox("Cacher les buffs et débuffs du jeu##fly", ref hideStatus)) { Config.FlyHideGameStatus = hideStatus; changed = true; }
        var hideExp = Config.FlyHideGameExp;
        if (ImGui.Checkbox("Cacher les gains d'expérience du jeu##fly", ref hideExp)) { Config.FlyHideGameExp = hideExp; changed = true; }
        var hideRes = Config.FlyHideGameResource;
        if (ImGui.Checkbox("Cacher les gains de PM du jeu##fly", ref hideRes)) { Config.FlyHideGameResource = hideRes; changed = true; }

        Ui.Section("Texte");
        var current = Config.FlyFont;
        if (ImGui.BeginCombo("Police##fly", Fonts.Choices.FirstOrDefault(c => c.Name == current).Label ?? current))
        {
            foreach (var (name, label) in Fonts.Choices)
                if (ImGui.Selectable(label, name == current)) { Config.FlyFont = name; changed = true; }
            ImGui.EndCombo();
        }

        var critSize = Config.FlyCritSize;
        if (Ui.Slider("flycritsize", "Taille des critiques (%)", ref critSize, 100, 250)) { Config.FlyCritSize = critSize; changed = true; }
        var outline = Config.FlyOutline;
        if (ImGui.Checkbox("Contour##fly", ref outline)) { Config.FlyOutline = outline; changed = true; }
        if (outline)
        {
            var width = Config.FlyOutlineWidth;
            if (Ui.Slider("flyoutlinew", "Épaisseur du contour", ref width, 1, 4)) { Config.FlyOutlineWidth = width; changed = true; }
            var edge = Config.FlyOutlineColor;
            if (ImGui.ColorEdit4("Couleur du contour##fly", ref edge, ImGuiColorEditFlags.NoInputs | ImGuiColorEditFlags.AlphaBar)) { Config.FlyOutlineColor = edge; changed = true; }
        }

        Ui.Section("Animation");
        var duration = Config.FlyDuration;
        if (Ui.Slider("flyduration", "Durée (dixièmes de seconde)", ref duration, 3, 40)) { Config.FlyDuration = duration; changed = true; }
        var rise = Config.FlyRise;
        if (Ui.Slider("flyrise", "Hauteur de montée", ref rise, 0, 200)) { Config.FlyRise = rise; changed = true; }
        var spread = Config.FlyLaneGap;
        if (Ui.Slider("flyspread", "Écart entre deux chiffres simultanés", ref spread, 0, 150)) { Config.FlyLaneGap = spread; changed = true; }
        var randomZone = Config.FlyRandom;
        if (Ui.Slider("flyrandom", "Zone d'apparition aléatoire (0 = toujours au même endroit)", ref randomZone, 0, 120)) { Config.FlyRandom = randomZone; changed = true; }
        var offsetX = Config.FlyOffsetX;
        if (Ui.Slider("flyoffx", "Décalage horizontal (− gauche, + droite)", ref offsetX, -300, 300)) { Config.FlyOffsetX = offsetX; changed = true; }
        var offsetY = -Config.FlyOffsetY;
        if (Ui.Slider("flyoffy", "Décalage vertical (− bas, + haut)", ref offsetY, -300, 300)) { Config.FlyOffsetY = -offsetY; changed = true; }
        var height = Config.FlyHeight;
        if (Ui.Slider("flyheight", "Hauteur au-dessus de l'ennemi", ref height, 0, 80)) { Config.FlyHeight = height; changed = true; }


            ImGui.EndTabItem();
        }

        if (flyTabs) ImGui.EndTabBar();

        if (changed) plugin.Save();
    }

    // Journal de combat (IINACT) : connexion, apparence des lignes, aperçu.
    private void DrawMeterOptions()
    {
        var changed = false;

        Ui.Section("Journal de combat");
        var meterOn = Config.MeterEnabled;
        if (ImGui.Checkbox("Journal de combat (il faut IINACT)", ref meterOn)) { Config.MeterEnabled = meterOn; changed = true; }
        ImGui.TextDisabled(plugin.MeterStatus);
        var visible = !Config.MeterHidden;
        var elementColors = Config.MeterElementColors;
        if (ImGui.Checkbox("Journal détaillé (J) : barres de dégâts colorées selon l'élément (feu, glace, foudre…)##meter", ref elementColors)) { Config.MeterElementColors = elementColors; changed = true; }
        if (ImGui.Checkbox("Afficher la fenêtre (le bouton « - » la cache ; clic droit sur le bouton rond ou /ja degats pour la réafficher)", ref visible)) { Config.MeterHidden = !visible; changed = true; }
        var preview = Config.MeterPreview;
        if (ImGui.Checkbox("Aperçu : fausses lignes pour régler l'apparence (tant que les réglages sont ouverts)", ref preview)) { Config.MeterPreview = preview; changed = true; }
        var hideEmpty = Config.MeterHideEmpty;
        if (ImGui.Checkbox("Cacher la fenêtre tant qu'il n'y a aucun combat", ref hideEmpty)) { Config.MeterHideEmpty = hideEmpty; changed = true; }
        var rank = Config.MeterShowRank;
        if (ImGui.Checkbox("Numéro de classement devant le nom", ref rank)) { Config.MeterShowRank = rank; changed = true; }
        var jobIcons = Config.MeterJobIcons;
        if (ImGui.Checkbox("Icône du job devant le nom", ref jobIcons)) { Config.MeterJobIcons = jobIcons; changed = true; }

        Ui.Section("Fenêtre");
        var meterOpacity = Config.MeterOpacity;
        if (Ui.Slider("meteropacity", "Opacité du fond (%)", ref meterOpacity, 0, 100)) { Config.MeterOpacity = meterOpacity; changed = true; }
        var windowBorder = Config.MeterWindowBorderColor;
        if (ImGui.ColorEdit4("Contour de la fenêtre##meter", ref windowBorder, ImGuiColorEditFlags.NoInputs | ImGuiColorEditFlags.AlphaBar)) { Config.MeterWindowBorderColor = windowBorder; changed = true; }

        Ui.Section("Lignes");
        var rowHeight = Config.MeterRowHeight;
        if (Ui.Slider("meterrow", "Hauteur des lignes", ref rowHeight, 12, 60)) { Config.MeterRowHeight = rowHeight; changed = true; }
        var rowGap = Config.MeterRowGap;
        if (Ui.Slider("metergap", "Espace entre les lignes", ref rowGap, 0, 10)) { Config.MeterRowGap = rowGap; changed = true; }
        var barOpacity = Config.MeterBarOpacity;
        if (Ui.Slider("meterbaropacity", "Opacité des barres (%)", ref barOpacity, 10, 100)) { Config.MeterBarOpacity = barOpacity; changed = true; }
        var rowBg = Config.MeterRowBg;
        if (ImGui.ColorEdit4("Fond des lignes##meter", ref rowBg, ImGuiColorEditFlags.NoInputs | ImGuiColorEditFlags.AlphaBar)) { Config.MeterRowBg = rowBg; changed = true; }

        var texture = Config.MeterTexture;
        if (ImGui.BeginCombo("Texture##meter", texture.Length == 0 ? "Unie" : texture.Replace("perso:", string.Empty) + (texture.StartsWith("perso:") ? " (perso)" : string.Empty)))
        {
            if (ImGui.Selectable("Unie", texture.Length == 0)) { Config.MeterTexture = string.Empty; changed = true; }
            foreach (var t in BarsOverlay.Textures)
                if (ImGui.Selectable(t, texture == t)) { Config.MeterTexture = t; changed = true; }
            foreach (var custom in BarsOverlay.CustomTextures())
                if (ImGui.Selectable($"{custom} (perso)", texture == "perso:" + custom)) { Config.MeterTexture = "perso:" + custom; changed = true; }
            ImGui.EndCombo();
        }

        var border = Config.MeterBorder;
        if (ImGui.Checkbox("Contour des lignes##meter", ref border)) { Config.MeterBorder = border; changed = true; }
        if (Config.MeterBorder)
        {
            var borderWidth = Config.MeterBorderWidth;
            if (Ui.Slider("meterborder", "Épaisseur du contour", ref borderWidth, 1, 4)) { Config.MeterBorderWidth = borderWidth; changed = true; }
            var borderColor = Config.MeterBorderColor;
            if (ImGui.ColorEdit4("Couleur et opacité du contour##meter", ref borderColor, ImGuiColorEditFlags.NoInputs | ImGuiColorEditFlags.AlphaBar)) { Config.MeterBorderColor = borderColor; changed = true; }
        }

        // Chaque texte se règle à part : police, taille, couleur.
        bool MeterFontCombo(string id, ref string current)
        {
            var selected = current;
            var picked = false;
            if (ImGui.BeginCombo($"Police##{id}", selected.Length == 0 ? "Dalamud (comme les réglages)" : Fonts.Choices.FirstOrDefault(c => c.Name == selected).Label ?? selected))
            {
                if (ImGui.Selectable("Dalamud (comme les réglages)", selected.Length == 0)) { current = string.Empty; picked = true; }
                foreach (var (name, label) in Fonts.Choices)
                    if (ImGui.Selectable(label, name == selected)) { current = name; picked = true; }
                ImGui.EndCombo();
            }

            return picked;
        }

        // Contour d'un texte : case, épaisseur et couleur.
        void OutlineControls(string id, bool on, int width, Vector4 color, Action<bool> setOn, Action<int> setWidth, Action<Vector4> setColor)
        {
            if (ImGui.Checkbox($"Contour##{id}", ref on)) { setOn(on); changed = true; }
            if (!on) return;
            if (Ui.Slider($"{id}w", "Épaisseur du contour", ref width, 1, 4)) { setWidth(width); changed = true; }
            if (ImGui.ColorEdit4($"Couleur du contour##{id}", ref color, ImGuiColorEditFlags.NoInputs | ImGuiColorEditFlags.AlphaBar)) { setColor(color); changed = true; }
        }

        ImGui.Spacing();
        if (ImGui.CollapsingHeader("Titre de la fenêtre##metertitlehdr"))
        {
            var showTitle = Config.MeterShowTitle;
            if (ImGui.Checkbox("Afficher##metertitleshow", ref showTitle)) { Config.MeterShowTitle = showTitle; changed = true; }
            var titleFont = Config.MeterTitleFont;
            if (MeterFontCombo("metertitle", ref titleFont)) { Config.MeterTitleFont = titleFont; changed = true; }
            var titleSize = Config.MeterTitleSize;
            if (Ui.Slider("metertitlesize", "Taille du texte", ref titleSize, 10, 40)) { Config.MeterTitleSize = titleSize; changed = true; }
            var titleColor = Config.MeterTitleColor;
            if (ImGui.ColorEdit4("Couleur du titre##meter", ref titleColor, ImGuiColorEditFlags.NoInputs | ImGuiColorEditFlags.AlphaBar)) { Config.MeterTitleColor = titleColor; changed = true; }
            OutlineControls("metertitleoutline", Config.MeterTitleOutline, Config.MeterTitleOutlineWidth, Config.MeterTitleOutlineColor,
                v => Config.MeterTitleOutline = v, v => Config.MeterTitleOutlineWidth = v, v => Config.MeterTitleOutlineColor = v);
        }

        if (ImGui.CollapsingHeader("Temps de combat##metertimehdr"))
        {
            var showTime = Config.MeterShowTime;
            if (ImGui.Checkbox("Afficher##metertimeshow", ref showTime)) { Config.MeterShowTime = showTime; changed = true; }
            var timeFont = Config.MeterTimeFont;
            if (MeterFontCombo("metertime", ref timeFont)) { Config.MeterTimeFont = timeFont; changed = true; }
            var timeSize = Config.MeterTimeSize;
            if (Ui.Slider("metertimesize", "Taille du texte", ref timeSize, 10, 40)) { Config.MeterTimeSize = timeSize; changed = true; }
            var timeColor = Config.MeterTimeColor;
            if (ImGui.ColorEdit4("Couleur pendant le combat##meter", ref timeColor, ImGuiColorEditFlags.NoInputs | ImGuiColorEditFlags.AlphaBar)) { Config.MeterTimeColor = timeColor; changed = true; }
            ImGui.SameLine();
            var timeEnded = Config.MeterTimeEndedColor;
            if (ImGui.ColorEdit4("Couleur après le combat##meter", ref timeEnded, ImGuiColorEditFlags.NoInputs | ImGuiColorEditFlags.AlphaBar)) { Config.MeterTimeEndedColor = timeEnded; changed = true; }
            OutlineControls("metertimeoutline", Config.MeterTimeOutline, Config.MeterTimeOutlineWidth, Config.MeterTimeOutlineColor,
                v => Config.MeterTimeOutline = v, v => Config.MeterTimeOutlineWidth = v, v => Config.MeterTimeOutlineColor = v);
        }

        if (ImGui.CollapsingHeader("Texte des barres##metertexthdr"))
        {
            var showText = Config.MeterShowBarText;
            if (ImGui.Checkbox("Afficher##metertextshow", ref showText)) { Config.MeterShowBarText = showText; changed = true; }
            var font = Config.MeterFont;
            if (MeterFontCombo("meter", ref font)) { Config.MeterFont = font; changed = true; }
            var meterFont = Config.MeterFontSize;
            if (Ui.Slider("meterfont", "Taille du texte", ref meterFont, 10, 40)) { Config.MeterFontSize = meterFont; changed = true; }
            var textColor = Config.MeterTextColor;
            if (ImGui.ColorEdit4("Couleur du texte##meter", ref textColor, ImGuiColorEditFlags.NoInputs | ImGuiColorEditFlags.AlphaBar)) { Config.MeterTextColor = textColor; changed = true; }
            OutlineControls("metertextoutline", Config.MeterTextOutline, Config.MeterTextOutlineWidth, Config.MeterTextOutlineColor,
                v => Config.MeterTextOutline = v, v => Config.MeterTextOutlineWidth = v, v => Config.MeterTextOutlineColor = v);
        }

        if (changed) plugin.Save();
    }

    // Affichage général, infobulle et animations.
    // Sous-options : décalées vers la droite, avec un trait vertical qui les relie à l'option au-dessus.
    private Vector2 subStart;

    private void SubBegin()
    {
        ImGui.Indent(26);
        subStart = ImGui.GetCursorScreenPos();
    }

    private void SubEnd()
    {
        var end = ImGui.GetCursorScreenPos();
        var x = subStart.X - 14;
        ImGui.GetWindowDrawList().AddLine(new Vector2(x, subStart.Y), new Vector2(x, end.Y - ImGui.GetStyle().ItemSpacing.Y), ImGui.GetColorU32(new Vector4(0.35f, 0.8f, 1f, 0.55f)), 2f);
        ImGui.Unindent(26);
    }

    // Curseur compact : étroit, avec son nom à droite.
    private static bool Slim(string label, ref int value, int min, int max)
    {
        ImGui.SetNextItemWidth(260);
        return Ui.Int(label, ref value, min, max);
    }

    private void DrawGeneral()
    {
        var changed = false;

        Ui.Section("Icônes et barres");
        var mask = Config.Mask;
        if (ImGui.Checkbox("Masque (style interface modifiée)", ref mask)) { Config.Mask = mask; changed = true; }
        var cost = Config.ShowCost;
        if (ImGui.Checkbox("Afficher le coût en mana", ref cost)) { Config.ShowCost = cost; changed = true; }
        var avoid = Config.AvoidWindows;
        if (ImGui.Checkbox("Masquer sous les fenêtres du jeu", ref avoid)) { Config.AvoidWindows = avoid; changed = true; }
        if (ImGui.IsItemHovered()) ImGui.SetTooltip("Tous les modules s'effacent tant qu'une fenêtre ou un menu du jeu (inventaire, carte...) les recouvre.");
        var immersion = Config.Immersion;
        if (ImGui.Checkbox("Immersion : cacher les icônes et les barres sur une monture", ref immersion)) { Config.Immersion = immersion; changed = true; }
        if (ImGui.IsItemHovered()) ImGui.SetTooltip("Cache toutes les icônes et barres de JolieAuras, y compris celles accrochées à DelvUI. Les réglages restent visibles quand le plugin est déverrouillé.");

        Ui.Section("Rappels au milieu de l'écran");
        var role = Config.RoleReminder;
        if (ImGui.Checkbox("Posture de tank manquante", ref role)) { Config.RoleReminder = role; changed = true; }
        var foodRemind = Config.FoodReminder;
        if (ImGui.Checkbox("Nourriture manquante", ref foodRemind)) { Config.FoodReminder = foodRemind; changed = true; }
        var petRemind = Config.PetReminder;
        if (ImGui.Checkbox("Familier absent (Invocateur, Érudit)", ref petRemind)) { Config.PetReminder = petRemind; changed = true; }
        var kardiaRemind = Config.KardiaReminder;
        if (ImGui.Checkbox("Kardia absente (Sage)", ref kardiaRemind)) { Config.KardiaReminder = kardiaRemind; changed = true; }
        if (Config.RoleReminder || Config.FoodReminder || Config.PetReminder || Config.KardiaReminder)
        {
            SubBegin();
            var roleSize = (int)Config.RoleReminderSize;
            if (Slim("Taille des rappels##role", ref roleSize, 30, 200)) { Config.RoleReminderSize = roleSize; changed = true; }
            SubEnd();
        }

        Ui.Section("Boutons sur la mini-carte");
        var showButton = Config.ShowButton;
        if (ImGui.Checkbox("Afficher le bouton JolieAuras (ouvre les réglages)", ref showButton)) { Config.ShowButton = showButton; changed = true; }
        var showJobButton = Config.ShowJobButton;
        if (ImGui.Checkbox("Afficher le bouton des jobs (ouvre le panneau des jobs)", ref showJobButton)) { Config.ShowJobButton = showJobButton; changed = true; }
        if (Config.ShowButton || Config.ShowJobButton)
        {
            SubBegin();
            var buttonSize = Config.MapButtonSize;
            if (Slim("Taille##buttonsize", ref buttonSize, 16, 64)) { Config.MapButtonSize = buttonSize; changed = true; }
            var buttonX = Config.MapButtonX;
            if (Slim("Décalage X##buttonx", ref buttonX, -300, 100)) { Config.MapButtonX = buttonX; changed = true; }
            var buttonY = -Config.MapButtonY;
            if (Slim("Décalage Y##buttony", ref buttonY, -100, 300)) { Config.MapButtonY = -buttonY; changed = true; }
            if (Config.ShowJobButton)
            {
                // Le bouton des jobs reste accroché à celui de JolieAuras : seul son côté se choisit.
                var sides = new[] { "À gauche", "À droite", "En haut", "En bas" };
                var side = Math.Clamp(Config.JobButtonSide, 0, 3);
                ImGui.SetNextItemWidth(220);
                if (ImGui.BeginCombo("Place du bouton des jobs##jobbuttonside", sides[side]))
                {
                    for (var i = 0; i < sides.Length; i++)
                        if (ImGui.Selectable(sides[i], side == i)) { Config.JobButtonSide = i; changed = true; }
                    ImGui.EndCombo();
                }
            }

            SubEnd();
        }

        changed |= DrawLastCastOptions();

        Ui.Section("Quêtes suivies");
        var questTeleport = Config.QuestTeleport;
        if (ImGui.Checkbox("Bouton de téléportation à côté des quêtes suivies", ref questTeleport)) { Config.QuestTeleport = questTeleport; changed = true; }
        if (Config.QuestTeleport)
        {
            SubBegin();
            var questRight = Config.QuestTeleportRight;
            if (ImGui.RadioButton("À gauche du titre##qtp", !questRight)) { Config.QuestTeleportRight = false; changed = true; }
            ImGui.SameLine();
            if (ImGui.RadioButton("À droite du titre##qtp", questRight)) { Config.QuestTeleportRight = true; changed = true; }
            var questSize = Config.QuestTeleportSize;
            if (Slim("Taille##qtp", ref questSize, 12, 48)) { Config.QuestTeleportSize = questSize; changed = true; }
            var questX = Config.QuestTeleportX;
            if (Slim("Décalage horizontal##qtp", ref questX, -300, 300)) { Config.QuestTeleportX = questX; changed = true; }
            var questY = -Config.QuestTeleportY;
            if (Slim("Décalage vertical##qtp", ref questY, -100, 100)) { Config.QuestTeleportY = -questY; changed = true; }
            SubEnd();
        }

        Ui.Section("ALÉA");
        var fateList = Config.FateList;
        if (ImGui.Checkbox("Liste des ALÉA de la zone (temps, avancement, bonus)", ref fateList)) { Config.FateList = fateList; changed = true; }
        if (Config.FateList)
        {
            SubBegin();
            var fateBare = Config.FateBare;
            if (ImGui.Checkbox("Retirer le fond et la bordure", ref fateBare)) { Config.FateBare = fateBare; changed = true; }
            var fateText = Config.FateText;
            var fateTextColor = fateText.Color;
            if (ImGui.ColorEdit4("Couleur du texte##fate", ref fateTextColor, ImGuiColorEditFlags.NoInputs | ImGuiColorEditFlags.AlphaBar)) { fateText.Color = fateTextColor; changed = true; }
            var fateFont = fateText.Font;
            ImGui.SetNextItemWidth(260);
            if (FontCombo("fate", ref fateFont)) { fateText.Font = fateFont; changed = true; }
            var fateSize = fateText.Points;
            if (Slim("Taille du texte##fate", ref fateSize, 10, 40)) { fateText.Points = Math.Clamp(fateSize, 10, 40); changed = true; }
            var fateOutline = fateText.Outline;
            var fateOutlineColor = fateText.OutlineColor;
            var fateOutlineWidth = fateText.OutlineWidth;
            ImGui.PushItemWidth(260);
            if (OutlineEdit("fate", "Contour", ref fateOutline, "Couleur du contour", ref fateOutlineColor, ref fateOutlineWidth))
            { fateText.Outline = fateOutline; fateText.OutlineColor = fateOutlineColor; fateText.OutlineWidth = fateOutlineWidth; changed = true; }
            ImGui.PopItemWidth();
            var fateTint = Config.FateBonusTint;
            if (ImGui.Checkbox("Mettre en couleur les ALÉA avec bonus d'expérience", ref fateTint)) { Config.FateBonusTint = fateTint; changed = true; }
            if (Config.FateBonusTint)
            {
                var fateColor = Config.FateBonusColor;
                if (ImGui.ColorEdit4("Couleur##fatebonus", ref fateColor, ImGuiColorEditFlags.NoInputs | ImGuiColorEditFlags.AlphaBar)) { Config.FateBonusColor = fateColor; changed = true; }
            }

            SubEnd();
        }

        Ui.Section("Infobulle");
        var tooltips = Config.Tooltips;
        if (ImGui.Checkbox("Infobulle JolieAuras au survol des icônes", ref tooltips)) { Config.Tooltips = tooltips; changed = true; }
        if (ImGui.IsItemHovered()) ImGui.SetTooltip("Affiche le nom, la recharge, le coût et la description. Elle passe toujours devant le reste. Le jeu n'affiche plus la sienne.");
        if (Config.Tooltips)
        {
            SubBegin();
            ImGui.TextColored(Ui.Muted, "Code couleur des termes :");
            ImGui.TextColored(TooltipText.Damage, "Dégâts, puissance");
            ImGui.SameLine();
            ImGui.TextColored(TooltipText.Heal, "Soins, PV");
            ImGui.SameLine();
            ImGui.TextColored(TooltipText.Mana, "Mana, PM");
            ImGui.TextColored(TooltipText.Time, "Durées, recharge");
            ImGui.SameLine();
            ImGui.TextColored(TooltipText.Effect, "Effets, bonus");
            ImGui.SameLine();
            ImGui.TextColored(TooltipText.Condition, "Conditions, combo");
            ImGui.SameLine();
            ImGui.TextColored(TooltipText.Number, "Nombres");
            SubEnd();
        }

        Ui.Section("Animations");
        var fadeIn = Config.FadeIn;
        if (ImGui.Checkbox("Icônes qui apparaissent en fondu", ref fadeIn)) { Config.FadeIn = fadeIn; changed = true; }
        var zoomIn = Config.ZoomIn;
        if (ImGui.Checkbox("Icônes qui grandissent en apparaissant", ref zoomIn)) { Config.ZoomIn = zoomIn; changed = true; }

        if (changed) plugin.Save();
    }

    // Curseur : le rond qui suit la souris (position par rapport à la cible, GCD).
    private void DrawCursor()
    {
        var changed = false;

        Ui.Section("Rond autour du curseur");
        ImGui.TextColored(Ui.Muted, "Un rond suit ta souris. Sa couleur donne ta position par rapport à la cible, et un arc jaune balaie le rond pendant le GCD.");
        var ring = Config.CursorRing;
        if (ImGui.Checkbox("Afficher le rond (position par rapport à la cible, GCD)", ref ring)) { Config.CursorRing = ring; changed = true; }
        if (Config.CursorRing)
        {
            SubBegin();
            var ringSize = Config.CursorRingSize;
            if (Slim("Taille##ringsize", ref ringSize, 16, 96)) { Config.CursorRingSize = ringSize; changed = true; }
            var ringX = Config.CursorRingDx;
            if (Slim("Décalage horizontal##ringx", ref ringX, -40, 40)) { Config.CursorRingDx = ringX; changed = true; }
            var ringY = -Config.CursorRingDy;
            if (Slim("Décalage vertical##ringy", ref ringY, -40, 40)) { Config.CursorRingDy = -ringY; changed = true; }
            var ringGcd = Config.CursorRingGcd;
            if (ImGui.Checkbox("Balayage du GCD sur le rond", ref ringGcd)) { Config.CursorRingGcd = ringGcd; changed = true; }
            ImGui.TextColored(Ui.Muted, "Couleurs selon ta position par rapport à la cible :");
            var cBack = Config.RingBackColor;
            if (ImGui.ColorEdit4("Dos##ring", ref cBack, ImGuiColorEditFlags.NoInputs | ImGuiColorEditFlags.AlphaBar)) { Config.RingBackColor = cBack; changed = true; }
            ImGui.SameLine();
            var cFlank = Config.RingFlankColor;
            if (ImGui.ColorEdit4("Flanc##ring", ref cFlank, ImGuiColorEditFlags.NoInputs | ImGuiColorEditFlags.AlphaBar)) { Config.RingFlankColor = cFlank; changed = true; }
            ImGui.SameLine();
            var cFront = Config.RingFrontColor;
            if (ImGui.ColorEdit4("Face##ring", ref cFront, ImGuiColorEditFlags.NoInputs | ImGuiColorEditFlags.AlphaBar)) { Config.RingFrontColor = cFront; changed = true; }
            ImGui.SameLine();
            var cNone = Config.RingNoneColor;
            if (ImGui.ColorEdit4("Sans cible##ring", ref cNone, ImGuiColorEditFlags.NoInputs | ImGuiColorEditFlags.AlphaBar)) { Config.RingNoneColor = cNone; changed = true; }
            SubEnd();
        }

        if (changed) plugin.Save();
    }

    // Outils : grille d'alignement, barres du jeu à masquer.
    private void DrawTools()
    {
        Ui.Section("Grille d'alignement");
        DrawGridOptions();
        Ui.Section("Masquer les barres du jeu");
        DrawBars();
    }

    private uint copySource;

    private void DrawGridOptions()
    {
        var changed = false;

        var show = Config.ShowGrid;
        if (ImGui.Checkbox("Afficher la grille (groupes déverrouillés)", ref show)) { Config.ShowGrid = show; changed = true; }

        var snap = Config.SnapToGrid;
        if (ImGui.Checkbox("Aimanter les groupes à la grille", ref snap)) { Config.SnapToGrid = snap; changed = true; }

        var step = Config.GridSize;
        if (Ui.Int("Espacement de la grille", ref step, 20, 200)) { Config.GridSize = step; changed = true; }

        var magnet = Config.GroupSnap;
        if (Ui.Int("Aimant entre les groupes (0 = aucun)", ref magnet, 0, 60)) { Config.GroupSnap = magnet; changed = true; }

        if (changed) plugin.Save();
    }

    private static readonly string[] BarModes =
        { "Normale", "Toujours visible en combat", "Visible au survol", "Jamais visible" };

    // Titre de sous-section : un trait puis un texte coloré.
    private static void Title(string text)
    {
        Ui.Section(text);
    }

    private void DrawBars()
    {
        if (ImGui.BeginCombo("Appliquer à toutes", "Choisir..."))
        {
            foreach (var mode in Enum.GetValues<BarMode>())
            {
                if (!ImGui.Selectable(BarModes[(int)mode])) continue;
                Array.Fill(Config.Bars, mode);
                plugin.Save();
            }

            ImGui.EndCombo();
        }

        ImGui.Separator();

        for (var i = 0; i < Config.Bars.Length; i++)
        {
            if (!ImGui.BeginCombo($"Barre {i + 1}", BarModes[(int)Config.Bars[i]])) continue;
            foreach (var mode in Enum.GetValues<BarMode>())
            {
                if (!ImGui.Selectable(BarModes[(int)mode], mode == Config.Bars[i])) continue;
                Config.Bars[i] = mode;
                plugin.Save();
            }

            ImGui.EndCombo();
        }

        ImGui.Spacing();
        Title("Sacs (inventaire)");

        if (ImGui.BeginCombo("Affichage des sacs", BarModes[(int)Config.InventoryMode]))
        {
            foreach (var mode in Enum.GetValues<BarMode>())
            {
                if (!ImGui.Selectable(BarModes[(int)mode], mode == Config.InventoryMode)) continue;
                Config.InventoryMode = mode;
                plugin.Save();
            }

            ImGui.EndCombo();
        }
    }

    // Réglages des textes : chaque texte se règle de la même façon, dans le même ordre
    // (couleur, police, contour, taille, décalage horizontal, décalage vertical, puis « par défaut »).
    private void DrawTexts()
    {
        var changed = false;

        Title("Texte de recharge");
        var minutes = Config.LongInMinutes;
        if (ImGui.Checkbox("Temps longs en minutes (sinon en secondes)", ref minutes)) { Config.LongInMinutes = minutes; changed = true; }
        var color = Config.CooldownColor;
        if (ImGui.ColorEdit4("Couleur##cd", ref color, ImGuiColorEditFlags.NoInputs | ImGuiColorEditFlags.AlphaBar)) { Config.CooldownColor = color; changed = true; }

        var cdFont = Config.CooldownFont;
        if (FontCombo("cd", ref cdFont)) { Config.CooldownFont = cdFont; changed = true; }

        var cdOutline = Config.CooldownOutline;
        var cdOutlineColor = Config.CooldownOutlineColor;
        var cdOutlineWidth = Config.CooldownOutlineWidth;
        if (OutlineEdit("cd", "Contour", ref cdOutline, "Couleur du contour", ref cdOutlineColor, ref cdOutlineWidth))
        { Config.CooldownOutline = cdOutline; Config.CooldownOutlineColor = cdOutlineColor; Config.CooldownOutlineWidth = cdOutlineWidth; changed = true; }

        var cdSize = Config.CooldownTextSize;
        if (Ui.Slider("cdsize", "Taille du texte (%)", ref cdSize, 40, 300)) { Config.CooldownTextSize = cdSize; changed = true; }

        var x = Config.CooldownX;
        if (Ui.Int("Décalage horizontal##cd", ref x, -40, 40)) { Config.CooldownX = x; changed = true; }

        var y = -Config.CooldownY;
        if (Ui.Int("Décalage vertical##cd", ref y, -40, 40)) { Config.CooldownY = -y; changed = true; }

        if (ImGui.SmallButton("Police et couleur par défaut##cd"))
        {
            Config.CooldownFont = "TrumpGothic";
            Config.CooldownColor = Vector4.One;
            changed = true;
        }

        var byTime = Config.CooldownByTime;
        if (ImGui.Checkbox("Couleur selon le temps restant", ref byTime)) { Config.CooldownByTime = byTime; changed = true; }

        if (Config.CooldownByTime)
        {
            var tiers = Config.Tiers ??= Config.DefaultTiers();
            ImGui.TextDisabled("Sous ce temps restant, le texte prend la couleur et la taille (en %) du palier. Sinon : la couleur ci-dessus et la taille normale.");
            var remove = -1;
            for (var i = 0; i < tiers.Count; i++)
            {
                ImGui.PushID(i);
                var tier = tiers[i];
                var seconds = (int)tier.Seconds;
                ImGui.SetNextItemWidth(200);
                if (Ui.Int("secondes##t", ref seconds, 1, 120)) { tier.Seconds = seconds; changed = true; }
                ImGui.SameLine();
                var tierSize = tier.SizePercent;
                ImGui.SetNextItemWidth(180);
                if (Ui.Int("taille %##ts", ref tierSize, 50, 300)) { tier.SizePercent = tierSize; changed = true; }
                ImGui.SameLine();
                var tierColor = tier.Color;
                if (ImGui.ColorEdit4("##tc", ref tierColor, ImGuiColorEditFlags.NoInputs | ImGuiColorEditFlags.AlphaBar)) { tier.Color = tierColor; changed = true; }
                ImGui.SameLine();
                if (ImGui.SmallButton("Retirer")) remove = i;
                ImGui.PopID();
            }

            if (remove >= 0) { tiers.RemoveAt(remove); changed = true; }
            if (ImGui.Button("Ajouter un palier")) { tiers.Add(new Tier { Seconds = 15, Color = new Vector4(1f, 1f, 0.3f, 1) }); changed = true; }
        }

        Title("Coût en mana");
        var costColor = Config.CostColor;
        if (ImGui.ColorEdit4("Couleur (normale)##co", ref costColor, ImGuiColorEditFlags.NoInputs | ImGuiColorEditFlags.AlphaBar)) { Config.CostColor = costColor; changed = true; }

        var lackColor = Config.CostLackColor;
        if (ImGui.ColorEdit4("Couleur (mana manquante ou hors de portée)##co", ref lackColor, ImGuiColorEditFlags.NoInputs | ImGuiColorEditFlags.AlphaBar)) { Config.CostLackColor = lackColor; changed = true; }

        var coFont = Config.CostFont;
        if (FontCombo("co", ref coFont)) { Config.CostFont = coFont; changed = true; }

        var coOutline = Config.CostOutline;
        var coOutlineColor = Config.CostOutlineColor;
        var coOutlineWidth = Config.CostOutlineWidth;
        if (OutlineEdit("co", "Contour", ref coOutline, "Couleur du contour (normal)", ref coOutlineColor, ref coOutlineWidth))
        { Config.CostOutline = coOutline; Config.CostOutlineColor = coOutlineColor; Config.CostOutlineWidth = coOutlineWidth; changed = true; }

        if (Config.CostOutline)
        {
            var lackOutline = Config.CostLackOutlineColor;
            if (ImGui.ColorEdit4("Couleur du contour (mana manquante ou hors de portée)##co", ref lackOutline, ImGuiColorEditFlags.NoInputs | ImGuiColorEditFlags.AlphaBar)) { Config.CostLackOutlineColor = lackOutline; changed = true; }
        }

        var costSize = Config.CostSize;
        if (Ui.Slider("costsize", "Taille du texte (%)", ref costSize, 50, 200)) { Config.CostSize = costSize; changed = true; }

        var cx = Config.CostX;
        if (Ui.Int("Décalage horizontal##co", ref cx, -40, 40)) { Config.CostX = cx; changed = true; }

        var cy = -Config.CostY;
        if (Ui.Int("Décalage vertical##co", ref cy, -40, 40)) { Config.CostY = -cy; changed = true; }

        if (ImGui.SmallButton("Police et couleurs par défaut##co"))
        {
            Config.CostFont = "Axis";
            Config.CostColor = Config.DefaultCostColor;
            Config.CostLackColor = Config.DefaultCostLack;
            changed = true;
        }

        Title("Texte des stacks");
        var stackColor = Config.StackColor;
        if (ImGui.ColorEdit4("Couleur##st", ref stackColor, ImGuiColorEditFlags.NoInputs | ImGuiColorEditFlags.AlphaBar)) { Config.StackColor = stackColor; changed = true; }

        var stFont = Config.StackFont;
        if (FontCombo("st", ref stFont)) { Config.StackFont = stFont; changed = true; }

        var stOutline = Config.StackOutline;
        var stOutlineColor = Config.StackOutlineColor;
        var stOutlineWidth = Config.StackOutlineWidth;
        if (OutlineEdit("st", "Contour", ref stOutline, "Couleur du contour", ref stOutlineColor, ref stOutlineWidth))
        { Config.StackOutline = stOutline; Config.StackOutlineColor = stOutlineColor; Config.StackOutlineWidth = stOutlineWidth; changed = true; }

        var stackSize = Config.StackSize;
        if (Ui.Slider("stacksize", "Taille du texte (%)", ref stackSize, 40, 300)) { Config.StackSize = stackSize; changed = true; }
        var sx = Config.StackX;
        if (Ui.Int("Décalage horizontal##st", ref sx, -40, 40)) { Config.StackX = sx; changed = true; }

        var sy = -Config.StackY;
        if (Ui.Int("Décalage vertical##st", ref sy, -40, 40)) { Config.StackY = -sy; changed = true; }

        if (ImGui.SmallButton("Police et couleur par défaut##st"))
        {
            Config.StackFont = "MiedingerMid";
            Config.StackColor = Vector4.One;
            changed = true;
        }

        Title("Raccourcis clavier");
        var showKeys = Config.ShowKeybinds;
        if (ImGui.Checkbox("Afficher le raccourci clavier sur les icônes##kb", ref showKeys)) { Config.ShowKeybinds = showKeys; changed = true; }
        ImGui.TextDisabled("Même emplacement que sur la barre d'action du jeu ; police, couleur et contour au choix. Rien ne s'affiche si l'action n'est sur aucune barre. (Maj = S, Ctrl = C, Alt = A)");
        if (showKeys)
        {
            var keyColor = Config.KeybindColor;
            if (ImGui.ColorEdit4("Couleur##kb", ref keyColor, ImGuiColorEditFlags.NoInputs | ImGuiColorEditFlags.AlphaBar)) { Config.KeybindColor = keyColor; changed = true; }
            var keyFont = Config.KeybindFont;
            if (FontCombo("kb", ref keyFont)) { Config.KeybindFont = keyFont; changed = true; }
            var keyOutline = Config.KeybindOutline;
            var keyOutlineColor = Config.KeybindOutlineColor;
            var keyOutlineWidth = Config.KeybindOutlineWidth;
            if (OutlineEdit("kb", "Contour", ref keyOutline, "Couleur du contour", ref keyOutlineColor, ref keyOutlineWidth))
            { Config.KeybindOutline = keyOutline; Config.KeybindOutlineColor = keyOutlineColor; Config.KeybindOutlineWidth = keyOutlineWidth; changed = true; }
            var keySize = Config.KeybindSize;
            if (Ui.Slider("keybindsize", "Taille du texte (% de celle du jeu)", ref keySize, 40, 300)) { Config.KeybindSize = keySize; changed = true; }
            var kx = Config.KeybindX;
            if (Ui.Int("Décalage horizontal##kb", ref kx, -40, 40)) { Config.KeybindX = kx; changed = true; }
            var ky = -Config.KeybindY;
            if (Ui.Int("Décalage vertical##kb", ref ky, -40, 40)) { Config.KeybindY = -ky; changed = true; }
            if (ImGui.SmallButton("Police et couleur par défaut##kb"))
            {
                Config.KeybindFont = "Axis";
                Config.KeybindColor = Vector4.One;
                changed = true;
            }
        }

        if (Config.CooldownFont == Fonts.Expressway || Config.CostFont == Fonts.Expressway || Config.StackFont == Fonts.Expressway || Config.KeybindFont == Fonts.Expressway)
            ExpresswayInfo();

        if (changed) plugin.Save();
    }

    // Liste de choix de la police d'un texte. Renvoie vrai si elle a changé.
    private static bool FontCombo(string id, ref string current)
    {
        var selected = current;
        var label = Fonts.Choices.FirstOrDefault(c => c.Name == selected).Label ?? current;
        var changed = false;
        if (ImGui.BeginCombo($"Police##{id}f", label))
        {
            foreach (var (name, text) in Fonts.Choices)
            {
                if (!ImGui.Selectable(text, name == current)) continue;
                current = name;
                changed = true;
            }

            ImGui.EndCombo();
        }

        return changed;
    }

    // Où trouver Expressway : affiché sous la liste quand elle est choisie.
    private void ExpresswayInfo()
    {
        var found = Fonts.FindExpressway(Config.ExpresswayPath);
        if (found != null)
            ImGui.TextDisabled($"Expressway trouvée : {Path.GetFileName(found)}");
        else
            ImGui.TextColored(new Vector4(1f, 0.6f, 0.3f, 1), "Expressway est introuvable : la police du jeu est utilisée à la place.");

        var path = Config.ExpresswayPath;
        if (ImGui.InputText("Fichier d'Expressway (facultatif)##exp", ref path, 260)) { Config.ExpresswayPath = path; plugin.Save(); }
    }

    // Case « contour », puis couleur et épaisseur quand il est actif. Renvoie vrai si quelque chose a changé.
    private static bool OutlineEdit(string id, string label, ref bool on, string colorLabel, ref Vector4 color, ref int width)
    {
        var changed = ImGui.Checkbox($"{label}##{id}o", ref on);
        if (!on) return changed;

        changed |= ImGui.ColorEdit4($"{colorLabel}##{id}oc", ref color, ImGuiColorEditFlags.NoInputs | ImGuiColorEditFlags.AlphaBar);
        changed |= Ui.Int($"Épaisseur du contour##{id}ow", ref width, 1, 4);
        return changed;
    }

    private void DrawStyle()
    {
        var changed = false;
        Ui.Section("Recharge");

        var sweep = Config.Sweep;
        if (ImGui.Checkbox("Balayage de recharge", ref sweep)) { Config.Sweep = sweep; changed = true; }
        var grayCooldown = Config.GrayOnCooldown;
        if (ImGui.Checkbox("Icône en gris pendant la recharge", ref grayCooldown)) { Config.GrayOnCooldown = grayCooldown; changed = true; }

        var gcd = Config.GcdSweep;
        if (ImGui.Checkbox("Balayage du GCD (recharge globale)", ref gcd)) { Config.GcdSweep = gcd; changed = true; }

        if (Config.GcdSweep)
        {
            var darken = Config.GcdDarken;
            if (ImGui.Checkbox("Assombrir les actions pendant une incantation (comme la barre du jeu)", ref darken)) { Config.GcdDarken = darken; changed = true; }
        }

        if (Config.GcdSweep && Config.GcdDarken)
        {
            var end = Config.DarkenEnd;
            if (Ui.Slider("darkenend", "Fin de l'assombrissement (% de l'incantation)", ref end, 50, 100)) { Config.DarkenEnd = end; changed = true; }
        }

        Ui.Section("Flash");
        var flash = Config.Flash;
        if (ImGui.Checkbox("Flash à l'utilisation d'une action", ref flash)) { Config.Flash = flash; changed = true; }

        if (Config.Flash)
        {
            var intensity = Config.FlashIntensity;
            if (Ui.Slider("flashint", "Intensité du flash (%)", ref intensity, 10, 100)) { Config.FlashIntensity = intensity; changed = true; }
        }

        if (changed) plugin.Save();
    }

    private bool DrawGroupSettings(Group group)
    {
        // D'abord les icônes du groupe, puis leur taille, espacement et nombre par rangée.
        DrawMiniBar(group);

        var changed = false;

        Ui.Section("Disposition");
        var size = (int)MathF.Round(group.IconSize);
        if (Ui.Slider("taille", "Taille", ref size, 20, 160)) { group.IconSize = size; changed = true; }

        var spacing = (int)MathF.Round(group.Spacing);
        if (Ui.Slider("espace", "Espacement", ref spacing, 0, 20)) { group.Spacing = spacing; changed = true; }

        var perLine = group.MaxPerLine;
        var perLineLabel = group.Vertical ? "Par colonne (0 = illimité)" : "Par ligne (0 = illimité)";
        if (Ui.Slider("ligne", perLineLabel, ref perLine, 0, 20)) { group.MaxPerLine = perLine; changed = true; }

        if (ImGui.TreeNode("Limite par rangée##rangees"))
        {
            ImGui.TextDisabled("0 = utilise la limite du groupe ci-dessus.");
            for (var r = 0; r < 6; r++)
            {
                var limit = r < group.RowLimits.Count ? group.RowLimits[r] : 0;
                if (!Ui.Slider("rangee" + r, (group.Vertical ? "Colonne " : "Rangée ") + (r + 1), ref limit, 0, 20)) continue;
                while (group.RowLimits.Count <= r) group.RowLimits.Add(0);
                group.RowLimits[r] = limit;
                while (group.RowLimits.Count > 0 && group.RowLimits[^1] == 0) group.RowLimits.RemoveAt(group.RowLimits.Count - 1);
                changed = true;
            }

            ImGui.TreePop();
        }

        var vertical = group.Vertical;
        if (ImGui.Checkbox("En colonne", ref vertical)) { group.Vertical = vertical; changed = true; }

        string[] aligns = group.Vertical ? new[] { "Centre", "Haut", "Bas" } : new[] { "Centre", "Gauche", "Droite" };
        if (ImGui.BeginCombo("Alignement", aligns[(int)group.Align]))
        {
            for (var a = 0; a < aligns.Length; a++)
            {
                if (!ImGui.Selectable(aligns[a], a == (int)group.Align)) continue;
                group.Align = (Align)a;
                changed = true;
            }

            ImGui.EndCombo();
        }

        Ui.Section("Comportement");
        var collapse = group.Collapse;
        if (ImGui.Checkbox("Resserrer quand une icône est masquée", ref collapse)) { group.Collapse = collapse; changed = true; }

        var combat = group.CombatOnly;
        if (ImGui.Checkbox("Seulement en combat", ref combat)) { group.CombatOnly = combat; changed = true; }

        Ui.Section("Ancrage DelvUI");
        var anchorIndex = Math.Clamp(group.DelvAnchor, 0, DelvAnchors.Elements.Length - 1);
        if (ImGui.BeginCombo("Ancrer à DelvUI", DelvAnchors.Elements[anchorIndex].Label))
        {
            for (var a = 0; a < DelvAnchors.Elements.Length; a++)
            {
                if (!ImGui.Selectable(DelvAnchors.Elements[a].Label, a == anchorIndex)) continue;
                group.DelvAnchor = a;
                changed = true;
            }

            ImGui.EndCombo();
        }

        if (group.DelvAnchor != 0)
        {
            if (DelvAnchors.Find(group.DelvAnchor, ImGui.GetMainViewport().Size) == null)
                ImGui.TextColored(new Vector4(1f, 0.6f, 0.3f, 1), "Élément DelvUI introuvable : le groupe reste à sa place habituelle.");

            string[] sides = { "Au-dessus", "En dessous", "À gauche", "À droite" };
            if (ImGui.BeginCombo("Côté", sides[(int)group.DelvSide]))
            {
                for (var s = 0; s < sides.Length; s++)
                {
                    if (!ImGui.Selectable(sides[s], s == (int)group.DelvSide)) continue;
                    group.DelvSide = (Side)s;
                    changed = true;
                }

                ImGui.EndCombo();
            }

            var offset = group.DelvOffset;
            var moveX = (int)offset.X;
            if (Ui.Int("Décalage horizontal##delv", ref moveX, -400, 400)) { group.DelvOffset = new Vector2(moveX, offset.Y); changed = true; }
            var moveY = -(int)group.DelvOffset.Y;
            if (Ui.Int("Décalage vertical##delv", ref moveY, -400, 400)) { group.DelvOffset = new Vector2(group.DelvOffset.X, -moveY); changed = true; }
        }

        if (changed) plugin.Save();
        return false;
    }

    private static readonly string[] VisibilityCooldown = { "Toujours afficher (grisé sinon)", "Seulement si prêt", "Seulement si en recharge", "Seulement si utilisable (prêt et lançable)" };
    private static readonly string[] VisibilityStatus = { "Toujours afficher (grisé sinon)", "Seulement si actif", "Seulement si absent" };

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
            ImGui.Image(texture.Handle, size);

            ImGui.SetCursorScreenPos(pos);
            ImGui.InvisibleButton($"##mini{entry.Key}", size);
            if (ImGui.IsItemClicked()) selectedEntry = entry.Key;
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
            front.AddImage(texture.Handle, top, top + size, Vector2.Zero, Vector2.One, ImGui.GetColorU32(new Vector4(1, 1, 1, 0.85f)));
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

    // Action de remplacement de l'icône : ajouter, changer ou retirer.
    private void ReplacementButtons(Group group, Entry entry)
    {
        if (entry.Alternate == 0)
        {
            if (ImGui.Button("Ajouter une action de remplacement##alt")) OpenPicker(group, entry);
            return;
        }

        if (ImGui.Button("Changer l'action de remplacement##alt")) OpenPicker(group, entry);
        ImGui.SameLine();
        if (ImGui.Button("Retirer le remplacement##alt")) { entry.Alternate = 0; plugin.Save(); }
    }

    private bool pickerExtra; // l effet choisi s ajoute aux effets suivis au lieu de remplacer le premier
    private IconCond? pickerCond; // condition « effet présent » dont on choisit l'effet

    // Conditions de l'icône : des règles « si… alors… ». Une règle plus bas l'emporte sur celles du dessus.
    private void DrawConditions(Group group, Entry entry)
    {
        Ui.Section("Conditions");
        ImGui.TextColored(Ui.Muted, "Quand toutes les conditions d'une règle sont vraies, ses effets s'appliquent. Sans condition, elle s'applique toujours. Une règle plus bas l'emporte sur celles du dessus.");

        IconRule? moved = null;
        var move = 0;
        for (var r = 0; r < entry.Rules.Count; r++)
        {
            var rule = entry.Rules[r];
            ImGui.PushID(rule.Key.ToString());
            ImGui.Separator();
            var enabled = rule.Enabled;
            if (ImGui.Checkbox($"Règle {r + 1}##on", ref enabled)) { rule.Enabled = enabled; plugin.Save(); }
            ImGui.SameLine();
            if (ImGui.ArrowButton("##haut", ImGuiDir.Up)) { moved = rule; move = -1; }
            ImGui.SameLine();
            if (ImGui.ArrowButton("##bas", ImGuiDir.Down)) { moved = rule; move = 1; }
            ImGui.SameLine();
            if (ImGui.Button("Supprimer la règle##del")) { moved = rule; move = 0; }

            ImGui.Indent();
            ImGui.TextColored(Ui.Muted, "Si");
            IconCond? dropCond = null;
            var livePlayer = Plugin.Objects.LocalPlayer;
            var liveTarget = Plugin.Targets.Target as Dalamud.Game.ClientState.Objects.Types.IBattleChara;
            State? liveState = livePlayer != null ? plugin.Data.Read(entry, livePlayer, liveTarget) : null;
            foreach (var cond in rule.If)
            {
                ImGui.PushID(rule.If.IndexOf(cond));
                // OUI = la condition doit être vraie ; NON = son contraire (le texte de la condition change et passe en rouge).
                ImGui.PushStyleColor(ImGuiCol.Button, cond.Not ? new Vector4(0.62f, 0.14f, 0.14f, 1f) : new Vector4(0.15f, 0.45f, 0.2f, 1f));
                ImGui.PushStyleColor(ImGuiCol.ButtonHovered, cond.Not ? new Vector4(0.80f, 0.20f, 0.20f, 1f) : new Vector4(0.2f, 0.6f, 0.3f, 1f));
                if (ImGui.Button((cond.Not ? "NON" : "OUI") + "##not", new Vector2(56, 0))) { cond.Not = !cond.Not; plugin.Save(); }
                ImGui.PopStyleColor(2);
                if (ImGui.IsItemHovered()) ImGui.SetTooltip("Clique pour inverser la condition.\nOUI : elle doit être vraie.\nNON : son contraire (le texte à droite change).");
                ImGui.SameLine();
                ImGui.SetNextItemWidth(320);
                if (cond.Not) ImGui.PushStyleColor(ImGuiCol.Text, new Vector4(1f, 0.55f, 0.55f, 1f));
                if (ImGui.BeginCombo("##ctype", IconRules.Label(cond.Type, cond.Not)))
                {
                    foreach (var type in Enum.GetValues<CondType>())
                        if (ImGui.Selectable(IconRules.Label(type, cond.Not), type == cond.Type)) { cond.Type = type; plugin.Save(); }
                    ImGui.EndCombo();
                }

                if (cond.Not) ImGui.PopStyleColor();

                if (cond.Type == CondType.TimeBelow)
                {
                    ImGui.SameLine();
                    var seconds = cond.Seconds;
                    ImGui.SetNextItemWidth(80);
                    if (ImGui.InputInt("s##sec", ref seconds, 0, 0)) { cond.Seconds = Math.Clamp(seconds, 1, 600); plugin.Save(); }
                }
                else if (cond.Type == CondType.EffectActive)
                {
                    ImGui.SameLine();
                    var what = cond.EffectId != 0
                        ? plugin.Data.EntryName(new Entry { Kind = Kind.Buff, Id = cond.EffectId }) + (cond.OnTarget ? " (cible)" : " (moi)")
                        : "choisir l'effet";
                    if (ImGui.Button($"{what}##effet")) { OpenPicker(group, entry, true, false); pickerCond = cond; }
                }

                if (liveState != null && livePlayer != null)
                {
                    ImGui.SameLine();
                    var ok = plugin.Data.Holds(cond, entry, liveState.Value, plugin.Data.TrackLeft(entry, livePlayer, liveTarget) ?? 0, livePlayer, liveTarget);
                    ImGui.TextColored(ok ? new Vector4(0.3f, 0.9f, 0.4f, 1f) : new Vector4(0.9f, 0.3f, 0.3f, 1f), ok ? "vrai" : "faux");
                }

                ImGui.SameLine();
                if (ImGui.Button("x##dropcond")) dropCond = cond;
                ImGui.PopID();
            }

            if (dropCond != null) { rule.If.Remove(dropCond); plugin.Save(); }
            if (ImGui.Button("+ Condition##addcond")) { rule.If.Add(new IconCond { Type = CondType.Ready }); plugin.Save(); }

            ImGui.TextColored(Ui.Muted, "Alors");
            IconAct? dropAct = null;
            foreach (var act in rule.Then)
            {
                ImGui.PushID(1000 + rule.Then.IndexOf(act));
                ImGui.SetNextItemWidth(280);
                if (ImGui.BeginCombo("##atype", IconRules.Label(act.Type)))
                {
                    foreach (var type in Enum.GetValues<ActType>())
                        if (ImGui.Selectable(IconRules.Label(type), type == act.Type)) { act.Type = type; plugin.Save(); }
                    ImGui.EndCombo();
                }

                ImGui.SameLine();
                switch (act.Type)
                {
                    case ActType.Glow:
                    case ActType.TextColor:
                        var color = act.Color;
                        if (ImGui.ColorEdit4("##couleur", ref color, ImGuiColorEditFlags.NoInputs | ImGuiColorEditFlags.AlphaBar)) { act.Color = color; plugin.Save(); }
                        if (act.Type == ActType.Glow) { ImGui.SameLine(); ImGui.TextColored(Ui.Muted, "(blanc = celle du jeu)"); }
                        break;
                    case ActType.Fade:
                        var alpha = act.Alpha;
                        ImGui.SetNextItemWidth(220);
                        if (Ui.Float("##alpha", ref alpha, 0.1f, 0.9f, "opacité %.2f")) { act.Alpha = alpha; plugin.Save(); }
                        break;
                    case ActType.Blink:
                        var speed = act.Speed;
                        ImGui.SetNextItemWidth(220);
                        if (Ui.Int("##speed", ref speed, 1, 10, "vitesse %d")) { act.Speed = speed; plugin.Save(); }
                        break;
                }

                ImGui.SameLine();
                if (ImGui.Button("x##dropact")) dropAct = act;
                ImGui.PopID();
            }

            if (dropAct != null) { rule.Then.Remove(dropAct); plugin.Save(); }
            if (ImGui.Button("+ Effet##addact")) { rule.Then.Add(new IconAct { Type = ActType.Glow }); plugin.Save(); }
            ImGui.Unindent();
            ImGui.PopID();
        }

        if (moved != null)
        {
            var at = entry.Rules.IndexOf(moved);
            entry.Rules.RemoveAt(at);
            if (move != 0) entry.Rules.Insert(Math.Clamp(at + move, 0, entry.Rules.Count), moved);
            plugin.Save();
        }

        ImGui.Separator();
        if (ImGui.Button("+ Ajouter une règle##addrule")) { entry.Rules.Add(new IconRule()); plugin.Save(); }
    }

    // Réglages d'une icône (affichage, combo, remplacement, surbrillance, ordre, retrait) : sous la mini-barre et dans le menu du clic droit.
    private void DrawEntryEditor(Group group, Entry selected, bool menu)
    {
        IconRules.Migrate(selected);
        // Catégories en onglets : réglages de base, surbrillance, apparence, durée d'un effet, conditions.
        if (ImGui.BeginTabBar("icontabs"))
        {
        if (Ui.Tab("Réglages de base"))
        {
        ImGui.TextColored(Ui.Muted, "Ces réglages valent par défaut. Une règle de l'onglet « Conditions » passe avant eux.");

        var labels = selected.Kind == Kind.Cooldown ? VisibilityCooldown : VisibilityStatus;
        if (ImGui.BeginCombo("Affichage##sel", labels[(int)selected.Visibility]))
        {
            for (var v = 0; v < labels.Length; v++)
            {
                if (!ImGui.Selectable(labels[v], v == (int)selected.Visibility)) continue;
                selected.Visibility = (Visibility)v;
                plugin.Save();
            }

            ImGui.EndCombo();
        }

        if (selected.Kind == Kind.Cooldown && !selected.IsItem)
        {
            var hideLocked = selected.HideLocked;
            if (ImGui.Checkbox("Toujours masquer si non débloqué##sel", ref hideLocked)) { selected.HideLocked = hideLocked; plugin.Save(); }
            if (ImGui.IsItemHovered()) ImGui.SetTooltip("Masque l'icône quand ton niveau, la synchronisation de niveau ou une quête non faite ne te permet pas d'utiliser l'action.\nPasse avant les règles de l'onglet « Conditions ». L'icône reste visible quand l'affichage est déverrouillé.");

            // Coût en mana : suit le réglage général, ou forcé pour cette icône (une règle peut le changer).
            var costNames = new[] { "Selon le réglage général", "Toujours afficher", "Ne jamais afficher" };
            ImGui.SetNextItemWidth(220);
            if (ImGui.BeginCombo("Coût en mana##selcost", costNames[Math.Clamp(selected.CostMode, 0, 2)]))
            {
                for (var i = 0; i < costNames.Length; i++)
                    if (ImGui.Selectable(costNames[i], selected.CostMode == i)) { selected.CostMode = i; plugin.Save(); }
                ImGui.EndCombo();
            }
        }

        var trackSweep = selected.TrackSweep;
        if (ImGui.Checkbox("Simuler un temps de recharge##tracksweep", ref trackSweep)) { selected.TrackSweep = trackSweep; plugin.Save(); }
        if (ImGui.IsItemHovered()) ImGui.SetTooltip("Tant que l'effet suivi est actif (onglet « Durée d'un effet »), l'icône se comporte comme une recharge : balayage sur la durée de l'effet, sans balayage du GCD.");

        var fade = selected.Fade;
        if (ImGui.Checkbox("Icône transparente quand indisponible##sel", ref fade)) { selected.Fade = fade; plugin.Save(); }
        if (selected.Fade)
        {
            var alpha = selected.FadeAlpha;
            if (Ui.Float("Opacité##sel", ref alpha, 0.1f, 0.9f)) { selected.FadeAlpha = alpha; plugin.Save(); }
        }

        if (selected.Kind == Kind.Cooldown && !selected.IsItem)
        {
            var follow = selected.FollowCombo;
            if (ImGui.Checkbox((plugin.Data.HasMonkArea(selected) ? "Variante de zone après un coup de zone" : "Suivre le combo") + "##sel", ref follow)) { selected.FollowCombo = follow; plugin.Save(); }
            if (selected.FollowCombo && !plugin.Data.HasMonkArea(selected))
            {
                SubBegin();
                if (selected.SecondCombo != 0)
                    ImGui.TextUnformatted("Deuxième combo : " + plugin.Data.EntryName(new Entry { Kind = Kind.Cooldown, Id = selected.SecondCombo }));
                if (ImGui.Button(selected.SecondCombo == 0 ? "Suivre un deuxième combo##combo2" : "Changer le deuxième combo##combo2")) OpenPicker(group, selected, combo: true);
                if (selected.SecondCombo != 0)
                {
                    ImGui.SameLine();
                    if (ImGui.Button("Retirer##combo2")) { selected.SecondCombo = 0; plugin.Save(); }
                }

                SubEnd();
            }

            var auto = !selected.NoAuto;
            if (ImGui.Checkbox("Remplacement automatique du jeu##sel", ref auto)) { selected.NoAuto = !auto; plugin.Save(); }
            if (ImGui.IsItemHovered()) ImGui.SetTooltip("Décoche pour qu'une action comme Suppuration ne se change pas d'elle-même en Aspiration d'énergie.");
            var comboDim = selected.ComboDim;
            if (ImGui.Checkbox("Assombrir tant que le combo n'est pas à cette étape##sel", ref comboDim)) { selected.ComboDim = comboDim; plugin.Save(); }
            if (ImGui.IsItemHovered()) ImGui.SetTooltip("Pour la 2e ou 3e action d'un combo : l'icône reste affichée mais sombre tant que l'action précédente du combo n'a pas été lancée.\nDécoche aussi « Suivre le combo » pour garder cette action sur l'icône.");

            // Sous la mini-barre, les boutons de remplacement sont en bas avec les autres (voir DrawGroupSettings).
            if (selected.Alternate != 0)
                ImGui.TextUnformatted("Remplacée par : " + plugin.Data.EntryName(new Entry { Kind = Kind.Cooldown, Id = selected.Alternate }));
            if (menu) ReplacementButtons(group, selected);
        }

        if (selected.Kind == Kind.Cooldown && !selected.IsItem && plugin.Data.IsCard(selected.Id))
        {
            var stylish = selected.StylishDraw;
            if (ImGui.Checkbox("Stylish Draw##sel", ref stylish)) { selected.StylishDraw = stylish; plugin.Save(); }
            if (ImGui.IsItemHovered()) ImGui.SetTooltip("Carte de l'Astromancien : l'icône du jeu dans un cadre de carte. Elle se retourne en apparaissant, et se retourne sur son dos avant de disparaître quand tu la joues.\nPour que l'icône n'apparaisse qu'une fois la carte tirée, mets la visibilité sur « Si utilisable ».");
        }

        ImGui.Spacing();
        Ui.Section("Texte sur l'icône");
        var customText = selected.CustomText;
        if (ImGui.InputTextWithHint("Texte##customtext", "Ce que tu veux afficher sur l'icône", ref customText, 40)) { selected.CustomText = customText; plugin.Save(); }
        if (selected.CustomText.Length > 0)
        {
            var places = new[] { "En haut à gauche", "En haut au centre", "En haut à droite", "Au milieu à gauche", "Au centre", "Au milieu à droite", "En bas à gauche", "En bas au centre", "En bas à droite" };
            ImGui.SetNextItemWidth(220);
            if (ImGui.BeginCombo("Place##customplace", places[Math.Clamp(selected.CustomTextPlace, 0, 8)]))
            {
                for (var i = 0; i < places.Length; i++)
                    if (ImGui.Selectable(places[i], selected.CustomTextPlace == i)) { selected.CustomTextPlace = i; plugin.Save(); }
                ImGui.EndCombo();
            }

            var customColor = selected.CustomTextColor;
            if (ImGui.ColorEdit4("Couleur##customcolor", ref customColor, ImGuiColorEditFlags.NoInputs | ImGuiColorEditFlags.AlphaBar)) { selected.CustomTextColor = customColor; plugin.Save(); }
            var customFont = selected.CustomTextFont;
            if (FontCombo("customtext", ref customFont)) { selected.CustomTextFont = customFont; plugin.Save(); }
            if (selected.CustomTextFont == Fonts.Expressway) ExpresswayInfo();
            var customOutline = selected.CustomTextOutline;
            var customOutlineColor = selected.CustomTextOutlineColor;
            var customOutlineWidth = selected.CustomTextOutlineWidth;
            if (OutlineEdit("customtext", "Contour", ref customOutline, "Couleur du contour", ref customOutlineColor, ref customOutlineWidth))
            { selected.CustomTextOutline = customOutline; selected.CustomTextOutlineColor = customOutlineColor; selected.CustomTextOutlineWidth = customOutlineWidth; plugin.Save(); }
            var customSize = selected.CustomTextSize;
            if (Ui.Slider("customsize" + selected.Key, "Taille du texte (%)", ref customSize, 40, 300)) { selected.CustomTextSize = customSize; plugin.Save(); }
            var customX = selected.CustomTextX;
            if (Ui.Int("Décalage horizontal##customx", ref customX, -40, 40)) { selected.CustomTextX = customX; plugin.Save(); }
            var customY = -selected.CustomTextY;
            if (Ui.Int("Décalage vertical##customy", ref customY, -40, 40)) { selected.CustomTextY = -customY; plugin.Save(); }
            if (ImGui.SmallButton("Police et couleur par défaut##customdefault"))
            {
                selected.CustomTextFont = "Axis";
                selected.CustomTextColor = Vector4.One;
                plugin.Save();
            }
        }

        ImGui.Spacing();
        Ui.Section("Surbrillance");
        ImGui.TextColored(Ui.Muted, "Surbrillance du jeu (combos et procs). Pour une surbrillance personnalisée, utilise l'onglet « Conditions ».");
        if (selected.Kind == Kind.Cooldown)
        {
            var procs = selected.HighlightProcs;
            if (ImGui.Checkbox("Surbrillance des combos et procs##sel", ref procs)) { selected.HighlightProcs = procs; plugin.Save(); }
        }

        var hlSpeed = selected.HighlightSpeed;
        if (Ui.Slider("hlspeed" + selected.Key, "Vitesse des pointillés", ref hlSpeed, 2, 40)) { selected.HighlightSpeed = hlSpeed; plugin.Save(); }
        ImGui.Spacing();
        Ui.Section("Durée d'un effet sur l'icône");
        {
            ImGui.TextColored(Ui.Muted, "Tant que l'effet est actif, son temps remplace la recharge. Son icône et sa surbrillance se règlent dans « Conditions ».");
            if (selected.TrackBuff == 0)
            {
                if (ImGui.Button("Choisir l'effet à suivre##track")) { OpenPicker(group, selected, true, true); pickerExtra = false; }
            }
            else
            {
                // Effets suivis par ordre de priorité : le premier présent donne son temps (et son icône) à l'icône.
                var tracks = new List<(uint Id, bool OnTarget)> { (selected.TrackBuff, selected.TrackBuffOnTarget) };
                tracks.AddRange(selected.ExtraTracks.Select(t => (t.Id, t.OnTarget)));
                var moveFrom = -1;
                var moveTo = -1;
                var removeAt = -1;
                for (var t = 0; t < tracks.Count; t++)
                {
                    ImGui.PushID(2000 + t);
                    ImGui.TextUnformatted($"{t + 1}. " + plugin.Data.EntryName(new Entry { Kind = Kind.Buff, Id = tracks[t].Id }) + (tracks[t].OnTarget ? " (cible)" : " (moi)"));
                    ImGui.SameLine();
                    if (t > 0 && ImGui.ArrowButton("##trackup", ImGuiDir.Up)) { moveFrom = t; moveTo = t - 1; }
                    else if (t == 0) ImGui.Dummy(new Vector2(ImGui.GetFrameHeight()));
                    ImGui.SameLine();
                    if (t < tracks.Count - 1 && ImGui.ArrowButton("##trackdown", ImGuiDir.Down)) { moveFrom = t; moveTo = t + 1; }
                    else if (t == tracks.Count - 1) ImGui.Dummy(new Vector2(ImGui.GetFrameHeight()));
                    ImGui.SameLine();
                    if (ImGui.Button("x##trackdrop")) removeAt = t;
                    ImGui.PopID();
                }

                var tracksChanged = false;
                if (moveFrom >= 0) { var item = tracks[moveFrom]; tracks.RemoveAt(moveFrom); tracks.Insert(moveTo, item); tracksChanged = true; }
                if (removeAt >= 0) { tracks.RemoveAt(removeAt); tracksChanged = true; }
                if (tracksChanged)
                {
                    selected.TrackBuff = tracks.Count > 0 ? tracks[0].Id : 0;
                    selected.TrackBuffOnTarget = tracks.Count > 0 && tracks[0].OnTarget;
                    selected.ExtraTracks = tracks.Skip(1).Select(t => new TrackedEffect { Id = t.Id, OnTarget = t.OnTarget }).ToList();
                    plugin.Save();
                }

                if (ImGui.Button("+ Ajouter un effet##trackadd")) { OpenPicker(group, selected, true, true); pickerExtra = true; }
                if (ImGui.IsItemHovered()) ImGui.SetTooltip("Plusieurs effets sur la même icône : le premier de la liste qui est présent donne son temps à l'icône. Les flèches règlent la priorité.");
                var trackColor = selected.TrackColor;
                if (ImGui.ColorEdit4("Couleur du temps de l'effet##trackcolor", ref trackColor, ImGuiColorEditFlags.NoInputs | ImGuiColorEditFlags.AlphaBar)) { selected.TrackColor = trackColor; plugin.Save(); }
                var trackSize = selected.TrackSize;
                if (Ui.Slider("tracksize", "Taille du temps de l'effet (% du temps de recharge)", ref trackSize, 50, 200)) { selected.TrackSize = trackSize; plugin.Save(); }
                var untilReplaced = selected.TrackAfterReplacement;
                if (ImGui.Checkbox("Seulement après avoir lancé l'action de remplacement##trackrep", ref untilReplaced)) { selected.TrackAfterReplacement = untilReplaced; plugin.Save(); }
                if (ImGui.IsItemHovered()) ImGui.SetTooltip("Exemple : Sans pitié est remplacé par Rupture sonique. Le temps vert et la surbrillance n'apparaissent qu'une fois Rupture sonique lancée.");
            }
        }

        ImGui.EndTabItem();
        }

        if (Ui.Tab("Conditions"))
        {
        DrawConditions(group, selected);
        ImGui.EndTabItem();
        }

        ImGui.EndTabBar();
        }

        // Retirer : seulement dans le menu du clic droit (l'ordre se règle en glissant les icônes).
        if (!menu) return;
        ImGui.Spacing();
        if (ImGui.Button("Retirer##sel"))
        {
            // Appliqué après le dessin : la liste d'icônes est en cours de parcours.
            later = () => group.Entries.Remove(selected);
            selectedEntry = null;
            ImGui.CloseCurrentPopup();
        }
    }

    private void DrawPicker()
    {
        // Une barre de suivi choisit son action ou son effet avec la même liste : un groupe factice lui sert de support.
        var bar = pickerBar is { } barKey ? plugin.Bars.FirstOrDefault(b => b.Key == barKey) : null;
        var group = bar != null ? new Group { Name = "barre", JobId = bar.JobId } : plugin.Groups.FirstOrDefault(g => g.Key == pickerGroup);
        if (group == null) return;

        var open = true;
        pickerJob = group.JobId != 0 ? group.JobId : Plugin.Objects.LocalPlayer?.ClassJob.RowId ?? 0;
        ImGui.SetNextWindowSize(new Vector2(560, 680), ImGuiCond.FirstUseEver);
        var forEntry = pickerEntry is { } key ? group.Entries.FirstOrDefault(e => e.Key == key) : null;
        var title = forEntry != null
            ? (pickerGlow ? (pickerTrack ? $"Effet à suivre sur l'icône : {plugin.Data.EntryName(forEntry)}" : $"Effet de surbrillance : {plugin.Data.EntryName(forEntry)}") : $"{(pickerCombo ? "Deuxième combo" : "Action de remplacement")} : {plugin.Data.EntryName(forEntry)}")
            : bar != null ? "Barre de suivi : action ou effet"
            : pickerGroupIcon ? (customIconEntry != null ? "Icône personnalisée" : $"Icône repère de : {group.Name}") : $"Ajouter à : {group.Name}";
        if (ImGui.Begin($"{title}###jolieaurapicker2", ref open))
        {
            ImGui.InputTextWithHint("##search", "Nom du sort ou de l'effet", ref search, 60);

            if (ImGui.BeginTabBar("kinds"))
            {
                var glowFor = pickerGlow ? forEntry : null;
                if (glowFor == null) DrawTab(group, "Recharge", Kind.Cooldown, forEntry);
                if (forEntry == null || glowFor != null)
                {
                    DrawTab(group, "Buff sur moi", Kind.Buff, null, glowFor);
                    DrawTab(group, "Débuff sur la cible", Kind.Debuff, null, glowFor);
                    if (forEntry == null && bar == null && !pickerGroupIcon) DrawPotionTab(group);
                }
                ImGui.EndTabBar();
            }
        }

        ImGui.End();
        if (!open) { pickerGroup = null; pickerEntry = null; pickerGlow = false; pickerGroupIcon = false; pickerBar = null; pickerCond = null; }
    }

    private uint pickerJob;

    // Potion : l'effet « Médicamenté » (49) est suivi sur l'icône, avec sa durée et une surbrillance tant qu'il dure.
    private Entry AddPotion(Group group)
    {
        var potion = new Entry { Kind = Kind.Cooldown, IsItem = true, Id = 0, TrackBuff = 49, GlowTracked = true };
        group.Entries.Add(potion);
        plugin.Save();
        return potion;
    }

    private void DrawPotionTab(Group group)
    {
        if (!Ui.Tab("Potions")) return;
        ImGui.TextColored(Ui.Muted, "Réglée d'office : durée de l'effet et surbrillance sur l'icône tant qu'il dure.");
        var sample = new Entry { Kind = Kind.Cooldown, IsItem = true, Id = 0 };
        var texture = Plugin.Textures.GetFromGameIcon(new GameIconLookup(plugin.Data.IconOf(sample, pickerJob))).GetWrapOrEmpty();
        ImGui.Image(texture.Handle, new Vector2(34));
        ImGui.SameLine();
        if (ImGui.Selectable("Potion de mon job##potion"))
        {
            selectedEntry = AddPotion(group).Key;
        }

        if (ImGui.IsItemHovered()) ImGui.SetTooltip("La meilleure potion de ton job que tu possèdes : recharge, nombre en inventaire, durée de l'effet et surbrillance.");
        ImGui.EndTabItem();
    }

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
            ImGui.Image(texture.Handle, new Vector2(34));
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
