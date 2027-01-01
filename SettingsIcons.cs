using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Textures;
using Dalamud.Game.ClientState.Objects.Types;

namespace JolieAuras;

// Page « Icônes » : le groupe, l'icône choisie, ses conditions, et ce qui vaut pour toutes les icônes.
public sealed partial class SettingsWindow
{
    private static readonly string[] KeyModes = { "Réglage du groupe", "Toujours", "Jamais" };
    private static readonly string[] CostModes = { "Réglage général", "Toujours", "Jamais" };
    private static readonly string[] ShortCooldown = { "Toujours", "Si prêt", "Si en recharge", "Si utilisable", "Si en surbrillance" };
    private static readonly string[] ShortStatus = { "Toujours", "Si actif", "Si absent", "Si en surbrillance" };
    private static readonly string[] TextPlaces = { "En haut à gauche", "En haut au centre", "En haut à droite", "Au milieu à gauche", "Au centre", "Au milieu à droite", "En bas à gauche", "En bas au centre", "En bas à droite" };

    private void DrawIconPage(int tab)
    {
        if (tab == 2) { DrawAllIcons(); return; }

        var group = ChosenGroup(SceneJob());
        if (group == null)
        {
            Ui.Note("Aucun groupe pour ce job.");
            return;
        }

        ImGui.PushID(group.Key.ToString());
        // Le groupe ou une seule de ses icônes, jamais les deux. La recherche, elle, relève tout.
        var entry = ChosenEntry(group) ?? (Ui.Collecting ? group.Entries.FirstOrDefault() : null);
        if (tab == 0 && (entry == null || Ui.Collecting))
        {
            Ui.Plain("icones");
            DrawMiniBar(group, true);
            Ui.EndCard();
            Ui.Columns();
            DrawGroupCards(group);
            Ui.Join();
        }

        if (entry != null)
        {
            IconRules.Migrate(entry);
            ImGui.PushID(entry.Key.ToString());
            if (tab == 1) DrawIconConditions(group, entry);
            else
            {
                if (Ui.Collecting) Ui.PageTab = IconPlace;
                Ui.Split();
                DrawIconCards(group, entry);
                Ui.Join();
            }

            ImGui.PopID();
        }

        ImGui.PopID();
    }

    // Les mêmes pour un groupe et pour une jauge.
    private static bool OnButton(bool on) => Ui.PlaceButton((on ? "Désactiver" : "Activer") + "##marche");

    // Rouge, et toujours avec Maj.
    private static bool DeleteButton()
    {
        var pressed = Ui.PlaceButton("Supprimer", true) && ImGui.GetIO().KeyShift;
        if (ImGui.IsItemHovered()) ImGui.SetTooltip("Maj + clic pour supprimer");
        return pressed;
    }

    private void CopyGroup(Group group)
    {
        var copy = Group.CopyAll(new[] { group }).First();
        copy.Name = $"{group.Name} (copie)";
        copy.Parent = null;
        (copy.Position, copy.AutoPlace) = (group.Position + new Vector2(30, 30), false);
        plugin.Groups.Add(copy);
        (selectedGroup, selectedEntry) = (copy.Key, null);
    }

    private void GiveGroup(Group group, uint job)
    {
        if (group.JobId == job) return;
        // Nom donné par le plugin (« PIC », « PIC 2 », « Groupe 3 ») : il suit le job. Un nom choisi ne change pas.
        var start = group.JobId == 0 ? "Groupe" : plugin.Data.JobAbbreviation(group.JobId);
        var auto = group.Name == start || (group.Name.StartsWith(start + " ") && int.TryParse(group.Name[(start.Length + 1)..], out _));
        plugin.Display.GiveTo(group, job);
        if (auto) group.Name = NewGroupName(job);
        // La page suit le groupe.
        if (job != 0) editJob = (int)job;
        selectedGroup = group.Key;
    }

    private void DeleteGroup(Group group)
    {
        plugin.Groups.Remove(group);
        foreach (var child in plugin.Groups.Where(g => g.Parent == group.Key))
        {
            child.Parent = null;
            child.Position = group.Position;
        }
    }

