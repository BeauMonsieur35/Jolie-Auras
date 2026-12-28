using System.Numerics;
using System.Runtime.InteropServices;
using Dalamud.Bindings.ImGui;

namespace JolieAuras;

// Info-bulles du jeu (action, objet) : elles passent devant les modules.
// Le jeu est toujours dessiné dessous : on découpe donc ce qu'elles recouvrent, sans cacher le reste.
public sealed unsafe partial class Overlay
{
    private static readonly string[] TipNames = { "ActionDetail", "ItemDetail", "Tooltip" };
    private static readonly List<(Vector2 Min, Vector2 Max)> tips = new(); // remplie par GameWindows, vidée à chaque image

    private static bool IsTip(ReadOnlySpan<byte> name)
    {
        foreach (var tip in TipNames)
        {
            if (name.Length <= tip.Length || name[tip.Length] != 0) continue;
            var same = true;
            for (var i = 0; i < tip.Length && same; i++) same = name[i] == (byte)tip[i];
            if (same) return true;
        }

        return false;
    }

    // Après tout le dessin : retire des fenêtres des modules la place des info-bulles.
    private static void CutTips()
    {
        if (tips.Count == 0) return;
        ref var windows = ref ImGui.GetCurrentContext().Windows;
        for (var i = 0; i < windows.Size; i++)
        {
            var window = windows[i];
            if (!window.Active) continue;
            var name = MemoryMarshal.CreateReadOnlySpanFromNullTerminated(window.Name);
            if (!name.StartsWith("##jolie"u8) && !name.StartsWith("##role"u8)) continue;
            Cut(ref window.DrawList.CmdBuffer);
        }
    }

    private static void Cut(ref ImVector<ImDrawCmd> commands)
    {
        var parts = new List<ImDrawCmd>();
        var changed = false;
        for (var i = 0; i < commands.Size; i++)
        {
            var whole = new List<ImDrawCmd> { commands[i] };
            if (commands[i].UserCallback == null)
                foreach (var (min, max) in tips)
                {
                    var rest = new List<ImDrawCmd>();
                    foreach (var part in whole)
                    {
                        var c = part.ClipRect; // X, Y : coin haut gauche ; Z, W : coin bas droit
                        if (min.X >= c.Z || max.X <= c.X || min.Y >= c.W || max.Y <= c.Y) { rest.Add(part); continue; }
                        changed = true;
                        var (top, bottom) = (Math.Max(c.Y, min.Y), Math.Min(c.W, max.Y));
                        Keep(part, new Vector4(c.X, c.Y, c.Z, top));
                        Keep(part, new Vector4(c.X, bottom, c.Z, c.W));
                        Keep(part, new Vector4(c.X, top, min.X, bottom));
                        Keep(part, new Vector4(max.X, top, c.Z, bottom));
                    }

                    whole = rest;

                    void Keep(ImDrawCmd part, Vector4 clip)
                    {
                        if (clip.Z <= clip.X || clip.W <= clip.Y) return;
                        part.ClipRect = clip;
                        rest.Add(part);
                    }
                }

            parts.AddRange(whole);
        }

        if (!changed) return;
        commands.Resize(0);
        foreach (var part in parts) commands.PushBack(part);
    }
}
