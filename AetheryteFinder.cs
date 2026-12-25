using System.Numerics;
using Lumina.Data.Files;
using Lumina.Data.Parsing.Layer;
using Lumina.Excel.Sheets;

namespace JolieAuras;

// Éthérite la plus proche d'un point du monde, trajet compris : portes, passages entre zones et réseau urbain,
// lus dans les fichiers de décor du jeu (une zone voisine peut être plus proche que l'éthérite de la zone elle-même).
public sealed class AetheryteFinder
{
    // Point d'arrivée d'une téléportation : grande éthérite, ou borne du réseau urbain (atteinte depuis la grande).
    private readonly record struct Stop(uint Id, uint Territory, byte Group, bool Main, Vector3 At);
    private readonly record struct Gate(uint From, Vector3 Exit, uint To, Vector3 Entry, float Cost);

    // Détours comptés en mètres : changer de zone, passer par un PNJ, reprendre une borne urbaine.
    private const float DoorCost = 100, TalkCost = 500, AethernetCost = 60;

    private readonly Lumina.GameData game;
    private readonly List<Stop> stops = new();
    private readonly Dictionary<uint, List<Gate>> gates = new();
    private readonly Dictionary<(uint, int, int, int), List<uint>> known = new();

    // La lecture des décors prend une à quelques secondes : à faire hors du fil du jeu.
    public AetheryteFinder(Lumina.GameData game)
    {
        this.game = game;
        var zones = game.Excel.GetSheet<TerritoryType>();
        var warps = game.Excel.GetSheet<Warp>();
        var objects = game.Excel.GetSheet<EObj>();
        var people = game.Excel.GetSheet<ENpcBase>();
        var aetherytes = game.Excel.GetSheet<Aetheryte>();

        var spots = new Dictionary<(uint Territory, uint Instance), Vector3>();
        var stones = new Dictionary<uint, Vector3>();
        var doors = new List<(uint From, Vector3 Exit, uint To, uint Entry, float Cost)>();
        foreach (var zone in zones)
        {
            var bg = zone.Bg.ExtractText();
            var cut = bg.LastIndexOf('/');
            if (cut < 0 || zone.ContentFinderCondition.RowId != 0) continue;
            foreach (var name in new[] { "planevent.lgb", "planmap.lgb" })
            {
                var path = $"bg/{bg[..(cut + 1)]}{name}";
                if (!game.FileExists(path) || game.GetFile<LgbFile>(path) is not { } file) continue;
                foreach (var layer in file.Layers)
                {
                    if (layer.FestivalID != 0) continue; // décor d'un événement saisonnier
                    foreach (var item in layer.InstanceObjects) Read(zone.RowId, item);
                }
            }
        }

        void Read(uint zone, LayerCommon.InstanceObject item)
        {
            var at = new Vector3(item.Transform.Translation.X, item.Transform.Translation.Y, item.Transform.Translation.Z);
            switch (item.Object)
            {
                case LayerCommon.ExitRangeInstanceObject exit:
                    Add(exit.TerritoryType, exit.DestInstanceId, DoorCost);
                    break;
                case LayerCommon.EventInstanceObject thing when objects.TryGetRow(thing.ParentData.BaseId, out var row) && warps.TryGetRow(row.Data.RowId, out var warp):
                    Add(warp.TerritoryType.RowId, warp.PopRange.RowId, DoorCost);
                    break;
                case LayerCommon.ENPCInstanceObject npc when people.TryGetRow(npc.ParentData.ParentData.BaseId, out var row):
                    foreach (var data in row.ENpcData)
                        if (data.RowId != 0 && warps.TryGetRow(data.RowId, out var ride)) Add(ride.TerritoryType.RowId, ride.PopRange.RowId, TalkCost);
                    break;
                case LayerCommon.AetheryteInstanceObject stone:
                    // Le même décor peut servir à plusieurs zones : la place ne compte que pour celle de l'éthérite.
                    if (aetherytes.TryGetRow(stone.ParentData.BaseId, out var aetheryte) && aetheryte.Territory.RowId == zone) stones.TryAdd(stone.ParentData.BaseId, at);
                    break;
                default:
                    if (item.AssetType == LayerEntryType.PopRange) spots.TryAdd((zone, item.InstanceId), at);
                    break;
            }

            void Add(uint to, uint entry, float cost)
            {
                if (to != 0 && to != zone) doors.Add((zone, at, to, entry, cost));
            }
        }

        // Chaque porte sert dans les deux sens : le jeu n'indique souvent que la sortie d'un intérieur, pas son entrée.
        foreach (var (from, exit, to, entry, cost) in doors)
        {
            if (!spots.TryGetValue((to, entry), out var arrival)) continue;
            Link(new Gate(from, exit, to, arrival, cost));
            Link(new Gate(to, arrival, from, exit, cost));
        }

        void Link(Gate gate)
        {
            if (!gates.TryGetValue(gate.From, out var list)) gates[gate.From] = list = new List<Gate>();
            list.Add(gate);
        }

        // Place des éthérites : le décor, sinon la table du jeu, sinon leur repère sur la carte.
        var marks = new Dictionary<(byte Type, uint Key), Vector2>();
        foreach (var rows in game.Excel.GetSubrowSheet<MapMarker>())
            foreach (var mark in rows)
                if (mark.DataType is 3 or 4) marks.TryAdd((mark.DataType, mark.DataKey.RowId), new Vector2(mark.X, mark.Y));
        foreach (var row in aetherytes)
        {
            if (row.RowId == 0 || row.Territory.RowId <= 1) continue;
            Vector3 at;
            if (stones.TryGetValue(row.RowId, out var stone)) at = stone;
            else if (row.Level.Count > 0 && row.Level[0].RowId != 0 && row.Level[0].ValueNullable is { } level) at = new Vector3(level.X, level.Y, level.Z);
            else if (marks.TryGetValue(row.IsAetheryte ? ((byte)3, row.RowId) : ((byte)4, row.AethernetName.RowId), out var mark)
                     && (row.Map.RowId != 0 ? row.Map : row.Territory.Value.Map).ValueNullable is { SizeFactor: > 0 } map)
            {
                var flat = (mark - new Vector2(1024)) / (map.SizeFactor / 100f) - new Vector2(map.OffsetX, map.OffsetY);
                at = new Vector3(flat.X, 0, flat.Y);
            }
            else if (row.IsAetheryte) at = Vector3.Zero;
            else continue;
            stops.Add(new Stop(row.RowId, row.Territory.RowId, row.AethernetGroup, row.IsAetheryte, at));
        }
    }

