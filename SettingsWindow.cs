using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Game.ClientState.Objects.Types;
using Dalamud.Interface.ManagedFontAtlas;
using Dalamud.Interface.Textures;
using Dalamud.Interface.Utility;

namespace JolieAuras;

public sealed class SettingsWindow
{
    private readonly Plugin plugin;
    private Guid? pickerGroup;
    private string search = string.Empty;
    private Guid? focused;
    private bool showAllStatuses;
    private int editJob = -1;
    private uint copyTarget;
    private uint lastJob = uint.MaxValue;
    private Guid? pickerEntry;
    private Guid? selectedEntry;
    private Entry? miniDrag;
    private System.Action? later;

    public bool IsOpen;

    public SettingsWindow(Plugin plugin) => this.plugin = plugin;

    private Config Config => plugin.Config;

    public void Focus(Group group)
    {
        IsOpen = true;
        focused = group.Key;
        editJob = (int)group.JobId;
    }

    public void OpenPicker(Group group, Entry? alternateFor = null)
    {
        pickerGroup = group.Key;
        pickerEntry = alternateFor?.Key;
        search = string.Empty;
    }

    // Polices agrandies à leur vraie taille (et non étirées), donc nettes.
    private IFontHandle? settingsFont;
    private IFontHandle? pickerFont;

    private static IFontHandle MakeFont(float size) =>
        Plugin.PluginInterface.UiBuilder.FontAtlas.NewDelegateFontHandle(e => e.OnPreBuild(tk => tk.AddDalamudDefaultFont(size * ImGuiHelpers.GlobalScale)));

    public void Dispose()
    {
        settingsFont?.Dispose();
        pickerFont?.Dispose();
    }

    public void Draw()
    {
        settingsFont ??= MakeFont(19);
        pickerFont ??= MakeFont(21);

        if (IsOpen)
        {
            using (settingsFont.Available ? settingsFont.Push() : null) DrawSettings();
        }

        using (pickerFont.Available ? pickerFont.Push() : null) DrawPicker();
    }

