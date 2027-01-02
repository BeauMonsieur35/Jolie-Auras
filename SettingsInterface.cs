using System.Numerics;
using Dalamud.Bindings.ImGui;

namespace JolieAuras;

// Pages de l'interface : rappels, quêtes, panneau de job, curseur, barres du jeu, général, profils.
public sealed partial class SettingsWindow
{
    private void DrawReminderPage()
    {
        var c = Config;
        Ui.Columns();
        Ui.Card("Apparence");
        Num("Taille", (int)c.RoleReminderSize, 30, 200, v => c.RoleReminderSize = v);
        AlphaRow(c.RemindersAlpha, v => c.RemindersAlpha = v);
        Ui.EndCard();
        PositionCard("rappels");
        Ui.SecondColumn();
        Ui.Card("Quand l'afficher");
        VisibleRow(c.RemindersFightOnly, !c.RemindersInCombat, (a, b) => (c.RemindersFightOnly, c.RemindersInCombat) = (a, !b));
        Ui.EndCard();
        Ui.Card("Rappels", "Au milieu de l'écran, quand il manque quelque chose.");
        Tog("Posture de tank", c.RoleReminder, v => c.RoleReminder = v);
        Tog("Nourriture", c.FoodReminder, v => c.FoodReminder = v);
        Tog("Familier absent", c.PetReminder, v => c.PetReminder = v, "Invocateur et Érudit.");
        Tog("Kardia", c.KardiaReminder, v => c.KardiaReminder = v, "Sage.");
        Tog("Partenaire de danse", c.PartnerReminder, v => c.PartnerReminder = v, "Danseur, à partir du niveau 60, avec au moins un équipier près de moi. Cible quelqu'un du groupe puis clique sur l'icône pour le choisir.");
        Ui.EndCard();
        Ui.Join();
    }

    private void DrawQuestCards()
    {
        if (TogCard("Téléportation des quêtes", Config.QuestTeleport, v => Config.QuestTeleport = v, "Bouton à côté des quêtes suivies."))
        {
            Seg("Cristal", CrystalTints, Config.QuestTeleportThemed ? 1 : 0, v => Config.QuestTeleportThemed = v == 1);
            Num("Taille", Config.QuestTeleportSize, 12, 48, v => Config.QuestTeleportSize = v);
            Num("Décalage X", Config.QuestTeleportX, -300, 300, v => Config.QuestTeleportX = v);
            Num("Décalage Y", -Config.QuestTeleportY, -100, 100, v => Config.QuestTeleportY = -v);
            Seg("Côté", LeftRight, Config.QuestTeleportRight ? 1 : 0, v => Config.QuestTeleportRight = v == 1, "Côté du titre de la quête.");
        }

        Ui.EndCard();
        if (TogCard("Phrases des quêtes", Config.QuestSay, v => Config.QuestSay = v, "Quand une quête suivie demande d'écrire une phrase en mode Dire, un bouton à côté de l'objectif l'écrit pour toi. Place-toi d'abord à l'endroit indiqué."))
        {
            Num("Taille", Config.QuestSaySize, 12, 48, v => Config.QuestSaySize = v);
            Num("Décalage X", Config.QuestSayX, -300, 300, v => Config.QuestSayX = v);
            Num("Décalage Y", -Config.QuestSayY, -100, 100, v => Config.QuestSayY = -v);
            Seg("Côté", LeftRight, Config.QuestSayRight ? 1 : 0, v => Config.QuestSayRight = v == 1, "Côté de l'objectif.");
        }

        Ui.EndCard();
    }

    private void DrawFatePage()
    {
        var c = Config;
        Ui.Columns();
        Ui.Card("Apparence", "La largeur et la hauteur se règlent en tirant les bords de la fenêtre.");
        AlphaRow(c.FateAlpha, v => c.FateAlpha = v);
        Tog("Fond et bordure", !c.FateBare, v => c.FateBare = !v);
        TogTint("Bonus d'expérience", c.FateBonusTint, v => c.FateBonusTint = v, c.FateBonusColor, v => c.FateBonusColor = v, "Colore les ALÉA qui donnent un bonus.");
        Ui.EndCard();
        PositionCard("aleas");
        Ui.SecondColumn();
        Ui.Card("Quand l'afficher", "Les ALÉA de la zone, avec le temps, l'avancement et le bonus.");
        VisibleRow(c.FateCombatOnly, c.FateCalmOnly, (a, b) => (c.FateCombatOnly, c.FateCalmOnly) = (a, b));
        Ui.EndCard();
        Ui.Card("Textes");
        var look = LookOf(c.FateText, 0);
        (look.Min, look.Max) = (10, 40);
        if (TextRow("Texte", null, null, look)) Keep(c.FateText, look);
        Ui.EndCard();
        Ui.Join();
    }

