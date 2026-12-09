using System.Numerics;
using System.Runtime.InteropServices;
using FFXIVClientStructs.FFXIV.Client.Game.UI;
using FFXIVClientStructs.FFXIV.Client.UI.Agent;
using Lumina.Data.Files;
using Lumina.Data.Parsing.Layer;
using Lumina.Excel.Sheets;

namespace JolieAuras;

// Repères des vents éthérés pas encore obtenus, sur la carte du jeu. Positions lues dans les fichiers du jeu.
public sealed unsafe class AetherMap : IDisposable
{
    // Vent à ramasser sur le terrain, ou donné par une quête (repère à l'endroit où elle se prend).
    private sealed record Current(uint Id, Vector3 Position, string? Quest);

    private readonly Dictionary<uint, List<Current>> byTerritory = new();
    // Le jeu garde l'adresse des textes : ils doivent rester en mémoire tant que les repères existent.
    private readonly Dictionary<string, nint> texts = new();
    private string shown = string.Empty;
    private int placed;

    private const uint FieldIcon = 60033;
    private const uint QuestIcon = 71021;

    private List<Current> Load(uint territoryId)
    {
        if (byTerritory.TryGetValue(territoryId, out var known)) return known;
        var result = byTerritory[territoryId] = new List<Current>();

        var data = Plugin.DataManager;
        var set = data.GetExcelSheet<AetherCurrentCompFlgSet>().FirstOrDefault(s => s.Territory.RowId == territoryId);
        if (set.RowId == 0 || set.Territory.ValueNullable is not { } territory) return result;

        var field = new HashSet<uint>();
        foreach (var reference in set.AetherCurrents)
        {
            if (reference.RowId == 0 || reference.ValueNullable is not { } current) continue;
            if (current.Quest.RowId == 0)
            {
                field.Add(reference.RowId);
                continue;
            }

            if (current.Quest.ValueNullable is { } quest && quest.IssuerLocation.ValueNullable is { } at && at.Territory.RowId == territoryId)
                result.Add(new Current(reference.RowId, new Vector3(at.X, at.Y, at.Z), quest.Name.ExtractText()));
        }

        // Objet du jeu qui porte chaque vent de terrain.
        var objects = data.GetExcelSheet<EObj>().Where(o => field.Contains(o.Data.RowId)).ToDictionary(o => o.RowId, o => o.Data.RowId);

        // Zones récentes : positions dans la table Level.
        var done = new HashSet<uint>();
        foreach (var level in data.GetExcelSheet<Level>())
        {
            if (!objects.TryGetValue(level.Object.RowId, out var id) || !done.Add(id)) continue;
            result.Add(new Current(id, new Vector3(level.X, level.Y, level.Z), null));
        }

        // Zones plus anciennes : positions dans le fichier d'événements de la carte.
        var bg = territory.Bg.ExtractText();
        var cut = bg.LastIndexOf("/level/", StringComparison.Ordinal);
        if (done.Count < field.Count && cut > 0 && data.GetFile<LgbFile>($"bg/{bg[..cut]}/level/planevent.lgb") is { } file)
        {
            foreach (var layer in file.Layers)
            foreach (var item in layer.InstanceObjects)
            {
                if (item.AssetType != LayerEntryType.EventObject || item.Object is not LayerCommon.EventInstanceObject placedObject) continue;
                if (!objects.TryGetValue(placedObject.ParentData.BaseId, out var id) || !done.Add(id)) continue;
                var t = item.Transform.Translation;
                result.Add(new Current(id, new Vector3(t.X, t.Y, t.Z), null));
            }
        }

        return result;
    }

    private byte* Text(string value)
    {
        if (!texts.TryGetValue(value, out var pointer)) pointer = texts[value] = Marshal.StringToCoTaskMemUTF8(value);
        return (byte*)pointer;
    }

    public void Update(Config config)
    {
        var map = AgentMap.Instance();
        var state = PlayerState.Instance();
        if (map == null || state == null || Plugin.Objects.LocalPlayer == null) return;

        if (!config.AetherOnMap)
        {
            Clear();
            return;
        }

        var missing = Load(map->SelectedTerritoryId).Where(c => !state->IsAetherCurrentUnlocked(c.Id)).ToList();
        var wanted = $"{map->SelectedMapId}:{string.Join(",", missing.Select(c => c.Id))}";
        // Rien de changé, et le jeu n'a pas effacé les repères : on ne touche à rien.
        if (wanted == shown && map->TempMapMarkerCount >= placed) return;

        Clear();
        shown = wanted;
        foreach (var current in missing)
        {
            var quest = current.Quest != null;
            var label = quest ? $"Vent éthéré (quête : {current.Quest})" : "Vent éthéré";
            if (map->AddMapMarker(current.Position, quest ? QuestIcon : FieldIcon, 0, Text(label))) placed++;
        }
    }

    // Retire nos repères. Le jeu ne permet que de vider toute la liste des repères temporaires.
    private void Clear()
    {
        shown = string.Empty;
        if (placed == 0) return;
        var map = AgentMap.Instance();
        if (map != null) map->ResetMapMarkers();
        placed = 0;
    }

    public void Dispose()
    {
        Clear();
        foreach (var pointer in texts.Values) Marshal.FreeCoTaskMem(pointer);
        texts.Clear();
    }
}
