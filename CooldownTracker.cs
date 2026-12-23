using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Game.ClientState.Conditions;
using Dalamud.Game.ClientState.Objects.Types;
using Dalamud.Game.DutyState;
using Dalamud.Interface.GameFonts;
using Dalamud.Interface.Textures;
using Dalamud.Interface.Utility;
using FFXIVClientStructs.FFXIV.Client.Game;
using FFXIVClientStructs.FFXIV.Client.Game.Group;
using FFXIVClientStructs.FFXIV.Client.UI;
using FFXIVClientStructs.FFXIV.Client.UI.Agent;
using FFXIVClientStructs.FFXIV.Client.UI.Info;

namespace JolieAuras;

// Réglages d'un texte du Cooldown tracker : les mêmes que ceux des icônes.
public sealed class CdText
{
    public string Font { get; set; } = "TrumpGothic";
    public int Size { get; set; } = 100;
    public Vector4 Color { get; set; } = Vector4.One;
    public bool Outline { get; set; } = true;
    public Vector4 OutlineColor { get; set; } = new(0, 0, 0, 1);
    public int OutlineWidth { get; set; } = 1;
    public int X { get; set; }
    public int Y { get; set; }
}

// Sort coché ou non, dans l'ordre choisi.
public sealed class CdChoice
{
    public uint Id { get; set; }
    public bool On { get; set; } = true;
}

public sealed class CdConfig
{
    public bool Enabled { get; set; }
    public bool Preview { get; set; }
    public bool PreviewFull { get; set; }

    // Place : accroché aux cadres de groupe de DelvUI, ou bloc libre.
    public bool Anchored { get; set; } = true;
    public Side Side { get; set; } = Side.Below;
    public Align Align { get; set; } = Align.Start;
    public int OffsetX { get; set; }
    public int OffsetY { get; set; } = 2;
    public Vector2 Position { get; set; } = new(300, 300);
    public bool ShowNames { get; set; } = true;
    public int NameSize { get; set; } = 18;
    public int RowGap { get; set; } = 6;

    public int IconSize { get; set; } = 30;
    public int Spacing { get; set; } = 3;
    public int PerLine { get; set; } = 10;

    public bool ShowSelf { get; set; } = true;
    public bool ShowSolo { get; set; }
    public bool DutyOnly { get; set; }
    public bool CombatOnly { get; set; }
    public bool Offense { get; set; } = true;
    public bool Defense { get; set; } = true;
    // 0 toujours, 1 seulement prêt, 2 seulement actif ou en recharge.
    public int Visibility { get; set; }

    public bool Sweep { get; set; } = true;
    public bool Gray { get; set; }
    public int CoolingAlpha { get; set; } = 100;
    public bool Glow { get; set; } = true;
    public Vector4 GlowColor { get; set; } = Vector4.One;
    public bool ShowDuration { get; set; } = true;
    public bool ShowTime { get; set; } = true;
    public bool Minutes { get; set; }
    public bool ByTime { get; set; }
    public CdText Time { get; set; } = new();
    public CdText Duration { get; set; } = new() { Color = new Vector4(1f, 0.82f, 0.25f, 1) };
    public CdText Charges { get; set; } = new() { Font = "MiedingerMid", OutlineColor = new Vector4(0.7f, 0.33f, 0.05f, 1) };

    // Choix de chaque job (vide : liste de départ).
    public Dictionary<uint, List<CdChoice>> Jobs { get; set; } = new();
}

// Suit les recharges du groupe : le jeu ne les donne pas, on les calcule à partir des sorts vus.
public sealed class CooldownBook : IDisposable
{
    public readonly record struct Member(uint Id, string Name, uint Job, int Level, bool Self);
    // Active : durée d'effet restante ; Left/Total : recharge en cours ; Charges : charges prêtes (Max > 1 : à charges).
    public readonly record struct Reading(uint Action, float Active, float Left, float Total, int Charges, int Max)
    {
        public bool Ready => Charges > 0;
    }

    private sealed class Use
    {
        public int Charges;
        public double Recharge; // début de la recharge en cours
        public double Active;   // début de l'effet (0 : pas d'effet)
        public double Last;
    }

    private readonly Plugin plugin;
    private readonly Dictionary<(uint Player, uint Cooldown), Use> uses = new();
    private readonly Dictionary<uint, CdInfo> custom = new();
    private List<Member> members = new();

