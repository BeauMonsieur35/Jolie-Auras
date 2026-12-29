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
// d'un contour doré qui suit ses vrais modèles.
public sealed class SelfShape : IDisposable
{
    public static readonly Vector4 Gold = new(1, 0.84f, 0.22f, 1);

    private static readonly string[] Names =
    {
        "j_kosi", "j_sebo_c", "j_kubi", "j_kao", "j_mimi_l", "j_mimi_r",
        "j_ude_a_l", "j_ude_b_l", "j_te_l", "j_ude_a_r", "j_ude_b_r", "j_te_r",
        "j_asi_a_l", "j_asi_b_l", "j_asi_d_l", "j_asi_e_l", "j_asi_a_r", "j_asi_b_r", "j_asi_d_r", "j_asi_e_r",
    };

    // Membres : d'un os à l'autre.
    private static readonly (int From, int To)[] Limbs =
    {
        (0, 1), (1, 2), (2, 3),
        (6, 9), (12, 16),
        (6, 7), (7, 8), (9, 10), (10, 11),
        (12, 13), (13, 14), (14, 15),
        (16, 17), (17, 18), (18, 19),
    };

    private const int Steps = 4; // points par membre
    private const float HoldTime = 0.12f; // un obstacle qui passe en un éclair ne fait pas clignoter la silhouette

    private readonly DepthView depth = new();
    private double toldAt = -100;
    private readonly SelfBody body3d = new();
    // Contour affiché, la place du personnage quand il a été calculé, et le calcul en cours.
    private (BodyOutline.Shape Shape, Vector2 Center, double At) outline = (BodyOutline.Shape.None, default, -10);
    private Task<BodyOutline.Shape>? tracing;
    private Vector2 tracedCenter;
    private readonly BodyOutline.Memory steady = new();
    private float height = 1; // des pieds à la tête, ne change que si l'écart est net
    private float[]? distances; // de ce que le jeu a dessiné autour du personnage, à la dernière lecture
    private int made, frames; // contours calculés et images affichées, pour la mise au point
    private float sway, apart; // pour la mise au point : les plus grands écarts vus
    private readonly int[] bones = new int[Names.Length];
    private nint bonesOf;
    private double bonesAt = -10;
    private readonly bool[] blocked = new bool[Limbs.Length * (Steps + 1) + 1];
    private readonly float[] hidden = new float[Limbs.Length * (Steps + 1) + 1];

    public void Dispose() => depth.Dispose();

    public unsafe void Draw(IGameObject self, SelfGlowConfig config, List<(Vector2 Min, Vector2 Max)> covers)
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
        var now = ImGui.GetTime();
        var stand = joints != null ? Math.Clamp(joints[3].Y - self.Position.Y, 0.5f, 3) : height;
        if (MathF.Abs(stand - height) > 0.25f) height = stand;
        // La place du modèle dessiné, pas celle du personnage : en course, les deux diffèrent un peu.
        Vector3 feet = body->DrawObject->Object.Position;
        var anchor = feet + new Vector3(0, height * 0.6f, 0);
        Plugin.GameGui.WorldToScreen(anchor, out var center);
        // Silhouette à l'écran en ce moment : le cercle passe derrière elle aussi.
        var shape = config.Through && now - outline.At < 0.3 && hidden.Any(h => h >= 0.5f) ? outline.Shape : BodyOutline.Shape.None;
        var shift = center - outline.Center;
        if (config.Ring) Ring(self, config.RingColor, Math.Clamp(config.RingSize, 30, 200) / 100f, Math.Clamp(config.DotSize, 50, 600) / 100f * 0.05f, fresh ? at => depth.Distance((at - screen.Pos) / screen.Size) : null, Away, eye, tall, delta, at => shape.Inside(at - shift), covers);
        if (!config.Through || joints == null)
        {
            if (fresh) depth.End();
            return;
        }


        void At(Vector3 place)
        {
            var slot = index++;
            if (!Plugin.GameGui.WorldToScreen(place, out var at)) return;
            if (fresh) blocked[slot] = depth.Distance((at - screen.Pos) / screen.Size) is { } there && there < Away(place) - margin;
            hidden[slot] = Math.Clamp(hidden[slot] + (blocked[slot] ? delta : -delta), 0, 1);
        }

        // Quelques points le long des membres : au moins un caché, et le contour est calculé.
        foreach (var limb in Limbs)
            for (var i = 0; i <= Steps; i++)
                At(Vector3.Lerp(joints[limb.From], joints[limb.To], (float)i / Steps));

