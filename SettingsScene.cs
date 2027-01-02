using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Textures;
using Dalamud.Interface.Utility;

namespace JolieAuras;

public sealed partial class Overlay
{
    // Place d'un groupe et de ses icônes sur un job choisi, même si ce n'est pas celui qu'on joue.
    internal (Vector2 Pos, Vector2 Size, List<Vector2> Icons) SceneGroup(Group group, uint job)
    {
        var (pos, size) = FullBox(group, new HashSet<Guid>(), job);
        return (pos, size, Enumerable.Range(0, group.Entries.Count).Select(i => pos + ItemOffset(group, group.Entries.Count, i)).ToList());
    }

    internal (Vector2 Pos, Vector2 Size) SceneBar(TrackerBar bar, uint job) =>
        bars.BoxOf(bar, key => plugin.Groups.FirstOrDefault(g => g.Key == key) is { } g && ForJob(g, job) ? FullBox(g, new HashSet<Guid>(), job) : null).Box;
}

// Page « Icônes et jauges » : le job, son affichage en petit, puis les réglages de ce qu'on y a cliqué.
public sealed partial class SettingsWindow
{
    private const string ScenePage = "Icônes et jauges", BarPage = "Jauges de job";

    private sealed record ScenePiece(Vector2 Pos, Vector2 Size, Group? Group, TrackerBar? Bar, List<Vector2> Icons);

    // Icône tenue à la souris dans l'aperçu, et son groupe. Elle ne bouge qu'une fois vraiment glissée.
    private (Group Group, Entry Entry)? held;
    private bool gliding;

    private bool OnScenePage => Pages[page].Name is ScenePage or BarPage;
    private bool OnBarPage => Pages[page].Name == BarPage;
    private void OpenPart(string name) { page = Array.FindIndex(Pages, p => p.Name == name); innerPages[ScenePage] = page; scrollTop = true; }

    // Le sélecteur suit ton job : à l'ouverture, puis à chaque changement de job en jeu.
    private uint SceneJob()
    {
        var current = Plugin.Objects.LocalPlayer?.ClassJob.RowId ?? 0;
        if (editJob < 0 || current != lastJob)
        {
            lastJob = current;
            editJob = (int)current;
        }

        return (uint)editJob;
    }

    // Ceux du job, puis ceux valables pour tous les jobs.
    private List<Group> SceneGroups(uint job) => plugin.Groups.Where(g => g.JobId == job || (job != 0 && g.JobId == 0)).ToList();
    private List<TrackerBar> SceneBars(uint job) => plugin.Bars.Where(b => b.JobId == job || (job != 0 && b.JobId == 0)).ToList();

    private Group? ChosenGroup(uint job)
    {
        var groups = SceneGroups(job);
        if (focused != null && groups.Any(g => g.Key == focused)) selectedGroup = focused;
        var group = groups.FirstOrDefault(g => g.Key == selectedGroup) ?? groups.FirstOrDefault();
        if (group != null && group.Key != selectedGroup) (selectedGroup, selectedEntry) = (group.Key, null);
        return group;
    }

    // Dans la recherche : un réglage de l'icône, pas du groupe.
    private const int IconPlace = 3;

    // L'icône choisie ; aucune quand c'est le groupe entier.
    private Entry? ChosenEntry(Group? group) => group?.Entries.FirstOrDefault(e => e.Key == selectedEntry);

    private TrackerBar? ChosenBar(uint job)
    {
        var bars = SceneBars(job);
        var bar = bars.FirstOrDefault(b => b.Key == selectedBar) ?? bars.FirstOrDefault();
        if (bar != null) selectedBar = bar.Key;
        return bar;
    }