    private void DrawGroupCards(Group group)
    {
        Ui.Card("Apparence");
        var name = group.Name;
        if (Ui.Input("Nom", ref name, "Nom du groupe", 40)) { group.Name = name; touched = true; }
        Ui.Row("Job", "Les jobs où ce groupe s'affiche.");
        Ui.List(plugin.Data.JobName(group.JobId), () => JobList(group.JobId, true, 0, id => later = () => GiveGroup(group, id)), 0, "jobgroupe");
        Ui.EndRow();
        Num("Taille", (int)MathF.Round(group.IconSize), 20, 160, v => group.IconSize = v);
        AlphaRow(group.Alpha, v => group.Alpha = v);
        Num("Écart", (int)MathF.Round(group.Spacing), 0, 20, v => group.Spacing = v);
        Num(group.Vertical ? "Par colonne" : "Par ligne", group.MaxPerLine, 0, 20, v => group.MaxPerLine = v, "0 : illimité.");
        Seg("Sens", new[] { "Ligne", "Colonne" }, group.Vertical ? 1 : 0, v => group.Vertical = v == 1);
        AlignRow(group);
        Tog("Resserrer", group.Collapse, v => group.Collapse = v, "Les autres icônes prennent la place de celle qui est masquée.");
        if (group.JobId != 0 && plugin.Groups.FirstOrDefault(g => g.JobId == group.JobId && g.Enabled) != group)
        {
            Ui.Row("Ordre", "L'ordre des groupes de ce job dans la liste.");
            if (Ui.PlaceButton("Mettre en premier"))
                later = () =>
                {
                    plugin.Groups.Remove(group);
                    plugin.Groups.Insert(Math.Max(0, plugin.Groups.FindIndex(g => g.JobId == group.JobId)), group);
                };
            Ui.EndRow();
        }

        Ui.EndCard();

        DrawAnchorCards(group);
        Ui.SecondColumn();
        Ui.Card("Quand l'afficher");
        VisibleRow(group.CombatOnly, group.CalmOnly, (a, b) => (group.CombatOnly, group.CalmOnly) = (a, b));
        Ui.EndCard();
        Ui.Card("Textes", "Raccourcis clavier : pour ce groupe. Temps, charges et coût en mana : les mêmes pour toutes les icônes.");
        KeysRow(group);
        IconTexts();
        Ui.EndCard();

        var limits = group.RowLimits.Any(l => l > 0) ? string.Join(", ", group.RowLimits.Select(l => l == 0 ? "auto" : l.ToString())) : "Automatique";
        if (Ui.Fold("Limite par rangée", limits, "0 : la limite du groupe."))
        {
            for (var r = 0; r < 6; r++)
            {
                var at = r;
                Num((group.Vertical ? "Colonne " : "Rangée ") + (r + 1), r < group.RowLimits.Count ? group.RowLimits[r] : 0, 0, 20, v =>
                {
                    while (group.RowLimits.Count <= at) group.RowLimits.Add(0);
                    group.RowLimits[at] = v;
                    while (group.RowLimits.Count > 0 && group.RowLimits[^1] == 0) group.RowLimits.RemoveAt(group.RowLimits.Count - 1);
                });
            }

            Ui.EndCard();
        }
    }

    // Ce que le groupe suit.
    private void DrawAnchorCards(Group group)
    {
        if (group.Parent == null && group.DelvAnchor == 0) PositionCard(Overlay.IdOf(group));
        var anchors = DelvAnchors.Elements.Select(e => e.Label).ToArray();
        var anchor = Math.Clamp(group.DelvAnchor, 0, anchors.Length - 1);
        if (!Ui.Fold("Ancrage DelvUI", anchor == 0 ? "Aucun" : anchors[anchor])) return;
        Pick("Élément", anchors, anchor, v => group.DelvAnchor = v);
        if (group.DelvAnchor != 0 || Ui.Collecting)
        {
            if (group.DelvAnchor != 0 && DelvAnchors.Find(group.DelvAnchor, ImGui.GetMainViewport().Size) == null)
                Ui.Note("Élément DelvUI introuvable : le groupe reste à sa place habituelle.", new Vector4(1f, 0.6f, 0.3f, 1));
            Num("Décalage X", (int)group.DelvOffset.X, -400, 400, v => group.DelvOffset = group.DelvOffset with { X = v });
            Num("Décalage Y", -(int)group.DelvOffset.Y, -400, 400, v => group.DelvOffset = group.DelvOffset with { Y = -v });
            Pick("Côté", new[] { "Au-dessus", "En dessous", "À gauche", "À droite" }, (int)group.DelvSide, v => group.DelvSide = (Side)v);
        }

        Ui.EndCard();
    }

    private void AlignRow(Group group)
    {
        var values = new[] { Align.Start, Align.Center, Align.End };
        Seg("Alignement", group.Vertical ? new[] { "Haut", "Centre", "Bas" } : new[] { "Gauche", "Centre", "Droite" }, Math.Max(0, Array.IndexOf(values, group.Align)), v => group.Align = values[v]);
    }

