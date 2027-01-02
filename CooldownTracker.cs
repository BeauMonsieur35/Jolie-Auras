using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Game.ClientState.Conditions;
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

// Textes du Cooldown tracker : charges et durée de l'effet (le temps de recharge reprend le « Texte de recharge » des icônes, avec sa taille et son décalage à lui).
public sealed class CdText
{
    public string Font { get; set; } = "TrumpGothic";
    // Ancien réglage en pourcentage de l'icône : ne sert plus qu'à calculer la taille fixe de départ.
    public int Size { get; set; } = 100;
    // Taille fixe du texte (0 : pas encore calculée).
    public int Points { get; set; }
    public Vector4 Color { get; set; } = Ui.Ink;
    public bool Outline { get; set; } = true;
    public Vector4 OutlineColor { get; set; } = new(0, 0, 0, 1);
    public int OutlineWidth { get; set; } = 1;
    public int X { get; set; }
    public int Y { get; set; }

    // Même style, sans décalage : point de départ d'un texte séparé d'un autre.
    public CdText Copy() => new() { Font = Font, Size = Size, Points = Points, Color = Color, Outline = Outline, OutlineColor = OutlineColor, OutlineWidth = OutlineWidth };

    public CdText Clone() => (CdText)MemberwiseClone();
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

    // Sur les cadres du groupe, ou « Tracker libre » : une liste des joueurs avec leurs sorts.
    public bool Anchored { get; set; } = true;
    public Side Side { get; set; } = Side.Below;
    public Align Align { get; set; } = Align.Start;
    public int OffsetX { get; set; }
    public int OffsetY { get; set; } = 2;
    public Vector2 Position { get; set; } = new(300, 300);
    // Attachée depuis sa carte « Position ». Faux : un ancien lien, qui ne compte plus.
    public bool CanLink { get; set; }
    public int Alpha { get; set; } = 100;
    public bool ShowNames { get; set; } = true;
    public int NameSize { get; set; } = 18;
    public CdText? NameText { get; set; }
    public CdText Names() => NameText ??= new CdText { Font = Fonts.Expressway, Points = NameSize };
    public bool ShowJob { get; set; } = true;
    public int RowGap { get; set; } = 6;

    // Accroché à DelvUI : un sort actif monte au milieu de la barre de vie, et revient dans sa rangée pour la recharge.
    public bool ActiveOnBar { get; set; } = true;
    public int ActiveSize { get; set; } = 30;
    public int ActiveX { get; set; }
    public int ActiveY { get; set; }

    // Les icônes restantes glissent pour prendre la place de celles qui disparaissent (sinon chacune garde sa place).
    public bool Collapse { get; set; } = true;

    public int IconSize { get; set; } = 30;
    public int Spacing { get; set; } = 3;
    public int PerLine { get; set; } = 10;

    public bool ShowSelf { get; set; } = true;
    public bool ShowSolo { get; set; }
    public bool DutyOnly { get; set; }
    public bool CombatOnly { get; set; }
    public bool CalmOnly { get; set; } // seulement hors combat
    public bool Offense { get; set; } = true;
    public bool Defense { get; set; } = true;
    // 0 toujours, 1 seulement prêt, 2 seulement actif ou en recharge, 3 seulement pendant l'effet (aucune recharge affichée).
    public int Visibility { get; set; }

    public bool Sweep { get; set; } = true;
    public bool GrayCooling { get; set; } = true;
    public int CoolingAlpha { get; set; } = 100;
    public bool Glow { get; set; } = true;
    public Vector4 GlowDefense { get; set; } = new(0.2f, 0.55f, 1f, 1);
    public Vector4 GlowOffense { get; set; } = new(1f, 0.2f, 0.15f, 1);
    // Sorts utilitaires et ajoutés à la main.
    public Vector4 GlowColor { get; set; } = Vector4.One;
    public bool ShowDuration { get; set; } = true;
    // Nul au départ : copié du « Texte de recharge » des icônes, puis réglable à part.
    public CdText? EffectText { get; set; }
    public bool ShowTime { get; set; } = true;