    private CdConfig Config => plugin.Config.Cooldowns;
    private static double Now => Environment.TickCount64 / 1000.0;

    public CooldownBook(Plugin plugin)
    {
        this.plugin = plugin;
        MeterClient.ActionUsed += OnAction;
        MeterClient.Wiped += Reset;
        Plugin.Duty.DutyStarted += OnDuty;
        Plugin.Duty.DutyWiped += OnDuty;
        Plugin.Duty.DutyRecommenced += OnDuty;
    }

    public void Dispose()
    {
        MeterClient.ActionUsed -= OnAction;
        MeterClient.Wiped -= Reset;
        Plugin.Duty.DutyStarted -= OnDuty;
        Plugin.Duty.DutyWiped -= OnDuty;
        Plugin.Duty.DutyRecommenced -= OnDuty;
    }

    // Début d'instance ou groupe à terre : le jeu remet toutes les recharges à zéro.
    private void OnDuty(IDutyStateEventArgs args) => Reset();
    private void Reset() => uses.Clear();

    // Tous les sorts d'un job, dans l'ordre choisi, cochés ou non.
    public List<(CdInfo Info, bool On)> AllOf(uint job)
    {
        job = CooldownList.Job(job);
        var known = CooldownList.Of(job);
        var result = new List<(CdInfo, bool)>();
        if (Config.Jobs.TryGetValue(job, out var chosen))
            foreach (var choice in chosen)
                result.Add((known.FirstOrDefault(c => c.Id == choice.Id) ?? CustomOf(choice.Id), choice.On));
        foreach (var info in known)
            if (!result.Any(r => r.Item1.Id == info.Id)) result.Add((info, info.On));
        return result;
    }

    // Sort ajouté à la main : sa durée vient de sa description.
    private CdInfo CustomOf(uint id)
    {
        if (custom.TryGetValue(id, out var known)) return known;
        var seconds = plugin.Data.DescribedDuration(new Entry { Kind = Kind.Cooldown, Id = id }, 1);
        return custom[id] = new CdInfo(id, CdKind.Custom, (int)MathF.Round(seconds));
    }

    public List<CdInfo> Shown(uint job, int level)
    {
        var sheet = Plugin.DataManager.GetExcelSheet<Lumina.Excel.Sheets.Action>();
        return AllOf(job).Where(c => c.On && (c.Info.Kind != CdKind.Offense || Config.Offense) && (c.Info.Kind != CdKind.Defense || Config.Defense)
                                     && sheet.TryGetRow(c.Info.Id, out var row) && row.ClassJobLevel <= level).Select(c => c.Info).ToList();
    }

    // Membres du groupe, dans l'ordre de la liste d'équipe du jeu (celui des cadres de DelvUI). Les alliés PNJ gardent leur place, sans sorts.
    public unsafe List<Member> Members()
    {
        var self = Plugin.Objects.LocalPlayer;
        members = new List<Member>();
        if (self == null) return members;

        var found = new List<(int Order, Member Member)>();
        var group = GroupManager.Instance()->GetGroup(false);
        var cross = InfoProxyCrossRealm.Instance();
        if (cross != null && cross->IsCrossRealm && cross->GroupCount > 0 && group->MemberCount == 0)
        {
            var mine = Math.Min((int)cross->LocalPlayerGroupIndex, cross->CrossRealmGroups.Length - 1);
            ref var list = ref cross->CrossRealmGroups[mine];
            for (var i = 0; i < list.GroupMemberCount && i < list.GroupMembers.Length; i++)
            {
                ref var m = ref list.GroupMembers[i];
                found.Add((i, new Member(m.EntityId, m.NameString, m.ClassJobId, m.Level, m.EntityId == self.EntityId)));
            }
        }
        else
        {
            var hud = AgentHUD.Instance();
            var addon = (AddonPartyList*)Plugin.GameGui.GetAddonByName("_PartyList").Address;
            var count = hud == null || addon == null ? 0 : Math.Clamp(addon->MemberCount + addon->TrustCount, 0, hud->PartyMembers.Length);
            for (var i = 0; i < count; i++)
            {
                ref var m = ref hud->PartyMembers[i];
                if (m.EntityId is 0 or 0xE0000000) continue;
                var name = m.Name.ToString();
                uint job = 0;
                var level = 0;
                if (Plugin.Objects.SearchById(m.EntityId) is Dalamud.Game.ClientState.Objects.SubKinds.IPlayerCharacter there)
                    (name, job, level) = (there.Name.TextValue, there.ClassJob.RowId, there.Level);
                else
                    // Trop loin pour être visible : job et niveau de la liste d'équipe.
                    for (var k = 0; k < group->MemberCount; k++)
                        if (group->PartyMembers[k].EntityId == m.EntityId) (job, level) = (group->PartyMembers[k].ClassJob, group->PartyMembers[k].Level);
                found.Add((m.Index, new Member(m.EntityId, name, job, level, m.EntityId == self.EntityId)));
            }
        }

        if (found.Count <= 1) found = new() { (0, new Member(self.EntityId, self.Name.TextValue, self.ClassJob.RowId, self.Level, true)) };
        return members = found.OrderBy(f => f.Order).Select(f => f.Member).ToList();
    }

