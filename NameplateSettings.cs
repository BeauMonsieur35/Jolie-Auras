using System.Numerics;
using Dalamud.Bindings.ImGui;

namespace JolieAuras;

// Onglet « Nameplates ».
public sealed partial class SettingsWindow
{
    private static readonly string[] PlateValueFormats = { "54,0k", "54 000", "54,0k / 100,0k", "54 000 / 100 000" };
    private static readonly string[] PlateRoles = { "Tous les jobs", "Tank", "Sauf tank", "Soigneur", "DPS", "DPS de mêlée" };
    private static readonly string[] PlateParts = { "Barre de vie", "Bordure", "Nom" };
    private static readonly (PlateRuleType Type, string Name)[] PlateConditions =
    {
        (PlateRuleType.Aggro, "J'ai l'aggro"), (PlateRuleType.NoAggro, "Je n'ai pas l'aggro"), (PlateRuleType.Threat, "Mon aggro atteint (%)"), (PlateRuleType.OtherTank, "Un autre tank a l'aggro"),
        (PlateRuleType.FromFront, "Je suis face à lui"), (PlateRuleType.FromFlank, "Je suis sur son flanc"), (PlateRuleType.FromBack, "Je suis dans son dos"),
        (PlateRuleType.MyEffect, "Mon débuff est posé"), (PlateRuleType.MyEffectMissing, "Mon débuff est absent"), (PlateRuleType.MyEffectEnding, "Mon débuff finit dans (s)"),
        (PlateRuleType.AnyEffect, "Débuff posé par n'importe qui"), (PlateRuleType.HealthBelow, "Vie sous (%)"), (PlateRuleType.Casting, "Il incante"),
        (PlateRuleType.Interruptible, "Son sort est interruptible"), (PlateRuleType.CastOnMe, "Son sort me vise"), (PlateRuleType.IsTarget, "C'est ma cible"),
        (PlateRuleType.IsFocus, "C'est ma focalisation"), (PlateRuleType.OutOfRange, "Hors de portée"), (PlateRuleType.OutOfCombat, "Pas encore en combat"), (PlateRuleType.NameContains, "Son nom contient"),
    };

    private static readonly string[] PlateConditionNames = PlateConditions.Select(p => p.Name).ToArray();
    private static int PlateConditionAt(PlateRuleType type) => Math.Max(0, Array.FindIndex(PlateConditions, p => p.Type == type));
    private static bool PlateSide(PlateRuleType type) => type is PlateRuleType.FromFront or PlateRuleType.FromFlank or PlateRuleType.FromBack;

    // Condition choisie dans la liste, avec les réglages de départ qui lui vont.
    private void PickPlateCondition(List<PlateRule> rules, PlateRule rule, PlateRuleType type)
    {
        var was = PlateSide(rule.Type);
        rule.Type = type;
        rule.Value = type switch { PlateRuleType.Threat => 80, PlateRuleType.MyEffectEnding => 5, _ => 30 };
        if (!PlateSide(type)) return;
        // Position : mêmes couleurs que le rond du curseur.
        rule.Color = type switch { PlateRuleType.FromFront => Config.RingFrontColor, PlateRuleType.FromBack => Config.RingBackColor, _ => Config.RingFlankColor };
        if (was) return;
        if (rule is { Job: 0, Role: PlateRole.All }) rule.Role = PlateRole.Melee;
        // Passe devant les autres : après « J'ai l'aggro », elle ne se verrait jamais en solo.
        rules.Remove(rule);
        rules.Insert(rules.TakeWhile(r => PlateSide(r.Type)).Count(), rule);
    }

