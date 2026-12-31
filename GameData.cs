#pragma warning disable // IUnlockState est encore marqué expérimental
using Dalamud.Game;
using Dalamud.Game.ClientState.Objects.Types;
using Dalamud.Plugin.Services;
using FFXIVClientStructs.FFXIV.Client.Game;
using ActionRow = Lumina.Excel.Sheets.Action;
using StatusRow = Lumina.Excel.Sheets.Status;

namespace JolieAuras;

public readonly record struct State(bool Active, float Remaining, int Charges, uint IconId, string Name, bool Highlighted = false, bool OutOfRange = false, float Duration = 0, bool Unavailable = false, bool HasCharges = false, int Most = 0, uint Id = 0, bool Unusable = false, float GcdRemaining = 0, float GcdDuration = 0, int MpCost = 0, bool LackMp = false, bool CastBlocked = false);
public readonly record struct SearchResult(uint Id, uint IconId, string Name);

public sealed partial class GameData
{
    private readonly IDataManager data;
    private readonly List<SearchResult> actions = new();
    private readonly List<SearchResult> statuses = new();
    private readonly Dictionary<uint, HashSet<uint>> sameName = new();
    private readonly Dictionary<uint, List<uint>> nextInCombo = new();
    private readonly Dictionary<uint, List<SearchResult>> jobActions = new();
    private readonly Dictionary<uint, List<SearchResult>> jobStatuses = new();
    // Catégories du jeu pour chaque effet regroupé : 1 = bénéfique, 2 = nuisible.
    private readonly Dictionary<uint, HashSet<byte>> statusCategories = new();

    public GameData(IDataManager data)
    {
        this.data = data;
        everyPotion = Task.Run(ReadPotions); // parcourt tous les objets du jeu : en parallèle, pour ne pas figer la première image

        foreach (var row in data.GetExcelSheet<ActionRow>())
        {
            var name = row.Name.ExtractText();
            if (name.Length > 0 && row.IsPlayerAction && !row.IsPvP)
            {
                actions.Add(new SearchResult(row.RowId, row.Icon, name));

                var previous = row.ActionCombo.RowId;
                if (previous != 0)
                {
                    if (!nextInCombo.TryGetValue(previous, out var list)) nextInCombo[previous] = list = new List<uint>();
                    list.Add(row.RowId);
                }
            }
        }

        // Les effets de même nom sont regroupés, ainsi que les variantes d'un même effet (chiffre romain, « supérieur »)
        // et les remplacements connus (Aero II -> Dia), comme pour les actions.
        var english = data.GetExcelSheet<StatusRow>(ClientLanguage.English);
        var rows = data.GetExcelSheet<StatusRow>().Where(r => r.Icon != 0 && r.Name.ExtractText().Length > 0).ToList();
        var parent = new Dictionary<uint, uint>();
        uint Find(uint x)
        {
            while (parent.TryGetValue(x, out var up) && up != x) x = up;
            return x;
        }

        void Union(uint a, uint b)
        {
            parent.TryAdd(a, a);
            parent.TryAdd(b, b);
            parent[Find(a)] = Find(b);
        }

        static string BaseName(string name)
        {
            var cut = System.Text.RegularExpressions.Regex.Replace(name, @"\s+(?:[IVX]+|\d+|supérieure?|améliorée?|superior|improved)$", string.Empty, System.Text.RegularExpressions.RegexOptions.IgnoreCase).Trim();
            return cut.Length >= 4 ? cut : name;
        }

        var firstOfKey = new Dictionary<string, uint>();
        var englishIds = new Dictionary<string, List<uint>>();
        foreach (var row in rows)
        {
            var englishName = english.TryGetRow(row.RowId, out var en) ? en.Name.ExtractText() : string.Empty;
            if (englishName.Length > 0)
            {
                if (!englishIds.TryGetValue(englishName, out var list)) englishIds[englishName] = list = new List<uint>();
                list.Add(row.RowId);
            }

            parent.TryAdd(row.RowId, row.RowId);
            foreach (var key in new[] { "N:" + row.Name.ExtractText(), "L:" + BaseName(row.Name.ExtractText()), englishName.Length > 0 ? "E:" + BaseName(englishName) : string.Empty })
            {
                if (key.Length == 0) continue;
                if (firstOfKey.TryGetValue(key, out var other)) Union(row.RowId, other);
                else firstOfKey[key] = row.RowId;
            }
        }

        // Remplacements connus dont les noms n'ont rien en commun ; le dernier nom de chaque ligne est celui qui est proposé.
        var preferred = new HashSet<uint>();
        foreach (var line in KnownStatusUpgrades)
        {
            uint? anchor = null;
            foreach (var name in line)
            {
                if (!englishIds.TryGetValue(name, out var ids)) continue;
                foreach (var id in ids)
                {
                    if (anchor is null) anchor = id;
                    else Union(id, anchor.Value);
                }
            }

            if (englishIds.TryGetValue(line[^1], out var newest)) foreach (var id in newest) preferred.Add(id);
        }

        foreach (var group in rows.GroupBy(r => Find(r.RowId)))
        {
            var members = group.ToList();
            var ids = members.Select(r => r.RowId).ToHashSet();
            foreach (var id in ids) sameName[id] = ids;
            // Nom proposé : celui de la ligne connue la plus récente, sinon le plus court (la version de base).
            if (members.All(r => Junk(r))) continue;
            members = members.OrderBy(r => Junk(r)).ToList();
            var first = members.Where(r => !Junk(r) && preferred.Contains(r.RowId)).Concat(members.OrderBy(r => Junk(r)).ThenBy(r => r.Name.ExtractText().Length).ThenBy(r => r.RowId)).First();
            statuses.Add(new SearchResult(first.RowId, first.Icon, first.Name.ExtractText()));
            statusCategories[first.RowId] = members.Select(r => r.StatusCategory).ToHashSet();
            statusAliases[first.RowId] = members.Select(r => r.Name.ExtractText()).Distinct().ToList();
        }
    }

    // Effets qui n'ont rien à faire dans les listes : ceux du JcJ (leurs icônes ont leur propre plage) et les restes jamais traduits du japonais.
    private bool Junk(StatusRow row) =>
        row.Icon is >= 214700 and < 215000
        || row.ClassJobCategory.RowId is >= 121 and <= 125 // actions de rôle du JcJ
        || (data.Language != ClientLanguage.Japanese && row.Name.ExtractText().Any(c => c is '●' or '○' or >= '\u2E80'));

    private List<SearchResult>? everyJobStatus;

    // Effets de n'importe quel job, sans ceux des monstres et des missions.
    public List<SearchResult> AllJobStatuses() =>
        everyJobStatus ??= Jobs().Where(j => j.Category is not ("Artisanat" or "Récolte")).SelectMany(j => JobStatuses(j.Id)).DistinctBy(s => s.Id).ToList();

    // Autres noms des effets regroupés (la recherche les trouve aussi).
    private readonly Dictionary<uint, List<string>> statusAliases = new();

    // Anciens effets remplacés par un nouveau de nom différent (noms anglais, du plus ancien au plus récent).
    private static readonly string[][] KnownStatusUpgrades =
    {
        new[] { "Aero", "Aero II", "Dia" },
        new[] { "Bio", "Bio II", "Biolysis" },
        new[] { "Windbite", "Stormbite" },
        new[] { "Venomous Bite", "Caustic Bite" },
        new[] { "Thunder", "High Thunder" },
    };

    private List<(uint Id, string Name, string Category)>? jobs;

    public static readonly string[] Categories =
        { "Tanks", "Soigneurs", "DPS mêlée", "DPS à distance physique", "DPS à distance magique", "Jobs limités", "Artisanat", "Récolte" };

    private static int CategoryOf(uint id, bool job, byte role) => id switch
    {
        19 or 21 or 32 or 37 => 0,
        24 or 28 or 33 or 40 => 1,
        20 or 22 or 30 or 34 or 39 or 41 => 2,
        23 or 31 or 38 => 3,
        25 or 27 or 35 or 42 => 4,
        36 => 5,
        >= 8 and <= 15 => 6,
        >= 16 and <= 18 => 7,
        // Job plus récent que cette liste : on le range selon son rôle.
        _ when job => role switch { 1 => 0, 4 => 1, 2 => 2, 3 => 3, _ => -1 },
        _ => -1,
    };

    // Les jobs du jeu (sans les classes de base), rangés par catégorie puis par nom.
    public List<(uint Id, string Name, string Category)> Jobs()
    {
        if (jobs != null) return jobs;

        var list = new List<(uint Id, string Name, int Order)>();
        foreach (var row in data.GetExcelSheet<Lumina.Excel.Sheets.ClassJob>())
        {
            var name = row.Name.ExtractText();
            if (name.Length == 0) continue;
            var order = CategoryOf(row.RowId, row.JobIndex > 0, row.Role);
            if (order < 0) continue;
            list.Add((row.RowId, char.ToUpper(name[0]) + name[1..], order));
        }

        return jobs = list.OrderBy(j => j.Order).ThenBy(j => j.Name)
            .Select(j => (j.Id, j.Name, Categories[j.Order])).ToList();
    }