    private void OnAction(uint caster, uint action)
    {
        if (!Config.Enabled || members.Count == 0) return;
        // Familier (fée de l'Érudit) : le sort revient à son maître.
        if (caster >> 28 != 1) caster = Plugin.Objects.SearchById(caster)?.OwnerId ?? 0;
        var member = members.Find(m => m.Id == caster);
        if (member.Id == 0 || member.Job == 0) return;

        foreach (var (info, _) in AllOf(member.Job))
        {
            if (!info.Matches(action)) continue;
            var now = Now;
            var id = info.At(member.Level);
            var recast = RecastOf(id, member.Level);
            var max = MaxCharges(id, member.Level);
            if (!uses.TryGetValue((caster, info.Id), out var use)) uses[(caster, info.Id)] = use = new Use { Charges = max };
            // Danse technique : l'effet commence au Final, la recharge a commencé au Pas.
            if (CooldownList.TechnicalFinish.Contains(action))
            {
                use.Active = now;
                if (use.Last == 0) Spend(use, now, recast, max);
                return;
            }

            // Même sort annoncé deux fois (le joueur puis sa fée) : une seule utilisation.
            if (info.Same.Contains(action) && now - use.Last < 5) return;
            Spend(use, now, recast, max);
            use.Active = action == CooldownList.TechnicalStep ? 0 : now;
            return;
        }
    }

    private static void Spend(Use use, double now, float recast, int max)
    {
        Refill(use, now, recast, max);
        // Une charge de plus que prévu : une recharge nous avait échappé, on repart de maintenant.
        if (use.Charges >= max || use.Charges == 0) use.Recharge = now;
        use.Charges = Math.Max(0, use.Charges - 1);
        use.Last = now;
    }

    private static void Refill(Use use, double now, float recast, int max)
    {
        while (recast > 0 && use.Charges < max && now - use.Recharge >= recast)
        {
            use.Charges++;
            use.Recharge += recast;
        }
    }

    public static float RecastOf(uint id, int level)
    {
        var normal = Plugin.DataManager.GetExcelSheet<Lumina.Excel.Sheets.Action>().TryGetRow(id, out var row) ? row.Recast100ms / 10f : 0;
        return CooldownList.Recast(id, level, normal);
    }

    private static int MaxCharges(uint id, int level)
    {
        var normal = Plugin.DataManager.GetExcelSheet<Lumina.Excel.Sheets.Action>().TryGetRow(id, out var row) ? row.MaxCharges : 1;
        return CooldownList.Charges(id, level, Math.Max(1, (int)normal));
    }

