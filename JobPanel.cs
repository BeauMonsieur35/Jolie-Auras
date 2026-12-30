using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Game.ClientState.Conditions;
using Dalamud.Interface.ManagedFontAtlas;
using Dalamud.Interface.Textures;
using Dalamud.Interface.Utility;
using FFXIVClientStructs.FFXIV.Client.Game;
using FFXIVClientStructs.FFXIV.Client.Game.UI;
using FFXIVClientStructs.FFXIV.Client.UI.Misc;

namespace JolieAuras;

// Panneau des jobs : un clic change de job (tenue enregistrée dans le jeu, sinon l'arme et le cristal du job), puis met l'équipement recommandé par le jeu.
// La tenue enregistrée n'est jamais modifiée.
public sealed unsafe class JobPanel : IDisposable
{
    private enum Step { None, Arms, Job, Settle, Search, Check }

    private sealed record Job(uint Id, uint Parent, string Name, int Exp, string Short, uint Crystal);

    private readonly Plugin plugin;
    private readonly IFontHandle font = SettingsWindow.MakeFont(20); // demandée dès le lancement
    private List<(string Label, List<Job> Jobs)>? rows;

    private Step step;
    private Job? target;
    private DateTime since;
    private uint[] wanted = Array.Empty<uint>();
    private int changes;

    public JobPanel(Plugin plugin) => this.plugin = plugin;

    private Config Config => plugin.Config;

    public void Toggle()
    {
        bringUp = Config.JobPanel = !Config.JobPanel;
        plugin.Save();
    }

    private bool bringUp; // ouvert d'un clic : la fenêtre devient active, et Échap la referme

    // Une ligne par rôle, dans l'ordre du jeu, sans les jobs limités ni les artisans.
    private List<(string Label, List<Job> Jobs)> Rows()
    {
        if (rows != null) return rows;
        var labels = new[] { "Tanks", "Soigneurs", "Mêlée", "Distance", "Mages" };
        var sheet = Plugin.DataManager.GetExcelSheet<Lumina.Excel.Sheets.ClassJob>();
        // Les catégories du jeu (« GLA PLD ») sont écrites avec les abréviations anglaises.
        var english = Plugin.DataManager.GetExcelSheet<Lumina.Excel.Sheets.ClassJob>(Dalamud.Game.ClientLanguage.English);
        rows = new List<(string, List<Job>)>();
        for (var i = 0; i < labels.Length; i++)
        {
            var list = plugin.Data.Jobs().Where(j => j.Category == GameData.Categories[i])
                .Select(j => (j.Name, Row: sheet.GetRow(j.Id)))
                .Where(j => !j.Row.IsLimitedJob)
                .OrderBy(j => j.Row.UIPriority)
                .Select(j => new Job(j.Row.RowId, j.Row.ClassJobParent.RowId, j.Name, j.Row.ExpArrayIndex, english.GetRow(j.Row.RowId).Abbreviation.ExtractText(), j.Row.ItemSoulCrystal.RowId))
                .ToList();
            rows.Add((labels[i], list));
        }

        return rows;
    }

    // Tenue enregistrée pour ce job : la meilleure en niveau d'objet s'il y en a plusieurs ; sinon celle de sa classe de base.
    private static int Gearset(Job job)
    {
        var found = GearsetOf(job.Id);
        return found >= 0 || job.Parent == job.Id ? found : GearsetOf(job.Parent);
    }

    private static int GearsetOf(uint classJob)
    {
        var module = RaptureGearsetModule.Instance();
        if (module == null) return -1;
        var best = -1;
        var level = -1;
        for (var i = 0; i < module->Entries.Length; i++)
        {
            if (!module->IsValidGearset(i)) continue;
            var set = module->GetGearset(i);
            if (set == null || set->ClassJob != classJob || set->ItemLevel <= level) continue;
            best = i;
            level = set->ItemLevel;
        }

        return best;
    }

    // ---- Sans tenue enregistrée : l'arme et le cristal du job, pris dans l'arsenal ou dans le sac. ----

    private const ushort WeaponSlot = 0, CrystalSlot = 13;
    private static readonly InventoryType[] Bags = { InventoryType.Inventory1, InventoryType.Inventory2, InventoryType.Inventory3, InventoryType.Inventory4 };

    // Ce qui a déjà été demandé au jeu : un refus arrête tout, sans insister.
    private bool weaponAsked, crystalAsked;
    private DateTime nextTry;
    private readonly Dictionary<uint, bool> armed = new();
    private DateTime armedUntil;

