using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility;

namespace JolieAuras;

// Élément attaché à un bord d'un autre : il le suit partout, avec un écart constant.
public sealed class Link
{
    public string To { get; set; } = string.Empty;
    public Side Side { get; set; } = Side.Right;
    // Entre les deux bords, puis décalage sur l'autre axe (centres alignés à 0).
    public int Gap { get; set; }
    public int Shift { get; set; }
    // À côté des icônes du job : décalage compté depuis le haut des icônes (faux : ancien calcul, à convertir).
    public bool FromTop { get; set; }
}

public sealed partial class Overlay
{
    // Le groupe d'icônes du job en cours, quel que soit le job.
    internal const string JobIcons = "icones";

    // Un élément de l'écran : sa boîte (depuis le coin de l'écran), et sa place telle qu'elle est enregistrée.
    private sealed record Piece((Vector2 Pos, Vector2 Size) Box, Vector2 Place, Action<Vector2>? Move);

    private readonly Dictionary<string, Vector2> linkPlaces = new(); // dernière place donnée ; différente : déplacé à la main
    private readonly Dictionary<Guid, Vector2> groupSizes = new();
    private bool linkChanged;
    private Vector2 roleBox;

    internal static string IdOf(Group group) => "g:" + group.Key;
    internal static string IdOf(TrackerBar bar) => "b:" + bar.Key;

    private static readonly (string Id, string Name, Func<Config, UnitFrameConfig> Of)[] FramePieces =
    {
        ("cadrejoueur", "Joueur", c => c.PlayerFrame), ("cadrecible", "Cible", c => c.TargetFrame),
        ("cadrecibledecible", "Cible de la cible", c => c.TargetTargetFrame), ("cadrefocus", "Focalisation", c => c.FocusFrame),
    };

    private static uint MyJob => Plugin.Objects.LocalPlayer?.ClassJob.RowId ?? 0;
    private static bool ForJob(Group group, uint job) => group.Enabled && (group.JobId == 0 || group.JobId == job);

    // Donne un groupe à un autre job, ou à tous (0). Il garde sa place à l'écran, et ceux qui lui sont collés aussi :
    // un groupe se décolle seulement si l'autre n'est plus toujours affiché avec lui.
    internal void GiveTo(Group group, uint job)
    {
        if (group.JobId == job) return;
        static bool Together(uint childJob, uint parentJob) => parentJob == 0 || parentJob == childJob;
        void Free(Group g)
        {
            g.Position = FullBox(g, new HashSet<Guid>(), g.JobId != 0 ? g.JobId : group.JobId != 0 ? group.JobId : MyJob).Pos;
            g.Parent = null;
        }

        var loose = plugin.Groups.Where(g => g.Parent == group.Key && !Together(g.JobId, job)).ToList();
        if (plugin.Groups.FirstOrDefault(g => g.Key == group.Parent) is { } parent && !Together(job, parent.JobId)) loose.Add(group);
        foreach (var g in loose) Free(g);
        group.JobId = job;
    }

    private Group RootOf(Group group)
    {
        var met = new HashSet<Guid>();
        while (met.Add(group.Key) && group.DelvAnchor == 0 && plugin.Groups.FirstOrDefault(g => g.Key == group.Parent) is { } parent) group = parent;
        return group;
    }

    // Le premier groupe du job, avec ce qui est collé à lui ; un groupe « tous les jobs » seulement s'il n'y en a pas d'autre.
    private Group? MainGroup(uint job) => FirstGroup(job) is { } first ? RootOf(first) : null;
    internal Group? FirstGroup(uint job) => plugin.Groups.FirstOrDefault(g => g.JobId != 0 && ForJob(g, job)) ?? plugin.Groups.FirstOrDefault(g => ForJob(g, job));

