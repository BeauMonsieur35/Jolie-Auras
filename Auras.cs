using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Game.ClientState.Objects.Enums;
using Dalamud.Game.ClientState.Objects.Types;
using Dalamud.Interface.Textures;
using Dalamud.Interface.Utility;
using FFXIVClientStructs.FFXIV.Client.Game;

namespace JolieAuras;

// Couleur de la bordure (icônes) ou du remplissage (barres).
public enum AuraTint { Kind, Job, Single }

// Buffs et débuffs, sur soi et sur la cible : quatre blocs séparés des cadres.
public sealed class AuraConfig
{
    public bool Enabled { get; set; }
    // Cache ceux du jeu.
    public bool HideGame { get; set; } = true;
    public AuraBlock MyBuffs { get; set; } = new() { Tint = AuraTint.Job, Upward = true };
    public AuraBlock MyDebuffs { get; set; } = new() { Color = AuraBlock.Red, MineBigger = false };
    public AuraBlock TargetBuffs { get; set; } = new() { MineBigger = false };
    public AuraBlock TargetDebuffs { get; set; } = new() { Color = AuraBlock.Red, Upward = true };
    // Effets jamais affichés, d'après leur numéro dans le jeu.
    public List<uint> Hidden { get; set; } = new();
    // Chevalier noir : la durée de l'estime (Ombre vivante), rangée avec mes buffs.
    public bool Esteem { get; set; } = true;

    public AuraBlock Block(int index) => index switch { 0 => MyBuffs, 1 => MyDebuffs, 2 => TargetBuffs, _ => TargetDebuffs };
}

public sealed class AuraBlock
{
    internal static readonly Vector4 Green = new(0.36f, 0.75f, 0.38f, 1f);
    internal static readonly Vector4 Red = new(0.86f, 0.27f, 0.24f, 1f);

    public bool Show { get; set; } = true;
    // Laissé au cadre Joueur ou Cible, avec les réglages de ce cadre.
    public bool InFrame { get; set; }
    // Négative : pas encore placé.
    public Vector2 Position { get; set; } = new(-1);

    public bool Bars { get; set; }
    public int Size { get; set; } = 40;
    public bool MineBigger { get; set; } = true;
    // Ancienne taille fixe : ne sert plus qu'à calculer le pourcentage de départ.
    public int OtherSize { get; set; } = 28;
    // Taille des effets des autres, en pourcentage de la mienne (0 : pas encore calculé).
    public int OtherPercent { get; set; }
    public int OtherShare() => OtherPercent > 0 ? OtherPercent : OtherPercent = Math.Clamp((int)MathF.Round(OtherSize * 100f / Math.Max(1, Size)), 20, 100);
    public int Gap { get; set; } = 3;
    public int Max { get; set; } = 14;
    public int PerRow { get; set; } = 7;
    public Align Align { get; set; } = Align.Center;
    // Les lignes s'ajoutent vers le haut.
    public bool Upward { get; set; }
    public int Width { get; set; } = 220;
    public int Height { get; set; } = 24;
    public string Texture { get; set; } = string.Empty;
    public Vector4 BackColor { get; set; } = new(0, 0, 0, 0.55f);

    public bool CombatOnly { get; set; }
    public bool CalmOnly { get; set; } // seulement hors combat
    public int Alpha { get; set; } = 100;
    public bool OnlyMine { get; set; }
    public bool HidePermanent { get; set; } = true;
    // Seulement quand il reste peu de temps.
    public bool OnlyEnding { get; set; }
    public int Ending { get; set; } = 15;

    public AuraTint Tint { get; set; }
    public Vector4 Color { get; set; } = Green;
    public Vector4 DispelColor { get; set; } = new(0.66f, 0.40f, 0.95f, 1f);
    public Vector4 MineColor { get; set; } = new(1f, 0.85f, 0.45f, 1f);
    public bool Border { get; set; } = true;
    public int BorderWidth { get; set; } = 2;
    public Vector4 EdgeColor { get; set; } = new(0, 0, 0, 1);

    public bool ShowName { get; set; } = true;
    public CdText Name { get; set; } = new() { Font = Fonts.Expressway, Points = 15 };
    public bool ShowTime { get; set; } = true;
    public CdText Time { get; set; } = new() { Font = Fonts.Expressway, Points = 18 };
    // Sur une barre (nom à gauche, temps à droite au départ), et sur une icône (au milieu).
    public Align NameAlign { get; set; } = Align.Start;
    public Align TimeAlign { get; set; } = Align.End;
    public Align IconTimeAlign { get; set; } = Align.Center;
    public int Low { get; set; } = 5;
    public Vector4 LowColor { get; set; } = new(1f, 0.45f, 0.38f, 1f);

    // Nombre de charges. Taille 0 : elle suit celle des icônes.
    public bool ShowStacks { get; set; } = true;
    public CdText Stacks { get; set; } = new() { Font = Fonts.Expressway };
    public Align StacksAlign { get; set; } = Align.End;

    // Reprend tout, sauf la place, l'affichage et les couleurs propres au type d'effet.
    public void CopyFrom(AuraBlock other)
    {
        var (show, inside, at, up, color) = (Show, InFrame, Position, Upward, Color);
        var name = Newtonsoft.Json.JsonConvert.SerializeObject(other);
        Newtonsoft.Json.JsonConvert.PopulateObject(name, this);
        (Show, InFrame, Position, Upward, Color) = (show, inside, at, up, color);
    }
}

