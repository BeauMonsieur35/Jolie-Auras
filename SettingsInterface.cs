using System.Numerics;
using Dalamud.Bindings.ImGui;

namespace JolieAuras;

// Pages de l'interface : rappels, carte et quêtes, curseur, barres du jeu, général, profils.
public sealed partial class SettingsWindow
{
    private void DrawReminderPage()
    {
        Ui.Split();
        Ui.Card("Au milieu de l'écran");
        Tog("Posture de tank", Config.RoleReminder, v => Config.RoleReminder = v);
        Tog("Nourriture", Config.FoodReminder, v => Config.FoodReminder = v);
        Tog("Familier absent", Config.PetReminder, v => Config.PetReminder = v, "Invocateur et Érudit.");
        Tog("Kardia", Config.KardiaReminder, v => Config.KardiaReminder = v, "Sage.");
        Num("Taille", (int)Config.RoleReminderSize, 30, 200, v => Config.RoleReminderSize = v);
        Ui.EndCard();
        Ui.Join();
    }

    private void DrawMapPage()
    {
        Ui.Split();
        Ui.Card("Boutons de la mini-carte");
        Tog("Réglages", Config.ShowButton, v => Config.ShowButton = v, "Le bouton JolieAuras.");
        Tog("Jobs", Config.ShowJobButton, v => Config.ShowJobButton = v, "Ouvre le panneau des jobs.");
        Num("Taille", Config.MapButtonSize, 16, 64, v => Config.MapButtonSize = v);
        Num("Décalage X", Config.MapButtonX, -300, 100, v => Config.MapButtonX = v);
        Num("Décalage Y", Config.MapButtonY, -300, 100, v => Config.MapButtonY = v);
        // Le bouton des jobs reste accroché à celui de JolieAuras : seul son côté se choisit.
        Pick("Côté des jobs", new[] { "À gauche", "À droite", "En haut", "En bas" }, Config.JobButtonSide, v => Config.JobButtonSide = v, "Son côté par rapport au bouton des réglages.");
        Ui.EndCard();

        if (TogCard("Téléportation des quêtes", Config.QuestTeleport, v => Config.QuestTeleport = v, "Bouton à côté des quêtes suivies."))
        {
            Num("Taille", Config.QuestTeleportSize, 12, 48, v => Config.QuestTeleportSize = v);
            Num("Décalage X", Config.QuestTeleportX, -300, 300, v => Config.QuestTeleportX = v);
            Num("Décalage Y", Config.QuestTeleportY, -100, 100, v => Config.QuestTeleportY = v);
            Seg("Côté", LeftRight, Config.QuestTeleportRight ? 1 : 0, v => Config.QuestTeleportRight = v == 1, "Côté du titre de la quête.");
        }

        Ui.EndCard();
        Ui.SecondColumn();
        if (TogCard("ALÉA de la zone", Config.FateList, v => Config.FateList = v, "Liste avec le temps, l'avancement et le bonus."))
        {
            var t = Config.FateText;
            var look = new TextLook { Font = t.Font, Size = t.Points, Min = 10, Max = 40, Place = false, Color = t.Color, Outline = t.Outline, OutlineColor = t.OutlineColor, OutlineWidth = t.OutlineWidth };
            if (TextRow("Texte", null, null, look)) (t.Font, t.Points, t.Color, t.Outline, t.OutlineColor, t.OutlineWidth) = (look.Font, look.Size, look.Color, look.Outline, look.OutlineColor, look.OutlineWidth);
            Tog("Fond et bordure", !Config.FateBare, v => Config.FateBare = !v);
            TogTint("Bonus d'expérience", Config.FateBonusTint, v => Config.FateBonusTint = v, Config.FateBonusColor, v => Config.FateBonusColor = v, "Colore les ALÉA qui donnent un bonus.");
        }

        Ui.EndCard();
        Ui.Join();
    }