    // Même taille, même rangement et même place pour le premier groupe d'un autre job (0 = tous) : même milieu en largeur, même hauteur. Ce qui est collé dessous suit.
    internal int CopyLayout(uint sourceJob, uint target)
    {
        if (FirstGroup(sourceJob) is not { } own || own.JobId != sourceJob) return 0;
        var source = RootOf(own);
        var (from, box) = FullBox(source, new HashSet<Guid>());
        var moved = 0;
        foreach (var job in plugin.Groups.Select(g => g.JobId).Where(j => j != 0 && j != sourceJob && (target == 0 || j == target)).Distinct().ToList())
        {
            if (FirstGroup(job) is not { } first || first.JobId != job) continue;
            var group = RootOf(first);
            // Attaché à autre chose : il garde sa place.
            if (group.JobId != job || group.DelvAnchor != 0 || Config.Links?.ContainsKey(IdOf(group)) == true) continue;
            (group.IconSize, group.Spacing, group.MaxPerLine, group.RowLimits) = (source.IconSize, source.Spacing, source.MaxPerLine, new List<int>(source.RowLimits));
            (group.Vertical, group.Align, group.Collapse) = (source.Vertical, source.Align, source.Collapse);
            var size = BoxSize(group, Math.Max(group.Entries.Count, 1));
            (group.Position, group.AutoPlace) = (new Vector2(Snap(from.X + (box.X - size.X) / 2), Snap(from.Y)), false);
            groupSizes[group.Key] = size; // déjà centré : ne pas le recentrer une deuxième fois
            moved++;
        }

        return moved;
    }

    // Boîte d'un groupe au complet : une icône masquée en jeu ne fait pas bouger ce qui est attaché.
    private (Vector2 Pos, Vector2 Size) FullBox(Group group, HashSet<Guid> met, uint? job = null)
    {
        var size = BoxSize(group, Math.Max(group.Entries.Count, 1));
        if (DelvAnchors.Find(group.DelvAnchor, ImGui.GetMainViewport().Size) is { } element) return (Beside(element.Pos, element.Size, size, group.DelvSide, 0, 0) + group.DelvOffset, size);
        if (met.Add(group.Key) && plugin.Groups.FirstOrDefault(g => g.Key == group.Parent) is { } parent && ForJob(parent, job ?? MyJob))
        {
            var box = FullBox(parent, met, job);
            return (Beside(box.Pos, box.Size, size, group.Side, group.Spacing * ImGuiHelpers.GlobalScale, 0), size);
        }

        return (group.Position, size);
    }

    // Un groupe et ceux qui sont collés à lui.
    private (Vector2 Pos, Vector2 Size) BlockBox(Group group)
    {
        var (min, size) = FullBox(group, new HashSet<Guid>());
        var max = min + size;
        foreach (var other in plugin.Placed.Where(g => ForJob(g, MyJob) && IsChildOf(g, group)))
        {
            var box = FullBox(other, new HashSet<Guid>());
            (min, max) = (Vector2.Min(min, box.Pos), Vector2.Max(max, box.Pos + box.Size));
        }

        return (min, max - min);
    }

    private static Vector2 Beside(Vector2 pos, Vector2 size, Vector2 mine, Side side, float gap, float shift) => side switch
    {
        Side.Above => new Vector2(pos.X + (size.X - mine.X) / 2 + shift, pos.Y - mine.Y - gap),
        Side.Below => new Vector2(pos.X + (size.X - mine.X) / 2 + shift, pos.Y + size.Y + gap),
        Side.Left => new Vector2(pos.X - mine.X - gap, pos.Y + (size.Y - mine.Y) / 2 + shift),
        _ => new Vector2(pos.X + size.X + gap, pos.Y + (size.Y - mine.Y) / 2 + shift),
    };

    // Ce que l'élément suit. À gauche ou à droite des icônes du job : leur bord du haut seulement,
    // sinon un job avec une rangée de plus ferait descendre les cadres.
    private static (Vector2 Pos, Vector2 Size) Edge(Link link, (Vector2 Pos, Vector2 Size) to) =>
        link.To == JobIcons && (link.Side is Side.Left or Side.Right) ? (to.Pos, to.Size with { Y = 0 }) : to;

