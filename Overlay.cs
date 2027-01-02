using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Game.ClientState.Conditions;
using Dalamud.Game.ClientState.Objects.Types;
using Dalamud.Interface.GameFonts;
using Dalamud.Interface.Textures;
using Dalamud.Interface.Utility;
using ActionManager = FFXIVClientStructs.FFXIV.Client.Game.ActionManager;

namespace JolieAuras;

public sealed partial class Overlay
{

    private readonly Plugin plugin;
    private readonly Dictionary<Guid, (Vector2 Pos, Vector2 Size)> boxes = new();
    private System.Action? pending;
    private Guid? dragging;
    private readonly Fonts fonts = new();
    private readonly GrayIcons gray = new();
    private uint grayJob; // job dont les icônes grises sont en mémoire
    private Vector2 dragRaw;
    private Entry? dragEntry;
    private bool casting;
    private readonly Dictionary<uint, double> flashes = new();
    private readonly SelfShape selfShape = new();
    private readonly Dictionary<int, (bool Active, float Elapsed)> recasts = new();
    private Group? dragFrom;
    private readonly BarsOverlay bars;
    private readonly MeterWindow meter;
    private readonly DamageNumbers damageNumbers;
    public string MeterStatus => meter.Status;
    // Textes (durées, charges, coût, barres) : dessinés en dernier, dans une fenêtre au-dessus de toutes les barres et icônes.
    private readonly List<Action> textLayer = new();

    public Overlay(Plugin plugin)
    {
        this.plugin = plugin;
        bars = new BarsOverlay(plugin) { TextLayer = textLayer, Mark = (bar, at, size) => MarkBlock(IdOf(bar), at, size) };
        meter = new MeterWindow(plugin);
        damageNumbers = new DamageNumbers(plugin);
        cooldownBook = new CooldownBook(plugin);
        MeterClient.ActionUsed += OnLastCast;
        StartBoss();
        MeterClient.HealSeen += OnHealSeen;
        StartNameplates();
        StartHoverCast();
        // Infobulles : polices demandées dès le lancement, la première s'écrit déjà dans la bonne.
        for (var i = 0; i < tipFonts.Length; i++) tipFonts[i] = new TipFonts(TipSize(i == 1));
    }

    internal string SayJournal() => meter.Say();
    internal void SampleJournal(Vector2 min, Vector2 max, bool detail) => meter.Sample(min, max, detail);
    internal void SampleFly(Vector2 min, Vector2 max) => damageNumbers.Sample(min, max);

    public void Dispose()
    {
        RestoreMenu();
        foreach (var set in tipFonts) set?.Dispose();
        gray.Dispose();
        stackIcons.Dispose();
        meter.Dispose();
        damageNumbers.Dispose();
        selfShape.Dispose();
        ProcArt.Dispose();
        cooldownBook.Dispose();
        MeterClient.ActionUsed -= OnLastCast;
        StopBoss();
        MeterClient.HealSeen -= OnHealSeen;
        StopNameplates();
        castHook?.Dispose();
        MouseOver(nint.Zero);
        HideMapParts(true);
    }

    private Config Config => plugin.Config;

    private sealed record Slot(Entry Entry, State State, bool Visible, Vector4? Glow = null, float BuffLeft = 0, Look? Look = null, uint StatusIcon = 0);

    public void Draw()
    {
        tips.Clear();
        meter.Need(Config.MeterEnabled, Config.BossBars.Enabled || Config.RecordFights && Plugin.Condition[ConditionFlag.BoundByDuty]);
        if (Plugin.Objects.LocalPlayer?.ClassJob.RowId is { } job && job != grayJob)
        {
            grayJob = job;
            gray.Clear();
        }

        HideMapParts();
        DrawAll();
        CutTips();
        DrawItemSource();
    }

    // Textes qui n'apparaissent qu'un instant : leur police est chargée d'avance, sinon les premiers s'écrivent dans une autre.
    private void WarmFonts()
    {
        void Warm(CdText style, int points = 0) => fonts.Prepare(style.Font, GameFontFamily.Axis, points > 0 ? points : Math.Clamp(style.Points, 8, 80), Config.ExpresswayPath);

        if (Config.SpellReady is { Enabled: true, ShowText: true }) Warm(Config.SpellReady.Style, ReadyPoints(Config.SpellReady));
        if (Config.LastCast is { Enabled: true, ShowName: true }) Warm(Config.LastCast.Name);
        if (Config.AimedCasts is { Enabled: true } aimed)
        {
            if (aimed.ShowTime) Warm(aimed.Time, (int)MathF.Round(StackPoints(aimed.Time, aimed.IconSize) * (aimed.Time.Points > 0 ? 1 : ImGuiHelpers.GlobalScale)));
            if (aimed.ShowName) Warm(aimed.Name);
            if (aimed.ShowFoe) Warm(aimed.Foe);
        }

        foreach (var group in plugin.Groups.Where(g => ForJob(g, MyJob)))
            foreach (var texts in group.Entries.Where(e => e.Kind != Kind.Cooldown).Select(e => e.TextsFor(Config, group)))
            {
                var zoom = group.IconSize * ImGuiHelpers.GlobalScale / Math.Max(1, texts.Icon);
                if (texts.ShowTime) Warm(texts.Time, (int)MathF.Round(Math.Clamp(texts.Time.Points * zoom, 8, 120)));
                if (texts.ShowStacks) Warm(texts.Stacks, (int)MathF.Round(Math.Clamp(StackPoints(texts.Stacks, texts.Icon) * zoom, 8, 120)));
            }

        if (Config.ProcAuras.Enabled)
            foreach (var aura in Config.ProcAuras.Items)
                if (aura is { Enabled: true, ShowTime: true }) Warm(aura.Time);
        foreach (var frame in new UnitFrameConfig[] { Config.PlayerFrame, Config.TargetFrame, Config.PartyFrames })
            if (frame is { Enabled: true, ShowSafe: true }) Warm(frame.Safe, SafePoints(frame.Safe, frame.Height));
        foreach (var cast in new TimerBarConfig[] { Config.CastBar, Config.TargetCast })
        {
            if (!cast.Enabled) continue;
            Warm(cast.Name);
            if (cast.ShowTime) Warm(cast.Time);
        }
    }

    private void DrawAll()
    {
        var player = Plugin.Objects.LocalPlayer;
        if (player == null
            || Plugin.Condition[ConditionFlag.WatchingCutscene]
            || Plugin.Condition[ConditionFlag.OccupiedInCutSceneEvent]
            // Cinématiques dans une instance (entre deux phases d'un combat) et interface cachée par le jeu.
            || Plugin.Condition[ConditionFlag.WatchingCutscene78]
            || Plugin.GameGui.GameUiHidden
            // Changement de zone : écran de chargement ou téléportation.
            || Plugin.Condition[ConditionFlag.BetweenAreas]
            || Plugin.Condition[ConditionFlag.BetweenAreas51]
            // Intermission en défi ou raid : le jeu cache son interface de combat sans lancer de cinématique.
            || (Config.Locked && Plugin.Condition[ConditionFlag.BoundByDuty] && GameHudHidden()))
        {
            MouseOver(nint.Zero);
            return;
        }

        WarmFonts();

        // Dialogue avec un PNJ (quête, vendeur, etc.) : tout se cache, sauf la barre d'une interaction en cours et les boutons de la mini-carte.
        if (Plugin.Condition[ConditionFlag.OccupiedInQuestEvent] || Plugin.Condition[ConditionFlag.OccupiedInEvent])
        {
            MouseOver(nint.Zero);
            if (Config.Locked && !Away("Incantation")) DrawCastBar(player, Config.AvoidWindows ? GameWindows() : new List<(Vector2 Min, Vector2 Max)>());
            DrawButton();
            return;
        }

        // Fin de l'assombrissement un peu avant la fin de l'incantation, comme sur la barre du jeu.
        casting = player.IsCasting && player.TotalCastTime > 0
                  && player.CurrentCastTime / player.TotalCastTime < Config.DarkenEnd / 100f;
        textLayer.Clear();
        if (Config.Flash) DetectUse();
        if (!Config.Locked && Config.ShowGrid) DrawGrid();

        PlaceNewGroups();
        // Cadres : les réglages de mon job ou de mon rôle, avant tout ce qui s'y attache.
        FollowRoles(CooldownList.Job(player.ClassJob.RowId));
        PlaceLinks();
        var target = Plugin.Targets.Target as IBattleChara;
        var slots = new Dictionary<Guid, List<Slot>>();
        var shown = new List<Group>();

        foreach (var group in plugin.Placed)
        {
            if (!group.Enabled || (group.JobId != 0 && group.JobId != player.ClassJob.RowId)) continue;
            if (Config.Locked && Hushed(group.CombatOnly, group.CalmOnly)) continue;
            if (Config.Locked && plugin.IsPotion(group) && !plugin.Data.HasPotion(player)) continue;

            var list = new List<Slot>();
            foreach (var entry in group.Entries)
            {
                // Anciennes options converties en règles (une fois), puis conditions de l'icône évaluées.
                if (entry.RulesVersion < IconRules.Version) IconRules.Migrate(entry);
                var state = plugin.Data.Read(entry, player, target);
                var buffLeft = plugin.Data.TrackLeft(entry, player, target) ?? 0;
                var look = plugin.Data.Evaluate(entry, state, buffLeft, player, target);
                if (entry.TrackSweep) look.EffectSweep = true;
                // Réglage de base de l'icône (toujours, si prêt, si en recharge, si utilisable), en jeu seulement ;
                // une règle « afficher » ou « cacher » qui s'applique passe avant lui.
                var baseVisible = entry.Visibility == Visibility.WhenGlowing ? Glowing(entry, state, look.Glow, entry.Kind == Kind.Cooldown && !state.Active && state.Remaining > 0)
                    : entry.Visibility == Visibility.WhenUsable
                    ? state.Active && !state.Unavailable && !state.Unusable && !state.LackMp
                    : state.Unavailable || entry.Visibility switch
                    {
                        Visibility.WhenActive => state.Active,
                        Visibility.WhenInactive => !state.Active,
                        _ => true,
                    };
                // « Toujours masquer si non débloqué » passe avant l'affichage de base et les règles.
                var locked = entry.HideLocked && entry.Kind == Kind.Cooldown && !entry.IsItem && state.Unavailable;
                var visible = !Config.Locked || (!locked && (look.Show ?? baseVisible));
                // Stylish Draw : la carte reste affichée le temps de se retourner avant de disparaître.
                if (entry.StylishDraw && Config.Locked) visible = CardHold(entry, visible);
                if (visible || !group.Collapse) list.Add(new Slot(entry, state, visible, look.Glow, buffLeft, look, look.EffectIcon && buffLeft > 0 ? plugin.Data.TrackIcon(entry, player, target) : 0));
            }

            slots[group.Key] = list;
            shown.Add(group);
        }

        boxes.Clear();
        foreach (var group in shown) Layout(group, slots, new HashSet<Guid>());

        // Joué (verrouillé) : un groupe s'efface tant qu'une fenêtre du jeu le recouvre.
        var covers = Config.Locked && Config.AvoidWindows ? GameWindows() : new List<(Vector2 Min, Vector2 Max)>();
        var origin = ImGui.GetMainViewport().Pos;
        // En premier : le cercle et le contour du personnage passent derrière tout le reste.
        if (Config.SelfGlow is { Enabled: true } glow && !Away("Surbrillance joueur") && !Hushed(glow.CombatOnly, glow.CalmOnly))
        {
            // Même pendant la mise en place, jamais par-dessus une fenêtre du jeu.
            var windows = covers;
            if (!Config.Locked && Config.AvoidWindows)
            {
                windows = GameWindows();
                tips.Clear();
            }

            selfShape.Draw(player, glow, windows);
        }

        // Derrière les icônes et les barres.
        DrawProcAuras(player, covers, Away(ProcAurasName));
        foreach (var group in shown)
        {
            if (Away(plugin.IsPotion(group) ? "Potion de combat" : "Icônes")) continue;
            var (pos, size) = boxes[group.Key];
            var min = origin + pos;
            var max = min + size;
            if (covers.Any(c => min.X < c.Max.X && max.X > c.Min.X && min.Y < c.Max.Y && max.Y > c.Min.Y)) continue;
            Faded(group.Alpha, textLayer, () => DrawGroup(group, slots[group.Key]));
        }

        if (!Away("Jauges de job"))
            bars.Draw(player, target, id => boxes.TryGetValue(id, out var b) ? b : null,
                (min, max) => covers.Any(c => min.X < c.Max.X && max.X > c.Min.X && min.Y < c.Max.Y && max.Y > c.Min.Y));

        DrawTextLayer();
        DrawLastCast(player, covers, Away("Dernier sort utilisé"));
        DrawSpellReady(player, covers, Away("Sort prêt"));
        if (!Away(AimedName)) DrawAimed(player, covers);
        if (!Away("Incantation"))
        {
            DrawCastBar(player, covers);
            DrawTargetCast(Plugin.Targets.Target ?? Plugin.Targets.SoftTarget, player, covers);
        }

        DrawGcdBar(player, covers, Away("GCD"));
        DrawBoss(covers);
        if (!Away("Barre d'expérience")) DrawExpBar(player.ClassJob.RowId, covers);
        if (!Away("Barres d'info")) DrawInfoBars(player, covers);
        if (!Away("Buffs et débuffs")) DrawAuras(player, target, covers);
        DrawMessagePlaces();
        DrawAnchor();

        damageNumbers.Draw(covers);
        meter.Draw(covers, Away("Journal"));
        DrawRoleReminder(player, covers);
        DrawButton();
        DrawQuestTeleport(covers);
        DrawQuestSay(covers);
        if (!Away("ALÉA de la zone")) DrawFates(covers);
        if (!Away("Curseur")) DrawCursorRing(player, target);
        // En dernier : la fenêtre créée après les autres se range derrière elles.
        nint overFrame = nint.Zero, overPlate = nint.Zero;
        DrawFrames(player, covers, ref overFrame);
        // Après les cadres : chaque joueur retrouve le sien.
        DrawCooldowns(covers, Away("Cooldown tracker"));
        DrawNameplates(player, covers, ref overPlate);
        MouseOver(overFrame != nint.Zero || ImGui.GetIO().WantCaptureMouse ? overFrame : overPlate, overFrame == nint.Zero);

        if (dragEntry != null) HandleEntryDrag(shown.Where(g => !plugin.IsPotion(g)).ToList(), slots);

        // Les suppressions et déplacements sont appliqués après le dessin.
        if (pending != null)
        {
            pending();
            pending = null;
            plugin.Save();
        }
    }

