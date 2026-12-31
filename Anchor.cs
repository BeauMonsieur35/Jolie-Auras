using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility;

namespace JolieAuras;

public sealed class AnchorArea
{
    public Vector2 Pos { get; set; }
    public Vector2 Size { get; set; }
}

// Point de fixation d'un profil : les icônes du job et tout ce qui y est attaché bougent avec lui.
public sealed class AnchorPoint
{
    // Son centre, depuis le coin de l'écran.
    public Vector2 Point { get; set; }
    // Jamais déplacé et posé d'office : il suit la taille de l'écran.
    public bool Auto { get; set; }
    // Chemin parcouru depuis sa pose : les groupes pas encore placés à la main le suivent aussi.
    public Vector2 Moved { get; set; }
    // Le bloc d'où se comptent les écarts, le même pour tous les jobs.
    public AnchorArea Area { get; set; } = new();
    // Jobs dont les icônes étaient ailleurs, ou d'une autre taille, quand le point a été posé : leurs éléments restent où ils étaient.
    // 0 : les jobs sans groupe à eux.
    public Dictionary<uint, AnchorArea> Jobs { get; set; } = new();
}

public sealed partial class Overlay
{
    private Vector2? anchorDrag;

    private bool IsLinked(Group group) => Config.Links?.ContainsKey(IdOf(group)) == true;
    // Attaché à autre chose que le point : c'est alors le point qui suit ce groupe.
    private bool IsElsewhere(Group group) => Config.Links?.GetValueOrDefault(IdOf(group)) is { } link && link.To != JobIcons;

    // Pose le point une seule fois par profil, au milieu des icônes, sans que rien ne bouge à l'écran, quel que soit le job.
    private void EnsureAnchor()
    {
        if (plugin.Profile.Anchor is { } known)
        {
            if (known.Auto) (known.Area, known.Point) = StandardArea();
            return;
        }

        var jobs = plugin.Groups.Where(g => g.JobId != 0).Select(g => g.JobId).Append(0u).Distinct()
            .Select(job => (Job: job, Main: MainGroup(job))).Where(j => j.Main != null)
            .Select(j => (j.Job, Main: j.Main!, Box: Whole(BlockBox(j.Main!, j.Job)))).ToList();
        // La place la plus courante parmi les jobs déjà réglés ; à égalité, celle du job en cours.
        var usual = jobs.Where(j => j.Main is { AutoPlace: false, DelvAnchor: 0 } && !IsLinked(j.Main))
            .GroupBy(j => j.Box).OrderByDescending(g => g.Count()).ThenByDescending(g => g.Any(j => j.Job == MyJob)).FirstOrDefault();
        var anchor = new AnchorPoint();
        if (usual == null) (anchor.Auto, (anchor.Area, anchor.Point)) = (true, StandardArea());
        else (anchor.Area, anchor.Point) = (AreaOf(usual.Key), Middle(usual.Key));

        // Rien d'attaché : tous les jobs partent du même bloc.
        if (Config.Links?.Values.Any(l => l.To == JobIcons) == true)
            foreach (var (job, _, box) in jobs)
                if (box != (anchor.Area.Pos, anchor.Area.Size)) anchor.Jobs[job] = AreaOf(box);
        plugin.Profile.Anchor = anchor;
        plugin.Save();
    }

    private static AnchorArea AreaOf((Vector2 Pos, Vector2 Size) box) => new() { Pos = box.Pos, Size = box.Size };
    private static Vector2 Middle((Vector2 Pos, Vector2 Size) box) => new(Snap(box.Pos.X + box.Size.X / 2), Snap(box.Pos.Y + box.Size.Y / 2));

    // Aucun groupe placé à la main : la place de départ des icônes, deux rangées de 7 et 6.
    private static (AnchorArea Area, Vector2 Point) StandardArea()
    {
        var screen = ImGui.GetMainViewport().Size;
        var size = BoxSize(new Group { IconSize = 50, MaxPerLine = 7, RowLimits = new List<int> { 0, 6 } }, 13);
        var box = Whole((new Vector2((screen.X - size.X) / 2, screen.Y * 0.7056f), size));
        return (AreaOf(box), Middle(box));
    }

    // Le bloc d'où se comptent les écarts, pour ce job.
    private (Vector2 Pos, Vector2 Size) AnchorBox(uint job)
    {
        var anchor = plugin.Profile.Anchor!;
        var key = plugin.Groups.Any(g => g.JobId != 0 && ForJob(g, job)) ? job : 0;
        var own = anchor.Jobs.GetValueOrDefault(key);
        // Icônes attachées ailleurs, ou jamais placées à la main : leur vraie place, comme avant.
        if (MainGroup(job) is { } main && (main.DelvAnchor != 0 || IsElsewhere(main) || (main.AutoPlace && own != null)))
        {
            own = AreaOf(Whole(BlockBox(main, job)));
            anchor.Jobs[key] = own;
        }

        own ??= anchor.Area;
        return (own.Pos, own.Size);
    }