    private void DrawScenePage()
    {
        var job = SceneJob();
        // Rien de ce genre sur ce job : l'autre, s'il y en a.
        if (OnBarPage && SceneBars(job).Count == 0) OpenPart(ScenePage);
        else if (!OnBarPage && SceneGroups(job).Count == 0 && SceneBars(job).Count > 0 && TabOf(Pages[page]) != 2) OpenPart(BarPage);
        innerPages[ScenePage] = page;
        DrawSceneRow(job);
        DrawScene(job);

        var info = Pages[page];
        var group = OnBarPage ? null : ChosenGroup(job);
        var bar = OnBarPage ? ChosenBar(job) : null;
        var on = group?.Enabled ?? bar?.Enabled ?? false;
        var name = group != null ? group.JobId == 0 && job != 0 ? $"{group.Name} (tous les jobs)" : group.Name : bar != null ? BarName(bar, false) : plugin.Data.JobName(job);
        var entry = ChosenEntry(group);
        // Onglets du groupe, ou ceux de l'icône choisie.
        var tabs = OnBarPage ? new[] { 0, 1 } : entry != null ? new[] { 0, 1 } : new[] { 0, 2 };
        var tab = TabOf(info);
        if (!tabs.Contains(tab)) pageTabs[info.Name] = tab = 0;
        if (entry != null) name = plugin.Data.EntryName(entry);
        var note = entry != null ? "dans " + group!.Name : group != null ? "groupe" : bar != null ? "jauge" : string.Empty;
        var none = Array.Empty<string>();
        var no = 0;
        if (Ui.Head(name, Fonts.Push(titleFont, TitleSize * ImGuiHelpers.GlobalScale), ref on, entry == null && (group != null || bar != null), none, ref no, () =>
            {
                if (entry != null || (group == null && bar == null)) return;
                if (DeleteButton()) later = () => { if (group != null) DeleteGroup(group); else plugin.Bars.Remove(bar!); };
                if (!Ui.PlaceButton("Dupliquer")) return;
                if (group != null) later = () => CopyGroup(group);
                else CopyBar(bar!);
            }, note))
        {
            if (group != null) group.Enabled = on;
            else bar!.Enabled = on;
            touched = true;
        }

        Ui.Row("##onglets");
        Ui.FromLeft = true;
        var shown = Array.IndexOf(tabs, tab);
        if (Ui.PageTabs(tabs.Select(t => entry != null && t == 0 ? "Icône" : info.Tabs[t]).ToArray(), ref shown)) { pageTabs[info.Name] = tab = tabs[shown]; scrollTop = true; }
        Ui.EndRow();
        Ui.Gap();
        Ui.Page = info.Name;
        Ui.PageTab = tab;
        ImGui.PushID(info.Name + tab);
        info.Draw(tab);
        ImGui.PopID();
    }

    private void DrawSceneRow(uint job)
    {
        Ui.Row("##job");
        Ui.FromLeft = true;
        Ui.List(plugin.Data.JobName(job), () => JobList(job, true, 0, id => editJob = (int)id), ImGui.GetFontSize() * 11, "job");
        Ui.Word("Clique sur ce que tu veux régler");
        Ui.FromLeft = false;
        if (Ui.PlaceButton("+ Jauge")) ImGui.OpenPopup("ajouter");
        if (ImGui.BeginPopup("ajouter"))
        {
            Ui.Torn();
            BarChoices(null, job, def =>
            {
                var created = NewBar(job, def);
                later = () => { plugin.Bars.Add(created); selectedBar = created.Key; OpenPart(BarPage); };
            });
            ImGui.EndPopup();
        }

        if (Ui.PlaceButton("+ Icônes"))
        {
            var created = Group.Create(NewGroupName(job), job, plugin.Groups);
            later = () => { plugin.Groups.Add(created); (selectedGroup, selectedEntry) = (created.Key, null); OpenPart(ScenePage); };
        }

        Ui.EndRow();
        Ui.Gap();
    }

    // Nouvelle jauge : fine, fond sombre, texte au milieu, au-dessus des icônes du job. Les jauges déjà créées ne changent pas.
    private TrackerBar NewBar(uint job, GaugeDef? def)
    {
        var bar = new TrackerBar
        {
            JobId = job, Height = 10, Texture = "Lisse", BackColor = new Vector4(0.0756f, 0.0756f, 0.0756f, 0.9f),
            TextSize = 20, TextFont = Fonts.Expressway, TimeAlign = 0, CostPreview = def == null,
        };
        Gauges.Choose(bar, def);
        // Des cases se comptent d'un coup d'œil : pas de texte, et celle qui se remplit est plus pâle.
        if (bar.Segmented) (bar.ShowTime, bar.Smooth, bar.PartialDim) = (false, true, true);
        // Sans icônes où l'accrocher : au milieu de l'écran.
        if (plugin.Display.FirstGroup(job) is not { } group)
        {
            var size = BarsOverlay.SizeOf(bar).Size;
            bar.Position = (ImGui.GetMainViewport().Size - size) / 2;
            return bar;
        }

        (bar.FollowGroup, bar.FollowAbove) = (group.Key, true);
        bar.FollowGap = FreeGap(bar);
        // À partir de la troisième : deux fois plus fine.
        if (bar.FollowGap >= 25) bar.Height = 5;
        return bar;
    }