    // Écart et décalage qui gardent l'élément où il est.
    private static void Measure(Link link, (Vector2 Pos, Vector2 Size) to, (Vector2 Pos, Vector2 Size) mine)
    {
        to = Edge(link, to);
        var from = Beside(to.Pos, to.Size, mine.Size, link.Side, 0, 0);
        var away = mine.Pos - from;
        var upright = link.Side is Side.Above or Side.Below;
        var gap = upright ? away.Y : away.X;
        link.Gap = (int)MathF.Round(link.Side is Side.Above or Side.Left ? -gap : gap);
        link.Shift = (int)MathF.Round(upright ? away.X : away.Y);
    }

    private static (Vector2 Pos, Vector2 Size) Whole((Vector2 Pos, Vector2 Size) box) => (new Vector2(Snap(box.Pos.X), Snap(box.Pos.Y)), new Vector2(Snap(box.Size.X), Snap(box.Size.Y)));

    private Piece? PieceOf(string id)
    {
        var scale = ImGuiHelpers.GlobalScale;
        if (id == JobIcons) return MainGroup(MyJob) is { } main ? PieceOf(IdOf(main)) : null;
        if (id.StartsWith("g:"))
        {
            if (plugin.Placed.FirstOrDefault(g => IdOf(g) == id) is not { } group || !ForJob(group, MyJob)) return null;
            return new Piece(Whole(BlockBox(group)), group.Position, group.DelvAnchor != 0 || RootOf(group) != group ? null : p => (group.Position, group.AutoPlace) = (p, false));
        }

        if (id.StartsWith("b:"))
        {
            if (plugin.Bars.FirstOrDefault(b => IdOf(b) == id) is not { } bar || !bar.Enabled || (bar.JobId != 0 && bar.JobId != MyJob)) return null;
            var (box, following) = bars.BoxOf(bar, key => plugin.Groups.FirstOrDefault(g => g.Key == key) is { } g && ForJob(g, MyJob) ? FullBox(g, new HashSet<Guid>()) : null);
            return new Piece(Whole(box), bar.Position, following ? null : p => bar.Position = p);
        }

        if (id.StartsWith("info:"))
            return Config.InfoBars.Enabled && Config.InfoBars.Bars.FirstOrDefault(b => IdOf(b) == id) is { Enabled: true, Position: { } low } info ? new Piece(Whole((low, InfoSize(info))), low, p => info.Position = p) : null;

        foreach (var (key, _, addon) in GamePieces)
            if (key == id) return GamePiece(addon);

        foreach (var (key, _, of) in FramePieces)
            if (key == id) return of(Config) is { Enabled: true } frame ? new Piece(Whole((frame.Position, new Vector2(frame.Width, frame.Height) * scale)), frame.Position, p => frame.Position = p) : null;

        var four = Config.PartyFrames.HideSelfFour ? 3 : 4;
        switch (id)
        {
            // À quatre ou à huit : le bloc ne bouge pas à chaque arrivée.
            case "cadregroupe" when Config.PartyFrames.Enabled: return Team(Config.PartyFrames, !Config.Locked ? Config.PartyFrames.PreviewFour ? four : 8 : cooldownBook.Members().Count > 4 ? 8 : four);
            case "cadrealliance1" when Config.AllianceOne.Enabled: return Team(Config.AllianceOne, 8);
            case "cadrealliance2" when Config.AllianceTwo.Enabled: return Team(Config.AllianceTwo, 8);
            case "castbar" when Config.CastBar.Enabled: return Timer(Config.CastBar);
            case "castcible" when Config.TargetCast.Enabled:
                PlaceTargetCast(Config.TargetCast);
                return Timer(Config.TargetCast);
            case "gcdbar" when Config.GcdBar.Enabled: return Timer(Config.GcdBar);
            case "lastcast" when Config.LastCast is { Enabled: true } last:
                return new Piece(Whole((last.Position, new Vector2(Math.Clamp(last.IconSize, 16, 200) * scale))), last.Position, p => last.Position = p);
            case "sortpret" when Config.SpellReady is { Enabled: true } ready:
                return new Piece(Whole((ReadyPlace(ready), ReadySize(ready))), ReadyPlace(ready), p => ready.Position = p);
            case "experience" when Config.ExpBar is { Enabled: true, Position: { } spot } exp:
                return new Piece(Whole((spot, ExpSize(exp))), spot, p => exp.Position = p);
            case "barreboss" when Config.BossLife is { Enabled: true, Position: { } low } life:
                return new Piece(Whole((low, BossLifeSize(life))), low, p => life.Position = p);
            case "inimitie" when Config.EnemyList is { Enabled: true } foes:
                return new Piece(Whole((foes.Position, new Vector2(foes.Width, foes.Height) * scale)), foes.Position, p => foes.Position = p);
            case "cooldowns" when Config.Cooldowns is { Enabled: true } tracker && cdBlock.X > 0:
                return new Piece(Whole((tracker.Position, cdBlock)), tracker.Position, p => tracker.Position = p);
            case "rappels":
            {
                var size = roleBox.X > 0 ? roleBox : new Vector2(Config.RoleReminderSize);
                return new Piece((ImGui.GetMainViewport().Size / 2 - size / 2 + Config.RoleReminderOffset, size), Config.RoleReminderOffset, p => Config.RoleReminderOffset = p);
            }
            case "boss" when Config.BossBars is { Enabled: true } boss: return new Piece(Whole((boss.Position, BossSize(boss, boss.Rows))), boss.Position, p => boss.Position = p);
            case "effets0" or "effets1" or "effets2" or "effets3" when Config.Auras.Enabled && Config.Auras.Block(id[^1] - '0') is { Show: true, InFrame: false } auras:
                PlaceAuras(auras, id[^1] - '0');
                return new Piece(Whole((auras.Position, AuraSize(auras))), auras.Position, p => auras.Position = p);
            case "journal" when Config.MeterEnabled:
                return new Piece((Config.MeterPos, Config.MeterSize), Config.MeterPos, p => { Config.MeterPos = p; meter.Moved = true; });
        }

        return null;

        Piece Team(PartyFrameConfig party, int count)
        {
            var spots = PartySpots(party, count);
            var min = spots.Aggregate(spots[0].Pos, (v, s) => Vector2.Min(v, s.Pos));
            var max = spots.Aggregate(spots[0].Pos, (v, s) => Vector2.Max(v, s.Pos + s.Size));
            return new Piece(Whole((min, max - min)), party.Position, p => party.Position = p);
        }

        Piece Timer(TimerBarConfig c)
        {
            var (at, size) = TimerSpot(c);
            return new Piece(Whole((at, size)), c.Position, p => c.Position = p);
        }
    }