    public unsafe Reading Read(Member member, CdInfo info)
    {
        var now = Now;
        var id = info.At(member.Level);
        var max = MaxCharges(id, member.Level);
        var recast = RecastOf(id, member.Level);
        uses.TryGetValue((member.Id, info.Id), out var use);

        var effect = CooldownList.Effect(id, member.Level, info.Effect);
        var active = use is { Active: > 0 } ? MathF.Max(0, effect - (float)(now - use.Active)) : 0;

        // Toi : le jeu connaît tes vraies recharges.
        if (member.Self)
        {
            var manager = ActionManager.Instance();
            var total = manager->GetRecastTime(ActionType.Action, id);
            var elapsed = manager->GetRecastTimeElapsed(ActionType.Action, id);
            var most = Math.Max(1, (int)ActionManager.GetMaxCharges(id, (uint)member.Level));
            if (elapsed <= 0 || total <= elapsed) return new Reading(id, active, 0, recast, most, most);
            if (most == 1) return new Reading(id, active, total - elapsed, total, 0, 1);
            var one = ActionManager.GetAdjustedRecastTime(ActionType.Action, id) / 1000f;
            var ready = (int)manager->GetCurrentCharges(id);
            if (one <= 0 || ready >= most) return new Reading(id, active, 0, recast, most, most);
            return new Reading(id, active, one - elapsed % one, one, ready, most);
        }

        if (use == null) return new Reading(id, 0, 0, recast, max, max);
        Refill(use, now, recast, max);
        var left = use.Charges >= max ? 0 : MathF.Max(0, recast - (float)(now - use.Recharge));
        return new Reading(id, active, left, recast, use.Charges, max);
    }

    // Aperçu : un faux groupe dont les sorts tournent en boucle.
    private static readonly uint[] PreviewJobs = { 19, 24, 38, 34, 21, 28, 35, 30 };

    public List<Member> PreviewMembers(uint first)
    {
        var jobs = PreviewJobs.Where(j => j != first).Prepend(first).Take(Config.PreviewFull ? 8 : 4);
        return jobs.Select((job, i) => new Member((uint)i + 1, plugin.Data.JobName(job), job, 100, i == 0)).ToList();
    }

    public Reading PreviewRead(Member member, CdInfo info, int index)
    {
        var id = info.At(member.Level);
        var recast = RecastOf(id, member.Level);
        var max = MaxCharges(id, member.Level);
        var time = (float)((Now + member.Id * 37 + index * 23) % (recast + 20));
        if (time >= recast) return new Reading(id, 0, 0, recast, max, max);
        return new Reading(id, MathF.Max(0, CooldownList.Effect(id, member.Level, info.Effect) - time), recast - time, recast, max - 1, max);
    }
}

public sealed partial class Overlay
{
    private readonly CooldownBook cooldownBook;
    public CooldownBook Cooldowns => cooldownBook;
    private Vector2? cdDrag;
    private Vector2 cdBlock; // taille du bloc libre, pour l'aimant de la grille