    // « QoL » : les petits plus, chacun avec son interrupteur.
    private void DrawComfortPage()
    {
        Ui.Split();
        DrawCursorCard();
        DrawSelfGlowCard();
        Ui.SecondColumn();
        DrawQuestCards();
        Ui.Join();
    }

    private void DrawCursorCard()
    {
        if (!TogCard("Curseur", Config.CursorRing, v => Config.CursorRing = v, "Un rond qui suit ta souris. Sa couleur donne ta position par rapport à la cible.")) { Ui.EndCard(); return; }
        Num("Taille", Config.CursorRingSize, 16, 96, v => Config.CursorRingSize = v);
        Num("Décalage X", Config.CursorRingDx, -40, 40, v => Config.CursorRingDx = v);
        Num("Décalage Y", -Config.CursorRingDy, -40, 40, v => Config.CursorRingDy = -v);
        Tog("Balayage du GCD", Config.CursorRingGcd, v => Config.CursorRingGcd = v);
        One("Couleur de dos", Config.RingBackColor, v => Config.RingBackColor = v);
        One("Couleur de flanc", Config.RingFlankColor, v => Config.RingFlankColor = v);
        One("Couleur de face", Config.RingFrontColor, v => Config.RingFrontColor = v);
        One("Couleur sans cible", Config.RingNoneColor, v => Config.RingNoneColor = v);
        Ui.EndCard();
    }

    private static readonly string[] ShortBarModes = { "Normale", "En combat", "Au survol", "Jamais" };

    private void DrawGameBarsPage()
    {
        Ui.Split();
        Ui.Card("Barres d'action", "En combat : toujours visible en combat.");
        Ui.Row("Toutes");
        Ui.List("Choisir", () =>
        {
            for (var i = 0; i < ShortBarModes.Length; i++)
                if (ImGui.Selectable(ShortBarModes[i])) { Array.Fill(Config.Bars, (BarMode)i); touched = true; }
        });
        Ui.EndRow();
        for (var i = 0; i < Config.Bars.Length; i++)
        {
            var at = i;
            Pick($"Barre {i + 1}", ShortBarModes, (int)Config.Bars[i], v => Config.Bars[at] = (BarMode)v);
        }

        Ui.EndCard();
        Ui.SecondColumn();
        Ui.Card("Inventaire");
        Pick("Sacs", ShortBarModes, (int)Config.InventoryMode, v => Config.InventoryMode = (BarMode)v);
        Ui.EndCard();
        Ui.Card("Noms");
        Tog("PNJ qui parlent", Config.HideTalkingNames, v => Config.HideTalkingNames = v, "Cache le nom d'un PNJ tant que sa bulle de dialogue est affichée. Marche avec les noms du jeu et ceux de Jolie-Auras.");
        Ui.EndCard();
        Ui.Card("Quêtes");
        Pick("Quête suivante de l'épopée", ShortBarModes, (int)Config.StoryMode, v => Config.StoryMode = (BarMode)v);
        Ui.EndCard();
        ImmersionCard();
        Ui.Join();
    }

    private void ImmersionCard()
    {
        Ui.Card("Immersion", "Ce qui reste visible sur une monture. Éteint : caché tant que tu es dessus.");
        var away = Mounts.Hidden(Config);
        Tog("Tous", away.Count == 0, v =>
        {
            away.Clear();
            if (!v) away.AddRange(Mounts.Modules);
        });
        foreach (var module in Mounts.Modules)
            Tog(module, !away.Contains(module), v =>
            {
                away.Remove(module);
                if (!v) away.Add(module);
            });
        Ui.EndCard();
    }