    private void DrawIconCards(Group group, Entry e)
    {
        var action = e.Kind == Kind.Cooldown && !e.IsItem;
        Ui.Card("Affichage", "Réglages par défaut : l'onglet « Conditions » passe avant eux.");
        Pick("Quand", e.Kind == Kind.Cooldown ? ShortCooldown : ShortStatus, e.Kind != Kind.Cooldown && e.Visibility == Visibility.WhenGlowing ? 3 : (int)e.Visibility,
            v => e.Visibility = e.Kind != Kind.Cooldown && v == 3 ? Visibility.WhenGlowing : (Visibility)v, // un effet n'a pas « Si utilisable »
            "Toujours : grisée quand elle n'est pas disponible.\nSi utilisable : prête et lançable.\nSi en surbrillance : seulement quand elle brille, à cause du jeu (combo, proc) ou d'une condition à toi.");
        if (e.Kind != Kind.Cooldown)
            TogTint("Surbrillance si actif", e.GlowActive, v => e.GlowActive = v, e.GlowActiveColor, v => e.GlowActiveColor = v, "L'icône s'allume tant que l'effet est présent. Blanc : la couleur du jeu.");
        if (e.Kind != Kind.Cooldown && (e.GlowActive || e.Rules.Any(r => r.Then.Any(a => a.Type == ActType.Glow))))
            Num("Vitesse", e.HighlightSpeed, 2, 40, v => e.HighlightSpeed = v, "Vitesse des pointillés de la surbrillance.");
        if (e.Kind == Kind.Buff)
            Tog("Cacher dans « Mes buffs »", e.HideInBuffs, v => e.HideInBuffs = v, "Le buff n'est pas montré une deuxième fois dans le bloc « Mes buffs » ni dans le cadre Joueur. Il y revient si tu supprimes l'icône.");
        if (action)
        {
            Tog("Masquer si verrouillé", e.HideLocked, v => e.HideLocked = v, "Masque l'icône quand ton niveau, la synchronisation ou une quête non faite ne te permet pas d'utiliser l'action. Passe avant les conditions.");
            Pick("Coût en mana", CostModes, e.CostMode, v => e.CostMode = v);
        }

        if (e.Kind == Kind.Cooldown)
            Pick("Raccourci clavier", KeyModes, Math.Clamp(e.KeyMode, 0, 2), v => e.KeyMode = v, "Pour cette icône seulement. Le style du texte se règle avec son groupe.");
        Ui.Row("Transparente", "Quand elle est indisponible.");
        var fade = e.Fade;
        if (Ui.Switch(ref fade)) { e.Fade = fade; touched = true; }
        var alpha = (int)MathF.Round(e.FadeAlpha * 100);
        if (Ui.Box(ref alpha, 10, 90, "%d %%")) { e.FadeAlpha = alpha / 100f; touched = true; }
        Ui.EndRow();
        Ui.Row("Image");
        if (e.CustomIcon != 0 && Ui.PlaceButton("D'origine")) { e.CustomIcon = 0; touched = true; }
        if (Ui.PlaceButton("Changer")) { OpenGroupIconPicker(group); customIconEntry = e.Key; }
        Ui.Picture(Plugin.Textures.GetFromGameIcon(new GameIconLookup(e.CustomIcon != 0 ? e.CustomIcon : plugin.Data.IconOf(e, group.JobId))).GetWrapOrEmpty());
        Ui.EndRow();
        Ui.EndCard();

        if (action)
        {
            Ui.Card("Combo");
            var area = plugin.Data.HasArea(e);
            Tog(area ? "Variante de zone" : "Suivre le combo", e.FollowCombo, v => e.FollowCombo = v, area ? "Après un coup de zone. Danseur : quand le dernier combo joué était celui de zone." : string.Empty);
            if (e.FollowCombo && !area)
            {
                Ui.Row("Deuxième combo");
                if (e.SecondCombo != 0 && Ui.PlaceButton("x")) { e.SecondCombo = 0; touched = true; }
                if (Ui.PlaceButton((e.SecondCombo == 0 ? "Choisir" : plugin.Data.EntryName(new Entry { Kind = Kind.Cooldown, Id = e.SecondCombo })) + "##combo2")) OpenPicker(group, e, combo: true);
                Ui.EndRow();
            }

            Tog("Assombrir hors combo", e.ComboDim, v => e.ComboDim = v, "Pour la 2e ou 3e action d'un combo : sombre tant que l'action d'avant n'a pas été lancée. Désactive aussi « Suivre le combo » pour garder cette action sur l'icône.");
            Ui.EndCard();
        }

        if (e.Kind == Kind.Cooldown)
        {
            Ui.Card("Comportement");
            Tog("Simuler une recharge", e.TrackSweep, v => e.TrackSweep = v, "Tant que l'effet suivi est actif (« Durée d'un effet »), l'icône se comporte comme une recharge, sans balayage du GCD.");
            if (action)
            {
                if (GameData.CanPaint(e))
                    Tog("Peinture intelligente", e.AutoPaint, v => e.AutoPaint = v, "Tableau vide : l'icône montre l'action qui peint, et brille hors combat, quand c'est instantané.\nLe temps de recharge de l'Imagi reste affiché dessus, sauf pendant le combo du marteau, qui brille entre ses coups.\nTableau peint : elle passe à l'action qui s'en sert, puis à la suite (combo du marteau, Prisme d'étoiles).");
                if (GameData.CanDance(e))
                    Tog("Smart Dancing", e.SmartDance, v => e.SmartDance = v, "Pendant la danse, l'icône montre le pas à faire, puis le final.\nLes autres icônes ne se transforment plus en pas.");
                if (GameData.OtherFang(e) != 0)
                    Tog("Serpent par terre !", e.SnakeDown, v => e.SnakeDown = v, "Crochets vicieux et Crochets frénétiques sur la même icône : elle montre celui qui brille.\nQuand aucun ne brille, elle montre l'action choisie.");
                Tog("Changement du jeu", !e.NoAuto, v => e.NoAuto = !v, "Remplacement automatique du jeu. Désactive-le pour qu'une action comme Suppuration ne devienne pas Aspiration d'énergie.");
                if (plugin.Data.IsCard(e.Id))
                    Tog("Stylish Draw", e.StylishDraw, v => e.StylishDraw = v, "Carte de l'Astromancien dans un cadre, qui se retourne en apparaissant et en partant. Pour ne la voir qu'une fois tirée, mets l'affichage sur « Si utilisable ».");
            }

            Ui.EndCard();
        }

        if (e.Kind != Kind.Cooldown) DrawEffectTexts(group, e);
        // L'icône d'un effet a déjà son temps et ses charges. Un texte écrit avant reste réglable, pour pouvoir le retirer.
        if ((e.Kind == Kind.Cooldown || e.CustomText.Length > 0) && Ui.Fold("Texte sur l'icône", e.CustomText.Length == 0 ? "Aucun" : e.CustomText))
        {
            var text = e.CustomText;
            if (Ui.Input("Texte", ref text, "Aucun", 40)) { e.CustomText = text; touched = true; }
            Pick("Place", TextPlaces, e.CustomTextPlace, v => e.CustomTextPlace = v);
            var look = new TextLook
            {
                Font = e.CustomTextFont, Size = e.CustomTextSize, Min = 40, Max = 300, Percent = true, Color = e.CustomTextColor, Outline = e.CustomTextOutline,
                OutlineColor = e.CustomTextOutlineColor, OutlineWidth = e.CustomTextOutlineWidth, X = e.CustomTextX, Y = e.CustomTextY,
                Normal = () => new TextLook { Font = "Axis", Size = 100, Color = Ui.Ink, Outline = true, OutlineColor = new(0, 0, 0, 1) },
            };
            if (TextFields(look))
            {
                (e.CustomTextFont, e.CustomTextSize, e.CustomTextColor, e.CustomTextX, e.CustomTextY) = (look.Font, look.Size, look.Color, look.X, look.Y);
                (e.CustomTextOutline, e.CustomTextOutlineColor, e.CustomTextOutlineWidth) = (look.Outline, look.OutlineColor, look.OutlineWidth);
            }

            Ui.EndCard();
        }

        if (e.Kind == Kind.Cooldown && Ui.Fold("Surbrillance", e.HighlightProcs ? "Combos et procs" : "Conditions seulement", "Surbrillance du jeu. Pour une surbrillance à toi, utilise l'onglet « Conditions »."))
        {
            Tog("Combos et procs", e.HighlightProcs, v => e.HighlightProcs = v);
            Num("Vitesse", e.HighlightSpeed, 2, 40, v => e.HighlightSpeed = v, "Vitesse des pointillés.");
            Ui.EndCard();
        }

        // L'icône d'un effet montre déjà sa durée. Un suivi ajouté avant reste réglable, pour pouvoir le retirer.
        if (e.Kind == Kind.Cooldown || IconRules.Tracks(e).Any()) DrawTracks(group, e);

        if (action && Ui.Fold("Remplacement", e.Alternate == 0 ? "Aucun" : plugin.Data.EntryName(new Entry { Kind = Kind.Cooldown, Id = e.Alternate }), "Autre action, affichée à la place dès qu'elle est utilisable."))
        {
            Ui.Row("Action");
            if (e.Alternate != 0 && Ui.PlaceButton("x")) { e.Alternate = 0; touched = true; }
            if (Ui.PlaceButton((e.Alternate == 0 ? "Choisir" : plugin.Data.EntryName(new Entry { Kind = Kind.Cooldown, Id = e.Alternate })) + "##alt")) OpenPicker(group, e);
            Ui.EndRow();
            Ui.EndCard();
        }

        if (plugin.IsPotion(group)) return;
        Ui.Join();
        Ui.Row("##fin");
        if (Ui.PlaceButton("Retirer l'icône", true))
        {
            // Appliqué après le dessin : la liste d'icônes est en cours de parcours.
            later = () => group.Entries.Remove(e);
            selectedEntry = null;
        }

        if (Ui.PlaceButton("Appliquer à tout le groupe")) ApplyToGroup(group, e);
        if (ImGui.IsItemHovered()) ImGui.SetTooltip("Copie les réglages de base et les conditions, jamais l'action ni l'image.");
        Ui.EndRow();
    }

