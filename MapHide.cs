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
        ShrinkWeather(restore ? 0 : Config.MapWeather);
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

    // La météo : trouvée par son image, le rond du jeu ou notre cadre carré. Ce que nous avons changé, et sa taille d'avant.
    private readonly Dictionary<nint, (float X, float Y, float Scale, bool Hidden)> weather = new();

    private unsafe void ShrinkWeather(int choice)
    {
        if (choice == 0 && weather.Count == 0) return;
        var map = Addons.Find("_NaviMap");
        if (map == null || map->RootNode == null) { weather.Clear(); return; } // la carte n'existe plus, ses éléments non plus
        var found = new List<nint>();
        for (var i = 0; i < map->UldManager.NodeListCount; i++)
        {
            var node = map->UldManager.NodeList[i];
            if (node == null) continue;
            if ((int)node->Type < 1000) { if (IsWeather(node)) found.Add((nint)node); continue; }
            var inside = ((AtkComponentNode*)node)->Component;
            if (inside == null) continue;
            for (var j = 0; j < inside->UldManager.NodeListCount; j++)
                if (IsWeather(inside->UldManager.NodeList[j])) { found.Add((nint)node); break; }
        }

        foreach (var gone in weather.Keys.Where(k => !found.Contains(k)).ToList()) weather.Remove(gone);
        foreach (var at in found)
        {
            var node = (AtkResNode*)at;
            if (weather.TryGetValue(at, out var was) && (choice == 0 || was.Hidden != (choice == 2)))
            {
                if (was.Hidden) node->ToggleVisibility(true);
                node->SetOrigin(was.X, was.Y);
                node->SetScale(was.Scale, was.Scale);
                weather.Remove(at);
            }

            if (choice == 0 || choice == 2 && !node->IsVisible()) continue;
            if (!weather.ContainsKey(at)) weather[at] = (node->OriginX, node->OriginY, node->ScaleX, choice == 2);
            if (choice == 2) { node->ToggleVisibility(false); continue; }
            var small = weather[at].Scale * 0.6f;
            if (MathF.Abs(node->ScaleX - small) < 0.001f) continue;
            node->SetOrigin(node->Width / 2f, node->Height / 2f);
            node->SetScale(small, small);
        }
    }

    private static unsafe bool IsWeather(AtkResNode* node)
    {
        if (node == null || node->Type != NodeType.Image) return false;
        var image = (AtkImageNode*)node;
        if (image->PartsList == null || image->PartId >= image->PartsList->PartCount) return false;
        var part = image->PartsList->Parts[image->PartId];
        return part.V == 176 && part.U is (36 or 72) && part.Width is > 24 and <= 40;
    }
}