    // Temps de recharge : taille fixe et décalage propres au tracker (0 et nul : pas encore copiés du réglage des icônes).
    public int TimeSize { get; set; }
    public int? TimeX { get; set; }
    public int? TimeY { get; set; }
    // Police, couleur et contour du temps de recharge (nuls : ceux de « Toutes les icônes »).
    public string? TimeFont { get; set; }
    public Vector4? TimeColor { get; set; }
    public bool? TimeOutline { get; set; }
    public int? TimeOutlineWidth { get; set; }
    public Vector4? TimeOutlineColor { get; set; }

    public (int Size, int X, int Y) Time(Config from)
    {
        if (TimeSize == 0) TimeSize = Math.Clamp((int)MathF.Round(IconSize * 0.68f * from.CooldownTextSize / 100f), 8, 80);
        return (Math.Clamp(TimeSize, 8, 80), TimeX ??= from.CooldownX, TimeY ??= from.CooldownY);
    }

    public CdText Effect(Config from) => Sized(EffectText ??= new CdText
    {
        Font = from.CooldownFont, Size = from.CooldownTextSize, Color = from.CooldownColor, X = from.CooldownX, Y = from.CooldownY,
        Outline = from.CooldownOutline, OutlineColor = from.CooldownOutlineColor, OutlineWidth = from.CooldownOutlineWidth,
    }, Anchored && ActiveOnBar ? ActiveSize * 0.68f : IconSize * 0.68f);

    public CdText ChargeText() => Sized(Charges, IconSize * 0.42f);

    private static CdText Sized(CdText text, float whole)
    {
        if (text.Points == 0) text.Points = Math.Clamp((int)MathF.Round(whole * text.Size / 100f), 8, 80);
        return text;
    }

    public CdText Charges { get; set; } = new() { Font = "MiedingerMid", OutlineColor = new Vector4(0.7f, 0.33f, 0.05f, 1) };

    // Choix de chaque job (vide : liste de départ).
    public Dictionary<uint, List<CdChoice>> Jobs { get; set; } = new();
}

// Suit les recharges du groupe : le jeu ne les donne pas, on les calcule à partir des sorts vus.
public sealed class CooldownBook : IDisposable
{
    public readonly record struct Member(uint Id, string Name, uint Job, int Level, bool Self, ulong Content = 0, bool Leader = false);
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
    public List<Member> Members()
    {
        // Demandée par plusieurs modules : lue une fois par image.
        var frame = ImGui.GetFrameCount();
        if (frame == membersFrame) return members;
        membersFrame = frame;
        return ReadMembers();
    }

    private int membersFrame = -1;