public sealed partial class Overlay
{
    private sealed record Aura(uint Id, uint Icon, string Name, float Left, float Total, bool Mine, Vector4 Color, uint Source, bool Off, int Order = 0, int Count = 0, int Most = 0);
    private sealed record AuraSheet(string Name, string Description, uint Icon, bool Harmful, bool Dispel, bool Lasting, bool Off, int Stacks);

    internal static readonly string[] AuraNames = { "Mes buffs", "Mes débuffs", "Buffs de la cible", "Débuffs de la cible" };
    private static readonly (uint Id, float Left, float Total)[][] AuraSamples =
    {
        new[] { (158u, 14f, 18f), (297u, 22f, 30f), (786u, 9f, 20f), (141u, 41f, 45f) },
        new[] { (18u, 9f, 15f), (14u, 18f, 30f) },
        new[] { (297u, 22f, 30f), (158u, 4f, 18f) },
        new[] { (1200u, 18f, 45f), (1201u, 31f, 45f), (1203u, 4f, 15f), (1193u, 7f, 10f) },
    };

    private readonly Dictionary<uint, AuraSheet?> auraSheets = new();
    private readonly Dictionary<uint, (bool Mine, uint Job)> auraOwners = new();
    private double auraOwnersAt;
    // Durée complète : le jeu ne donne que le temps restant, la plus longue vue est gardée.
    private readonly Dictionary<(ulong Who, uint Id, uint Source), float> auraTotals = new();
    // Ordre d'arrivée des effets affichés : chacun garde sa place jusqu'à sa fin, même s'il est posé de nouveau.
    private Dictionary<(ulong Who, uint Id, uint Source), int> auraOrder = new(), auraOrderNow = new();
    private int auraArrivals;
    private readonly Vector2?[] auraDrags = new Vector2?[4];
    // Effets vus depuis le lancement, le plus récent en dernier : proposés dans la liste à cacher.
    internal readonly List<uint> SeenAuras = new();

    // Buffs déjà suivis par une icône de mon job, relus à chaque image : supprimer ou couper l'icône suffit pour qu'ils reviennent.
    private readonly HashSet<uint> iconBuffs = new();
    private int iconBuffsAt = -1;

    internal IEnumerable<Entry> BuffIcons() =>
        plugin.Groups.Where(g => ForJob(g, MyJob)).SelectMany(g => g.Entries).Where(e => e.Kind == Kind.Buff && e.HideInBuffs);

    private bool OnIcon(uint id)
    {
        if (iconBuffsAt != ImGui.GetFrameCount())
        {
            iconBuffsAt = ImGui.GetFrameCount();
            iconBuffs.Clear();
            foreach (var entry in BuffIcons()) iconBuffs.UnionWith(plugin.Data.SameEffect(entry.Id));
        }

        return iconBuffs.Contains(id);
    }

    private static bool AuraApart(Config config, UnitFrameConfig frame, bool harmful)
    {
        if (!config.Auras.Enabled) return false;
        var first = frame == config.PlayerFrame ? 0 : frame == config.TargetFrame ? 2 : -1;
        return first >= 0 && config.Auras.Block(first + (harmful ? 1 : 0)) is { Show: true, InFrame: false };
    }

    // Un cadre Joueur ou Cible ne montre pas ce que le module affiche à part, ni les effets cachés.
    private bool AuraTaken(UnitFrameConfig frame, uint id, bool harmful) =>
        AuraApart(Config, frame, harmful) || (Config.Auras.Enabled && (frame == Config.PlayerFrame || frame == Config.TargetFrame) && Config.Auras.Hidden.Contains(id))
        || (Config.Auras.Enabled && !harmful && frame == Config.PlayerFrame && OnIcon(id));

    private AuraSheet? AuraInfo(uint id)
    {
        if (auraSheets.TryGetValue(id, out var known)) return known;
        AuraSheet? info = null;
        if (id != 0 && Plugin.DataManager.GetExcelSheet<Lumina.Excel.Sheets.Status>().TryGetRow(id, out var row) && row.Icon != 0)
            info = new AuraSheet(row.Name.ExtractText(), row.Description.ExtractText(), row.Icon, row.StatusCategory == 2, row.CanDispel, row.IsPermanent || row.IsFcBuff, row.CanStatusOff, row.MaxStacks);
        return auraSheets[id] = info;
    }

    // Qui a posé l'effet : moi (ou mon familier), et sinon son job.
    private (bool Mine, uint Job) AuraOwner(uint source, IBattleChara player)
    {
        if (source is 0 or 0xE0000000) return (false, 0);
        if (source == player.EntityId) return (true, player.ClassJob.RowId);
        if (ImGui.GetTime() - auraOwnersAt > 3) { auraOwners.Clear(); auraOwnersAt = ImGui.GetTime(); }
        if (auraOwners.TryGetValue(source, out var known)) return known;
        var who = Plugin.Objects.SearchByEntityId(source);
        if (who != null && who.ObjectKind != ObjectKind.Pc && who.OwnerId is not (0 or 0xE0000000))
        {
            if (who.OwnerId == player.EntityId) return auraOwners[source] = (true, player.ClassJob.RowId);
            who = Plugin.Objects.SearchByEntityId(who.OwnerId);
        }

        return auraOwners[source] = (false, who is ICharacter { ObjectKind: ObjectKind.Pc } chara ? chara.ClassJob.RowId : 0);
    }