    private void DrawNameplateTab()
    {
        var c = Config.Nameplates;
        c.Ready();
        var changed = false;

        bool Check(string label, bool value, Action<bool> set)
        {
            if (!ImGui.Checkbox(label + "##plate", ref value)) return value;
            set(value);
            changed = true;
            return value;
        }

        void Number(string label, int value, int min, int max, Action<int> set)
        {
            if (!Slim(label + "##plate", ref value, min, max)) return;
            set(Math.Clamp(value, min, max));
            changed = true;
        }

        void Tint(string label, Vector4 value, Action<Vector4> set)
        {
            if (!ImGui.ColorEdit4(label + "##plate", ref value, ImGuiColorEditFlags.NoInputs | ImGuiColorEditFlags.AlphaBar)) return;
            set(value);
            changed = true;
        }

        void Text(string id, CdText style) => changed |= CooldownText("plate" + id, style, 150);

        Check("Remplacer les nameplates des ennemis", c.Enabled, v => c.Enabled = v);
        if (c.Enabled && ImGui.BeginTabBar("platetabs"))
        {
            if (Ui.Tab("Barre de vie"))
            {
                Number("Largeur", c.Width, 40, 500, v => c.Width = v);
                Number("Hauteur", c.Height, 2, 80, v => c.Height = v);
                Number("Décalage vertical", c.OffsetY, -200, 200, v => c.OffsetY = v);
                ImGui.SetNextItemWidth(260);
                if (ImGui.BeginCombo("Texture##plate", c.Texture.Length == 0 ? "Unie" : c.Texture.Replace("perso:", string.Empty)))
                {
                    if (ImGui.Selectable("Unie", c.Texture.Length == 0)) { c.Texture = string.Empty; changed = true; }
                    foreach (var t in BarsOverlay.Textures)
                        if (ImGui.Selectable(t, c.Texture == t)) { c.Texture = t; changed = true; }
                    foreach (var own in BarsOverlay.CustomTextures())
                        if (ImGui.Selectable($"{own} (perso)", c.Texture == "perso:" + own)) { c.Texture = "perso:" + own; changed = true; }
                    ImGui.EndCombo();
                }

                if (Check("Bordure", c.Border, v => c.Border = v))
                {
                    SubBegin();
                    Number("Épaisseur", c.BorderWidth, 1, 6, v => c.BorderWidth = v);
                    Tint("Couleur de la bordure", c.BorderColor, v => c.BorderColor = v);
                    SubEnd();
                }

                if (Check("Éviter les chevauchements", c.Stack, v => c.Stack = v))
                {
                    SubBegin();
                    Number("Écart entre deux nameplates", c.StackGap, 0, 40, v => c.StackGap = v);
                    SubEnd();
                }

                Ui.Section("Ma cible");
                Number("Taille (%)", c.TargetScale, 50, 250, v => c.TargetScale = v);
                if (Check("Contour de la cible", c.TargetBorder, v => c.TargetBorder = v))
                {
                    SubBegin();
                    Number("Épaisseur du contour", c.TargetBorderWidth, 1, 8, v => c.TargetBorderWidth = v);
                    Tint("Couleur du contour", c.TargetBorderColor, v => c.TargetBorderColor = v);
                    SubEnd();
                }

                ImGui.EndTabItem();
            }

            if (Ui.Tab("Couleurs"))
            {
                Tint("En combat", c.Color, v => c.Color = v);
                ImGui.SameLine();
                Tint("Pas encore en combat", c.IdleColor, v => c.IdleColor = v);
                ImGui.SameLine();
                Tint("Fond", c.BackColor, v => c.BackColor = v);
                Ui.Section("Conditions");
                ImGui.TextDisabled("Pour chaque partie, la première condition vraie donne sa couleur.");
                changed |= DrawPlateRules(c.AllRules);
                ImGui.EndTabItem();
            }

            if (Ui.Tab("Distance et transparence"))
            {
                Number("Distance maximale (m)", c.MaxDistance, 5, 100, v => c.MaxDistance = v);
                Check("Toujours à l'écran, s'il est en combat avec moi", c.StayOnScreen, v => c.StayOnScreen = v);
                Check("Seulement les ennemis en combat", c.OnlyInCombat, v => c.OnlyInCombat = v);
                Number("Ma portée (m)", c.Range > 0 ? c.Range : 30, 3, 50, v => c.Range = v);
                Ui.Section("Opacité (%)");
                Number("Hors de portée", c.RangeAlpha, 0, 100, v => c.RangeAlpha = v);
                Number("Autres que ma cible", c.OtherAlpha, 0, 100, v => c.OtherAlpha = v);
                Number("Pas encore en combat", c.IdleAlpha, 0, 100, v => c.IdleAlpha = v);
                Number("Derrière un mur (0 = masquée)", c.WallAlpha, 0, 100, v => c.WallAlpha = v);
                ImGui.EndTabItem();
            }

            if (Ui.Tab("Textes"))
            {
                if (Check("Nom", c.ShowName, v => c.ShowName = v))
                {
                    SubBegin();
                    Check("Niveau", c.ShowLevel, v => c.ShowLevel = v);
                    var align = c.NameAlign;
                    if (AlignPick("Place du nom##plate", ref align)) { c.NameAlign = align; changed = true; }
                    SubEnd();
                    Text("name", c.Name);
                }

                if (c.ShowName && c.ShowLevel) Text("level", c.Level!);
                Check("Badges de quête, d'ALÉA et de bestiaire", c.ShowMarker, v => c.ShowMarker = v);
                if (Check("Pourcentage de vie", c.ShowPercent, v => c.ShowPercent = v)) Text("percent", c.Percent!);
                if (Check("Valeur de la vie", c.ShowValue, v => c.ShowValue = v))
                {
                    SubBegin();
                    var format = Math.Clamp(c.ValueFormat, 0, PlateValueFormats.Length - 1);
                    ImGui.SetNextItemWidth(260);
                    if (ImGui.Combo("Affichage##platehp", ref format, PlateValueFormats, PlateValueFormats.Length)) { (c.ValueFormat, c.ValueTag) = (format, null); changed = true; }
                    SubEnd();
                    Text("hp", c.Value!);
                }

                ImGui.EndTabItem();
            }

            if (Ui.Tab("Débuffs"))
            {
                var e = c.Debuffs!;
                if (Check("Afficher les débuffs", e.Show, v => e.Show = v))
                {
                    SubBegin();
                    Check("Seulement les miens", e.OnlyMine, v => e.OnlyMine = v);
                    Number("Taille", e.Size, 10, 100, v => e.Size = v);
                    Number("Écart", e.Gap, 0, 30, v => e.Gap = v);
                    Number("Nombre maximum", e.Max, 1, 30, v => e.Max = v);
                    Number("Décalage X", e.X, -300, 300, v => e.X = v);
                    Number("Décalage Y", -e.Y, -300, 300, v => e.Y = -v);
                    SubEnd();
                    if (Check("Temps restant", e.ShowTime, v => e.ShowTime = v))
                    {
                        SubBegin();
                        Number("Bientôt fini sous (s)", e.Low, 0, 30, v => e.Low = v);
                        Tint("Couleur quand c'est bientôt fini", e.LowColor, v => e.LowColor = v);
                        SubEnd();
                        Text("effect", e.Time);
                    }
                }

                ImGui.EndTabItem();
            }

            if (Ui.Tab("Incantation"))
            {
                if (Check("Afficher les incantations", c.ShowCast, v => c.ShowCast = v))
                {
                    SubBegin();
                    Number("Hauteur##cast", c.CastHeight, 2, 60, v => c.CastHeight = v);
                    Number("Écart avec la vie", c.CastGap, 0, 40, v => c.CastGap = v);
                    Tint("Normale", c.CastColor, v => c.CastColor = v);
                    ImGui.SameLine();
                    Tint("Interruptible", c.InterruptColor, v => c.InterruptColor = v);
                    Check("Icône du sort", c.ShowCastIcon, v => c.ShowCastIcon = v);
                    Check("Nom du sort", c.ShowCastName, v => c.ShowCastName = v);
                    Check("Temps restant##cast", c.ShowCastTime, v => c.ShowCastTime = v);
                    SubEnd();
                    if (c.ShowCastName) Text("cast", c.Cast);
                    if (c.ShowCastTime) Text("casttime", c.CastTime!);
                }

                ImGui.EndTabItem();
            }

            ImGui.EndTabBar();
        }

        if (changed) plugin.Save();
    }