    // Éléments du jeu où l'on peut s'attacher : ils ne bougent que dans la disposition du jeu.
    private static readonly (string Id, string Name, string Addon)[] GamePieces =
    {
        ("jeucarte", "Jeu : mini-carte", "_NaviMap"), ("jeuchat", "Jeu : fenêtre de discussion", "ChatLog"), ("jeuquetes", "Jeu : liste des quêtes", "_ToDoList"), ("jeubarre", "Jeu : barre d'action 1", "_ActionBar"),
    };

    private static unsafe Piece? GamePiece(string addon)
    {
        var found = Addons.Find(addon);
        if (found == null || found->RootNode == null || !found->IsVisible) return null;
        var at = new Vector2(found->X, found->Y);
        var size = new Vector2(found->RootNode->Width, found->RootNode->Height) * found->Scale;
        return size.X < 1 || size.Y < 1 ? null : new Piece(Whole((at, size)), at, null);
    }

    // La barre d'info attachée au-dessus ou en dessous d'un élément, et qui en prend la largeur.
    private InfoBar? Matching(string id) =>
        id.StartsWith("info:") && Config.Links?.GetValueOrDefault(id) is { Side: Side.Above or Side.Below } && Config.InfoBars.Bars.FirstOrDefault(b => IdOf(b) == id) is { MatchWidth: true } bar ? bar : null;

