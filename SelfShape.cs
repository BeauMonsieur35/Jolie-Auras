using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Game.ClientState.Conditions;
using Dalamud.Game.ClientState.Objects.Types;
using Dalamud.Interface.Utility;
using FFXIVClientStructs.FFXIV.Client.Game.Object;
using FFXIVClientStructs.FFXIV.Client.Graphics.Scene;
using CameraManager = FFXIVClientStructs.FFXIV.Client.Game.Control.CameraManager;
using ObjectType = FFXIVClientStructs.FFXIV.Client.Graphics.Scene.ObjectType;
using GameObject = FFXIVClientStructs.FFXIV.Client.Game.Object.GameObject;

namespace JolieAuras;

// Le contour du jeu disparaît derrière un boss ou un décor : la partie cachée du personnage est redessinée par-dessus,
// en silhouette sombre bordée de doré. Forme simplifiée, tirée de la pose du personnage.
public sealed class SelfShape : IDisposable
{
    public static readonly Vector4 Gold = new(1, 0.84f, 0.22f, 1);

    // Un morceau de membre : sa place à l'écran, sa demi-largeur, et s'il est caché.
    internal readonly record struct Spot(Vector2 At, float Half, bool Hidden);

    private static readonly string[] Names =
    {
        "j_kosi", "j_sebo_c", "j_kubi", "j_kao", "j_mimi_l", "j_mimi_r",
        "j_ude_a_l", "j_ude_b_l", "j_te_l", "j_ude_a_r", "j_ude_b_r", "j_te_r",
        "j_asi_a_l", "j_asi_b_l", "j_asi_d_l", "j_asi_e_l", "j_asi_a_r", "j_asi_b_r", "j_asi_d_r", "j_asi_e_r",
    };

    // Membres : d'un os à l'autre, demi-largeur de chaque bout en part de la largeur d'épaules.
    private static readonly (int From, int To, float Start, float End)[] Limbs =
    {
        (0, 1, 0.42f, 0.44f), (1, 2, 0.4f, 0.18f), (2, 3, 0.17f, 0.17f),
        (6, 9, 0.2f, 0.2f), (12, 16, 0.3f, 0.3f),
        (6, 7, 0.19f, 0.15f), (7, 8, 0.15f, 0.13f), (9, 10, 0.19f, 0.15f), (10, 11, 0.15f, 0.13f),
        (12, 13, 0.29f, 0.21f), (13, 14, 0.21f, 0.15f), (14, 15, 0.15f, 0.13f),
        (16, 17, 0.29f, 0.21f), (17, 18, 0.21f, 0.15f), (18, 19, 0.15f, 0.13f),
    };

    private const int Steps = 4; // points par membre
    private const float HoldTime = 0.12f; // un obstacle qui passe en un éclair ne fait pas clignoter la silhouette

    private readonly DepthView depth = new();
    private double toldAt = -100;
    private readonly int[] bones = new int[Names.Length];
    private nint bonesOf;
    private double bonesAt = -10;
    private readonly bool[] blocked = new bool[Limbs.Length * (Steps + 1) + 1];
    private readonly float[] hidden = new float[Limbs.Length * (Steps + 1) + 1];

    public void Dispose() => depth.Dispose();