    // Durée d'un effet sur l'icône : effets suivis par ordre de priorité.
    private void DrawTracks(Group group, Entry e)
    {
        string NameOf(uint id, bool target) => plugin.Data.EntryName(new Entry { Kind = Kind.Buff, Id = id }) + (target ? " (cible)" : " (moi)");
        var tracks = new List<TrackedEffect>();
        if (e.TrackBuff != 0) tracks.Add(new TrackedEffect { Id = e.TrackBuff, OnTarget = e.TrackBuffOnTarget });
        tracks.AddRange(e.ExtraTracks);
        var summary = tracks.Count == 0 ? "Aucun" : NameOf(tracks[0].Id, tracks[0].OnTarget) + (tracks.Count > 1 ? $" +{tracks.Count - 1}" : string.Empty);
        if (!Ui.Fold("Durée d'un effet", summary, "Tant que l'effet est actif, son temps remplace la recharge. Avec plusieurs effets, le premier présent donne son temps.")) return;
        (int, int)? edit = null;
        for (var t = 0; t < tracks.Count; t++)
        {
            Ui.Row("##suivi" + t);
            if (Ui.Order() is { } move) edit = (t, move);
            Ui.FromLeft = true;
            Ui.Word(NameOf(tracks[t].Id, tracks[t].OnTarget), Ui.Cream);
            Ui.EndRow();
        }

        if (edit != null)
        {
            var before = IconRules.Tracks(e).ToList();
            Reorder(tracks, edit);
            e.TrackBuff = tracks.Count > 0 ? tracks[0].Id : 0;
            e.TrackBuffOnTarget = tracks.Count > 0 && tracks[0].OnTarget;
            e.ExtraTracks = tracks.Skip(1).ToList();
            foreach (var (id, target) in before.Except(IconRules.Tracks(e))) IconRules.DropTrackGlow(e, id, target);
        }

        Ui.Row("Ajouter un effet");
        if (Ui.PlaceButton("Choisir")) { OpenPicker(group, e, true, true); pickerExtra = e.TrackBuff != 0; }
        Ui.EndRow();
        if (tracks.Count > 0 || Ui.Collecting)
        {
            Num("Taille", e.TrackSize, 50, 200, v => e.TrackSize = v, "Du temps de l'effet, en pourcentage du temps de recharge.", "%d %%");
            One("Couleur", e.TrackColor, v => e.TrackColor = v, "Du temps de l'effet.");
            var glow = IconRules.TrackGlow(e);
            TogTint("Surbrillance", glow != null, v => IconRules.SetTrackGlow(e, v ? Vector4.One : null), glow ?? Vector4.One, v => { if (glow != null) IconRules.SetTrackGlow(e, v); }, "L'icône s'allume tant que l'effet est actif. Blanc : la couleur du jeu.");
            Tog("Après le remplacement", e.TrackAfterReplacement, v => e.TrackAfterReplacement = v, "Le temps n'apparaît qu'une fois l'action de remplacement lancée. Exemple : Sans pitié, remplacé par Rupture sonique.");
        }

        Ui.EndCard();
    }