    // Écart de 3, puis 14, 25... : la première place que n'occupe aucune autre jauge du même groupe.
    private int FreeGap(TrackerBar bar)
    {
        var others = plugin.Bars.Where(b => b.FollowGroup == bar.FollowGroup && b.FollowAbove && (b.JobId == bar.JobId || b.JobId == 0 || bar.JobId == 0)).ToList();
        var gap = 3;
        while (others.Any(b => gap < b.FollowGap + BarsOverlay.SizeOf(b).Height / ImGuiHelpers.GlobalScale && b.FollowGap < gap + BarsOverlay.SizeOf(bar).Height / ImGuiHelpers.GlobalScale)) gap += 11;
        return gap;
    }

    private bool Chosen(ScenePiece piece) => piece.Bar != null ? OnBarPage && piece.Bar.Key == selectedBar : !OnBarPage && piece.Group!.Key == selectedGroup;

    private void Choose(Group? group, TrackerBar? bar)
    {
        if (bar != null) { selectedBar = bar.Key; OpenPart(BarPage); return; }
        (selectedGroup, selectedEntry) = (group!.Key, null);
        OpenPart(ScenePage);
    }

    // L'affichage du job en petit, chaque élément à sa vraie place par rapport aux autres.
    private void DrawScene(uint job)
    {
        ChosenGroup(job);
        ChosenBar(job);
        var scale = ImGuiHelpers.GlobalScale;
        var em = ImGui.GetFontSize();
        var pieces = new List<ScenePiece>();
        foreach (var group in SceneGroups(job))
        {
            var (pos, size, icons) = plugin.Display.SceneGroup(group, job);
            pieces.Add(new ScenePiece(pos, size, group, null, icons));
        }

        foreach (var bar in SceneBars(job))
        {
            var (pos, size) = plugin.Display.SceneBar(bar, job);
            pieces.Add(new ScenePiece(pos, size, null, bar, new List<Vector2>()));
        }

        var top = ImGui.GetCursorScreenPos();
        var pad = MathF.Round(16 * scale);
        var wide = MathF.Max(em * 4, Ui.Right - top.X);
        var tags = PlaceTags(pieces, top + new Vector2(MathF.Round(12 * scale)), top.X + wide - MathF.Round(12 * scale));
        // Ce qui est désactivé garde son étiquette, grisée. Dans l'aperçu, il ne reste, pâle, que s'il est choisi : rien ne bouge quand on l'éteint.
        pieces.RemoveAll(p => Off(p) && !Chosen(p));
        // La scène commence sous les étiquettes : elles ne passent jamais devant les icônes.
        var start = tags.Count == 0 ? top : top with { Y = tags[^1].Max.Y - MathF.Round(4 * scale) };
        var (low, high) = (Vector2.Zero, Vector2.One);
        if (pieces.Count > 0) (low, high) = (pieces.Select(p => p.Pos).Aggregate(Vector2.Min), pieces.Select(p => p.Pos + p.Size).Aggregate(Vector2.Max));
        var whole = Vector2.Max(high - low, Vector2.One);
        var fit = MathF.Min(1, MathF.Min((wide - pad * 2) / whole.X, em * 9 / whole.Y));
        var box = new Vector2(wide, MathF.Round(MathF.Max(em * 3, whole.Y * fit) + pad * 2));
        var draw = ImGui.GetWindowDrawList();
        Ui.Stage(draw, top, start + box);
        ImGui.SetCursorScreenPos(start);
        var pressed = ImGui.InvisibleButton("##scene", box);
        var over = ImGui.IsItemHovered();
        var origin = start + (box - whole * fit) / 2;
        Vector2 At(Vector2 spot) => origin + (spot - low) * fit;

        if (pieces.Count == 0)
        {
            const string empty = "Rien d'affiché sur ce job : ajoute des icônes ou une jauge.";
            draw.AddText(start + (box - ImGui.CalcTextSize(empty)) / 2, ImGui.GetColorU32(Ui.Cream), empty);
        }

        draw.PushClipRect(start, start + box, true);
        foreach (var piece in pieces)
            if (piece.Bar != null) SceneBar(draw, piece.Bar, At(piece.Pos), piece.Size * fit);
            else SceneGroup(draw, piece.Group!, piece, At, fit);
        foreach (var piece in pieces.Where(Off)) draw.AddRectFilled(At(piece.Pos) - Vector2.One, At(piece.Pos + piece.Size) + Vector2.One, ImGui.GetColorU32(Ui.Night(0.06f, 0.7f)));

        // Sous la souris : le plus petit d'abord. Un nouveau clic au même endroit passe à celui d'en dessous.
        var mouse = ImGui.GetMousePos();
        var reach = new Vector2(3 * scale);
        // Un groupe se choisit par ses icônes, par son contour ou par son espace vide, jamais entre deux icônes.
        bool Hits(ScenePiece piece)
        {
            var edge = piece.Bar != null ? reach : reach * 2;
            var (min, max) = (At(piece.Pos), At(piece.Pos + piece.Size));
            if (mouse.X < min.X - edge.X || mouse.Y < min.Y - edge.Y || mouse.X >= max.X + edge.X || mouse.Y >= max.Y + edge.Y) return false;
            if (piece.Bar != null || piece.Icons.Count == 0 || Under(piece) >= 0) return true;
            if (mouse.X < min.X || mouse.Y < min.Y || mouse.X >= max.X || mouse.Y >= max.Y) return true;
            var side = piece.Group!.IconSize * scale * fit;
            var gap = piece.Group.Spacing * scale * fit + 1;
            return piece.Icons.Count(i => mouse.X >= At(i).X - gap && mouse.Y >= At(i).Y - gap && mouse.X < At(i).X + side + gap && mouse.Y < At(i).Y + side + gap) < 2;
        }

        var hits = over ? pieces.Where(Hits).OrderBy(p => p.Size.X * p.Size.Y).ToList() : new List<ScenePiece>();
        // Une jauge collée au groupe passe avant le contour de celui-ci.
        if (hits.Any(p => p.Bar != null)) hits.RemoveAll(p => p.Group != null && p.Icons.Count > 0 && Under(p) < 0);
        var hit = hits.Count == 0 ? null : hits[(hits.FindIndex(Chosen) + 1) % hits.Count];
        // L'icône sous la souris, dans le groupe visé.
        int Under(ScenePiece piece)
        {
            var side = piece.Group == null ? 0 : piece.Group.IconSize * scale * fit;
            return piece.Icons.FindIndex(i => mouse.X >= At(i).X && mouse.Y >= At(i).Y && mouse.X < At(i).X + side && mouse.Y < At(i).Y + side);
        }

        void FrameIcon(ScenePiece piece, int index, bool chosen)
        {
            var side = new Vector2(piece.Group!.IconSize * scale * fit);
            var spot = At(piece.Icons[index]);
            draw.AddRect(spot - Vector2.One, spot + side + Vector2.One, ImGui.GetColorU32(chosen ? Ui.Gold : Ui.Cream with { W = 0.7f }), 4 * scale, ImDrawFlags.None, (chosen ? 2.5f : 1) * scale);
        }

        var index = hit == null ? -1 : Under(hit);
        // Glisser une icône : elle se range là où on la lâche, dans son groupe ou dans un autre.
        if (ImGui.IsItemActivated()) (held, gliding) = (index >= 0 && !plugin.IsPotion(hit!.Group!) ? (hit.Group!, hit.Group!.Entries[index]) : null, false);
        if (held != null && ImGui.IsItemActive() && ImGui.IsMouseDragging(ImGuiMouseButton.Left)) gliding = true;
        var glided = gliding;
        if (glided) (hit, index) = (null, -1);
        foreach (var piece in pieces)
        {
            var chosen = Chosen(piece);
            // Une icône choisie est encadrée seule, sans son groupe.
            var picked = chosen && piece.Group != null ? piece.Group.Entries.FindIndex(e => e.Key == selectedEntry) : -1;
            if (picked >= 0 && picked < piece.Icons.Count) FrameIcon(piece, picked, true);
            if (piece == hit && index >= 0 && index != picked) FrameIcon(piece, index, false);
            if (picked >= 0) chosen = false;
            if (!chosen && (piece != hit || index >= 0)) continue;
            draw.AddRect(At(piece.Pos) - reach, At(piece.Pos + piece.Size) + reach, ImGui.GetColorU32(chosen ? Ui.Gold : Ui.Cream with { W = 0.7f }), 3 * scale, ImDrawFlags.None, (chosen ? 2 : 1) * scale);
        }

        draw.PopClipRect();
        if (glided) Glide(draw, pieces, At, fit);
        if (!ImGui.IsMouseDown(ImGuiMouseButton.Left)) (held, gliding) = (null, false);
        if (hit != null)
        {
            ImGui.SetMouseCursor(ImGuiMouseCursor.Hand);
            ImGui.SetTooltip(hit.Bar != null ? "Jauge : " + BarName(hit.Bar) : index >= 0 ? plugin.Data.EntryName(hit.Group!.Entries[index]) + (plugin.IsPotion(hit.Group) ? string.Empty : "\nClic : régler. Glisser : déplacer.") : "Icônes : " + hit.Group!.Name);
            if (pressed)
            {
                Choose(hit.Group, hit.Bar);
                // Un clic sur une icône ne montre que ses réglages ; autour, ceux du groupe.
                if (index >= 0) selectedEntry = hit.Group!.Entries[index].Key;
            }
        }

        var below = ImGui.GetCursorScreenPos();
        DrawTags(draw, tags);
        ImGui.SetCursorScreenPos(below);
        Ui.Gap();
    }