        At(joints[3]);
        Plugin.GameGui.WorldToScreen(joints[1], out var chest);
        // Le même point avec la caméra qui sert au contour : l'écart entre les deux est rattrapé au dessin.
        // Le jeu décale parfois l'image d'une fraction de pixel (anticrénelage) : pas le contour.
        var projection = (Matrix4x4)cameras->GetActiveCamera()->SceneCamera.RenderCamera->ProjectionMatrix;
        sway = Math.Max(sway, MathF.Max(MathF.Abs(projection.M31), MathF.Abs(projection.M32)) * screen.Size.X / 2);
        projection.M31 = projection.M32 = 0;
        var clip = Vector4.Transform(new Vector4(Vector3.Transform(anchor, view), 1), projection);
        if (clip.W <= 0.05f)
        {
            if (fresh) depth.End();
            return;
        }

        var own = screen.Pos + new Vector2(0.5f + clip.X / clip.W / 2, 0.5f - clip.Y / clip.W / 2) * screen.Size;
        apart = Math.Max(apart, Vector2.Distance(own, center));
        if (tracing is { IsCompleted: true })
        {
            if (tracing.IsCompletedSuccessfully) outline = (tracing.Result, tracedCenter, now);
            else Plugin.Log.Warning($"Silhouette : {tracing.Exception?.InnerException}");
            tracing = null;
        }

        var covered = hidden.Any(h => h >= 0.5f);
        if (covered && (fresh || distances != null))
        {
            // Une petite image autour du personnage, assez large pour son arme. Elle est attachée à ses pieds et toujours
            // découpée pareil : si elle suivait sa respiration, le contour tremblerait.
            Plugin.GameGui.WorldToScreen(anchor + right, out var yard);
            var reach = Vector2.Distance(center, yard) * (height * 0.7f + 0.7f);
            if (reach is > 5 and < 4000)
            {
                const int count = 200, step = 2;
                var cell = reach * 2 / count;
                var corner = own - screen.Pos - new Vector2(reach);
                if (fresh)
                {
                    // Les distances n'arrivent que toutes les deux ou trois images : gardées entre-temps, pour refaire le contour à chaque image.
                    // Elles suivent la caméra affichée, qui peut avoir une image de retard sur celle du modèle.
                    var seen = corner + center - own;
                    distances = new float[count / step * (count / step)];
                    for (var y = 0; y < count / step; y++)
                    for (var x = 0; x < count / step; x++)
                        distances[y * (count / step) + x] = depth.Distance((seen + new Vector2(x + 0.5f, y + 0.5f) * cell * step) / screen.Size) ?? float.MaxValue;
                }

                if (tracing == null && distances != null)
                {
                    var scene = new BodyOutline.Scene(body3d.Pieces(body->DrawObject, now), view, projection, screen.Size, corner, cell, count, count, distances, margin, step);
                    (tracedCenter, var origin) = (own, screen.Pos);
                    made++;
                    tracing = Task.Run(() =>
                    {
                        var shape = BodyOutline.Trace(scene, false, steady, now);
                        foreach (var trace in shape.Traces)
                            for (var i = 0; i < trace.Length; i++) trace[i] += origin;
                        return shape with { Corner = shape.Corner + origin };
                    });
                }
            }
        }
        else if (!covered) distances = null;

        if (covered) frames++;
        if (fresh)
        {
            // Trace pour la mise au point, toutes les 20 secondes au plus.
            if (covered && now - toldAt > 20)
            {
                toldAt = now;
                Plugin.Log.Information($"Silhouette : poitrine à {Away(joints[1]):0.00}, dessiné à {depth.Distance((chest - screen.Pos) / screen.Size):0.00} ; {blocked.Count(b => b)} points cachés sur {blocked.Length} ; {body3d.About} ; {outline.Shape.Traces.Count} traits ; décalage du jeu {sway:0.00} px, écart de caméra {apart:0.00} px ; {made} contours pour {frames} images");
                (sway, apart, made, frames) = (0, 0, 0, 0);
            }

            depth.End();
        }