    private bool DrawPlateRules(List<PlateRule> rules)
    {
        var changed = false;
        (int At, int Move)? edit = null;
        for (var i = 0; i < rules.Count; i++)
        {
            var rule = rules[i];
            ImGui.PushID($"platerule{i}");
            var color = rule.Color;
            if (ImGui.ColorEdit4("##couleur", ref color, ImGuiColorEditFlags.NoInputs | ImGuiColorEditFlags.AlphaBar)) { rule.Color = color; changed = true; }
            ImGui.SameLine();
            var type = PlateConditionAt(rule.Type);
            ImGui.SetNextItemWidth(250);
            if (ImGui.Combo("##type", ref type, PlateConditionNames, PlateConditionNames.Length))
            {
                PickPlateCondition(rules, rule, PlateConditions[type].Type);
                changed = true;
            }

            switch (rule.Type)
            {
                case PlateRuleType.Threat or PlateRuleType.HealthBelow or PlateRuleType.MyEffectEnding:
                    ImGui.SameLine();
                    var value = (int)rule.Value;
                    ImGui.SetNextItemWidth(160);
                    if (Ui.Int("##valeur", ref value, 1, rule.Type == PlateRuleType.MyEffectEnding ? 60 : 100)) { rule.Value = value; changed = true; }
                    break;
                case PlateRuleType.NameContains:
                    ImGui.SameLine();
                    var text = rule.Text;
                    ImGui.SetNextItemWidth(200);
                    if (ImGui.InputText("##nom", ref text, 60)) { rule.Text = text; changed = true; }
                    break;
            }

            // Deuxième ligne : effet, job concerné, partie colorée, ordre.
            ImGui.Indent(38);
            if (rule.Type is PlateRuleType.MyEffect or PlateRuleType.MyEffectMissing or PlateRuleType.MyEffectEnding or PlateRuleType.AnyEffect)
            {
                changed |= PlateEffectPick(rule);
                ImGui.SameLine();
            }

            var part = (int)rule.Part;
            ImGui.SetNextItemWidth(130);
            if (ImGui.Combo("##partie", ref part, PlateParts, PlateParts.Length)) { rule.Part = (PlatePart)part; changed = true; }
            ImGui.SameLine();
            ImGui.SetNextItemWidth(140);
            if (ImGui.BeginCombo("##role", PlateWho(rule), ImGuiComboFlags.HeightLarge)) { changed |= PlateWhoList(rule); ImGui.EndCombo(); }
            ImGui.SameLine();
            if (ImGui.ArrowButton("##haut", ImGuiDir.Up) && i > 0) edit = (i, -1);
            ImGui.SameLine(0, 2);
            if (ImGui.ArrowButton("##bas", ImGuiDir.Down) && i < rules.Count - 1) edit = (i, 1);
            ImGui.SameLine();
            if (ImGui.Button("x##retirer")) edit = (i, 0);
            ImGui.Unindent(38);
            ImGui.Spacing();
            ImGui.PopID();
        }

        if (edit is { } e)
        {
            var rule = rules[e.At];
            rules.RemoveAt(e.At);
            if (e.Move != 0) rules.Insert(e.At + e.Move, rule);
            changed = true;
        }

        if (ImGui.Button("Ajouter une condition##plate")) { rules.Add(new PlateRule { Type = PlateRuleType.MyEffect }); changed = true; }
        return changed;
    }

