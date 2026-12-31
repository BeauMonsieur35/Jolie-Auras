using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility;

namespace JolieAuras;

// Contour noir autour de tous les textes des réglages. Une fois les fenêtres dessinées, chaque lettre reçoit ses copies noires,
// juste derrière elle : aucun texte n'a à s'en occuper, y compris les champs, les listes et les info-bulles.
public static unsafe class TextEdge
{
    private const int Most = 65500; // sommets qu'une liste de dessin peut désigner
    private const float DarkInk = 0.35f; // texte foncé sur un bouton clair : un contour noir le boucherait

    private static readonly Vector2[] Around = { new(-1, -1), new(1, -1), new(-1, 1), new(1, 1), new(0, -1), new(-1, 0), new(1, 0), new(0, 1) };
    // Exemples dessinés dans les réglages : ils gardent le contour choisi par le joueur.
    private static readonly List<(nint List, int From, int To)> samples = new();
    private static readonly HashSet<ulong> letters = new(); // images des polices
    private static ushort[] order = new ushort[8192];

    public static void Sample(Action draw)
    {
        var list = ImGui.GetWindowDrawList().Handle;
        var from = list->VtxBuffer.Size;
        draw();
        samples.Add(((nint)list, from, list->VtxBuffer.Size));
    }

    // Police en cours : ses images servent à reconnaître les lettres.
    public static void Learn()
    {
        letters.Clear();
        var atlas = ImGui.GetFont().ContainerAtlas;
        if (atlas.IsNull) return;
        for (var i = 0; i < atlas.Textures.Size; i++) letters.Add(atlas.Textures[i].TexID.Handle);
    }

    // Les fenêtres dont le nom contient l'un de ceux-là, avec leurs listes et leurs info-bulles.
    public static void Apply(params string[] names)
    {
        try
        {
            if (letters.Count == 0) return;
            var marks = names.Select(System.Text.Encoding.UTF8.GetBytes).ToArray();
            var edge = MathF.Max(1, MathF.Round(ImGuiHelpers.GlobalScale));
            ref var windows = ref ImGui.GetCurrentContext().Windows;
            for (var i = 0; i < windows.Size; i++)
            {
                var window = windows[i].Handle;
                if (window->Active != 0 && window->Hidden == 0 && Ours(window, marks)) Dress(window->DrawList, edge);
            }
        }
        finally { samples.Clear(); }
    }

    private static bool Ours(ImGuiWindow* window, byte[][] marks)
    {
        for (var depth = 0; window != null && depth < 16; depth++, window = window->ParentWindowInBeginStack)
        {
            var name = System.Runtime.InteropServices.MemoryMarshal.CreateReadOnlySpanFromNullTerminated(window->Name);
            foreach (var mark in marks) if (name.IndexOf(mark) >= 0) return true;
        }

        return false;
    }

    private static void Dress(ImDrawList* list, float edge)
    {
        var (points, before) = (list->VtxBuffer.Size, list->IdxBuffer.Size);
        if (before == 0 || list->Splitter.Count > 1 || list->VtxCurrentIdx != points) return;

        var count = 0;
        for (var c = 0; c < list->CmdBuffer.Size; c++)
        {
            var cmd = list->CmdBuffer.Data + c;
            if (cmd->VtxOffset != 0 || cmd->IdxOffset + cmd->ElemCount > before) return;
            if (!letters.Contains(cmd->TextureId.Handle)) continue;
            for (var k = cmd->IdxOffset; k < cmd->IdxOffset + cmd->ElemCount;)
                if (Letter(list, k, cmd->IdxOffset + cmd->ElemCount)) { count++; k += 6; }
                else k += 3;
        }

        // Huit copies par lettre, ou quatre si la page est très remplie.
        var copies = points + count * 32 <= Most ? 8 : points + count * 16 <= Most ? 4 : 0;
        if (count == 0 || copies == 0) return;

        if (order.Length < before) order = new ushort[before * 2];
        new Span<ushort>(list->IdxBuffer.Data, before).CopyTo(order);
        var commands = list->CmdBuffer.Size;
        list->PrimReserve(count * copies * 6, count * copies * 4);
        var vertices = list->VtxBuffer.Data;
        var indices = list->IdxBuffer.Data;
        var (vertex, index) = (points, 0);
        for (var c = 0; c < commands; c++)
        {
            var cmd = list->CmdBuffer.Data + c;
            var from = (int)cmd->IdxOffset;
            var to = c + 1 < commands ? from + (int)cmd->ElemCount : before;
            var start = index;
            var known = letters.Contains(cmd->TextureId.Handle);
            for (var k = from; k < to;)
            {
                // Une suite de lettres : tous les contours d'abord, pour qu'aucun ne passe sur la lettre d'à côté.
                var end = k;
                while (known && end + 6 <= to && Kept(vertices, order, end)) end += 6;
                if (end == k)
                {
                    for (var step = 0; step < 3 && k < to; step++) indices[index++] = order[k++];
                    continue;
                }

                for (var way = 0; way < copies; way++)
                    for (var l = k; l < end; l += 6)
                    {
                        var first = vertices + order[l];
                        for (var p = 0; p < 4; p++)
                            vertices[vertex + p] = new ImDrawVert { Pos = first[p].Pos + Around[way] * edge, Uv = first[p].Uv, Col = first[p].Col & 0xFF000000 };
                        for (var p = 0; p < 6; p++) indices[index++] = (ushort)(vertex + order[l + p] - order[l]);
                        vertex += 4;
                    }

                while (k < end) indices[index++] = order[k++];
            }

            (cmd->IdxOffset, cmd->ElemCount) = ((uint)start, (uint)(index - start));
        }

        // ImGui peut encore ajouter à la suite.
        list->VtxCurrentIdx = (uint)vertex;
        list->VtxWritePtr = vertices + vertex;
        list->IdxWritePtr = indices + index;

        bool Letter(ImDrawList* from, uint at, uint limit) => at + 6 <= limit && IsLetter(list, from->VtxBuffer.Data, from->IdxBuffer.Data + at, points);

        bool Kept(ImDrawVert* data, ushort[] all, int at)
        {
            fixed (ushort* six = &all[at]) return IsLetter(list, data, six, points);
        }
    }

    // Un rectangle droit qui prend un morceau d'image de la police, assez clair, hors des exemples.
    private static bool IsLetter(ImDrawList* list, ImDrawVert* data, ushort* six, int points)
    {
        int a = six[0];
        if (a + 3 >= points || six[1] != a + 1 || six[2] != a + 2 || six[3] != a || six[4] != a + 2 || six[5] != a + 3) return false;
        var v = data + a;
        if (v[0].Uv.X == v[2].Uv.X || v[0].Uv.Y == v[2].Uv.Y || v[0].Uv.Y != v[1].Uv.Y || v[0].Uv.X != v[3].Uv.X || v[0].Pos.Y != v[1].Pos.Y || v[0].Pos.X != v[3].Pos.X) return false;
        var ink = v[0].Col;
        if (((ink & 0xFF) * 0.3f + (ink >> 8 & 0xFF) * 0.59f + (ink >> 16 & 0xFF) * 0.11f) / 255 < DarkInk) return false;
        foreach (var sample in samples) if (sample.List == (nint)list && a >= sample.From && a < sample.To) return false;
        return true;
    }
}