    private static Vector4 AuraColor(AuraBlock c, AuraSheet info, bool friend, bool mine, uint job)
    {
        var kind = info is { Harmful: true, Dispel: true } && friend ? c.DispelColor : c.Color;
        return c.Tint switch
        {
            AuraTint.Single => c.Color,
            // Posé par un ennemi ou par le décor : la couleur du type d'effet.
            AuraTint.Job => mine ? c.MineColor : JobTints.Of(job) ?? kind,
            _ => kind,
        };
    }

    // Vrai si la durée de l'effet permet de le montrer.
    internal static bool AuraWanted(AuraBlock c, float left, bool lasting)
    {
        // Même règle que dans les cadres : sans durée, ou plus de dix minutes.
        var permanent = lasting || left is <= 0 or > 600;
        if (permanent) return !c.HidePermanent;
        return !c.OnlyEnding || left <= c.Ending;
    }

    private void ReadAuras(IBattleChara who, IBattleChara player, int first, List<Aura>[] lists)
    {
        var friend = who.ObjectKind == ObjectKind.Pc;
        foreach (var status in who.StatusList)
        {
            if (status.StatusId == 0 || AuraInfo(status.StatusId) is not { } info) continue;
            if (SeenAuras.Count == 0 || SeenAuras[^1] != status.StatusId)
            {
                if (!SeenAuras.Contains(status.StatusId)) SeenAuras.Add(status.StatusId);
                if (SeenAuras.Count > 200) SeenAuras.RemoveAt(0);
            }

            var at = first + (info.Harmful ? 1 : 0);
            var c = Config.Auras.Block(at);
            if (!c.Show || c.InFrame) continue;
            var left = MathF.Abs(status.RemainingTime);
            var key = (who.GameObjectId, status.StatusId, status.SourceId);
            var total = auraTotals.GetValueOrDefault(key);
            if (left > total) auraTotals[key] = total = left;
            if (Config.Auras.Hidden.Contains(status.StatusId) || (at == 0 && OnIcon(status.StatusId)) || !AuraWanted(c, left, info.Lasting)) continue;
            var (mine, job) = AuraOwner(status.SourceId, player);
            if (c.OnlyMine && !mine) continue;
            var stacks = info.Stacks > 1 ? Math.Clamp((int)status.Param, 1, info.Stacks) - 1 : 0;
            if (!auraOrder.TryGetValue(key, out var order)) order = ++auraArrivals;
            auraOrderNow[key] = order;
            lists[at].Add(new Aura(status.StatusId, info.Icon + (uint)stacks, info.Name, info.Lasting ? 0 : left, total, mine, AuraColor(c, info, friend, mine, job), status.SourceId, info.Off && !info.Harmful && first == 0, order, info.Stacks > 1 ? stacks + 1 : 0, info.Stacks));
        }
    }

    // L'estime n'est pas un effet du jeu : sa durée est dans la jauge du job. Numéro à part, qu'aucun effet n'utilise.
    private const uint EsteemId = 1_016_472, LivingShadow = 16472, EsteemName = 8229;

    private AuraSheet? EsteemInfo()
    {
        if (auraSheets.TryGetValue(EsteemId, out var known)) return known;
        AuraSheet? info = null;
        if (Plugin.DataManager.GetExcelSheet<Lumina.Excel.Sheets.Action>().TryGetRow(LivingShadow, out var row))
        {
            var name = Plugin.DataManager.GetExcelSheet<Lumina.Excel.Sheets.BNpcName>().TryGetRow(EsteemName, out var npc) ? npc.Singular.ExtractText() : string.Empty;
            info = new AuraSheet(name.Length > 0 ? char.ToUpper(name[0]) + name[1..] : row.Name.ExtractText(), plugin.Data.Describe(Kind.Cooldown, LivingShadow).Description, row.Icon, false, false, false, false, 0);
        }

        return auraSheets[EsteemId] = info;
    }

    private void ReadEsteem(IBattleChara player, List<Aura> list)
    {
        var c = Config.Auras.MyBuffs;
        if (!Config.Auras.Esteem || !c.Show || c.InFrame || player.ClassJob.RowId != 32) return;
        var left = 0f;
        try { left = Plugin.JobGauges.Get<Dalamud.Game.ClientState.JobGauge.Types.DRKGauge>().ShadowTimeRemaining / 1000f; } catch { /* jauge pas encore prête */ }
        var key = (player.GameObjectId, EsteemId, player.EntityId);
        // Finie : la prochaine repart de sa propre durée.
        if (left <= 0) { auraTotals.Remove(key); return; }
        if (EsteemInfo() is not { } info) return;
        var total = auraTotals.GetValueOrDefault(key);
        if (left > total) auraTotals[key] = total = left;
        if (!AuraWanted(c, left, false)) return;
        if (!auraOrder.TryGetValue(key, out var order)) order = ++auraArrivals;
        auraOrderNow[key] = order;
        list.Add(new Aura(EsteemId, info.Icon, info.Name, left, total, true, AuraColor(c, info, true, true, 32), player.EntityId, false, order));
    }

