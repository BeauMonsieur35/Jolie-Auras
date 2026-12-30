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
        LinkCard("rappels");
        Ui.Join();
    }

    private void DrawMapPage()
    {
        Ui.Split();
        Ui.Card("Boutons de la mini-carte");
        Tog("Réglages", Config.ShowButton, v => Config.ShowButton = v, "Le bouton Jolie-Auras.");
        Tog("Jobs", Config.ShowJobButton, v => Config.ShowJobButton = v, "Ouvre le panneau des jobs.");
        Num("Taille", Config.MapButtonSize, 16, 64, v => Config.MapButtonSize = v);
        Num("Décalage X", Config.MapButtonX, -300, 100, v => Config.MapButtonX = v);
        Num("Décalage Y", -Config.MapButtonY, -100, 300, v => Config.MapButtonY = -v);
        // Le bouton des jobs reste accroché à celui de JolieAuras : seul son côté se choisit.
        Pick("Côté des jobs", new[] { "À gauche", "À droite", "En haut", "En bas" }, Config.JobButtonSide, v => Config.JobButtonSide = v, "Son côté par rapport au bouton des réglages.");
        Ui.EndCard();

        if (TogCard("Téléportation des quêtes", Config.QuestTeleport, v => Config.QuestTeleport = v, "Bouton à côté des quêtes suivies."))
        {
            Num("Taille", Config.QuestTeleportSize, 12, 48, v => Config.QuestTeleportSize = v);
            Num("Décalage X", Config.QuestTeleportX, -300, 300, v => Config.QuestTeleportX = v);
            Num("Décalage Y", -Config.QuestTeleportY, -100, 100, v => Config.QuestTeleportY = -v);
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
        Num("Décalage Y", -Config.CursorRingDy, -40, 40, v => Config.CursorRingDy = -v);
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
        Ui.Card("Quêtes");
        Pick("Quête suivante de l'épopée", ShortBarModes, (int)Config.StoryMode, v => Config.StoryMode = (BarMode)v);
        Ui.EndCard();
        Ui.Card("Immersion", "Modules visibles sur une monture. Éteint : caché tant que tu es dessus.");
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
        Ui.Join();
    }

    private const string ManyTextures = "Plusieurs";

    // Textures des barres de tous les modules (les jauges de job, propres à chaque profil, n'en font pas partie).
    private IEnumerable<string> ModuleTextures()
    {
        var c = Config;
        var shields = new List<ShieldLook> { c.Nameplates.Shield, c.EnemyList.Shield };
        foreach (var frame in ModuleFrames()) { yield return frame.Texture; shields.Add(frame.Shield); }
        if (c.AllFrames != null) shields.Add(c.AllFrames.Shield);
        foreach (var shield in shields) yield return shield.Texture;
        for (var i = 0; i < 4; i++) yield return c.Auras.Block(i).Texture;
        foreach (var name in new[] { c.ExpBar.Texture, c.EnemyList.Texture, c.People.Texture, c.CastBar.Texture, c.TargetCast.Texture, c.GcdBar.Texture, c.BossBars.Texture, c.MeterTexture, c.Nameplates.Texture, c.Nameplates.CastTexture ?? c.Nameplates.Texture })
            yield return name;
    }

    private void SetModuleTextures(string name)
    {
        var c = Config;
        foreach (var frame in ModuleFrames()) frame.Texture = frame.Shield.Texture = name;
        if (c.AllFrames != null) c.AllFrames.Shield.Texture = name;
        for (var i = 0; i < 4; i++) c.Auras.Block(i).Texture = name;
        c.ExpBar.Texture = c.EnemyList.Texture = c.EnemyList.Shield.Texture = c.People.Texture = c.CastBar.Texture = c.TargetCast.Texture = c.GcdBar.Texture = c.BossBars.Texture = c.MeterTexture = name;
        c.Nameplates.Texture = c.Nameplates.CastTexture = c.Nameplates.Shield.Texture = name;
    }

    private UnitFrameConfig[] ModuleFrames() =>
        new UnitFrameConfig[] { Config.PlayerFrame, Config.TargetFrame, Config.TargetTargetFrame, Config.FocusFrame, Config.PartyFrames, Config.AllianceOne, Config.AllianceTwo };

    // Aperçu : une barre remplie aux trois quarts, de la couleur du liseré.
    private void TextureSample(string name)
    {
        var at = ImGui.GetCursorScreenPos();
        var size = new Vector2(Ui.Right - at.X, ImGui.GetFontSize() * 1.4f);
        var draw = ImGui.GetWindowDrawList();
        var end = at + size with { X = size.X * 0.75f };
        draw.AddRectFilled(at, at + size, ImGui.GetColorU32(new Vector4(0, 0, 0, 0.6f)));
        if (name.Length > 0 && BarsOverlay.BarTexture(name) is { } texture) draw.AddImage(texture.Handle, at, end, Vector2.Zero, new Vector2(0.75f, 1), ImGui.GetColorU32(Config.StripColor));
        else draw.AddRectFilled(at, end, ImGui.GetColorU32(Config.StripColor));
        ImGui.Dummy(size);
    }

    private void DrawGeneralPage()
    {
        Ui.Split();
        Ui.Card("Police des textes", "Change d'un coup tous les textes qui utilisent Expressway. Ceux que tu as réglés sur une autre police ne bougent pas.");
        Ui.Row("Police générale");
        Ui.List(MainLabel, () =>
        {
            foreach (var (name, label) in Fonts.Choices)
                if (ImGui.Selectable(label, name == Fonts.Main)) { Config.MainFont = name; touched = true; }
        });
        Ui.EndRow();
        Sample(new TextLook { Font = Fonts.Expressway, Size = 24, Color = Vector4.One, Outline = true, OutlineColor = new Vector4(0, 0, 0, 1) }, ImGui.GetCursorScreenPos().X);
        if (Fonts.Main == Fonts.Expressway) ExpresswayFile();
        Ui.EndCard();
        Ui.Card("Texture des barres", "Change d'un coup les barres de tous les modules. Chacune se règle encore à part ensuite. Les jauges de job gardent la leur.");
        var used = ModuleTextures().Distinct().ToList();
        Texture(used.Count == 1 ? used[0] : ManyTextures, SetModuleTextures, "Toutes les barres");
        if (used.Count == 1) TextureSample(used[0]);
        Ui.EndCard();
        Ui.Card("Icônes et barres");
        Tog("Sous les fenêtres du jeu", Config.AvoidWindows, v => Config.AvoidWindows = v, "Tous les modules s'effacent tant qu'une fenêtre ou un menu du jeu (inventaire, carte...) les recouvre.");
        Ui.EndCard();
        Ui.Card("Alignement", "Visible quand l'affichage est déverrouillé.");
        Tog("Grille", Config.ShowGrid, v => Config.ShowGrid = v);
        Tog("Aimanter à la grille", Config.SnapToGrid, v => Config.SnapToGrid = v);
        Num("Pas de la grille", Config.GridSize, 20, 200, v => Config.GridSize = v);
        Num("Aimant des groupes", Config.GroupSnap, 0, 60, v => Config.GroupSnap = v, "Distance à laquelle deux groupes se collent. 0 : aucun aimant.");
        Ui.EndCard();
        if (Ui.CardButton("Couleurs des fenêtres", "Par défaut", "Réglages, infobulle, panneau des jobs, journal et ALÉA.")) { (Config.WindowColor, Config.StripColor) = (Ui.BackDefault, Ui.StripDefault); touched = true; }
        Ui.Row("Fond");
        var back = Config.WindowColor;
        if (Ui.Swatch(ref back, "fond")) { Config.WindowColor = back; touched = true; }
        Ui.EndRow();
        Ui.Row("Liseré", "Le trait de couleur tout en haut, les titres et les interrupteurs allumés.");
        var strip = Config.StripColor;
        if (Ui.Swatch(ref strip, "lisere")) { Config.StripColor = strip; touched = true; }
        Ui.EndRow();
        Ui.EndCard();
        Ui.Card("Panneau des jobs");
        Edge("Contour du texte", Config.JobOutline, v => Config.JobOutline = v, Config.JobOutlineWidth, 4, v => Config.JobOutlineWidth = v, Config.JobOutlineColor, v => Config.JobOutlineColor = v);
        Ui.EndCard();
        Ui.SecondColumn();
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

        if (Ui.CardButton("Couleurs des jobs", "Par défaut", "Dans les cadres, le journal de combat et le journal détaillé.")) { Config.JobColors = null; touched = true; }
        foreach (var (role, jobs) in JobTints.Rows)
        {
            Ui.Row(role);
            // De droite à gauche : la couleur, puis l'icône devant elle.
            foreach (var (job, id) in jobs.Reverse())
            {
                Tint(JobTints.Of(job) ?? Ui.Muted, v => (Config.JobColors ??= new Dictionary<string, Vector4>())[job] = v, job);
                Ui.Picture(Plugin.Textures.GetFromGameIcon(new Dalamud.Interface.Textures.GameIconLookup(62100 + id)).GetWrapOrEmpty().Handle);
            }

            Ui.EndRow();
        }

        Ui.EndCard();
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
