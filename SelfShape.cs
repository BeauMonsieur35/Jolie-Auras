using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Game.ClientState.Objects.Enums;
using Dalamud.Game.ClientState.Objects.Types;
using Dalamud.Interface.Utility;
using FFXIVClientStructs.FFXIV.Client.Game.Object;
using FFXIVClientStructs.FFXIV.Client.Graphics.Scene;
using FFXIVClientStructs.FFXIV.Common.Component.BGCollision;
using CameraManager = FFXIVClientStructs.FFXIV.Client.Game.Control.CameraManager;
using ObjectKind = Dalamud.Game.ClientState.Objects.Enums.ObjectKind;
using ObjectType = FFXIVClientStructs.FFXIV.Client.Graphics.Scene.ObjectType;
using GameObject = FFXIVClientStructs.FFXIV.Client.Game.Object.GameObject;

namespace JolieAuras;

// Le contour du jeu disparaît derrière un boss ou un décor : la partie cachée du personnage est redessinée par-dessus,
// en silhouette sombre bordée de doré. Forme simplifiée, tirée de la pose du personnage.
public sealed class SelfShape
{
    public static readonly Vector4 Gold = new(1, 0.84f, 0.22f, 1);

    // Un morceau de membre : sa place à l'écran, sa demi-largeur, et s'il est caché.
    internal readonly record struct Spot(Vector2 At, float Half, bool Hidden);
    // Un os d'un ennemi, avec l'épaisseur supposée de la chair autour.
    internal readonly record struct Flesh(Vector3 A, Vector3 B, float Half);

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

    private readonly int[] bones = new int[Names.Length];
    private nint bonesOf;
    private double bonesAt = -10;
    private readonly float[] hidden = new float[Limbs.Length * (Steps + 1) + 1];

