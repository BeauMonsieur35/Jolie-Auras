using FFXIVClientStructs.FFXIV.Component.GUI;

namespace JolieAuras;

// Mini-carte du jeu : les lettres des points cardinaux et les coordonnées, cachées au choix. Marche avec ou sans Frost UI, qui ne change que ses images.
public sealed partial class Overlay
{
    // Numéros de ces éléments dans la mini-carte du jeu.
    private const uint MapSpot = 5, MapNorth = 9, MapWest = 10, MapSouth = 11, MapEast = 12;

    // Ce que nous avons caché nous-mêmes : rien d'autre n'est jamais remontré.
    private readonly HashSet<uint> mapHidden = new();

    private unsafe void HideMapParts(bool restore = false)
    {
        var (letters, north, spot) = (!restore && Config.HideMapLetters, !restore && Config.HideMapNorth, !restore && Config.HideMapSpot);
        if (!letters && !north && !spot && mapHidden.Count == 0) return;
        var map = Addons.Find("_NaviMap");
        if (map == null || map->RootNode == null) return;
        Set(MapWest, letters);
        Set(MapSouth, letters);
        Set(MapEast, letters);
        Set(MapNorth, north);
        Set(MapSpot, spot);

        void Set(uint id, bool hide)
        {
            if (!hide && !mapHidden.Contains(id)) return;
            var node = map->GetNodeById(id);
            if (node == null) return;
            if (!hide)
            {
                node->ToggleVisibility(true);
                mapHidden.Remove(id);
            }
            else if (node->IsVisible())
            {
                node->ToggleVisibility(false);
                mapHidden.Add(id);
            }
        }
    }
}
