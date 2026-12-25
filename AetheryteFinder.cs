using System.Numerics;
using Lumina.Excel;
using Lumina.Excel.Sheets;

namespace JolieAuras;

// Éthérite la plus proche d'un point du monde, d'après les tables du jeu.
public sealed class AetheryteFinder
{
    private readonly record struct Stop(uint Id, uint Territory, byte Group, bool Main, Vector2 At);

    private readonly ExcelModule excel;
    private readonly List<Stop> stops = new();

    public AetheryteFinder(ExcelModule excel)
    {
        this.excel = excel;

        // Place des éthérites : leur repère sur la carte (la table des éthérites ne la donne pas toujours).
        var marks = new Dictionary<uint, (short X, short Y)>();
        foreach (var rows in excel.GetSubrowSheet<MapMarker>())
            foreach (var mark in rows)
                if (mark.DataType == 3) marks.TryAdd(mark.DataKey.RowId, (mark.X, mark.Y));

        foreach (var row in excel.GetSheet<Aetheryte>())
        {
            if (row.RowId == 0 || row.Territory.RowId <= 1) continue;
            var at = Vector2.Zero;
            if (row.Level.Count > 0 && row.Level[0].ValueNullable is { } level && level.RowId != 0) at = new Vector2(level.X, level.Z);
            else if (marks.TryGetValue(row.RowId, out var mark) && row.Map.ValueNullable is { SizeFactor: > 0 } map)
                at = (new Vector2(mark.X, mark.Y) - new Vector2(1024)) / (map.SizeFactor / 100f) - new Vector2(map.OffsetX, map.OffsetY);
            stops.Add(new Stop(row.RowId, row.Territory.RowId, row.AethernetGroup, row.IsAetheryte, at));
        }
    }

    // 0 : aucune éthérite débloquée ne mène à cet endroit.
    public uint Nearest(uint territory, Vector2 at, Func<uint, bool> unlocked)
    {
        var here = stops.Where(s => s.Main && s.Territory == territory && unlocked(s.Id)).OrderBy(s => Vector2.Distance(s.At, at)).FirstOrDefault();
        if (here.Id != 0) return here.Id;

        // Quartier d'une ville sans grande éthérite : celle de son réseau urbain.
        var city = stops.Where(s => s.Territory == territory && s.Group != 0).Select(s => Main(s.Group)).FirstOrDefault(id => id != 0);
        if (city != 0) return city;

        // Intérieur ou zone sans éthérite : celle que le jeu lui rattache.
        var linked = excel.GetSheet<TerritoryType>().TryGetRow(territory, out var row) ? stops.FirstOrDefault(s => s.Id == row.Aetheryte.RowId) : default;
        if (linked.Id == 0) return 0;
        return !linked.Main ? Main(linked.Group) : unlocked(linked.Id) ? linked.Id : 0;

        uint Main(byte group) => group == 0 ? 0 : stops.FirstOrDefault(s => s.Main && s.Group == group && unlocked(s.Id)).Id;
    }

    // Lieux de l'étape en cours d'une quête.
    public IEnumerable<(uint Territory, Vector2 At)> QuestPlaces(uint quest, byte sequence)
    {
        if (!excel.GetSheet<Quest>().TryGetRow(quest, out var row)) yield break;
        foreach (var todo in row.TodoParams)
        {
            if (todo.ToDoCompleteSeq != sequence) continue;
            foreach (var place in todo.ToDoLocation)
                if (place.RowId != 0 && place.ValueNullable is { } level && level.Territory.RowId != 0)
                    yield return (level.Territory.RowId, new Vector2(level.X, level.Z));
        }
    }

    public string NameOf(uint id) =>
        excel.GetSheet<Aetheryte>().TryGetRow(id, out var row) ? row.PlaceName.ValueNullable?.Name.ExtractText() ?? string.Empty : string.Empty;
}