    private void DrawAuras(IBattleChara player, IBattleChara? target, List<(Vector2 Min, Vector2 Max)> covers)
    {
        var all = Config.Auras;
        if (!all.Enabled) return;
        if (auraTotals.Count > 400) auraTotals.Clear();
        var lists = new List<Aura>[] { new(), new(), new(), new() };
        ReadAuras(player, player, 0, lists);
        ReadEsteem(player, lists[0]);
        if (target != null && target.Address != nint.Zero) ReadAuras(target, player, 2, lists);
        // Un effet terminé est oublié : s'il revient, il arrive après les autres.
        (auraOrder, auraOrderNow) = (auraOrderNow, auraOrder);
        auraOrderNow.Clear();
        for (var i = 0; i < 4; i++)
        {
            var c = all.Block(i);
            if (!c.Show || c.InFrame) continue;
            // Déverrouillé : un exemple à la place d'un bloc vide, pour le voir et le déplacer.
            if (!Config.Locked && lists[i].Count == 0) SampleAuras(c, i, lists[i]);
            DrawAuraBlock(c, i, lists[i], covers);
        }
    }

    private void SampleAuras(AuraBlock c, int index, List<Aura> list)
    {
        for (var i = 0; i < AuraSamples[index].Length; i++)
        {
            var (id, left, total) = AuraSamples[index][i];
            if (AuraInfo(id) is not { } info) continue;
            // Les derniers viennent d'un barde et d'un danseur, pour voir la couleur de leur job.
            var mine = i < 2;
            if (!mine && c.OnlyMine) continue;
            list.Add(new Aura(id, info.Icon, info.Name, left, total, mine, AuraColor(c, info, index < 2, mine, i == 2 ? 23u : 38u), 0, false, Count: i is 0 or 2 ? 3 : 0));
        }
    }

    private static int AuraRows(AuraBlock c) => (Math.Clamp(c.Max, 1, 60) + Math.Max(1, c.PerRow) - 1) / Math.Max(1, c.PerRow);

    // Place pour le nombre maximum d'effets : le bloc ne bouge pas quand il se remplit.
    private static Vector2 AuraSize(AuraBlock c)
    {
        var scale = ImGuiHelpers.GlobalScale;
        var gap = Snap(c.Gap * scale);
        if (c.Bars) return new Vector2(Snap(c.Width * scale), c.Max * (Snap(c.Height * scale) + gap) - gap);
        var icon = Snap(c.Size * scale);
        return new Vector2(Math.Min(c.PerRow, c.Max) * (icon + gap) - gap, AuraRows(c) * (icon + gap) - gap);
    }

    // Première fois, autour du cadre et attaché à lui : mes buffs au-dessus et mes débuffs en dessous ; pour la cible, les débuffs au-dessus.
    private void PlaceAuras(AuraBlock c, int index)
    {
        if (c.Position != new Vector2(-1)) return;
        var screen = ImGui.GetMainViewport().Size;
        var side = index is 0 or 3 ? Side.Above : Side.Below;
        // Au-dessus, le nom dépasse un peu du cadre.
        var gap = (int)Snap((side == Side.Above ? 16 : 6) * ImGuiHelpers.GlobalScale);
        var frame = index < 2 ? "cadrejoueur" : "cadrecible";
        // Sans cadre : mêmes places, à gauche et à droite sous le milieu de l'écran.
        var box = (Pos: screen * new Vector2(index < 2 ? 0.36f : 0.64f, 0.68f), Size: Vector2.Zero);
        if (PieceOf(frame) is { } piece)
        {
            box = piece.Box;
            // Sous la barre d'incantation du cadre, quand il en a une.
            var unit = index < 2 ? Config.PlayerFrame : Config.TargetFrame;
            if (side == Side.Below && unit.ShowCast) gap += (int)Snap((unit.CastGap + unit.CastHeight) * ImGuiHelpers.GlobalScale);
            (Config.Links ??= new Dictionary<string, Link>())["effets" + index] = new Link { To = frame, Side = side, Gap = gap };
            linkChanged = true;
        }

        var spot = Beside(box.Pos, box.Size, AuraSize(c), side, gap, 0);
        c.Position = new Vector2(Snap(spot.X), Snap(spot.Y));
    }