    // Pour qui vaut la condition : un rôle ou un job.
    private string PlateWho(PlateRule rule) => rule.Job != 0 ? plugin.Data.JobName(rule.Job) : PlateRoles[Math.Clamp((int)rule.Role, 0, PlateRoles.Length - 1)];

    private bool PlateWhoList(PlateRule rule)
    {
        var changed = false;
        for (var i = 0; i < PlateRoles.Length; i++)
            if (ImGui.Selectable(PlateRoles[i], rule.Job == 0 && (int)rule.Role == i)) { (rule.Role, rule.Job) = ((PlateRole)i, 0); changed = true; }
        var category = string.Empty;
        foreach (var job in plugin.Data.Jobs())
        {
            if (job.Category is "Artisanat" or "Récolte") continue;
            if (category != job.Category) { category = job.Category; ImGui.Spacing(); ImGui.TextColored(Ui.Gold, category); }
            if (ImGui.Selectable($"{job.Name}##job{job.Id}", rule.Job == job.Id)) { (rule.Role, rule.Job) = (PlateRole.All, job.Id); changed = true; }
        }

        return changed;
    }

    private bool PlateEffectPick(PlateRule rule)
    {
        const string any = "N'importe quel débuff";
        ImGui.SetNextItemWidth(210);
        if (!ImGui.BeginCombo("##effet", rule.Id == 0 ? any : Overlay.StatusName(rule.Id))) return false;
        var changed = PlateEffectList(rule, any);
        ImGui.EndCombo();
        return changed;
    }

    private bool PlateEffectList(PlateRule rule, string any, bool buffs = false)
    {
        if (ImGui.IsWindowAppearing()) { castSearch = ""; ImGui.SetKeyboardFocusHere(); }
        ImGui.SetNextItemWidth(-1);
        ImGui.InputTextWithHint("##platesearch", "Rechercher", ref castSearch, 40);
        var changed = false;
        if (castSearch.Length == 0 && ImGui.Selectable(any, rule.Id == 0)) { rule.Id = 0; changed = true; }
        var job = Plugin.Objects.LocalPlayer?.ClassJob.RowId ?? 0;
        if (rule.Job != 0 && !buffs) job = rule.Job;
        // « Mon effet » : seulement ce que les joueurs posent. « N'importe qui » : aussi les effets des monstres.
        IEnumerable<SearchResult> Find(Kind kind) => rule.Type == PlateRuleType.AnyEffect
            ? plugin.Data.SearchStatuses(kind, castSearch, job, castSearch.Length > 1)
            : plugin.Data.SearchOwnStatuses(kind, castSearch, job);
        foreach (var result in (buffs ? Find(Kind.Buff) : Array.Empty<SearchResult>()).Concat(Find(Kind.Debuff)).DistinctBy(r => r.Name).ToList())
        {
            if (!ImGui.Selectable($"{result.Name}##{result.Id}", result.Id == rule.Id)) continue;
            rule.Id = result.Id;
            // Débuff d'un seul job : la condition ne vaut que pour lui.
            if (!buffs && rule is { Job: 0, Role: PlateRole.All, Type: not PlateRuleType.AnyEffect })
            {
                var owners = plugin.Data.Jobs().Where(j => j.Category is not ("Artisanat" or "Récolte") && plugin.Data.JobStatuses(j.Id).Any(s => s.Id == result.Id)).Take(2).ToList();
                if (owners.Count == 1) rule.Job = owners[0].Id;
            }

            changed = true;
        }

        return changed;
    }
}
