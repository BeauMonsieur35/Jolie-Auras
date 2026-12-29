using System.Numerics;
using Dalamud.Bindings.ImGui;

namespace JolieAuras;

// Onglet « Nameplates ».
public sealed partial class SettingsWindow
{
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