    private void DrawAuraBlock(AuraBlock c, int index, List<Aura> list, List<(Vector2 Min, Vector2 Max)> covers)
    {
        PlaceAuras(c, index);
        var viewport = ImGui.GetMainViewport();
        var scale = ImGuiHelpers.GlobalScale;
        var size = AuraSize(c);
        var at = viewport.Pos + new Vector2(Snap(c.Position.X), Snap(c.Position.Y));
        if (Config.Locked && (list.Count == 0 || Hushed(c.CombatOnly, c.CalmOnly))) return;
        var shown = SortAuras(list, c.Max);
        var spots = AuraSpots(c, shown, at, size);
        var (low, high) = (at, at + size);
        if (spots.Count > 0) (low, high) = (spots.Aggregate(spots[0].At, (v, s) => Vector2.Min(v, s.At)), spots.Aggregate(spots[0].At, (v, s) => Vector2.Max(v, s.At + s.Size)));
        if (covers.Any(o => low.X < o.Max.X && high.X > o.Min.X && low.Y < o.Max.Y && high.Y > o.Min.Y)) return;

        ImGuiHelpers.ForceNextWindowMainViewport();
        ImGui.SetNextWindowPos(viewport.Pos, ImGuiCond.Always);
        ImGui.SetNextWindowSize(viewport.Size, ImGuiCond.Always);
        ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, Vector2.Zero);
        if (ImGui.Begin($"##jolieeffets{index}", ImGuiWindowFlags.NoDecoration | ImGuiWindowFlags.NoBackground | ImGuiWindowFlags.NoInputs | ImGuiWindowFlags.NoSavedSettings | ImGuiWindowFlags.NoFocusOnAppearing | ImGuiWindowFlags.NoNav | ImGuiWindowFlags.NoBringToFrontOnFocus))
        {
            if (!Config.Locked)
            {
                ImGui.GetWindowDrawList().AddRectFilled(at, at + size, ImGui.GetColorU32(new Vector4(0, 0, 0, 0.35f)));
                PlateText(new CdText { Font = Fonts.Expressway, Points = 15 }, AuraNames[index], at - new Vector2(0, 20 * scale), new Vector2(size.X, 18 * scale), 0, Align.Center, scale, Vector4.One);
            }

            ImGui.PushStyleVar(ImGuiStyleVar.Alpha, Math.Clamp(c.Alpha, 10, 100) / 100f);
            for (var i = 0; i < shown.Count; i++)
                if (c.Bars) DrawAuraBar(c, shown[i], spots[i].At, spots[i].Size, scale);
                else DrawAuraIcon(c, shown[i], spots[i].At, spots[i].Size, scale);
            ImGui.PopStyleVar();
        }

        ImGui.End();
        ImGui.PopStyleVar();
        if (!Config.Locked)
        {
            DragModule("effets" + index, at, size, c.Position, ref auraDrags[index], p => c.Position = p);
            return;
        }