    // Disposition copiée sur un autre job : ses éléments attachés prennent la même place aussi.
    private void SameAnchor(uint source, uint job)
    {
        if (plugin.Profile.Anchor is not { } anchor) return;
        if (anchor.Jobs.TryGetValue(source, out var area)) anchor.Jobs[job] = new AnchorArea { Pos = area.Pos, Size = area.Size };
        else anchor.Jobs.Remove(job);
    }

    internal Vector2? AnchorPlace => plugin.Profile.Anchor?.Point;

    // Le point bouge, avec les icônes de tous les jobs. Ce qui y est attaché suit à l'image suivante (PlaceLinks).
    internal void MoveAnchor(Vector2 to)
    {
        if (plugin.Profile.Anchor is not { } anchor) return;
        var way = new Vector2(Snap(to.X), Snap(to.Y)) - anchor.Point;
        if (way == Vector2.Zero) return;
        anchor.Auto = false;
        anchor.Point += way;
        anchor.Moved += way;
        anchor.Area.Pos += way;
        foreach (var area in anchor.Jobs.Values) area.Pos += way;
        foreach (var group in plugin.Groups)
            if (!group.AutoPlace && !IsLinked(group)) group.Position += way;
    }

    // Déverrouillé : un carré avec une croix, devant les icônes, et son étiquette. Les deux se tirent pour déplacer le point ;
    // le clic droit sort la corde (Cord.cs).
    private void DrawAnchor()
    {
        if (Config.Locked || plugin.Profile.Anchor is not { } anchor) { cordOut = false; return; }
        const string label = "Point de fixation";
        var scale = ImGuiHelpers.GlobalScale;
        var size = new Vector2(Snap(38 * scale));
        var middle = ImGui.GetMainViewport().Pos + anchor.Point;
        var at = middle - new Vector2(Snap(size.X / 2));
        var words = ImGui.CalcTextSize(label);
        var pad = new Vector2(Snap(10 * scale), Snap(4 * scale));
        var tag = new Vector2(Snap(words.X), Snap(words.Y)) + pad * 2;
        // De l'étiquette au point.
        var offset = new Vector2(-Snap(tag.X / 2), -Snap(size.X / 2) - tag.Y - Snap(4 * scale));
        // Une seule prise : l'étiquette et le carré dessous.
        var grip = new Vector2(MathF.Max(tag.X, size.X), -offset.Y + size.Y - Snap(size.X / 2));
        DragModule(JobIcons, middle + offset, grip, anchor.Point + offset, ref anchorDrag, p => MoveAnchor(p - offset), () => cordOut = cordNew = true,
            "Clic gauche : déplacer le point, avec tout ce qui y est lié\nClic droit : sortir la corde pour lier un élément");
        var ropes = Ropes(middle, scale);

        // Dessiné dans la fenêtre qui se tire : elle passe devant les icônes, mais derrière les réglages.
        if (ImGui.Begin($"##jolie{JobIcons}drag"))
        {
            AboveFrames("drag"u8); // jamais sous un autre élément à déplacer
            BehindWindows();
            var draw = ImGui.GetWindowDrawList();
            var screen = ImGui.GetMainViewport();
            draw.PushClipRect(screen.Pos, screen.Pos + screen.Size, false);
            ShowTied(draw, ropes, anchorDrag != null || cordOut || ImGui.IsWindowHovered(), scale);
            TiedFlash(draw, middle, scale);
            var back = ImGui.GetColorU32(new Vector4(0.04f, 0.04f, 0.08f, 0.88f));
            var ink = ImGui.GetColorU32(Ui.Gold);
            // Halo qui respire : on le trouve d'un coup d'œil.
            var breath = 0.5f + 0.5f * MathF.Sin((float)ImGui.GetTime() * 2.5f);
            for (var i = 1; i <= 4; i++)
            {
                var wide = new Vector2(i * 2.5f * scale);
                draw.AddRect(at - wide, at + size + wide, ImGui.GetColorU32(Ui.Gold with { W = (0.12f + 0.2f * breath) / i }), (4 + i * 2) * scale, ImDrawFlags.None, 2.5f * scale);
            }

            draw.AddRectFilled(at, at + size, back, 4 * scale);
            draw.AddRect(at, at + size, ink, 4 * scale, ImDrawFlags.None, 2 * scale);
            var (arm, thick) = (Snap(11 * scale), MathF.Max(2, Snap(3 * scale)));
            draw.AddRectFilled(middle - new Vector2(arm, thick / 2), middle + new Vector2(arm, thick / 2), ink);
            draw.AddRectFilled(middle - new Vector2(thick / 2, arm), middle + new Vector2(thick / 2, arm), ink);
            var low = middle + offset;
            draw.AddRectFilled(low, low + tag, back, 4 * scale);
            draw.AddRect(low, low + tag, ink, 4 * scale);
            draw.AddText(low + pad, ImGui.GetColorU32(Ui.Cream), label);
            draw.PopClipRect();
        }

        ImGui.End();
        if (cordOut) PullCord(middle, scale);
        else if (anchorDrag == null) CutCord(ropes, at, size, scale);
    }
}