    // Un trait montre où l'icône tenue va se ranger ; lâchée hors de tout groupe, elle reste où elle était.
    private void Glide(ImDrawListPtr draw, List<ScenePiece> pieces, Func<Vector2, Vector2> at, float fit)
    {
        var (from, entry) = held!.Value;
        var scale = ImGuiHelpers.GlobalScale;
        var mouse = ImGui.GetMousePos();
        var best = float.MaxValue;
        Group? target = null;
        var (index, a, b) = (0, Vector2.Zero, Vector2.Zero);
        foreach (var piece in pieces)
        {
            if (piece.Group is not { } group || plugin.IsPotion(group)) continue;
            var side = group.IconSize * scale * fit;
            var gap = MathF.Max(2 * scale, group.Spacing * scale * fit);
            var near = new Vector2(side / 2 + gap);
            var (min, max) = (at(piece.Pos), at(piece.Pos + piece.Size));
            if (mouse.X < min.X - near.X || mouse.Y < min.Y - near.Y || mouse.X > max.X + near.X || mouse.Y > max.Y + near.Y) continue;
            // Groupe vide : toute sa case. Sinon, l'icône la plus proche, tous groupes confondus.
            for (var i = 0; i < Math.Max(1, piece.Icons.Count); i++)
            {
                var spot = piece.Icons.Count == 0 ? min : at(piece.Icons[i]);
                var away = Vector2.Distance(mouse, spot + new Vector2(side / 2));
                if (away >= best) continue;
                (best, target) = (away, group);
                var after = piece.Icons.Count > 0 && (group.Vertical ? mouse.Y - spot.Y : mouse.X - spot.X) > side / 2;
                index = after ? i + 1 : i;
                var edge = after ? side + gap / 2 : -gap / 2;
                (a, b) = group.Vertical ? (spot + new Vector2(0, edge), spot + new Vector2(side, edge)) : (spot + new Vector2(edge, 0), spot + new Vector2(edge, side));
            }
        }

        if (pieces.Find(p => p.Group == from) is { } home && from.Entries.IndexOf(entry) is var here and >= 0 && here < home.Icons.Count)
        {
            var spot = at(home.Icons[here]);
            draw.AddRectFilled(spot, spot + new Vector2(from.IconSize * scale * fit), ImGui.GetColorU32(new Vector4(0, 0, 0, 0.6f)));
        }

        var front = ImGui.GetForegroundDrawList();
        if (target != null)
        {
            front.AddLine(a, b, ImGui.GetColorU32(new Vector4(0, 0, 0, 1)), 5 * scale);
            front.AddLine(a, b, ImGui.GetColorU32(Ui.Gold), 3 * scale);
        }

        var icon = entry.CustomIcon != 0 ? entry.CustomIcon : plugin.Data.IconOf(entry, from.JobId);
        var half = new Vector2(from.IconSize * scale * fit / 2);
        var picture = Plugin.Textures.GetFromGameIcon(new GameIconLookup(icon)).GetWrapOrEmpty();
        var (low, high) = Ui.Cut(picture);
        front.AddImage(picture.Handle, mouse - half, mouse + half, low, high, ImGui.GetColorU32(new Vector4(1, 1, 1, 0.8f)));
        if (ImGui.IsMouseDown(ImGuiMouseButton.Left) || target == null) return;

        var (goal, place) = (target, index);
        later = () =>
        {
            var old = from.Entries.IndexOf(entry);
            if (old < 0) return;
            from.Entries.RemoveAt(old);
            if (goal == from && old < place) place--;
            goal.Entries.Insert(Math.Clamp(place, 0, goal.Entries.Count), entry);
            if (selectedEntry == entry.Key) selectedGroup = goal.Key; // ses réglages restent ouverts
        };
    }