    private void DrawCursorPage()
    {
        Ui.Split();
        Ui.Card("Rond", "Suit ta souris. Sa couleur donne ta position par rapport à la cible.");
        Num("Taille", Config.CursorRingSize, 16, 96, v => Config.CursorRingSize = v);
        Num("Décalage X", Config.CursorRingDx, -40, 40, v => Config.CursorRingDx = v);
        Num("Décalage Y", Config.CursorRingDy, -40, 40, v => Config.CursorRingDy = v);
        Tog("Balayage du GCD", Config.CursorRingGcd, v => Config.CursorRingGcd = v);
        Ui.EndCard();
        Ui.SecondColumn();
        Ui.Card("Couleurs", "Selon ta position par rapport à la cible.");
        One("Dos", Config.RingBackColor, v => Config.RingBackColor = v);
        One("Flanc", Config.RingFlankColor, v => Config.RingFlankColor = v);
        One("Face", Config.RingFrontColor, v => Config.RingFrontColor = v);
        One("Sans cible", Config.RingNoneColor, v => Config.RingNoneColor = v);
        Ui.EndCard();
        Ui.Join();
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
        Ui.Join();
    }

    private void DrawGeneralPage()
    {
        Ui.Split();
        Ui.Card("Icônes et barres");
        Tog("Sous les fenêtres du jeu", Config.AvoidWindows, v => Config.AvoidWindows = v, "Les groupes et les barres s'effacent tant qu'une fenêtre du jeu (inventaire, carte...) les recouvre.");
        Tog("Cacher sur une monture", Config.Immersion, v => Config.Immersion = v, "Cache toutes les icônes et barres, y compris celles accrochées à DelvUI. Elles restent visibles une fois déverrouillé.");
        Ui.EndCard();
        Ui.Card("Alignement", "Visible quand l'affichage est déverrouillé.");
        Tog("Grille", Config.ShowGrid, v => Config.ShowGrid = v);
        Tog("Aimanter à la grille", Config.SnapToGrid, v => Config.SnapToGrid = v);
        Num("Pas de la grille", Config.GridSize, 20, 200, v => Config.GridSize = v);
        Num("Aimant des groupes", Config.GroupSnap, 0, 60, v => Config.GroupSnap = v, "Distance à laquelle deux groupes se collent. 0 : aucun aimant.");
        Ui.EndCard();
        Ui.SecondColumn();
        if (TogCard("Infobulle", Config.Tooltips, v => Config.Tooltips = v, "Au survol des icônes : nom, recharge, coût et description. Celle du jeu ne s'affiche plus."))
        {
            Ui.Note("Couleurs des termes :");
            void Term(string text, Vector4 color) => ImGui.TextColored(color, text);
            Term("Dégâts, puissance", TooltipText.Damage);
            ImGui.SameLine();
            Term("Soins, PV", TooltipText.Heal);
            ImGui.SameLine();
            Term("Mana, PM", TooltipText.Mana);
            Term("Durées, recharge", TooltipText.Time);
            ImGui.SameLine();
            Term("Effets, bonus", TooltipText.Effect);
            Term("Conditions, combo", TooltipText.Condition);
            ImGui.SameLine();
            Term("Nombres", TooltipText.Number);
        }

        Ui.EndCard();
        Ui.Card("Réglages");
        Tog("Ancien design", Config.OldSettings, v => Config.OldSettings = v, "Revient à l'ancienne présentation de cette fenêtre. Un bouton en haut permet de retrouver celle-ci.");
        Ui.EndCard();
        Ui.Join();
    }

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
            var copy = new Profile { Name = $"{current.Name} (copie)", Groups = Group.CopyAll(current.Groups), Bars = TrackerBar.CopyAll(current.Bars) };
            Config.Profiles.Add(copy);
            plugin.Assign(copy);
        }

        if (Ui.PlaceButton("Nouveau"))
        {
            var job = Plugin.Objects.LocalPlayer?.ClassJob.RowId ?? 0;
            var created = new Profile { Name = $"Profil {Config.Profiles.Count + 1}", Groups = new List<Group> { new() { Name = job == 0 ? "Groupe 1" : plugin.Data.JobAbbreviation(job), JobId = job } } };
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
        Ui.Join();
    }

    private void DeleteProfile(Profile current)
    {
        Config.Profiles.Remove(current);
        foreach (var id in Config.Assignments.Where(a => a.Value == current.Key).Select(a => a.Key).ToList()) Config.Assignments.Remove(id);
        if (Config.DefaultProfile == current.Key) Config.DefaultProfile = Config.Profiles[0].Key;
        touched = true;
    }
}