    // Couleurs toutes prêtes du plugin ; la première est celle de départ.
    private static readonly (string Name, Vector4 Color)[] StripTones =
    {
        ("Lilas", Ui.StripDefault), ("Vert", new(0.37f, 0.88f, 0.54f, 1f)), ("Lavande", Rgb(0xB79CED)), ("Rose poudré", Rgb(0xE39AB4)), ("Corail", Rgb(0xE57F73)), ("Pêche", Rgb(0xF0A07A)),
        ("Or doux", Rgb(0xE0B15E)), ("Champagne", Rgb(0xD9C7A3)), ("Turquoise", Rgb(0x5EC4B6)), ("Bleu ardoise", Rgb(0x8FA8D8)),
    };

    private static Vector4 Rgb(uint hex) => new((hex >> 16 & 255) / 255f, (hex >> 8 & 255) / 255f, (hex & 255) / 255f, 1);

    private static readonly string[] GeneralTabs = { "Couleurs", "Textes", "Barres", "Infobulle", "Grille et fenêtres", "Mini-carte" };

    private void DrawGeneralPage(int tab)
    {
        switch (tab)
        {
            case 0: DrawColors(); break;
            case 1: Ui.Split(); DrawGlobalText(); Ui.Join(); break;
            case 2: Ui.Split(); DrawGlobalTexture(); DrawGlobalBack(); Ui.Join(); break;
            case 3: DrawTips(); break;
            case PlacementTab: DrawPlacing(); break;
            default: DrawMapButtons(); break;
        }
    }

    private void DrawColors()
    {
        Ui.Split();
        if (Ui.CardButton("Couleurs des paramètres", "Par défaut", "Réglages, infobulle, panneau des jobs, journal et ALÉA. Le mog et le dé suivent la couleur du plugin.")) { (Config.WindowColor, Config.StripColor, Config.WindowTextColor, Config.WindowTitleColor) = (Ui.BackDefault, Ui.StripDefault, Ui.Ink, null); touched = true; }
        Ui.Row("Couleur");
        foreach (var (name, tone) in StripTones.Reverse())
            if (Ui.Dot(tone, name, (Config.StripColor - tone).Length() < 0.01f)) { Config.StripColor = tone; touched = true; }
        Ui.EndRow();
        Ui.Row("Autre couleur", "Celle du liseré, des interrupteurs allumés, du mog et du dé.");
        var strip = Config.StripColor;
        if (Ui.Swatch(ref strip, "lisere")) { Config.StripColor = strip; touched = true; }
        Ui.EndRow();
        Ui.Row("Fond");
        var back = Config.WindowColor;
        if (Ui.Swatch(ref back, "fond")) { Config.WindowColor = back; touched = true; }
        Ui.EndRow();
        Ui.Row("Couleur des titres", "Les titres des cadres et ceux du menu de gauche.\nTant que tu n'y touches pas : jaune doux dans les cadres, couleur du plugin dans le menu.");
        var title = Ui.TitleInk;
        if (Ui.Swatch(ref title, "titres")) { Config.WindowTitleColor = title; touched = true; }
        Ui.EndRow();
        Ui.Row("Textes des modules", "Les textes clairs des fenêtres du plugin, dont les noms des modules à gauche.");
        var ink = Config.WindowTextColor;
        if (Ui.Swatch(ref ink, "encre")) { Config.WindowTextColor = ink; touched = true; }
        Ui.EndRow();
        Ui.EndCard();
        Ui.Join();

        if (Ui.CardButton("Couleurs des jobs", "Par défaut", "Dans les cadres, le journal de combat et le journal détaillé.")) { Config.JobColors = null; touched = true; }
        foreach (var (role, jobs) in JobTints.Rows)
        {
            Ui.Row(role);
            // De droite à gauche : la couleur, puis l'icône devant elle.
            foreach (var (job, id) in jobs.Reverse())
            {
                Tint(JobTints.Of(job) ?? Ui.Muted, v => (Config.JobColors ??= new Dictionary<string, Vector4>())[job] = v, job);
                Ui.Picture(Jobs.Picture(id));
            }

            Ui.EndRow();
        }

        Ui.EndCard();
    }