    private static bool Off(ScenePiece piece) => !(piece.Bar?.Enabled ?? piece.Group!.Enabled);

    // --- Étiquettes en haut de l'aperçu : les groupes, puis les jauges ; en gris, ce qui est désactivé. Un clic choisit le groupe entier ou la jauge.
    private sealed record Tag(ScenePiece Piece, string Name, Vector2 Min, Vector2 Max);

    private static float TagSign => MathF.Round(ImGui.GetFontSize() * 0.8f);

    private List<Tag> PlaceTags(List<ScenePiece> pieces, Vector2 from, float right)
    {
        var scale = ImGuiHelpers.GlobalScale;
        var (pad, gap, high) = (MathF.Round(10 * scale), MathF.Round(7 * scale), ImGui.GetFrameHeight());
        var at = from;
        var tags = new List<Tag>();
        foreach (var piece in pieces)
        {
            var name = piece.Bar != null ? BarName(piece.Bar, false) : piece.Group!.Name;
            var width = pad * 2 + TagSign + gap + ImGui.CalcTextSize(name).X;
            if (at.X > from.X && at.X + width > right) at = new Vector2(from.X, at.Y + high + gap);
            tags.Add(new Tag(piece, name, at, at + new Vector2(width, high)));
            at.X += width + gap;
        }

        return tags;
    }