    // Abréviation officielle du job, dans la langue du jeu (AST, PLD...).
    public string JobAbbreviation(uint id) =>
        id != 0 && data.GetExcelSheet<Lumina.Excel.Sheets.ClassJob>().TryGetRow(id, out var job) && job.Abbreviation.ExtractText() is { Length: > 0 } abbreviation
            ? abbreviation
            : JobName(id);

    public string JobName(uint id) =>
        id == 0 ? "Tous les jobs" : Jobs().FirstOrDefault(j => j.Id == id).Name ?? $"Job {id}";

    // Texte comparé par la recherche : sans accents, ligatures, majuscules, apostrophes ni tirets.
    private static readonly Dictionary<string, string> folded = new();

    private static string Fold(string text)
    {
        if (folded.TryGetValue(text, out var known)) return known;
        var result = new System.Text.StringBuilder();
        foreach (var c in text.ToLowerInvariant().Replace("œ", "oe").Replace("æ", "ae").Normalize(System.Text.NormalizationForm.FormD))
        {
            if (System.Globalization.CharUnicodeInfo.GetUnicodeCategory(c) == System.Globalization.UnicodeCategory.NonSpacingMark) continue;
            result.Append(char.IsLetterOrDigit(c) ? c : ' ');
        }

        if (folded.Count > 20000) folded.Clear();
        return folded[text] = result.ToString();
    }

    // Tous les mots tapés sont dans le nom, dans n'importe quel ordre.
    public static bool Found(string name, string text)
    {
        var plain = Fold(name);
        return Fold(text).Split(' ', StringSplitOptions.RemoveEmptyEntries).All(plain.Contains);
    }

    // Recherche d'un effet : ton job et son rôle, ou tout le jeu.
    public IEnumerable<SearchResult> SearchStatuses(Kind kind, string text, uint job, bool all) =>
        (all ? statuses : JobStatuses(job))
            .Where(r => Matches(kind, r))
            .Where(r => Found(r.Name, text) || (statusAliases.TryGetValue(r.Id, out var aliases) && aliases.Any(a => Found(a, text))))
            .Take(200);

    // Même recherche, parmi les effets que les joueurs posent.
    public IEnumerable<SearchResult> SearchOwnStatuses(Kind kind, string text, uint job) =>
        (text.Length > 1 ? AllJobStatuses() : JobStatuses(job))
            .Where(r => Matches(kind, r))
            .Where(r => Found(r.Name, text) || (statusAliases.TryGetValue(r.Id, out var aliases) && aliases.Any(a => Found(a, text))));

    // Le job, ou sa classe de départ (mage blanc : élémentaliste).
    public static bool SameJob(uint wanted, uint job) =>
        wanted == job || (job != 0 && Plugin.DataManager.GetExcelSheet<Lumina.Excel.Sheets.ClassJob>().TryGetRow(wanted, out var row) && row.ClassJobParent.RowId == job);

    // Liste d'ajout d'une recharge : actions du job, non assignables, de rôle, puis (en cherchant) toutes les autres du jeu.
    public enum Shelf { Job, Extra, Role, Other }

    public List<(SearchResult Result, uint Level, Shelf Shelf)> PickActions(uint job, string text)
    {
        var extra = ExtraActions(job);
        var extraIds = extra.Select(a => a.Id).ToHashSet();
        var mine = JobActions(job).Concat(extra).ToList();
        // Filtre après le regroupement : une version améliorée se trouve aussi par son propre nom (Nécrose -> Suppuration / Nécrose).
        var list = Collapse(mine, job)
            .Where(r => text.Length == 0 || Found(r.Name, text))
            .Select(r => (Result: r, Info: ActionInfo(r.Id)))
            .Select(x => (x.Result, x.Info.Level, Shelf: extraIds.Contains(x.Result.Id) ? Shelf.Extra : x.Info.Role ? Shelf.Role : Shelf.Job))
            .OrderBy(x => x.Shelf).ThenBy(x => x.Level).ThenBy(x => x.Result.Name)
            .ToList();
        if (text.Length == 0) return list;

        var ids = mine.Select(a => a.Id).ToHashSet();
        list.AddRange(EveryAction().Where(a => !ids.Contains(a.Id) && Found(a.Name, text))
            .OrderBy(a => a.Name).ThenBy(a => a.Id).Take(200)
            .Select(a => (a, ActionInfo(a.Id).Level, Shelf.Other)));
        return list;
    }

    // Jobs d'une action, dans la langue du jeu (« GUE », « Toutes les classes ») ; vide si le jeu ne le dit pas ou s'il y en a trop.
    public string ActionJobs(uint id) =>
        data.GetExcelSheet<ActionRow>().TryGetRow(id, out var row)
        && data.GetExcelSheet<Lumina.Excel.Sheets.ClassJobCategory>().TryGetRow(row.ClassJobCategory.RowId, out var category)
        && category.Name.ExtractText() is { Length: < 24 } name ? name : string.Empty;

    private const uint NoIcon = 405; // icône vide du jeu

    private List<SearchResult>? everyAction;

    // Toutes les actions du jeu hors JcJ : celles des joueurs, et celles qui ont une description (transformations, missions, Éurêka...).
    private List<SearchResult> EveryAction()
    {
        if (everyAction != null) return everyAction;
        var details = data.GetExcelSheet<Lumina.Excel.Sheets.ActionTransient>();
        var rows = data.GetExcelSheet<ActionRow>()
            .Where(r => !r.IsPvP && r.Icon != 0 && r.Icon != NoIcon && r.Name.ExtractText().Length > 0
                        && (r.IsPlayerAction || (details.TryGetRow(r.RowId, out var detail) && detail.Description.ExtractText().Length > 0)))
            .ToList();
        // Sans catégorie de job : souvent la copie d'une action qui en a une.
        var known = rows.Where(r => r.ClassJobCategory.RowId != 0).Select(r => r.Name.ExtractText()).ToHashSet();
        return everyAction = rows
            .Where(r => r.ClassJobCategory.RowId != 0 || !known.Contains(r.Name.ExtractText()))
            .GroupBy(r => (Name: r.Name.ExtractText(), r.Icon, Jobs: r.ClassJobCategory.RowId))
            .Select(g => (Row: g.OrderByDescending(r => r.IsPlayerAction).ThenBy(r => r.RowId).First(), g.Key.Name))
            .Select(x => new SearchResult(x.Row.RowId, x.Row.Icon, x.Name))
            .ToList();
    }

    private readonly Dictionary<uint, List<SearchResult>> extraActions = new();

    // Actions du job que le jeu ne laisse pas poser sur une barre : elles en remplacent une autre (Cyclone chaotique, Midare Setsugekka...).
    public List<SearchResult> ExtraActions(uint jobId)
    {
        if (jobId == 0) return new List<SearchResult>();
        if (extraActions.TryGetValue(jobId, out var cached)) return cached;

        var job = data.GetExcelSheet<Lumina.Excel.Sheets.ClassJob>(ClientLanguage.English).GetRow(jobId).Abbreviation.ExtractText();
        var categories = data.GetExcelSheet<Lumina.Excel.Sheets.ClassJobCategory>(ClientLanguage.English);
        var sheet = data.GetExcelSheet<ActionRow>();
        var names = JobActions(jobId).Select(a => a.Name).ToHashSet();
        return extraActions[jobId] = EveryAction()
            .Where(a =>
            {
                var row = sheet.GetRow(a.Id);
                return !row.IsPlayerAction && row.ClassJobLevel > 0 && !names.Contains(a.Name)
                    && categories.TryGetRow(row.ClassJobCategory.RowId, out var category)
                    && category.Name.ExtractText().Split(' ').Contains(job);
            })
            .ToList();
    }

    // Sprint : commun à tous les jobs, le jeu ne le range pas dans les actions de job.
    public const uint Sprint = 3;

    // Actions du job et de son rôle, triées par niveau, plus Sprint.
    public List<SearchResult> JobActions(uint jobId)
    {
        if (jobId == 0) return new List<SearchResult>();
        if (jobActions.TryGetValue(jobId, out var cached)) return cached;

        var job = data.GetExcelSheet<Lumina.Excel.Sheets.ClassJob>(ClientLanguage.English).GetRow(jobId).Abbreviation.ExtractText();
        var categories = data.GetExcelSheet<Lumina.Excel.Sheets.ClassJobCategory>(ClientLanguage.English);
        var sheet = data.GetExcelSheet<ActionRow>();

        var result = actions
            .Where(a =>
            {
                var row = sheet.GetRow(a.Id);
                return row.ClassJobLevel > 0
                    && categories.TryGetRow(row.ClassJobCategory.RowId, out var category)
                    && category.Name.ExtractText().Split(' ').Contains(job);
            })
            .OrderBy(a => sheet.GetRow(a.Id).ClassJobLevel)
            .ToList();
        if (sheet.TryGetRow(Sprint, out var sprint)) result.Add(new SearchResult(Sprint, sprint.Icon, sprint.Name.ExtractText()));
        return jobActions[jobId] = result;
    }