    private static uint Worn(ushort slot)
    {
        var manager = InventoryManager.Instance();
        var worn = manager == null ? null : manager->GetInventoryContainer(InventoryType.EquippedItems);
        var item = worn == null ? null : worn->GetInventorySlot(slot);
        return item == null ? 0 : item->ItemId;
    }

    // Niveau d'objet de cette arme pour ce job, ou -1 s'il ne peut pas la porter.
    private static int WeaponLevel(uint id, Job job)
    {
        if (id == 0 || !Plugin.DataManager.GetExcelSheet<Lumina.Excel.Sheets.Item>().TryGetRow(id, out var row)) return -1;
        if (row.EquipSlotCategory.ValueNullable?.MainHand != 1 || row.LevelEquip > LevelOf(job)) return -1;
        var categories = Plugin.DataManager.GetExcelSheet<Lumina.Excel.Sheets.ClassJobCategory>(Dalamud.Game.ClientLanguage.English);
        return categories.TryGetRow(row.ClassJobCategory.RowId, out var category) && category.Name.ExtractText().Split(' ').Contains(job.Short) ? (int)row.LevelItem.RowId : -1;
    }

    // Meilleure place selon la note donnée (négative : objet refusé), dans l'arsenal puis dans le sac.
    private static (InventoryType Bag, ushort Slot, int Score) Best(InventoryType armory, Func<uint, int> score)
    {
        var best = (Bag: armory, Slot: (ushort)0, Score: -1);
        var manager = InventoryManager.Instance();
        if (manager == null) return best;
        foreach (var bag in Bags.Prepend(armory))
        {
            var container = manager->GetInventoryContainer(bag);
            if (container == null || !container->IsLoaded) continue;
            for (var i = 0; i < container->Size; i++)
            {
                var item = container->GetInventorySlot(i);
                if (item == null || item->ItemId == 0) continue;
                var value = score(item->ItemId);
                if (value > best.Score) best = (bag, (ushort)i, value);
            }
        }

        return best;
    }

    private static (InventoryType Bag, ushort Slot, int Score) FindWeapon(Job job) => Best(InventoryType.ArmoryMainHand, id => WeaponLevel(id, job));

    private static (InventoryType Bag, ushort Slot, int Score) FindCrystal(Job job) => Best(InventoryType.ArmorySoulCrystal, id => job.Crystal != 0 && id == job.Crystal ? 1 : -1);

    // Une arme pour ce job est disponible (relu une fois par seconde : le panneau s'affiche à chaque image).
    private bool Armed(Job job)
    {
        if (DateTime.UtcNow > armedUntil)
        {
            armed.Clear();
            armedUntil = DateTime.UtcNow.AddSeconds(1);
        }

        if (!armed.TryGetValue(job.Id, out var ok)) armed[job.Id] = ok = LevelOf(job) > 0 && (WeaponLevel(Worn(WeaponSlot), job) >= 0 || FindWeapon(job).Score >= 0);
        return ok;
    }

    // Faux quand le jeu refuse : sa réponse est immédiate, 0 veut dire accepté.
    private static bool Wear((InventoryType Bag, ushort Slot, int Score) from, ushort slot, string what)
    {
        var result = InventoryManager.Instance()->MoveItemSlot(from.Bag, from.Slot, InventoryType.EquippedItems, slot, true);
        Plugin.Log.Information($"Panneau des jobs : {what} demandé depuis {from.Bag} {from.Slot}, réponse {result}");
        return result == 0;
    }

    // L'arme d'abord, puis le cristal ; un seul objet à la fois, en laissant au jeu le temps de répondre.
    private void Arm(Job job, uint current, double elapsed)
    {
        var weaponWorn = WeaponLevel(Worn(WeaponSlot), job) >= 0;
        if (current == job.Id && weaponWorn) { Go(Step.Settle); return; }
        var crystal = FindCrystal(job);
        // Pas encore de cristal (quête du job non faite) : la classe de base est le mieux possible.
        if (weaponWorn && current == job.Parent && crystal.Score < 0 && Worn(CrystalSlot) != job.Crystal) { Go(Step.Settle); return; }
        if (elapsed > 4) { Stop($"{job.Name} : le jeu a refusé le changement"); return; }
        if (DateTime.UtcNow < nextTry) return;
        nextTry = DateTime.UtcNow.AddSeconds(0.8);
        // Chaque objet n'est demandé qu'une fois ; ensuite on attend seulement que le jeu l'affiche.
        var ok = true;
        if (!weaponWorn && !weaponAsked)
        {
            weaponAsked = true;
            var weapon = FindWeapon(job);
            if (weapon.Score < 0) { Stop($"{job.Name} : aucune arme trouvée dans l'arsenal ou le sac"); return; }
            ok = Wear(weapon, WeaponSlot, "arme");
        }
        else if (weaponWorn && crystal.Score >= 0 && !crystalAsked)
        {
            crystalAsked = true;
            ok = Wear(crystal, CrystalSlot, "cristal");
        }

        if (!ok) Stop($"{job.Name} : le jeu a refusé le changement");
    }