        var mouse = ImGui.GetMousePos();
        for (var i = 0; i < shown.Count; i++)
        {
            var (from, box) = spots[i];
            if (mouse.X < from.X || mouse.Y < from.Y || mouse.X >= from.X + box.X || mouse.Y >= from.Y + box.Y) continue;
            if (Config.Tooltips) AuraTooltip(shown[i]);
            if (shown[i].Off) AuraClick(shown[i], from, box);
            break;
        }
    }

    // Les miens passent toujours avant ceux des autres, puis dans l'ordre d'arrivée ; sans durée, à la fin.
    private static List<Aura> SortAuras(List<Aura> list, int most) =>
        list.OrderByDescending(e => e.Mine).ThenBy(e => e.Left <= 0).ThenBy(e => e.Order).Take(Math.Clamp(most, 1, 60)).ToList();

    private static List<(Vector2 At, Vector2 Size)> AuraSpots(AuraBlock c, List<Aura> list, Vector2 at, Vector2 size)
    {
        var scale = ImGuiHelpers.GlobalScale;
        var gap = Snap(c.Gap * scale);
        var spots = new List<(Vector2, Vector2)>();
        if (c.Bars)
        {
            var bar = new Vector2(size.X, Snap(c.Height * scale));
            for (var i = 0; i < list.Count; i++)
                spots.Add((new Vector2(at.X, c.Upward ? at.Y + size.Y - (i + 1) * bar.Y - i * gap : at.Y + i * (bar.Y + gap)), bar));
            return spots;
        }

        var high = Snap(c.Size * scale);
        for (var (from, row) = (0, 0); from < list.Count; row++)
        {
            var line = list.Skip(from).Take(Math.Max(1, c.PerRow)).Select(e => c.MineBigger && !e.Mine ? Snap(c.Size * scale * c.OtherShare() / 100f) : high).ToList();
            var wide = line.Sum() + gap * (line.Count - 1);
            var tall = high;
            var x = at.X + Snap(c.Align switch { Align.Start => 0, Align.Center => (size.X - wide) / 2, _ => size.X - wide });
            var top = c.Upward ? at.Y + size.Y - tall - row * (tall + gap) : at.Y + row * (tall + gap);
            // À droite, le premier est tout à droite et les suivants se rangent vers la gauche.
            var leftward = c.Align == Align.End;
            if (leftward) x += wide;
            foreach (var side in line)
            {
                if (leftward) x -= side;
                spots.Add((new Vector2(x, top + Snap((tall - side) / 2)), new Vector2(side)));
                x += leftward ? -gap : side + gap;
            }

            from += line.Count;
        }

        return spots;
    }

    // Icône carrée et simple, sans le cadre arrondi du jeu.
    private bool AuraPicture(Aura aura, Vector2 at, Vector2 size)
    {
        // Celle d'une action remplit toute son image ; celle d'un effet est entourée de vide.
        var (from, to) = aura.Id == EsteemId ? (new Vector2(0.05f), new Vector2(0.95f)) : (new Vector2(0.12f, 0.21f), new Vector2(0.88f, 0.79f));
        Looks.Icon(ImGui.GetWindowDrawList(), EffectPicture(aura.Icon, aura.Count, aura.Most, out var write), at, at + size, from, to, ImGui.GetColorU32(Vector4.One));
        return write;
    }

    private static string AuraTime(float left) => left >= 60 ? $"{MathF.Floor(left / 60):0}m" : $"{MathF.Ceiling(left):0}";

    private void DrawAuraIcon(AuraBlock c, Aura aura, Vector2 at, Vector2 size, float scale)
    {
        var write = AuraPicture(aura, at, size);
        IconRim(c.Border, at, at + size, c.BorderWidth * scale, aura.Color, c.Border);
        // Le texte suit la taille de l'icône : plus petit sur les effets des autres.
        if (c.ShowTime && aura.Left > 0) PlateText(c.Time, AuraTime(aura.Left), at, size, c.IconTimeAlign == Align.Center ? 0 : 3 * scale, c.IconTimeAlign, size.X / MathF.Max(1, c.Size), aura.Left <= c.Low ? c.LowColor : c.Time.Color);
        if (c.ShowStacks && write) StackText(c.Stacks, c.StacksAlign, c.Size, aura.Count, at, size, size.X / MathF.Max(1, c.Size));
    }

    private void DrawAuraBar(AuraBlock c, Aura aura, Vector2 at, Vector2 size, float scale)
    {
        using var own = Looks.Of("auras");
        var icon = new Vector2(size.Y);
        var write = AuraPicture(aura, at, icon);
        var from = at with { X = at.X + icon.X };
        if (Looks.Painting) Looks.Ground(ImGui.GetWindowDrawList(), at, at + size, ImGui.GetColorU32(c.BackColor));
        else Looks.Fill(ImGui.GetWindowDrawList(), from, at + size, at, at + size, ImGui.GetColorU32(c.BackColor));
        PlateFill(c.Texture, from, at + size, aura.Left > 0 && aura.Total > 0 ? Math.Clamp(aura.Left / aura.Total, 0, 1) : 1, aura.Color, (at, at + size));
        FrameEdge(c.Border, at, at + size, c.BorderWidth * scale, c.EdgeColor);
        var (pad, box) = (6 * scale, new Vector2(size.X - icon.X, size.Y));
        var wide = 0f;
        if (c.ShowTime && aura.Left > 0) wide = PlateText(c.Time, AuraTime(aura.Left), from, box, pad, c.TimeAlign, scale, aura.Left <= c.Low ? c.LowColor : c.Time.Color).Width + pad;
        if (c.TimeAlign == c.NameAlign) wide = 0;
        if (c.ShowName) PlateText(c.Name, aura.Name, from, box, pad, c.NameAlign, scale, c.Name.Color, box.X - wide - pad * 2);
        if (c.ShowStacks && write) StackText(c.Stacks, c.StacksAlign, c.Height, aura.Count, at, icon, scale);
    }

    private void AuraTooltip(Aura aura)
    {
        if (UnderWindow()) return;
        var esteem = aura.Id == EsteemId;
        if ((esteem ? EsteemInfo() : AuraInfo(aura.Id)) is not { } info) return;
        TipCard(info.Icon, !esteem, info.Name, esteem ? "Ombre vivante" : $"{(info.Harmful ? "Débuff" : "Buff")}, ID : {aura.Id}", Array.Empty<(string, string)>(), info.Description);
    }

    // Clic droit sur un de mes buffs : le retire, comme sur ceux du jeu. La fenêtre n'existe que sous la souris.
    private static unsafe void AuraClick(Aura aura, Vector2 at, Vector2 size)
    {
        ImGuiHelpers.ForceNextWindowMainViewport();
        ImGui.SetNextWindowPos(at, ImGuiCond.Always);
        ImGui.SetNextWindowSize(size, ImGuiCond.Always);
        ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, Vector2.Zero);
        ImGui.PushStyleVar(ImGuiStyleVar.WindowMinSize, Vector2.One);
        if (ImGui.Begin("##jolieeffetsclic", ImGuiWindowFlags.NoDecoration | ImGuiWindowFlags.NoBackground | ImGuiWindowFlags.NoMove | ImGuiWindowFlags.NoSavedSettings | ImGuiWindowFlags.NoFocusOnAppearing | ImGuiWindowFlags.NoNav | ImGuiWindowFlags.NoBringToFrontOnFocus))
        {
            ImGui.InvisibleButton($"##retirer{aura.Id}", size, ImGuiButtonFlags.MouseButtonRight);
            if (ImGui.IsItemHovered() && ImGui.IsMouseReleased(ImGuiMouseButton.Right) && ImGui.IsItemDeactivated()) StatusManager.ExecuteStatusOff(aura.Id, aura.Source);
        }

        ImGui.End();
        ImGui.PopStyleVar(2);
    }
}

public sealed partial class SettingsWindow
{
    private string auraSearch = string.Empty;

    private static readonly string[] AuraTabs = { "Mes buffs", "Mes débuffs", "Buffs de la cible", "Débuffs de la cible", "Effets cachés" };