    // Niveau d'acquisition de l'action, et si elle est partagée par tout un rôle (tank, soigneur...) plutôt que propre au job.
    public (uint Level, bool Role) ActionInfo(uint id)
    {
        var sheet = data.GetExcelSheet<ActionRow>();
        if (id == Sprint) return (0, true); // rangé avec les actions communes
        if (!sheet.TryGetRow(id, out var row)) return (0, false);
        var categories = data.GetExcelSheet<Lumina.Excel.Sheets.ClassJobCategory>(ClientLanguage.English);
        var shared = categories.TryGetRow(row.ClassJobCategory.RowId, out var category)
                     && category.Name.ExtractText().Split(' ', StringSplitOptions.RemoveEmptyEntries).Length >= 3;
        return (row.ClassJobLevel, shared);
    }

    // Les buffs ne proposent que des effets bénéfiques, les débuffs que des effets nuisibles.
    public bool Matches(Kind kind, SearchResult result)
    {
        if (kind == Kind.Cooldown) return true;
        return statusCategories.TryGetValue(result.Id, out var set) && set.Contains((byte)(kind == Kind.Debuff ? 2 : 1));
    }

    // Effets qui portent le même nom qu'une action du job (liste forcément incomplète).
    public List<SearchResult> JobStatuses(uint jobId)
    {
        if (jobStatuses.TryGetValue(jobId, out var cached)) return cached;
        var names = JobActions(jobId).Select(a => a.Name).ToHashSet();
        // Plus les effets que le jeu réserve à ce job (colonne « catégorie de job » de l'effet), même sans action du même nom (ex. Vent de tempête).
        var job = data.GetExcelSheet<Lumina.Excel.Sheets.ClassJob>(ClientLanguage.English).GetRow(jobId).Abbreviation.ExtractText();
        var categories = data.GetExcelSheet<Lumina.Excel.Sheets.ClassJobCategory>(ClientLanguage.English);
        var sheet = data.GetExcelSheet<StatusRow>();
        bool OfJob(SearchResult s)
        {
            var ids = sameName.TryGetValue(s.Id, out var set) ? set : new HashSet<uint> { s.Id };
            return ids.Any(id => sheet.TryGetRow(id, out var row) && row.ClassJobCategory.RowId > 1
                                 && categories.TryGetRow(row.ClassJobCategory.RowId, out var category)
                                 && category.Name.ExtractText().Split(' ', StringSplitOptions.RemoveEmptyEntries).Contains(job));
        }

        return jobStatuses[jobId] = statuses.Where(s => names.Contains(s.Name) || (statusAliases.TryGetValue(s.Id, out var aliases) && aliases.Any(names.Contains)) || OfJob(s)).ToList();
    }

    public (string Description, float Recast) Describe(Kind kind, uint id)
    {
        if (kind != Kind.Cooldown)
        {
            return data.GetExcelSheet<StatusRow>().TryGetRow(id, out var status)
                ? (Plugin.Evaluator.Evaluate(status.Description).ExtractText(), 0)
                : (string.Empty, 0);
        }

        var recast = data.GetExcelSheet<ActionRow>().TryGetRow(id, out var action) ? action.Recast100ms / 10f : 0;
        var text = data.GetExcelSheet<Lumina.Excel.Sheets.ActionTransient>().TryGetRow(id, out var transient)
            ? Plugin.Evaluator.Evaluate(transient.Description).ExtractText()
            : string.Empty;
        return (text, recast);
    }

    // Une charge gagnée plus tard (Aurore, niveau 84) : avant ce niveau, le jeu compte quand même le temps de toutes les charges.
    // Ramené aux charges du niveau actuel ; écoulé à 0 quand elles sont toutes revenues.
    public static unsafe (float Total, float Elapsed) RealRecast(uint id, uint level, float total, float elapsed)
    {
        var most = Math.Max(1, (int)ActionManager.GetMaxCharges(id, level));
        if (elapsed <= 0 || ActionManager.GetMaxCharges(id, 100) <= most) return (total, elapsed);
        return RealRecast(total, elapsed, ActionManager.GetAdjustedRecastTime(ActionType.Action, id) / 1000f * most);
    }

    internal static (float Total, float Elapsed) RealRecast(float total, float elapsed, float limit) =>
        limit <= 0 || total <= limit + 0.5f ? (total, elapsed) : (limit, elapsed >= limit ? 0 : elapsed);

    // Type d'action (Sort, Aptitude…), incantation en secondes, portée et rayon de la zone en mètres, niveau d'obtention (0 : sans objet).
    public unsafe (string Kind, float Cast, float Range, float Radius, bool Gcd, int Level) Facts(uint id)
    {
        if (!data.GetExcelSheet<ActionRow>().TryGetRow(id, out var action)) return (string.Empty, 0, 0, 0, false, 0);
        return (action.ActionCategory.ValueNullable?.Name.ExtractText() ?? string.Empty, action.Cast100ms / 10f,
            FFXIVClientStructs.FFXIV.Client.Game.ActionManager.GetActionRange(id), action.CastType > 1 ? action.EffectRange : 0,
            action.CooldownGroup == 58 || action.AdditionalCooldownGroup == 58, action.ClassJobLevel);
    }

    // Durées citées dans la description de l action (« Durée : 30s »), pour connaître la durée normale d un effet.
    private readonly Dictionary<(Kind, uint), float[]> describedDurations = new();
    private static readonly System.Text.RegularExpressions.Regex DurationText = new(@"(?:Durée|Duration|Dauer|継続時間)\s*[:：]\s*(\d+(?:[.,]\d+)?)\s*(?:s|sec|秒)", System.Text.RegularExpressions.RegexOptions.IgnoreCase);

    public float DescribedDuration(Entry entry, float left)
    {
        if (!describedDurations.TryGetValue((entry.Kind, entry.Id), out var list))
        {
            var text = Describe(entry.Kind, entry.Id).Description;
            list = DurationText.Matches(text).Select(m => float.Parse(m.Groups[1].Value.Replace(',', '.'), System.Globalization.CultureInfo.InvariantCulture)).ToArray();
            describedDurations[(entry.Kind, entry.Id)] = list;
        }

        var best = 0f;
        foreach (var value in list)
            if (value + 0.5f >= left && (best == 0 || value < best)) best = value;
        return best;
    }

    public State Read(Entry entry, IBattleChara player, IBattleChara? target)
    {
        if (entry.IsItem) return ReadItem(entry, player);
        if (entry.Kind != Kind.Cooldown) return ReadStatus(entry, player, target);

        EnsureLineage(player);
        if (PaintStep(entry, player) is > 0 and var step) return ReadPaint(step, entry.Id, player, target);
        if (ReadDance(entry, player, target) is { } dancing) return dancing;
        var first = ReadCooldown(OnSecondCombo(entry) ? entry.SecondCombo : entry.Id, entry.FollowCombo, entry.NoAuto, player, target);
        // « Serpent par terre ! » : l'autre Crochets prend la place quand c'est lui qui brille.
        if (entry.SnakeDown && !first.Highlighted && OtherFang(entry) is > 0 and var fang
            && ReadCooldown(fang, entry.FollowCombo, entry.NoAuto, player, target) is { Highlighted: true, Unavailable: false } lit) return lit;
        if (entry.ComboDim) first = DimUnlessCombo(first);
        if (entry.Alternate == 0) return first;

        // Deux actions sur un bouton : la seconde remplace la première dès qu'elle est utilisable.
        var second = ReadCooldown(entry.Alternate, entry.FollowCombo, entry.NoAuto, player, target);
        // Première action non débloquée et masquée : la seconde garde sa place si elle, elle l'est.
        if (entry.HideLocked && first.Unavailable && !second.Unavailable) return second;
        return Usable(second) ? second : first;
    }

    // 2e ou 3e action d'un combo : sombre tant que l'action précédente du combo n'a pas été lancée (ou que le combo est expiré).
    private unsafe State DimUnlessCombo(State state)
    {
        if (state.Unavailable || state.Unusable || state.Id == 0) return state;
        if (!data.GetExcelSheet<ActionRow>().TryGetRow(state.Id, out var row) || row.ActionCombo.RowId == 0) return state;
        var combo = ActionManager.Instance()->Combo;
        var previous = row.ActionCombo.RowId;
        var reached = combo.Timer > 0 && (combo.Action == previous || combo.Action == ActionManager.Instance()->GetAdjustedActionId(previous));
        return reached ? state : state with { Unusable = true };
    }