    private static int LevelOf(Job job)
    {
        var state = PlayerState.Instance();
        if (state == null || job.Exp < 0 || job.Exp >= state->ClassJobLevels.Length) return 0;
        return state->ClassJobLevels[job.Exp];
    }

    private static string? Blocked()
    {
        var c = Plugin.Condition;
        if (c[ConditionFlag.InCombat]) return "Impossible en combat";
        if (c[ConditionFlag.Unconscious]) return "Impossible à terre";
        if (c[ConditionFlag.Casting]) return "Impossible pendant une incantation";
        if (c[ConditionFlag.BetweenAreas] || c[ConditionFlag.Occupied] || c[ConditionFlag.OccupiedInEvent] || c[ConditionFlag.OccupiedInQuestEvent] || c[ConditionFlag.Crafting] || c[ConditionFlag.Gathering]) return "Impossible pour le moment";
        return null;
    }

    private void Go(Step next)
    {
        step = next;
        since = DateTime.UtcNow;
    }

    // Rien ne s'affiche dans le panneau : les messages vont seulement dans le journal de Dalamud.
    private static void Note(string message) => Plugin.Log.Information($"Panneau des jobs : {message}");

    private void Stop(string message)
    {
        step = Step.None;
        Note(message);
    }

    private void Click(Job job, uint current)
    {
        if (step != Step.None) return;
        if (Blocked() is { } reason) { Note(reason); return; }

        target = job;
        if (current == job.Id)
        {
            Note($"{job.Name} : recherche du meilleur équipement…");
            Go(Step.Settle);
            return;
        }

        var set = Gearset(job);
        if (set < 0)
        {
            // Aucune tenue enregistrée : on équipe l'arme et le cristal du job.
            if (!Armed(job)) { Note($"{job.Name} : aucune arme trouvée dans l'arsenal ou le sac"); return; }
            Note($"Passage en {job.Name}…");
            weaponAsked = crystalAsked = false;
            nextTry = DateTime.MinValue;
            Go(Step.Arms);
            return;
        }

        var result = RaptureGearsetModule.Instance()->EquipGearset(set, 0);
        Plugin.Log.Information($"Panneau des jobs : tenue {set + 1} demandée pour {job.Name}, réponse {result}");
        if (result < 0) { Stop($"{job.Name} : le jeu a refusé le changement"); return; }
        Note($"Passage en {job.Name}…");
        Go(Step.Job);
    }