    // Ce qui se voit d'un élément : quand le fond et le contour du journal sont invisibles, ses barres, sans la marge autour.
    private (Vector2 Pos, Vector2 Size) Seen(string id, (Vector2 Pos, Vector2 Size) box)
    {
        if (Real(id) != "journal" || Config.MeterOpacity > 5 || Config.MeterWindowBorderColor.W > 0.05f) return box;
        var margin = MeterWindow.Margin * ImGuiHelpers.GlobalScale;
        var (left, right) = (Snap(box.Pos.X + margin), Snap(box.Pos.X + box.Size.X - margin));
        return (box.Pos with { X = left }, box.Size with { X = MathF.Max(1, right - left) });
    }

    internal bool WidthFollows(string id) => Matching(id) != null;

    // Noms des éléments, pour les réglages : seulement ceux qui sont affichés.
    internal List<(string Id, string Name)> Pieces()
    {
        var list = new List<(string, string)> { (JobIcons, "Icônes du job en cours") };
        foreach (var group in plugin.Groups.Where(g => ForJob(g, MyJob))) list.Add((IdOf(group), "Icônes : " + group.Name));
        if (Config.Potion is { Enabled: true } potion) list.Add((IdOf(potion), potion.Name));
        foreach (var bar in plugin.Bars.Where(b => b.Enabled && (b.JobId == 0 || b.JobId == MyJob))) list.Add((IdOf(bar), "Jauge : " + plugin.Settings.BarName(bar)));
        foreach (var (id, name, of) in FramePieces) if (of(Config).Enabled) list.Add((id, name));
        if (Config.PartyFrames.Enabled) list.Add(("cadregroupe", "Groupe"));
        if (Config.AllianceOne.Enabled) list.Add(("cadrealliance1", "Alliance 1"));
        if (Config.AllianceTwo.Enabled) list.Add(("cadrealliance2", "Alliance 2"));
        if (Config.CastBar.Enabled) list.Add(("castbar", "Incantation"));
        if (Config.TargetCast.Enabled) list.Add(("castcible", "Incantation de la cible"));
        if (Config.GcdBar.Enabled) list.Add(("gcdbar", "GCD"));
        if (Config.LastCast.Enabled) list.Add(("lastcast", "Dernier sort utilisé"));
        if (Config.SpellReady.Enabled) list.Add(("sortpret", "Sort prêt"));
        if (Config.ExpBar.Enabled) list.Add(("experience", "Barre d'expérience"));
        if (Config.InfoBars.Enabled)
            for (var i = 0; i < Config.InfoBars.Bars.Count; i++)
                if (Config.InfoBars.Bars[i].Enabled) list.Add((IdOf(Config.InfoBars.Bars[i]), $"Barre d'info {i + 1}"));
        if (Config.EnemyList.Enabled) list.Add(("inimitie", "Liste d'inimitié"));
        if (Config.Cooldowns is { Enabled: true, Anchored: false }) list.Add(("cooldowns", "Tracker libre"));
        list.Add(("rappels", "Rappels"));
        if (Config.BossLife.Enabled) list.Add(("barreboss", "Barre de boss"));
        if (Config.BossBars.Enabled) list.Add(("boss", "Chronologie des boss"));
        for (var i = 0; i < 4; i++) if (Config.Auras.Enabled && Config.Auras.Block(i) is { Show: true, InFrame: false }) list.Add(("effets" + i, AuraNames[i]));
        if (Config.MeterEnabled) list.Add(("journal", "Journal"));
        foreach (var (id, name, _) in GamePieces) list.Add((id, name));
        return list;
    }

    // Le même élément sous un autre nom : les icônes du job, ou un groupe collé à un autre.
    private string Real(string id)
    {
        if (id == JobIcons) return MainGroup(MyJob) is { } main ? IdOf(main) : id;
        return id.StartsWith("g:") && plugin.Placed.FirstOrDefault(g => IdOf(g) == id) is { } group ? IdOf(RootOf(group)) : id;
    }