    private void DrawCooldowns(List<(Vector2 Min, Vector2 Max)> covers, bool immersed)
    {
        var config = Config.Cooldowns;
        if (!config.Enabled) return;
        // Toujours tenu à jour : la détection des sorts s'en sert.
        var members = cooldownBook.Members();
        var preview = config.Preview;
        if (!preview)
        {
            if (immersed && Config.Locked) return;
            if (members.Count <= 1 && !config.ShowSolo) return;
            if (Config.Locked && config.CombatOnly && !Plugin.Condition[ConditionFlag.InCombat]) return;
            if (Config.Locked && config.DutyOnly && !Plugin.Condition[ConditionFlag.BoundByDuty]) return;
        }
        else members = cooldownBook.PreviewMembers(plugin.Settings.CooldownJob);

        var viewport = ImGui.GetMainViewport();
        var scale = ImGuiHelpers.GlobalScale;
        var frames = config.Anchored ? DelvAnchors.PartyFrames(members.Count, viewport.Size) : null;

        ImGuiHelpers.ForceNextWindowMainViewport();
        ImGui.SetNextWindowPos(viewport.Pos, ImGuiCond.Always);
        ImGui.SetNextWindowSize(viewport.Size, ImGuiCond.Always);
        ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, Vector2.Zero);
        if (ImGui.Begin("##joliecooldowns", ImGuiWindowFlags.NoDecoration | ImGuiWindowFlags.NoBackground | ImGuiWindowFlags.NoInputs | ImGuiWindowFlags.NoSavedSettings | ImGuiWindowFlags.NoFocusOnAppearing | ImGuiWindowFlags.NoNav | ImGuiWindowFlags.NoMove | ImGuiWindowFlags.NoBringToFrontOnFocus))
        {
            var icon = config.IconSize * scale;
            var step = (config.IconSize + config.Spacing) * scale;
            var perLine = Math.Max(1, config.PerLine);
            var free = viewport.Pos + config.Position;
            var names = 0f;
            if (frames == null && config.ShowNames)
                using (fonts.Push("Axis", GameFontFamily.Axis, config.NameSize, Config.ExpresswayPath))
                    names = members.Max(m => ImGui.CalcTextSize(m.Name).X) + 8 * scale;

            var top = free.Y;
            var widest = 0f;
            for (var i = 0; i < members.Count; i++)
            {
                var member = members[i];
                if (member.Job == 0 || (member.Self && !config.ShowSelf && !preview)) continue;
                var list = cooldownBook.Shown(member.Job, member.Level)
                    .Select((info, k) => (Info: info, Read: preview ? cooldownBook.PreviewRead(member, info, k) : cooldownBook.Read(member, info)))
                    .Where(c => config.Visibility switch { 1 => c.Read.Ready, 2 => c.Read.Active > 0 || c.Read.Left > 0, _ => true })
                    .ToList();
                var lines = (list.Count + perLine - 1) / perLine;
                var height = Math.Max(lines, 1) * step - config.Spacing * scale;

                if (frames == null)
                {
                    if (list.Count == 0 && config.Visibility != 0) { top += height + config.RowGap * scale; continue; }
                    if (config.ShowNames)
                        using (fonts.Push("Axis", GameFontFamily.Axis, config.NameSize, Config.ExpresswayPath))
                            Outlined(new Vector2(free.X, top + (icon - ImGui.GetTextLineHeight()) / 2), member.Name, new Vector4(0, 0, 0, 1), 1, Vector4.One);
                }
                else if (i >= frames.Count) break;

                for (var k = 0; k < list.Count; k++)
                {
                    var line = k / perLine;
                    var column = k % perLine;
                    var inLine = Math.Min(perLine, list.Count - line * perLine);
                    Vector2 at;
                    if (frames == null) at = new Vector2(free.X + names + column * step, top + line * step);
                    else
                    {
                        var (pos, size) = frames[i];
                        pos += viewport.Pos;
                        var width = inLine * step - config.Spacing * scale;
                        var aligned = pos.X + (size.X - width) * config.Align switch { Align.Center => 0.5f, Align.End => 1f, _ => 0f };
                        at = config.Side switch
                        {
                            Side.Above => new Vector2(aligned + column * step, pos.Y - icon - line * step),
                            Side.Left => new Vector2(pos.X - icon - column * step, pos.Y + (size.Y - height) / 2 + line * step),
                            Side.Right => new Vector2(pos.X + size.X + column * step, pos.Y + (size.Y - height) / 2 + line * step),
                            _ => new Vector2(aligned + column * step, pos.Y + size.Y + line * step),
                        } + new Vector2(config.OffsetX, config.OffsetY) * scale;
                    }

                    at = new Vector2(MathF.Round(at.X), MathF.Round(at.Y));
                    widest = MathF.Max(widest, at.X + icon - free.X);
                    var end = at + new Vector2(icon);
                    if (covers.Any(c => at.X < c.Max.X && end.X > c.Min.X && at.Y < c.Max.Y && end.Y > c.Min.Y)) continue;
                    DrawCooldownIcon(config, list[k].Read, at, new Vector2(icon));
                }

                top += height + config.RowGap * scale;
            }

            cdBlock = new Vector2(widest, top - free.Y);
        }

