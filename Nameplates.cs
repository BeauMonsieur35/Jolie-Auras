using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Game.Addon.Lifecycle;
using Dalamud.Game.Addon.Lifecycle.AddonArgTypes;
using Dalamud.Game.ClientState.Objects.Enums;
using Dalamud.Game.ClientState.Objects.Types;
using Dalamud.Interface.GameFonts;
using Dalamud.Interface.Textures;
using Dalamud.Interface.Utility;
using FFXIVClientStructs.FFXIV.Client.Game.UI;
using FFXIVClientStructs.FFXIV.Client.UI;
using FFXIVClientStructs.FFXIV.Common.Component.BGCollision;
using ActionManager = FFXIVClientStructs.FFXIV.Client.Game.ActionManager;
using CameraManager = FFXIVClientStructs.FFXIV.Client.Game.Control.CameraManager;
using GameObjectStruct = FFXIVClientStructs.FFXIV.Client.Game.Object.GameObject;
using UIModule = FFXIVClientStructs.FFXIV.Client.UI.UIModule;

namespace JolieAuras;

// L'ordre est enregistré dans la configuration : ajouter à la fin seulement.
public enum PlateRuleType
{
    Aggro, NoAggro, Threat, OtherTank, MyEffect, MyEffectMissing, MyEffectEnding, AnyEffect, HealthBelow,
    Casting, Interruptible, CastOnMe, IsTarget, IsFocus, OutOfRange, OutOfCombat, NameContains,
}

public enum PlateRole { All, Tank, NotTank, Healer, Dps }
public enum PlatePart { Health, Border, Name }

// Règle de couleur : pour chaque partie de la nameplate, la première règle vraie s'applique.
public sealed class PlateRule
{
    public PlateRuleType Type { get; set; }
    public PlateRole Role { get; set; }
    public PlatePart Part { get; set; }
    // Pourcentage ou secondes, selon la condition.
    public float Value { get; set; } = 30;
    // Effet reconnu à son nom (0 : n'importe quel effet posé par moi).
    public uint Id { get; set; }
    public string Text { get; set; } = string.Empty;
    public Vector4 Color { get; set; } = new(0.9f, 0.5f, 0.12f, 1f);
}

// Nameplates des ennemis.
public sealed class NameplateConfig
{
    public bool Enabled { get; set; }
    public bool OnlyInCombat { get; set; }
    public int OffsetY { get; set; }
    // Écarte vers le haut celles qui se chevauchent.
    public bool Stack { get; set; } = true;
    public int StackGap { get; set; } = 4;

    // Barre de vie.
    public int Width { get; set; } = 180;
    public int Height { get; set; } = 16;
    public string Texture { get; set; } = string.Empty;
    public Vector4 Color { get; set; } = new(0.78f, 0.28f, 0.25f, 1f);
    public Vector4 IdleColor { get; set; } = new(0.83f, 0.69f, 0.24f, 1f);
    public Vector4 BackColor { get; set; } = new(0x3B / 255f, 0x3B / 255f, 0x3F / 255f, 0.9f);
    public bool Border { get; set; } = true;
    public int BorderWidth { get; set; } = 1;
    public Vector4 BorderColor { get; set; } = new(0, 0, 0, 1);

    // Cible.
    public int TargetScale { get; set; } = 120;
    public bool TargetBorder { get; set; } = true;
    public int TargetBorderWidth { get; set; } = 2;
    public Vector4 TargetBorderColor { get; set; } = Vector4.One;

    // Textes.
    public bool ShowName { get; set; } = true;
    public bool ShowLevel { get; set; } = true;
    public bool ShowMarker { get; set; } = true;
    public Align NameAlign { get; set; } = Align.Center;
    public CdText Name { get; set; } = new() { Font = Fonts.Expressway, Points = 18 };
    public bool ShowHealth { get; set; } = true;
    // 0 : pourcentage à gauche et valeur à droite, 1 : pourcentage, 2 : valeur, 3 : valeur / maximum.
    public int HealthFormat { get; set; }
    public CdText Health { get; set; } = new() { Font = Fonts.Expressway, Points = 15 };

    // Débuffs, au-dessus du nom.
    public bool ShowEffects { get; set; } = true;
    public bool OnlyMine { get; set; } = true;
    public int EffectSize { get; set; } = 28;
    public int EffectGap { get; set; } = 3;
    public int EffectMax { get; set; } = 6;
    public int EffectX { get; set; }
    public int EffectY { get; set; }
    public bool ShowEffectTime { get; set; } = true;
    public CdText EffectTime { get; set; } = new() { Font = Fonts.Expressway, Points = 16 };
    public int EffectLow { get; set; } = 5;
    public Vector4 EffectLowColor { get; set; } = new(1f, 0.45f, 0.38f, 1f);

