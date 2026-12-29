using System.Numerics;
using System.Text;

namespace JolieAuras;

// Un morceau du personnage (corps, tenue, cheveux, arme) lu dans son fichier de modèle : points, triangles et os qui les portent.
public sealed class BodyMesh
{
    public const int Holds = 8; // os par point, au plus

    public string[] Bones = Array.Empty<string>();
    public Vector3[] Places = Array.Empty<Vector3>();
    public ushort[] Held = Array.Empty<ushort>(); // Holds par point, rang dans Bones
    public float[] Weights = Array.Empty<float>();
    public int[] Corners = Array.Empty<int>(); // trois par triangle
    // Parties que le jeu montre ou cache (cheveux sous un chapeau, mains sous des gants...).
    public (int Start, int Count, uint Mask)[] Parts = Array.Empty<(int, int, uint)>();

    public static BodyMesh? Read(byte[] data)
    {
        if (data.Length < 200) return null;
        ushort U16(int at) => BitConverter.ToUInt16(data, at);
        int I32(int at) => BitConverter.ToInt32(data, at);
        uint U32(int at) => BitConverter.ToUInt32(data, at);

        var recent = U32(0) >= 0x01000006;
        int declarations = U16(12), at = 68 + declarations * 136;
        var textSize = I32(at + 4);
        var text = at + 8;
        string Text(uint offset)
        {
            var from = text + (int)offset;
            var to = Array.IndexOf(data, (byte)0, from);
            return Encoding.UTF8.GetString(data, from, to - from);
        }

        at = text + textSize;
        int meshes = U16(at + 4), attributes = U16(at + 6), submeshes = U16(at + 8), materials = U16(at + 10), bones = U16(at + 12), tables = U16(at + 14);
        int elements = U16(at + 24), shadowMeshes = data[at + 26], shadowParts = U16(at + 38);
        var extra = (data[at + 27] & 0x10) != 0;
        at += 56 + elements * 32;
        var lods = at;
        at += 3 * 60 + (extra ? 3 * 40 : 0);
        var meshAt = at;
        at += meshes * 36 + attributes * 4 + shadowMeshes * 20;
        var partAt = at;
        at += submeshes * 16 + shadowParts * 12 + materials * 4;
        var names = new string[bones];
        for (var i = 0; i < bones; i++) names[i] = Text(U32(at + i * 4));
        at += bones * 4;
        var boneTables = new ushort[tables][];
        for (var i = 0; i < tables; i++)
        {
            var entry = at + (recent ? i * 4 : i * 132);
            var from = recent ? entry + U16(entry) * 4 : entry;
            boneTables[i] = new ushort[recent ? U16(entry + 2) : data[entry + 128]];
            for (var b = 0; b < boneTables[i].Length; b++) boneTables[i][b] = U16(from + b * 2);
        }

        // Un modèle très détaillé se contente du deuxième niveau de détail : il suffit pour un contour.
        var points = 0;
        for (int m = U16(lods), end = m + U16(lods + 2); m < end && m < meshes; m++) points += U16(meshAt + m * 36);
        var lod = points > 7000 && data[64] > 1 && U16(lods + 60 + 2) > 0 ? 1 : 0;
        var vertexAt = I32(16 + lod * 4);
        var cornerAt = I32(28 + lod * 4);
        var places = new List<Vector3>();
        var held = new List<ushort>();
        var weights = new List<float>();
        var corners = new List<int>();
        var parts = new List<(int, int, uint)>();
        int firstMesh = U16(lods + lod * 60), meshCount = U16(lods + lod * 60 + 2);
        for (var m = firstMesh; m < firstMesh + meshCount && m < meshes && m < declarations; m++)
        {
            var mesh = meshAt + m * 36;
            int vertices = U16(mesh), indexCount = I32(mesh + 4), partFirst = U16(mesh + 10), partCount = U16(mesh + 12), table = U16(mesh + 14), startIndex = I32(mesh + 16);
            var elementsOf = new Dictionary<int, (int Stream, int Offset, int Type)>();
            for (var e = 0; e < 17; e++)
            {
                var item = 68 + m * 136 + e * 8;
                if (data[item] == 255) break;
                if (data[item + 4] == 0) elementsOf.TryAdd(data[item + 3], (data[item], data[item + 1], data[item + 2]));
            }

            if (!elementsOf.TryGetValue(0, out var placeOf)) continue;
            int From((int Stream, int Offset, int Type) item, int vertex) => vertexAt + I32(mesh + 20 + item.Stream * 4) + vertex * data[mesh + 32 + item.Stream] + item.Offset;
            var bonesOf = table < boneTables.Length ? boneTables[table] : Array.Empty<ushort>();
            var skinned = elementsOf.TryGetValue(1, out var weightOf) & elementsOf.TryGetValue(2, out var holdOf) && bonesOf.Length > 0;
            var wide = skinned && holdOf.Type == 17 ? 8 : 4;
            var first = places.Count;
            for (var v = 0; v < vertices; v++)
            {
                var place = From(placeOf, v);
                places.Add(placeOf.Type == 14
                    ? new Vector3((float)BitConverter.ToHalf(data, place), (float)BitConverter.ToHalf(data, place + 2), (float)BitConverter.ToHalf(data, place + 4))
                    : new Vector3(BitConverter.ToSingle(data, place), BitConverter.ToSingle(data, place + 4), BitConverter.ToSingle(data, place + 8)));
                for (var k = 0; k < Holds; k++)
                {
                    float weight = 0;
                    ushort bone = 0;
                    if (skinned && k < wide)
                    {
                        var slot = data[From(holdOf, v) + k];
                        weight = data[From(weightOf, v) + k] / 255f;
                        if (slot < bonesOf.Length && bonesOf[slot] < names.Length) bone = bonesOf[slot];
                        else weight = 0;
                    }

                    held.Add(bone);
                    weights.Add(weight);
                }
            }

            var turned = corners.Count;
            for (var i = 0; i < indexCount; i++) corners.Add(first + U16(cornerAt + (startIndex + i) * 2));
            if (partCount == 0) parts.Add((turned, indexCount, 0));
            for (var p = partFirst; p < partFirst + partCount && p < submeshes; p++)
            {
                var part = partAt + p * 16;
                var from = turned + I32(part) - startIndex;
                var count = I32(part + 4);
                if (from >= turned && from + count <= corners.Count) parts.Add((from, count, U32(part + 8)));
            }
        }

        return places.Count == 0 ? null : new BodyMesh { Bones = names, Places = places.ToArray(), Held = held.ToArray(), Weights = weights.ToArray(), Corners = corners.ToArray(), Parts = parts.ToArray() };
    }

