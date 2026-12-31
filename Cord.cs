using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility;

namespace JolieAuras;

// Corde du point de fixation : un clic droit sur le point la sort, un clic sur un élément l'y attache. Un clic droit sur une corde retire le lien.
public sealed partial class Overlay
{
    private bool cordOut, cordNew; // sortie : elle suit la souris sans rien tenir
    private (string Id, double At) cordTied = (string.Empty, -10); // dernier élément lié : il s'allume un instant

    private const ImGuiWindowFlags CordFlags = ImGuiWindowFlags.NoDecoration | ImGuiWindowFlags.NoBackground | ImGuiWindowFlags.NoMove | ImGuiWindowFlags.NoSavedSettings | ImGuiWindowFlags.NoNav;

    // La fenêtre en cours passe derrière nos vraies fenêtres (réglages, journal, panneaux, Jolie-Miroir), jamais devant.
    private static unsafe void BehindWindows()
    {
        var window = ImGuiP.GetCurrentWindow();
        ref var windows = ref ImGui.GetCurrentContext().Windows;
        for (var i = 0; i < windows.Size; i++)
        {
            var other = windows[i];
            if (other.Handle == window.Handle) return; // déjà derrière la première
            if (!other.WasActive || other.RootWindow.Handle != other.Handle || !Named(other, "###jolie"u8) || Named(other, "###jolieaurasfates"u8)) continue; // la liste des ALÉA est un élément comme un autre : elle se lie
            ImGuiP.BringWindowToDisplayBehind(window, other);
            return;
        }
    }

    // Pour dessiner dans tout l'écran depuis la fenêtre en cours, donc derrière les réglages. À refermer par PopClipRect.
    private static ImDrawListPtr WholeScreen()
    {
        var screen = ImGui.GetMainViewport();
        ImGui.PushClipRect(screen.Pos, screen.Pos + screen.Size, false);
        return ImGui.GetWindowDrawList();
    }

    // Le prochain clic choisit l'élément. Une fenêtre invisible couvre l'écran : ce clic ne déplace rien et n'atteint pas le jeu.
    private void PullCord(Vector2 middle, float scale)
    {
        var mouse = ImGui.GetMousePos();
        var screen = ImGui.GetMainViewport();
        ImGuiHelpers.ForceNextWindowMainViewport();
        ImGui.SetNextWindowPos(screen.Pos, ImGuiCond.Always);
        ImGui.SetNextWindowSize(screen.Size, ImGuiCond.Always);
        if (cordNew) ImGui.SetNextWindowFocus();
        cordNew = false;
        ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, Vector2.Zero);
        if (ImGui.Begin("##jolielier", CordFlags))
        {
            BehindWindows();
            var over = ImGui.GetWindowDrawList();
            ImGui.InvisibleButton("##lier", screen.Size);
            if (ImGui.IsItemHovered()) ImGui.SetMouseCursor(ImGuiMouseCursor.Hand);
            var found = UnderCord(mouse);
            if (found is { } aim)
            {
                PlateBorder(aim.Min, aim.Max, 3, aim.Tint, over);
                Tag(over, new Vector2((aim.Min.X + aim.Max.X) / 2, aim.Min.Y - 8 * scale), aim.Words, scale);
            }
            else Tag(over, mouse - new Vector2(0, 14 * scale), "Clique sur l'élément à lier. Clic droit : annuler", scale);

            Rope(over, middle, mouse, Vector4.One, 1, scale);
            if (ImGui.IsItemClicked(ImGuiMouseButton.Right)) cordOut = false;
            else if (ImGui.IsItemClicked(ImGuiMouseButton.Left))
            {
                if (found == null) cordOut = false;
                else if (found.Value.Id is { } id)
                {
                    Attach(id, JobIcons);
                    cordTied = (id, ImGui.GetTime());
                    cordOut = false;
                    plugin.Save();
                }
            }
        }