    public unsafe void Draw(IGameObject self, SelfGlowConfig config)
    {
        var body = (GameObject*)self.Address;
        if (body == null || body->DrawObject == null || !body->DrawObject->IsVisible) return;
        var cameras = CameraManager.Instance();
        if (cameras == null || cameras->GetActiveCamera() == null) return;
        Vector3 eye = cameras->GetActiveCamera()->SceneCamera.Position;
        var forward = self.Position + new Vector3(0, 0.5f, 0) - eye;
        if (forward.Length() < 1.5f) return; // vue à la première personne
        var right = Vector3.Normalize(Vector3.Cross(forward, Vector3.UnitY));
        var view = cameras->GetActiveCamera()->SceneCamera.ViewMatrix;
        // Ce qui est dessiné nettement devant un membre le cache. Plus de marge sur une monture, qui n'est pas un obstacle.
        var margin = Plugin.Condition[ConditionFlag.Mounted] || Plugin.Condition[ConditionFlag.RidingPillion] ? 4f : 0.6f;
        var fresh = depth.Begin();
        var screen = ImGui.GetMainViewport();
        var delta = Math.Min(ImGui.GetIO().DeltaTime, 0.1f) / HoldTime;
        var index = 0;
        float Away(Vector3 place) => MathF.Abs(Vector3.Transform(place, view).Z);
        var joints = Joints(body->DrawObject);
        var tall = margin > 1 ? margin : joints != null ? Math.Clamp(joints[3].Y - self.Position.Y + 0.4f, 0.8f, 3f) : 2;
        if (config.Ring) Ring(self, config.RingColor, Math.Clamp(config.RingSize, 30, 200) / 100f, fresh ? at => depth.Distance((at - screen.Pos) / screen.Size) : null, Away, tall, delta);
        if (!config.Through || joints == null)
        {
            if (fresh) depth.End();
            return;
        }


        Spot? At(Vector3 place, float half)
        {
            var slot = index++;
            if (!Plugin.GameGui.WorldToScreen(place, out var at) || !Plugin.GameGui.WorldToScreen(place + right * half, out var side)) return null;
            if (fresh) blocked[slot] = depth.Distance((at - screen.Pos) / screen.Size) is { } there && there < Away(place) - margin;
            hidden[slot] = Math.Clamp(hidden[slot] + (blocked[slot] ? delta : -delta), 0, 1);
            return new Spot(at, Vector2.Distance(at, side), hidden[slot] >= 0.5f);
        }

        var wide = Math.Clamp(Vector3.Distance(joints[6], joints[9]), 0.05f, 3f);
        var parts = new List<Spot[]>();
        foreach (var limb in Limbs)
        {
            var line = new List<Spot>();
            for (var i = 0; i <= Steps; i++)
            {
                var part = (float)i / Steps;
                if (At(Vector3.Lerp(joints[limb.From], joints[limb.To], part), wide * (limb.Start + (limb.End - limb.Start) * part)) is { } spot) line.Add(spot);
            }

            parts.Add(line.ToArray());
        }

        var (head, headHalf) = Head(joints, wide);
        if (At(head, headHalf) is { } top) parts.Add(new[] { top });
        if (fresh)
        {
            // Trace pour la mise au point, toutes les 20 secondes au plus.
            if (ImGui.GetTime() - toldAt > 20)
            {
                toldAt = ImGui.GetTime();
                Plugin.GameGui.WorldToScreen(joints[1], out var chest);
                Plugin.Log.Information($"Silhouette : {depth.About} ; poitrine à {Away(joints[1]):0.00}, dessiné à {depth.Distance((chest - screen.Pos) / screen.Size):0.00} ; {blocked.Count(b => b)} points cachés sur {blocked.Length}");
            }

            depth.End();
        }

        Paint(ImGui.GetBackgroundDrawList(), parts, Gold, MathF.Max(2, MathF.Round(2 * ImGuiHelpers.GlobalScale)));
    }

    // Tête : entre les oreilles, assez grosse aussi pour un Lalafell.
    internal static (Vector3 At, float Half) Head(Vector3[] joints, float wide)
    {
        var up = joints[3] - joints[2];
        up = up.LengthSquared() > 1e-6f ? Vector3.Normalize(up) : Vector3.UnitY;
        var ears = Vector3.Distance(joints[4], joints[5]);
        if (ears < wide * 0.2f) return (joints[3] + up * wide * 0.3f, wide * 0.42f);
        var half = Math.Clamp(ears * 0.58f, wide * 0.35f, wide * 1.1f);
        return ((joints[4] + joints[5]) / 2 + up * half * 0.15f, half);
    }

    // Cercle au sol : rayon (1 : la hitbox) et force de la couleur. Un voile léger, un bord lumineux, un halo dehors.
    private static readonly (float Reach, float Force)[] Bands =
        { (0.03f, 0.1f), (0.15f, 0.1f), (0.27f, 0.11f), (0.39f, 0.13f), (0.5f, 0.15f), (0.61f, 0.17f), (0.72f, 0.2f), (0.82f, 0.25f), (0.93f, 0.4f), (0.96f, 1), (1f, 1), (1.03f, 0.4f), (1.12f, 0) };
    private const int Sides = 144;
    private readonly float[] stepped = new float[Sides * Bands.Length];

    // Hitbox du personnage : le cercle passe derrière ses jambes, mais reste visible à travers un boss.
    private void Ring(IGameObject self, Vector4 color, float size, Func<Vector2, float?>? drawn, Func<Vector3, float> away, float tall, float delta)
    {
        Vector3 Ground(Vector2 way) => self.Position + new Vector3(way.X, 0, way.Y) * self.HitboxRadius * size;
        Vector2? Place(Vector2 way) => Plugin.GameGui.WorldToScreen(Ground(way), out var at) ? at : null;
        PaintRing(ImGui.GetBackgroundDrawList(), Place, color, self.Rotation, (index, way, at) =>
        {
            if (drawn != null)
            {
                var front = drawn(at) is { } there ? away(Ground(way)) - there : 0;
                // Dessiné juste devant ce bout de sol : c'est mon personnage (ou ma monture), le cercle passe derrière. Plus loin devant : un obstacle.
                var mine = front > 0.06f && front < tall;
                stepped[index] = Math.Clamp(stepped[index] + (mine ? delta : -delta), 0, 1);
            }

            return 1 - stepped[index];
        });
    }