    private void DrawTips()
    {
        Ui.Split();
        if (TogCard("Infobulle", Config.Tooltips, v => Config.Tooltips = v, "Au survol des icônes : nom, recharge, coût, portée et description. Celle du jeu ne s'affiche plus."))
        {
            Num("Taille : actions", Config.TipActionSize, 60, 200, v => Config.TipActionSize = v, "", "%d %%");
            Num("Taille : buffs et débuffs", Config.TipAuraSize, 60, 200, v => Config.TipAuraSize = v, "", "%d %%");
            var tip = new TextLook { Font = Config.TipFont, OwnSize = false, Size = 20, DalamudFont = true, Place = false, Color = Config.TipColor, Outline = Config.TipOutline, OutlineColor = Config.TipOutlineColor, OutlineWidth = Config.TipOutlineWidth };
            if (TextRow("Texte", null, null, tip))
            {
                (Config.TipFont, Config.TipColor) = (tip.Font, tip.Color);
                (Config.TipOutline, Config.TipOutlineColor, Config.TipOutlineWidth) = (tip.Outline, tip.OutlineColor, tip.OutlineWidth);
            }

            Ui.Note("Couleurs des chiffres :");
            void Term(string text, Vector4 color) => ImGui.TextColored(color, text);
            Term("Dégâts", TooltipText.Damage);
            ImGui.SameLine();
            Term("Soins", TooltipText.Heal);
            ImGui.SameLine();
            Term("Durées", TooltipText.Time);
            ImGui.SameLine();
            Term("Combo et conditions", TooltipText.Condition);
            Ui.Note("Coin en haut à droite :");
            Term("GCD", TooltipText.Gcd);
            ImGui.SameLine();
            Term("oGCD", TooltipText.OffGcd);
        }

        Ui.EndCard();
        Ui.Join();
    }

    private void DrawMapButtons()
    {
        Ui.Split();
        Ui.Card("Boutons de la mini-carte", "Si Jolie-UI les aligne sur le cadre de la carte, leur taille et leur place se règlent chez lui : page « Mini-carte et carte ».\nIls existent aussi dans les barres d'info : là-bas, choisis un bouton pour une case, puis éteins ici celui des réglages.\nCelui des jobs s'allume et se place dans « Panneau de job » ; il prend la taille choisie ici.");
        Tog("Réglages", Config.ShowButton, v => Config.ShowButton = v, "Le bouton Jolie-Auras.");
        Num("Taille", Config.MapButtonSize, 16, 64, v => Config.MapButtonSize = v);
        Num("Décalage X", Config.MapButtonX, -300, 100, v => Config.MapButtonX = v);
        Num("Décalage Y", -Config.MapButtonY, -100, 300, v => Config.MapButtonY = -v);
        // Le bouton des jobs reste accroché à celui-ci : son côté se choisit dans « Panneau de job ».
        Ui.EndCard();
        Ui.SecondColumn();
        Ui.Card("Alléger la mini-carte", "Cache des éléments de la mini-carte du jeu, avec ou sans Frost UI. Tout revient en éteignant l'option ou le plugin.");
        Tog("Cacher W, E et S", Config.HideMapLetters, v => Config.HideMapLetters = v, "Les lettres de l'ouest, de l'est et du sud.");
        Tog("Cacher N", Config.HideMapNorth, v => Config.HideMapNorth = v, "La lettre du nord.");
        Tog("Cacher les coordonnées", Config.HideMapSpot, v => Config.HideMapSpot = v, "X et Y, sous la carte. Elles existent aussi dans les barres d'infos.");
        Seg("Météo", MapWeathers, Config.MapWeather, v => Config.MapWeather = v, "L'image du temps qu'il fait, au coin de la carte. Elle existe aussi dans les barres d'infos.");
        Ui.EndCard();
        Ui.Join();
    }

    private static readonly string[] MapWeathers = { "Comme le jeu", "Petite", "Cachée" };

    private void DrawPlacing()
    {
        Ui.Columns();
        AnchorCard();
        Ui.SecondColumn();
        Ui.Card("Icônes et barres");
        Tog("Sous les fenêtres du jeu", Config.AvoidWindows, v => Config.AvoidWindows = v, "Tous les modules s'effacent tant qu'une fenêtre ou un menu du jeu (inventaire, carte...) les recouvre.");
        Ui.EndCard();
        Ui.Card("Alignement", "Visible quand l'affichage est déverrouillé.");
        Tog("Grille", Config.ShowGrid, v => Config.ShowGrid = v);
        Tog("Aimanter à la grille", Config.SnapToGrid, v => Config.SnapToGrid = v);
        Num("Pas de la grille", Config.GridSize, 20, 200, v => Config.GridSize = v);
        Num("Aimant des groupes", Config.GroupSnap, 0, 60, v => Config.GroupSnap = v, "Distance à laquelle deux groupes se collent. 0 : aucun aimant.");
        Ui.EndCard();
        Ui.Join();
    }