    // Vrai si « id » suit déjà « other », directement ou non : l'attacher dans l'autre sens ferait une boucle.
    // now : sur ce job seulement. Sinon, un groupe d'icônes compte comme « icônes du job », car il peut l'être sur un autre job ; jamais la potion.
    internal bool Follows(string id, string other, bool now = false)
    {
        for (var turns = 0; turns < 50; turns++)
        {
            if (Real(id) == Real(other) || (!now && id == JobIcons && other.StartsWith("g:") && !(Config.Potion is { } potion && IdOf(potion) == other))) return true;
            if (Config.Links == null || !Config.Links.TryGetValue(Real(id), out var link)) return false;
            id = link.To;
        }

        return true;
    }

    // Attache sans rien bouger : le côté et l'écart viennent de la place actuelle.
    internal void Attach(string id, string? to)
    {
        linkPlaces.Remove(id);
        if (to == null) { Config.Links?.Remove(id); return; }
        var link = new Link { To = to, FromTop = true };
        if (PieceOf(id) is { } mine && PieceOf(to) is { } other)
        {
            var (a, b) = (mine.Box, other.Box);
            link.Side = new[] { (Side.Above, b.Pos.Y - a.Pos.Y - a.Size.Y), (Side.Below, a.Pos.Y - b.Pos.Y - b.Size.Y), (Side.Left, b.Pos.X - a.Pos.X - a.Size.X), (Side.Right, a.Pos.X - b.Pos.X - b.Size.X) }
                .OrderByDescending(s => s.Item2).First().Item1;
            Measure(link, b, a);
        }

        (Config.Links ??= new Dictionary<string, Link>())[id] = link;
    }

    // Chaque image, avant tout dessin : les éléments attachés reprennent leur place.
    private void PlaceLinks()
    {
        var links = Config.Links;
        foreach (var bar in Config.InfoBars.Bars) bar.Followed = 0;
        KeepCentered(links);
        if (links == null || links.Count == 0) return;
        var done = new HashSet<string>();
        foreach (var id in links.Keys.ToList()) Place(id);
        if (!linkChanged || ImGui.IsMouseDown(ImGuiMouseButton.Left)) return;
        linkChanged = false;
        plugin.Save();

        void Place(string id)
        {
            if (!links.TryGetValue(id, out var link) || !done.Add(id)) return;
            Place(Real(link.To));
            if (Real(link.To) == id || PieceOf(id) is not { Move: { } move } mine) return;
            // Absent sur ce job : reste où il est.
            if (PieceOf(link.To) is not { } to) { linkPlaces.Remove(id); return; }
            var matching = Matching(id);
            if (matching != null)
            {
                to = to with { Box = Seen(link.To, to.Box) };
                matching.Followed = to.Box.Size.X;
                var wide = Math.Clamp((int)MathF.Round(to.Box.Size.X / ImGuiHelpers.GlobalScale), 60, 4000);
                if (wide != matching.Width) { matching.Width = wide; linkChanged = true; }
                mine = PieceOf(id) ?? mine;
            }

            // Ancien calcul (centres alignés) : converti une fois, sans rien bouger sur ce job.
            if (!link.FromTop)
            {
                if (Edge(link, to.Box).Size.Y != to.Box.Size.Y) link.Shift += (int)MathF.Round(to.Box.Size.Y / 2);
                link.FromTop = linkChanged = true;
            }

            // Tiré à la souris : l'écart change, il reste attaché.
            if (linkPlaces.TryGetValue(id, out var last) && Vector2.Distance(last, mine.Place) > 0.01f)
            {
                Measure(link, to.Box, mine.Box);
                linkChanged = true;
            }

            // Même largeur : les deux bords restent alignés.
            if (matching != null) link.Shift = 0;
            var edge = Edge(link, to.Box);
            var spot = Beside(edge.Pos, edge.Size, mine.Box.Size, link.Side, link.Gap, link.Shift);
            var away = new Vector2(Snap(spot.X), Snap(spot.Y)) - mine.Box.Pos;
            if (away.Length() > 0.01f) move(mine.Place + away);
            linkPlaces[id] = PieceOf(id)?.Place ?? mine.Place;
        }
    }

