using System.Globalization;
using System.Numerics;
using System.Reflection;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Textures.TextureWraps;
using Dalamud.Interface.Utility;

namespace JolieAuras;

// Même ordre que les images de TexturesCartes/mecaniques.png.
public enum Mechanic { Other, All, Tank, Zone, Stack, Spread, Push, Look, Puddle }

// Type de mécanique d'un sort : la liste (cactbot, et ce que montrent des journaux de combat), sinon deviné avec les données du jeu.
public static class Mechanics
{
    private static Dictionary<uint, Mechanic>? list;
    private static readonly Dictionary<uint, Mechanic> guesses = new();

    public static Mechanic Of(TimelineEntry entry)
    {
        list ??= Read();
        foreach (var id in entry.Ids)
            if (list.TryGetValue(id, out var known)) return known;
        foreach (var id in entry.Ids)
            if (Guess(id) is var guess && guess != Mechanic.Other) return guess;
        return Mechanic.Other;
    }

    private static Dictionary<uint, Mechanic> Read()
    {
        var found = new Dictionary<uint, Mechanic>();
        using var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("JolieAuras.Timelines.types.txt");
        if (stream == null) return found;
        using var reader = new StreamReader(stream);
        while (reader.ReadLine() is { } line)
        {
            var parts = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length == 0 || !Enum.TryParse<Mechanic>(parts[0], out var kind)) continue;
            foreach (var id in parts.Skip(1))
                if (uint.TryParse(id, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var value)) found[value] = kind;
        }

        return found;
    }

    private enum Shape { None, Small, Room, Ground }

    // Zone annoncée au sol : à éviter. Grand cercle sans annonce : tout le monde est touché. Petit cercle sans annonce : posé sur un joueur.
    private static Shape ShapeOf(Lumina.Excel.Sheets.Action a) =>
        a.CastType <= 1 ? Shape.None
        : a.Omen.RowId != 0 ? Shape.Ground
        : a.CastType is 2 or 5 && a.EffectRange >= 30 ? Shape.Room
        : a.CastType == 2 && a.EffectRange is > 0 and < 15 ? Shape.Small : Shape.Ground;

    private static Mechanic Guess(uint id)
    {
        if (guesses.TryGetValue(id, out var known)) return known;
        return guesses[id] = Work(id);
    }

    private static Mechanic Work(uint id)
    {
        var sheet = Plugin.DataManager.GetExcelSheet<Lumina.Excel.Sheets.Action>();
        if (!sheet.TryGetRow(id, out var action)) return Mechanic.Other;
        var own = ShapeOf(action);
        if (own == Shape.Ground) return Mechanic.Zone;
        if (own == Shape.Room) return Mechanic.All;

        // Le vrai coup est souvent un autre sort du même nom, avec un numéro voisin.
        var name = action.Name.ExtractText();
        var near = new HashSet<Shape>();
        if (name.Length > 0)
            for (var i = id > 25 ? id - 25 : 1; i <= id + 25; i++)
                if (i != id && sheet.TryGetRow(i, out var other) && other.Icon == action.Icon && other.Name.ExtractText() == name) near.Add(ShapeOf(other));
        if (own == Shape.Small) return Mechanic.Other;
        if (near.Contains(Shape.Ground)) return Mechanic.Zone;
        if (near.Contains(Shape.Room)) return Mechanic.All;
        if (near.Contains(Shape.Small)) return Mechanic.Other;
        return action.Cast100ms > 0 ? Mechanic.Tank : Mechanic.Other;
    }
}

public sealed partial class Overlay
{
    private static Vector2 FallSize(BossBarConfig c) => new Vector2(c.IconSize + 14, c.FallHeight) * ImGuiHelpers.GlobalScale;

    // Colonne où les icônes descendent : arrivées sur la ligne du bas, le sort part.
    private void DrawFall(BossBarConfig c, Vector2 at, List<(string Name, float Left, Mechanic Kind, int Key)> rows)
    {
        IDalamudTextureWrap? icons = null;
        try { icons = Plugin.Textures.GetFromManifestResource(typeof(Overlay).Assembly, "JolieAuras.TexturesCartes.mecaniques.png").GetWrapOrDefault(); }
        catch { /* sans images : des carrés unis */ }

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
        for (var start = 0; start < rows.Count;)
        {
            var end = start + 1;
            while (end < rows.Count && rows[end].Left - rows[end - 1].Left < gap) end++;
            var places = new int[end - start];
            var last = new List<float>();
            for (var i = start; i < end; i++)
            {
                var free = last.FindIndex(l => rows[i].Left - l >= gap);
                if (free < 0) { free = last.Count; last.Add(0); }
                last[free] = rows[i].Left;
                places[i - start] = free;
            }

            for (var i = end - 1; i >= start; i--)
            {
                var (name, left, kind, key) = rows[i];
                var place = places[i - start];
                var aside = Glide(c, (ulong)key, 5, (place - (last.Count - 1) / 2f) * (icon + 4 * scale));
                if (left > c.Ahead) continue;
                var min = at + new Vector2(MathF.Round((size.X - icon) / 2 + aside), (1 - Math.Clamp(left / Math.Max(1, c.Ahead), 0, 1)) * room);
                var max = min + new Vector2(icon, icon);
                if (left <= c.Soon) draw.AddRectFilled(min - new Vector2(4 * scale), max + new Vector2(4 * scale), ImGui.GetColorU32(c.SoonColor), 7 * scale);
                draw.AddRectFilled(min - Vector2.One, max + Vector2.One, ImGui.GetColorU32(new Vector4(0, 0, 0, 1)), 5 * scale);
                var tile = (int)kind;
                if (icons != null) draw.AddImageRounded(icons.Handle, min, max, new Vector2((tile * 96 + 0.5f) / 864f, 0), new Vector2((tile * 96 + 95.5f) / 864f, 1), ImGui.GetColorU32(Vector4.One), 4 * scale);
                else draw.AddRectFilled(min, max, ImGui.GetColorU32(c.Color), 4 * scale);

                // Celui de gauche a son nom à gauche, celui de droite à droite ; au milieu, pas la place.
                var leftward = last.Count == 1 ? c.NamesLeft : place == 0;
                if (last.Count > 2 && place > 0 && place < last.Count - 1) continue;
                FallText(c, name, left, min, icon, leftward);
            }

            start = end;
        }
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