    // Immersion : module caché tant qu'on est sur une monture.
    private bool Away(string module) => Mounts.Away(Config, module);

    // Vrai quand la barre d'actions et la barre de PV/PM du jeu sont cachées toutes les deux.
    // Les deux sont exigées : on peut en masquer une seule dans sa disposition d'interface.
    private static bool GameHudHidden() => AddonHidden("_ActionBar") && AddonHidden("_ParameterWidget");

    private static unsafe bool AddonHidden(string name)
    {
        var addon = Addons.Find(name);
        return addon != null && !addon->IsVisible;
    }

    // Fenêtres du jeu toujours reconnues, même sans cadre de fenêtre.
    private static readonly string[] WindowNames =
    {
        "Inventory", "InventoryLarge", "InventoryExpansion", "InventoryBuddy", "InventoryRetainer", "InventoryRetainerLarge",
        "Character", "CharacterStatus", "ArmouryBoard", "AreaMap", "Journal", "JournalDetail", "RecipeNote", "FreeCompany",
        "ContentsFinder", "Teleport", "Shop", "ShopExchangeItem", "ItemSearch", "SystemMenu", "ConfigSystem", "ConfigCharacter",
        "ActionMenu", "MountNoteBook", "MinionNoteBook", "MonsterNote", "Achievement", "SocialList", "LookingForGroup",
        "RetainerList", "Bank", "GoldSaucerInfo", "MiragePrismPrismBox", "Orchestrion", "Fashion",
    };

    // Toutes les fenêtres ouvertes du jeu, menus compris : celles qui ont un cadre, et celles de la liste.
    private static unsafe List<(Vector2 Min, Vector2 Max)> GameWindows()
    {
        var result = new List<(Vector2 Min, Vector2 Max)>();
        tips.Clear();
        var viewport = ImGui.GetMainViewport().Pos;
        foreach (var name in WindowNames)
        {
            var addon = Addons.Find(name);
            if (addon == null || addon->RootNode == null || !addon->IsVisible) continue;
            var min = viewport + new Vector2(addon->X, addon->Y);
            result.Add((min, min + new Vector2(addon->RootNode->Width, addon->RootNode->Height) * addon->Scale));
        }

        var manager = FFXIVClientStructs.FFXIV.Client.UI.RaptureAtkUnitManager.Instance();
        if (manager == null) return result;
        ref var units = ref manager->AtkUnitManager.AllLoadedUnitsList;
        for (var i = 0; i < Math.Min(units.Count, units.Entries.Length); i++)
        {
            var addon = units.Entries[i].Value;
            if (addon == null || addon->RootNode == null || addon->WindowNode == null || !addon->IsVisible || addon->Scale <= 0 || !addon->WindowNode->IsVisible()) continue;
            // Les éléments fixes de l'interface (cible, barres…) commencent par « _ ».
            if (addon->Name[0] == (byte)'_') continue;
            // Sans l'ombre autour du cadre.
            var min = viewport + new Vector2(addon->X, addon->Y) + new Vector2(5 * addon->Scale);
            var max = viewport + new Vector2(addon->X, addon->Y) + new Vector2(addon->RootNode->Width, addon->RootNode->Height - 8) * addon->Scale;
            // Info-bulle : elle passe devant les modules au lieu de les cacher.
            if (max.X > min.X && max.Y > min.Y) (IsTip(addon->Name) ? tips : result).Add((min, max));
        }

        return result;
    }

    // Glisser une icône : elle se range à l'endroit où on la lâche, dans ce groupe ou un autre.
    private void HandleEntryDrag(List<Group> shown, Dictionary<Guid, List<Slot>> slots)
    {
        var entry = dragEntry!;
        var from = dragFrom!;
        var mouse = ImGui.GetMousePos();
        var origin = ImGui.GetMainViewport().Pos;
        var scale = ImGuiHelpers.GlobalScale;
        var foreground = ImGui.GetForegroundDrawList();

        Group? target = null;
        var index = 0;
        var mark = (A: Vector2.Zero, B: Vector2.Zero);

        foreach (var group in shown)
        {
            var (pos, size) = boxes[group.Key];
            var step = (group.IconSize + group.Spacing) * scale;
            var min = origin + pos - new Vector2(step / 2);
            var max = origin + pos + size + new Vector2(step / 2);
            if (mouse.X < min.X || mouse.X > max.X || mouse.Y < min.Y || mouse.Y > max.Y) continue;

            target = group;
            var count = group.Entries.Count;
            var icon = group.IconSize * scale;
            var gap = group.Spacing * scale;
            var best = float.MaxValue;
            index = count;

            for (var i = 0; i < count; i++)
            {
                var at = origin + pos + ItemOffset(group, count, i);
                var distance = Vector2.Distance(mouse, at + new Vector2(icon / 2));
                if (distance >= best) continue;
                best = distance;
                var along = group.Vertical ? mouse.Y - (at.Y + icon / 2) : mouse.X - (at.X + icon / 2);
                index = along > 0 ? i + 1 : i;
            }

            // Repère : un trait juste avant l'icône visée, ou après la dernière.
            Vector2 edge;
            if (count == 0) edge = origin + pos;
            else if (index < count) edge = origin + pos + ItemOffset(group, count, index);
            else
            {
                edge = origin + pos + ItemOffset(group, count, count - 1);
                edge += group.Vertical ? new Vector2(0, icon + gap) : new Vector2(icon + gap, 0);
            }

            var shift = gap / 2;
            mark = group.Vertical
                ? (new Vector2(edge.X, edge.Y - shift), new Vector2(edge.X + icon, edge.Y - shift))
                : (new Vector2(edge.X - shift, edge.Y), new Vector2(edge.X - shift, edge.Y + icon));
            break;
        }

        if (target != null)
            foreground.AddLine(mark.A, mark.B, ImGui.GetColorU32(new Vector4(0.25f, 0.8f, 1f, 1f)), 3f);

        // L'icône suit la souris.
        var state = slots.TryGetValue(from.Key, out var list) ? list.FirstOrDefault(x => x.Entry == entry)?.State : null;
        if (state != null)
        {
            var half = new Vector2(from.IconSize * scale / 2);
            var texture = Plugin.Textures.GetFromGameIcon(new GameIconLookup(state.Value.IconId)).GetWrapOrEmpty();
            foreground.AddImage(texture.Handle, mouse - half, mouse + half, Vector2.Zero, Vector2.One, ImGui.GetColorU32(new Vector4(1, 1, 1, 0.75f)));
        }

        if (ImGui.IsMouseDown(ImGuiMouseButton.Left)) return;

        var destination = target;
        var position = index;
        dragEntry = null;
        dragFrom = null;
        if (destination == null) return;

        pending = () =>
        {
            var old = from.Entries.IndexOf(entry);
            if (old < 0) return;
            from.Entries.RemoveAt(old);
            if (destination == from && old < position) position--;
            destination.Entries.Insert(Math.Clamp(position, 0, destination.Entries.Count), entry);
        };
    }

    // Nombre d'icônes de chaque rangée : limite propre à la rangée si elle est réglée, sinon limite du groupe, sinon tout sur une rangée.
    private static List<int> Rows(Group group, int total)
    {
        var rows = new List<int>();
        var left = Math.Max(total, 1);
        while (left > 0)
        {
            var limit = rows.Count < group.RowLimits.Count ? group.RowLimits[rows.Count] : 0;
            if (limit <= 0) limit = group.MaxPerLine;
            var n = limit > 0 ? Math.Min(limit, left) : left;
            rows.Add(n);
            left -= n;
        }

        return rows;
    }

    // Au milieu de l'écran en largeur, un peu sous le personnage, puis comme le point de fixation s'il a été déplacé. Les groupes suivants : au milieu en hauteur aussi, l'un sous l'autre s'il y en a plusieurs.
    private void PlaceNewGroups()
    {
        var screen = ImGui.GetMainViewport().Size;
        var taken = new Dictionary<uint, float>();
        foreach (var group in plugin.Groups)
        {
            if (!group.AutoPlace) continue;
            var size = BoxSize(group, Math.Max(group.Entries.Count, 1));
            var y = screen.Y * 0.7056f;
            if (group.Centered)
            {
                y = taken.TryGetValue(group.JobId, out var low) ? low : (screen.Y - size.Y) / 2;
                taken[group.JobId] = y + size.Y + 8 * ImGuiHelpers.GlobalScale;
            }

            group.Position = new Vector2(Snap((screen.X - size.X) / 2), Snap(y)) + (plugin.Profile.Anchor?.Moved ?? Vector2.Zero);
        }
    }

    internal static Vector2 BoxSize(Group group, int total)
    {
        if (total <= 0) return Vector2.Zero;

        var scale = ImGuiHelpers.GlobalScale;
        var icon = group.IconSize * scale;
        var gap = group.Spacing * scale;
        var rows = Rows(group, total);
        var per = rows.Max();
        var lines = rows.Count;
        var along = per * icon + (per - 1) * gap;
        var across = lines * icon + (lines - 1) * gap;
        return group.Vertical ? new Vector2(across, along) : new Vector2(along, across);
    }

    private static float Factor(Group group) => group.Align switch { Align.Start => 0f, Align.End => 1f, _ => 0.5f };

    // Position d'une icône dans le groupe ; chaque rangée suit l'alignement choisi.
    private static Vector2 ItemOffset(Group group, int total, int index)
    {
        var step = (group.IconSize + group.Spacing) * ImGuiHelpers.GlobalScale;
        var rows = Rows(group, total);
        var per = rows.Max();
        var line = 0;
        var start = 0;
        while (line < rows.Count - 1 && index >= start + rows[line]) { start += rows[line]; line++; }
        var inLine = rows[line];
        var along = (index - start) * step + (per - inLine) * step * Factor(group);
        var across = line * step;
        return group.Vertical ? new Vector2(across, along) : new Vector2(along, across);
    }

    private (Vector2 Pos, Vector2 Size) Layout(Group group, Dictionary<Guid, List<Slot>> slots, HashSet<Guid> seen)
    {
        if (boxes.TryGetValue(group.Key, out var known)) return known;

        var count = slots[group.Key].Count;
        var size = BoxSize(group, Config.Locked ? count : Math.Max(count, 1));
        // Le groupe reste ancré au même endroit (centre, début ou fin selon l'alignement), que des icônes soient masquées ou non.
        // Seul l'axe des icônes bouge : l'autre côté reste fixe.
        var full = BoxSize(group, Math.Max(group.Entries.Count, 1));
        var shift = (full - size) * Factor(group);
        if (group.Vertical) shift.X = 0; else shift.Y = 0;
        var pos = group.Position + shift;

        var parent = plugin.Groups.FirstOrDefault(g => g.Key == group.Parent);

        // Ancré à un élément de DelvUI : il passe avant la position et l'aimantation à un autre groupe.
        if (DelvAnchors.Find(group.DelvAnchor, ImGui.GetMainViewport().Size) is { } element)
        {
            var middle = element.Pos + element.Size / 2;
            pos = group.DelvSide switch
            {
                Side.Above => new Vector2(middle.X - size.X / 2, element.Pos.Y - size.Y),
                Side.Below => new Vector2(middle.X - size.X / 2, element.Pos.Y + element.Size.Y),
                Side.Left => new Vector2(element.Pos.X - size.X, middle.Y - size.Y / 2),
                _ => new Vector2(element.Pos.X + element.Size.X, middle.Y - size.Y / 2),
            } + group.DelvOffset;
        }
        else if (parent != null && slots.ContainsKey(parent.Key) && seen.Add(group.Key))
        {
            var p = Layout(parent, slots, seen);
            var gap = group.Spacing * ImGuiHelpers.GlobalScale;
            var center = p.Pos + p.Size / 2;
            // Groupe aimanté : centré sur le parent comme s'il était complet, puis décalé selon l'alignement quand des icônes sont masquées.
            var midX = group.Vertical ? center.X - size.X / 2 : center.X - full.X / 2 + shift.X;
            var midY = group.Vertical ? center.Y - full.Y / 2 + shift.Y : center.Y - size.Y / 2;
            pos = group.Side switch
            {
                Side.Above => new Vector2(midX, p.Pos.Y - size.Y - gap),
                Side.Below => new Vector2(midX, p.Pos.Y + p.Size.Y + gap),
                Side.Left => new Vector2(p.Pos.X - size.X - gap, midY),
                _ => new Vector2(p.Pos.X + p.Size.X + gap, midY),
            };
        }

        return boxes[group.Key] = (pos, size);
    }