    // Une icône de plus ou de moins : un groupe qui porte d'autres éléments grandit des deux côtés (selon son alignement), et reste centré.
    private void KeepCentered(Dictionary<string, Link>? links)
    {
        foreach (var group in plugin.Groups)
        {
            var size = BoxSize(group, Math.Max(group.Entries.Count, 1));
            var known = groupSizes.TryGetValue(group.Key, out var old);
            groupSizes[group.Key] = size;
            if (!known || old == size || group.AutoPlace || links == null || group.Parent != null || group.DelvAnchor != 0 || links.ContainsKey(IdOf(group))) continue;
            var main = plugin.Groups.FirstOrDefault(g => g.Enabled && (g.JobId == 0 || g.JobId == group.JobId)) == group;
            if (!links.Values.Any(l => l.To == IdOf(group) || (main && l.To == JobIcons))) continue;
            var shift = (size - old) * Factor(group);
            if (group.Vertical) shift.X = 0; else shift.Y = 0;
            group.Position -= shift;
            linkChanged = true;
        }
    }

    // Surbrillance de ce que la souris va déplacer : l'élément et tout ce qui le suit.
    private void MarkBlock(string id, Vector2 at, Vector2 size)
    {
        PlateBorder(at, at + size, 2, Ui.Gold, ImGui.GetForegroundDrawList());
        if (Config.Links == null) return;
        var origin = ImGui.GetMainViewport().Pos;
        foreach (var other in Config.Links.Keys.Where(k => k != id && Follows(k, id, true)))
            if (PieceOf(other) is { Move: not null } piece) PlateBorder(origin + piece.Box.Pos, origin + piece.Box.Pos + piece.Box.Size, 2, Ui.Gold, ImGui.GetForegroundDrawList());
    }
}

public sealed partial class SettingsWindow
{
    // Carte « Attacher à », la même pour tous les modules qui se déplacent.
    private void LinkCard(string id)
    {
        var link = Config.Links?.GetValueOrDefault(id);
        var pieces = plugin.Display.Pieces();
        var name = link == null ? "Rien" : pieces.FirstOrDefault(p => p.Id == link.To).Name ?? "Élément absent";
        if (!Ui.Fold("Attacher à", name, "Suit cet élément quand il bouge, s'agrandit ou se réduit, avec un écart constant.\n« Icônes du job en cours » : toujours le premier groupe d'icônes du job, même quand tu changes de job.")) return;
        Ui.Row("Élément");
        Ui.List(name, () =>
        {
            if (ImGui.Selectable("Rien", link == null)) { plugin.Display.Attach(id, null); touched = true; }
            foreach (var (other, label) in pieces.Where(p => !plugin.Display.Follows(p.Id, id)))
                if (ImGui.Selectable($"{label}###{other}", other == link?.To)) { plugin.Display.Attach(id, other); touched = true; }
        });
        Ui.EndRow();
        if (link != null)
        {
            var upright = link.Side is Side.Above or Side.Below;
            Pick("Côté", new[] { "Au-dessus", "En dessous", "À gauche", "À droite" }, (int)link.Side, v => { link.Side = (Side)v; link.Shift = 0; link.FromTop = false; link.Gap = Math.Clamp(link.Gap, 0, 100); });
            Num(upright ? "Écart Y" : "Écart X", link.Gap, -200, 1000, v => link.Gap = v);
            if (upright && Config.InfoBars.Bars.FirstOrDefault(b => Overlay.IdOf(b) == id) is { } info)
                Tog("Même largeur", info.MatchWidth, v => info.MatchWidth = v, "La barre prend la largeur de cet élément et la suit.");
            if (!plugin.Display.WidthFollows(id)) Num(upright ? "Décalage X" : "Décalage Y", upright ? link.Shift : -link.Shift, -1000, 1000, v => link.Shift = upright ? v : -v);
        }

        Ui.EndCard();
    }
}