    private void DrawAuraPage(int tab)
    {
        if (tab == 4) { DrawHiddenAuras(); return; }
        var all = Config.Auras;
        var c = all.Block(tab);
        var harmful = tab % 2 == 1;
        Ui.Columns();
        if (Ui.CardButton("Apparence", "Copier partout", "Copier partout : donne ces réglages aux trois autres blocs, sauf la place et la couleur."))
        {
            for (var i = 0; i < 4; i++) if (i != tab) all.Block(i).CopyFrom(c);
            touched = true;
        }

        Seg("Où", new[] { "À part", tab < 2 ? "Cadre Joueur" : "Cadre Cible" }, c.InFrame ? 1 : 0, v => c.InFrame = v == 1, "Dans le cadre : le cadre l'affiche, avec les réglages de sa page « Effets ».");
        var apart = !c.InFrame || Ui.Collecting;
        if (apart)
        {
            Seg("Style", new[] { "Icônes", "Barres" }, c.Bars ? 1 : 0, v => c.Bars = v == 1);
            if (c.Bars)
            {
                Num("Largeur", c.Width, 50, 1000, v => c.Width = v);
                Num("Hauteur", c.Height, 4, 100, v => c.Height = v);
                One("Fond", c.BackColor, v => c.BackColor = v);
                Texture(c.Texture, v => c.Texture = v);
            }
            else
            {
                Num("Taille", c.Size, 10, 120, v => c.Size = v);
                Tog("Agrandir les miens", c.MineBigger, v => c.MineBigger = v);
                if (c.MineBigger || Ui.Collecting) Num("Taille des autres", c.OtherShare(), 20, 100, v => c.OtherPercent = v, format: "%d %%");
                Num("Par ligne", c.PerRow, 1, 30, v => c.PerRow = v);
                Seg("Alignement", LongAligns, Math.Max(0, Array.IndexOf(CdAlignValues, c.Align)), v => c.Align = CdAlignValues[v]);
            }

            Num("Écart", c.Gap, 0, 30, v => c.Gap = v);
            AlphaRow(c.Alpha, v => c.Alpha = v);
            Num("Nombre maximum", c.Max, 1, 30, v => c.Max = v);
            Seg("Se remplit vers", new[] { "Le bas", "Le haut" }, c.Upward ? 1 : 0, v => c.Upward = v == 1);
        }

        Ui.EndCard();
        if (apart) PositionCard("effets" + tab);

        Ui.SecondColumn();
        Ui.Card("Quand l'afficher");
        Tog("Affiché", c.Show, v => c.Show = v);
        if (apart) VisibleRow(c.CombatOnly, c.CalmOnly, (a, b) => (c.CombatOnly, c.CalmOnly) = (a, b));
        Tog("Cacher ceux du jeu", all.HideGame, v => all.HideGame = v, "Les miens : quand « Mes buffs » et « Mes débuffs » sont affichés tous les deux. Les effets divers (nourriture, bonus d'expérience...) restent, s'ils sont séparés dans la disposition du jeu.\nCeux de la cible : pareil, si la cible est en plusieurs morceaux dans la disposition du jeu.");
        Ui.EndCard();
        if (apart)
        {
            Ui.Card("Textes");
            if (c.Bars) TextRow("Nom", c.ShowName, v => c.ShowName = v, c.Name, c.NameAlign, v => c.NameAlign = v);
            if (c.Bars) TextRow("Temps", c.ShowTime, v => c.ShowTime = v, c.Time, c.TimeAlign, v => c.TimeAlign = v);
            else
            {
                var look = LookOf(c.Time);
                var normal = look.Normal!;
                look.Normal = () => { var start = normal(); start!.Align = Align.Center; return start; };
                if (TextRow("Temps", c.ShowTime, v => c.ShowTime = v, look, string.Empty, c.IconTimeAlign, v => c.IconTimeAlign = v)) Keep(c.Time, look);
            }

            StacksRow(c.ShowStacks, v => c.ShowStacks = v, c.Stacks, c.StacksAlign, v => c.StacksAlign = v, c.Bars ? c.Height : c.Size);
            EndingRow(c.Low, v => c.Low = v, c.LowColor, v => c.LowColor = v);
            Ui.EndCard();
        }

        if (apart)
        {
            Ui.Card("Lesquels");
            Tog("Seulement les miens", c.OnlyMine, v => c.OnlyMine = v);
            if (c == Config.Auras.MyBuffs) Tog("Estime du chevalier noir", Config.Auras.Esteem, v => Config.Auras.Esteem = v, "Le temps restant de l'estime appelée par Ombre vivante. Le jeu ne le donne pas comme un buff.");
            Tog("Cacher les permanents", c.HidePermanent, v => c.HidePermanent = v, "Postures, nourriture : effets sans durée ou de plus de dix minutes.");
            Tog("Seulement à la fin", c.OnlyEnding, v => c.OnlyEnding = v, "Un effet de 40 s reste caché, puis apparaît quand il ne lui reste que ce temps.");
            if (c.OnlyEnding || Ui.Collecting) Num("Quand il reste", c.Ending, 1, 120, v => c.Ending = v, format: "%d s");
            Ui.EndCard();

            Ui.Card(c.Bars ? "Couleur de la barre" : "Bordure");
            if (!c.Bars) { Tog("Affichée", c.Border, v => c.Border = v); Num("Épaisseur", c.BorderWidth, 1, 6, v => c.BorderWidth = v); }
            Pick("Couleur", new[] { "Selon l'effet", "Selon le job", "Une seule" }, (int)c.Tint, v => c.Tint = (AuraTint)v, "Selon le job : la couleur du job de l'allié qui l'a posé, et une couleur à part pour les miens.");
            if (c.Tint == AuraTint.Job || Ui.Collecting) One("Les miens", c.MineColor, v => c.MineColor = v);
            One(c.Tint == AuraTint.Single ? "Teinte" : harmful ? "Débuff" : "Buff", c.Color, v => c.Color = v);
            if (harmful && c.Tint != AuraTint.Single) One("À dissiper", c.DispelColor, v => c.DispelColor = v);
            if (c.Bars) Edge("Bordure", c.Border, v => c.Border = v, c.BorderWidth, 6, v => c.BorderWidth = v, c.EdgeColor, v => c.EdgeColor = v);
            Ui.EndCard();

        }

        Ui.Join();
    }