    private void DrawSettings()
    {
        ImGui.SetNextWindowSize(new Vector2(600, 700), ImGuiCond.FirstUseEver);
        if (ImGui.Begin("JolieAuras###jolieaurasettings2", ref IsOpen))
        {
            var locked = Config.Locked;
            if (ImGui.Checkbox("Verrouiller (à cocher pour jouer)", ref locked))
            {
                Config.Locked = locked;
                plugin.Save();
            }

            if (ImGui.BeginTabBar("reglages"))
            {
                // Un clic sur la poignée d'un groupe ramène sur l'onglet des groupes.
                var flags = focused != null ? ImGuiTabItemFlags.SetSelected : ImGuiTabItemFlags.None;
                if (ImGui.BeginTabItem("Groupes", flags))
                {
                    DrawGroups();
                    ImGui.EndTabItem();
                }

                if (ImGui.BeginTabItem("Profils"))
                {
                    DrawProfiles();
                    ImGui.EndTabItem();
                }

                if (ImGui.BeginTabItem("Options"))
                {
                    DrawOptions();
                    ImGui.EndTabItem();
                }

                ImGui.EndTabBar();
            }

            // Une seule image suffit à ramener sur l'onglet des groupes : sinon il reste forcé et les autres onglets clignotent.
            focused = null;
        }

        ImGui.End();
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

        if (ImGui.Button("Nouveau groupe"))
        {
            plugin.Groups.Add(new Group { Name = NewGroupName(job), JobId = job });
            plugin.Save();
        }

        ImGui.Separator();
        var delete = DrawList(plugin.Groups.Where(g => g.JobId == job).ToList());

        if (job != 0)
        {
            var everywhere = plugin.Groups.Where(g => g.JobId == 0).ToList();
            if (everywhere.Count > 0 && ImGui.CollapsingHeader("Groupes valables pour tous les jobs"))
                delete ??= DrawList(everywhere);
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

    private Group? DrawList(List<Group> groups)
    {
        Group? delete = null;
        foreach (var group in groups)
        {
            var focus = focused == group.Key;
            if (focus) ImGui.SetNextItemOpen(true);
            // Nom du groupe en doré.
            ImGui.PushStyleColor(ImGuiCol.Text, new Vector4(1f, 0.82f, 0.35f, 1f));
            var expanded = ImGui.CollapsingHeader($"{group.Name}###{group.Key}");
            ImGui.PopStyleColor();
            if (focus)
            {
                ImGui.SetScrollHereY();
                focused = null;
            }

            if (!expanded) continue;
            ImGui.PushID(group.Key.ToString());
            if (DrawGroupSettings(group)) delete = group;
            ImGui.PopID();
        }

        return delete;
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
        var name = current.Name;
        if (ImGui.InputText("Nom du profil", ref name, 40)) { current.Name = name; plugin.Save(); }

        if (ImGui.Button("Nouveau profil"))
        {
            var job = Plugin.Objects.LocalPlayer?.ClassJob.RowId ?? 0;
            var created = new Profile
            {
                Name = $"Profil {Config.Profiles.Count + 1}",
                Groups = new List<Group> { new() { Name = job == 0 ? "Groupe 1" : plugin.Data.JobAbbreviation(job), JobId = job } },
            };
            Config.Profiles.Add(created);
            plugin.Assign(created);
        }

        ImGui.SameLine();
        if (ImGui.Button("Dupliquer"))
        {
            var copy = new Profile { Name = $"{current.Name} (copie)", Groups = Group.CopyAll(current.Groups) };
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
        var changed = false;

        var mask = Config.Mask;
        if (ImGui.Checkbox("Masque (style interface modifiée)", ref mask)) { Config.Mask = mask; changed = true; }

        var tooltips = Config.Tooltips;
        if (ImGui.Checkbox("Infobulle au survol", ref tooltips)) { Config.Tooltips = tooltips; changed = true; }

        var costDebug = Config.CostDebug;
        if (ImGui.Checkbox("Diagnostic du coût (affiche type:valeur/coût réel)", ref costDebug)) { Config.CostDebug = costDebug; changed = true; }

        var cost = Config.ShowCost;
        if (ImGui.Checkbox("Afficher le coût en mana", ref cost)) { Config.ShowCost = cost; changed = true; }

        if (Config.Tooltips)
        {
            var frame = Config.TooltipFrame;
            if (ImGui.Checkbox("Infobulle dans un cadre déplaçable (déverrouillé)", ref frame)) { Config.TooltipFrame = frame; changed = true; }

            var near = Config.TooltipNearMouse;
            if (!Config.TooltipFrame && ImGui.Checkbox("Infobulle du jeu près de la souris", ref near)) { Config.TooltipNearMouse = near; changed = true; }

            if (Config.TooltipFrame || Config.TooltipNearMouse)
            {
                var tx = Config.TooltipX;
                if (ImGui.SliderInt("Décalage de l'infobulle, horizontal", ref tx, -300, 300)) { Config.TooltipX = tx; changed = true; }

                var ty = Config.TooltipY;
                if (ImGui.SliderInt("Décalage de l'infobulle, vertical", ref ty, -300, 300)) { Config.TooltipY = ty; changed = true; }
            }
        }

        var avoid = Config.AvoidWindows;
        if (ImGui.Checkbox("Masquer les groupes sous les fenêtres du jeu", ref avoid)) { Config.AvoidWindows = avoid; changed = true; }

        var minutes = Config.LongInMinutes;
        if (ImGui.Checkbox("Temps longs en minutes (sinon en secondes)", ref minutes)) { Config.LongInMinutes = minutes; changed = true; }

        if (changed) plugin.Save();

        if (ImGui.CollapsingHeader("Copier les groupes d'un job vers un autre")) DrawCopy();
        if (ImGui.CollapsingHeader("Grille d'alignement")) DrawGridOptions();
        if (ImGui.CollapsingHeader("Recharge et surbrillance")) DrawStyle();
        if (ImGui.CollapsingHeader("Textes (recharge et stacks)")) DrawTexts();
        if (ImGui.CollapsingHeader("Masquer les barres du jeu")) DrawBars();
    }

    private uint copySource;

    private void DrawCopy()
    {
        if (copySource == 0) copySource = Plugin.Objects.LocalPlayer?.ClassJob.RowId ?? 0;

        if (ImGui.BeginCombo("Depuis le job", plugin.Data.JobName(copySource)))
        {
            JobList(copySource, false, 0, id => copySource = id);
            ImGui.EndCombo();
        }

        if (ImGui.BeginCombo("Vers le job", copyTarget == 0 ? "Choisir..." : plugin.Data.JobName(copyTarget)))
        {
            JobList(copyTarget, false, copySource, id => copyTarget = id);
            ImGui.EndCombo();
        }

        var count = plugin.Groups.Count(g => g.JobId == copySource);
        ImGui.TextDisabled($"{count} groupe(s) à copier.");
        if (copySource != 0 && copyTarget != 0 && copyTarget != copySource && count > 0 && ImGui.Button("Copier"))
        {
            plugin.Groups.AddRange(Group.CopyAll(plugin.Groups.Where(g => g.JobId == copySource).ToList(), copyTarget));
            plugin.Save();
        }
    }

    private void DrawGridOptions()
    {
        var changed = false;

        var show = Config.ShowGrid;
        if (ImGui.Checkbox("Afficher la grille (groupes déverrouillés)", ref show)) { Config.ShowGrid = show; changed = true; }

        var snap = Config.SnapToGrid;
        if (ImGui.Checkbox("Aimanter les groupes à la grille", ref snap)) { Config.SnapToGrid = snap; changed = true; }

        var step = Config.GridSize;
        if (ImGui.SliderInt("Espacement de la grille", ref step, 20, 200)) { Config.GridSize = step; changed = true; }

        if (changed) plugin.Save();
    }

    private static readonly string[] BarModes =
        { "Normale", "Toujours visible en combat", "Visible au survol", "Jamais visible" };

    // Titre de sous-section : un trait puis un texte coloré.
    private static void Title(string text)
    {
        ImGui.Separator();
        ImGui.TextColored(new Vector4(0.45f, 0.8f, 1f, 1f), text);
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

    // Couleur et position du texte de recharge et des stacks, et couleurs selon le temps restant.
    private void DrawTexts()
    {
        var changed = false;

        Title("Texte de recharge");
        var color = Config.CooldownColor;
        if (ImGui.ColorEdit4("Couleur##cd", ref color)) { Config.CooldownColor = color; changed = true; }

        var x = Config.CooldownX;
        if (ImGui.SliderInt("Décalage horizontal##cd", ref x, -40, 40)) { Config.CooldownX = x; changed = true; }

        var y = Config.CooldownY;
        if (ImGui.SliderInt("Décalage vertical##cd", ref y, -40, 40)) { Config.CooldownY = y; changed = true; }

        if (ImGui.SmallButton("Police et couleur par défaut##cd"))
        {
            Config.CooldownFont = "TrumpGothic";
            Config.CooldownColor = Vector4.One;
            changed = true;
        }

        var cdFont = Config.CooldownFont;
        if (FontCombo("cd", ref cdFont)) { Config.CooldownFont = cdFont; changed = true; }

        var cdOutline = Config.CooldownOutline;
        var cdOutlineColor = Config.CooldownOutlineColor;
        var cdOutlineWidth = Config.CooldownOutlineWidth;
        if (OutlineEdit("cd", "Contour", ref cdOutline, "Couleur du contour", ref cdOutlineColor, ref cdOutlineWidth))
        { Config.CooldownOutline = cdOutline; Config.CooldownOutlineColor = cdOutlineColor; Config.CooldownOutlineWidth = cdOutlineWidth; changed = true; }

        var byTime = Config.CooldownByTime;
        if (ImGui.Checkbox("Couleur selon le temps restant", ref byTime)) { Config.CooldownByTime = byTime; changed = true; }

        if (Config.CooldownByTime)
        {
            var tiers = Config.Tiers ??= Config.DefaultTiers();
            ImGui.TextDisabled("Sous ce temps restant, le texte prend la couleur du palier. Sinon : la couleur ci-dessus.");
            var remove = -1;
            for (var i = 0; i < tiers.Count; i++)
            {
                ImGui.PushID(i);
                var tier = tiers[i];
                var seconds = (int)tier.Seconds;
                ImGui.SetNextItemWidth(160);
                if (ImGui.SliderInt("secondes##t", ref seconds, 1, 120)) { tier.Seconds = seconds; changed = true; }
                ImGui.SameLine();
                var tierColor = tier.Color;
                if (ImGui.ColorEdit4("##tc", ref tierColor, ImGuiColorEditFlags.NoInputs)) { tier.Color = tierColor; changed = true; }
                ImGui.SameLine();
                if (ImGui.SmallButton("Retirer")) remove = i;
                ImGui.PopID();
            }

            if (remove >= 0) { tiers.RemoveAt(remove); changed = true; }
            if (ImGui.Button("Ajouter un palier")) { tiers.Add(new Tier { Seconds = 15, Color = new Vector4(1f, 1f, 0.3f, 1) }); changed = true; }
        }

        Title("Coût en mana");
        var costColor = Config.CostColor;
        if (ImGui.ColorEdit4("Couleur (normale)##co", ref costColor)) { Config.CostColor = costColor; changed = true; }

        var lackColor = Config.CostLackColor;
        if (ImGui.ColorEdit4("Couleur (mana manquante ou hors de portée)##co", ref lackColor)) { Config.CostLackColor = lackColor; changed = true; }

        if (ImGui.SmallButton("Police et couleurs par défaut##co"))
        {
            Config.CostFont = "Axis";
            Config.CostColor = Config.DefaultCostColor;
            Config.CostLackColor = Config.DefaultCostLack;
            changed = true;
        }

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
            if (ImGui.ColorEdit4("Couleur du contour (mana manquante ou hors de portée)##co", ref lackOutline)) { Config.CostLackOutlineColor = lackOutline; changed = true; }
        }

        var costSize = Config.CostSize;
        if (ImGui.SliderInt("Taille (%)##co", ref costSize, 50, 200)) { Config.CostSize = costSize; changed = true; }

        var cx = Config.CostX;
        if (ImGui.SliderInt("Décalage horizontal##co", ref cx, -40, 40)) { Config.CostX = cx; changed = true; }

        var cy = Config.CostY;
        if (ImGui.SliderInt("Décalage vertical##co", ref cy, -40, 40)) { Config.CostY = cy; changed = true; }

        Title("Texte des stacks");
        var stackColor = Config.StackColor;
        if (ImGui.ColorEdit4("Couleur##st", ref stackColor)) { Config.StackColor = stackColor; changed = true; }

        if (ImGui.SmallButton("Police et couleur par défaut##st"))
        {
            Config.StackFont = "MiedingerMid";
            Config.StackColor = Vector4.One;
            changed = true;
        }

        var stFont = Config.StackFont;
        if (FontCombo("st", ref stFont)) { Config.StackFont = stFont; changed = true; }

        if (Config.CooldownFont == Fonts.Expressway || Config.CostFont == Fonts.Expressway || Config.StackFont == Fonts.Expressway)
            ExpresswayInfo();

        var stOutline = Config.StackOutline;
        var stOutlineColor = Config.StackOutlineColor;
        var stOutlineWidth = Config.StackOutlineWidth;
        if (OutlineEdit("st", "Contour", ref stOutline, "Couleur du contour", ref stOutlineColor, ref stOutlineWidth))
        { Config.StackOutline = stOutline; Config.StackOutlineColor = stOutlineColor; Config.StackOutlineWidth = stOutlineWidth; changed = true; }

        var sx = Config.StackX;
        if (ImGui.SliderInt("Décalage horizontal##st", ref sx, -40, 40)) { Config.StackX = sx; changed = true; }

        var sy = Config.StackY;
        if (ImGui.SliderInt("Décalage vertical##st", ref sy, -40, 40)) { Config.StackY = sy; changed = true; }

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

        changed |= ImGui.ColorEdit4($"{colorLabel}##{id}oc", ref color);
        changed |= ImGui.SliderInt($"Épaisseur du contour##{id}ow", ref width, 1, 4);
        return changed;
    }

    private void DrawStyle()
    {
        var changed = false;

        var sweep = Config.Sweep;
        if (ImGui.Checkbox("Balayage de recharge", ref sweep)) { Config.Sweep = sweep; changed = true; }

        var fade = Config.FadeOnCooldown;
        if (ImGui.Checkbox("Icône transparente quand indisponible", ref fade)) { Config.FadeOnCooldown = fade; changed = true; }

        if (Config.FadeOnCooldown)
        {
            var alpha = Config.FadeAlpha;
            if (ImGui.SliderFloat("Opacité", ref alpha, 0.1f, 0.9f)) { Config.FadeAlpha = alpha; changed = true; }
        }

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
            if (ImGui.SliderInt("Fin de l'assombrissement (% de l'incantation)", ref end, 50, 100)) { Config.DarkenEnd = end; changed = true; }
        }

        var flash = Config.Flash;
        if (ImGui.Checkbox("Flash à l'utilisation d'une action", ref flash)) { Config.Flash = flash; changed = true; }

        if (Config.Flash)
        {
            var intensity = Config.FlashIntensity;
            if (ImGui.SliderInt("Intensité du flash (%)", ref intensity, 10, 100)) { Config.FlashIntensity = intensity; changed = true; }
        }

        var highlight = Config.Highlight;
        if (ImGui.Checkbox("Surbrillance des combos et procs", ref highlight)) { Config.Highlight = highlight; changed = true; }

        var speed = Config.HighlightSpeed;
        if (ImGui.SliderInt("Vitesse des pointillés", ref speed, 2, 40)) { Config.HighlightSpeed = speed; changed = true; }

        if (changed) plugin.Save();
    }

    private bool DrawGroupSettings(Group group)
    {
        // D'abord les icônes du groupe, puis leur taille, espacement et nombre par rangée.
        DrawMiniBar(group);

        var changed = false;

        var size = (int)MathF.Round(group.IconSize);
        if (ImGui.SliderInt("Taille des icônes", ref size, 20, 160)) { group.IconSize = size; changed = true; }

        var spacing = group.Spacing;
        if (ImGui.SliderFloat("Espacement", ref spacing, 0, 20)) { group.Spacing = spacing; changed = true; }

        var perLine = group.MaxPerLine;
        var perLineLabel = group.Vertical ? "Icônes par colonne (0 = illimité)" : "Icônes par rangée (0 = illimité)";
        if (ImGui.SliderInt(perLineLabel, ref perLine, 0, 20)) { group.MaxPerLine = perLine; changed = true; }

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

        var collapse = group.Collapse;
        if (ImGui.Checkbox("Resserrer quand une icône est masquée", ref collapse)) { group.Collapse = collapse; changed = true; }

        var combat = group.CombatOnly;
        if (ImGui.Checkbox("Seulement en combat", ref combat)) { group.CombatOnly = combat; changed = true; }

        if (changed) plugin.Save();

        if (ImGui.Button("Ajouter un sort ou un effet")) OpenPicker(group);
        ImGui.SameLine();
        if (ImGui.Button("Renommer")) ImGui.OpenPopup("renommer");
        if (ImGui.BeginPopup("renommer"))
        {
            var name = group.Name;
            ImGui.SetNextItemWidth(260);
            if (ImGui.InputText("##nom", ref name, 40)) { group.Name = name; plugin.Save(); }
            if (ImGui.IsItemDeactivated() && ImGui.IsKeyPressed(ImGuiKey.Enter)) ImGui.CloseCurrentPopup();
            ImGui.EndPopup();
        }

        ImGui.SameLine();
        if (ImGui.Button("Dupliquer"))
        {
            later = () =>
            {
                var copy = Group.CopyAll(new[] { group }).First();
                copy.Name = $"{group.Name} (copie)";
                copy.Parent = null;
                copy.Position = group.Position + new Vector2(30, 30);
                plugin.Groups.Add(copy);
            };
        }

        ImGui.SameLine();
        return ImGui.Button("Supprimer le groupe (Ctrl + clic)") && ImGui.GetIO().KeyCtrl;
    }

    private static readonly string[] VisibilityCooldown = { "Toujours afficher (grisé sinon)", "Seulement si prêt", "Seulement si en recharge", "Seulement si utilisable (prêt et lançable)" };
    private static readonly string[] VisibilityStatus = { "Toujours afficher (grisé sinon)", "Seulement si actif", "Seulement si absent" };

    // Mini-barre d'actions : les icônes du groupe, à régler une par une sans passer par le jeu.
    private void DrawMiniBar(Group group)
    {
        ImGui.Separator();
        ImGui.TextUnformatted("Icônes du groupe (clic pour régler, glisser pour ordonner)");

        var player = Plugin.Objects.LocalPlayer;
        var target = Plugin.Targets.Target as IBattleChara;
        var size = new Vector2(ImGui.GetFontSize() * 2.6f);
        var spacing = ImGui.GetStyle().ItemSpacing.X;
        var rects = new List<(Vector2 Min, Vector2 Max, int Index)>();
        var draw = ImGui.GetWindowDrawList();
        var width = ImGui.GetContentRegionAvail().X;
        var used = 0f;

        for (var i = 0; i < group.Entries.Count; i++)
        {
            var entry = group.Entries[i];
            if (used + size.X > width && used > 0) used = 0;
            else if (i > 0) ImGui.SameLine();
            used += size.X + spacing;

            var iconId = player != null ? plugin.Data.Read(entry, player, target).IconId : plugin.Data.IconOf(entry);
            if (iconId == 0) iconId = plugin.Data.IconOf(entry);
            var texture = Plugin.Textures.GetFromGameIcon(new GameIconLookup(iconId)).GetWrapOrEmpty();
            var pos = ImGui.GetCursorScreenPos();
            ImGui.Image(texture.Handle, size);

            ImGui.SetCursorScreenPos(pos);
            ImGui.InvisibleButton($"##mini{entry.Key}", size);
            if (ImGui.IsItemClicked()) selectedEntry = entry.Key;
            if (ImGui.IsItemActive() && ImGui.IsMouseDragging(ImGuiMouseButton.Left)) miniDrag = entry;
            if (ImGui.IsItemHovered()) ImGui.SetTooltip(plugin.Data.EntryName(entry));

            rects.Add((pos, pos + size, i));
            if (selectedEntry == entry.Key)
                draw.AddRect(pos, pos + size, ImGui.GetColorU32(new Vector4(0.3f, 0.8f, 1f, 1f)), 0, ImDrawFlags.None, 2.5f);
        }

        if (group.Entries.Count > 0 && used + size.X <= width) ImGui.SameLine();
        if (ImGui.Button($"+##mini{group.Key}", size)) OpenPicker(group);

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

        var selected = group.Entries.FirstOrDefault(e => e.Key == selectedEntry);
        if (selected == null) return;

        ImGui.Spacing();
        ImGui.TextColored(new Vector4(0.45f, 0.8f, 1f, 1f), plugin.Data.EntryName(selected));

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

        if (selected.Kind == Kind.Cooldown)
        {
            var follow = selected.FollowCombo;
            if (ImGui.Checkbox("Suivre le combo##sel", ref follow)) { selected.FollowCombo = follow; plugin.Save(); }
            var auto = !selected.NoAuto;
            if (ImGui.Checkbox("Remplacement automatique du jeu##sel", ref auto)) { selected.NoAuto = !auto; plugin.Save(); }
            if (ImGui.IsItemHovered()) ImGui.SetTooltip("Décoche pour qu'une action comme Suppuration ne se change pas d'elle-même en Aspiration d'énergie.");

            if (selected.Alternate == 0)
            {
                if (ImGui.Button("Ajouter une action de remplacement")) OpenPicker(group, selected);
            }
            else
            {
                ImGui.TextUnformatted("Remplacée par : " + plugin.Data.EntryName(new Entry { Kind = Kind.Cooldown, Id = selected.Alternate }));
                if (ImGui.Button("Changer##alt")) OpenPicker(group, selected);
                ImGui.SameLine();
                if (ImGui.Button("Retirer le remplacement")) { selected.Alternate = 0; plugin.Save(); }
            }
        }

        var position = group.Entries.IndexOf(selected);
        if (ImGui.Button("Avancer##sel") && position > 0)
        {
            group.Entries.RemoveAt(position);
            group.Entries.Insert(position - 1, selected);
            plugin.Save();
        }

        ImGui.SameLine();
        if (ImGui.Button("Reculer##sel") && position < group.Entries.Count - 1)
        {
            group.Entries.RemoveAt(position);
            group.Entries.Insert(position + 1, selected);
            plugin.Save();
        }

        ImGui.SameLine();
        if (ImGui.Button("Retirer##sel"))
        {
            group.Entries.Remove(selected);
            selectedEntry = null;
            plugin.Save();
        }

        ImGui.Separator();
    }

    private void DrawPicker()
    {
        var group = plugin.Groups.FirstOrDefault(g => g.Key == pickerGroup);
        if (group == null) return;

        var open = true;
        pickerJob = group.JobId != 0 ? group.JobId : Plugin.Objects.LocalPlayer?.ClassJob.RowId ?? 0;
        ImGui.SetNextWindowSize(new Vector2(560, 680), ImGuiCond.FirstUseEver);
        var forEntry = pickerEntry is { } key ? group.Entries.FirstOrDefault(e => e.Key == key) : null;
        var title = forEntry != null ? $"Action de remplacement : {plugin.Data.EntryName(forEntry)}" : $"Ajouter à : {group.Name}";
        if (ImGui.Begin($"{title}###jolieaurapicker2", ref open))
        {
            ImGui.InputTextWithHint("##search", "Nom du sort ou de l'effet", ref search, 60);

            if (ImGui.BeginTabBar("kinds"))
            {
                DrawTab(group, "Recharge", Kind.Cooldown, forEntry);
                if (forEntry == null)
                {
                    DrawTab(group, "Buff sur moi", Kind.Buff, null);
                    DrawTab(group, "Débuff sur la cible", Kind.Debuff, null);
                }
                ImGui.EndTabBar();
            }
        }

        ImGui.End();
        if (!open) { pickerGroup = null; pickerEntry = null; }
    }

    private uint pickerJob;

    private void DrawTab(Group group, string label, Kind kind, Entry? alternateFor)
    {
        if (!ImGui.BeginTabItem(label)) return;

        var suggest = search.Length < 2;
        if (suggest) ImGui.TextUnformatted("Le job du groupe et son rôle. Tape deux lettres pour chercher.");

        if (kind != Kind.Cooldown)
            ImGui.Checkbox("Tout afficher (hors de mon job)", ref showAllStatuses);

        var job = pickerJob;
        var results = suggest
            ? (kind == Kind.Cooldown ? plugin.Data.JobActions(job) : showAllStatuses ? new List<SearchResult>() : plugin.Data.JobStatuses(job).Where(r => plugin.Data.Matches(kind, r)).ToList())
            : plugin.Data.Search(kind, search, job, showAllStatuses).ToList();
        // Les versions qui s'améliorent avec le niveau ne forment qu'une ligne.
        if (kind == Kind.Cooldown) results = plugin.Data.Collapse(results, job).ToList();
        // Actions du job d'abord, puis celles du rôle ; chaque liste par niveau d'acquisition
        // (une lignée compte au niveau de sa version de base).
        var ordered = kind == Kind.Cooldown
            ? results.Select(r => (Result: r, Info: plugin.Data.ActionInfo(r.Id)))
                     .OrderBy(x => x.Info.Role).ThenBy(x => x.Info.Level).ThenBy(x => x.Result.Name).ToList()
            : results.Select(r => (Result: r, Info: (Level: 0u, Role: false))).ToList();
        bool? section = null;
        foreach (var (result, info) in ordered)
        {
            if (kind == Kind.Cooldown && section != info.Role)
            {
                section = info.Role;
                ImGui.Spacing();
                ImGui.TextColored(new Vector4(0.45f, 0.8f, 1f, 1f), info.Role ? "Actions de rôle" : $"Actions de {plugin.Data.JobName(job)}");
                ImGui.Separator();
            }

            var texture = Plugin.Textures.GetFromGameIcon(new GameIconLookup(result.IconId)).GetWrapOrEmpty();
            ImGui.Image(texture.Handle, new Vector2(34));
            ImGui.SameLine();
            var line = kind == Kind.Cooldown && info.Level > 0 ? $"Nv {info.Level}  {result.Name}" : result.Name;
            if (ImGui.Selectable($"{line}##{result.Id}"))
            {
                if (alternateFor != null)
                {
                    alternateFor.Alternate = result.Id;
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