    // Incantation, sous la barre de vie.
    public bool ShowCast { get; set; } = true;
    public int CastHeight { get; set; } = 14;
    public int CastGap { get; set; } = 3;
    public Vector4 CastColor { get; set; } = new(0.55f, 0.55f, 0.58f, 1f);
    public Vector4 InterruptColor { get; set; } = new(0.88f, 0.66f, 0.18f, 1f);
    public bool ShowCastIcon { get; set; }
    public bool ShowCastName { get; set; } = true;
    public bool ShowCastTime { get; set; } = true;
    public CdText Cast { get; set; } = new() { Font = Fonts.Expressway, Points = 14 };

    // Distance (en mètres) et transparence (en %).
    public int MaxDistance { get; set; } = 50;
    public bool FadeFar { get; set; } = true;
    // Portée de mes actions (0 : selon le job, 3 m au corps à corps et 25 m à distance).
    public int Range { get; set; }
    public int RangeAlpha { get; set; } = 60;
    public int OtherAlpha { get; set; } = 85;
    public int IdleAlpha { get; set; } = 100;
    // Derrière un mur (0 : masquée).
    public int WallAlpha { get; set; }

    // Nul tant qu'elles n'ont pas été créées : une liste déjà remplie serait doublée au chargement.
    public List<PlateRule>? Rules { get; set; }

    public List<PlateRule> AllRules => Rules ??= new List<PlateRule>
    {
        new() { Type = PlateRuleType.Aggro, Role = PlateRole.NotTank, Color = new Vector4(0.88f, 0.48f, 0.12f, 1f) },
        new() { Type = PlateRuleType.NoAggro, Role = PlateRole.Tank, Color = new Vector4(0.72f, 0.32f, 0.85f, 1f) },
    };
}

public sealed partial class Overlay
{
    // Mémoire d'un ennemi d'une image à l'autre : ce qui coûte cher n'est relu que de temps en temps.
    private sealed class PlateMemory
    {
        public double Seen, WallAt = -1, AttackAt = -1;
        public bool Wall, Attackable;
        public float Alpha, Lift;
    }

    private readonly record struct PlateEffect(uint Icon, float Left, bool Mine);

    // Tout ce qu'une nameplate affiche à cet instant.
    private sealed class Plate
    {
        public ulong Id;
        public Vector2 Foot;
        public string Name = string.Empty;
        public int Level;
        public uint Marker;
        public float Hp, MaxHp, Shield, Distance, Alpha = 1, Scale = 1, Lift;
        public bool IsTarget, InCombat;
        public Vector4 Color, BorderColor, NameColor;
        public float BorderWidth;
        public List<PlateEffect> Effects = new();
        public (string Name, uint Icon, float Now, float Total, bool Interruptible)? Cast;
        public Vector2 Min, Max;
    }

    private readonly Dictionary<ulong, PlateMemory> plateMemory = new();
    // Ennemis dont la nameplate du jeu est remplacée, et instant du dernier dessin.
    private readonly HashSet<nint> plateOwners = new();
    private double platesAt = -10;
    private readonly byte?[] plateAlpha = new byte?[64];

    private void StartNameplates()
    {
        Plugin.AddonLifecycle.RegisterListener(AddonEvent.PreDraw, "NamePlate", HideGamePlates);
        Plugin.AddonLifecycle.RegisterListener(AddonEvent.PreFinalize, "NamePlate", ForgetGamePlates);
    }

    private void StopNameplates()
    {
        Plugin.AddonLifecycle.UnregisterListener(HideGamePlates);
        Plugin.AddonLifecycle.UnregisterListener(ForgetGamePlates);
        plateOwners.Clear();
        RestoreGamePlates();
    }

    private void ForgetGamePlates(AddonEvent type, AddonArgs args) => Array.Clear(plateAlpha);