    // --- Conditions : une carte par règle.
    private void DrawIconConditions(Group group, Entry e)
    {
        var em = ImGui.GetFontSize();
        (int, int)? edit = null;
        var player = Plugin.Objects.LocalPlayer;
        var target = Plugin.Targets.Target as IBattleChara;
        State? live = player != null ? plugin.Data.Read(e, player, target) : null;
        for (var r = 0; r < e.Rules.Count; r++)
        {
            var rule = e.Rules[r];
            ImGui.PushID(rule.Key.ToString());
            Ui.Plain("regle" + rule.Key);
            Ui.Row("##tete");
            if (Ui.Order() is { } move) edit = (r, move);
            Ui.FromLeft = true;
            Ui.Word($"Règle {r + 1}", Ui.Gold);
            var enabled = rule.Enabled;
            if (Ui.Switch(ref enabled)) { rule.Enabled = enabled; touched = true; }
            Ui.EndRow();

            (int, int)? drop = null;
            for (var i = 0; i < rule.If.Count; i++)
            {
                var cond = rule.If[i];
                Ui.Row("##si" + i);
                if (Ui.PlaceButton("x")) drop = (i, 0);
                if (live is { } state && player != null)
                {
                    var ok = plugin.Data.Holds(cond, e, state, plugin.Data.TrackLeft(e, player, target) ?? 0, player, target);
                    Ui.Word(ok ? "vrai" : "faux", ok ? new Vector4(0.3f, 0.9f, 0.4f, 1f) : new Vector4(0.9f, 0.3f, 0.3f, 1f));
                }

                Ui.FromLeft = true;
                Ui.Word(i == 0 ? "Si" : "et");
                var not = cond.Not ? 1 : 0;
                if (Ui.Segments(ref not, new[] { "Oui", "Non" }, em * 5.5f)) { cond.Not = not == 1; touched = true; }
                Ui.List(IconRules.Label(cond.Type, cond.Not, e), () =>
                {
                    foreach (var type in Enum.GetValues<CondType>().Where(t => t == cond.Type || IconRules.Suits(t, e)))
                        if (ImGui.Selectable(IconRules.Label(type, cond.Not, e), type == cond.Type)) { cond.Type = type; touched = true; }
                }, em * 18, "type");
                if (cond.Type == CondType.EffectActive)
                {
                    var what = cond.EffectId != 0 ? plugin.Data.EntryName(new Entry { Kind = Kind.Buff, Id = cond.EffectId }) + (cond.OnTarget ? " (cible)" : " (moi)") : "Choisir l'effet";
                    if (Ui.PlaceButton(what + "##effet")) { OpenPicker(group, e, true); pickerCond = cond; }
                }
                else if (cond.Type == CondType.TimeBelow)
                {
                    Ui.FromLeft = false;
                    var seconds = cond.Seconds;
                    if (Ui.Box(ref seconds, 1, 600, "%d s")) { cond.Seconds = seconds; touched = true; }
                }

                Ui.EndRow();
            }

            Reorder(rule.If, drop);
            drop = null;
            for (var i = 0; i < rule.Then.Count; i++)
            {
                var act = rule.Then[i];
                Ui.Row("##alors" + i);
                if (Ui.PlaceButton("x")) drop = (i, 0);
                if (act.Type is ActType.Glow or ActType.TextColor) Tint(act.Color, v => act.Color = v);
                if (act.Type == ActType.Glow) Ui.Word("blanc : celle du jeu");
                if (act.Type == ActType.Fade)
                {
                    var alpha = (int)MathF.Round(act.Alpha * 100);
                    if (Ui.Box(ref alpha, 10, 90, "%d %%")) { act.Alpha = alpha / 100f; touched = true; }
                }

                if (act.Type == ActType.Blink)
                {
                    var speed = act.Speed;
                    if (Ui.Box(ref speed, 1, 10)) { act.Speed = speed; touched = true; }
                    Ui.Word("Vitesse");
                }

                Ui.FromLeft = true;
                Ui.Word(i == 0 ? "Alors" : "et");
                Ui.List(IconRules.Label(act.Type), () =>
                {
                    foreach (var type in Enum.GetValues<ActType>().Where(t => t == act.Type || IconRules.Suits(t, e)))
                        if (ImGui.Selectable(IconRules.Label(type), type == act.Type)) { act.Type = type; touched = true; }
                }, em * 18, "effet");
                Ui.EndRow();
            }

            Reorder(rule.Then, drop);
            Ui.Row("##ajout");
            Ui.FromLeft = true;
            if (Ui.PlaceButton("+ Condition")) { rule.If.Add(new IconCond { Type = e.Kind == Kind.Cooldown ? CondType.Ready : CondType.Active }); touched = true; }
            if (Ui.PlaceButton("+ Effet")) { rule.Then.Add(new IconAct { Type = ActType.Glow }); touched = true; }
            Ui.EndRow();
            Ui.EndCard();
            ImGui.PopID();
        }

        Reorder(e.Rules, edit);
        Ui.Row("Règles", "Quand toutes les conditions d'une règle sont vraies, ses effets s'appliquent. Sans condition, elle s'applique toujours. Une règle plus bas l'emporte sur celles du dessus.");
        if (Ui.PlaceButton("+ Règle")) { e.Rules.Add(new IconRule()); touched = true; }
        Ui.EndRow();
    }