    private static bool Usable(State state) => !state.Unavailable && !state.Unusable;

    // --- Potions : recharge et nombre en inventaire. La potion suit ton job (force, dextérité, intelligence ou esprit).
    private static unsafe int InventoryCount(uint itemId)
    {
        var inventory = InventoryManager.Instance();
        if (inventory == null) return 0;
        return (int)(inventory->GetInventoryItemCount(itemId, false) + inventory->GetInventoryItemCount(itemId, true));
    }

    // La nourriture (catégorie « Repas ») dont l'inventaire contient le plus d'exemplaires ; qualité supérieure si on en a.
    public unsafe (uint ActionId, string Name)? BestFood()
    {
        var inventory = InventoryManager.Instance();
        var sheet = data.GetExcelSheet<Lumina.Excel.Sheets.Item>();
        if (inventory == null || sheet == null) return null;

        var count = new Dictionary<uint, int>();
        var hq = new HashSet<uint>();
        foreach (var type in new[] { InventoryType.Inventory1, InventoryType.Inventory2, InventoryType.Inventory3, InventoryType.Inventory4 })
        {
            var container = inventory->GetInventoryContainer(type);
            if (container == null) continue;
            for (var i = 0; i < container->Size; i++)
            {
                var slot = container->GetInventorySlot(i);
                if (slot == null || slot->ItemId == 0) continue;
                var id = slot->ItemId >= 1000000 ? slot->ItemId - 1000000 : slot->ItemId;
                if (!sheet.TryGetRow(id, out var row) || row.ItemUICategory.RowId != 46) continue;
                count[id] = count.GetValueOrDefault(id) + (int)slot->Quantity;
                if (slot->Flags.HasFlag(InventoryItem.ItemFlags.HighQuality)) hq.Add(id);
            }
        }

        if (count.Count == 0) return null;
        var best = count.OrderByDescending(c => c.Value).First().Key;
        var name = sheet.GetRow(best).Name.ExtractText();
        return (hq.Contains(best) ? best + 1000000 : best, name);
    }

    private unsafe State ReadItem(Entry entry, IBattleChara player)
    {
        uint id = entry.Id;
        uint icon = 0;
        string name = "Potion";
        if (id == 0)
        {
            (id, icon, name) = PickPotion(player.ClassJob.RowId);
        }
        else if (data.GetExcelSheet<Lumina.Excel.Sheets.Item>().TryGetRow(id, out var row))
        {
            icon = row.Icon;
            name = row.Name.ExtractText();
        }

        if (id == 0) return new State(false, 0, 0, 0, name, Unavailable: true);

        var manager = ActionManager.Instance();
        var total = manager->GetRecastTime(ActionType.Item, id);
        var elapsed = manager->GetRecastTimeElapsed(ActionType.Item, id);
        var remaining = elapsed > 0 ? Math.Max(0, total - elapsed) : 0;
        var count = InventoryCount(id);
        return new State(remaining <= 0, remaining, count, icon, name, Duration: total, HasCharges: true, Unusable: count == 0);
    }

    // Règles de l'icône, dans l'ordre : quand toutes les conditions d'une règle sont vraies, ses effets s'appliquent.
    // Une règle plus bas dans la liste l'emporte sur celles du dessus (pour le même effet).
    public Look Evaluate(Entry entry, State state, float buffLeft, IBattleChara player, IBattleChara? target)
    {
        var lit = entry.GlowActive && entry.Kind != Kind.Cooldown && state.Active;
        if (entry.Rules.Count == 0 && !entry.TrackSweep && !lit) return Look.None;
        var look = new Look();
        if (lit) look.Glow = entry.GlowActiveColor; // une règle peut changer la couleur
        foreach (var rule in entry.Rules)
        {
            if (!rule.Enabled || !rule.If.All(c => Holds(c, entry, state, buffLeft, player, target))) continue;
            foreach (var act in rule.Then)
            {
                switch (act.Type)
                {
                    case ActType.Glow: look.Glow = act.Color; break;
                    case ActType.Blink: look.Blink = true; look.BlinkSpeed = Math.Max(1, act.Speed); break;
                    case ActType.Gray: look.Gray = true; break;
                    case ActType.Fade: look.Fade = act.Alpha; break;
                    case ActType.Pulse: look.Pulse = true; break;
                    case ActType.Hide: look.Show = false; break;
                    case ActType.Show: look.Show = true; break;
                    case ActType.ShowCost: look.Cost = 1; break;
                    case ActType.HideCost: look.Cost = 2; break;
                    case ActType.EffectIcon: look.EffectIcon = true; break;
                    case ActType.EffectSweep: look.EffectSweep = true; break;
                    case ActType.TextColor: look.TextColor = act.Color; break;
                }
            }
        }

        return look;
    }

    public bool Holds(IconCond c, Entry entry, State state, float buffLeft, IBattleChara player, IBattleChara? target)
    {
        bool result;
        switch (c.Type)
        {
            case CondType.Ready: result = state.Active && !state.Unavailable && !state.Unusable && !state.LackMp; break;
            case CondType.Active: result = state.Active; break;
            case CondType.Cooldown: result = !state.Active && state.Remaining > 0; break;
            case CondType.Unavailable: result = state.Unavailable; break;
            case CondType.TimeBelow:
                var left = buffLeft > 0 ? buffLeft : state.Remaining;
                result = left > 0 && left <= c.Seconds;
                break;
            case CondType.NoCharge: result = state.HasCharges && state.Charges == 0; break;
            case CondType.InCombat: result = Plugin.Condition[Dalamud.Game.ClientState.Conditions.ConditionFlag.InCombat]; break;
            case CondType.TargetEnemy: result = target != null && IsEnemy(target); break;
            case CondType.LackMp: result = state.LackMp; break;
            case CondType.OutOfRange: result = state.OutOfRange; break;
            case CondType.EffectActive:
                if (c.EffectId == 0) return false;
                // L'effet suivi sur l'icône respecte « seulement après le remplacement » ; les autres sont lus tels quels.
                var present = c.EffectId == entry.TrackBuff && c.OnTarget == entry.TrackBuffOnTarget && !c.Not
                    ? TrackLeft(entry, player, target) is not null
                    : BuffLeft(c.EffectId, c.OnTarget, player, target) is not null;
                // « Absent » sur la cible : il faut une cible, et pour un débuff une cible ennemie (pas un allié).
                if (c.Not) return c.OnTarget ? target != null && (!IsHarmful(c.EffectId) || IsEnemy(target)) && !present : !present;
                return present;
            default: return false;
        }

        return c.Not ? !result : result;
    }

    // Effet nuisible (débuff) : un de ses regroupements est de catégorie « nuisible ».
    private bool IsHarmful(uint id)
    {
        var sheet = data.GetExcelSheet<StatusRow>();
        var ids = sameName.TryGetValue(id, out var set) ? set : new HashSet<uint> { id };
        return ids.Any(i => sheet.TryGetRow(i, out var row) && row.StatusCategory == 2);
    }

    // Cible ennemie : un monstre hostile (ni joueur, ni allié, ni familier).
    private static bool IsEnemy(IBattleChara target) =>
        target.StatusFlags.HasFlag(Dalamud.Game.ClientState.Objects.Enums.StatusFlags.Hostile)
        || (target is Dalamud.Game.ClientState.Objects.Types.IBattleNpc npc && npc.BattleNpcKind == Dalamud.Game.ClientState.Objects.Enums.BattleNpcSubKind.Combatant);

    // Le jeu a remplacé l'action par une autre qui n'est pas une simple amélioration de niveau (Sans pitié -> Rupture sonique).
    public unsafe bool Replaced(Entry entry)
    {
        if (entry.IsItem || entry.Kind != Kind.Cooldown) return false;
        var manager = ActionManager.Instance();
        var wanted = rootOf.TryGetValue(entry.Id, out var root) ? root : entry.Id;
        var id = manager->GetAdjustedActionId(wanted);
        if (id == wanted) return false;
        var sheet = data.GetExcelSheet<ActionRow>();
        return sheet.TryGetRow(wanted, out var plain) && sheet.TryGetRow(id, out var swapped) && !IsUpgrade(plain, swapped);
    }

    // Temps restant de l effet suivi sur l icône ; avec l option, seulement une fois l action de remplacement lancée.
    public float? TrackLeft(Entry entry, IBattleChara player, IBattleChara? target) => TrackMatch(entry, player, target)?.Left;