    // Avance d'une étape à la fois : le jeu a besoin d'un peu de temps entre le changement de job et l'équipement.
    private void Update(uint current)
    {
        if (step == Step.None || target == null) return;
        var elapsed = (DateTime.UtcNow - since).TotalSeconds;
        var module = RecommendEquipModule.Instance();
        if (module == null) { Stop("Équipement recommandé indisponible"); return; }

        // Le combat commence ou une zone se charge pendant l'opération : on n'équipe plus rien.
        if (step != Step.Check && Blocked() is { } reason && step != Step.Job) { Stop(reason); return; }

        switch (step)
        {
            case Step.Arms:
                Arm(target, current, elapsed);
                break;

            case Step.Job:
                // Une tenue de classe de base (sans cristal) laisse sur la classe : c'est accepté aussi.
                if (current == target.Id || (current == target.Parent && GearsetOf(target.Id) < 0)) Go(Step.Settle);
                else if (elapsed > 2.5) Stop($"{target.Name} : le jeu a refusé le changement");
                break;

            case Step.Settle:
                if (elapsed < 0.8) break;
                Note($"{target.Name} : recherche du meilleur équipement…");
                module->SetupForClassJob((byte)current);
                Go(Step.Search);
                break;

            case Step.Search:
                if (elapsed < 0.4) break;
                if (module->IsUpdating)
                {
                    if (elapsed > 5) Stop($"{target.Name} : le jeu n'a pas proposé d'équipement");
                    break;
                }

                // Le job a changé entre-temps (à la main) : la proposition ne le concerne plus.
                if (module->ClassJob != current) { Stop("Le job a changé, rien n'a été équipé"); break; }
                var ids = new List<uint>();
                changes = 0;
                foreach (var pointer in module->RecommendedItems)
                {
                    var item = pointer.Value;
                    if (item == null || item->ItemId == 0) continue;
                    ids.Add(item->ItemId);
                    if (item->Container != InventoryType.EquippedItems) changes++;
                }

                wanted = ids.ToArray();
                if (wanted.Length == 0) { Stop($"{target.Name} : le jeu n'a pas proposé d'équipement"); break; }
                if (changes == 0) { Stop($"{target.Name} : meilleur équipement déjà mis"); break; }
                module->EquipRecommendedGear();
                Go(Step.Check);
                break;

            case Step.Check:
                var missing = Missing();
                if (missing == 0) Stop($"{target.Name} : meilleur équipement mis ({changes} pièce{(changes > 1 ? "s" : "")} changée{(changes > 1 ? "s" : "")})");
                else if (elapsed > 3) Stop($"{target.Name} : {missing} pièce{(missing > 1 ? "s" : "")} non équipée{(missing > 1 ? "s" : "")}");
                break;
        }
    }

    // Pièces proposées qui ne sont pas portées (deux anneaux identiques comptent bien pour deux).
    private int Missing()
    {
        var manager = InventoryManager.Instance();
        var worn = manager == null ? null : manager->GetInventoryContainer(InventoryType.EquippedItems);
        if (worn == null) return wanted.Length;
        var left = wanted.ToList();
        for (var i = 0; i < worn->Size; i++)
        {
            var item = worn->GetInventorySlot(i);
            if (item != null) left.Remove(item->ItemId);
        }

        return left.Count;
    }

    public void Draw()
    {
        var player = Plugin.Objects.LocalPlayer;
        var current = player?.ClassJob.RowId ?? 0;
        if (player != null) Update(current);
        else if (step != Step.None && (DateTime.UtcNow - since).TotalSeconds > 10) Stop("Changement interrompu");
        if (!Config.JobPanel || player == null) return;

        // Même police, même taille et même habillage que la fenêtre des réglages. Le panneau l'attend : il s'affiche d'un coup, sans changer de taille.
        if (!Fonts.Ready(font)) return;
        using var pushed = Fonts.Push(font, 20 * ImGuiHelpers.GlobalScale);
        Ui.PushStyle();
        ImGuiHelpers.ForceNextWindowMainViewport();
        if (bringUp) { ImGui.SetNextWindowFocus(); bringUp = false; }
        Escape.Watch("###jolieaurasjobs", Toggle);
        var open = true;
        if (ImGui.Begin("###jolieaurasjobs", ref open, ImGuiWindowFlags.AlwaysAutoResize | ImGuiWindowFlags.NoCollapse | ImGuiWindowFlags.NoFocusOnAppearing | ImGuiWindowFlags.NoScrollbar))
        {
            Ui.Strip();
            Ui.PanelTitle("Jobs", SettingsWindow.Mog("mog_grand"));
            DrawRows(current);
        }

        ImGui.End();
        Ui.PopStyle();

        if (open) return;
        Config.JobPanel = false;
        plugin.Save();
    }

