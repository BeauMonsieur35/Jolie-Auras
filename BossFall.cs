using System.Globalization;
using System.Numerics;
using System.Reflection;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Textures.TextureWraps;
using Dalamud.Interface.Utility;

namespace JolieAuras;

// Même ordre que les colonnes de TexturesCartes/mecaniques.png.
public enum Mechanic { Other, All, Tank, Zone, Stack, Spread, Push, Look, Puddle, Tether, Prison, Death, Tower, Pull, Interrupt, Far, Hide, Chase, Adds, March, Stop }

// Dessin des icônes : même ordre que les lignes de TexturesCartes/mecaniques.png.
public enum MechanicStyle { Colors, Gold, Filled, Retro }

// Type de mécanique d'un sort. Dans l'ordre : ce que disent cactbot et BossMod, ce que montrent tes combats,
// puis la liste devinée (lignes « ? » : sorts jumeaux et forme donnée par le jeu, gardés seulement s'ils tombent assez juste).
public static class Mechanics
{
    private static readonly Dictionary<uint, Mechanic> sure = new(), guessed = new();
    private static readonly Dictionary<uint, Mechanic?> learned = new();
    private static bool read;
    private static int version = -1;
    // Ce que tes combats ont appris ; null : réglage éteint.
    public static MechanicLearner? Learner { get; set; }

    // Seulement ce que disent cactbot et BossMod.
    public static Mechanic? Sure(uint action)
    {
        if (!read) { read = true; Read(); }
        return sure.TryGetValue(action, out var kind) ? kind : null;
    }

    public static Mechanic Of(TimelineEntry entry) => Of(entry.Ids);

    public static Mechanic Of(params uint[] ids)
    {
        if (!read) { read = true; Read(); }
        foreach (var id in ids) if (sure.TryGetValue(id, out var kind)) return kind;
        if (Learner is { } learner)
        {
            // Quelque chose de nouveau a été appris : on regarde de nouveau.
            if (learner.Version != version) { learned.Clear(); version = learner.Version; }
            foreach (var id in ids)
            {
                if (!learned.TryGetValue(id, out var kind)) learned[id] = kind = Learned(learner, id);
                if (kind != null) return kind.Value;
            }
        }

        foreach (var id in ids) if (guessed.TryGetValue(id, out var kind)) return Learner?.Denies(id, kind) == true ? Mechanic.Other : kind;
        return Mechanic.Other;
    }

    private static void Read()
    {
        using var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("JolieAuras.Timelines.types.txt");
        if (stream == null) return;
        using var reader = new StreamReader(stream);
        while (reader.ReadLine() is { } line)
        {
            var parts = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length == 0 || !Enum.TryParse<Mechanic>(parts[0].TrimStart('?'), out var kind)) continue;
            var list = parts[0][0] == '?' ? guessed : sure;
            foreach (var id in parts.Skip(1))
                if (uint.TryParse(id, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var value)) list[value] = kind;
        }
    }

    // Le vrai coup est souvent un autre sort du même nom, avec un numéro voisin.
    private static Mechanic? Learned(MechanicLearner learner, uint id)
    {
        var sheet = Plugin.DataManager.GetExcelSheet<Lumina.Excel.Sheets.Action>();
        if (!sheet.TryGetRow(id, out var action)) return null;
        Mechanic? One(Lumina.Excel.Sheets.Action a) => learner.Of(a.RowId, a.CastType == 2 && a.Omen.RowId == 0 && a.EffectRange is > 0 and < 15, a.Omen.RowId != 0);
        if (One(action) is { } own) return own;
        var name = action.Name.ExtractText();
        if (name.Length == 0) return null;
        for (var i = id > 25 ? id - 25 : 1; i <= id + 25; i++)
            if (i != id && learner.Known.ContainsKey(i) && sheet.TryGetRow(i, out var other) && other.Name.ExtractText() == name && One(other) is { } twin) return twin;
        return null;
    }
}

public sealed partial class Overlay
{
    private static Vector2 FallSize(BossBarConfig c) => new Vector2(c.IconSize + 14, c.FallHeight) * ImGuiHelpers.GlobalScale;

    // Icône du type de mécanique, dans le style choisi : la même en chute et en barres.
    private static void BossIcon(MechanicStyle style, Vector4 plain, Mechanic kind, Vector2 min, Vector2 max, float corner)
    {
        IDalamudTextureWrap? icons = null;
        try { icons = Plugin.Textures.GetFromManifestResource(typeof(Overlay).Assembly, "JolieAuras.TexturesCartes.mecaniques.png").GetWrapOrDefault(); }
        catch { /* sans images : des carrés unis */ }

        var draw = ImGui.GetWindowDrawList();
        float tile = (int)kind, tiles = Enum.GetValues<Mechanic>().Length, row = (int)style, looks = Enum.GetValues<MechanicStyle>().Length;
        if (icons != null) draw.AddImageRounded(icons.Handle, min, max, new Vector2((tile + 0.005f) / tiles, (row + 0.005f) / looks), new Vector2((tile + 0.995f) / tiles, (row + 0.995f) / looks), ImGui.GetColorU32(Vector4.One), corner);
        else draw.AddRectFilled(min, max, ImGui.GetColorU32(plain), corner);
    }