    private void DrawGroup(Group group, List<Slot> list)
    {
        var (pos, size) = boxes[group.Key];
        if (size.X <= 0 || size.Y <= 0) return;

        var icon = new Vector2(group.IconSize * ImGuiHelpers.GlobalScale);
        var origin = ImGui.GetMainViewport().Pos + pos;

        var flags = ImGuiWindowFlags.NoDecoration | ImGuiWindowFlags.NoBackground | ImGuiWindowFlags.NoMove
                    | ImGuiWindowFlags.NoSavedSettings | ImGuiWindowFlags.NoFocusOnAppearing | ImGuiWindowFlags.NoNav;
        // En jeu, seule la potion se clique ; les autres icônes laissent passer la souris.
        var drink = Config.Locked && plugin.IsPotion(group) && list.Any(s => s.Visible);
        if (Config.Locked && !drink) flags |= ImGuiWindowFlags.NoInputs;

        ImGuiHelpers.ForceNextWindowMainViewport();
        ImGui.SetNextWindowPos(origin, ImGuiCond.Always);
        ImGui.SetNextWindowSize(size, ImGuiCond.Always);
        ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, Vector2.Zero);
        ImGui.PushStyleVar(ImGuiStyleVar.WindowMinSize, Vector2.One);

        if (ImGui.Begin($"##jolie{group.Key}", flags))
        {
            // Les fenêtres des groupes restent tout au fond : la couche des textes passe toujours devant elles.
            ImGuiP.BringWindowToDisplayBack(ImGuiP.GetCurrentWindow());
            var total = list.Count;
            var index = 0;
            // Déverrouillé : le groupe entier se tire à la souris. Vide, il garde une case pour rester visible.
            if (!Config.Locked && total == 0)
            {
                ImGui.GetWindowDrawList().AddRectFilled(origin, origin + size, ImGui.GetColorU32(new Vector4(0.13f, 0.13f, 0.13f, 0.8f)));
                ImGui.SetCursorScreenPos(origin);
                ImGui.InvisibleButton("##vide", size);
                RightClick(() => plugin.Settings.Focus(group));
                DragGroup(group);
            }

            foreach (var slot in list)
            {
                var at = origin + ItemOffset(group, total, index++);
                if (slot.Visible) DrawIcon(group, slot, at, icon);
                if (slot.Visible && Config.Locked && Config.Tooltips) Tooltip(slot, at, icon);
                if (!Config.Locked) EntryMenu(group, slot, at, icon);
                if (drink && slot.Visible)
                {
                    ImGui.SetCursorScreenPos(at);
                    if (ImGui.InvisibleButton("##boire", icon) && Plugin.Objects.LocalPlayer is { } me) plugin.Data.DrinkPotion(me);
                    if (ImGui.IsItemHovered())
                    {
                        ImGui.SetMouseCursor(ImGuiMouseCursor.Hand);
                        ImGui.GetWindowDrawList().AddRectFilled(at, at + icon, ImGui.GetColorU32(new Vector4(1, 1, 1, ImGui.IsItemActive() ? 0.05f : 0.18f)), 4 * ImGuiHelpers.GlobalScale);
                    }
                }
            }
        }

