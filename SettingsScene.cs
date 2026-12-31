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
        var tab = TabOf(info);
        var before = tab;
        var group = OnBarPage ? null : ChosenGroup(job);
        var bar = OnBarPage ? ChosenBar(job) : null;
        var on = group?.Enabled ?? bar?.Enabled ?? false;
        var name = group != null ? group.JobId == 0 && job != 0 ? $"{group.Name} (tous les jobs)" : group.Name : bar != null ? BarName(bar, false) : plugin.Data.JobName(job);
        var none = Array.Empty<string>();
        var no = 0;
        if (Ui.Head(name, Fonts.Push(titleFont, TitleSize * ImGuiHelpers.GlobalScale), ref on, group != null || bar != null, none, ref no, () =>
            {
                if (group == null && bar == null) return;
                if (DeleteButton()) later = () => { if (group != null) DeleteGroup(group); else plugin.Bars.Remove(bar!); };
                if (!Ui.PlaceButton("Dupliquer")) return;
                if (group != null) later = () => CopyGroup(group);
                else CopyBar(bar!);
            }))
        {
            if (group != null) group.Enabled = on;
            else bar!.Enabled = on;
            touched = true;
        }

        Ui.Row("##onglets");
        Ui.FromLeft = true;
        Ui.PageTabs(info.Tabs, ref tab);
        Ui.EndRow();
        Ui.Gap();
        if (tab != before) { pageTabs[info.Name] = tab; scrollTop = true; }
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
        if (group!.Key != selectedGroup) selectedEntry = null;
        selectedGroup = group.Key;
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
        foreach (var group in SceneGroups(job).Where(g => g.Enabled))
        {
            var (pos, size, icons) = plugin.Display.SceneGroup(group, job);
            pieces.Add(new ScenePiece(pos, size, group, null, icons));
        }

        foreach (var bar in SceneBars(job).Where(b => b.Enabled))
        {
            var (pos, size) = plugin.Display.SceneBar(bar, job);
            pieces.Add(new ScenePiece(pos, size, null, bar, new List<Vector2>()));
        }

        var start = ImGui.GetCursorScreenPos();
        var pad = MathF.Round(16 * scale);
        var wide = MathF.Max(em * 4, Ui.Right - start.X);
        var (low, high) = (Vector2.Zero, Vector2.One);
        if (pieces.Count > 0) (low, high) = (pieces.Select(p => p.Pos).Aggregate(Vector2.Min), pieces.Select(p => p.Pos + p.Size).Aggregate(Vector2.Max));
        var whole = Vector2.Max(high - low, Vector2.One);
        var fit = MathF.Min(1, MathF.Min((wide - pad * 2) / whole.X, em * 9 / whole.Y));
        var box = new Vector2(wide, MathF.Round(MathF.Max(em * 3, whole.Y * fit) + pad * 2));
        var draw = ImGui.GetWindowDrawList();
        Ui.Stage(draw, start, start + box);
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

        // Sous la souris : le plus petit d'abord. Un nouveau clic au même endroit passe à celui d'en dessous.
        var mouse = ImGui.GetMousePos();
        var reach = new Vector2(3 * scale);
        var hits = over ? pieces.Where(p => mouse.X >= At(p.Pos).X - reach.X && mouse.Y >= At(p.Pos).Y - reach.Y && mouse.X < At(p.Pos + p.Size).X + reach.X && mouse.Y < At(p.Pos + p.Size).Y + reach.Y)
            .OrderBy(p => p.Size.X * p.Size.Y).ToList() : new List<ScenePiece>();
        var hit = hits.Count == 0 ? null : hits[(hits.FindIndex(Chosen) + 1) % hits.Count];
        foreach (var piece in pieces)
        {
            var chosen = Chosen(piece);
            if (!chosen && piece != hit) continue;
            draw.AddRect(At(piece.Pos) - reach, At(piece.Pos + piece.Size) + reach, ImGui.GetColorU32(chosen ? Ui.Gold : Ui.Cream with { W = 0.7f }), 3 * scale, ImDrawFlags.None, (chosen ? 2 : 1) * scale);
        }

        draw.PopClipRect();
        if (hit != null)
        {
            ImGui.SetMouseCursor(ImGuiMouseCursor.Hand);
            ImGui.SetTooltip(hit.Bar != null ? "Jauge : " + BarName(hit.Bar) : "Icônes : " + hit.Group!.Name);
            if (pressed)
            {
                Choose(hit.Group, hit.Bar);
                // Un clic sur une icône la choisit aussi.
                var side = hit.Group == null ? 0 : hit.Group.IconSize * scale * fit;
                var index = hit.Icons.FindIndex(i => mouse.X >= At(i).X && mouse.Y >= At(i).Y && mouse.X < At(i).X + side && mouse.Y < At(i).Y + side);
                if (index >= 0) selectedEntry = hit.Group!.Entries[index].Key;
            }
        }

        DrawDisabled(job);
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
            draw.AddImage(Plugin.Textures.GetFromGameIcon(new GameIconLookup(icon)).GetWrapOrEmpty().Handle, spot, spot + side);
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

    // Ce qui est désactivé n'est pas dans l'aperçu : un bouton grisé permet de l'ouvrir.
    private void DrawDisabled(uint job)
    {
        var off = SceneGroups(job).Where(g => !g.Enabled).Select(g => (Name: "Icônes : " + g.Name, Group: (Group?)g, Bar: (TrackerBar?)null, On: !OnBarPage && g.Key == selectedGroup))
            .Concat(SceneBars(job).Where(b => !b.Enabled).Select(b => (Name: "Jauge : " + BarName(b, false), Group: (Group?)null, Bar: (TrackerBar?)b, On: OnBarPage && b.Key == selectedBar))).ToList();
        if (off.Count > 0)
        {
            Ui.Gap();
            var row = new ChipRow();
            for (var i = 0; i < off.Count; i++)
                if (row.Add("##eteint" + i, off[i].Name, off[i].On, true)) Choose(off[i].Group, off[i].Bar);
            row.End();
        }
        else Ui.Gap();
    }

    // Rangée de boutons arrondis, qui passe à la ligne quand elle est pleine.
    private sealed class ChipRow
    {
        private readonly Vector2 start = ImGui.GetCursorScreenPos();
        private Vector2 at = ImGui.GetCursorScreenPos();

        public bool Add(string id, string label, bool on, bool off)
        {
            var scale = ImGuiHelpers.GlobalScale;
            var (high, pad, gap) = (ImGui.GetFrameHeight(), MathF.Round(11 * scale), MathF.Round(7 * scale));
            var text = ImGui.CalcTextSize(label);
            var size = new Vector2(text.X + pad * 2, high);
            if (at.X > start.X && at.X + size.X > Ui.Right) at = new Vector2(start.X, at.Y + high + gap);
            ImGui.SetCursorScreenPos(at);
            var pressed = ImGui.InvisibleButton(id, size);
            var draw = ImGui.GetWindowDrawList();
            draw.AddRectFilled(at, at + size, ImGui.GetColorU32(on ? Ui.Gold : Ui.Night(ImGui.IsItemHovered() ? 0.21f : 0.155f)), 7 * scale);
            draw.AddText(at + (size - text) / 2, ImGui.GetColorU32(on ? Ui.Night(0.1f) : off ? Ui.Dim : Ui.Cream), label);
            at.X += size.X + gap;
            return pressed;
        }

        public void End()
        {
            ImGui.SetCursorScreenPos(new Vector2(start.X, at.Y));
            ImGui.Dummy(new Vector2(1, ImGui.GetFrameHeight() + MathF.Round(8 * ImGuiHelpers.GlobalScale)));
        }
    }
}
