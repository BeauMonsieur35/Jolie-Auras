using System.Collections.Concurrent;
using System.Numerics;
using System.Text.RegularExpressions;
using FFXIVClientStructs.FFXIV.Client.Graphics.Scene;
using FFXIVClientStructs.Havok.Animation.Rig;
using FFXIVClientStructs.Havok.Common.Base.Math.QsTransform;

namespace JolieAuras;

// Les vrais modèles du personnage, dans sa pose du moment. Tenue, cheveux et arme, mods compris.
public sealed unsafe class SelfBody
{
    // Os d'un squelette : leur nom, et de quoi revenir de leur place de repos.
    private sealed record Rest(string[] Names, Matrix4x4[] Back, double At);

    private readonly Dictionary<nint, Rest> rests = new();
    // Fichiers déjà lus ou en cours de lecture. Vide : illisible, ce morceau est laissé de côté.
    private readonly ConcurrentDictionary<(string Path, ushort Race), BodyMesh?> meshes = new();
    private int reading;

    public string About => $"{meshes.Count(m => m.Value != null)} modèles lus sur {meshes.Count}";

    // Morceaux visibles et leurs os, du modèle vers le monde.
    public List<(BodyMesh Mesh, Matrix4x4[] Bones, Matrix4x4 World, uint Shown)> Pieces(DrawObject* body, double now)
    {
        var found = new List<(BodyMesh, Matrix4x4[], Matrix4x4, uint)>();
        Add(body, found, now);
        // L'arme et le bouclier sont accrochés au personnage. La monture n'en fait pas partie.
        foreach (var child in body->Object.ChildObjects)
            if (child->GetObjectType() == ObjectType.CharacterBase && ((CharacterBase*)child)->GetModelType() == CharacterBase.ModelType.Weapon && ((DrawObject*)child)->IsVisible)
                Add((DrawObject*)child, found, now);
        return found;
    }

    private void Add(DrawObject* shown, List<(BodyMesh, Matrix4x4[], Matrix4x4, uint)> found, double now)
    {
        if (shown->Object.GetObjectType() != ObjectType.CharacterBase) return;
        var character = (CharacterBase*)shown;
        var skeleton = character->Skeleton;
        if (skeleton == null || skeleton->PartialSkeletons == null || character->Models == null) return;
        var world = Matrix(skeleton->Transform.Position, skeleton->Transform.Rotation, skeleton->Transform.Scale);
        var bones = new Dictionary<string, Matrix4x4>();
        for (var p = 0; p < skeleton->PartialSkeletonCount; p++)
        {
            var pose = skeleton->PartialSkeletons[p].GetHavokPose(0);
            if (pose == null || pose->Skeleton == null) continue;
            var rest = RestOf(pose->Skeleton, now);
            // Visage et cheveux ont leur propre squelette, accroché au corps par un os qu'ils ont en commun.
            for (var i = 0; i < rest.Names.Length && i < pose->ModelPose.Length; i++)
                bones.TryAdd(rest.Names[i], rest.Back[i] * Matrix(pose->ModelPose[i]) * world);
        }

        var race = character->GetModelType() == CharacterBase.ModelType.Human ? ((Human*)character)->RaceSexId : (ushort)0;
        for (var slot = 0; slot < character->SlotCount && slot < 32; slot++)
        {
            var model = character->Models[slot];
            if (model == null || model->ModelResourceHandle == null) continue;
            var path = model->ModelResourceHandle->FileName.ToString();
            if (path.Length == 0 || Mesh(path, race) is not { } mesh) continue;
            var held = new Matrix4x4[mesh.Bones.Length];
            for (var b = 0; b < held.Length; b++) held[b] = bones.GetValueOrDefault(mesh.Bones[b]); // inconnu : tout à zéro, ignoré
            found.Add((mesh, held, world, model->EnabledAttributeIndexMask));
        }
    }

    // Lu à part la première fois : le morceau apparaît dès qu'il est prêt.
    private BodyMesh? Mesh(string path, ushort race)
    {
        if (meshes.TryGetValue((path, race), out var known)) return known;
        if (Interlocked.CompareExchange(ref reading, 1, 0) != 0) return null;
        if (meshes.Count > 150) meshes.Clear();
        Task.Run(() =>
        {
            BodyMesh? mesh = null;
            try
            {
                // Un mod : « |...|C:\...\fichier.mdl ». Sinon, un fichier du jeu.
                var file = path[(path.LastIndexOf('|') + 1)..];
                var data = Path.IsPathRooted(file) ? File.ReadAllBytes(file) : Plugin.DataManager.GetFile(file)?.Data;
                if (data != null) mesh = BodyMesh.Read(data);
                if (mesh != null && race != 0 && Made(file) is { } made and not 0 && made != race && Plugin.DataManager.GetFile("chara/xls/boneDeformer/human.pbd")?.Data is { } deformers)
                    mesh.Fit(deformers, made, race);
            }
            catch (Exception e)
            {
                Plugin.Log.Warning($"Silhouette : modèle illisible, {Path.GetFileName(path)} ({e.Message})");
            }

            meshes[(path, race)] = mesh;
            Volatile.Write(ref reading, 0);
        });
        return null;
    }

    // Race pour laquelle le modèle est fait : c1101e0279_top.mdl → 1101.
    private static ushort Made(string file) => Regex.Match(Path.GetFileName(file), @"^c(\d{4})") is { Success: true } match ? ushort.Parse(match.Groups[1].Value) : (ushort)0;

    private Rest RestOf(hkaSkeleton* skeleton, double now)
    {
        if (rests.TryGetValue((nint)skeleton, out var known) && now - known.At < 5 && known.Names.Length == skeleton->Bones.Length) return known;
        if (rests.Count > 40) rests.Clear();
        var count = Math.Min(skeleton->Bones.Length, Math.Min(skeleton->ReferencePose.Length, skeleton->ParentIndices.Length));
        var names = new string[skeleton->Bones.Length];
        var back = new Matrix4x4[names.Length];
        var whole = new Matrix4x4[names.Length];
        for (var i = 0; i < names.Length; i++)
        {
            names[i] = skeleton->Bones[i].Name.String ?? string.Empty;
            if (i >= count) continue;
            int parent = skeleton->ParentIndices[i];
            whole[i] = Matrix(skeleton->ReferencePose[i]) * (parent >= 0 && parent < i ? whole[parent] : Matrix4x4.Identity);
            if (!Matrix4x4.Invert(whole[i], out back[i])) back[i] = default;
        }

        return rests[(nint)skeleton] = new Rest(names, back, now);
    }

    private static Matrix4x4 Matrix(Vector3 place, Quaternion turn, Vector3 scale) =>
        Matrix4x4.CreateScale(scale) * Matrix4x4.CreateFromQuaternion(turn) * Matrix4x4.CreateTranslation(place);

    private static Matrix4x4 Matrix(in hkQsTransformf t) =>
        Matrix(new Vector3(t.Translation.X, t.Translation.Y, t.Translation.Z), new Quaternion(t.Rotation.X, t.Rotation.Y, t.Rotation.Z, t.Rotation.W), new Vector3(t.Scale.X, t.Scale.Y, t.Scale.Z));
}