    // Liste d'exclusion : icône, nom et numéro de chaque effet.
    private void DrawHiddenAuras()
    {
        var hidden = Config.Auras.Hidden;
        Ui.Card("Effets cachés", "Jamais affichés, ni dans les blocs, ni dans les cadres Joueur et Cible.\nL'ID d'un effet se lit aussi en passant la souris dessus.");
        Ui.Row("Ajouter");
        Ui.List("Nom ou ID", () =>
        {
            if (ImGui.IsWindowAppearing()) { auraSearch = string.Empty; ImGui.SetKeyboardFocusHere(); }
            ImGui.SetNextItemWidth(-1);
            ImGui.InputTextWithHint("##aurasearch", "Rechercher", ref auraSearch, 40);
            // Sans recherche : seulement les effets vus en jeu. Tous ceux du jeu feraient une liste sans fin.
            if (auraSearch.Trim().Length == 0) ImGui.TextDisabled(plugin.Display.SeenAuras.Count == 0 ? "Aucun effet vu pour l'instant" : "Vus récemment");
            foreach (var (id, name, icon) in FindAuras(auraSearch.Trim()).ToList())
            {
                if (hidden.Contains(id)) continue;
                var at = ImGui.GetCursorScreenPos();
                var line = ImGui.GetTextLineHeight();
                if (ImGui.Selectable($"##effet{id}")) { hidden.Add(id); touched = true; }
                ImGui.GetWindowDrawList().AddImage(Plugin.Textures.GetFromGameIcon(new GameIconLookup(icon)).GetWrapOrEmpty().Handle, at, at + new Vector2(line), new Vector2(0.12f, 0.21f), new Vector2(0.88f, 0.79f));
                ImGui.GetWindowDrawList().AddText(at + new Vector2(line * 1.4f, 0), ImGui.GetColorU32(ImGuiCol.Text), name);
                ImGui.GetWindowDrawList().AddText(at + new Vector2(line * 1.8f + ImGui.CalcTextSize(name).X, 0), ImGui.GetColorU32(Ui.Muted), $"ID {id}");
            }
        });
        Ui.EndRow();

        (int, int)? edit = null;
        for (var i = 0; i < hidden.Count; i++)
        {
            var known = Plugin.DataManager.GetExcelSheet<Lumina.Excel.Sheets.Status>().TryGetRow(hidden[i], out var row);
            Ui.Row("##cache" + i);
            if (Ui.PlaceButton("Retirer##" + hidden[i])) edit = (i, 0);
            if (known && row.Icon != 0) Ui.Picture(Plugin.Textures.GetFromGameIcon(new GameIconLookup(row.Icon)).GetWrapOrEmpty());
            Ui.Word(known ? row.Name.ExtractText() : "Effet inconnu", Vector4.One);
            Ui.Word($"ID {hidden[i]}");
            Ui.EndRow();
        }

        Reorder(hidden, edit);
        // Ceux qu'une icône de mon job suit déjà : « Retirer » éteint le réglage de l'icône.
        foreach (var entry in plugin.Display.BuffIcons().ToList())
        {
            var known = Plugin.DataManager.GetExcelSheet<Lumina.Excel.Sheets.Status>().TryGetRow(entry.Id, out var row);
            Ui.Row("##icone" + entry.Key);
            if (Ui.PlaceButton("Retirer##" + entry.Key)) { entry.HideInBuffs = false; touched = true; }
            if (known && row.Icon != 0) Ui.Picture(Plugin.Textures.GetFromGameIcon(new GameIconLookup(row.Icon)).GetWrapOrEmpty());
            Ui.Word(known ? row.Name.ExtractText() : "Effet inconnu", Vector4.One);
            Ui.Word("Suivi par une icône");
            Ui.EndRow();
        }

        Ui.EndCard();
    }

    private IEnumerable<(uint Id, string Name, uint Icon)> FindAuras(string text)
    {
        var sheet = Plugin.DataManager.GetExcelSheet<Lumina.Excel.Sheets.Status>();
        if (text.Length == 0)
        {
            foreach (var id in plugin.Display.SeenAuras.AsEnumerable().Reverse())
                if (sheet.TryGetRow(id, out var seen)) yield return (id, seen.Name.ExtractText(), seen.Icon);
            yield break;
        }

        if (uint.TryParse(text, out var number))
        {
            if (sheet.TryGetRow(number, out var exact) && exact.Icon != 0) yield return (number, exact.Name.ExtractText(), exact.Icon);
            yield break;
        }

        if (text.Length < 2) yield break;
        var found = 0;
        foreach (var row in sheet)
        {
            if (row.Icon == 0 || !GameData.Found(row.Name.ExtractText(), text)) continue;
            yield return (row.RowId, row.Name.ExtractText(), row.Icon);
            if (++found == 100) yield break;
        }
    }
}