        ImGui.End();
        ImGui.PopStyleVar();
        if (frames == null && !Config.Locked) DrawCooldownHandle(config, scale);
    }

    private void DrawCooldownIcon(CdConfig config, CooldownBook.Reading read, Vector2 at, Vector2 size)
    {
        if (!Plugin.DataManager.GetExcelSheet<Lumina.Excel.Sheets.Action>().TryGetRow(read.Action, out var row)) return;
        var draw = ImGui.GetWindowDrawList();
        var active = read.Active > 0;
        var cooling = !read.Ready && !active;
        var texture = Plugin.Textures.GetFromGameIcon(new GameIconLookup(row.Icon)).GetWrapOrEmpty();
        if (cooling && config.Gray && gray.Get(row.Icon) is { } grey) texture = grey;
        var shade = cooling && !config.Sweep && !config.Gray ? 0.35f : 1f;
        var color = ImGui.GetColorU32(new Vector4(shade, shade, shade, cooling ? config.CoolingAlpha / 100f : 1f));
        if (Config.Mask) draw.AddImage(texture.Handle, at, at + size, new Vector2(0.04f), new Vector2(0.96f), color);
        else draw.AddImage(texture.Handle, at, at + size, Vector2.Zero, Vector2.One, color);

        // Pendant l'effet, l'icône reste claire : c'est la durée qui compte.
        if (config.Sweep && !active && read.Left > 0 && read.Total > 0) DrawSweep(at, size, Math.Clamp(1 - read.Left / read.Total, 0, 1));
        if (Config.Mask) DrawPart(at, size, 0, 0);
        if (active && config.Glow)
        {
            var step = (int)(ImGui.GetTime() * Config.HighlightSpeed) % 8;
            DrawPart(at, size, 2 + step % 3, step / 3, config.GlowColor);
        }

        if (active && config.ShowDuration) Write(config.Duration, read.Active, false);
        else if (!active && config.ShowTime && read.Left > 0) Write(config.Time, read.Left, config.ByTime);

        if (read.Max > 1)
        {
            using var font = fonts.Push(config.Charges.Font, GameFontFamily.MiedingerMid, config.IconSize * 0.42f * Math.Clamp(config.Charges.Size, 40, 300) / 100f, Config.ExpresswayPath);
            var text = read.Charges.ToString();
            var corner = at + size + new Vector2(size.X * 0.04f, size.Y * 0.09f) + new Vector2(config.Charges.X, config.Charges.Y) * (size.X / 44f);
            Outlined(corner - ImGui.CalcTextSize(text), text, config.Charges.OutlineColor, config.Charges.Outline ? config.Charges.OutlineWidth : 0, config.Charges.Color);
        }

        void Write(CdText style, float time, bool byTime)
        {
            Tier? tier = null;
            if (byTime && Config.Tiers != null)
                foreach (var t in Config.Tiers)
                    if (time <= t.Seconds && (tier == null || t.Seconds < tier.Seconds)) tier = t;
            using var font = fonts.Push(style.Font, GameFontFamily.TrumpGothic, config.IconSize * 0.68f * Math.Clamp(style.Size, 40, 300) / 100f * (tier == null ? 1 : Math.Clamp(tier.SizePercent, 50, 300) / 100f), Config.ExpresswayPath);
            var seconds = (int)MathF.Ceiling(time);
            var text = config.Minutes && seconds >= 60 ? $"{seconds / 60}m" : seconds.ToString();
            Outlined(at + (size - ImGui.CalcTextSize(text)) / 2 + new Vector2(style.X, style.Y) * (size.X / 44f), text, style.OutlineColor, style.Outline ? style.OutlineWidth : 0, tier?.Color ?? style.Color);
        }
    }

    // Bloc libre, déverrouillé : une poignée à sa gauche pour le déplacer.
    private void DrawCooldownHandle(CdConfig config, float scale)
    {
        var side = new Vector2(Math.Max(24, config.IconSize) * scale);
        var viewport = ImGui.GetMainViewport();
        ImGuiHelpers.ForceNextWindowMainViewport();
        ImGui.SetNextWindowPos(viewport.Pos + config.Position - new Vector2(side.X + 4 * scale, 0), ImGuiCond.Always);
        ImGui.SetNextWindowSize(side, ImGuiCond.Always);
        ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, Vector2.Zero);
        ImGui.PushStyleVar(ImGuiStyleVar.WindowMinSize, Vector2.One);
        if (ImGui.Begin("##joliecooldownhandle", ImGuiWindowFlags.NoDecoration | ImGuiWindowFlags.NoBackground | ImGuiWindowFlags.NoMove | ImGuiWindowFlags.NoSavedSettings | ImGuiWindowFlags.NoFocusOnAppearing | ImGuiWindowFlags.NoNav))
        {
            StrongButton("::##cdhandle", side);
            if (ImGui.IsItemActive() && ImGui.IsMouseDragging(ImGuiMouseButton.Left))
            {
                cdDrag = cdDrag == null ? config.Position + ImGui.GetMouseDragDelta(ImGuiMouseButton.Left) : cdDrag + ImGui.GetIO().MouseDelta;
                config.Position = Config.SnapToGrid ? SnapToGrid(cdDrag.Value, cdBlock) : cdDrag.Value;
            }

            if (ImGui.IsItemDeactivated() && cdDrag != null)
            {
                cdDrag = null;
                plugin.Save();
            }
        }

        ImGui.End();
        ImGui.PopStyleVar(2);
    }
}