    private void DrawRows(uint current)
    {
        var scale = ImGuiHelpers.GlobalScale;
        var icon = new Vector2(MathF.Round(40 * scale));
        var gap = MathF.Round(10 * scale);
        var line = ImGui.GetTextLineHeight();
        var cell = new Vector2(icon.X, icon.Y + 4 * scale + line);
        var all = Rows();
        var labelWidth = all.Max(r => ImGui.CalcTextSize(r.Label).X) + 14 * scale;
        var width = labelWidth + all.Max(r => r.Jobs.Count) * (icon.X + gap) - gap;
        var draw = ImGui.GetWindowDrawList();
        Job? hovered = null;

        foreach (var (label, jobs) in all)
        {
            var origin = ImGui.GetCursorScreenPos();
            Write(origin + new Vector2(0, (icon.Y - line) / 2), ImGui.GetColorU32(Ui.Gold), label);
            for (var i = 0; i < jobs.Count; i++)
            {
                var job = jobs[i];
                var at = origin + new Vector2(labelWidth + i * (icon.X + gap), 0);
                ImGui.SetCursorScreenPos(at);
                var clicked = ImGui.InvisibleButton($"##job{job.Id}", cell);
                var over = ImGui.IsItemHovered();
                if (over) hovered = job;

                var level = LevelOf(job);
                var ready = current == job.Id || Gearset(job) >= 0 || Armed(job);
                var texture = Plugin.Textures.GetFromGameIcon(new GameIconLookup(62100 + job.Id)).GetWrapOrEmpty();
                draw.AddImage(texture.Handle, at, at + icon, Vector2.Zero, Vector2.One, ImGui.GetColorU32(new Vector4(1, 1, 1, ready ? 1f : 0.25f)));
                if (current == job.Id || (over && ready && step == Step.None))
                    Overlay.PlateBorder(at - new Vector2(3 * scale), at + icon + new Vector2(3 * scale), 2 * scale, current == job.Id ? Ui.Gold : Ui.Muted, draw);

                var text = level > 0 ? level.ToString() : "-";
                var size = ImGui.CalcTextSize(text);
                Write(at + new Vector2((icon.X - size.X) / 2, icon.Y + 4 * scale), ImGui.GetColorU32(current == job.Id ? Ui.Gold : ready ? ImGui.GetStyle().Colors[(int)ImGuiCol.Text] : Ui.Muted), text);
                if (clicked) Click(job, current);
            }

            ImGui.SetCursorScreenPos(origin);
            ImGui.Dummy(new Vector2(width, cell.Y));
        }

        var last = ImGui.GetItemRectMin();
        if (hovered != null) ImGui.SetTooltip(hovered.Name);
        if (Config.JobRoll) DrawRoll(last + new Vector2(width - icon.X, MathF.Round((cell.Y - icon.Y) / 2)), icon, current);

        void Write(Vector2 at, uint color, string text)
        {
            for (var ring = Config.JobOutline ? Config.JobOutlineWidth : 0; ring > 0; ring--)
                foreach (var offset in Overlay.Around) draw.AddText(at + offset * ring, ImGui.GetColorU32(Config.JobOutlineColor), text);
            draw.AddText(at, color, text);
        }
    }

    private readonly Random random = new();

    private bool Ready(Job job) => Gearset(job) >= 0 || Armed(job);

    // Jobs que le hasard peut donner : ni l'actuel, ni les exclus, dans les niveaux choisis, et avec de quoi s'équiper.
    private List<Job> Draws(uint current) => Rows().SelectMany(r => r.Jobs)
        .Where(j => j.Id != current && !Config.JobRollSkip.Contains(j.Id) && LevelOf(j) is var level && level >= Config.JobRollMin && level <= Config.JobRollMax && Ready(j))
        .ToList();

    // Le point d'interrogation, en bas à droite (la ligne des mages est plus courte) : clic, un job au hasard ; clic droit, ses réglages.
    private void DrawRoll(Vector2 at, Vector2 size, uint current)
    {
        if (SettingsWindow.Mog("hasard") is not { } image) return;
        var scale = ImGuiHelpers.GlobalScale;
        ImGui.SetCursorScreenPos(at);
        var pressed = ImGui.InvisibleButton("##jobhasard", size);
        var over = ImGui.IsItemHovered();
        var settings = ImGui.IsItemClicked(ImGuiMouseButton.Right);
        var reason = step != Step.None ? "Changement en cours" : Blocked();
        var draw = ImGui.GetWindowDrawList();
        draw.AddImage(image, at, at + size, Vector2.Zero, Vector2.One, ImGui.GetColorU32(new Vector4(1, 1, 1, reason != null ? 0.4f : over ? 1f : 0.8f)));
        if (over || pressed)
        {
            var draws = Draws(current);
            if (over) ImGui.SetTooltip((reason ?? (draws.Count == 0 ? "Aucun job ne correspond à tes réglages" : $"Job au hasard, parmi {draws.Count}")) + "\nClic droit : choisir les jobs et les niveaux");
            if (pressed && reason == null && draws.Count > 0) Click(draws[random.Next(draws.Count)], current);
        }

        if (settings) plugin.Settings.OpenJobRoll();
    }

    public void Dispose() => font.Dispose();
}