    public unsafe void Draw(IGameObject self)
    {
        var body = (GameObject*)self.Address;
        if (body == null || body->DrawObject == null || !body->DrawObject->IsVisible) return;
        var cameras = CameraManager.Instance();
        if (cameras == null || cameras->GetActiveCamera() == null) return;
        Vector3 eye = cameras->GetActiveCamera()->SceneCamera.Position;
        if (Joints(body->DrawObject) is not { } joints) return;

        var forward = joints[1] - eye;
        if (forward.Length() < 1.5f) return; // vue à la première personne
        var right = Vector3.Normalize(Vector3.Cross(forward, Vector3.UnitY));
        var flesh = Enemies(self, eye, joints[1]);
        var delta = Math.Min(ImGui.GetIO().DeltaTime, 0.1f) / HoldTime;
        var index = 0;

        Spot? At(Vector3 place, float half)
        {
            var slot = index++;
            var seen = Blocked(eye, place, flesh);
            hidden[slot] = Math.Clamp(hidden[slot] + (seen ? delta : -delta), 0, 1);
            if (!Plugin.GameGui.WorldToScreen(place, out var at) || !Plugin.GameGui.WorldToScreen(place + right * half, out var side)) return null;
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

    // Hitbox du personnage au sol : le cercle, et le point au centre, celui que touchent les zones des ennemis.
    public static void Ring(IGameObject self, Vector4 color)
    {
        const int sides = 64;
        var points = new List<Vector2>();
        for (var i = 0; i < sides; i++)
        {
            var angle = i * MathF.Tau / sides;
            if (!Plugin.GameGui.WorldToScreen(self.Position + new Vector3(MathF.Cos(angle), 0, MathF.Sin(angle)) * self.HitboxRadius, out var at)) return;
            points.Add(at);
        }

        if (!Plugin.GameGui.WorldToScreen(self.Position, out var middle)) return;
        PaintRing(ImGui.GetBackgroundDrawList(), points, middle, color, ImGuiHelpers.GlobalScale);
    }

    internal static void PaintRing(ImDrawListPtr draw, List<Vector2> points, Vector2 middle, Vector4 color, float scale)
    {
        var ink = ImGui.ColorConvertFloat4ToU32(color);
        var dark = ImGui.ColorConvertFloat4ToU32(new Vector4(0, 0, 0, color.W * 0.7f));
        foreach (var (tone, width) in new[] { (dark, 4f), (ink, 2f) })
        {
            foreach (var point in points) draw.PathLineTo(point);
            draw.PathStroke(tone, ImDrawFlags.Closed, width * scale);
            draw.AddCircleFilled(middle, (width / 2 + 1.5f) * scale, tone, 16);
        }
    }

    // D'abord tout en couleur et un peu plus large, puis le sombre par-dessus : seul le tour reste coloré.
    internal static void Paint(ImDrawListPtr draw, List<Spot[]> parts, Vector4 color, float edge)
    {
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

    // Décor (murs, rochers, piliers) ou ennemi entre la caméra et ce point.
    private static bool Blocked(Vector3 eye, Vector3 place, List<Flesh> flesh)
    {
        var way = place - eye;
        var length = way.Length();
        // On s'arrête un peu avant : le sol sous les pieds n'est pas un obstacle.
        if (length > 1 && BGCollisionModule.RaycastMaterialFilter(eye, way / length, out _, length - 0.3f)) return true;
        foreach (var f in flesh)
            if (Behind(eye, place, f)) return true;
        return false;
    }

    // Le regard, de la caméra au point, traverse-t-il cet os et sa chair ?
    internal static bool Behind(Vector3 eye, Vector3 place, Flesh f)
    {
        Vector3 d1 = place - eye, d2 = f.B - f.A, r = eye - f.A;
        float a = Vector3.Dot(d1, d1), e = Vector3.Dot(d2, d2), g = Vector3.Dot(d2, r);
        if (a < 1e-6f) return false;
        float s, t;
        var c = Vector3.Dot(d1, r);
        if (e < 1e-6f) (s, t) = (Math.Clamp(-c / a, 0, 1), 0);
        else
        {
            var b = Vector3.Dot(d1, d2);
            var span = a * e - b * b;
            s = span > 1e-6f ? Math.Clamp((b * g - c * e) / span, 0, 1) : 0;
            t = (b * s + g) / e;
            if (t < 0) (t, s) = (0, Math.Clamp(-c / a, 0, 1));
            else if (t > 1) (t, s) = (1, Math.Clamp((b - c) / a, 0, 1));
        }

        // Tout au bout du regard : l'ennemi est à côté ou derrière, pas devant.
        if ((1 - s) * MathF.Sqrt(a) < 0.25f) return false;
        return Vector3.DistanceSquared(eye + d1 * s, f.A + d2 * t) < f.Half * f.Half;
    }

    // Ennemis assez gros pour cacher quelqu'un, et proches du regard.
    private static unsafe List<Flesh> Enemies(IGameObject self, Vector3 eye, Vector3 chest)
    {
        var list = new List<Flesh>();
        foreach (var other in Plugin.Objects)
        {
            if (other.ObjectKind != ObjectKind.BattleNpc || other.HitboxRadius < 1 || other.Address == self.Address) continue;
            var around = new Flesh(other.Position, other.Position + new Vector3(0, other.HitboxRadius * 2, 0), other.HitboxRadius * 3);
            if (!Behind(eye, chest, around)) continue;
            var shown = ((GameObject*)other.Address)->DrawObject;
            if (shown == null || !shown->IsVisible || Pose(shown) is not { } pose) continue;
            var least = other.HitboxRadius * 0.12f;
            var most = other.HitboxRadius * 0.45f;
            var places = &pose.Pose->ModelPose;
            var parents = &pose.Pose->Skeleton->ParentIndices;
            for (var i = 0; i < places->Length && i < parents->Length; i++)
            {
                int parent = (*parents)[i];
                if (parent <= 0 || parent >= places->Length) continue;
                var (from, to) = (pose.World(parent), pose.World(i));
                list.Add(new Flesh(from, to, Math.Clamp(Vector3.Distance(from, to) * 0.45f, least, most)));
            }

            if (list.Count > 600) break;
        }

        return list;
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