    // La nameplate du jeu devient transparente, sans être retirée : elle garde son clic pour cibler.
    private unsafe void HideGamePlates(AddonEvent type, AddonArgs args)
    {
        var addon = (AddonNamePlate*)args.Addon.Address;
        var ui = UIModule.Instance();
        if (addon == null || addon->NamePlateObjectArray == null || ui == null) return;
        var module = ui->GetUI3DModule();
        if (module == null) return;

        Span<bool> ours = stackalloc bool[plateAlpha.Length];
        var slots = Math.Min(plateAlpha.Length, AddonNamePlate.NumNamePlateObjects);
        // Interface cachée, cinématique, option coupée : celles du jeu reviennent.
        if (Config.Nameplates.Enabled && ImGui.GetTime() - platesAt < 0.3)
        {
            var infos = module->NamePlateObjectInfoPointers;
            var count = Math.Min(infos.Length, module->NamePlateObjectInfoCount);
            for (var i = 0; i < count; i++)
            {
                var info = infos[i].Value;
                if (info == null || info->GameObject == null || info->NamePlateIndex >= slots) continue;
                if (plateOwners.Contains((nint)info->GameObject)) ours[info->NamePlateIndex] = true;
            }
        }

        for (var i = 0; i < slots; i++)
        {
            var root = addon->NamePlateObjectArray[i].RootComponentNode;
            if (root == null) continue;
            var node = &root->AtkResNode;
            if (ours[i])
            {
                plateAlpha[i] ??= node->Color.A;
                node->SetAlpha(0);
            }
            else if (plateAlpha[i] is { } before)
            {
                node->SetAlpha(before == 0 ? (byte)255 : before);
                plateAlpha[i] = null;
            }
        }
    }

    private unsafe void RestoreGamePlates()
    {
        var addon = (AddonNamePlate*)Plugin.GameGui.GetAddonByName("NamePlate").Address;
        if (addon == null || addon->NamePlateObjectArray == null) return;
        for (var i = 0; i < Math.Min(plateAlpha.Length, AddonNamePlate.NumNamePlateObjects); i++)
        {
            if (plateAlpha[i] is not { } before) continue;
            var root = addon->NamePlateObjectArray[i].RootComponentNode;
            if (root != null) root->AtkResNode.SetAlpha(before == 0 ? (byte)255 : before);
            plateAlpha[i] = null;
        }
    }

    private void DrawNameplates(IBattleChara player, List<(Vector2 Min, Vector2 Max)> covers)
    {
        var config = Config.Nameplates;
        plateOwners.Clear();
        if (!config.Enabled) { plateMemory.Clear(); return; }

        var time = ImGui.GetTime();
        platesAt = time;
        var plates = ReadPlates(config, player, time);
        // Réglages ouverts sans ennemi autour : un exemple, pour voir ce qu'on change.
        if (plates.Count == 0 && !Config.Locked) plates.Add(SamplePlate(config, player));

        var scale = ImGuiHelpers.GlobalScale;
        foreach (var plate in plates) Measure(config, plate, scale);
        if (config.Stack) Unstack(config, plates, scale);
        foreach (var gone in plateMemory.Where(m => time - m.Value.Seen > 2).Select(m => m.Key).ToList()) plateMemory.Remove(gone);
        if (plates.Count == 0) return;

        var viewport = ImGui.GetMainViewport();
        ImGuiHelpers.ForceNextWindowMainViewport();
        ImGui.SetNextWindowPos(viewport.Pos, ImGuiCond.Always);
        ImGui.SetNextWindowSize(viewport.Size, ImGuiCond.Always);
        ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, Vector2.Zero);
        if (ImGui.Begin("##jolienameplates", ImGuiWindowFlags.NoDecoration | ImGuiWindowFlags.NoBackground | ImGuiWindowFlags.NoInputs | ImGuiWindowFlags.NoSavedSettings | ImGuiWindowFlags.NoFocusOnAppearing | ImGuiWindowFlags.NoNav | ImGuiWindowFlags.NoMove | ImGuiWindowFlags.NoBringToFrontOnFocus))
        {
            // Les plus lointaines d'abord, la cible en dernier : elle passe devant.
            foreach (var plate in plates.OrderBy(p => p.IsTarget).ThenByDescending(p => p.Distance))
            {
                var up = new Vector2(0, plate.Lift);
                Vector2 min = plate.Min - up, max = plate.Max - up;
                if (plate.Alpha < 0.02f || covers.Any(c => min.X < c.Max.X && max.X > c.Min.X && min.Y < c.Max.Y && max.Y > c.Min.Y)) continue;
                ImGui.PushStyleVar(ImGuiStyleVar.Alpha, plate.Alpha);
                DrawPlate(config, plate, scale);
                ImGui.PopStyleVar();
            }
        }