    // L effet suivi présent, par ordre de priorité : l effet principal, puis les autres.
    public (uint Id, bool OnTarget, float Left)? TrackMatch(Entry entry, IBattleChara player, IBattleChara? target)
    {
        if (entry.TrackAfterReplacement && Replaced(entry)) return null;
        if (BuffLeft(entry.TrackBuff, entry.TrackBuffOnTarget, player, target) is { } first) return (entry.TrackBuff, entry.TrackBuffOnTarget, first);
        foreach (var extra in entry.ExtraTracks)
            if (BuffLeft(extra.Id, extra.OnTarget, player, target) is { } left) return (extra.Id, extra.OnTarget, left);
        return null;
    }

    // Temps restant d'un effet sur moi ou sur la cible (tes propres effets seulement) ; null s'il est absent.
    public float? BuffLeft(uint id, bool onTarget, IBattleChara player, IBattleChara? target)
    {
        if (id == 0) return null;
        var holder = onTarget ? target : player;
        if (holder == null) return null;

        var ids = sameName.TryGetValue(id, out var group) ? group : new HashSet<uint> { id };
        foreach (var status in holder.StatusList)
        {
            if (!ids.Contains(status.StatusId)) continue;
            if (onTarget && status.SourceId != player.EntityId) continue;
            return Math.Abs(status.RemainingTime);
        }

        return null;
    }

    // --- Lignées d'actions : les versions qui s'améliorent avec le niveau (Ruine, Ruine III...) ne forment qu'une icône.
    private uint lineageJob;
    private uint lineageLevel;
    private readonly Dictionary<uint, uint> rootOf = new();
    private readonly Dictionary<uint, List<uint>> lineageMembers = new();

    // Deux versions de la même action pour le job joué.
    public bool SameLineage(uint a, uint b) =>
        (rootOf.TryGetValue(a, out var x) ? x : a) == (rootOf.TryGetValue(b, out var y) ? y : b);

    // Moine : le jeu échange ces actions sur la même case selon le nombre de chakras (aucune table du jeu ne le dit).
    private static readonly uint[][] ChakraActions =
    {
        new uint[] { 25761, 3547, 36940, 36942 },  // Charge d'acier, Chakra interdit, et leurs méditations
        new uint[] { 25763, 16474, 36941, 36943 }, // Poing hurlant, Illumination, et leurs méditations
    };

    private Dictionary<uint, List<uint>>? basesOf;

    // L'action « other » occupe la case où « id » apparaît sous condition (Cyclone chaotique -> Décimation, Chakra interdit -> Méditation interdite).
    public bool AppearsOn(uint id, uint other)
    {
        if (ChakraActions.Any(f => f.Contains(id) && f.Contains(other))) return true;
        if (basesOf == null)
        {
            basesOf = new();
            foreach (var row in data.GetExcelSheet<Lumina.Excel.Sheets.ActionIndirection>())
            {
                var (action, from) = (row.Name.RowId, row.PreviousComboAction.RowId);
                if (action == 0 || from is 0 or uint.MaxValue || action == from) continue;
                if (!basesOf.TryGetValue(action, out var list)) basesOf[action] = list = new List<uint>();
                list.Add(from);
            }

            basesOf[25782] = new List<uint> { 25781 }; // Kaeshi Namikiri remplace Ogi Namikiri, pas Tsubamegaeshi
        }

        // De proche en proche : Résolution -> Calcination -> Extra À-coup.
        var next = new List<uint> { id };
        for (var step = 0; step < 4 && next.Count > 0; step++)
        {
            next = next.SelectMany(i => basesOf.TryGetValue(i, out var list) ? list : new List<uint>()).ToList();
            if (next.Any(b => SameLineage(b, other))) return true;
        }

        return false;
    }

    // Noms lus à chaque image par les icônes : gardés après la première lecture.
    private readonly Dictionary<uint, string> actionNames = new(), statusNames = new();
    private readonly Dictionary<uint, bool> draws = new();

    private string NameOf(uint id) => data.GetExcelSheet<ActionRow>().TryGetRow(id, out var row) ? NameOf(row) : $"#{id}";

    private string NameOf(ActionRow row) => actionNames.TryGetValue(row.RowId, out var name) ? name : actionNames[row.RowId] = row.Name.ExtractText();

    // Le jeu ne remplace les actions que pour le job joué : les lignées ne se calculent donc que pour lui.
    private unsafe void EnsureLineage(IBattleChara player)
    {
        var job = player.ClassJob.RowId;
        if (lineageJob == job && lineageLevel == player.Level) return;
        lineageJob = job;
        lineageLevel = player.Level;
        rootOf.Clear();
        lineageMembers.Clear();
        comboSteps.Clear();

        var manager = ActionManager.Instance();
        if (manager == null) return;

        var sheet = data.GetExcelSheet<ActionRow>();
        var parent = new Dictionary<uint, uint>();
        uint Find(uint x)
        {
            while (parent.TryGetValue(x, out var up) && up != x) x = up;
            return x;
        }

        foreach (var result in JobActions(job))
        {
            var adjusted = manager->GetAdjustedActionId(result.Id);
            if (adjusted == result.Id) continue;
            if (!sheet.TryGetRow(result.Id, out var from) || !sheet.TryGetRow(adjusted, out var to)) continue;

            // Une vraie amélioration : niveau plus haut, même type et même recharge (pas une action d'enchaînement).
            if (!IsUpgrade(from, to)) continue;

            parent.TryAdd(result.Id, result.Id);
            parent.TryAdd(adjusted, adjusted);
            parent[Find(result.Id)] = Find(adjusted);
        }

        // Remplacements connus dont les noms n'ont rien en commun (Suppuration -> Nécrose) : le jeu ne les montre qu'au niveau requis.
        var english = data.GetExcelSheet<ActionRow>(ClientLanguage.English);
        var jobIds = JobActions(job).Select(r => r.Id).ToList();
        List<uint> IdsNamed(string name) => jobIds.Where(id => english.TryGetRow(id, out var r) && r.Name.ExtractText() == name).ToList();
        foreach (var (oldName, newName) in KnownUpgrades)
        {
            foreach (var oldId in IdsNamed(oldName))
            {
                foreach (var newId in IdsNamed(newName))
                {
                    if (!sheet.TryGetRow(oldId, out var o) || !sheet.TryGetRow(newId, out var n) || n.ClassJobLevel <= o.ClassJobLevel) continue;
                    parent.TryAdd(oldId, oldId);
                    parent.TryAdd(newId, newId);
                    parent[Find(oldId)] = Find(newId);
                }
            }
        }

        // Versions trop hautes pour être vues par le jeu à ton niveau (Invocation d'Ifrit II) :
        // on les rattache à la version de même nom, suivie d'un chiffre romain ou arabe.
        var all = JobActions(job);
        var inLineage = parent.Keys.ToHashSet();
        foreach (var upper in all)
        {
            if (!sheet.TryGetRow(upper.Id, out var to)) continue;
            foreach (var lower in all)
            {
                if (lower.Id == upper.Id || !inLineage.Contains(lower.Id) || !sheet.TryGetRow(lower.Id, out var from)) continue;
                if (!upper.Name.StartsWith(lower.Name + " ", StringComparison.CurrentCulture)) continue;
                var suffix = upper.Name[(lower.Name.Length + 1)..];
                if (!System.Text.RegularExpressions.Regex.IsMatch(suffix, @"^([IVX]+|\d+)$")) continue;
                // Seulement pour les versions que le jeu ne peut pas encore proposer à ce niveau.
                if (to.ClassJobLevel <= player.Level || !IsUpgrade(from, to) || to.Cast100ms != from.Cast100ms) continue;

                parent.TryAdd(upper.Id, upper.Id);
                parent[Find(lower.Id)] = Find(upper.Id);
            }
        }

        foreach (var group in parent.Keys.GroupBy(Find))
        {
            var ordered = group.Where(id => sheet.TryGetRow(id, out _)).OrderBy(id => sheet.GetRow(id).ClassJobLevel).ThenBy(id => id).ToList();
            if (ordered.Count < 2) continue;
            lineageMembers[ordered[0]] = ordered;
            foreach (var id in ordered.Skip(1)) rootOf[id] = ordered[0];
        }
    }