        // Entre deux calculs, le contour suit le personnage.
        if (covered && now - outline.At < 0.3) Paint(ImGui.GetBackgroundDrawList(), outline.Shape.Traces, center - outline.Center, config.Tint().Mine, ImGuiHelpers.GlobalScale, covers);
    }

    // Cercle au sol : rayon (1 : la hitbox) et force de la couleur. Un voile léger, un bord lumineux, un halo dehors.
    private static readonly (float Reach, float Force)[] Bands =
        { (0.03f, 0.1f), (0.15f, 0.1f), (0.27f, 0.11f), (0.39f, 0.13f), (0.5f, 0.15f), (0.61f, 0.17f), (0.72f, 0.2f), (0.82f, 0.25f), (0.93f, 0.4f), (0.96f, 1), (1f, 1), (1.03f, 0.4f), (1.12f, 0) };
    private const int Sides = 144;
    // Point au centre : plein, bord adouci.
    private static readonly (float Reach, float Force)[] DotBands = { (0, 1), (0.45f, 1), (0.9f, 1), (1.1f, 0) };
    private const int DotSides = 24;
    private readonly float[] stepped = new float[Sides * Bands.Length + DotSides * DotBands.Length];

    // Hitbox du personnage : le cercle passe derrière ses jambes, mais reste visible à travers un boss.
    private void Ring(IGameObject self, Vector4 color, float size, float dot, Func<Vector2, float?>? drawn, Func<Vector3, float> away, Vector3 eye, float tall, float delta, Func<Vector2, float> inside, List<(Vector2 Min, Vector2 Max)> covers)
    {
        Vector3 Ground(Vector2 way) => self.Position + new Vector3(way.X, 0, way.Y) * self.HitboxRadius * size;
        Vector2? Place(Vector2 way) => Plugin.GameGui.WorldToScreen(Ground(way), out var at) ? at : null;
        PaintRing(ImGui.GetBackgroundDrawList(), Place, color, self.Rotation, dot / size, (index, way, at) =>
        {
            if (drawn != null)
            {
                var ground = Ground(way);
                var far = away(ground);
                var front = drawn(at) is { } there ? far - there : 0;
                // Dessiné juste devant ce bout de sol : c'est mon personnage (ou ma monture), le cercle passe derrière. Plus loin devant : un obstacle.
                var mine = front > 0 && front < tall && Above(ground, eye, self.Position, front / far);
                stepped[index] = Math.Clamp(stepped[index] + (mine ? delta : -delta), 0, 1);
            }

            return MathF.Min(1 - stepped[index], 1 - inside(at));
        }, covers);
    }

    // Ce qui est dessiné devant ce bout de sol est-il assez haut pour être le personnage ? L'herbe et les bosses ne comptent pas :
    // près des jambes, quelques centimètres suffisent ; vers le bord du cercle, il en faut davantage.
    internal static bool Above(Vector3 ground, Vector3 eye, Vector3 center, float part)
    {
        var drawn = ground + (eye - ground) * part;
        var aside = Vector2.Distance(new Vector2(drawn.X, drawn.Z), new Vector2(center.X, center.Z));
        return drawn.Y - center.Y > 0.06f + 0.2f * Math.Clamp((aside - 0.15f) / 0.25f, 0, 1);
    }

    internal static void PaintRing(ImDrawListPtr draw, Func<Vector2, Vector2?> place, Vector4 color, float facing, float dot, Func<int, Vector2, Vector2, float> shown, List<(Vector2 Min, Vector2 Max)> covers)
    {
        var spots = new (Vector2 At, float Force)[Sides * Bands.Length + DotSides * DotBands.Length];
        if (!Fill(0, Sides, Bands, 1) || !Fill(Sides * Bands.Length, DotSides, DotBands, dot)) return;

        bool Fill(int start, int sides, (float Reach, float Force)[] bands, float size)
        {
            for (var i = 0; i < sides; i++)
            for (var b = 0; b < bands.Length; b++)
            {
                var way = new Vector2(MathF.Cos(i * MathF.Tau / sides), MathF.Sin(i * MathF.Tau / sides)) * bands[b].Reach * size;
                if (place(way) is not { } at) return false;
                var index = start + i * bands.Length + b;
                spots[index] = (at, bands[b].Force * shown(index, way, at));
            }

            return true;
        }

        Around(draw, spots.Select(s => s.At), 20, covers, () => PaintRing(draw, spots, place, color, facing));
    }

    private static void PaintRing(ImDrawListPtr draw, (Vector2 At, float Force)[] spots, Func<Vector2, Vector2?> place, Vector4 color, float facing)
    {
        uint Ink(float force) => ImGui.ColorConvertFloat4ToU32(color with { W = color.W * force });
        Mesh(0, Sides, Bands.Length);

        // Petite pointe devant soi, et le point au centre : l'endroit que touchent les zones des ennemis.
        Vector2 Front(float turn, float reach) => new Vector2(MathF.Sin(facing + turn), MathF.Cos(facing + turn)) * reach;
        if (place(Front(0, 1.2f)) is { } tip && place(Front(0.13f, 0.985f)) is { } left && place(Front(-0.13f, 0.985f)) is { } right)
            draw.AddTriangleFilled(tip, left, right, Ink(spots[Near(facing) * Bands.Length + Bands.Length - 3].Force));
        // Rang du côté qui regarde dans cette direction.
        static int Near(float turn) => ((int)MathF.Round((MathF.PI / 2 - turn) / MathF.Tau * Sides) % Sides + Sides) % Sides;
        Mesh(Sides * Bands.Length, DotSides, DotBands.Length);

        void Mesh(int start, int sides, int bands)
        {
            var uv = ImGui.GetFontTexUvWhitePixel();
            draw.PrimReserve(sides * (bands - 1) * 6, sides * bands);
            var first = draw.VtxCurrentIdx;
            for (var i = 0; i < sides * bands; i++) draw.PrimWriteVtx(spots[start + i].At, uv, Ink(spots[start + i].Force));
            for (var i = 0; i < sides; i++)
            for (var b = 0; b < bands - 1; b++)
            {
                var here = (uint)(first + i * bands + b);
                var next = (uint)(first + (i + 1) % sides * bands + b);
                foreach (var index in new[] { here, here + 1, next + 1, here, next + 1, next }) draw.PrimWriteIdx((ushort)index);
            }
        }
    }

    // Dessine sans passer devant les fenêtres du jeu : le même dessin, découpé dans chaque zone libre autour d'elles.
    private static void Around(ImDrawListPtr draw, IEnumerable<Vector2> points, float edge, List<(Vector2 Min, Vector2 Max)> covers, Action paint)
    {
        Vector2 min = new(float.MaxValue), max = new(float.MinValue);
        foreach (var point in points) (min, max) = (Vector2.Min(min, point), Vector2.Max(max, point));
        if (min.X > max.X) return;
        min -= new Vector2(edge);
        max += new Vector2(edge);
        foreach (var (from, to) in Free(min, max, covers))
        {
            draw.PushClipRect(from, to, true);
            paint();
            draw.PopClipRect();
        }
    }

    // Ce qui reste d'un rectangle une fois les fenêtres retirées, en morceaux qui ne se recouvrent pas.
    internal static List<(Vector2 Min, Vector2 Max)> Free(Vector2 min, Vector2 max, List<(Vector2 Min, Vector2 Max)> covers)
    {
        // Pixels entiers : pas de trait clair ou sombre à la jointure de deux morceaux.
        static Vector2 Whole(Vector2 v) => new(MathF.Round(v.X), MathF.Round(v.Y));
        var free = new List<(Vector2 Min, Vector2 Max)> { (Whole(min), Whole(max)) };
        foreach (var cover in covers)
        {
            var (low, high) = (Whole(cover.Min), Whole(cover.Max));
            var left = new List<(Vector2 Min, Vector2 Max)>();
            foreach (var (a, b) in free)
            {
                if (low.X >= b.X || high.X <= a.X || low.Y >= b.Y || high.Y <= a.Y) { left.Add((a, b)); continue; }
                var top = MathF.Max(a.Y, low.Y);
                var bottom = MathF.Min(b.Y, high.Y);
                if (low.Y > a.Y) left.Add((a, new Vector2(b.X, low.Y)));
                if (high.Y < b.Y) left.Add((new Vector2(a.X, high.Y), b));
                if (low.X > a.X) left.Add((new Vector2(a.X, top), new Vector2(low.X, bottom)));
                if (high.X < b.X) left.Add((new Vector2(high.X, top), new Vector2(b.X, bottom)));
            }

            free = left;
        }

        return free;
    }

    // Le contour : une lueur douce, puis le trait.
    internal static void Paint(ImDrawListPtr draw, List<Vector2[]> traces, Vector2 shift, Vector4 color, float scale, List<(Vector2 Min, Vector2 Max)> covers) =>
        Around(draw, traces.SelectMany(t => t).Select(p => p + shift), 6 * scale, covers, () => PaintTraces(draw, traces, shift, color, scale));

    private static void PaintTraces(ImDrawListPtr draw, List<Vector2[]> traces, Vector2 shift, Vector4 color, float scale)
    {
        foreach (var (force, width) in new[] { (0.12f, 9f), (0.22f, 5f), (1f, 2f) })
        {
            var ink = ImGui.ColorConvertFloat4ToU32(color with { W = color.W * force });
            foreach (var trace in traces)
            {
                foreach (var point in trace) draw.PathLineTo(point + shift);
                draw.PathStroke(ink, ImDrawFlags.None, width * scale);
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