    private void DrawTags(ImDrawListPtr draw, List<Tag> tags)
    {
        var scale = ImGuiHelpers.GlobalScale;
        var side = TagSign;
        for (var i = 0; i < tags.Count; i++)
        {
            var (piece, name, min, max) = tags[i];
            ImGui.SetCursorScreenPos(min);
            var pressed = ImGui.InvisibleButton("##etiquette" + i, max - min);
            var over = ImGui.IsItemHovered();
            var mine = Chosen(piece);
            // Icône choisie : l'étiquette de son groupe garde seulement un contour de couleur.
            var on = mine && (piece.Bar != null || ChosenEntry(piece.Group) == null);
            draw.AddRectFilled(min, max, ImGui.GetColorU32(on ? Ui.Gold : Ui.Night(over ? 0.24f : 0.155f)), 5 * scale);
            if (!on) draw.AddRect(min, max, ImGui.GetColorU32(mine ? Ui.Gold with { W = 0.7f } : Ui.Night(0.3f)), 5 * scale);
            var ink = ImGui.GetColorU32(on ? Ui.Night(0.1f) : Off(piece) ? Ui.Dim : Ui.Cream);
            var sign = new Vector2(min.X + MathF.Round(10 * scale), MathF.Round(min.Y + (max.Y - min.Y - side) / 2));
            if (piece.Bar != null)
            {
                // Une petite jauge, à sa couleur.
                var (low, tall) = (sign + new Vector2(0, MathF.Round(side * 0.3f)), MathF.Round(side * 0.4f));
                draw.AddRectFilled(low, low + new Vector2(side, tall), ImGui.GetColorU32(new Vector4(0, 0, 0, 0.75f)));
                draw.AddRectFilled(low, low + new Vector2(MathF.Round(side * 0.67f), tall), ImGui.GetColorU32(Off(piece) ? Ui.Dim : piece.Bar.Color with { W = 1 }));
            }
            else
            {
                var cell = MathF.Floor(side * 0.43f);
                foreach (var spot in new[] { Vector2.Zero, new Vector2(side - cell, 0), new Vector2(0, side - cell), new Vector2(side - cell) })
                    draw.AddRectFilled(sign + spot, sign + spot + new Vector2(cell), ink, scale);
            }

            draw.AddText(new Vector2(sign.X + side + MathF.Round(7 * scale), min.Y + (max.Y - min.Y - ImGui.GetFontSize()) / 2), ink, name);
            if (over) ImGui.SetMouseCursor(ImGuiMouseCursor.Hand);
            if (over && Off(piece)) ImGui.SetTooltip("Désactivé");
            if (pressed) Choose(piece.Group, piece.Bar);
        }
    }

