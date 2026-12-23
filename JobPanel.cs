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

// Panneau des jobs : un clic change de job (tenue enregistrée dans le jeu), puis met l'équipement recommandé par le jeu.
// La tenue enregistrée n'est jamais modifiée.
public sealed unsafe class JobPanel : IDisposable
{
    private enum Step { None, Job, Settle, Search, Check }

    private sealed record Job(uint Id, uint Parent, string Name, int Exp);

    private readonly Plugin plugin;
    private IFontHandle? font;
    private List<(string Label, List<Job> Jobs)>? rows;

    private Step step;
    private Job? target;
    private DateTime since;
    private uint[] wanted = Array.Empty<uint>();
    private int changes;
    private string status = string.Empty;

    public JobPanel(Plugin plugin) => this.plugin = plugin;

    private Config Config => plugin.Config;

    public void Toggle()
    {
        Config.JobPanel = !Config.JobPanel;
        plugin.Save();
    }

    // Une ligne par rôle, dans l'ordre du jeu, sans les jobs limités ni les artisans.
    private List<(string Label, List<Job> Jobs)> Rows()
    {
        if (rows != null) return rows;
        var labels = new[] { "Tanks", "Soigneurs", "Mêlée", "Distance", "Mages" };
        var sheet = Plugin.DataManager.GetExcelSheet<Lumina.Excel.Sheets.ClassJob>();
        rows = new List<(string, List<Job>)>();
        for (var i = 0; i < labels.Length; i++)
        {
            var list = plugin.Data.Jobs().Where(j => j.Category == GameData.Categories[i])
                .Select(j => (j.Name, Row: sheet.GetRow(j.Id)))
                .Where(j => !j.Row.IsLimitedJob)
                .OrderBy(j => j.Row.UIPriority)
                .Select(j => new Job(j.Row.RowId, j.Row.ClassJobParent.RowId, j.Name, j.Row.ExpArrayIndex))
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
        if (c[ConditionFlag.BetweenAreas] || c[ConditionFlag.Occupied]) return "Impossible pour le moment";
        return null;
    }

    private void Go(Step next)
    {
        step = next;
        since = DateTime.UtcNow;
    }

    private void Stop(string message)
    {
        status = message;
        step = Step.None;
        Plugin.Log.Information($"Panneau des jobs : {message}");
    }

    private void Click(Job job, uint current)
    {
        if (step != Step.None) return;
        if (Blocked() is { } reason) { status = reason; return; }

        target = job;
        if (current == job.Id)
        {
            status = $"{job.Name} : recherche du meilleur équipement…";
            Go(Step.Settle);
            return;
        }

        var set = Gearset(job);
        if (set < 0) { status = $"{job.Name} : aucune tenue enregistrée dans le jeu"; return; }
        var result = RaptureGearsetModule.Instance()->EquipGearset(set, 0);
        Plugin.Log.Information($"Panneau des jobs : tenue {set + 1} demandée pour {job.Name}, réponse {result}");
        status = $"Passage en {job.Name}…";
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
            case Step.Job:
                // Une tenue de classe de base (sans cristal) laisse sur la classe : c'est accepté aussi.
                if (current == target.Id || (current == target.Parent && GearsetOf(target.Id) < 0)) Go(Step.Settle);
                else if (elapsed > 4) Stop($"{target.Name} : le jeu a refusé le changement");
                break;

            case Step.Settle:
                if (elapsed < 0.8) break;
                status = $"{target.Name} : recherche du meilleur équipement…";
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

        // Même police, même taille et même habillage que la fenêtre des réglages.
        font ??= SettingsWindow.MakeFont(19);
        using var pushed = font.Available ? font.Push() : null;
        Ui.PushStyle();
        ImGuiHelpers.ForceNextWindowMainViewport();
        var open = true;
        if (ImGui.Begin("Jobs###jolieaurasjobs", ref open, ImGuiWindowFlags.AlwaysAutoResize | ImGuiWindowFlags.NoCollapse | ImGuiWindowFlags.NoFocusOnAppearing | ImGuiWindowFlags.NoScrollbar))
            DrawRows(current);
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
            draw.AddText(origin + new Vector2(0, (icon.Y - line) / 2), ImGui.GetColorU32(Ui.Gold), label);
            for (var i = 0; i < jobs.Count; i++)
            {
                var job = jobs[i];
                var at = origin + new Vector2(labelWidth + i * (icon.X + gap), 0);
                ImGui.SetCursorScreenPos(at);
                var clicked = ImGui.InvisibleButton($"##job{job.Id}", cell);
                var over = ImGui.IsItemHovered();
                if (over) hovered = job;

                var level = LevelOf(job);
                var ready = current == job.Id || Gearset(job) >= 0;
                var texture = Plugin.Textures.GetFromGameIcon(new GameIconLookup(62100 + job.Id)).GetWrapOrEmpty();
                draw.AddImage(texture.Handle, at, at + icon, Vector2.Zero, Vector2.One, ImGui.GetColorU32(new Vector4(1, 1, 1, ready ? 1f : 0.25f)));
                if (current == job.Id || (over && ready && step == Step.None))
                    draw.AddRect(at - new Vector2(2 * scale), at + icon + new Vector2(2 * scale), ImGui.GetColorU32(current == job.Id ? Ui.Gold : Ui.Muted), 0, ImDrawFlags.None, 2 * scale);

                var text = level > 0 ? level.ToString() : "-";
                var size = ImGui.CalcTextSize(text);
                draw.AddText(at + new Vector2((icon.X - size.X) / 2, icon.Y + 4 * scale), ImGui.GetColorU32(current == job.Id ? Ui.Gold : ready ? ImGui.GetStyle().Colors[(int)ImGuiCol.Text] : Ui.Muted), text);
                if (clicked) Click(job, current);
            }

            ImGui.SetCursorScreenPos(origin);
            ImGui.Dummy(new Vector2(width, cell.Y));
        }

        ImGui.Separator();
        // Largeur fixe : un message long passe à la ligne au lieu d'élargir la fenêtre.
        var message = hovered != null && step == Step.None && status.Length == 0 ? hovered.Name : status.Length > 0 ? status : "Clic : job + meilleur équipement";
        ImGui.PushTextWrapPos(ImGui.GetCursorPosX() + width);
        ImGui.TextColored(step != Step.None ? Ui.Gold : Ui.Muted, message);
        ImGui.PopTextWrapPos();

        if (hovered != null)
            ImGui.SetTooltip(current == hovered.Id ? $"{hovered.Name} (job actuel)\nClic : remettre le meilleur équipement"
                : Gearset(hovered) >= 0 ? $"{hovered.Name}\nClic : changer de job et mettre le meilleur équipement"
                : $"{hovered.Name}\nAucune tenue enregistrée dans le jeu pour ce job");
    }

    public void Dispose() => font?.Dispose();
}