        ImGui.End();
        ImGui.PopStyleVar();
    }

    // La corde sous la souris : elle rougit, et un clic droit retire son lien.
    private void CutCord(List<(string Id, Vector2 From, Vector2 To)> ropes, Vector2 at, Vector2 size, float scale)
    {
        var mouse = ImGui.GetMousePos();
        if (ImGui.IsAnyItemActive() || (mouse.X >= at.X && mouse.Y >= at.Y && mouse.X <= at.X + size.X && mouse.Y <= at.Y + size.Y)) return;
        var best = ropes.Select(r => (Rope: r, Far: AwayFrom(mouse, r.From, r.To, scale))).OrderBy(r => r.Far).FirstOrDefault();
        if (best.Rope.Id == null || best.Far > 9 * scale) return;

        // Une petite prise sous la souris : le clic ne passe ni au jeu, ni à l'élément derrière.
        var half = new Vector2(8 * scale);
        ImGuiHelpers.ForceNextWindowMainViewport();
        ImGui.SetNextWindowPos(mouse - half, ImGuiCond.Always);
        ImGui.SetNextWindowSize(half * 2, ImGuiCond.Always);
        ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, Vector2.Zero);
        ImGui.PushStyleVar(ImGuiStyleVar.WindowMinSize, Vector2.One);
        var cutting = false;
        var id = best.Rope.Id;
        if (ImGui.Begin("##joliecorde", CordFlags | ImGuiWindowFlags.NoFocusOnAppearing))
        {
            AboveFrames("drag"u8);
            BehindWindows();
            ImGui.InvisibleButton("##corde", half * 2);
            cutting = ImGui.IsItemClicked(ImGuiMouseButton.Right);
            if (ImGui.IsItemHovered())
            {
                var red = new Vector4(0.95f, 0.35f, 0.3f, 1);
                var over = WholeScreen();
                Rope(over, best.Rope.From, best.Rope.To, red, 1, scale);
                if (PieceOf(id) is { } piece)
                {
                    var (min, max) = Screen(piece);
                    PlateBorder(min, max, 3, red, over);
                }

                Tag(over, mouse - new Vector2(0, 14 * scale), $"Clic droit : retirer le lien ({Pieces().FirstOrDefault(p => p.Id == id).Name})", scale);
                ImGui.PopClipRect();
            }
        }

        ImGui.End();
        ImGui.PopStyleVar(2);
        if (!cutting) return;
        Attach(id, null);
        plugin.Save();
    }

    // Lié : l'élément s'allume, puis s'éteint doucement.
    private void TiedFlash(ImDrawListPtr over, Vector2 middle, float scale)
    {
        var since = (float)(ImGui.GetTime() - cordTied.At);
        if (since is < 0 or > 1.2f || PieceOf(cordTied.Id) is not { } tied) return;
        var (min, max) = Screen(tied);
        var fade = 1 - since / 1.2f;
        PlateBorder(min, max, 3, Ui.Green with { W = fade }, over);
        Rope(over, middle, Vector2.Clamp(middle, min, max), Ui.Green, fade, scale);
    }

    private static (Vector2 Min, Vector2 Max) Screen(Piece piece)
    {
        var min = ImGui.GetMainViewport().Pos + piece.Box.Pos;
        return (min, min + piece.Box.Size);
    }

    // L'élément sous la souris, le plus petit s'il y en a plusieurs, et ce qui arrivera si on lâche. Id nul : rien ne changera.
    private (string? Id, Vector2 Min, Vector2 Max, Vector4 Tint, string Words)? UnderCord(Vector2 mouse)
    {
        (string Id, string Name, Piece Piece, Vector2 Min, Vector2 Max)? best = null;
        var pieces = Pieces();
        foreach (var (id, name) in pieces)
        {
            if (id == JobIcons || PieceOf(id) is not { } piece) continue;
            var (min, max) = Screen(piece);
            if (mouse.X < min.X || mouse.X > max.X || mouse.Y < min.Y || mouse.Y > max.Y) continue;
            if (best is { } other && other.Piece.Box.Size.X * other.Piece.Box.Size.Y <= piece.Box.Size.X * piece.Box.Size.Y) continue;
            best = (id, name, piece, min, max);
        }

        if (best is not { } found) return null;
        var link = Config.Links?.GetValueOrDefault(found.Id);
        if (link?.To == JobIcons) return (null, found.Min, found.Max, Ui.Muted, $"{found.Name} : déjà lié");
        // Le point suit déjà ces icônes, ou l'élément ne se déplace pas avec le plugin.
        if (Follows(JobIcons, found.Id)) return (null, found.Min, found.Max, Ui.Muted, $"{found.Name} : déjà avec le point");
        if (link == null && found.Piece.Move == null) return (null, found.Min, found.Max, Ui.Muted, $"{found.Name} : ne peut pas être lié");
        var before = link == null ? string.Empty : $" (au lieu de {pieces.FirstOrDefault(p => p.Id == link.To).Name ?? "son ancien lien"})";
        return (found.Id, found.Min, found.Max, Ui.Green, $"Lier : {found.Name}{before}");
    }

    // Vrai si l'élément bouge avec le point, directement ou par ce qu'il suit.
    private bool Carried(string id)
    {
        for (var turns = 0; turns < 50; turns++)
        {
            // Icônes du job elles-mêmes attachées ailleurs : ce qui suit le point suit leur lien.
            id = Real(id);
            if (id == JobIcons) return MainGroup(MyJob) is not { DelvAnchor: not 0 };
            if (Config.Links?.GetValueOrDefault(id) is { } link)
            {
                if (PieceOf(id) is not { Move: not null } || PieceOf(link.To) == null) return false;
                id = link.To;
            }
            else if (id.StartsWith("g:")) return plugin.Groups.FirstOrDefault(g => IdOf(g) == id) is { DelvAnchor: 0 };
            else if (id.StartsWith("b:") && plugin.Bars.FirstOrDefault(b => IdOf(b) == id) is { } bar && (bar.FollowGroup ?? bar.FollowBar) is { } key) id = (bar.FollowGroup != null ? "g:" : "b:") + key;
            else return false;
        }

        return false;
    }

    // Une corde par lien visible, du point (ou de l'élément suivi) jusqu'au bord le plus proche.
    private List<(string Id, Vector2 From, Vector2 To)> Ropes(Vector2 middle, float scale)
    {
        var ropes = new List<(string, Vector2, Vector2)>();
        if (Config.Links == null) return ropes;
        foreach (var (id, link) in Config.Links)
        {
            if (!Carried(id) || PieceOf(id) is not { } piece) continue;
            var (min, max) = Screen(piece);
            var from = middle;
            if (link.To != JobIcons)
            {
                if (PieceOf(link.To) is not { } parent) continue;
                var (low, high) = Screen(parent);
                from = Vector2.Clamp((min + max) / 2, low, high);
            }

            var to = Vector2.Clamp(from, min, max);
            // Collés l'un à l'autre : la corde va jusqu'au milieu, pour rester visible.
            if (Vector2.Distance(from, to) < 30 * scale) to = (min + max) / 2;
            ropes.Add((id, from, to));
        }

        return ropes;
    }

    // Les cordes, et un cadre blanc autour de tout ce qui bouge avec le point, icônes du job comprises.
    private void ShowTied(ImDrawListPtr draw, List<(string Id, Vector2 From, Vector2 To)> ropes, bool hot, float scale)
    {
        foreach (var (_, from, to) in ropes) Rope(draw, from, to, Vector4.One, hot ? 1 : 0.8f, scale);
        var room = new Vector2(Snap(3 * scale));
        foreach (var (id, _) in Pieces())
        {
            if (id == JobIcons || !Carried(id) || PieceOf(id) is not { } piece) continue;
            var (min, max) = Screen(piece);
            PlateBorder(min - room - Vector2.One, max + room + Vector2.One, (hot ? 5 : 4) * scale, new Vector4(0, 0, 0, hot ? 0.7f : 0.45f), draw);
            PlateBorder(min - room, max + room, (hot ? 3 : 2) * scale, Vector4.One with { W = hot ? 1 : 0.7f }, draw);
        }
    }

    // Les deux points qui courbent la corde : plus elle est tendue, moins elle pend.
    private static (Vector2 One, Vector2 Two) Curve(Vector2 from, Vector2 to, float scale)
    {
        var length = Vector2.Distance(from, to);
        var sag = MathF.Min(70 * scale, length * 0.25f) * (1 - 0.6f * Math.Clamp(length / (900 * scale), 0, 1));
        var pull = new Vector2(MathF.Sin((float)ImGui.GetTime() * 2.4f) * 3 * scale, sag * 1.33f);
        return (from + (to - from) * 0.33f + pull, from + (to - from) * 0.67f + pull);
    }

    // Distance de la souris à la corde.
    private static float AwayFrom(Vector2 mouse, Vector2 from, Vector2 to, float scale)
    {
        if (Vector2.Distance(from, to) < 2) return float.MaxValue;
        var (one, two) = Curve(from, to, scale);
        var (least, last) = (float.MaxValue, from);
        for (var i = 1; i <= 32; i++)
        {
            var t = i / 32f;
            var u = 1 - t;
            var at = u * u * u * from + 3 * u * u * t * one + 3 * u * t * t * two + t * t * t * to;
            var way = at - last;
            var part = way.LengthSquared() < 0.01f ? 0 : Math.Clamp(Vector2.Dot(mouse - last, way) / way.LengthSquared(), 0, 1);
            least = MathF.Min(least, Vector2.Distance(mouse, last + way * part));
            last = at;
        }

        return least;
    }

    private static void Tag(ImDrawListPtr draw, Vector2 low, string words, float scale)
    {
        var size = ImGui.CalcTextSize(words);
        var pad = new Vector2(8, 4) * scale;
        var at = new Vector2(Snap(low.X - size.X / 2), Snap(low.Y - size.Y - pad.Y));
        draw.AddRectFilled(at - pad, at + size + pad, ImGui.GetColorU32(new Vector4(0.04f, 0.04f, 0.08f, 0.92f)), 4 * scale);
        draw.AddText(at, ImGui.GetColorU32(Ui.Cream), words);
    }

    // Une corde torsadée qui pend un peu, bordée de sombre pour se voir sur tous les décors.
    private static void Rope(ImDrawListPtr draw, Vector2 from, Vector2 to, Vector4 tint, float alpha, float scale)
    {
        var length = Vector2.Distance(from, to);
        if (length < 2) return;
        var (one, two) = Curve(from, to, scale);
        var dark = ImGui.GetColorU32(new Vector4(0.05f, 0.04f, 0.06f, 0.85f * alpha));
        var ink = ImGui.GetColorU32(tint with { W = alpha });
        var light = ImGui.GetColorU32(Vector4.Lerp(tint, new Vector4(0, 0, 0, 1), 0.4f) with { W = alpha });
        draw.AddBezierCubic(from, one, two, to, dark, 9 * scale);
        draw.AddBezierCubic(from, one, two, to, ink, 5.5f * scale);

        // Les torons, en travers.
        var turns = Math.Clamp((int)(length / (9 * scale)), 4, 260);
        for (var i = 1; i < turns; i++)
        {
            var t = (float)i / turns;
            var u = 1 - t;
            var at = u * u * u * from + 3 * u * u * t * one + 3 * u * t * t * two + t * t * t * to;
            var way = 3 * u * u * (one - from) + 6 * u * t * (two - one) + 3 * t * t * (to - two);
            if (way.LengthSquared() < 0.01f) continue;
            way = Vector2.Normalize(way);
            var across = new Vector2(-way.Y, way.X);
            draw.AddLine(at - (way * 1.8f + across * 1.7f) * scale, at + (way * 1.8f + across * 1.7f) * scale, light, 1.3f * scale);
        }

        draw.AddCircleFilled(from, 5 * scale, ink);
        draw.AddCircleFilled(to, 7 * scale, dark);
        draw.AddCircleFilled(to, 5 * scale, ink);
        draw.AddCircleFilled(to, 2 * scale, light);
    }
}