    // Temps et charges d'une icône de buff ou de débuff. « Par défaut » : le style de « Mes buffs ».
    private void DrawEffectTexts(Group group, Entry e)
    {
        var texts = e.TextsFor(Config, group);
        Ui.Card("Textes");
        Line("Temps", texts.ShowTime, v => texts.ShowTime = v, texts.Time, texts.TimeAlign, v => texts.TimeAlign = v, false, string.Empty);
        Line("Charges", texts.ShowStacks, v => texts.ShowStacks = v, texts.Stacks, texts.StacksAlign, v => texts.StacksAlign = v, true, "Nombre de charges d'un effet qui s'empile.");
        EndingRow(texts.Low, v => texts.Low = v, texts.LowColor, v => texts.LowColor = v);
        Ui.EndCard();

        void Line(string label, bool on, Action<bool> set, CdText text, Align align, Action<Align> setAlign, bool stacks, string help)
        {
            var auto = Overlay.StackPoints(new CdText(), texts.Icon);
            var look = LookOf(text);
            if (stacks && text.Points <= 0) look.Size = auto;
            look.Normal = () =>
            {
                var like = EffectTexts.Like(Config.Auras.MyBuffs, texts.Icon);
                var style = stacks ? like.Stacks : like.Time;
                return new TextLook
                {
                    Font = style.Font, Size = style.Points > 0 ? style.Points : auto, Color = style.Color, Outline = style.Outline, OutlineColor = style.OutlineColor, OutlineWidth = style.OutlineWidth,
                    X = style.X, Y = style.Y, Align = stacks ? like.StacksAlign : like.TimeAlign,
                };
            };
            if (!TextRow(label, on, set, look, help, align, setAlign)) return;
            Keep(text, look);
            if (stacks && look.Size == auto) text.Points = 0;
        }
    }