    private void SceneGroup(ImDrawListPtr draw, Group group, ScenePiece piece, Func<Vector2, Vector2> at, float fit)
    {
        var side = new Vector2(MathF.Max(2, group.IconSize * ImGuiHelpers.GlobalScale * fit));
        if (piece.Icons.Count == 0) draw.AddRectFilled(at(piece.Pos), at(piece.Pos + piece.Size), ImGui.GetColorU32(new Vector4(0.13f, 0.13f, 0.13f, 0.8f)));
        for (var i = 0; i < piece.Icons.Count; i++)
        {
            var entry = group.Entries[i];
            var icon = entry.CustomIcon != 0 ? entry.CustomIcon : plugin.Data.IconOf(entry, group.JobId);
            var spot = at(piece.Icons[i]);
            var picture = Plugin.Textures.GetFromGameIcon(new GameIconLookup(icon)).GetWrapOrEmpty();
            var (low, high) = Ui.Cut(picture);
            draw.AddImage(picture.Handle, spot, spot + side, low, high);
        }
    }

    // Jauge remplie aux deux tiers, avec ses couleurs, ses cases ou ses formes.
    private static void SceneBar(ImDrawListPtr draw, TrackerBar bar, Vector2 at, Vector2 size)
    {
        const float part = 0.67f;
        if (bar.AsShapes)
        {
            var count = BarsOverlay.CountOf(bar);
            var gauge = Gauges.Find(bar.GaugeId);
            var left = bar.ShowIcon ? size.Y : 0;
            var step = count > 1 ? (size.X - left - size.Y) / (count - 1) : 0;
            for (var i = 0; i < count; i++)
            {
                var tint = i < MathF.Max(1, MathF.Round(count * part)) ? bar.Color : bar.BackColor;
                Shapes.Fill(draw, Shapes.Of(bar, gauge, i), at + new Vector2(left + i * step, 0), MathF.Max(2, size.Y), _ => tint);
            }

            return;
        }

        var high = MathF.Max(2, size.Y);
        draw.AddRectFilled(at, at + new Vector2(size.X, high), ImGui.GetColorU32(bar.BackColor));
        var cells = bar.Source == BarSource.Gauge && Gauges.Find(bar.GaugeId) is { Unit: GaugeUnit.Count } ? BarsOverlay.CountOf(bar) : bar.Segmented ? Math.Clamp(bar.SegmentCount, 1, 30) : bar.Split ? Math.Clamp(bar.SplitCount, 1, 30) : 1;
        var full = cells > 1 ? MathF.Max(1, MathF.Round(cells * part)) / cells : part;
        draw.AddRectFilled(at, at + new Vector2(size.X * full, high), ImGui.GetColorU32(bar.Color));
        for (var i = 1; i < cells; i++) Overlay.UprightLine(draw, at.X + size.X * i / cells, at.Y, at.Y + high, 1, ImGui.GetColorU32(new Vector4(0, 0, 0, 1)));
        draw.AddRect(at, at + new Vector2(size.X, high), ImGui.GetColorU32(new Vector4(0, 0, 0, 1)));
    }
}