    // Colonne où les icônes descendent : arrivées sur la ligne du bas, le sort part.
    private void DrawFall(BossBarConfig c, Vector2 at, List<(string Name, float Left, Mechanic Kind, int Key)> rows)
    {
        var scale = ImGuiHelpers.GlobalScale;
        var draw = ImGui.GetWindowDrawList();
        var size = FallSize(c);
        var icon = MathF.Round(c.IconSize * scale);
        var room = size.Y - icon;
        draw.AddRectFilled(at, at + size, ImGui.GetColorU32(c.ColumnColor), 4 * scale);
        if (c.Border) PlateBorder(at, at + size, c.BorderWidth * scale, c.BorderColor);
        // La ligne s'éclaire quand un sort part.
        var line = rows.Any(r => r.Left is <= 0 and > -0.2f) ? Vector4.One : c.SoonColor;
        var wide = 9 * scale;
        var thick = MathF.Round(4 * scale);
        draw.AddRectFilled(at + new Vector2(-wide - 1, size.Y - 1), at + new Vector2(size.X + wide + 1, size.Y + thick + 1), ImGui.GetColorU32(new Vector4(0, 0, 0, 1)));
        draw.AddRectFilled(at + new Vector2(-wide, size.Y), at + new Vector2(size.X + wide, size.Y + thick), ImGui.GetColorU32(line));

        // Sorts trop proches pour tenir l'un sous l'autre : côte à côte.
        var gap = (icon + 4 * scale) / Math.Max(1, room) * c.Ahead;
        var lanes = FallLanes(rows.Select(r => r.Left).ToList(), gap);
        for (var start = 0; start < rows.Count;)
        {
            var (_, count, end) = lanes[start];
            for (var i = end - 1; i >= start; i--)
            {
                var (name, left, kind, key) = rows[i];
                var place = lanes[i].Place;
                var aside = Glide(c, (ulong)key, 5, (place - (count - 1) / 2f) * (icon + 4 * scale));
                if (left > c.Ahead) continue;
                var min = at + new Vector2(MathF.Round((size.X - icon) / 2 + aside), (1 - Math.Clamp(left / Math.Max(1, c.Ahead), 0, 1)) * room);
                var max = min + new Vector2(icon, icon);
                if (left <= c.Soon) draw.AddRectFilled(min - new Vector2(4 * scale), max + new Vector2(4 * scale), ImGui.GetColorU32(c.SoonColor), 7 * scale);
                draw.AddRectFilled(min - Vector2.One, max + Vector2.One, ImGui.GetColorU32(new Vector4(0, 0, 0, 1)), 5 * scale);
                BossIcon(c.IconStyle, c.Color, kind, min, max, 4 * scale);

                // Celui de gauche a son nom à gauche, celui de droite à droite ; au milieu, pas la place.
                var leftward = count == 1 ? c.NamesLeft : place == 0;
                if (count > 2 && place > 0 && place < count - 1) continue;
                FallText(c, name, left, min, icon, leftward);
            }

            start = end;
        }
    }

    // Place de chaque icône : sa colonne, combien il y en a dans son paquet, et où ce paquet finit. lefts : du plus proche au plus loin.
    // Les temps des chronologies vont de dixième en dixième : comparés entre deux dixièmes, la réponse est la même à chaque image.
    internal static (int Place, int Count, int End)[] FallLanes(IReadOnlyList<float> lefts, float gap)
    {
        var limit = MathF.Round(gap, 1) + 0.05f;
        bool Tight(float before, float after) => after - before < limit;
        var lanes = new (int Place, int Count, int End)[lefts.Count];
        for (var start = 0; start < lefts.Count;)
        {
            var end = start + 1;
            while (end < lefts.Count && Tight(lefts[end - 1], lefts[end])) end++;
            var last = new List<float>();
            for (var i = start; i < end; i++)
            {
                var free = last.FindIndex(l => !Tight(l, lefts[i]));
                if (free < 0) { free = last.Count; last.Add(0); }
                last[free] = lefts[i];
                lanes[i].Place = free;
            }

            for (var i = start; i < end; i++) (lanes[i].Count, lanes[i].End) = (last.Count, end);
            start = end;
        }

        return lanes;
    }

    private void FallText(BossBarConfig c, string name, float left, Vector2 min, float icon, bool leftward)
    {
        var scale = ImGuiHelpers.GlobalScale;
        var space = 14 * scale;
        var between = 7 * scale;
        var box = new Vector2(600 * scale, icon);
        if (leftward)
        {
            var edge = min.X - space;
            if (c.ShowTime) edge = PlateText(c.Time, BossTime(left), new Vector2(edge - box.X, min.Y), box, 0, Align.End, 1, c.Time.Color).Left - between;
            if (c.ShowName) PlateText(c.Name, name, new Vector2(edge - box.X, min.Y), box, 0, Align.End, 1, c.Name.Color);
        }
        else
        {
            var edge = min.X + icon + space;
            if (c.ShowName)
            {
                var (from, width) = PlateText(c.Name, name, new Vector2(edge, min.Y), box, 0, Align.Start, 1, c.Name.Color);
                edge = from + width + between;
            }

            if (c.ShowTime) PlateText(c.Time, BossTime(left), new Vector2(edge, min.Y), box, 0, Align.Start, 1, c.Time.Color);
        }
    }

    private static string BossTime(float left) => left <= 0 ? "0" : left < 10 ? left.ToString("0.0", CultureInfo.InvariantCulture).Replace('.', ',') : MathF.Ceiling(left).ToString("0", CultureInfo.InvariantCulture);
}