    // Anciennes actions remplacées par une nouvelle de nom différent (noms anglais, vérifiés sur le job au moment du calcul).
    private static readonly (string Old, string New)[] KnownUpgrades =
    {
        // Invocateur
        ("Fester", "Necrotize"), ("Outburst", "Tri-disaster"), ("Summon Bahamut", "Summon Solar Bahamut"),
        // Soigneurs
        ("Aero II", "Dia"), ("Bio II", "Biolysis"),
        // Mage rouge
        ("Scatter", "Impact"),
        // Barde
        ("Heavy Shot", "Burst Shot"), ("Quick Nock", "Ladonsbane"), ("Venomous Bite", "Caustic Bite"), ("Windbite", "Stormbite"),
        // Machiniste
        ("Hot Shot", "Air Anchor"), ("Split Shot", "Heated Split Shot"), ("Slug Shot", "Heated Slug Shot"), ("Clean Shot", "Heated Clean Shot"),
        ("Gauss Round", "Double Check"), ("Ricochet", "Checkmate"),
        // Dragoon
        ("Jump", "High Jump"), ("Doom Spike", "Draconian Fury"),
        // Tanks
        ("Requiescat", "Imperator"), ("Sheltron", "Holy Sheltron"), ("Sentinel", "Guardian"),
        ("Raw Intuition", "Bloodwhetting"), ("Vengeance", "Damnation"), ("Steel Cyclone", "Decimate"),
        ("Edge of Darkness", "Edge of Shadow"), ("Shadow Wall", "Shadowed Vigil"),
        ("Heart of Stone", "Heart of Corundum"), ("Nebula", "Great Nebula"),
        // --- Liste complète des améliorations (noms anglais) : chaque pas d'une lignée est une paire, les chaînes s'enchaînent.
        // Paladin, Guerrier, Chevalier noir, Pistosabreur
        ("Rage of Halone", "Royal Authority"), ("Spirits Within", "Expiacion"),
        ("Inner Beast", "Fell Cleave"), ("Berserk", "Inner Release"),
        ("Blood Weapon", "Delirium"), ("Flood of Darkness", "Flood of Shadow"),
        ("Danger Zone", "Blasting Zone"),
        // Mage blanc
        ("Stone", "Stone II"), ("Stone II", "Stone III"), ("Stone III", "Stone IV"), ("Stone IV", "Glare"), ("Glare", "Glare III"),
        ("Aero", "Aero II"), ("Holy", "Holy III"), ("Medica II", "Medica III"),
        // Érudit
        ("Bio", "Bio II"), ("Ruin", "Broil"), ("Broil", "Broil II"), ("Broil II", "Broil III"), ("Broil III", "Broil IV"),
        ("Art of War", "Art of War II"), ("Succor", "Concitation"),
        // Astromancien
        ("Combust", "Combust II"), ("Combust II", "Combust III"),
        ("Malefic", "Malefic II"), ("Malefic II", "Malefic III"), ("Malefic III", "Malefic IV"), ("Malefic IV", "Fall Malefic"),
        ("Gravity", "Gravity II"), ("Aspected Helios", "Helios Conjunction"),
        // Sage
        ("Physis", "Physis II"), ("Dosis", "Dosis II"), ("Dosis II", "Dosis III"),
        ("Phlegma", "Phlegma II"), ("Phlegma II", "Phlegma III"),
        ("Eukrasian Dosis", "Eukrasian Dosis II"), ("Eukrasian Dosis II", "Eukrasian Dosis III"),
        ("Dyskrasia", "Dyskrasia II"), ("Toxikon", "Toxikon II"), ("Eukrasian Prognosis", "Eukrasian Prognosis II"),
        // Moine
        ("Steel Peak", "Forbidden Chakra"), ("Howling Fist", "Enlightenment"), ("Flint Strike", "Rising Phoenix"),
        ("Tornado Kick", "Phantom Rush"), ("Bootshine", "Leaping Opo"), ("True Strike", "Rising Raptor"),
        ("Snap Punch", "Pouncing Coeurl"), ("Elixir Field", "Elixir Burst"),
        ("Meditation", "Forbidden Meditation"), ("Inspirited Meditation", "Forbidden Meditation"),
        ("Forbidden Meditation", "Enlightened Meditation"),
        // Chevalier dragon
        ("Full Thrust", "Heavens' Thrust"), ("Chaos Thrust", "Chaotic Spring"),
        ("Vorpal Thrust", "Lance Barrage"), ("Disembowel", "Spiral Blow"),
        // Ninja, Samouraï
        ("Assassinate", "Dream Within a Dream"), ("Mug", "Dokumori"), ("Trick Attack", "Kunai's Bane"),
        ("Third Eye", "Tengentsu"), ("Fuga", "Fuko"), ("Hakaze", "Gyofu"),
        // Barde
        ("Straight Shot", "Refulgent Arrow"), ("Quick Nock", "Shadowbite"), ("Shadowbite", "Ladonsbane"), ("Bloodletter", "Heartbreak Shot"),
        // Machiniste
        ("Heat Blast", "Blazing Shot"), ("Rook Autoturret", "Automaton Queen"), ("Rook Overdrive", "Queen Overdrive"), ("Spread Shot", "Scattergun"),
        // Mage noir
        ("Thunder", "Thunder III"), ("Thunder III", "High Thunder"), ("Thunder II", "Thunder IV"), ("Thunder IV", "High Thunder II"),
        ("Fire II", "High Fire II"), ("Blizzard II", "High Blizzard II"),
        // Invocateur
        ("Ruin", "Ruin II"), ("Ruin II", "Ruin III"),
        ("Summon Ruby", "Summon Ifrit"), ("Summon Ifrit", "Summon Ifrit II"),
        ("Summon Topaz", "Summon Titan"), ("Summon Titan", "Summon Titan II"),
        ("Summon Emerald", "Summon Garuda"), ("Summon Garuda", "Summon Garuda II"),
        ("Aethercharge", "Dreadwyrm Trance"), ("Dreadwyrm Trance", "Summon Bahamut"),
        // Mage rouge
        ("Jolt", "Jolt II"), ("Jolt II", "Jolt III"), ("Verthunder", "Verthunder III"), ("Veraero", "Veraero III"),
    };

    // Les 8 cartes de l'Astromancien (Balance, Flèche, Tour, Tronc, Aiguière, Épieu, Roi, Reine), reconnues par leur nom anglais.
    public bool IsCard(uint id) =>
        data.GetExcelSheet<ActionRow>(ClientLanguage.English).TryGetRow(id, out var row)
        && row.Name.ExtractText() is "The Balance" or "The Arrow" or "The Spire" or "The Bole" or "The Ewer" or "The Spear" or "Lord of Crowns" or "Lady of Crowns"
            // Plus les sorts Atout I, II, III et Arcane mineur (pas Tirage).
            or "Play I" or "Play II" or "Play III" or "Minor Arcana";

    private bool IsDraw(uint id) => draws.TryGetValue(id, out var draw) ? draw : draws[id] =
        data.GetExcelSheet<ActionRow>(ClientLanguage.English).TryGetRow(id, out var row)
        && row.Name.ExtractText() is "Astral Draw" or "Umbral Draw";

    private static bool IsUpgrade(ActionRow from, ActionRow to) =>
        to.ClassJobLevel > from.ClassJobLevel && to.Recast100ms == from.Recast100ms && to.ActionCategory.RowId == from.ActionCategory.RowId
        && to.CastType == from.CastType && to.EffectRange == from.EffectRange && to.CanTargetHostile == from.CanTargetHostile;

    // Dans la liste d'ajout : une ligne par lignée, qui en nomme toutes les versions.
    public IEnumerable<SearchResult> Collapse(IEnumerable<SearchResult> results, uint job)
    {
        var player = Plugin.Objects.LocalPlayer;
        if (player == null || player.ClassJob.RowId != job) return results;

        EnsureLineage(player);
        return results
            .Where(r => !rootOf.ContainsKey(r.Id))
            .Select(r => lineageMembers.TryGetValue(r.Id, out var members)
                ? r with { Name = string.Join(" / ", members.Select(NameOf)) }
                : r)
            .ToList();
    }

    // Nom d'une entrée : pour une lignée, toutes ses versions.
    public string EntryName(Entry entry)
    {
        if (entry.IsItem) return entry.Id == 0 ? "Potion de mon job" : data.GetExcelSheet<Lumina.Excel.Sheets.Item>().TryGetRow(entry.Id, out var item) ? item.Name.ExtractText() : $"#{entry.Id}";
        if (entry.Kind != Kind.Cooldown) return data.GetExcelSheet<StatusRow>().TryGetRow(entry.Id, out var status) ? status.Name.ExtractText() : $"#{entry.Id}";

        var id = rootOf.TryGetValue(entry.Id, out var root) ? root : entry.Id;
        var name = lineageMembers.TryGetValue(id, out var members) ? string.Join(" / ", members.Select(NameOf)) : NameOf(id);
        return entry.Alternate == 0 ? name : $"{name}  ou  {NameOf(entry.Alternate)}";
    }