    // 0 : aucune éthérite débloquée ne mène à cet endroit.
    public uint Nearest(uint territory, Vector3 at, Func<uint, bool> unlocked)
    {
        var key = (territory, (int)at.X / 5, (int)at.Y / 5, (int)at.Z / 5);
        if (!known.TryGetValue(key, out var order)) known[key] = order = Order(territory, at);
        return order.FirstOrDefault(unlocked);
    }

    // Toutes les éthérites de la plus proche à la plus lointaine, en remontant de l'objectif vers elles.
    private List<uint> Order(uint territory, Vector3 at)
    {
        var best = new Dictionary<uint, float>();
        var done = new HashSet<Gate>();
        var queue = new PriorityQueue<(uint Zone, Vector3 At, Gate? By), float>();
        queue.Enqueue((territory, at, null), 0);
        while (queue.TryDequeue(out var here, out var walked))
        {
            if (here.By is { } gate && !done.Add(gate)) continue;
            if (walked > 4000) break;
            foreach (var stop in stops)
            {
                if (stop.Territory != here.Zone) continue;
                var total = walked + Vector3.Distance(here.At, stop.At) + (stop.Main ? 0 : AethernetCost);
                if (stop.Main) Keep(stop.Id, total);
                else foreach (var main in stops)
                    if (main.Main && main.Group == stop.Group && stop.Group != 0) Keep(main.Id, total);
            }

            if (!gates.TryGetValue(here.Zone, out var ways)) continue;
            foreach (var way in ways)
                if (!done.Contains(way)) queue.Enqueue((way.To, way.Entry, way), walked + Vector3.Distance(here.At, way.Exit) + way.Cost);
        }

        void Keep(uint id, float total)
        {
            if (!best.TryGetValue(id, out var last) || total < last) best[id] = total;
        }

        var order = best.OrderBy(b => b.Value).Select(b => b.Key).ToList();
        // Lieu sans porte connue : l'éthérite que le jeu lui rattache.
        if (order.Count == 0 && game.Excel.GetSheet<TerritoryType>().TryGetRow(territory, out var row) && stops.FirstOrDefault(s => s.Id == row.Aetheryte.RowId) is { Id: not 0 } linked)
            order.AddRange(linked.Main ? new[] { linked.Id } : stops.Where(s => s.Main && s.Group == linked.Group && s.Group != 0).Select(s => s.Id));
        return order;
    }

    // Lieux de l'étape en cours d'une quête.
    public IEnumerable<(uint Territory, Vector3 At)> QuestPlaces(uint quest, byte sequence)
    {
        if (!game.Excel.GetSheet<Quest>().TryGetRow(quest, out var row)) yield break;
        foreach (var todo in row.TodoParams)
        {
            if (todo.ToDoCompleteSeq != sequence) continue;
            foreach (var place in todo.ToDoLocation)
                if (place.RowId != 0 && place.ValueNullable is { } level && level.Territory.RowId != 0)
                    yield return (level.Territory.RowId, new Vector3(level.X, level.Y, level.Z));
        }
    }

    public string NameOf(uint id) =>
        game.Excel.GetSheet<Aetheryte>().TryGetRow(id, out var row) ? row.PlaceName.ValueNullable?.Name.ExtractText() ?? string.Empty : string.Empty;
}