    // Tenue faite pour une autre race : le jeu l'adapte os par os, avec ce fichier (« human.pbd »).
    public void Fit(byte[] deformers, ushort from, ushort to)
    {
        if (from == to) return;
        var count = BitConverter.ToInt32(deformers, 0);
        int Header(int race)
        {
            for (var i = 0; i < count; i++)
                if (BitConverter.ToUInt16(deformers, 4 + i * 12) == race) return i;
            return -1;
        }

        // De la race voulue en remontant ses parents, jusqu'à celle du modèle.
        var steps = new List<Dictionary<string, Matrix4x4>>();
        var tree = 4 + count * 12;
        var here = Header(to);
        for (var guard = 0; here >= 0 && guard < 30; guard++)
        {
            var header = 4 + here * 12;
            if (BitConverter.ToUInt16(deformers, header) == from) { Apply(); return; }
            var offset = BitConverter.ToInt32(deformers, header + 4);
            if (offset > 0) steps.Add(Load(offset));
            int parent = BitConverter.ToUInt16(deformers, tree + BitConverter.ToUInt16(deformers, header + 2) * 8);
            here = parent < count ? BitConverter.ToUInt16(deformers, tree + parent * 8 + 6) : -1;
            if (here >= count) here = -1;
        }

        return;

        Dictionary<string, Matrix4x4> Load(int offset)
        {
            var found = new Dictionary<string, Matrix4x4>();
            var bones = BitConverter.ToInt32(deformers, offset);
            var matrices = offset + 4 + bones * 2;
            matrices += (4 - matrices % 4) % 4;
            for (var b = 0; b < bones; b++)
            {
                var text = offset + BitConverter.ToInt16(deformers, offset + 4 + b * 2);
                float F(int i) => BitConverter.ToSingle(deformers, matrices + b * 48 + i * 4);
                found[Encoding.UTF8.GetString(deformers, text, Array.IndexOf(deformers, (byte)0, text) - text)] =
                    new Matrix4x4(F(0), F(4), F(8), 0, F(1), F(5), F(9), 0, F(2), F(6), F(10), 0, F(3), F(7), F(11), 1);
            }

            return found;
        }

        void Apply()
        {
            steps.Reverse();
            var whole = Bones.Select(name => steps.Aggregate(Matrix4x4.Identity, (all, step) => step.TryGetValue(name, out var more) ? all * more : all)).ToArray();
            Places = Bend(whole);
        }
    }

    // Points déplacés par leurs os. Un os inconnu (M44 = 0) ne compte pas.
    public Vector3[] Bend(Matrix4x4[] bones, Matrix4x4? otherwise = null)
    {
        var bent = new Vector3[Places.Length];
        for (var v = 0; v < bent.Length; v++)
        {
            var sum = Vector3.Zero;
            float total = 0;
            for (var k = v * Holds; k < v * Holds + Holds; k++)
            {
                var weight = Weights[k];
                if (weight <= 0) continue;
                ref var bone = ref bones[Held[k]];
                if (bone.M44 == 0) continue;
                sum += Vector3.Transform(Places[v], bone) * weight;
                total += weight;
            }

            bent[v] = total > 0.01f ? sum / total : otherwise is { } whole ? Vector3.Transform(Places[v], whole) : Places[v];
        }

        return bent;
    }
}