    // Le bouton du panneau des jobs, et ce que son dé magique peut tirer.
    private void DrawJobRoll()
    {
        if (TogCard("Bouton sur la mini-carte", Config.ShowJobButton, v => Config.ShowJobButton = v, "Ouvre le panneau des jobs. Sa taille et sa place suivent celles du bouton des réglages : Général, Placement, Mini-carte."))
            Pick("Côté", new[] { "À gauche", "À droite", "En haut", "En bas" }, Config.JobButtonSide, v => Config.JobButtonSide = v, "Par rapport au bouton des réglages.");
        Ui.EndCard();
        if (TogCard("Job au hasard", Config.JobRoll, v => Config.JobRoll = v, "Le dé magique du panneau des jobs : un clic te met un job au hasard. Le job actuel et ceux sans équipement ne sont jamais tirés."))
        {
            Num("Niveau minimum", Config.JobRollMin, 1, 100, v => (Config.JobRollMin, Config.JobRollMax) = (v, Math.Max(v, Config.JobRollMax)));
            Num("Niveau maximum", Config.JobRollMax, 1, 100, v => (Config.JobRollMin, Config.JobRollMax) = (Math.Min(v, Config.JobRollMin), v));
            Ui.Note("Clique sur un job pour l'exclure ou le remettre :");
            var names = plugin.Data.Jobs().ToDictionary(j => j.Id, j => j.Name);
            foreach (var (role, jobs) in JobTints.Rows)
            {
                Ui.Row(role + "##hasard");
                foreach (var (job, id) in jobs.Reverse())
                {
                    if (job == "BLU") continue; // job limité : absent du panneau
                    var on = !Config.JobRollSkip.Contains(id);
                    var icon = Jobs.Picture(id);
                    if (!Ui.PictureToggle(icon, job, $"{names.GetValueOrDefault(id, job)} : {(on ? "peut être tiré" : "exclu")}", on)) continue;
                    if (on) Config.JobRollSkip.Add(id);
                    else Config.JobRollSkip.Remove(id);
                    touched = true;
                }

                Ui.EndRow();
            }
        }

        Ui.EndCard();
    }

    private const string JobPage = "Panneau de job";

    public void OpenJobRoll() => Show(JobPage, -1);

    private void DrawProfilePage()
    {
        var known = plugin.CharacterId != 0 && Config.Characters.TryGetValue(plugin.CharacterId, out _);
        var current = plugin.Profile;
        Ui.Split();
        Ui.Card("Profil", "Un profil contient des groupes et des barres. Plusieurs personnages peuvent utiliser le même ; chacun a son profil actif.");
        Ui.Row("Personnage");
        Ui.Word(known ? Config.Characters[plugin.CharacterId] : "non connecté");
        Ui.EndRow();
        Ui.Row("Profil actif");
        Ui.List(current.Name, () =>
        {
            foreach (var profile in Config.Profiles.ToList())
                if (ImGui.Selectable($"{profile.Name}##{profile.Key}", profile == current)) plugin.Assign(profile);
        });
        Ui.EndRow();
        var name = current.Name;
        if (Ui.Input("Nom", ref name, string.Empty, 40)) { current.Name = name; touched = true; }
        Ui.Row("##boutons");
        ImGui.BeginDisabled(Config.Profiles.Count <= 1);
        if (Ui.PlaceButton("Supprimer", true) && ImGui.GetIO().KeyCtrl) DeleteProfile(current);
        ImGui.EndDisabled();
        if (ImGui.IsItemHovered(ImGuiHoveredFlags.AllowWhenDisabled)) ImGui.SetTooltip(Config.Profiles.Count <= 1 ? "Il faut garder au moins un profil." : "Ctrl + clic pour supprimer ce profil");
        if (Ui.PlaceButton("Dupliquer"))
        {
            var copy = Share.Copy(current);
            copy.Name = $"{current.Name} (copie)";
            Config.Profiles.Add(copy);
            plugin.Assign(copy);
        }

        if (Ui.PlaceButton("Nouveau"))
        {
            var job = Plugin.Objects.LocalPlayer?.ClassJob.RowId ?? 0;
            var created = new Profile { Name = $"Profil {Config.Profiles.Count + 1}", Groups = new List<Group> { Group.Create(job == 0 ? "Groupe 1" : plugin.Data.JobAbbreviation(job), job) } };
            Config.Profiles.Add(created);
            plugin.Assign(created);
        }

        Ui.EndRow();
        Ui.EndCard();
        Ui.SecondColumn();
        Ui.Card("Utilisé par");
        var users = Config.Assignments.Where(a => a.Value == current.Key).Select(a => Config.Characters.TryGetValue(a.Key, out var n) ? n : a.Key.ToString()).ToList();
        if (Config.DefaultProfile == current.Key) users.Add("Tous ceux sans choix");
        foreach (var user in users) ImGui.TextUnformatted(user);
        Ui.EndCard();
        DrawShareCard(current);
        Ui.Join();
    }