    internal static void PaintRing(ImDrawListPtr draw, Func<Vector2, Vector2?> place, Vector4 color, float facing, Func<int, Vector2, Vector2, float> shown)
    {
        var spots = new (Vector2 At, float Force)[Sides * Bands.Length];
        for (var i = 0; i < Sides; i++)
        for (var b = 0; b < Bands.Length; b++)
        {
            var way = new Vector2(MathF.Cos(i * MathF.Tau / Sides), MathF.Sin(i * MathF.Tau / Sides)) * Bands[b].Reach;
            if (place(way) is not { } at) return;
            spots[i * Bands.Length + b] = (at, Bands[b].Force * shown(i * Bands.Length + b, way, at));
        }

        uint Ink(float force) => ImGui.ColorConvertFloat4ToU32(color with { W = color.W * force });
        var uv = ImGui.GetFontTexUvWhitePixel();
        draw.PrimReserve(Sides * (Bands.Length - 1) * 6, spots.Length);
        var first = draw.VtxCurrentIdx;
        foreach (var (at, force) in spots) draw.PrimWriteVtx(at, uv, Ink(force));
        for (var i = 0; i < Sides; i++)
        for (var b = 0; b < Bands.Length - 1; b++)
        {
            var here = (uint)(first + i * Bands.Length + b);
            var next = (uint)(first + (i + 1) % Sides * Bands.Length + b);
            foreach (var index in new[] { here, here + 1, next + 1, here, next + 1, next }) draw.PrimWriteIdx((ushort)index);
        }

        // Petite pointe devant soi, et le centre : l'endroit que touchent les zones des ennemis.
        Vector2 Front(float turn, float reach) => new Vector2(MathF.Sin(facing + turn), MathF.Cos(facing + turn)) * reach;
        if (place(Front(0, 1.2f)) is { } tip && place(Front(0.13f, 0.985f)) is { } left && place(Front(-0.13f, 0.985f)) is { } right)
            draw.AddTriangleFilled(tip, left, right, Ink(spots[Near(facing) * Bands.Length + Bands.Length - 3].Force));
        // Rang du côté qui regarde dans cette direction.
        static int Near(float turn) => ((int)MathF.Round((MathF.PI / 2 - turn) / MathF.Tau * Sides) % Sides + Sides) % Sides;
        const float dot = 0.05f;
        if (place(new Vector2(dot, 0)) is { } a && place(new Vector2(0, dot)) is { } c && place(new Vector2(-dot, 0)) is { } e && place(new Vector2(0, -dot)) is { } g)
            draw.AddQuadFilled(a, c, e, g, Ink(spots[0].Force / Bands[0].Force));
    }

    // Lueur autour de la silhouette : un quadrillage dont la couleur s'éteint avec la distance au corps.
    private static void Halo(ImDrawListPtr draw, List<Spot[]> parts, Vector4 color, float reach)
    {
        var bones = new List<(Spot A, Spot B)>();
        foreach (var part in parts)
            for (var i = 0; i < part.Length; i++)
            {
                if (!part[i].Hidden) continue;
                var last = i;
                while (last + 1 < part.Length && part[last + 1].Hidden) last++;
                bones.Add((part[i], part[last]));
                i = last;
            }

        if (bones.Count == 0) return;
        Vector2 min = new(float.MaxValue), max = new(float.MinValue);
        foreach (var (a, b) in bones)
        {
            var wide = new Vector2(MathF.Max(a.Half, b.Half) + reach);
            (min, max) = (Vector2.Min(min, Vector2.Min(a.At, b.At) - wide), Vector2.Max(max, Vector2.Max(a.At, b.At) + wide));
        }

        var size = max - min;
        var cell = MathF.Max(3, MathF.Max(size.X, size.Y) / 70);
        var (columns, lines) = ((int)MathF.Ceiling(size.X / cell), (int)MathF.Ceiling(size.Y / cell));
        if (columns < 1 || lines < 1) return;
        var uv = ImGui.GetFontTexUvWhitePixel();
        draw.PrimReserve(columns * lines * 6, (columns + 1) * (lines + 1));
        var first = draw.VtxCurrentIdx;
        for (var y = 0; y <= lines; y++)
        for (var x = 0; x <= columns; x++)
        {
            var at = min + new Vector2(x, y) * cell;
            var near = float.MaxValue;
            foreach (var (a, b) in bones)
            {
                var way = b.At - a.At;
                var part = way.LengthSquared() < 0.01f ? 0 : Math.Clamp(Vector2.Dot(at - a.At, way) / way.LengthSquared(), 0, 1);
                near = MathF.Min(near, Vector2.Distance(at, a.At + way * part) - (a.Half + (b.Half - a.Half) * part));
            }

            var glow = 1 - Math.Clamp(near / reach, 0, 1);
            draw.PrimWriteVtx(at, uv, ImGui.ColorConvertFloat4ToU32(color with { W = color.W * 0.7f * glow * glow }));
        }

        for (var y = 0; y < lines; y++)
        for (var x = 0; x < columns; x++)
        {
            var corner = (uint)(first + y * (columns + 1) + x);
            var below = (uint)(corner + columns + 1);
            foreach (var index in new[] { corner, corner + 1, below + 1, corner, below + 1, below }) draw.PrimWriteIdx((ushort)index);
        }
    }