    // Icône de l'effet réellement présent (sa variante selon le niveau ou la synchro), sinon celle de l'effet choisi.
    public uint TrackIcon(Entry entry, IBattleChara player, IBattleChara? target)
    {
        var match = TrackMatch(entry, player, target);
        var trackId = match?.Id ?? entry.TrackBuff;
        var onTarget = match?.OnTarget ?? entry.TrackBuffOnTarget;
        var holder = onTarget ? target : player;
        if (holder != null && trackId != 0)
        {
            var ids = sameName.TryGetValue(trackId, out var group) ? group : new HashSet<uint> { trackId };
            var sheet = data.GetExcelSheet<StatusRow>();
            foreach (var status in holder.StatusList)
            {
                if (!ids.Contains(status.StatusId)) continue;
                if (onTarget && status.SourceId != player.EntityId) continue;
                if (sheet.TryGetRow(status.StatusId, out var row) && row.Icon != 0) return (uint)row.Icon;
            }
        }

        return IconOf(new Entry { Kind = Kind.Buff, Id = trackId });
    }

    // job : celui du groupe, pour une potion (0 : le job joué).
    public uint IconOf(Entry entry, uint job = 0)
    {
        if (entry.IsItem)
        {
            if (entry.Id != 0) return data.GetExcelSheet<Lumina.Excel.Sheets.Item>().TryGetRow(entry.Id, out var itemRow) ? itemRow.Icon : 0u;
            return PickPotion(job != 0 ? job : Plugin.Objects.LocalPlayer?.ClassJob.RowId ?? 0).Icon;
        }

        if (entry.Kind == Kind.Cooldown)
            return data.GetExcelSheet<ActionRow>().TryGetRow(entry.Id, out var action) ? (uint)action.Icon : 0u;
        return data.GetExcelSheet<StatusRow>().TryGetRow(entry.Id, out var status) ? (uint)status.Icon : 0u;
    }

    // Vrai quand le combo en cours est le deuxième de l'icône (combo multicible), et pas le premier.
    public bool OnSecondCombo(Entry entry)
    {
        if (entry.SecondCombo == 0 || !entry.FollowCombo || entry.Kind != Kind.Cooldown || entry.IsItem) return false;
        return !InCombo(entry.Id) && InCombo(entry.SecondCombo);
    }

    // Rôdeur vipère : ses combos ne sont pas reliés dans les données du jeu, qui transforme le bouton à chaque étape.
    // Coups qui laissent chaque combo en cours : monocible, puis de zone.
    private static readonly uint[] ViperSingle = { 34606, 34607, 34608, 34609 };
    private static readonly uint[] ViperArea = { 34614, 34615, 34616, 34617 };

    internal static uint[]? ViperCombo(uint start) => start switch
    {
        34606 or 34607 => ViperSingle,
        34614 or 34615 => ViperArea,
        _ => null,
    };

    // L'autre des deux Crochets (vicieux, frénétiques), 0 pour toute autre action.
    public static uint OtherFang(Entry entry) => entry.Kind != Kind.Cooldown || entry.IsItem ? 0 : entry.Id switch { 35921 => 35922u, 35922 => 35921u, _ => 0u };

    // Celui des deux que l'icône montre.
    public unsafe uint FangShown(Entry entry, uint shown)
    {
        var other = OtherFang(entry);
        return entry.SnakeDown && other != 0 && (shown == other || shown == ActionManager.Instance()->GetAdjustedActionId(other)) ? other : entry.Id;
    }

    // Vrai quand le combo qui part de ce sort est en cours.
    public unsafe bool InCombo(uint start)
    {
        var combo = ActionManager.Instance()->Combo;
        // Bouton déjà transformé par le jeu : son combo est en cours, même si le dernier coup retenu est un autre.
        if (ViperCombo(start) is { } steps) return (combo.Timer > 0 && steps.Contains(combo.Action)) || ActionManager.Instance()->GetAdjustedActionId(start) != start;
        return combo.Timer > 0 && ComboNext(start, combo.Action) != null;
    }

    // Moine : pas de combo dans les données du jeu, mais trois postures. Chaque coup monocible a sa variante de zone dans la même posture.
    private static readonly Dictionary<uint, uint> MonkArea = new()
    {
        [53] = 62, [36945] = 62, [74] = 62,          // opo-opo : Volée de coups, Bond de l'opo-opo, Tacle du dragon -> Frappe / Ombre du Destructeur
        [54] = 16473, [36946] = 16473, [61] = 16473, // raptor : Coup de poing direct, Percée du raptor, Serpents jumeaux -> Furie cardinale
        [56] = 70, [36947] = 70, [66] = 70,          // coeurl : Coup de poing brusque, Plongeon du coeurl, Démolition -> Briseur de rocs
    };

    private static readonly HashSet<uint> MonkAreaHits = new() { 62, 25767, 16473, 70 };
    private long monkAreaUntil;

    // Danseur : les deux coups offerts par le combo ont leur variante de zone, montrée quand le dernier combo joué était celui de zone.
    private static readonly Dictionary<uint, uint> DanceArea = new()
    {
        [15991] = 15995, // Cascade inversée -> Moulin à vent ascendant
        [15992] = 15996, // Fontaine en cascade -> Averse de sang
    };

    private bool danceArea;

    private uint? AreaOf(uint id) =>
        Environment.TickCount64 < monkAreaUntil && MonkArea.TryGetValue(id, out var fist) ? fist
        : danceArea && DanceArea.TryGetValue(id, out var dance) ? dance : null;

    // Dernier coup de posture lancé : de zone ou monocible. Les autres actions (méditation, Blitz...) ne changent rien.
    public void NoteAreaHit(uint action)
    {
        if (MonkAreaHits.Contains(action)) monkAreaUntil = Environment.TickCount64 + 30_000; // durée d'une posture
        else if (MonkArea.ContainsKey(action)) monkAreaUntil = 0;
        else if (action is 15993 or 15994) danceArea = true;   // Moulin à vent, Averse de lames
        else if (action is 15989 or 15990) danceArea = false;  // Cascade, Fontaine
    }

    public bool HasArea(Entry entry) => entry.Kind == Kind.Cooldown && !entry.IsItem && (MonkArea.ContainsKey(entry.Id) || DanceArea.ContainsKey(entry.Id));

    // Vrai quand l'icône montre la variante de zone de son coup.
    public bool OnArea(Entry entry) => entry.FollowCombo && HasArea(entry) && AreaOf(entry.Id) != null;

    // Première action du combo dont ce sort fait partie (lui-même s'il ouvre le combo ou n'en a pas).
    public uint ComboStart(uint id)
    {
        var sheet = data.GetExcelSheet<ActionRow>();
        for (var i = 0; i < 10 && sheet.TryGetRow(id, out var row) && row.ActionCombo.RowId != 0; i++) id = row.ActionCombo.RowId;
        return id;
    }

    // Étape suivante du combo en cours, si elle appartient à la suite qui part de ce sort ; sinon ce sort.
    private uint ComboStep(uint baseId, uint last) => ComboNext(baseId, last) ?? baseId;

    // Demandée à chaque image pour chaque icône : gardée tant que les lignées ne changent pas.
    private readonly Dictionary<(uint Base, uint Last), uint?> comboSteps = new();

    private uint? ComboNext(uint baseId, uint last) =>
        last == 0 ? null : comboSteps.TryGetValue((baseId, last), out var known) ? known : comboSteps[(baseId, last)] = FindNext(baseId, last);

    private uint? FindNext(uint baseId, uint last)
    {
        var queue = new Queue<uint>();
        var seen = new HashSet<uint>();
        queue.Enqueue(baseId);
        while (queue.Count > 0)
        {
            var current = queue.Dequeue();
            if (!seen.Add(current) || !nextInCombo.TryGetValue(current, out var next)) continue;
            // Le jeu peut retenir la version améliorée du sort (Fuko pour Fuga).
            if (current == last || SameLineage(current, last)) return next[0];
            foreach (var id in next) queue.Enqueue(id);
        }

        return null;
    }