    // Raccourcis clavier d'un groupe : rien ne change dans les autres, sauf en les copiant.
    private void KeysRow(Group group)
    {
        TextLook Of(CdText s) => new() { Font = s.Font, Size = s.Size, Color = s.Color, Outline = s.Outline, OutlineColor = s.OutlineColor, OutlineWidth = s.OutlineWidth, X = s.X, Y = s.Y };
        var look = Of(group.KeysStyle(Config));
        (look.Min, look.Max, look.Percent) = (40, 300, true);
        look.Normal = () => Of(new Config().KeyStyle());
        var copied = false;
        var changed = TextRow("Raccourcis clavier", group.KeysShown(Config), v => group.ShowKeys = v, look,
            "Pour ce groupe seulement. À la même place que sur la barre du jeu. Rien ne s'affiche si l'action n'est sur aucune barre. Maj = S, Ctrl = C, Alt = A.", more: () =>
            {
                var all = plugin.Placed.ToList();
                var same = all.All(g => g.ShowKeys == null && g.KeyText == null);
                Ui.Row("Autres groupes", "Met ces raccourcis, affichage et style, dans tous tes groupes, de tous les jobs, et dans les prochains.");
                ImGui.BeginDisabled(same);
                copied = Ui.PlaceButton(same ? "Déjà les mêmes partout" : "Copier à tous les groupes") && !same;
                ImGui.EndDisabled();
                Ui.EndRow();
            });
        if (changed)
            group.KeyText = new CdText { Font = look.Font, Size = look.Size, Color = look.Color, Outline = look.Outline, OutlineColor = look.OutlineColor, OutlineWidth = look.OutlineWidth, X = look.X, Y = look.Y };
        if (!copied) return;
        Config.KeysEverywhere(group, plugin.Placed);
        touched = true;
    }

    // Les trois textes communs à toutes les icônes.
    private void IconTexts()
    {
        var c = Config;
        One_("Temps", null, null, k => new TextLook { Font = k.CooldownFont, Size = k.CooldownTextSize, Color = k.CooldownColor, Outline = k.CooldownOutline, OutlineColor = k.CooldownOutlineColor, OutlineWidth = k.CooldownOutlineWidth, X = k.CooldownX, Y = k.CooldownY }, l =>
        {
            (c.CooldownFont, c.CooldownTextSize, c.CooldownColor, c.CooldownX, c.CooldownY) = (l.Font, l.Size, l.Color, l.X, l.Y);
            (c.CooldownOutline, c.CooldownOutlineColor, c.CooldownOutlineWidth) = (l.Outline, l.OutlineColor, l.OutlineWidth);
        });
        One_("Charges", null, null, k => new TextLook { Font = k.StackFont, Size = k.StackSize, Color = k.StackColor, Outline = k.StackOutline, OutlineColor = k.StackOutlineColor, OutlineWidth = k.StackOutlineWidth, X = k.StackX, Y = k.StackY }, l =>
        {
            (c.StackFont, c.StackSize, c.StackColor, c.StackX, c.StackY) = (l.Font, l.Size, l.Color, l.X, l.Y);
            (c.StackOutline, c.StackOutlineColor, c.StackOutlineWidth) = (l.Outline, l.OutlineColor, l.OutlineWidth);
        });
        One_("Coût en mana", c.ShowCost, v => c.ShowCost = v, k => new TextLook { Font = k.CostFont, Size = k.CostSize, Color = k.CostColor, Outline = k.CostOutline, OutlineColor = k.CostOutlineColor, OutlineWidth = k.CostOutlineWidth, X = k.CostX, Y = k.CostY }, l =>
        {
            (c.CostFont, c.CostSize, c.CostColor, c.CostX, c.CostY) = (l.Font, l.Size, l.Color, l.X, l.Y);
            if (l.Reset) c.CostLackColor = Config.DefaultCostLack;
            (c.CostOutline, c.CostOutlineColor, c.CostOutlineWidth) = (l.Outline, l.OutlineColor, l.OutlineWidth);
        });

        void One_(string label, bool? on, Action<bool>? set, Func<Config, TextLook> of, Action<TextLook> save, string help = "")
        {
            var look = of(c);
            (look.Min, look.Max, look.Percent) = (40, 300, true);
            look.Normal = () => of(new Config());
            if (TextRow(label, on, set, look, help)) save(look);
        }
    }