    // D'abord tout en couleur et un peu plus large, puis le sombre par-dessus : seul le tour reste coloré.
    internal static void Paint(ImDrawListPtr draw, List<Spot[]> parts, Vector4 color, float edge)
    {
        Halo(draw, parts, color, edge * 5);
        Layer(edge, ImGui.ColorConvertFloat4ToU32(color));
        Layer(0, ImGui.ColorConvertFloat4ToU32(new Vector4(0.03f, 0.03f, 0.05f, 1)));

        void Layer(float more, uint ink)
        {
            foreach (var part in parts)
                for (var i = 0; i < part.Length; i++)
                {
                    if (!part[i].Hidden) continue;
                    draw.AddCircleFilled(part[i].At, part[i].Half + more, ink, 40);
                    if (i == 0 || !part[i - 1].Hidden) continue;
                    var (a, b) = (part[i - 1], part[i]);
                    var way = b.At - a.At;
                    if (way.LengthSquared() < 0.01f) continue;
                    way = Vector2.Normalize(way);
                    var side = new Vector2(-way.Y, way.X);
                    draw.AddQuadFilled(a.At + side * (a.Half + more), b.At + side * (b.Half + more), b.At - side * (b.Half + more), a.At - side * (a.Half + more), ink);
                }
        }
    }

    // Pose d'un modèle à cette image, et de quoi passer d'un os à sa place dans le monde.
    private readonly unsafe struct Posed(FFXIVClientStructs.Havok.Animation.Rig.hkaPose* pose, Vector3 position, Quaternion rotation, Vector3 scale)
    {
        public readonly FFXIVClientStructs.Havok.Animation.Rig.hkaPose* Pose = pose;

        public Vector3 World(int bone)
        {
            var place = Pose->ModelPose[bone].Translation;
            return position + Vector3.Transform(new Vector3(place.X, place.Y, place.Z) * scale, rotation);
        }
    }

    private static unsafe Posed? Pose(DrawObject* shown)
    {
        if (shown->Object.GetObjectType() != ObjectType.CharacterBase) return null;
        var skeleton = ((CharacterBase*)shown)->Skeleton;
        if (skeleton == null || skeleton->PartialSkeletonCount == 0 || skeleton->PartialSkeletons == null) return null;
        var pose = skeleton->PartialSkeletons[0].GetHavokPose(0);
        if (pose == null || pose->Skeleton == null || pose->ModelPose.Length == 0) return null;
        return new Posed(pose, skeleton->Transform.Position, skeleton->Transform.Rotation, skeleton->Transform.Scale);
    }

    private unsafe Vector3[]? Joints(DrawObject* shown)
    {
        if (Pose(shown) is not { } pose) return null;
        var skeleton = pose.Pose->Skeleton;
        var now = ImGui.GetTime();
        // Les os se cherchent par leur nom : une fois par seconde suffit.
        if (bonesOf != (nint)skeleton || now - bonesAt > 1)
        {
            (bonesOf, bonesAt) = ((nint)skeleton, now);
            Array.Fill(bones, -1);
            for (var i = 0; i < skeleton->Bones.Length; i++)
                if (Array.IndexOf(Names, skeleton->Bones[i].Name.String) is >= 0 and var found) bones[found] = i;
        }

        var joints = new Vector3[Names.Length];
        for (var i = 0; i < Names.Length; i++)
        {
            if (bones[i] >= 0 && bones[i] < pose.Pose->ModelPose.Length) joints[i] = pose.World(bones[i]);
            // Sans oreilles, la tête prend une taille moyenne ; sans un autre os, pas de silhouette.
            else if (Names[i].StartsWith("j_mimi", StringComparison.Ordinal)) joints[i] = joints[3];
            else return null;
        }

        return joints;
    }
}