    private string shareNote = string.Empty;
    private bool shareFailed;
    // Réglages reçus avec le dernier profil importé, et ceux d'avant pour pouvoir revenir.
    private Newtonsoft.Json.Linq.JObject? sharedSettings, settingsBefore;

    // Partage par copier-coller. L'import ajoute toujours un profil : il n'écrase rien.
    private void DrawShareCard(Profile current)
    {
        Ui.Card("Partager", "Le texte copié contient tes groupes, tes barres et les réglages des autres pages. Il ne contient ni tes personnages ni tes combats. Le nom du profil y figure.");
        Ui.Row("Mon profil", "Copie le profil actif : il n'y a plus qu'à coller le texte où tu veux.");
        if (Ui.PlaceButton("Exporter"))
        {
            ImGui.SetClipboardText(Share.Export(Config, current));
            (shareNote, shareFailed) = ($"« {current.Name} » est copié : colle-le dans un message.", false);
        }

        Ui.EndRow();
        Ui.Row("Profil reçu", "Copie d'abord le texte reçu en entier. Un nouveau profil est créé, les tiens restent dans la liste.");
        if (Ui.PlaceButton("Importer")) ImportProfile();
        Ui.EndRow();
        if (sharedSettings != null)
        {
            Ui.Row("Ses autres réglages", "Remplace aussi tes réglages des autres pages : incantation, GCD, nameplates, journal, textes flottants... Les barres du jeu ne changent pas.");
            if (Ui.PlaceButton("Appliquer"))
            {
                settingsBefore ??= Share.Settings(Config);
                Share.Apply(Config, sharedSettings);
                sharedSettings = null;
                touched = true;
                (shareNote, shareFailed) = ("Les autres réglages sont appliqués.", false);
            }

            Ui.EndRow();
        }

        if (settingsBefore != null)
        {
            Ui.Row("Mes réglages d'avant", "Remet tes réglages des autres pages. Possible jusqu'à la fermeture du jeu.");
            if (Ui.PlaceButton("Remettre"))
            {
                Share.Apply(Config, settingsBefore);
                settingsBefore = null;
                touched = true;
                (shareNote, shareFailed) = ("Tes réglages d'avant sont remis.", false);
            }

            Ui.EndRow();
        }

        if (shareNote.Length > 0) Ui.Note(shareNote, shareFailed ? new Vector4(1f, 0.6f, 0.3f, 1) : null);
        Ui.EndCard();
    }

    private void ImportProfile()
    {
        if (Share.Read(ImGui.GetClipboardText()) is not { } read)
        {
            (shareNote, shareFailed) = ("Le texte copié n'est pas un profil Jolie-Auras complet.", true);
            return;
        }

        var profile = read.Profile;
        var name = profile.Name.Trim();
        if (name.Length == 0) name = "Profil importé";
        if (name.Length > 30) name = name[..30];
        var unique = name;
        for (var i = 2; Config.Profiles.Any(p => p.Name == unique); i++) unique = $"{name} ({i})";
        profile.Name = unique;
        Config.Profiles.Add(profile);
        plugin.Assign(profile);
        sharedSettings = read.Settings;
        (shareNote, shareFailed) = ($"« {unique} » est importé et actif. Tes profils sont toujours dans la liste.", false);
    }

    private void DeleteProfile(Profile current)
    {
        Config.Profiles.Remove(current);
        foreach (var id in Config.Assignments.Where(a => a.Value == current.Key).Select(a => a.Key).ToList()) Config.Assignments.Remove(id);
        if (Config.DefaultProfile == current.Key) Config.DefaultProfile = Config.Profiles[0].Key;
        touched = true;
    }
}