        ImGui.End();
        ImGui.PopStyleVar();
    }

    private unsafe List<Plate> ReadPlates(NameplateConfig config, IBattleChara player, double time)
    {
        var plates = new List<Plate>();
        // En JcJ, on laisse l'affichage du jeu.
        if (Plugin.ClientState.IsPvP) return plates;

        var threat = new Dictionary<uint, int>();
        var state = UIState.Instance();
        if (state != null)
            for (var i = 0; i < Math.Min(state->Hater.HaterCount, state->Hater.Haters.Length); i++)
                threat[state->Hater.Haters[i].EntityId] = state->Hater.Haters[i].Enmity;

        var target = Plugin.Targets.Target?.GameObjectId ?? 0;
        var focus = Plugin.Targets.FocusTarget?.GameObjectId ?? 0;
        var role = player.ClassJob.Value.Role; // 1 tank, 2 corps à corps, 3 distance, 4 soigneur
        var range = config.Range > 0 ? config.Range : role is 1 or 2 ? 3 : 25;
        var actions = ActionManager.Instance();
        var step = Math.Clamp(ImGui.GetIO().DeltaTime * 10, 0, 1);

        foreach (var thing in Plugin.Objects)
        {
            if (thing is not IBattleNpc npc || npc.BattleNpcKind is not (BattleNpcSubKind.Combatant or BattleNpcSubKind.BNpcPart)) continue;
            if (npc.IsDead || npc.CurrentHp == 0 || !npc.IsTargetable || npc.Address == nint.Zero) continue;
            var id = npc.GameObjectId;
            if (!plateMemory.TryGetValue(id, out var memory)) plateMemory[id] = memory = new PlateMemory();
            memory.Seen = time;

            var raw = (GameObjectStruct*)npc.Address;
            // Attaquable (action 7 : attaque automatique) : écarte les alliés que le jeu range avec les ennemis.
            if (time - memory.AttackAt > 1)
            {
                memory.AttackAt = time;
                memory.Attackable = actions != null && ActionManager.CanUseActionOnTarget(7, raw);
            }

            if (!memory.Attackable) continue;
            plateOwners.Add(npc.Address);

            var hated = threat.TryGetValue(npc.EntityId, out var enmity);
            var fighting = hated || npc.StatusFlags.HasFlag(StatusFlags.InCombat);
            var isTarget = id == target;
            if (config.OnlyInCombat && !fighting && !isTarget) continue;

            var away = MathF.Max(0, new Vector2(player.Position.X - npc.Position.X, player.Position.Z - npc.Position.Z).Length() - player.HitboxRadius - npc.HitboxRadius);
            if (away > config.MaxDistance && !isTarget) continue;

            FFXIVClientStructs.FFXIV.Common.Math.Vector3 spot = default;
            raw->GetNamePlateWorldPosition(&spot);
            Vector3 world = spot;
            if (world == Vector3.Zero) world = npc.Position + new Vector3(0, raw->GetHeight() + 0.4f, 0);
            if (!Plugin.GameGui.WorldToScreen(world, out var foot)) { memory.Alpha = 0; continue; }

            if (time - memory.WallAt > 0.15)
            {
                memory.WallAt = time;
                memory.Wall = !isTarget && BehindWall(world) && BehindWall(npc.Position + new Vector3(0, MathF.Max(0.5f, raw->GetHeight() / 2), 0));
            }

            var outOfRange = away > range;
            var alpha = 1f;
            if (!isTarget)
            {
                if (target != 0) alpha *= config.OtherAlpha / 100f;
                if (!fighting) alpha *= config.IdleAlpha / 100f;
                if (memory.Wall) alpha *= config.WallAlpha / 100f;
                // Les derniers 20 % avant la distance maximale : disparition progressive.
                if (config.FadeFar && config.MaxDistance > 0) alpha *= Math.Clamp((config.MaxDistance - away) / (config.MaxDistance * 0.2f), 0, 1);
            }

            if (outOfRange) alpha *= config.RangeAlpha / 100f;
            memory.Alpha += (alpha - memory.Alpha) * step;
            if (memory.Alpha < 0.02f) continue;

            var plate = new Plate
            {
                Id = id,
                Foot = foot,
                Name = npc.Name.TextValue,
                Level = npc.Level,
                Marker = raw->NamePlateIconId,
                Hp = npc.CurrentHp,
                MaxHp = MathF.Max(1, npc.MaxHp),
                Shield = npc.ShieldPercentage / 100f,
                Distance = away,
                Alpha = memory.Alpha,
                Scale = isTarget ? config.TargetScale / 100f : 1,
                IsTarget = isTarget,
                InCombat = fighting,
            };
            if (npc.IsCasting && npc.TotalCastTime > 0)
            {
                var (name, icon) = CastLook(new Cast((byte)npc.CastActionType, npc.CastActionId, 0, 0, 0));
                plate.Cast = (name.Length > 0 ? name : "Incantation", icon, npc.CurrentCastTime, npc.TotalCastTime, npc.IsCastInterruptible);
            }

            ReadEffects(config, plate, npc, player);
            // Aggro : 100 % d'inimitié ; à défaut de liste (ennemi hors groupe), celui qu'il vise.
            var aggro = hated ? enmity >= 100 : fighting && npc.TargetObjectId == player.GameObjectId;
            ColorPlate(config, plate, rule => rule.Type switch
            {
                PlateRuleType.Aggro => aggro,
                PlateRuleType.NoAggro => fighting && !aggro,
                PlateRuleType.Threat => hated && enmity >= rule.Value,
                PlateRuleType.OtherTank => !aggro && npc.TargetObject is IBattleChara other && other.GameObjectId != player.GameObjectId && other.ClassJob.RowId != 0 && other.ClassJob.Value.Role == 1,
                PlateRuleType.MyEffect => PlateEffectLeft(npc, player, rule.Id, true) != null,
                PlateRuleType.MyEffectMissing => PlateEffectLeft(npc, player, rule.Id, true) == null,
                PlateRuleType.MyEffectEnding => PlateEffectLeft(npc, player, rule.Id, true) is { } left && left > 0 && left <= rule.Value,
                PlateRuleType.AnyEffect => PlateEffectLeft(npc, player, rule.Id, false) != null,
                PlateRuleType.HealthBelow => plate.Hp / plate.MaxHp * 100 <= rule.Value,
                PlateRuleType.Casting => plate.Cast != null,
                PlateRuleType.Interruptible => plate.Cast is { Interruptible: true },
                PlateRuleType.CastOnMe => plate.Cast != null && npc.CastTargetObjectId == player.GameObjectId,
                PlateRuleType.IsTarget => isTarget,
                PlateRuleType.IsFocus => id == focus,
                PlateRuleType.OutOfRange => outOfRange,
                PlateRuleType.OutOfCombat => !fighting,
                PlateRuleType.NameContains => rule.Text.Trim().Length > 0 && GameData.Found(plate.Name, rule.Text),
                _ => false,
            }, role);
            plates.Add(plate);
        }

        return plates;
    }

    // Couleurs de base, puis première règle vraie pour chaque partie.
    private static void ColorPlate(NameplateConfig config, Plate plate, Func<PlateRule, bool> holds, byte role)
    {
        plate.Color = plate.InCombat ? config.Color : config.IdleColor;
        plate.NameColor = config.Name.Color;
        var marked = plate.IsTarget && config.TargetBorder;
        plate.BorderColor = marked ? config.TargetBorderColor : config.BorderColor;
        plate.BorderWidth = marked ? config.TargetBorderWidth : config.Border ? config.BorderWidth : 0;

        bool bar = false, border = false, name = false;
        foreach (var rule in config.AllRules)
        {
            if (rule.Part switch { PlatePart.Health => bar, PlatePart.Border => border, _ => name }) continue;
            var mine = rule.Role switch { PlateRole.Tank => role == 1, PlateRole.NotTank => role != 1, PlateRole.Healer => role == 4, PlateRole.Dps => role is 2 or 3, _ => true };
            if (!mine || !holds(rule)) continue;
            switch (rule.Part)
            {
                case PlatePart.Health: plate.Color = rule.Color; bar = true; break;
                case PlatePart.Border: plate.BorderColor = rule.Color; plate.BorderWidth = MathF.Max(plate.BorderWidth, MathF.Max(1, config.BorderWidth)); border = true; break;
                default: plate.NameColor = rule.Color; name = true; break;
            }
        }
    }

    // Posé par moi, ou par mon familier.
    private static bool FromMe(uint source, IBattleChara player) =>
        source == player.EntityId || (source is not (0 or 0xE0000000) && Plugin.Objects.SearchByEntityId(source)?.OwnerId == player.EntityId);

    private static bool Harmful(uint id) =>
        Plugin.DataManager.GetExcelSheet<Lumina.Excel.Sheets.Status>().TryGetRow(id, out var row) && row.StatusCategory == 2;

    // Temps restant de l'effet cherché, ou nul s'il est absent (id 0 : n'importe quel débuff).
    private static float? PlateEffectLeft(IBattleChara npc, IBattleChara player, uint id, bool mine)
    {
        var name = id != 0 ? StatusName(id) : string.Empty;
        float? best = null;
        foreach (var status in npc.StatusList)
        {
            if (status.StatusId == 0 || (mine && !FromMe(status.SourceId, player))) continue;
            if (id == 0 ? !Harmful(status.StatusId) : status.StatusId != id && (name.Length == 0 || StatusName(status.StatusId) != name)) continue;
            var left = MathF.Abs(status.RemainingTime);
            // Plusieurs effets : c'est le premier à finir qui compte.
            if (best == null || left < best) best = left;
        }

        return best;
    }

    private static void ReadEffects(NameplateConfig config, Plate plate, IBattleChara npc, IBattleChara player)
    {
        if (!config.ShowEffects) return;
        var sheet = Plugin.DataManager.GetExcelSheet<Lumina.Excel.Sheets.Status>();
        foreach (var status in npc.StatusList)
        {
            if (status.StatusId == 0 || !sheet.TryGetRow(status.StatusId, out var row) || row.StatusCategory != 2 || row.Icon == 0) continue;
            var mine = FromMe(status.SourceId, player);
            if (config.OnlyMine && !mine) continue;
            // Effet à charges : l'icône du jeu qui porte leur nombre.
            var stacks = row.MaxStacks > 1 ? Math.Clamp((int)status.Param, 1, row.MaxStacks) - 1 : 0;
            plate.Effects.Add(new PlateEffect(row.Icon + (uint)stacks, MathF.Abs(status.RemainingTime), mine));
        }

        // Les miens d'abord, puis ceux qui finissent le plus tôt ; sans durée, à la fin.
        plate.Effects = plate.Effects.OrderByDescending(e => e.Mine).ThenBy(e => e.Left <= 0).ThenBy(e => e.Left).Take(Math.Clamp(config.EffectMax, 1, 20)).ToList();
    }

    // Vrai quand le décor se trouve entre la caméra et ce point.
    private static unsafe bool BehindWall(Vector3 point)
    {
        var cameras = CameraManager.Instance();
        if (cameras == null) return false;
        var camera = cameras->GetActiveCamera();
        if (camera == null) return false;
        Vector3 eye = camera->SceneCamera.Position;
        var way = point - eye;
        var length = way.Length();
        return length > 1 && BGCollisionModule.RaycastMaterialFilter(eye, way / length, out _, length - 0.5f);
    }

    private static Plate SamplePlate(NameplateConfig config, IBattleChara player)
    {
        var viewport = ImGui.GetMainViewport();
        var plate = new Plate
        {
            Foot = viewport.Pos + new Vector2(viewport.Size.X / 2, viewport.Size.Y * 0.3f),
            Name = "Ennemi d'exemple", Level = player.Level, Hp = 54000, MaxHp = 100000, IsTarget = true, InCombat = true, Scale = config.TargetScale / 100f,
            Cast = ("Incantation", 0, (float)(ImGui.GetTime() % 3), 3, true),
        };
        if (config.ShowEffects)
            foreach (var (id, left) in new[] { (1200u, 18f), (1201u, 4f) })
                if (Plugin.DataManager.GetExcelSheet<Lumina.Excel.Sheets.Status>().TryGetRow(id, out var row) && row.Icon != 0) plate.Effects.Add(new PlateEffect(row.Icon, left, true));
        ColorPlate(config, plate, _ => false, 0);
        return plate;
    }

    // Place occupée, du haut des débuffs au bas de l'incantation : sert aux chevauchements.
    private static void Measure(NameplateConfig config, Plate plate, float global)
    {
        var scale = global * plate.Scale;
        var width = config.Width * scale;
        var top = config.Height * scale;
        if (config.ShowName) top += config.Name.Points * plate.Scale + 2 * scale;
        if (plate.Effects.Count > 0) top += config.EffectSize * 4 / 3f * scale + 3 * scale;
        var low = config.ShowCast && plate.Cast != null ? (config.CastGap + config.CastHeight) * scale : 0;
        plate.Foot.Y -= config.OffsetY * global;
        plate.Min = new Vector2(plate.Foot.X - width / 2, plate.Foot.Y - top);
        plate.Max = new Vector2(plate.Foot.X + width / 2, plate.Foot.Y + low);
    }

    private void Unstack(NameplateConfig config, List<Plate> plates, float global)
    {
        var gap = config.StackGap * global;
        var step = Math.Clamp(ImGui.GetIO().DeltaTime * 12, 0, 1);
        var placed = new List<(Vector2 Min, Vector2 Max)>();
        // La cible garde sa place, puis les plus proches ; les autres montent.
        foreach (var plate in plates.OrderByDescending(p => p.IsTarget).ThenBy(p => p.Distance))
        {
            var lift = 0f;
            for (var tries = 0; tries < 12; tries++)
            {
                float top = plate.Min.Y - lift, low = plate.Max.Y - lift;
                var hit = placed.Where(o => plate.Min.X < o.Max.X && plate.Max.X > o.Min.X && top < o.Max.Y + gap && low > o.Min.Y - gap).Select(o => (float?)o.Min.Y).Min();
                if (hit is not { } edge) break;
                lift += low - (edge - gap) + 0.5f;
            }

            placed.Add((plate.Min - new Vector2(0, lift), plate.Max - new Vector2(0, lift)));
            if (!plateMemory.TryGetValue(plate.Id, out var memory)) { plate.Lift = lift; continue; }
            // Glissement en douceur, sinon elles sauteraient à chaque pas.
            memory.Lift += (lift - memory.Lift) * step;
            plate.Lift = memory.Lift;
        }
    }

    private void DrawPlate(NameplateConfig config, Plate plate, float global)
    {
        var draw = ImGui.GetWindowDrawList();
        var scale = global * plate.Scale;
        var size = new Vector2(MathF.Round(config.Width * scale), MathF.Max(2, MathF.Round(config.Height * scale)));
        var min = new Vector2(MathF.Round(plate.Foot.X - size.X / 2), MathF.Round(plate.Foot.Y - plate.Lift - size.Y));
        var max = min + size;
        var pad = 4 * scale;

        // Vie, puis bouclier par-dessus.
        var life = Math.Clamp(plate.Hp / plate.MaxHp, 0, 1);
        draw.AddRectFilled(min, max, ImGui.GetColorU32(config.BackColor));
        PlateFill(config.Texture, min, max, life, plate.Color);
        if (plate.Shield > 0)
        {
            var from = MathF.Min(life, 1 - MathF.Min(1, plate.Shield));
            draw.AddRectFilled(new Vector2(min.X + size.X * from, min.Y), new Vector2(min.X + size.X * MathF.Min(1, from + plate.Shield), max.Y), ImGui.GetColorU32(new Vector4(1, 1, 1, 0.35f)));
        }

        PlateBorder(min, max, plate.BorderWidth * global, plate.BorderColor);

        if (config.ShowHealth)
        {
            var percent = $"{MathF.Ceiling(life * 100):0} %";
            var value = PlateNumber(plate.Hp);
            if (config.HealthFormat == 0)
            {
                PlateText(config.Health, percent, min, size, pad, Align.Start, plate.Scale, config.Health.Color);
                PlateText(config.Health, value, min, size, pad, Align.End, plate.Scale, config.Health.Color);
            }
            else PlateText(config.Health, config.HealthFormat switch { 1 => percent, 2 => value, _ => $"{value} / {PlateNumber(plate.MaxHp)}" }, min, size, pad, Align.Center, plate.Scale, config.Health.Color);
        }

        var top = min.Y;
        if (config.ShowName)
        {
            var text = config.ShowLevel && plate.Level > 0 ? $"Niv. {plate.Level} {plate.Name}" : plate.Name;
            var line = config.Name.Points * plate.Scale + 2 * scale;
            top -= line;
            var (left, wide) = PlateText(config.Name, text, new Vector2(min.X, top), new Vector2(size.X, line), 0, config.NameAlign, plate.Scale, plate.NameColor);
            if (config.ShowMarker && plate.Marker != 0)
            {
                // Icône de quête ou marque posée sur l'ennemi, avant son nom.
                var side = line * 1.4f;
                var at = new Vector2(left - side - 2 * scale, top + (line - side) / 2 + config.Name.Y);
                draw.AddImage(Plugin.Textures.GetFromGameIcon(new GameIconLookup(plate.Marker)).GetWrapOrEmpty().Handle, at, at + new Vector2(side), Vector2.Zero, Vector2.One, ImGui.GetColorU32(Vector4.One));
            }
        }

        if (plate.Effects.Count > 0)
        {
            var gap = config.EffectGap * scale;
            // Icônes d'effet du jeu : trois quarts de large.
            var icon = new Vector2(config.EffectSize * scale, config.EffectSize * 4 / 3f * scale);
            var at = new Vector2((min.X + max.X - icon.X * plate.Effects.Count - gap * (plate.Effects.Count - 1)) / 2 + config.EffectX * global, top - icon.Y - 3 * scale + config.EffectY * global);
            foreach (var effect in plate.Effects)
            {
                draw.AddImage(Plugin.Textures.GetFromGameIcon(new GameIconLookup(effect.Icon)).GetWrapOrEmpty().Handle, at, at + icon, Vector2.Zero, Vector2.One, ImGui.GetColorU32(Vector4.One));
                if (config.ShowEffectTime && effect.Left > 0)
                    PlateText(config.EffectTime, effect.Left >= 60 ? $"{MathF.Floor(effect.Left / 60):0}m" : $"{MathF.Ceiling(effect.Left):0}", at, icon, 0, Align.Center, plate.Scale,
                        effect.Left <= config.EffectLow ? config.EffectLowColor : config.EffectTime.Color);
                at.X += icon.X + gap;
            }
        }

        if (!config.ShowCast || plate.Cast is not { } cast) return;
        var castMin = new Vector2(min.X, max.Y + MathF.Round(config.CastGap * scale));
        var castSize = new Vector2(size.X, MathF.Max(2, MathF.Round(config.CastHeight * scale)));
        var castMax = castMin + castSize;
        draw.AddRectFilled(castMin, castMax, ImGui.GetColorU32(config.BackColor));
        PlateFill(config.Texture, castMin, castMax, Math.Clamp(cast.Now / cast.Total, 0, 1), cast.Interruptible ? config.InterruptColor : config.CastColor);
        if (config.Border) PlateBorder(castMin, castMax, config.BorderWidth * global, config.BorderColor);
        if (config.ShowCastIcon && cast.Icon != 0)
        {
            var side = castSize.Y + size.Y + castMin.Y - max.Y;
            var at = new Vector2(min.X - side - 3 * scale, min.Y);
            draw.AddImage(Plugin.Textures.GetFromGameIcon(new GameIconLookup(cast.Icon)).GetWrapOrEmpty().Handle, at, at + new Vector2(side), new Vector2(0.07f), new Vector2(0.93f), ImGui.GetColorU32(Vector4.One));
            if (config.Border) PlateBorder(at, at + new Vector2(side), config.BorderWidth * global, config.BorderColor);
        }

        var room = castSize.X - pad * 2;
        if (config.ShowCastTime)
            room -= PlateText(config.Cast, MathF.Max(0, cast.Total - cast.Now).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture).Replace('.', ','), castMin, castSize, pad, Align.End, plate.Scale, config.Cast.Color).Width + pad;
        if (config.ShowCastName) PlateText(config.Cast, cast.Name, castMin, castSize, pad, Align.Start, plate.Scale, config.Cast.Color, room);
    }

    private static void PlateFill(string name, Vector2 min, Vector2 max, float part, Vector4 color)
    {
        if (part <= 0) return;
        var end = new Vector2(min.X + (max.X - min.X) * part, max.Y);
        if (name.Length > 0 && BarsOverlay.BarTexture(name) is { } texture) ImGui.GetWindowDrawList().AddImage(texture.Handle, min, end, Vector2.Zero, new Vector2(part, 1), ImGui.GetColorU32(color));
        else ImGui.GetWindowDrawList().AddRectFilled(min, end, ImGui.GetColorU32(color));
    }

    private static void PlateBorder(Vector2 min, Vector2 max, float width, Vector4 color)
    {
        if (width <= 0) return;
        var thick = MathF.Max(1, MathF.Round(width));
        ImGui.GetWindowDrawList().AddRect(min - new Vector2(thick / 2), max + new Vector2(thick / 2), ImGui.GetColorU32(color), 0, ImDrawFlags.None, thick);
    }

    private static string PlateNumber(float value) => (value >= 1_000_000 ? (value / 1_000_000).ToString("0.00", System.Globalization.CultureInfo.InvariantCulture) + "M"
        : value >= 10_000 ? (value / 1000).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + "k" : value.ToString("0", System.Globalization.CultureInfo.InvariantCulture)).Replace('.', ',');

    // Texte dans un cadre, au milieu de sa hauteur ; donne son bord gauche et sa largeur.
    private (float Left, float Width) PlateText(CdText style, string text, Vector2 min, Vector2 box, float pad, Align align, float zoom, Vector4 color, float? room = null)
    {
        using var font = fonts.Push(style.Font, GameFontFamily.Axis, Math.Clamp(style.Points * zoom, 8, 120), Config.ExpresswayPath);
        if (room is { } most) text = Shorten(text, MathF.Max(0, most));
        var wide = ImGui.CalcTextSize(text);
        var place = min + new Vector2(align switch { Align.Start => pad, Align.Center => (box.X - wide.X) / 2, _ => box.X - pad - wide.X }, (box.Y - wide.Y) / 2) + new Vector2(style.X, style.Y);
        place = new Vector2(MathF.Round(place.X), MathF.Round(place.Y));
        Outlined(place, text, style.OutlineColor, style.Outline ? style.OutlineWidth : 0, color);
        return (place.X, wide.X);
    }
}