        ImGui.End();
        ImGui.PopStyleVar(2);
    }

    // Sur la case qui vient d'être dessinée : glisser déplace le groupe (et tout ce qui le suit), cliquer ouvre ses réglages.
    private void DragGroup(Group group)
    {
        if (dragEntry != null) return;
        if (ImGui.IsItemHovered() || ImGui.IsItemActive())
        {
            var block = BlockBox(group);
            var at = ImGui.GetMainViewport().Pos + block.Pos;
            ImGui.SetMouseCursor(ImGuiMouseCursor.ResizeAll);
            // Collé à un autre groupe : le tirer le détache, rien d'autre ne suit.
            if (RootOf(group) == group) MarkBlock(IdOf(group), at, block.Size);
            else PlateBorder(at, at + block.Size, 2, Ui.Gold, ImGui.GetForegroundDrawList());
        }

        if (ImGui.IsItemActive() && ImGui.IsMouseDragging(ImGuiMouseButton.Left))
        {
            if (dragging != group.Key)
            {
                dragging = group.Key;
                group.Parent = null; // glisser un groupe le détache
                group.DelvAnchor = 0;
                dragRaw = boxes[group.Key].Pos + ImGui.GetMouseDragDelta(ImGuiMouseButton.Left);
            }
            else
            {
                dragRaw += ImGui.GetIO().MouseDelta;
            }

            group.AutoPlace = false;
            group.Position = Config.SnapToGrid ? SnapToGrid(dragRaw, boxes[group.Key].Size, Config.GridSize) : dragRaw;
        }

        if (!ImGui.IsItemDeactivated()) return;

        if (dragging == group.Key)
        {
            TrySnap(group);
            dragging = null;
            plugin.Save();
        }
        else if (ImGui.IsItemHovered())
        {
            plugin.Settings.Focus(group);
        }
    }

    // Grille centrée sur l'écran : le centre de l'élément s'aimante aux traits.
    internal static Vector2 SnapToGrid(Vector2 pos, Vector2 size, int grid)
    {
        var screen = ImGui.GetMainViewport().Size;
        var step = Math.Max(10, grid);
        var threshold = 10 * ImGuiHelpers.GlobalScale;

        float Snap(float center, float middle)
        {
            var line = middle + MathF.Round((center - middle) / step) * step;
            return MathF.Abs(center - line) <= threshold ? line : center;
        }

        var center = pos + size / 2;
        return new Vector2(Snap(center.X, screen.X / 2), Snap(center.Y, screen.Y / 2)) - size / 2;
    }

    private void DrawGrid()
    {
        var viewport = ImGui.GetMainViewport();
        var draw = ImGui.GetBackgroundDrawList();
        var origin = viewport.Pos;
        var size = viewport.Size;
        var center = origin + size / 2;
        var step = Math.Max(10, Config.GridSize);
        // Chaque ligne a son ombre : visible sur un décor clair comme sur un décor sombre.
        var faint = ImGui.GetColorU32(new Vector4(1, 1, 1, 0.14f));
        var shade = ImGui.GetColorU32(new Vector4(0, 0, 0, 0.14f));
        var accent = ImGui.GetColorU32(new Vector4(0.25f, 0.8f, 1, 0.45f));
        var dark = ImGui.GetColorU32(new Vector4(0, 0, 0, 0.25f));

        void Upright(float x, float wide, uint color, uint under)
        {
            x = MathF.Round(x - wide / 2);
            draw.AddRectFilled(new Vector2(x - 1, origin.Y), new Vector2(x + wide + 1, origin.Y + size.Y), under);
            draw.AddRectFilled(new Vector2(x, origin.Y), new Vector2(x + wide, origin.Y + size.Y), color);
        }

        void Level(float y, float wide, uint color, uint under)
        {
            y = MathF.Round(y - wide / 2);
            draw.AddRectFilled(new Vector2(origin.X, y - 1), new Vector2(origin.X + size.X, y + wide + 1), under);
            draw.AddRectFilled(new Vector2(origin.X, y), new Vector2(origin.X + size.X, y + wide), color);
        }

        for (var k = 1; k * step < size.X / 2; k++)
        {
            Upright(center.X - k * step, 1, faint, shade);
            Upright(center.X + k * step, 1, faint, shade);
        }

        for (var k = 1; k * step < size.Y / 2; k++)
        {
            Level(center.Y - k * step, 1, faint, shade);
            Level(center.Y + k * step, 1, faint, shade);
        }

        Upright(center.X, 2, accent, dark);
        Level(center.Y, 2, accent, dark);
    }

    private void TrySnap(Group group)
    {
        var (pos, size) = boxes[group.Key];
        var best = Config.GroupSnap * ImGuiHelpers.GlobalScale;

        foreach (var other in plugin.Groups)
        {
            if (other.Key == group.Key || !boxes.TryGetValue(other.Key, out var o) || IsChildOf(other, group)) continue;

            var half = size / 2;
            var oHalf = o.Size / 2;
            var center = pos + half;
            var oCenter = o.Pos + oHalf;

            foreach (var side in Enum.GetValues<Side>())
            {
                var offset = side switch
                {
                    Side.Above => new Vector2(0, -(oHalf.Y + half.Y)),
                    Side.Below => new Vector2(0, oHalf.Y + half.Y),
                    Side.Left => new Vector2(-(oHalf.X + half.X), 0),
                    _ => new Vector2(oHalf.X + half.X, 0),
                };
                var distance = Vector2.Distance(center, oCenter + offset);
                if (distance >= best) continue;
                best = distance;
                group.Parent = other.Key;
                group.Side = side;
            }
        }
    }

    private bool IsChildOf(Group group, Group ancestor)
    {
        var seen = new HashSet<Guid>();
        var current = group;
        while (current?.Parent is { } parent && seen.Add(parent))
        {
            if (parent == ancestor.Key) return true;
            current = plugin.Groups.FirstOrDefault(g => g.Key == parent);
        }

        return false;
    }

    private readonly Dictionary<Guid, (double Start, double Last)> seen = new();

    // Stylish Draw : retournement d'une carte à son arrivée (dos puis face) et à son départ (face puis dos).
    private const double FlipSeconds = 0.35;
    private sealed class CardFlip
    {
        public double Enter = -100;
        public double Leave = -1;
        public bool Shown;
    }
    private readonly Dictionary<Entry, CardFlip> cardFlips = new();

    private bool CardHold(Entry entry, bool visible)
    {
        var now = ImGui.GetTime();
        if (!cardFlips.TryGetValue(entry, out var flip))
        {
            // Première vue : pas de retournement (la carte était déjà là).
            cardFlips[entry] = new CardFlip { Shown = visible };
            return visible;
        }

        if (visible)
        {
            if (!flip.Shown || flip.Leave >= 0) { flip.Enter = now; flip.Leave = -1; flip.Shown = true; }
            return true;
        }

        if (flip.Shown && flip.Leave < 0) flip.Leave = now;
        if (flip.Leave >= 0 && now - flip.Leave < FlipSeconds) return true;
        flip.Shown = false;
        flip.Leave = -1;
        return false;
    }

    // Épaisseur du cadre de carte : l'image de l'icône se place à l'intérieur.
    private static Vector2 CardInset(float fullWidth) =>
        new(MathF.Max(2, MathF.Round(fullWidth * 0.045f)) + MathF.Max(1.5f, MathF.Round(fullWidth * 0.03f)));

    // Cadre de carte, sobre : liseré sombre à l'extérieur, liseré doré à l'intérieur ; l'épaisseur suit la taille de l'icône.
    private static void DrawCardFrame(ImDrawListPtr draw, Vector2 at, Vector2 size, float fullWidth, float alpha)
    {
        var end = at + size;
        var corner = MathF.Min(MathF.Max(2, fullWidth * 0.07f), size.X / 2);
        var dark = MathF.Max(2, MathF.Round(fullWidth * 0.045f));
        var gold = MathF.Max(1.5f, MathF.Round(fullWidth * 0.03f));
        draw.AddRect(at + new Vector2((dark - 1) / 2), end - new Vector2((dark - 1) / 2), ImGui.GetColorU32(new Vector4(0.05f, 0.04f, 0.08f, 0.95f * alpha)), corner, ImDrawFlags.None, dark);
        draw.AddRect(at + new Vector2(dark + (gold - 1) / 2), end - new Vector2(dark + (gold - 1) / 2), ImGui.GetColorU32(new Vector4(0.85f, 0.72f, 0.4f, 0.95f * alpha)), corner, ImDrawFlags.None, gold);
    }

    // Descente de l'image dans le cadre (un peu plus bas, le bas passe sous le cadre).
    private static Vector2 CardDrop(Vector2 size, float fullWidth) => new(0, MathF.Min(size.Y * 0.06f, CardInset(fullWidth).Y * 0.8f));

    private void DrawCardBack(ImDrawListPtr draw, Vector2 at, Vector2 size, float fullWidth, float alpha)
    {
        // Le dos est un peu plus fin que la face.
        var thinner = size.X * 0.88f;
        at.X += (size.X - thinner) / 2;
        size.X = thinner;
        var corner = MathF.Min(MathF.Max(2, fullWidth * 0.07f), size.X / 2);
        Dalamud.Interface.Textures.TextureWraps.IDalamudTextureWrap? back = null;
        try { back = Plugin.Textures.GetFromManifestResource(typeof(Overlay).Assembly, "JolieAuras.TexturesCartes.art_dos.png").GetWrapOrDefault(); }
        catch { }
        // Le dos est en hauteur (57 x 100) : on garde le centre, avec les proportions de la carte (sans étirement).
        var keep = Math.Clamp(0.57f * size.Y / MathF.Max(1, fullWidth * 0.88f), 0.3f, 1f);
        // Comme la face : l'image est à l'intérieur du cadre, et le cadre est dessiné par-dessus.
        var inset = CardInset(fullWidth);
        if (back != null) draw.AddImageRounded(back.Handle, at + inset, at + size - inset, new Vector2(0, (1 - keep) / 2), new Vector2(1, (1 + keep) / 2), ImGui.GetColorU32(new Vector4(1, 1, 1, alpha)), MathF.Max(0, corner - 2));
        else draw.AddRectFilled(at + inset, at + size - inset, ImGui.GetColorU32(new Vector4(0.07f, 0.07f, 0.07f, 0.9f * alpha)), corner);
        DrawCardFrame(draw, at, size, fullWidth, alpha);
    }

    // Durée totale vue de chaque effet suivi (pour le balayage) : la plus longue vue.
    private readonly Dictionary<Entry, float> effectTotals = new();

    private void DrawIcon(Group group, Slot slot, Vector2 at, Vector2 size)
    {
        // Stylish Draw : la carte est plus haute que sa place, la zone de dessin est élargie pour que le cadre ne soit pas coupé.
        if (!slot.Entry.StylishDraw)
        {
            DrawIconInner(group, slot, at, size);
            return;
        }

        var clipDraw = ImGui.GetWindowDrawList();
        clipDraw.PushClipRect(at - size * 0.3f, at + size * 1.3f, false);
        try { DrawIconInner(group, slot, at, size); }
        finally { clipDraw.PopClipRect(); }
    }

    // Surbrillance du jeu (combo, proc), ou d'une condition. Celle du jeu ne s'affiche pas pendant la recharge : l'action n'est pas utilisable.
    private static bool Glowing(Entry entry, State state, Vector4? glow, bool cooling) => (entry.HighlightProcs && state.Highlighted && !cooling) || glow != null;

    private void DrawIconInner(Group group, Slot slot, Vector2 at, Vector2 size)
    {
        var draw = ImGui.GetWindowDrawList();
        var state = slot.State;
        // Effet suivi actif et option cochée : l'icône de l'effet remplace celle de l'action, avec son décompte.
        var look = slot.Look ?? Look.None;
        var tracking = (look.EffectIcon || look.EffectSweep) && slot.Entry.TrackBuff != 0 && slot.BuffLeft > 0;
        var effectProgress = -1f;
        if (tracking && look.EffectSweep)
        {
            effectTotals.TryGetValue(slot.Entry, out var seen);
            var known = plugin.Data.DescribedDuration(slot.Entry, slot.BuffLeft);
            var total = MathF.Max(known > 0 ? known : seen, slot.BuffLeft);
            effectTotals[slot.Entry] = MathF.Max(seen, total);
            effectProgress = Math.Clamp(1 - slot.BuffLeft / total, 0, 1);
        }
        var iconId = slot.Entry.CustomIcon != 0 ? slot.Entry.CustomIcon : state.IconId;
        // Effet à charges : sans le chiffre du jeu, notre nombre s'écrit déjà par-dessus.
        var piled = iconId == state.IconId ? state.Most : 0;
        var texture = stackIcons.Get(iconId, 1, piled) ?? Plugin.Textures.GetFromGameIcon(new GameIconLookup(iconId)).GetWrapOrEmpty();
        var cooling = !tracking && slot.Entry.Kind == Kind.Cooldown && !state.Active && state.Remaining > 0;
        if ((look.Gray || (effectProgress >= 0 && Config.GrayOnCooldown) || (!tracking && (state.Unavailable || (Config.GrayOnCooldown && cooling)))) && (stackIcons.Get(iconId, 1, piled, true) ?? gray.Get(iconId)) is { } grey) texture = grey;
        var highlighted = Glowing(slot.Entry, state, slot.Glow, cooling);
        // Avec le balayage, c'est lui qui assombrit l'icône en recharge.
        // Recharge globale en cours sur une action prête (jamais par-dessus sa propre recharge).
        var gcdActive = Config.GcdSweep && !tracking && !state.Unavailable && !cooling && state.GcdRemaining > 0 && state.GcdDuration > 0;
        var shade = state.Active || highlighted || (cooling && Config.Sweep) ? 1f : 0.35f;
        if (tracking || (look.Gray && !state.Unavailable)) shade = 1f;
        else if (state.Unavailable) shade = 0.7f; // non appris : niveaux de gris
        // Ressource manquante : couleurs conservées, assombri. Une action à charges l'est aussi pendant sa recharge (plus aucune charge).
        else if (state.Unusable && (!cooling || state.HasCharges)) shade = MathF.Min(shade, 0.45f);
        // Plusieurs charges : au moins une prête = claire (le balayage seul montre la recharge de la suivante) ; aucune = sombre + balayage.
        else if (cooling && state.HasCharges && slot.Entry.Kind == Kind.Cooldown) shade = MathF.Min(shade, 0.45f);
        // Gris pendant la recharge : le gris remplace l'assombrissement (le balayage reste).
        if (Config.GrayOnCooldown && cooling && !state.Unavailable) shade = 1f;
        if (!tracking && (gcdActive || state.CastBlocked) && Config.GcdDarken && casting) shade = MathF.Min(shade, 0.6f);
        // Transparence : celle d'une règle, sinon le réglage de base de l'icône.
        var alpha = look.Fade ?? (slot.Entry.Fade && !state.Active ? slot.Entry.FadeAlpha : 1f);
        // Apparition (fondu et/ou zoom) : le temps depuis que l'icône est (re)devenue visible.
        if ((Config.FadeIn || Config.ZoomIn) && Config.Locked)
        {
            var now = ImGui.GetTime();
            if (!seen.TryGetValue(slot.Entry.Key, out var last) || now - last.Last > 0.3) last = (now, now);
            seen[slot.Entry.Key] = (last.Start, now);
            var progress = (float)Math.Clamp((now - last.Start) / 0.25, 0, 1);
            if (Config.FadeIn) alpha *= progress;
            if (Config.ZoomIn)
            {
                var factor = 0.6f + 0.4f * (1 - (1 - progress) * (1 - progress));
                at += size * (1 - factor) / 2;
                size *= factor;
            }
        }

        // Stylish Draw : la carte se retourne (sa largeur se réduit à zéro, change de face, puis reprend sa largeur).
        var stylish = slot.Entry.StylishDraw;
        var fullWidth = size.X;
        var corner = 0f;
        if (stylish)
        {
            var squeeze = 1f;
            var faceUp = true;
            if (Config.Locked && cardFlips.TryGetValue(slot.Entry, out var flip))
            {
                var leaving = flip.Leave >= 0;
                var progress = (float)Math.Clamp((ImGui.GetTime() - (leaving ? flip.Leave : flip.Enter)) / FlipSeconds, 0, 1);
                faceUp = leaving ? progress < 0.5f : progress >= 0.5f;
                squeeze = MathF.Abs(MathF.Cos(progress * MathF.PI));
            }

            var narrowed = size.X * squeeze;
            at.X += (size.X - narrowed) / 2;
            size.X = narrowed;
            // Carte plus haute que large : +15 % en hauteur (face et dos), centré sur la place de l'icône.
            at.Y -= size.Y * 0.075f;
            size.Y *= 1.15f;
            if (narrowed < CardInset(fullWidth).X * 2 + 1) return;
            if (!faceUp)
            {
                DrawCardBack(draw, at, size, fullWidth, alpha);
                return;
            }

            corner = MathF.Min(MathF.Max(2, fullWidth * 0.07f), size.X / 2);
        }

        // Clignotement quand il reste peu de temps (effet, ou recharge qui se termine).
        if (look.Blink)
            alpha *= 0.35f + 0.65f * (0.5f + 0.5f * MathF.Sin((float)ImGui.GetTime() * look.BlinkSpeed * MathF.PI));

        // Pulsation : l'icône prête à l'emploi grossit et rétrécit doucement.
        if (look.Pulse && !state.Unavailable)
        {
            var wave = 0.5f + 0.5f * MathF.Sin((float)ImGui.GetTime() * 3f);
            var factor = 1f + 0.06f * wave;
            at -= size * (factor - 1f) / 2;
            size *= factor;
            alpha *= 0.85f + 0.15f * wave;
        }

        var tint = new Vector4(shade, shade, shade, alpha);
        var color = ImGui.GetColorU32(tint);

        var cooldown = slot.Entry.Kind == Kind.Cooldown && !tracking;
        var bordered = (Config.IconBorder || Looks.Icons > 0) && !stylish;
        if (bordered) IconPicture(draw, texture.Handle, at, size, cooldown, color);
        else if (Config.Mask)
        {
            // Même découpe carrée pour tous ; les icônes d'effet sont recadrées sur leur centre.
            var uv0 = cooldown ? new Vector2(0.04f, 0.04f) : new Vector2(0.12f, 0.21f);
            var uv1 = cooldown ? new Vector2(0.96f, 0.96f) : new Vector2(0.88f, 0.79f);
            if (stylish) draw.AddImageRounded(texture.Handle, at + CardInset(fullWidth), at + size - CardInset(fullWidth) + CardDrop(size, fullWidth), uv0 + new Vector2(0.04f, 0f), uv1 - new Vector2(0.04f, 0.08f), color, MathF.Max(0, corner - 2));
            else draw.AddImage(texture.Handle, at, at + size, uv0, uv1, color);
        }
        else
        {
            // Design de base : les icônes d'effet sont plus hautes que larges (3:4).
            var margin = cooldown ? Vector2.Zero : new Vector2(size.X / 8, 0);
            if (stylish) draw.AddImageRounded(texture.Handle, at + margin + CardInset(fullWidth), at + size - margin - CardInset(fullWidth) + CardDrop(size, fullWidth), new Vector2(0.04f, 0f), new Vector2(0.96f, 0.92f), color, MathF.Max(0, corner - 2));
            else draw.AddImage(texture.Handle, at + margin, at + size - margin, Vector2.Zero, Vector2.One, color);
        }

        if (Config.Sweep && !tracking && slot.Entry.Kind == Kind.Cooldown && state.Remaining > 0 && state.Duration > 0)
            DrawSweep(at, size, Math.Clamp(1 - state.Remaining / state.Duration, 0, 1));

        if (effectProgress >= 0) DrawSweep(at, size, effectProgress);

        // Recharge globale : seulement sur une action prête, jamais par-dessus sa propre recharge.
        if (gcdActive)
            DrawSweep(at, size, Math.Clamp(1 - state.GcdRemaining / state.GcdDuration, 0, 1));

        // Flash blanc à l'utilisation : un halo qui part du centre, grandit et s'estompe.
        if (Config.Flash && (flashes.TryGetValue(state.Id, out var started) || flashes.TryGetValue(slot.Entry.Id, out started)))
        {
            var age = (float)(ImGui.GetTime() - started);
            const float length = 0.28f;
            if (age is >= 0 and < length)
            {
                var t = age / length;
                var center = at + size / 2;
                var radius = size.X * (0.12f + 0.42f * t);
                var strength = Config.FlashIntensity / 100f * (1 - t);
                draw.PushClipRect(at, at + size, true);
                for (var layer = 0; layer < 6; layer++)
                {
                    var r = radius * (1 - layer * 0.15f);
                    draw.AddCircleFilled(center, r, ImGui.GetColorU32(new Vector4(1, 1, 1, Math.Clamp(strength * 0.38f, 0, 1))), 32);
                }

                draw.PopClipRect();
            }
        }

        // Stylish Draw : le cadre de carte remplace celui du jeu.
        if (stylish) DrawCardFrame(draw, at, size, fullWidth, alpha);
        else if (bordered) IconEdge(at, size, alpha);
        else if (Config.Mask) DrawPart(at, size, 0, 0);
        // Pour une action qui coûte de la mana, la portée se lit sur le coût (en rouge), pas par une croix.
        var costShown = (look.Cost != 0 ? look.Cost == 1 : slot.Entry.CostMode == 0 ? Config.ShowCost : slot.Entry.CostMode == 1) && !tracking && slot.Entry.Kind == Kind.Cooldown && !state.Unavailable
                        && state.MpCost != 0;

        // Huit images d'animation : colonnes 2 à 4 de la texture, ligne par ligne.
        if (highlighted)
        {
            var step = (int)(ImGui.GetTime() * slot.Entry.HighlightSpeed) % 8;
            if (Looks.Icons > 0 && !stylish) Looks.Glow(draw, at, at + size, slot.Glow);
            else DrawPart(at, size, 2 + step % 3, step / 3, slot.Glow);
        }

        var shownTime = slot.BuffLeft > 0 ? slot.BuffLeft : state.Remaining;
        // Buff ou débuff : ses propres textes, dessinés comme ceux de « Mes buffs ».
        var effect = slot.Entry.Kind != Kind.Cooldown && slot.BuffLeft <= 0 ? slot.Entry.TextsFor(Config, group) : null;
        if (effect != null) textLayer.Add(() => EffectText(effect, state, look.TextColor, at, size));
        if (shownTime > 0 && effect == null) textLayer.Add(() =>
        {
            var buff = slot.BuffLeft > 0 && !tracking;
            var pixels = group.IconSize * 0.68f * Math.Clamp(Config.CooldownTextSize, 40, 300) / 100f * (buff ? Math.Clamp(slot.Entry.TrackSize, 30, 300) / 100f : 1);
            var seconds = (int)MathF.Ceiling(shownTime);
            var text = Config.LongInMinutes && seconds >= 60 ? $"{seconds / 60}m" : seconds.ToString();
            // Les décalages sont proportionnels à la taille de l'icône (44 = taille de base).
            var shift = new Vector2(Config.CooldownX, Config.CooldownY) * (size.X / 44f);
            // Le texte peut déborder de l'icône s'il est décalé.
            var room = size * 0.6f;
            var textDraw = ImGui.GetWindowDrawList();
            textDraw.PushClipRect(at - room, at + size + room, false);
            WriteTime(Config.CooldownFont, pixels, text, at + size / 2 + shift, shownTime, !buff, look.TextColor ?? (buff ? slot.Entry.TrackColor : null), Config.CooldownOutlineColor, Config.CooldownOutline ? Config.CooldownOutlineWidth : 0);
            textDraw.PopClipRect();
        });

        if (state.HasCharges && !tracking && effect == null) textLayer.Add(() => DrawCharges(group, state.Charges, at, size));

        if (costShown) textLayer.Add(() => DrawCost(group, state, at, size));

        // Raccourci clavier de l'action : même emplacement que sur la barre d'action du jeu ; police, couleur et contour réglables.
        if ((slot.Entry.KeyMode == 0 ? group.KeysShown(Config) : slot.Entry.KeyMode == 1) && slot.Entry.Kind == Kind.Cooldown && KeyOf(slot) is { Length: > 0 } key)
        {
            var keyLook = Keybinds.Layout;
            var style = group.KeysStyle(Config);
            textLayer.Add(() =>
            {
                using var font = fonts.Push(style.Font.Length > 0 ? style.Font : "Axis", GameFontFamily.Axis, MathF.Max(8, keyLook.FontSize * size.X * Math.Clamp(style.Size, 40, 300) / 100f), Config.ExpresswayPath);
                var text = ImGui.CalcTextSize(key);
                var pos = at + keyLook.Anchor * size + new Vector2(style.X, style.Y) * (size.X / 44f) - new Vector2(keyLook.Column == 0 ? 0 : keyLook.Column == 1 ? text.X / 2 : text.X, keyLook.Row == 0 ? 0 : keyLook.Row == 1 ? text.Y / 2 : text.Y);
                Outlined(pos, key, style.OutlineColor, style.Outline ? style.OutlineWidth * MathF.Max(1, MathF.Round(size.X / 44)) : 0, style.Color);
            });
        }

        // Texte libre de l'icône : celui que l'utilisatrice a écrit, à la place choisie.
        if (slot.Entry.CustomText.Length > 0)
        {
            var custom = slot.Entry;
            textLayer.Add(() =>
            {
                using var font = fonts.Push(custom.CustomTextFont.Length > 0 ? custom.CustomTextFont : "Axis", GameFontFamily.Axis, MathF.Max(8, 12f / 44f * size.X * Math.Clamp(custom.CustomTextSize, 40, 300) / 100f), Config.ExpresswayPath);
                var measured = ImGui.CalcTextSize(custom.CustomText);
                var margin = size.X * 0.04f;
                var column = Math.Clamp(custom.CustomTextPlace, 0, 8) % 3;
                var row = Math.Clamp(custom.CustomTextPlace, 0, 8) / 3;
                var x = column == 0 ? margin : column == 1 ? (size.X - measured.X) / 2 : size.X - measured.X - margin;
                var y = row == 0 ? margin : row == 1 ? (size.Y - measured.Y) / 2 : size.Y - measured.Y - margin;
                var textDraw = ImGui.GetWindowDrawList();
                textDraw.PushClipRect(at - size * 0.6f, at + size * 1.6f, false);
                Outlined(at + new Vector2(x, y) + new Vector2(custom.CustomTextX, custom.CustomTextY) * (size.X / 44f), custom.CustomText, custom.CustomTextOutlineColor, custom.CustomTextOutline ? custom.CustomTextOutlineWidth * MathF.Max(1, MathF.Round(size.X / 44)) : 0, custom.CustomTextColor);
                textDraw.PopClipRect();
            });
        }

        // La croix rouge de portée est toujours au premier plan, par-dessus la surbrillance et les textes.
        if (state.OutOfRange && !costShown)
        {
            // L'image du jeu porte aussi un cadre en verre : seulement avec le cadre du jeu.
            if (stylish || bordered || !Config.Mask) Cross(at, size, alpha);
            else DrawPart(at, size, 1, 1);
        }
    }

    // Tous les textes en une seule fenêtre créée après les groupes et les barres : ils passent devant les autres icônes et barres.
    private void DrawTextLayer()
    {
        if (textLayer.Count == 0) return;
        var viewport = ImGui.GetMainViewport();
        ImGuiHelpers.ForceNextWindowMainViewport();
        ImGui.SetNextWindowPos(viewport.Pos, ImGuiCond.Always);
        ImGui.SetNextWindowSize(viewport.Size, ImGuiCond.Always);
        ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, Vector2.Zero);
        if (ImGui.Begin("##jolieaurastexts", ImGuiWindowFlags.NoDecoration | ImGuiWindowFlags.NoBackground | ImGuiWindowFlags.NoInputs | ImGuiWindowFlags.NoSavedSettings | ImGuiWindowFlags.NoFocusOnAppearing | ImGuiWindowFlags.NoNav | ImGuiWindowFlags.NoMove))
            foreach (var write in textLayer) write();
        ImGui.End();
        ImGui.PopStyleVar();
        textLayer.Clear();
    }


    // Boutons carrés fixés au cadre de la mini-carte, dans le style de ses boutons (+, -, boussole) : réglages, et panneau des jobs accroché à côté.
    // Toujours là tant que la mini-carte est affichée, même si une fenêtre du jeu (la grande carte, surtout) passe dessous.
    private unsafe void DrawButton()
    {
        if (!Config.ShowButton && !Config.ShowJobButton) return;
        var covers = new List<(Vector2 Min, Vector2 Max)>();

        // Le bouton suit la mini-carte (place et taille) ; carte cachée, bouton caché.
        var map = Addons.Find("_NaviMap");
        if (map == null || map->RootNode == null || !map->IsVisible) return;

        var scale = map->Scale;
        var viewport = ImGui.GetMainViewport();
        var size = new Vector2(MathF.Round(Math.Clamp(Config.MapButtonSize, 16, 64) * scale));
        var corner = new Vector2(map->X, map->Y) + new Vector2(map->RootNode->Width, map->RootNode->Height) * scale;
        var rectMin = viewport.Pos + corner - size + new Vector2(Config.MapButtonX, Config.MapButtonY) * scale;

        // Jolie-UI range les boutons des trois plugins en colonne, collés au cadre de la carte.
        var column = MapColumn((Config.ShowButton ? 1 : 0) + (Config.ShowJobButton ? 1 : 0));
        if (column.W > 0)
        {
            size = new Vector2(MathF.Round(column.W * scale));
            rectMin = viewport.Pos + new Vector2(map->X, map->Y) + new Vector2(column.X * scale - size.X, column.Y * scale - size.Y - column.Z * (size.Y + 2 * scale));
        }

        if (Config.ShowButton)
        {
            var (left, right) = MapSquare("##jolieaurasbutton", rectMin, size, scale, covers,
                "Jolie-Auras : clic pour ouvrir ou fermer les réglages\nClic droit : afficher ou cacher le journal de combat",
                // Un peu plus grand que les symboles de la carte : son halo compte dans l'image.
                (draw, min, max, tint) => Ui.Mog(draw, min - (max - min) * 0.09f, max + (max - min) * 0.09f, ImGui.ColorConvertU32ToFloat4(tint), Config.StripColor));
            if (left) plugin.Settings.IsOpen = !plugin.Settings.IsOpen;
            if (right)
            {
                Config.MeterHidden = !Config.MeterHidden;
                plugin.Save();
            }
        }

        // Panneau des jobs : l'icône du job actuel. Placé par rapport au bouton des réglages, il le suit donc.
        if (!Config.ShowJobButton || Plugin.Objects.LocalPlayer is not { } player) return;
        var jobIcon = Jobs.Picture(player.ClassJob.RowId);
        var step = size.X + 2 * scale;
        var beside = column.W > 0 ? rectMin - new Vector2(0, Config.ShowButton ? step : 0) : rectMin + Config.JobButtonSide switch
        {
            1 => new Vector2(step, 0),
            2 => new Vector2(0, -step),
            3 => new Vector2(0, step),
            _ => new Vector2(-step, 0),
        };
        if (MapSquare("##jolieaurasjobbutton", beside, size, scale, covers, "Jolie-Auras : clic pour ouvrir ou fermer le panneau des jobs",
                // Le symbole du job n'occupe qu'une partie de son image : agrandie pour l'accorder aux autres boutons.
                (draw, min, max, tint) => draw.AddImage(jobIcon, min - (max - min) * 0.2f, max + (max - min) * 0.2f, Vector2.Zero, Vector2.One, tint)).Left)
            plugin.ToggleJobPanel();
    }

    private static readonly Dalamud.Plugin.Ipc.ICallGateSubscriber<string, int, Vector4> Columned = Plugin.PluginInterface.GetIpcSubscriber<string, int, Vector4>("JolieUI.Buttons");

    // La place donnée par Jolie-UI : bord droit, bas, rang, taille. Taille 0 : la nôtre reste.
    private static Vector4 MapColumn(int count)
    {
        try { return Columned.HasFunction ? Columned.InvokeFunc("JolieAuras", count) : default; }
        catch (Dalamud.Plugin.Ipc.Exceptions.IpcError) { return default; } // parti entre-temps
    }

    // Un bouton de la mini-carte : fond, liserés, image et info-bulle. Renvoie les clics gauche et droit.
    private static (bool Left, bool Right) MapSquare(string id, Vector2 rectMin, Vector2 size, float scale, List<(Vector2 Min, Vector2 Max)> covers, string tip,
        Action<ImDrawListPtr, Vector2, Vector2, uint> paint)
    {
        var result = (Left: false, Right: false);
        rectMin = new Vector2(MathF.Round(rectMin.X), MathF.Round(rectMin.Y));
        var rectMax = rectMin + size;

        // Le bouton passe devant l'interface fixe, mais s'efface derrière les fenêtres que tu ouvres (comme les groupes).
        if (covers.Any(c => rectMin.X < c.Max.X && rectMax.X > c.Min.X && rectMin.Y < c.Max.Y && rectMax.Y > c.Min.Y)) return result;
        ImGuiHelpers.ForceNextWindowMainViewport();
        ImGui.SetNextWindowPos(rectMin);
        ImGui.SetNextWindowSize(size);
        ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, Vector2.Zero);
        ImGui.PushStyleVar(ImGuiStyleVar.WindowBorderSize, 0f);
        ImGui.PushStyleVar(ImGuiStyleVar.WindowMinSize, Vector2.One);
        if (ImGui.Begin(id, ImGuiWindowFlags.NoTitleBar | ImGuiWindowFlags.NoBackground | ImGuiWindowFlags.NoScrollbar | ImGuiWindowFlags.NoSavedSettings | ImGuiWindowFlags.NoMove | ImGuiWindowFlags.NoResize | ImGuiWindowFlags.NoFocusOnAppearing | ImGuiWindowFlags.NoNav | ImGuiWindowFlags.NoBringToFrontOnFocus))
        {
            var pos = ImGui.GetCursorScreenPos();
            result.Left = ImGui.InvisibleButton("##jabtn", size);
            result.Right = ImGui.IsItemClicked(ImGuiMouseButton.Right);
            var hovered = ImGui.IsItemHovered();
            var draw = ImGui.GetWindowDrawList();
            var rounding = Math.Max(2f, size.X * 0.1f);
            var line = Math.Max(1f, scale);
            // Les couleurs du thème : son fond, son filet, et le contour noir. Angles droits là où ses cadres le sont.
            if (Theme.On) rounding = 0;
            var back = Theme.On ? Ui.BackColor : new Vector4(0.15f, 0.15f, 0.15f, 1);
            if (hovered) back = Vector4.Lerp(back, Ui.Gold, 0.16f);
            draw.AddRectFilled(pos, pos + size, ImGui.GetColorU32(back with { W = Theme.On ? 0.9f : 1 }), rounding);
            draw.AddRect(pos + new Vector2(line), pos + size - new Vector2(line), ImGui.GetColorU32(Ui.Gold with { W = hovered ? 1 : 0.6f }), rounding, ImDrawFlags.None, line);
            draw.AddRect(pos, pos + size, ImGui.GetColorU32(new Vector4(0, 0, 0, 1)), rounding, ImDrawFlags.None, line);
            var pad = new Vector2(MathF.Round(size.X * 0.14f));
            paint(draw, pos + pad, pos + size - pad, ImGui.GetColorU32(new Vector4(1, 1, 1, hovered ? 1f : 0.9f)));
            if (hovered) ImGui.SetTooltip(tip);
        }

        ImGui.End();
        ImGui.PopStyleVar(3);
        return result;
    }

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern short GetAsyncKeyState(int key);

    private Vector2 ringPos;
    private bool ringPosKnown;

    // Rond qui suit le curseur : sa couleur donne ta position par rapport à la cible (jobs de mêlée : dos, flanc, face),
    // et un arc clair balaie le rond pendant la recharge globale (GCD).
    private unsafe void DrawCursorRing(IBattleChara player, IBattleChara? target)
    {
        if (!Config.CursorRing || !ImGui.IsMousePosValid()) return;
        // Clic gauche ou droit maintenu (rotation de la caméra, glisser) : le rond reste là où était le curseur au moment du clic.
        var held = ImGui.IsMouseDown(ImGuiMouseButton.Right) || (GetAsyncKeyState(0x02) & 0x8000) != 0 || ImGui.IsMouseDown(ImGuiMouseButton.Left) || (GetAsyncKeyState(0x01) & 0x8000) != 0;
        if (!held || !ringPosKnown) { ringPos = ImGui.GetMousePos(); ringPosKnown = true; }

        var color = Config.RingNoneColor;
        if (player.ClassJob.Value.Role == 2 && target != null && target.GameObjectId != player.GameObjectId && !target.IsDead)
        {
            color = SideOf(player, target) switch { PlateRuleType.FromFront => Config.RingFrontColor, PlateRuleType.FromBack => Config.RingBackColor, _ => Config.RingFlankColor };
        }

        var radius = Math.Clamp(Config.CursorRingSize, 16, 96) * ImGuiHelpers.GlobalScale / 2;
        var thick = Math.Max(2f, radius * 0.16f);
        var center = ringPos + new Vector2(Config.CursorRingDx, Config.CursorRingDy) * ImGuiHelpers.GlobalScale;
        // Jamais par-dessus la fenêtre de Jolie-Miroir.
        if (OnMirror(center, radius * 1.5f)) return;
        var draw = ImGui.GetForegroundDrawList();
        var start = -MathF.PI / 2;
        // Cercle neutre (ombre fine puis couleur « sans cible »), le cristal au nord porte la couleur de la position.
        draw.AddCircle(center, radius, ImGui.GetColorU32(new Vector4(0, 0, 0, 0.55f)), 64, thick + 2);
        draw.AddCircle(center, radius, ImGui.GetColorU32(Config.RingNoneColor), 64, thick);


        // Clic enfoncé (gauche ou droit) : un petit point au centre.
        if (held)
        {
            draw.AddCircleFilled(center, thick * 0.9f + 1, ImGui.GetColorU32(new Vector4(0, 0, 0, 0.55f)), 16);
            draw.AddCircleFilled(center, thick * 0.9f, ImGui.GetColorU32(color), 16);
        }

        var manager = ActionManager.Instance();
        if (Config.CursorRingGcd && manager != null)
        {
            foreach (var group in new[] { 57, 58 })
            {
                var gcd = manager->GetRecastGroupDetail(group);
                if (gcd == null || !Convert.ToBoolean(gcd->IsActive) || gcd->Total <= 0 || gcd->Total > 5) continue;
                var progress = Math.Clamp(gcd->Elapsed / gcd->Total, 0, 1);
                if (progress > 0.01f)
                {
                    // Fin balayage jaune le long du bord interne du cercle, de midi dans le sens des aiguilles d'une montre.
                    draw.PathArcTo(center, radius - thick * 1.1f, start, start + 2 * MathF.PI * progress, 48);
                    draw.PathStroke(ImGui.GetColorU32(new Vector4(1f, 0.85f, 0.3f, 1)), ImDrawFlags.None, Math.Max(1.5f, thick * 0.55f));
                }

                break;
            }
        }

        // Le cristal est dessiné en dernier : il passe par-dessus le balayage du GCD.
        var gem = center + new Vector2(0, -radius);
        var gh = thick * 1.9f;
        var gw = thick * 1.2f;
        var shadow = ImGui.GetColorU32(new Vector4(0, 0, 0, 0.7f));
        draw.AddQuadFilled(gem + new Vector2(0, -gh - 1.5f), gem + new Vector2(gw + 1.5f, 0), gem + new Vector2(0, gh + 1.5f), gem + new Vector2(-gw - 1.5f, 0), shadow);
        draw.AddQuadFilled(gem + new Vector2(0, -gh), gem + new Vector2(gw, 0), gem + new Vector2(0, gh), gem + new Vector2(-gw, 0), ImGui.GetColorU32(color));
    }

    private Vector2 roleRaw;
    private bool roleDragging;
    private double dissipatedAt = double.MinValue;

    // Rappels de rôle : posture de tank et nourriture. Quand l'effet manque, une grande icône en surbrillance apparaît
    // (côte à côte s'il y en a deux) ; elle disparaît dès que l'effet est actif.
    // Déverrouillé : les deux icônes sont toujours montrées et se déplacent à la souris, sur la grille comme les barres.
    private unsafe void DrawRoleReminder(IBattleChara player, List<(Vector2 Min, Vector2 Max)> covers)
    {
        var missing = new List<uint>();
        var unlocked = !Config.Locked;
        // Toujours montrés déverrouillé, pour les déplacer.
        if (!unlocked && Hushed(Config.RemindersFightOnly, !Config.RemindersInCombat)) return;
        if (Config.RoleReminder && player.ClassJob.RowId is 19 or 1 or 21 or 3 or 32 or 37)
        {
            // Posture : Iron Will (Paladin), Defiance (Guerrier), Grit (Chevalier noir), Royal Guard (Pistosabreur).
            var stance = player.ClassJob.RowId switch { 19 or 1 => 79u, 21 or 3 => 91u, 32 => 743u, _ => 1833u };
            if (unlocked || plugin.Data.BuffLeft(stance, false, player, null) == null) missing.Add(stance == 0 ? 79u : stance);
        }

        // Nourriture : l'effet « Repu » (48).
        if (Config.FoodReminder && (unlocked || plugin.Data.BuffLeft(48, false, player, null) == null)) missing.Add(48);

        // Familier : Carbuncle (Invocateur, Arcaniste) ou Eos (Érudit) ; 100000 + id de l'action d'invocation.
        if (Config.PetReminder && player.ClassJob.RowId is 26 or 27 or 28)
        {
            var hasPet = Plugin.Objects.Any(o => o.ObjectKind == Dalamud.Game.ClientState.Objects.Enums.ObjectKind.BattleNpc && o.OwnerId == player.EntityId);
            // Dissipation (791) renvoie la fée, qui revient seule à la fin de l'effet : pas de rappel, avec quelques secondes pour son retour.
            if (plugin.Data.BuffLeft(791, false, player, null) != null) dissipatedAt = ImGui.GetTime();
            if (unlocked || (!hasPet && ImGui.GetTime() - dissipatedAt > 4)) missing.Add(100000u + (player.ClassJob.RowId == 28 ? 17215u : 25798u));
        }

        // Sage : Kardia absente (statut 2604 sur toi) ; 100000 + id de l'action Kardia.
        if (Config.KardiaReminder && player.ClassJob.RowId == 40)
        {
            var hasKardia = plugin.Data.BuffLeft(2604, false, player, null) != null || plugin.Data.BuffLeft(2871, false, player, null) != null;
            if (unlocked || !hasKardia) missing.Add(100000u + 24285u);
        }

        // Danseur : pas de partenaire (statut 1823 sur soi). Seulement si un équipier est là pour le devenir.
        if (Config.PartnerReminder && player.ClassJob.RowId == 38 && player.Level >= 60 && !Plugin.ClientState.IsPvP)
        {
            if (unlocked || (plugin.Data.BuffLeft(1823, false, player, null) == null
                             && cooldownBook.Members().Any(m => !m.Self && Plugin.Objects.SearchByEntityId(m.Id) is IBattleChara { IsDead: false })))
                missing.Add(100000u + ClosedPosition);
        }

        if (missing.Count == 0) return;

        var draw = ImGui.GetBackgroundDrawList();
        var size = new Vector2(Math.Clamp(Config.RoleReminderSize, 20, 300));
        var gap = size.X * 0.2f;
        var viewport = ImGui.GetMainViewport();
        var total = new Vector2(missing.Count * size.X + (missing.Count - 1) * gap, size.Y);
        var topLeft = viewport.Pos + viewport.Size / 2 - total / 2 + Config.RoleReminderOffset;
        roleBox = total;

        // Joué : comme les icônes, le rappel s'efface sous une fenêtre du jeu (cinématique, dialogue et changement de zone sont déjà gérés plus haut).
        if (!unlocked && covers.Any(c => topLeft.X < c.Max.X && topLeft.X + total.X > c.Min.X && topLeft.Y < c.Max.Y && topLeft.Y + total.Y > c.Min.Y)) return;

        ImGui.PushStyleVar(ImGuiStyleVar.Alpha, Math.Clamp(Config.RemindersAlpha, 10, 100) / 100f);
        for (var i = 0; i < missing.Count; i++)
        {
            var at = topLeft + new Vector2(i * (size.X + gap), 0);
            var icon = missing[i] >= 100000
                ? plugin.Data.IconOf(new Entry { Kind = Kind.Cooldown, Id = missing[i] - 100000 })
                : plugin.Data.IconOf(new Entry { Kind = Kind.Buff, Id = missing[i] });
            var texture = Plugin.Textures.GetFromGameIcon(new GameIconLookup(icon)).GetWrapOrEmpty();
            // Couleurs pleines, jamais assombries.
            Looks.Icon(draw, texture.Handle, at, at + size, new Vector2(0.12f, 0.21f), new Vector2(0.88f, 0.79f), ImGui.GetColorU32(Vector4.One));
            if (Looks.Icons > 0)
            {
                Looks.Rim(draw, at, at + size);
                Looks.Glow(draw, at, at + size);
                continue;
            }

            DrawPart(at, size, 0, 0, null, draw);
            var step = (int)(ImGui.GetTime() * Config.HighlightSpeed) % 8;
            DrawPart(at, size, 2 + step % 3, step / 3, null, draw);
        }

        ImGui.PopStyleVar();

        if (!unlocked)
        {
            // Joué : un clic sur un rappel lance l'action (posture) ou utilise la nourriture la plus nombreuse de l'inventaire.
            for (var i = 0; i < missing.Count; i++)
            {
                ImGuiHelpers.ForceNextWindowMainViewport();
                ImGui.SetNextWindowPos(topLeft + new Vector2(i * (size.X + gap), 0));
                ImGui.SetNextWindowSize(size);
                ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, Vector2.Zero);
                ImGui.PushStyleVar(ImGuiStyleVar.WindowBorderSize, 0f);
                if (ImGui.Begin($"##roleclick{i}", ImGuiWindowFlags.NoTitleBar | ImGuiWindowFlags.NoBackground | ImGuiWindowFlags.NoScrollbar | ImGuiWindowFlags.NoSavedSettings | ImGuiWindowFlags.NoMove | ImGuiWindowFlags.NoResize | ImGuiWindowFlags.NoFocusOnAppearing | ImGuiWindowFlags.NoNav | ImGuiWindowFlags.NoBringToFrontOnFocus))
                {
                    if (ImGui.InvisibleButton("##click", size)) UseReminder(missing[i]);
                }

                ImGui.End();
                ImGui.PopStyleVar(2);
            }

            return;
        }

        // Fenêtre invisible par-dessus pour attraper la souris.
        ImGui.SetNextWindowPos(topLeft);
        ImGui.SetNextWindowSize(total);
        ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, Vector2.Zero);
        ImGui.PushStyleVar(ImGuiStyleVar.WindowBorderSize, 0f);
        if (ImGui.Begin("##rolereminder", ImGuiWindowFlags.NoTitleBar | ImGuiWindowFlags.NoBackground | ImGuiWindowFlags.NoScrollbar | ImGuiWindowFlags.NoSavedSettings | ImGuiWindowFlags.NoMove | ImGuiWindowFlags.NoResize | ImGuiWindowFlags.NoFocusOnAppearing | ImGuiWindowFlags.NoNav))
        {
            ImGui.InvisibleButton("##roledrag", total);
            if (ImGui.IsItemHovered() || roleDragging) MarkBlock("rappels", topLeft, total);
            RightClick(() => plugin.Settings.Show("rappels"));
            if (ImGui.IsItemActive() && ImGui.IsMouseDragging(ImGuiMouseButton.Left))
            {
                var screen = viewport.Size;
                if (!roleDragging)
                {
                    roleDragging = true;
                    roleRaw = topLeft - viewport.Pos + ImGui.GetMouseDragDelta(ImGuiMouseButton.Left);
                }
                else
                {
                    roleRaw += ImGui.GetIO().MouseDelta;
                }

                var placed = Config.SnapToGrid ? SnapToGrid(roleRaw, total, Config.GridSize) : roleRaw;
                Config.RoleReminderOffset = placed + total / 2 - screen / 2;
            }

            if (ImGui.IsItemDeactivated() && roleDragging)
            {
                roleDragging = false;
                plugin.Save();
            }
        }

        ImGui.End();
        ImGui.PopStyleVar(2);
    }

    private const uint ClosedPosition = 16006; // Position rapprochée

    // Lance l'action d'un rappel : l'effet 48 est la nourriture, les autres sont des postures de tank.

    private unsafe void UseReminder(uint status)
    {
        var manager = ActionManager.Instance();
        if (manager == null) return;
        if (status >= 100000)
        {
            // Kardia se lance sur soi-même (le Sage peut se la poser), la danse sur l'équipier ciblé.
            var target = (status - 100000) switch
            {
                24285 => Plugin.Objects.LocalPlayer?.GameObjectId,
                ClosedPosition => Plugin.Targets.Target?.GameObjectId,
                _ => null,
            } ?? 0xE0000000;
            manager->UseAction(FFXIVClientStructs.FFXIV.Client.Game.ActionType.Action, status - 100000, target);
            return;
        }

        if (status == 48)
        {
            var food = plugin.Data.BestFood();
            if (food == null) { return; }
            manager->UseAction(FFXIVClientStructs.FFXIV.Client.Game.ActionType.Item, food.Value.ActionId, 0xE0000000, 65535);
            return;
        }

        // Iron Will, Defiance, Grit, Royal Guard.
        var action = status switch { 79 => 28u, 91 => 48u, 743 => 3629u, _ => 16142u };
        manager->UseAction(FFXIVClientStructs.FFXIV.Client.Game.ActionType.Action, action);
    }

    // Coût en mana, en bas de l'icône : rose si tout va bien, rouge si la mana manque ou si la cible est trop loin.
    private void DrawCost(Group group, State state, Vector2 at, Vector2 size)
    {
        using var font = fonts.Push(Config.CostFont, GameFontFamily.Axis, group.IconSize * 0.34f * Config.CostSize / 100f, Config.ExpresswayPath);
        var text = state.MpCost < 0 ? "Tout" : state.MpCost.ToString();
        var unit = size.X / 44f;
        var textSize = ImGui.CalcTextSize(text);
        // Coin inférieur gauche, à cheval sur la bordure du bas.
        var pos = new Vector2(at.X + 1 * unit, at.Y + size.Y - textSize.Y * 0.85f)
                  + new Vector2(Config.CostX, Config.CostY) * unit;

        var draw = ImGui.GetWindowDrawList();
        draw.PushClipRect(at - size * 0.6f, at + size * 1.6f, false);
        var red = state.LackMp || state.OutOfRange;
        var edge = red ? Config.CostLackOutlineColor : Config.CostOutlineColor;
        var thick = Config.CostOutline ? Config.CostOutlineWidth * MathF.Max(1, MathF.Round(size.X / 44)) : 0;
        Outlined(pos, text, edge, thick, red ? Config.CostLackColor : Config.CostColor);
        draw.PopClipRect();
    }

    // Temps mis pour passer d'un palier au suivant, en secondes.
    private const float TierFade = 0.5f;

    // Palier du texte de recharge : taille et couleur d'où l'on vient, celles où l'on va, et l'avancée entre les deux (0 à 1).
    // Tout vient du temps restant : rien à retenir d'une image à l'autre.
    internal static (float From, float To, float Part, Vector4 Color) TierAt(Config config, float remaining)
    {
        if (!config.CooldownByTime || config.Tiers == null) return (1, 1, 1, config.CooldownColor);

        Tier? best = null, above = null;
        foreach (var tier in config.Tiers)
            if (remaining <= tier.Seconds && (best == null || tier.Seconds < best.Seconds))
                best = tier;
        if (best == null) return (1, 1, 1, config.CooldownColor);
        foreach (var tier in config.Tiers)
            if (tier.Seconds > best.Seconds && (above == null || tier.Seconds < above.Seconds))
                above = tier;

        static float Size(Tier? tier) => tier == null ? 1f : Math.Clamp(tier.SizePercent, 50, 300) / 100f;
        var part = Math.Clamp((best.Seconds - remaining) / TierFade, 0, 1);
        part = part * part * (3 - 2 * part); // départ et arrivée en douceur
        return (Size(above), Size(best), part, Vector4.Lerp(above?.Color ?? config.CooldownColor, best.Color, part));
    }

    // Temps de recharge, centré : sa taille glisse d'un palier à l'autre. Sans palier (tiers faux), taille et couleur fixes.
    private void WriteTime(string fontName, float pixels, string text, Vector2 center, float remaining, bool tiers, Vector4? color, Vector4 edge, float width)
    {
        var (from, to, part, tint) = tiers ? TierAt(Config, remaining) : (1, 1, 1, Vector4.One);
        // Polices des paliers préparées d'avance : aucune n'est chargée au moment où le texte grossit.
        if (tiers && Config.CooldownByTime && Config.Tiers != null)
            foreach (var tier in Config.Tiers) fonts.Prepare(fontName, GameFontFamily.TrumpGothic, pixels * Math.Clamp(tier.SizePercent, 50, 300) / 100f, Config.ExpresswayPath);

        var (small, large) = (Fonts.Pixels(pixels * from), Fonts.Pixels(pixels * to));
        var moving = part < 1 && small != large;
        // Pendant le passage : la plus grande des deux polices, réduite. Sinon la police à sa vraie taille, parfaitement nette.
        using var font = fonts.Push(fontName, GameFontFamily.TrumpGothic, moving ? Math.Max(small, large) : large, Config.ExpresswayPath);
        var draw = ImGui.GetWindowDrawList();
        var first = draw.VtxBuffer.Size;
        Outlined(center - ImGui.CalcTextSize(text) / 2, text, edge, width, color ?? tint);
        if (!moving) return;
        var ratio = (small + (large - small) * part) / Math.Max(small, large);
        for (var i = first; i < draw.VtxBuffer.Size; i++)
        {
            ref var vertex = ref draw.VtxBuffer.Ref(i);
            vertex.Pos = center + (vertex.Pos - center) * ratio;
        }
    }

    // Une action vient d'être utilisée quand l'un de ses groupes de recharge (GCD compris) redémarre.
    private unsafe void DetectUse()
    {
        var manager = ActionManager.Instance();
        if (manager == null) return;

        var now = ImGui.GetTime();
        var first = recasts.Count == 0; // premier passage : on note l'état sans rien déclencher
        for (var group = 0; group < 80; group++)
        {
            var detail = manager->GetRecastGroupDetail(group);
            if (detail == null) continue;

            var active = Convert.ToBoolean(detail->IsActive);
            recasts.TryGetValue(group, out var before);
            if (!first && active && (!before.Active || detail->Elapsed + 0.05f < before.Elapsed) && detail->ActionId != 0)
                flashes[detail->ActionId] = now;
            recasts[group] = (active, detail->Elapsed);
        }

        foreach (var old in flashes.Where(f => now - f.Value > 1).Select(f => f.Key).ToList()) flashes.Remove(old);
    }

    // Infobulle JolieAuras, testée à la position de la souris : la fenêtre verrouillée laisse passer les clics.
    // Souris sur une vraie fenêtre : les icônes qui sont derrière ne montrent pas leur infobulle.
    private static unsafe bool UnderWindow()
    {
        var over = ImGui.GetCurrentContext().HoveredWindow;
        return over.Handle != null && over.RootWindow.Handle != null && (over.RootWindow.Flags & ImGuiWindowFlags.NoBackground) == 0;
    }

    private static unsafe bool OnMirror(Vector2 at, float around)
    {
        ref var windows = ref ImGui.GetCurrentContext().Windows;
        for (var i = 0; i < windows.Size; i++)
        {
            var window = windows[i];
            if (!window.WasActive || window.RootWindow.Handle != window.Handle) continue;
            if (System.Runtime.InteropServices.MemoryMarshal.CreateReadOnlySpanFromNullTerminated(window.Name).IndexOf("###joliemiroirgrand"u8) < 0) continue;
            var (min, max) = (window.Pos - new Vector2(around), window.Pos + window.Size + new Vector2(around));
            return at.X > min.X && at.Y > min.Y && at.X < max.X && at.Y < max.Y;
        }

        return false;
    }

    private void Tooltip(Slot slot, Vector2 at, Vector2 size)
    {
        if (UnderWindow()) return;
        var mouse = ImGui.GetMousePos();
        if (mouse.X < at.X || mouse.Y < at.Y || mouse.X >= at.X + size.X || mouse.Y >= at.Y + size.Y) return;

        var state = slot.State;
        var facts = new List<(string, string)>();
        string kind, description;
        bool? gcd = null;
        if (slot.Entry.IsItem)
        {
            (kind, description) = ("Objet", string.Empty);
            facts.Add(("En inventaire", $"{state.Charges}"));
        }
        else if (slot.Entry.Kind == Kind.Cooldown)
        {
            (description, var recast) = plugin.Data.Describe(slot.Entry.Kind, state.Id);
            (kind, var cast, var range, var radius, gcd, var level) = plugin.Data.Facts(state.Id);
            if (level > 0) kind = kind.Length > 0 ? $"{kind}, niveau {level}" : $"Niveau {level}";
            if (recast > 0) facts.Add(("Recharge", $"{recast:0.#} s"));
            if (cast > 0) facts.Add(("Incantation", $"{cast:0.##} s"));
            if (state.MpCost > 0) facts.Add(("Coût", $"{state.MpCost} PM"));
            if (range > 0) facts.Add(("Portée", $"{range:0.#} m"));
            if (radius > 0) facts.Add(("Zone", $"{radius:0.#} m"));
        }
        else
        {
            kind = slot.Entry.Kind == Kind.Buff ? "Buff" : "Débuff";
            description = plugin.Data.Describe(slot.Entry.Kind, state.Id).Description;
        }

        TipCard(state.IconId, slot.Entry is { IsItem: false, Kind: not Kind.Cooldown }, state.Name, kind, facts, description, gcd);
    }

    // Polices d'une infobulle à sa taille : textes, nom et titres des effets.
    private sealed record TipFonts(int Size) : IDisposable
    {
        public int Big => (int)MathF.Round(Size * 22f / 18);
        public Dalamud.Interface.ManagedFontAtlas.IFontHandle Text { get; } = SettingsWindow.MakeFont(Size);
        public Dalamud.Interface.ManagedFontAtlas.IFontHandle Title { get; } = SettingsWindow.MakeFont((int)MathF.Round(Size * 22f / 18), true);
        public Dalamud.Interface.ManagedFontAtlas.IFontHandle Head { get; } = SettingsWindow.MakeFont(Size, true);

        public void Dispose()
        {
            Text.Dispose();
            Title.Dispose();
            Head.Dispose();
        }
    }

    private readonly TipFonts?[] tipFonts = new TipFonts?[2]; // actions, puis buffs et débuffs

    private int TipSize(bool tall) => (int)MathF.Round(18 * Math.Clamp(tall ? Config.TipAuraSize : Config.TipActionSize, 60, 200) / 100f);

    private TipFonts TipSet(bool tall)
    {
        ref var set = ref tipFonts[tall ? 1 : 0];
        var size = TipSize(tall);
        if (set?.Size == size) return set;
        set?.Dispose();
        return set = new TipFonts(size);
    }

    // Police choisie : la même pour tout, sinon celles des réglages.
    private IDisposable TipFace(Dalamud.Interface.ManagedFontAtlas.IFontHandle handle, int points) => Config.TipFont.Length > 0
        ? fonts.Push(Config.TipFont, GameFontFamily.Axis, points * ImGuiHelpers.GlobalScale, Config.ExpresswayPath)
        : Fonts.Push(handle, points * ImGuiHelpers.GlobalScale);

    // Fenêtre de l'infobulle, la même pour les icônes et pour les buffs et débuffs.
    // tall : un buff ou un débuff, dont l'icône est plus haute que large.
    private void TipCard(uint icon, bool tall, string name, string kind, IReadOnlyList<(string, string)> facts, string description, bool? gcd = null)
    {
        var made = TipSet(tall);
        var size = made.Size;
        Ui.PushStyle();
        ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, new Vector2(MathF.Round(size * 2 / 3f)) * ImGuiHelpers.GlobalScale);
        Ui.BeginTip();
        if (Theme.Ink && Extras.Tips) Theme.Scrap(); else Ui.Strip();
        var text = TipFace(made.Text, size);

        TooltipText.Card(icon == 0 ? null : Plugin.Textures.GetFromGameIcon(new GameIconLookup(icon)).GetWrapOrEmpty().Handle, tall, name, kind, () => TipFace(made.Title, made.Big), () => TipFace(made.Head, size), facts, description, Config.TipColor,
            Config.TipOutlineColor, Config.TipOutline ? Config.TipOutlineWidth : 0, gcd);
        text.Dispose();
        ImGui.EndTooltip();
        ImGui.PopStyleVar();
        Ui.PopStyle();
    }

    private void EffectText(EffectTexts texts, State state, Vector4? color, Vector2 at, Vector2 size)
    {
        var zoom = size.X / Math.Max(1, texts.Icon);
        var draw = ImGui.GetWindowDrawList();
        draw.PushClipRect(at - size * 3, at + size * 4, false);
        if (texts.ShowTime && state.Remaining > 0)
        {
            var style = texts.Time.Copy();
            var shift = new Vector2(Snap(texts.Time.X * zoom), Snap(texts.Time.Y * zoom));
            PlateText(style, AuraTime(state.Remaining), at + shift, size, texts.TimeAlign == Align.Center ? 0 : 3 * ImGuiHelpers.GlobalScale, texts.TimeAlign, zoom,
                color ?? (state.Remaining <= texts.Low ? texts.LowColor : style.Color));
        }

        if (texts.ShowStacks && state.HasCharges) StackText(texts.Stacks, texts.StacksAlign, texts.Icon, state.Charges, at, size, zoom);
        draw.PopClipRect();
    }

    // Comme sur la barre d'action : dans le coin, en débordant un peu, proportionnel à l'icône.
    private void DrawCharges(Group group, int charges, Vector2 at, Vector2 size)
    {
        using var font = fonts.Push(Config.StackFont, GameFontFamily.MiedingerMid, group.IconSize * 0.42f * Math.Clamp(Config.StackSize, 40, 300) / 100f, Config.ExpresswayPath);
        var text = charges.ToString();
        var shift = new Vector2(Config.StackX, Config.StackY) * (size.X / 44f);
        var corner = at + size + new Vector2(size.X * 0.04f, size.Y * 0.09f) + shift;
        var draw = ImGui.GetWindowDrawList();

        draw.PushClipRect(at - size * 0.15f - new Vector2(60) * (size.X / 44f), at + size * 1.15f + new Vector2(60) * (size.X / 44f), false);
        Outlined(corner - ImGui.CalcTextSize(text), text, Config.StackOutlineColor, Config.StackOutline ? Config.StackOutlineWidth * MathF.Max(1, MathF.Round(size.X / 40)) : 0, Config.StackColor);
        draw.PopClipRect();
    }

    // Un morceau de la texture de cadre du jeu, telle que les mods d'interface la remplacent.
    // Elle mesure 852 x 288, en cases de 96 px dont l'icône occupe les 80 px du centre.
    // Hors de portée : une croix rouge en bas à gauche, à la place de celle du jeu.
    private static void Cross(Vector2 at, Vector2 size, float alpha)
    {
        var draw = ImGui.GetWindowDrawList();
        var side = MathF.Min(size.X, size.Y);
        var (middle, arm) = (new Vector2(at.X + side * 0.13f, at.Y + size.Y - side * 0.11f), side * 0.105f);
        var (one, two) = (new Vector2(arm), new Vector2(arm, -arm));
        draw.PushClipRect(at - new Vector2(side * 0.2f), at + size + new Vector2(side * 0.2f), false);
        foreach (var (color, more, thick) in new[] { (new Vector4(0, 0, 0, alpha), 1.25f, 0.13f), (new Vector4(0.86f, 0.2f, 0.18f, alpha), 1, 0.07f) })
            foreach (var way in new[] { one, two }) draw.AddLine(middle - way * more, middle + way * more, ImGui.GetColorU32(color), side * thick);
        draw.PopClipRect();
    }

    private static void DrawPart(Vector2 at, Vector2 size, int column, int row, Vector4? tint = null, ImDrawListPtr? list = null, Dalamud.Interface.Textures.TextureWraps.IDalamudTextureWrap? frame = null)
    {
        var draw = list ?? ImGui.GetWindowDrawList();
        var texture = frame ?? Plugin.Textures.GetFromGame("ui/uld/icona_frame_hr1.tex").GetWrapOrEmpty();
        var sheet = new Vector2(852, 288);
        var uv0 = new Vector2(column * 96, row * 96) / sheet;
        var uv1 = uv0 + new Vector2(96) / sheet;
        var pad = size * 0.1f;

        // Le cadre déborde de l'icône, donc aussi de la fenêtre du groupe.
        // Dans la case, le cadre est placé 2 px trop haut par rapport au centre : on compense.
        var shift = new Vector2(0, size.Y * 2 / 80);
        var min = at - pad + shift;
        var max = at + size + pad + shift;
        draw.PushClipRect(min, max, false);
        draw.AddImage(texture.Handle, min, max, uv0, uv1, ImGui.GetColorU32(tint ?? Vector4.One));
        draw.PopClipRect();
    }

    // Avec la bordure unie : image carrée, sans les coins arrondis du jeu, posée sur les mêmes pixels que la bordure.
    private static void IconPicture(ImDrawListPtr draw, ImTextureID texture, Vector2 at, Vector2 size, bool action, uint color)
    {
        var (from, to) = (new Vector2(Snap(at.X), Snap(at.Y)), new Vector2(Snap(at.X + size.X), Snap(at.Y + size.Y)));
        Looks.Icon(draw, texture, from, to, action ? new Vector2(0.07f) : new Vector2(0.12f, 0.21f), action ? new Vector2(0.93f) : new Vector2(0.88f, 0.79f), color);
    }

    private void IconEdge(Vector2 at, Vector2 size, float alpha = 1)
    {
        if (Looks.Icons > 0) Looks.Rim(ImGui.GetWindowDrawList(), at, at + size, alpha);
        else PlateBorder(at, at + size, Config.IconBorderWidth * ImGuiHelpers.GlobalScale, Config.IconBorderColor with { W = Config.IconBorderColor.W * alpha });
    }

    // Balayage en horloge : la partie sombre est ce qu'il reste à attendre.
    // « passed » : assombrit ce qui est déjà passé, au lieu de ce qui reste.
    private static void DrawSweep(Vector2 at, Vector2 size, float progress, bool passed = false)
    {
        var draw = ImGui.GetWindowDrawList();
        var center = at + size / 2;
        var color = ImGui.GetColorU32(new Vector4(0, 0, 0, 0.65f));
        var edge = progress * MathF.Tau;
        var (start, stop) = passed ? (0, edge) : (edge, MathF.Tau);

        // Angle 0 en haut, sens horaire ; point correspondant sur le bord du carré.
        Vector2 Edge(float angle)
        {
            var way = new Vector2(MathF.Sin(angle), -MathF.Cos(angle));
            var reach = MathF.Min(
                size.X / 2 / MathF.Max(MathF.Abs(way.X), 0.0001f),
                size.Y / 2 / MathF.Max(MathF.Abs(way.Y), 0.0001f));
            return center + way * Looks.Reach(size / 2, way, reach);
        }

        // Deux morceaux d'un demi-tour au plus, pour que chaque forme reste convexe.
        for (var half = 0; half < 2; half++)
        {
            var from = MathF.Max(start, half * MathF.PI);
            var to = MathF.Min(stop, (half + 1) * MathF.PI);
            if (from >= to) continue;

            draw.PathLineTo(center);
            draw.PathLineTo(Edge(from));
            foreach (var angle in Looks.Angles(size / 2))
            {
                if (angle > from && angle < to) draw.PathLineTo(Edge(angle));
            }

            draw.PathLineTo(Edge(to));
            draw.PathFillConvex(color);
        }

        draw.AddLine(center, Edge(edge), ImGui.GetColorU32(new Vector4(1, 1, 1, 0.7f)), 1.5f);
    }

    public static readonly Vector2[] Around = { new(-1, 0), new(1, 0), new(0, -1), new(0, 1), new(-1, -1), new(1, -1), new(-1, 1), new(1, 1) };

    // Contour complet, diagonales comprises, une couche par pixel d'épaisseur : ni coin ouvert ni trou.
    private static void Outlined(Vector2 at, string text, Vector4 edge, float width, Vector4 fill)
    {
        var draw = ImGui.GetWindowDrawList();
        var outline = ImGui.GetColorU32(edge);
        for (var ring = width; ring > 0; ring--)
            foreach (var offset in Around)
                draw.AddText(at + offset * ring, outline, text);

        draw.AddText(at, ImGui.GetColorU32(fill), text);
    }

    // Pendant un combo suivi : la touche de l'étape affichée ; à défaut, celle qui ouvre ce combo.
    private string KeyOf(Slot slot)
    {
        if (slot.Entry.IsItem) return Keybinds.OfItem(slot.Entry, Plugin.Objects.LocalPlayer?.ClassJob.RowId ?? 0, plugin.Data);
        // Peinture intelligente : la touche de l'action affichée.
        if (slot.Entry.AutoPaint && GameData.CanPaint(slot.Entry) && Keybinds.Of(slot.State.Id, plugin.Data) is { Length: > 0 } paint) return paint;
        // Smart Dancing : la touche du pas à faire.
        if (slot.Entry.SmartDance && GameData.IsDanceMove(slot.State.Id)) return plugin.Data.DanceKey(slot.State.Id);
        var start = plugin.Data.OnSecondCombo(slot.Entry) ? slot.Entry.SecondCombo : plugin.Data.FangShown(slot.Entry, slot.State.Id);
        if (slot.Entry.FollowCombo && (plugin.Data.InCombo(start) || plugin.Data.OnArea(slot.Entry)) && Keybinds.Of(slot.State.Id, plugin.Data) is { Length: > 0 } key) return key;
        return Keybinds.Of(start, plugin.Data);
    }

    private void EntryMenu(Group group, Slot slot, Vector2 at, Vector2 size)
    {
        var entry = slot.Entry;
        ImGui.SetCursorScreenPos(at);
        ImGui.InvisibleButton($"##e{entry.Key}", size);
        // Majuscule : l'icône seule, pour la ranger ou la changer de groupe.
        if (dragEntry == null && dragging == null && !plugin.IsPotion(group) && ImGui.GetIO().KeyShift && ImGui.IsItemActive() && ImGui.IsMouseDragging(ImGuiMouseButton.Left))
        {
            dragEntry = entry;
            dragFrom = group;
        }

        DragGroup(group);

        // La fenêtre du groupe n'a pas de marge : on en remet une pour le menu.
        Ui.PushStyle();
        ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, new Vector2(8));
        if (ImGui.BeginPopupContextItem($"menu{entry.Key}"))
        {
            Ui.Torn();
            MenuItems(group, slot);
            ImGui.EndPopup();
        }

        ImGui.PopStyleVar();
        Ui.PopStyle();
    }

    private void MenuItems(Group group, Slot slot)
    {
        var entry = slot.Entry;

        ImGui.TextUnformatted(slot.State.Name);
        ImGui.Separator();
        if (ImGui.MenuItem("Ouvrir les réglages")) plugin.Settings.Focus(group, entry);
        ImGui.Separator();

        // Réglage de base : une règle de la section « Conditions » passe avant lui.
        var active = entry.Kind == Kind.Cooldown ? "prêt" : "actif";
        var inactive = entry.Kind == Kind.Cooldown ? "en recharge" : "absent";
        if (ImGui.MenuItem("Toujours afficher (grisé sinon)")) pending = () => entry.Visibility = Visibility.Always;
        if (ImGui.MenuItem($"Seulement si {active}")) pending = () => entry.Visibility = Visibility.WhenActive;
        if (ImGui.MenuItem($"Seulement si {inactive}")) pending = () => entry.Visibility = Visibility.WhenInactive;
        if (entry.Kind == Kind.Cooldown && ImGui.MenuItem("Seulement si utilisable")) pending = () => entry.Visibility = Visibility.WhenUsable;
        if (ImGui.MenuItem("Seulement si en surbrillance")) pending = () => entry.Visibility = Visibility.WhenGlowing;
        if (entry.Kind == Kind.Cooldown && !entry.IsItem && ImGui.MenuItem("Toujours masquer si non débloqué", string.Empty, entry.HideLocked))
            pending = () => entry.HideLocked = !entry.HideLocked;
        if (plugin.IsPotion(group)) return;
        ImGui.Separator();

        if (entry.Kind == Kind.Cooldown && ImGui.MenuItem(plugin.Data.HasArea(entry) ? "Variante de zone après un coup de zone" : "Suivre le combo", string.Empty, entry.FollowCombo))
            pending = () => entry.FollowCombo = !entry.FollowCombo;
        if (entry.Kind == Kind.Cooldown && !entry.IsItem && entry.FollowCombo && !plugin.Data.HasArea(entry))
        {
            if (ImGui.MenuItem(entry.SecondCombo == 0 ? "Suivre un deuxième combo..." : "Changer le deuxième combo..."))
                pending = () => plugin.Settings.OpenPicker(group, entry, combo: true);
            if (entry.SecondCombo != 0 && ImGui.MenuItem("Retirer le deuxième combo"))
                pending = () => entry.SecondCombo = 0;
        }

        if (GameData.OtherFang(entry) != 0 && ImGui.MenuItem("Serpent par terre !", string.Empty, entry.SnakeDown))
            pending = () => entry.SnakeDown = !entry.SnakeDown;
        var keyShown = entry.KeyMode == 0 ? group.KeysShown(Config) : entry.KeyMode == 1;
        if (entry.Kind == Kind.Cooldown && ImGui.MenuItem("Raccourci clavier", string.Empty, keyShown))
            pending = () => entry.KeyMode = keyShown == group.KeysShown(Config) ? keyShown ? 2 : 1 : 0; // l'inverse du groupe, ou retour à lui
        if (GameData.CanDance(entry) && ImGui.MenuItem("Smart Dancing", string.Empty, entry.SmartDance))
            pending = () => entry.SmartDance = !entry.SmartDance;
        if (GameData.CanPaint(entry) && ImGui.MenuItem("Peinture intelligente", string.Empty, entry.AutoPaint))
            pending = () => entry.AutoPaint = !entry.AutoPaint;
        if (entry.Kind == Kind.Cooldown && ImGui.MenuItem("Assombrir hors combo", string.Empty, entry.ComboDim))
            pending = () => entry.ComboDim = !entry.ComboDim;
        if (entry.Kind == Kind.Cooldown && ImGui.MenuItem("Remplacement automatique du jeu", string.Empty, !entry.NoAuto))
            pending = () => entry.NoAuto = !entry.NoAuto;

        if (entry.Kind == Kind.Cooldown)
        {
            if (ImGui.MenuItem(entry.Alternate == 0 ? "Action de remplacement..." : "Changer l'action de remplacement..."))
                pending = () => plugin.Settings.OpenPicker(group, entry);
            if (entry.Alternate != 0 && ImGui.MenuItem("Retirer l'action de remplacement"))
                pending = () => entry.Alternate = 0;
        }

        if (ImGui.MenuItem("Avancer")) pending = () => Shift(group, entry, -1);
        if (ImGui.MenuItem("Reculer")) pending = () => Shift(group, entry, 1);

        if (ImGui.BeginMenu("Déplacer vers"))
        {
            foreach (var other in plugin.Groups.Where(g => g.Key != group.Key))
            {
                if (ImGui.MenuItem($"{other.Name}##{other.Key}"))
                    pending = () => { group.Entries.Remove(entry); other.Entries.Add(entry); };
            }

            ImGui.EndMenu();
        }

        if (ImGui.MenuItem("Retirer")) pending = () => group.Entries.Remove(entry);
    }

    private static void Shift(Group group, Entry entry, int delta)
    {
        var from = group.Entries.IndexOf(entry);
        var to = Math.Clamp(from + delta, 0, group.Entries.Count - 1);
        group.Entries.RemoveAt(from);
        group.Entries.Insert(to, entry);
    }
}