    private unsafe List<Member> ReadMembers()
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
                found.Add((i, new Member(m.EntityId, m.NameString, m.ClassJobId, m.Level, m.EntityId == self.EntityId, m.ContentId, m.IsPartyLeader)));
            }
        }
        else
        {
            var hud = AgentHUD.Instance();
            var addon = (AddonPartyList*)Addons.Find("_PartyList");
            var count = hud == null || addon == null ? 0 : Math.Clamp(addon->MemberCount + addon->TrustCount, 0, hud->PartyMembers.Length);
            for (var i = 0; i < count; i++)
            {
                ref var m = ref hud->PartyMembers[i];
                // Sur une autre carte, le jeu ne donne plus toujours son numéro : son identifiant de personnage suffit.
                var absent = m.EntityId is 0 or 0xE0000000;
                if (absent && m.ContentId == 0) continue;
                var id = absent ? 0xF0000000 + (uint)i : m.EntityId;
                var name = m.Name.ToString();
                uint job = 0;
                var level = 0;
                if (!absent && Plugin.Objects.SearchById(m.EntityId) is Dalamud.Game.ClientState.Objects.SubKinds.IPlayerCharacter there)
                    (name, job, level) = (there.Name.TextValue, there.ClassJob.RowId, there.Level);
                else
                    // Trop loin pour être visible : job et niveau de la liste d'équipe.
                    for (var k = 0; k < group->MemberCount; k++)
                        if (absent ? group->PartyMembers[k].ContentId == m.ContentId : group->PartyMembers[k].EntityId == m.EntityId) (job, level) = (group->PartyMembers[k].ClassJob, group->PartyMembers[k].Level);
                found.Add((m.Index, new Member(id, name, job, level, m.EntityId == self.EntityId, m.ContentId, Leads(group, m.ContentId))));
            }
        }

        if (found.Count <= 1) found = new() { (0, new Member(self.EntityId, self.Name.TextValue, self.ClassJob.RowId, self.Level, true)) };
        return members = found.OrderBy(f => f.Order).Select(f => f.Member).ToList();

        static bool Leads(GroupManager.Group* group, ulong content) =>
            content != 0 && group->MemberCount > 1 && group->PartyLeaderIndex < group->MemberCount && group->PartyMembers[(int)group->PartyLeaderIndex].ContentId == content;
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
            var (total, elapsed) = GameData.RealRecast(id, (uint)member.Level, manager->GetRecastTime(ActionType.Action, id), manager->GetRecastTimeElapsed(ActionType.Action, id));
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
    public static readonly uint[] PreviewJobs = { 19, 24, 38, 34, 21, 28, 35, 30 };

    public List<Member> PreviewMembers(uint first, bool full)
    {
        var jobs = PreviewJobs.Where(j => j != first).Prepend(first).Take(full ? 8 : 4);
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
    // Place actuelle de chaque icône (par rapport à son cadre), pour la faire glisser vers la nouvelle.
    private readonly Dictionary<(uint Member, uint Spell), (Vector2 At, double Seen)> cdPlaces = new();

    private Vector2 Slide(uint member, uint spell, Vector2 target)
    {
        var now = ImGui.GetTime();
        // Icône qui vient d'apparaître : directement à sa place.
        var at = cdPlaces.TryGetValue((member, spell), out var last) && now - last.Seen < 0.3
            ? Vector2.Lerp(last.At, target, 1 - MathF.Exp(-12 * ImGui.GetIO().DeltaTime))
            : target;
        if (Vector2.Distance(at, target) < 0.5f) at = target;
        cdPlaces[(member, spell)] = (at, now);
        return at;
    }

    // Les icônes recouvrent les cadres de groupe : leur fenêtre se place juste devant eux, donc toujours derrière les fenêtres ouvertes.
    private static unsafe void AboveFrames(ReadOnlySpan<byte> frames)
    {
        var window = ImGuiP.GetCurrentWindow();
        ref var windows = ref ImGui.GetCurrentContext().Windows;
        var last = -1;
        for (var i = 0; i < windows.Size; i++)
        {
            var other = windows[i];
            if (other.WasActive && System.Runtime.InteropServices.MemoryMarshal.CreateReadOnlySpanFromNullTerminated(other.Name).IndexOf(frames) >= 0) last = i;
        }

        if (last < 0 || ImGuiP.FindWindowDisplayIndex(window) > last) return;
        for (var i = last + 1; i < windows.Size; i++)
        {
            var next = windows[i];
            if (next.RootWindow.Handle != next.Handle) continue;
            ImGuiP.BringWindowToDisplayBehind(window, next);
            return;
        }

        ImGuiP.BringWindowToDisplayFront(window);
    }

    private void DrawCooldowns(List<(Vector2 Min, Vector2 Max)> covers, bool immersed)
    {
        var config = Config.Cooldowns;
        if (!config.Enabled) return;
        // Toujours tenu à jour : la détection des sorts s'en sert.
        var members = cooldownBook.Members();
        // Déverrouillé : toujours un exemple, comme les autres éléments.
        // L'aperçu s'arrête avec les réglages : en jeu, seulement les vraies recharges.
        var preview = (config.Preview && plugin.Settings.IsOpen) || !Config.Locked;
        if (!preview)
        {
            if (immersed) return;
            if (members.Count <= 1 && !config.ShowSolo) return;
            if (Hushed(config.CombatOnly, config.CalmOnly)) return;
            if (config.DutyOnly && !Plugin.Condition[ConditionFlag.BoundByDuty]) return;
        }

        var viewport = ImGui.GetMainViewport();
        var scale = ImGuiHelpers.GlobalScale;
        List<(Vector2 Pos, Vector2 Size)>? frames = null;
        if (config.Anchored && Config.PartyFrames.Enabled)
        {
            // Les cadres tels qu'ils viennent d'être dessinés : chaque icône va sur celui de son joueur, jamais sur une place calculée à part.
            if (partyPlaces.Count == 0) return;
            members = partyPlaces.Select(p => p.Member).ToList();
            frames = partyPlaces.Select(p => (p.Pos, p.Size)).ToList();
            preview |= partySample;
        }
        else
        {
            if (preview) members = cooldownBook.PreviewMembers(plugin.Settings.CooldownJob, config.PreviewFull);
            if (config.Anchored) frames = DelvAnchors.PartyFrames(members.Count, viewport.Size);
        }

        // Ancien réglage : la liste libre ne suit plus d'autre élément.
        if (!config.CanLink && Config.Links?.Remove("cooldowns") == true) plugin.Save();

        ImGuiHelpers.ForceNextWindowMainViewport();
        ImGui.SetNextWindowPos(viewport.Pos, ImGuiCond.Always);
        ImGui.SetNextWindowSize(viewport.Size, ImGuiCond.Always);
        ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, Vector2.Zero);
        if (ImGui.Begin("##joliecooldowns", ImGuiWindowFlags.NoDecoration | ImGuiWindowFlags.NoBackground | ImGuiWindowFlags.NoInputs | ImGuiWindowFlags.NoSavedSettings | ImGuiWindowFlags.NoFocusOnAppearing | ImGuiWindowFlags.NoNav | ImGuiWindowFlags.NoMove | ImGuiWindowFlags.NoBringToFrontOnFocus))
        {
            ImGui.PushStyleVar(ImGuiStyleVar.Alpha, Math.Clamp(config.Alpha, 10, 100) / 100f);
            if (frames != null) AboveFrames(Config.PartyFrames.Enabled ? "##joliecadregroupe"u8 : "DelvUI_"u8);
            var icon = config.IconSize * scale;
            var step = (config.IconSize + config.Spacing) * scale;
            var perLine = Math.Max(1, config.PerLine);
            var free = viewport.Pos + config.Position;
            // Liste : icône du job, nom, puis les sorts, tous alignés.
            var portrait = frames == null && config.ShowJob ? icon + 6 * scale : 0;
            var names = portrait;
            if (frames == null && config.ShowNames)
                using (fonts.Push(config.Names().Font, GameFontFamily.Axis, Math.Clamp(config.Names().Points, 8, 80), Config.ExpresswayPath))
                    names += members.Max(m => ImGui.CalcTextSize(m.Name).X) + 10 * scale;

            var onBar = frames != null && config.ActiveOnBar;
            var fraction = frames == null ? 0 : config.Align switch { Align.Center => 0.5f, Align.End => 1f, _ => 0f };
            var top = free.Y;
            var widest = 0f;
            for (var i = 0; i < members.Count; i++)
            {
                var member = members[i];
                if (member.Job == 0 || (member.Self && !config.ShowSelf && !preview)) continue;
                var all = cooldownBook.Shown(member.Job, member.Level)
                    .Select((info, k) => (Info: info, Read: preview ? cooldownBook.PreviewRead(member, info, k) : cooldownBook.Read(member, info)))
                    .ToList();
                // Un sort actif quitte sa rangée pour la barre de vie.
                bool InRow((CdInfo Info, CooldownBook.Reading Read) c) => !(onBar && c.Read.Active > 0)
                    && config.Visibility switch { 1 => c.Read.Ready, 2 => c.Read.Active > 0 || c.Read.Left > 0, 3 => c.Read.Active > 0, _ => true };
                var list = config.Collapse ? all.Where(InRow).ToList() : all;
                var lines = (list.Count + perLine - 1) / perLine;
                var height = Math.Max(lines, 1) * step - config.Spacing * scale;

                if (frames == null)
                {
                    // Rien à suivre pour ce job : pas de ligne.
                    if (all.Count == 0) continue;
                    var row = new Vector2(MathF.Round(free.X), MathF.Round(top));
                    if (covers.Any(c => row.X < c.Max.X && row.X + names > c.Min.X && row.Y < c.Max.Y && row.Y + icon > c.Min.Y)) { top += height + config.RowGap * scale; continue; }
                    widest = MathF.Max(widest, names);
                    if (config.ShowJob && member.Job != 0)
                        ImGui.GetWindowDrawList().AddImage(Jobs.Picture(member.Job, true), row, row + new Vector2(MathF.Round(icon)), Vector2.Zero, Vector2.One, ImGui.GetColorU32(Vector4.One));
                    if (config.ShowNames)
                        using (fonts.Push(config.Names().Font, GameFontFamily.Axis, Math.Clamp(config.Names().Points, 8, 80), Config.ExpresswayPath))
                        {
                            var named = config.Names();
                            Outlined(new Vector2(free.X + portrait + named.X, top + MathF.Round((icon - ImGui.GetTextLineHeight()) / 2) + named.Y), member.Name, named.OutlineColor, named.Outline ? named.OutlineWidth : 0, named.Color);
                        }
                }
                else if (i >= frames.Count) break;

                for (var k = 0; k < list.Count; k++)
                {
                    if (!InRow(list[k])) continue;
                    var line = k / perLine;
                    var column = k % perLine;
                    var inLine = Math.Min(perLine, list.Count - line * perLine);
                    var width = inLine * step - config.Spacing * scale;
                    Vector2 at;
                    if (frames == null) at = new Vector2(free.X + names, top) + Slide(member.Id, list[k].Info.Id, new Vector2(column * step, line * step));
                    else
                    {
                        var (pos, size) = frames[i];
                        pos += viewport.Pos;
                        var aligned = pos.X + (size.X - width) * fraction;
                        at = config.Side switch
                        {
                            Side.Above => new Vector2(aligned + column * step, pos.Y - icon - line * step),
                            Side.Left => new Vector2(pos.X - icon - column * step, pos.Y + (size.Y - height) / 2 + line * step),
                            Side.Right => new Vector2(pos.X + size.X + column * step, pos.Y + (size.Y - height) / 2 + line * step),
                            _ => new Vector2(aligned + column * step, pos.Y + size.Y + line * step),
                        } + new Vector2(config.OffsetX, config.OffsetY) * scale;
                        at = pos + Slide(member.Id, list[k].Info.Id, at - pos);
                    }

                    widest = MathF.Max(widest, at.X + icon - free.X);
                    Put(list[k], at, config.IconSize);
                }

                if (onBar)
                {
                    var active = all.Where(c => c.Read.Active > 0).ToList();
                    var (pos, size) = frames![i];
                    var side = config.ActiveSize * scale;
                    var each = side + config.Spacing * scale;
                    var start = (size - new Vector2(active.Count * each - config.Spacing * scale, side)) / 2 + new Vector2(config.ActiveX, config.ActiveY) * scale;
                    // Clé à part (bit haut) : la place sur la barre ne se mélange pas avec celle dans la rangée.
                    for (var k = 0; k < active.Count; k++)
                        Put(active[k], viewport.Pos + pos + Slide(member.Id, active[k].Info.Id | 0x80000000, start + new Vector2(k * each, 0)), config.ActiveSize);
                }

                top += height + config.RowGap * scale;
            }

            cdBlock = new Vector2(widest, top - free.Y);
            ImGui.PopStyleVar();

            void Put((CdInfo Info, CooldownBook.Reading Read) spell, Vector2 at, int unit)
            {
                at = new Vector2(MathF.Round(at.X), MathF.Round(at.Y));
                var end = at + new Vector2(unit * scale);
                if (covers.Any(c => at.X < c.Max.X && end.X > c.Min.X && at.Y < c.Max.Y && end.Y > c.Min.Y)) return;
                DrawCooldownIcon(config, spell.Info.Kind, spell.Read, at, unit, scale);
            }
        }

        ImGui.End();
        ImGui.PopStyleVar();
        if (frames == null && !Config.Locked) DrawCooldownHandle(config, scale);
    }

    private void DrawCooldownIcon(CdConfig config, CdKind kind, CooldownBook.Reading read, Vector2 at, int unit, float scale)
    {
        var size = new Vector2(unit * scale);
        if (!Plugin.DataManager.GetExcelSheet<Lumina.Excel.Sheets.Action>().TryGetRow(read.Action, out var row)) return;
        var draw = ImGui.GetWindowDrawList();
        var active = read.Active > 0;
        var cooling = !read.Ready && !active;
        var texture = Plugin.Textures.GetFromGameIcon(new GameIconLookup(row.Icon)).GetWrapOrEmpty();
        if (cooling && config.GrayCooling && gray.Get(row.Icon) is { } grey) texture = grey;
        var shade = cooling && !config.Sweep && !config.GrayCooling ? 0.35f : 1f;
        var color = ImGui.GetColorU32(new Vector4(shade, shade, shade, cooling ? config.CoolingAlpha / 100f : 1f));
        if (Config.IconBorder || Looks.Icons > 0) IconPicture(draw, texture.Handle, at, size, true, color);
        else if (Config.Mask) draw.AddImage(texture.Handle, at, at + size, new Vector2(0.04f), new Vector2(0.96f), color);
        else draw.AddImage(texture.Handle, at, at + size, Vector2.Zero, Vector2.One, color);

        // Pendant l'effet, l'icône reste claire : c'est la durée qui compte.
        if (config.Sweep && !active && read.Left > 0 && read.Total > 0) DrawSweep(at, size, Math.Clamp(1 - read.Left / read.Total, 0, 1));
        if (Config.IconBorder || Looks.Icons > 0) IconEdge(at, size, cooling ? config.CoolingAlpha / 100f : 1f);
        else if (Config.Mask) DrawPart(at, size, 0, 0);
        if (active && config.Glow)
        {
            var step = (int)(ImGui.GetTime() * Config.HighlightSpeed) % 8;
            var tint = kind switch { CdKind.Defense => config.GlowDefense, CdKind.Offense => config.GlowOffense, _ => config.GlowColor };
            if (Looks.Icons > 0) Looks.Glow(draw, at, at + size, tint);
            else DrawPart(at, size, 2 + step % 3, step / 3, tint, null, gray.WhiteFrame());
        }

        if (active && config.ShowDuration) Write(read.Active, config.Effect(Config));
        else if (!active && config.ShowTime && read.Left > 0) Write(read.Left, null);

        if (read.Max > 1 && config.Visibility != 3)
        {
            using var font = fonts.Push(config.Charges.Font, GameFontFamily.MiedingerMid, Math.Clamp(config.ChargeText().Points, 8, 80), Config.ExpresswayPath);
            var text = read.Charges.ToString();
            var corner = at + size + new Vector2(size.X * 0.04f, size.Y * 0.09f) + new Vector2(config.Charges.X, config.Charges.Y) * (size.X / 44f);
            Outlined(corner - ImGui.CalcTextSize(text), text, config.Charges.OutlineColor, config.Charges.Outline ? config.Charges.OutlineWidth : 0, config.Charges.Color);
        }

        // Avec un style (durée de l'effet) : toujours comme réglé. Sans style : le texte de recharge des icônes, avec ses paliers.
        void Write(float time, CdText? style)
        {
            var own = config.Time(Config);
            var seconds = (int)MathF.Ceiling(time);
            var text = Config.LongInMinutes && seconds >= 60 ? $"{seconds / 60}m" : seconds.ToString();
            var outline = style?.Outline ?? config.TimeOutline ?? Config.CooldownOutline ? style?.OutlineWidth ?? config.TimeOutlineWidth ?? Config.CooldownOutlineWidth : 0;
            WriteTime(style?.Font ?? config.TimeFont ?? Config.CooldownFont, style != null ? Math.Clamp(style.Points, 8, 80) : own.Size, text, at + size / 2 + new Vector2(style?.X ?? own.X, style?.Y ?? own.Y) * (size.X / 44f), time, style == null, style?.Color ?? config.TimeColor,
                style?.OutlineColor ?? config.TimeOutlineColor ?? Config.CooldownOutlineColor, outline);
        }
    }

    // Bloc libre, déverrouillé : il se tire à la souris.
    private void DrawCooldownHandle(CdConfig config, float scale)
    {
        var size = Vector2.Max(cdBlock, new Vector2(Math.Max(24, config.IconSize) * scale));
        DragModule("cooldowns", ImGui.GetMainViewport().Pos + config.Position, size, config.Position, ref cdDrag, p => config.Position = p);
    }
}