    // --- Ce qui vaut pour toutes les icônes : textes, recharge, animations, copie d'un job à l'autre.
    private void DrawAllIcons()
    {
        var c = Config;
        Ui.Split();
        Ui.Card("Textes");
        IconTexts();
        One("Mana manquante", c.CostLackColor, v => c.CostLackColor = v, "Couleur du coût, aussi quand la cible est hors de portée.");
        One("Contour mana manquante", c.CostLackOutlineColor, v => c.CostLackOutlineColor = v);
        Tog("Temps longs en minutes", c.LongInMinutes, v => c.LongInMinutes = v);
        Ui.EndCard();

        if (TogCard("Temps : couleur par palier", c.CooldownByTime, v => c.CooldownByTime = v, "Sous chaque temps, le texte de recharge prend cette taille et cette couleur."))
        {
            var tiers = c.Tiers ??= Config.DefaultTiers();
            (int, int)? edit = null;
            for (var i = 0; i < tiers.Count; i++)
            {
                var tier = tiers[i];
                Ui.Row("##palier" + i);
                if (Ui.PlaceButton("x")) edit = (i, 0);
                Tint(tier.Color, v => tier.Color = v);
                var size = tier.SizePercent;
                if (Ui.Box(ref size, 50, 300, "%d %%", "taille")) { tier.SizePercent = size; touched = true; }
                var seconds = (int)tier.Seconds;
                if (Ui.Box(ref seconds, 1, 120, "%d s", "temps")) { tier.Seconds = seconds; touched = true; }
                Ui.EndRow();
            }

            Reorder(tiers, edit);
            Ui.Row("##ajout");
            Ui.FromLeft = true;
            if (Ui.PlaceButton("+ Palier")) { tiers.Add(new Tier { Seconds = 15, Color = new Vector4(1f, 1f, 0.3f, 1) }); touched = true; }
            Ui.EndRow();
        }

        Ui.EndCard();
        Ui.SecondColumn();

        Ui.Card("Pendant la recharge");
        Tog("Balayage", c.Sweep, v => c.Sweep = v);
        Tog("Icône en gris", c.GrayOnCooldown, v => c.GrayOnCooldown = v);
        Tog("Balayage du GCD", c.GcdSweep, v => c.GcdSweep = v);
        if (c.GcdSweep || Ui.Collecting)
        {
            Tog("Sombre en incantant", c.GcdDarken, v => c.GcdDarken = v, "Assombrit les actions pendant une incantation, comme la barre du jeu.");
            if (c.GcdDarken || Ui.Collecting) Num("Sombre jusqu'à", c.DarkenEnd, 50, 100, v => c.DarkenEnd = v, "En pourcentage de l'incantation.", "%d %%");
        }

        Ui.EndCard();

        Ui.Card("Apparence et animations");
        Tog("Masque", c.Mask, v => c.Mask = v, "Pour le style d'interface modifiée.");
        Edge("Bordure", c.IconBorder, v => c.IconBorder = v, c.IconBorderWidth, 6, v => c.IconBorderWidth = v, c.IconBorderColor, v => c.IconBorderColor = v, "Bordure unie, à la place du cadre du jeu.\nAussi pour le Cooldown tracker et le dernier sort utilisé.");
        Tog("Apparition en fondu", c.FadeIn, v => c.FadeIn = v);
        Tog("Apparition en zoom", c.ZoomIn, v => c.ZoomIn = v);
        Ui.Row("Flash", "À l'utilisation d'une action.");
        var flash = c.Flash;
        if (Ui.Switch(ref flash)) { c.Flash = flash; touched = true; }
        var intensity = c.FlashIntensity;
        if (Ui.Box(ref intensity, 10, 100, "%d %%")) { c.FlashIntensity = intensity; touched = true; }
        Ui.EndRow();
        Ui.EndCard();

        DrawCopyCard();
        Ui.Join();
    }

    // Copie de la disposition : vers ce job (0 = tous), et nombre de jobs changés par le dernier clic.
    private uint placeTarget;
    private int? placed;

    private void DrawCopyCard()
    {
        if (copySource == 0) copySource = Plugin.Objects.LocalPlayer?.ClassJob.RowId ?? 0;
        if (!Ui.Fold("Copier la disposition d'un job à l'autre", string.Empty, "La première barre des autres jobs prend la même place, la même taille d'icônes, le même nombre par ligne, le même espace et le même alignement. Leurs icônes et leurs autres barres ne changent pas.")) return;
        Ui.Row("Depuis");
        Ui.List(plugin.Data.JobName(copySource), () => JobList(copySource, false, 0, id => (copySource, placed) = (id, null)));
        Ui.EndRow();
        Ui.Row("Vers");
        Ui.List(placeTarget == 0 ? "Tous les jobs" : plugin.Data.JobName(placeTarget), () => JobList(placeTarget, true, copySource, id => (placeTarget, placed) = (id, null)));
        Ui.EndRow();
        Ui.Row((placed switch { null => " ", 0 => "Aucune barre à changer", 1 => "1 job changé", _ => $"{placed} jobs changés" }) + "###nombre");
        if (copySource != 0 && placeTarget != copySource && plugin.Groups.Any(g => g.JobId == copySource && g.Enabled) && Ui.PlaceButton("Copier"))
            later = () => placed = plugin.Display.CopyLayout(copySource, placeTarget);
        Ui.EndRow();
        Ui.EndCard();
    }
}