    private unsafe State ReadCooldown(uint baseId, bool followCombo, bool noAuto, IBattleChara player, IBattleChara? target)
    {
        var manager = ActionManager.Instance();
        EnsureLineage(player);
        // Une version améliorée enregistrée revient à la version de base si le niveau ne permet plus de l'utiliser.
        var start = rootOf.TryGetValue(baseId, out var root) ? root : baseId;
        var wanted = start;
        if (followCombo && manager->Combo.Timer > 0)
            wanted = ComboStep(wanted, manager->Combo.Action);
        if (followCombo && AreaOf(wanted) is { } area) wanted = area;
        // Combo : si l'action suivante n'est pas débloquée (niveau, synchronisation), on garde l'action de base, sans surbrillance.
        if (wanted != start && data.GetExcelSheet<ActionRow>().TryGetRow(wanted, out var step)
            && (step.ClassJobLevel > player.Level || (step.UnlockLink.RowId != 0 && !Plugin.Unlocks.IsActionUnlocked(step))))
            wanted = start;
        var id = manager->GetAdjustedActionId(wanted);
        // Remplacement automatique du jeu (Flux astral, etc.) : actif par défaut. Si tu le coupes pour cette icône,
        // seules les améliorations de niveau restent automatiques ; le reste se choisit avec « Action de remplacement ».
        if (noAuto && id != wanted && wanted == start
            && data.GetExcelSheet<ActionRow>().TryGetRow(wanted, out var plain) && data.GetExcelSheet<ActionRow>().TryGetRow(id, out var swapped)
            && !IsUpgrade(plain, swapped))
            id = wanted;
        // Atouts (Astrologue) : le jeu les remplace par Tirage astral/ombral quand aucune carte n'est tirée ; on ne le suit pas.
        if (id != wanted && IsDraw(id) && !IsDraw(wanted)) id = wanted;
        // Danseur : les pas restent sur l'icône Smart Dancing.
        if (id != wanted && IsDanceMove(id) && DanceTaken(player)) id = wanted;
        if (!data.GetExcelSheet<ActionRow>().TryGetRow(id, out var row))
            return new State(false, 0, 0, 0, "?");

        // Pas encore appris, ou niveau trop bas (synchronisation comprise) : aucune règle ne s'applique.
        if (row.ClassJobLevel > player.Level
            || (row.UnlockLink.RowId != 0 && !Plugin.Unlocks.IsActionUnlocked(row)))
            return new State(false, 0, 0, row.Icon, NameOf(row), Unavailable: true, Id: id);

        var max = ActionManager.GetMaxCharges(id, player.Level);
        var (total, elapsed) = RealRecast(id, player.Level, manager->GetRecastTime(ActionType.Action, id), manager->GetRecastTimeElapsed(ActionType.Action, id));
        var charges = max > 1 ? Math.Min((int)manager->GetCurrentCharges(id), max) : 0;
        var remaining = elapsed > 0 ? Math.Max(0, total - elapsed) : 0;

        var duration = total;

        if (max > 1 && elapsed > 0)
        {
            var one = ActionManager.GetAdjustedRecastTime(ActionType.Action, id) / 1000f;
            if (one > 0)
            {
                remaining = one - (elapsed % one);
                duration = one;
            }
        }

        // La recharge globale (GCD) ne compte pas comme une indisponibilité.
        var ready = max > 1 ? charges > 0 : remaining <= 0 || total <= 2.6f;
        if (max <= 1 && ready) remaining = 0;

        // Même indication que les pointillés des barres d'action (combos, procs).
        // Recharge globale (groupe 58) : sert au balayage et à l'assombrissement des actions de GCD.
        var gcdRemaining = 0f;
        var gcdDuration = 0f;
        if (max <= 1 && row.CooldownGroup == 58)
        {
            // Une action de GCD pure : sa propre recharge est la recharge globale.
            if (elapsed > 0 && total > elapsed)
            {
                gcdDuration = total;
                gcdRemaining = total - elapsed;
            }

            ready = true;
            remaining = 0;
        }
        else if (row.AdditionalCooldownGroup == 58)
        {
            // Action avec sa propre recharge : on lit la recharge globale à part (l'indice peut être décalé d'un).
            foreach (var group in new[] { 57, 58 })
            {
                var gcd = manager->GetRecastGroupDetail(group);
                if (gcd == null || !Convert.ToBoolean(gcd->IsActive) || gcd->Total <= 0 || gcd->Total > 5) continue;
                gcdDuration = gcd->Total;
                gcdRemaining = Math.Max(0, gcd->Total - gcd->Elapsed);
                break;
            }
        }

        // Coût en mana (type 3 de la feuille des actions, en centaines) ; 0 pour tout le reste = « Tout ».
        var cost = 0;
        var lack = false;
        if (row.PrimaryCostType == 4)
        {
            // Type 4 (Brasier, Brasier de feu du désespoir...) : toute la mana, avec un minimum de valeur x 100.
            cost = -1;
            lack = player.CurrentMp < row.PrimaryCostValue * 100;
        }

        if (row.PrimaryCostType == 3)
        {
            var baseCost = row.PrimaryCostValue * 100;
            var actual = ActionManager.GetActionCost(ActionType.Action, id, 0, 0, 0, 0);

            // « Tout » seulement pour un coût spécial (10000) ; un sort au coût fixe n'affiche jamais « Tout »,
            // même si son coût (doublé ou triplé par l'état du jeu) égale ta mana du moment. Brasier : type 4, vu plus haut.
            var all = baseCost == 0 || baseCost >= 10000 || actual >= 10000;
            if (all)
            {
                cost = -1;
                lack = player.CurrentMp == 0;
            }
            else
            {
                // Coût réel du moment : s'il est réduit ou annulé, le texte disparaît.
                if (actual > 0 && actual < 100) actual *= 100;
                if (actual >= baseCost)
                {
                    cost = actual;
                    lack = player.CurrentMp < actual;
                }
            }
        }

        // Art ténébreux : Flot et Tranchant (d'ombre ou de ténèbres) sont gratuits, on n'affiche plus leur coût.
        if (id is 16466 or 16467 or 16469 or 16470)
        {
            var darkArts = false;
            try { darkArts = Plugin.JobGauges.Get<Dalamud.Game.ClientState.JobGauge.Types.DRKGauge>().HasDarkArts; } catch { darkArts = false; }
            if (darkArts) { cost = 0; lack = false; }
        }

        var highlighted = Convert.ToBoolean(manager->IsActionHighlighted(ActionType.Action, id));

        // Variante de zone du moine : ce n'est pas une étape de combo, la surbrillance du jeu (posture) suffit.
        highlighted |= wanted != start && !MonkAreaHits.Contains(wanted) && !DanceArea.ContainsValue(wanted);

        var outOfRange = IsOutOfRange(row, player, target);

        // Le jeu refuse le sort pour une autre raison que la recharge (ressource, état...) : on l'assombrit.
        // Hors de portée, on interroge sans cible : la portée ne doit pas changer l'assombrissement.
        var status = manager->GetActionStatus(ActionType.Action, id, outOfRange ? 0xE000_0000u : target?.EntityId ?? 0xE000_0000u, false, false);
        var unusable = status != 0;

        // Bloquée seulement par l'incantation en cours (même règle que la barre du jeu : les actions utilisables en cast restent claires).
        var castBlocked = false;
        if (!unusable && player.IsCasting)
            castBlocked = manager->GetActionStatus(ActionType.Action, id, outOfRange ? 0xE000_0000u : target?.EntityId ?? 0xE000_0000u, false, true) != 0;

        return new State(ready, remaining, charges, row.Icon, NameOf(row), highlighted, outOfRange, duration, HasCharges: max > 1, Id: id, Unusable: unusable, GcdRemaining: gcdRemaining, GcdDuration: gcdDuration, MpCost: cost, LackMp: lack, CastBlocked: castBlocked);
    }

    private static bool IsOutOfRange(ActionRow row, IBattleChara player, IBattleChara? target)
    {
        if (target == null || !row.CanTargetHostile || row.Range == 0) return false;

        // -1 = portée de l'arme : 3 m au corps à corps, 25 m à distance.
        var range = row.Range > 0 ? row.Range : player.ClassJob.Value.Role == 3 ? 25 : 3;
        var dx = player.Position.X - target.Position.X;
        var dz = player.Position.Z - target.Position.Z;
        var distance = MathF.Sqrt(dx * dx + dz * dz) - player.HitboxRadius - target.HitboxRadius;
        return distance > range;
    }

    // Tous les numéros d'un même effet : l'icône les suit ensemble.
    internal IEnumerable<uint> SameEffect(uint id) => sameName.TryGetValue(id, out var ids) ? ids : new[] { id };

    private State ReadStatus(Entry entry, IBattleChara player, IBattleChara? target)
    {
        if (!data.GetExcelSheet<StatusRow>().TryGetRow(entry.Id, out var row))
            return new State(false, 0, 0, 0, "?");

        if (!statusNames.TryGetValue(entry.Id, out var name)) statusNames[entry.Id] = name = row.Name.ExtractText();
        var holder = entry.Kind == Kind.Buff ? player : target;
        if (holder != null && sameName.TryGetValue(entry.Id, out var ids))
        {
            foreach (var status in holder.StatusList)
            {
                if (!ids.Contains(status.StatusId)) continue;
                // Sur la cible, on ne suit que ses propres débuffs.
                if (entry.Kind == Kind.Debuff && status.SourceId != player.EntityId) continue;
                // Effet qui s'empile : le nombre de piles s'affiche en bas à droite de l'icône, comme les charges.
                var stacks = row.MaxStacks > 1 ? (int)status.Param : 0;
                return new State(true, Math.Abs(status.RemainingTime), stacks, row.Icon, name, HasCharges: stacks > 0, Most: row.MaxStacks, Id: entry.Id);
            }
        }

        return new State(false, 0, 0, row.Icon, name, Most: row.MaxStacks, Id: entry.Id);
    }
}
