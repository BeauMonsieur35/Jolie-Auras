using System.Numerics;
using Newtonsoft.Json.Linq;

namespace JolieAuras;

// Éléments de DelvUI auxquels un groupe peut s'accrocher. DelvUI ne les expose pas aux autres plugins :
// on lit leur position dans ses fichiers de réglages (relative au centre de l'écran), relus quand ils changent.
public static class DelvAnchors
{
    // L'ordre est enregistré dans la configuration : ajouter à la fin seulement.
    public static readonly (string Label, string File)[] Elements =
    {
        ("Aucun", ""),
        ("Ma barre de vie", "Unit Frames/Player.json"),
        ("Barre de vie de la cible", "Unit Frames/Target.json"),
        ("Ma barre de mana", "Mana Bars/Player.json"),
        ("Ma barre d'incantation", "Castbars/Player.json"),
        ("Barre de vie de la focalisation", "Unit Frames/Focus Target.json"),
        ("Barre de vie de la cible de la cible", "Unit Frames/Target of Target.json"),
    };

    private static readonly Dictionary<string, (DateTime Checked, DateTime Written, JObject? Json)> cache = new();

    private static string? Folder => Plugin.PluginInterface.ConfigDirectory.Parent is { } parent
        ? Path.Combine(parent.FullName, "DelvUI")
        : null;

    private static JObject? Load(string file)
    {
        var now = DateTime.UtcNow;
        cache.TryGetValue(file, out var known);
        if (now - known.Checked < TimeSpan.FromSeconds(1)) return known.Json;

        try
        {
            var path = Folder == null ? null : Path.Combine(Folder, file);
            if (path == null || !File.Exists(path))
            {
                cache[file] = (now, default, null);
                return null;
            }

            var written = File.GetLastWriteTimeUtc(path);
            var json = written == known.Written && known.Json != null ? known.Json : JObject.Parse(File.ReadAllText(path));
            cache[file] = (now, written, json);
            return json;
        }
        catch (Exception)
        {
            // Fichier en cours d'écriture par DelvUI : on garde la dernière lecture.
            cache[file] = (now, known.Written, known.Json);
            return known.Json;
        }
    }

    private static Vector2 Vector(JToken? token) =>
        token == null ? Vector2.Zero : new Vector2(token.Value<float?>("X") ?? 0, token.Value<float?>("Y") ?? 0);

    // Rectangle de l'élément à l'écran, ou nul s'il est introuvable.
    public static (Vector2 Pos, Vector2 Size)? Find(int index, Vector2 screen)
    {
        return index <= 0 || index >= Elements.Length ? null : Find(Elements[index].File, screen);
    }

    // Point de départ d'un élément sans taille propre (listes).
    public static Vector2? Origin(string file, Vector2 screen)
    {
        if (Load(file) is not { } json || json["Position"] == null) return null;
        var hud = Load("Misc/HUD Options.json");
        return screen / 2 + Vector(json["Position"]) + (hud?.Value<bool?>("UseGlobalHudShift") == true ? Vector(hud["HudOffset"]) : Vector2.Zero);
    }

    public static (Vector2 Pos, Vector2 Size)? Find(string file, Vector2 screen)
    {
        var json = Load(file);
        if (json?["Position"] == null || json["Size"] == null) return null;

        var size = Vector(json["Size"]);
        var position = screen / 2 + Vector(json["Position"]);

        var hud = Load("Misc/HUD Options.json");
        if (hud?.Value<bool?>("UseGlobalHudShift") == true) position += Vector(hud["HudOffset"]);

        return (position - size * Fraction(json.Value<int?>("Anchor") ?? 0), size);
    }

    // Cadres des membres du groupe, dans l'ordre de DelvUI, ou nul s'ils sont introuvables ou désactivés.
    // Même calcul que DelvUI : lignes et colonnes remplies selon ses réglages, l'ensemble calé sur son point d'ancrage.
    public static List<(Vector2 Pos, Vector2 Size)>? PartyFrames(int count, Vector2 screen)
    {
        var general = Load("Party Frames/General.json");
        var bar = Load("Party Frames/Health Bar.json");
        if (count < 1 || general?.Value<bool?>("Enabled") != true || general["Position"] == null || bar?["Size"] == null) return null;

        var size = Vector(bar["Size"]);
        var padding = Vector(bar["Padding"]);
        var rows = Math.Max(1, general.Value<int?>("Rows") ?? 4);
        var columns = Math.Max(1, general.Value<int?>("Columns") ?? 2);
        var acrossFirst = general.Value<bool?>("FillRowsFirst") ?? true;
        Vector2 Total(int c, int r) => new(c * size.X + (c - 1) * padding.X, r * size.Y + (r - 1) * padding.Y);

        var usedColumns = acrossFirst ? Math.Min(count, columns) : (count + rows - 1) / rows;
        var usedRows = acrossFirst ? (count + columns - 1) / columns : Math.Min(count, rows);
        var origin = screen / 2 + Vector(general["Position"]);
        var hud = Load("Misc/HUD Options.json");
        if (hud?.Value<bool?>("UseGlobalHudShift") == true) origin += Vector(hud["HudOffset"]);
        origin += (Total(columns, rows) - Total(usedColumns, usedRows)) * Fraction(general.Value<int?>("BarsAnchor") ?? 4);

        var result = new List<(Vector2 Pos, Vector2 Size)>();
        for (var i = 0; i < count; i++)
        {
            var (column, row) = acrossFirst ? (i % columns, i / columns) : (i / rows, i % rows);
            result.Add((origin + new Vector2(column * (size.X + padding.X - 1), row * (size.Y + padding.Y - 1)), size));
        }

        return result;
    }

    private static Vector2 Fraction(int anchor)
    {
        // Point d'ancrage de DelvUI : 0 centre, 1 gauche, 2 droite, 3 haut, 4 haut-gauche, 5 haut-droite, 6 bas, 7 bas-gauche, 8 bas-droite.
        var x = anchor switch { 1 or 4 or 7 => 0f, 2 or 5 or 8 => 1f, _ => 0.5f };
        var y = anchor switch { 3 or 4 or 5 => 0f, 6 or 7 or 8 => 1f, _ => 0.5f };
        return new Vector2(x, y);
    }
}
