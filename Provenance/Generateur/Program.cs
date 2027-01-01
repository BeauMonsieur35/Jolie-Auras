// Fabrique Provenance/objets.gz : pour chaque objet du jeu, où et comment on l'obtient, déjà écrit en français.
// À relancer après une grosse mise à jour du jeu, avec les fichiers extracts.json et instances.json de FFXIV Teamcraft (licence MIT).
//   dotnet run -- <dossier sqpack> <dossier des fichiers json> <objets.gz>
// Une ligne par objet : numéro, puis un bloc par provenance (titre|ligne|ligne…), séparés par des tabulations.
using System.Globalization;
using System.IO.Compression;
using System.Text;
using System.Text.Json;
using Lumina;
using Lumina.Excel;
using Lumina.Excel.Sheets;

var game = new GameData(args[0], new LuminaOptions { PanicOnSheetChecksumMismatch = false, DefaultExcelLanguage = Lumina.Data.Language.French });
var extracts = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(args[1], "extracts.json"))).RootElement;
var instances = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(args[1], "instances.json"))).RootElement;
var items = game.GetExcelSheet<Item>()!;
var maps = game.GetExcelSheet<Map>()!;
var places = game.GetExcelSheet<PlaceName>()!;
var people = game.GetExcelSheet<ENpcResident>()!;
var beasts = game.GetExcelSheet<BNpcName>()!;
var quests = game.GetExcelSheet<Quest>()!;
var feats = game.GetExcelSheet<Achievement>()!;
var fates = game.GetExcelSheet<Fate>()!;
var crafts = game.GetExcelSheet<CraftType>()!;
var spaced = new NumberFormatInfo { NumberGroupSeparator = "\u00a0" };

string Clean(string text)
{
    text = new string(text.Where(c => c is not ((>= '\uE000' and <= '\uF8FF') or '\u00AD' or '\t' or '|' or '\n' or '\r')).ToArray()).Trim();
    return text.Length == 0 ? text : char.ToUpper(text[0]) + text[1..];
}

int Int(JsonElement e, string name) => e.ValueKind == JsonValueKind.Object && e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Number ? (int)v.GetDouble() : 0;
IEnumerable<JsonElement> List(JsonElement e, string name) => e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Array ? v.EnumerateArray() : Enumerable.Empty<JsonElement>();
string ItemName(int id, int count = 1) => id > 0 && items.TryGetRow((uint)id, out var row) ? Clean((count > 1 && row.Plural.ExtractText() is { Length: > 0 } many ? many : row.Name.ExtractText())) : "";
string Place(JsonElement e)
{
    var map = Int(e, "mapId") + Int(e, "map") + Int(e, "mapid");
    if (map > 0 && maps.TryGetRow((uint)map, out var row) && Clean(row.PlaceName.ValueNullable?.Name.ExtractText() ?? "") is { Length: > 0 } name) return name;
    var zone = Int(e, "zoneId") + Int(e, "zoneid");
    return zone > 0 && places.TryGetRow((uint)zone, out var place) ? Clean(place.Name.ExtractText()) : "";
}

string Person(int id) => id > 0 && people.TryGetRow((uint)id, out var row) ? Clean(row.Singular.ExtractText()) : "";
string Where(JsonElement npc, string key) => string.Join(", ", new[] { Person(Int(npc, key)), Place(npc) }.Where(t => t.Length > 0));
string[] Short(IEnumerable<string> names, int most = 3)
{
    var all = names.Where(n => n.Length > 0).Distinct().ToList();
    return all.Count <= most + 1 ? all.ToArray() : all.Take(most).Append($"et {all.Count - most} autres").ToArray();
}

string Kind(int type) => type switch { 2 => "Donjon", 3 => "Opération de guilde", 4 => "Défi", 5 => "Raid", 6 => "JcJ", 9 => "Chasse au trésor", 21 => "Donjon sans fond", 28 => "Raid fatal", 30 => "Donjon à embranchements", _ => "Mission" };

List<string> Blocks(int id, JsonElement sources)
{
    var found = new List<(int Rank, string Title, string[] Lines)>();
    foreach (var source in sources.EnumerateArray())
    {
        if (!source.TryGetProperty("data", out var data)) continue;
        var many = data.ValueKind == JsonValueKind.Array ? data.EnumerateArray().ToList() : new List<JsonElement>();
        var ids = many.Where(m => m.ValueKind == JsonValueKind.Number).Select(m => m.GetInt32()).ToList();
        switch (source.GetProperty("type").GetInt32())
        {
            case 1:
                found.Add((1, "Fabrication", Short(many.Select(m => Int(m, "job") switch
                {
                    0 => "Atelier de compagnie libre",
                    < 0 => "Île des félicités",
                    var job => $"{Clean(crafts.GetRow((uint)(job - 8)).Name.ExtractText())} niv. {Int(m, "lvl")}" + (m.GetProperty("stars_tooltip").GetString() is { Length: > 1 } stars && char.IsDigit(stars[1]) ? " " + new string('★', stars[1] - '0') : ""),
                }), 4)));
                break;
            case 2:
                var offers = new List<(bool Seal, bool Known, string Price, string At)>();
                foreach (var shop in many)
                {
                    var at = List(shop, "npcs").Where(n => Int(n, "mapId") > 0).Select(n => Where(n, "id")).FirstOrDefault(w => w.Length > 0) ?? "";
                    var known = at.Length > 0;
                    if (!known) at = List(shop, "npcs").Select(n => Person(Int(n, "id"))).FirstOrDefault(w => w.Length > 0) ?? "";
                    foreach (var trade in List(shop, "trades"))
                    {
                        var costs = List(trade, "currencies").Select(c => (Id: Int(c, "id"), Count: Int(c, "amount"))).Where(c => c.Count > 0).ToList();
                        if (costs.Count == 0 || costs.Any(c => ItemName(c.Id).Length == 0)) continue;
                        var got = List(trade, "items").Where(i => Int(i, "id") == id).Select(i => Int(i, "amount")).FirstOrDefault();
                        var price = string.Join(" + ", costs.Select(c => $"{c.Count.ToString("#,0", spaced)} {ItemName(c.Id, c.Count)}")) + (got > 1 ? $" (les {got.ToString("#,0", spaced)})" : "");
                        offers.Add((shop.TryGetProperty("type", out var t) && t.GetString() == "GCShop", known, price, at));
                    }
                }

                // Marchand introuvable : le plus souvent un événement passé. Gardé seulement si rien d'autre ne donne l'objet.
                if (offers.Any(o => o.Known) || sources.EnumerateArray().Any(s => s.GetProperty("type").GetInt32() is 1 or 3 or 6 or 7 or 18 or 19 or 21)) offers.RemoveAll(o => !o.Known);
                foreach (var group in offers.GroupBy(o => o.Seal))
                {
                    // Les deux premiers prix différents, d'abord ceux dont on sait où est le marchand.
                    var best = group.OrderByDescending(o => o.Known).DistinctBy(o => o.Price).ToList();
                    var lines = new List<string>();
                    foreach (var offer in best.Take(2))
                    {
                        lines.Add(offer.Price);
                        if (offer.At.Length > 0) lines.Add(offer.At);
                    }

                    if (best.Count > 2) lines.Add(best.Count == 3 ? "et 1 autre échange" : $"et {best.Count - 2} autres échanges");
                    found.Add((3, group.Key ? "Grande compagnie" : "Échange", lines.Count == 4 && lines[1] == lines[3] ? new[] { lines[0], "ou " + lines[2], lines[1] } : lines.ToArray()));
                }

                break;
            case 3:
                foreach (var group in many.GroupBy(m => Int(m, "festival") != 0).OrderBy(g => g.Key).Take(1))
                {
                    var sellers = group.Select(m => Where(m, "npcId")).Where(w => w.Contains(", ")).Distinct().ToList();
                    if (sellers.Count == 0) sellers = group.Select(m => Where(m, "npcId")).Where(w => w.Length > 0).Distinct().ToList();
                    var price = group.Min(m => Int(m, "price"));
                    found.Add((4, group.Key ? "Vendeur d'un événement" : "Vendeur", new[] { price.ToString("#,0", spaced) + (price > 1 ? " gils" : " gil") }.Concat(Short(sellers, 2)).ToArray()));
                }

                break;
            case 4: found.Add((11, "Réduction éthérée", Short(ids.Select(i => ItemName(i))))); break;
            case 5: found.Add((12, "Désynthèse", Short(ids.Select(i => ItemName(i))))); break;
            case 6:
                foreach (var group in ids.Where(i => instances.TryGetProperty(i.ToString(), out _)).Select(i => instances.GetProperty(i.ToString())).GroupBy(i => Kind(Int(i, "contentType"))))
                    found.Add((2, group.Key, Short(group.Select(i => Clean(i.GetProperty("fr").GetString() ?? "")))));
                break;
            case 7:
                var type = Int(data, "type");
                var nodes = List(data, "nodes").ToList();
                var job = type switch { 0 or 1 => "Mineur", 2 or 3 => "Botaniste", 4 => "Au harpon", _ => "" };
                var level = type is 0 or 1 or 2 or 3 && Int(data, "level") > 0 ? $" niv. {Int(data, "level")}" : "";
                found.Add((0, type == -5 || type == 4 ? "Pêche" : type == -10 ? "Île des félicités" : "Récolte", (job.Length > 0 ? new[] { job + level } : Array.Empty<string>()).Concat(Short(nodes.Select(Place))).ToArray()));
                break;
            case 8: found.Add((13, "Jardinage", Short(new[] { ItemName(Int(data, "seedItemId")) }))); break;
            case 9:
                foreach (var group in many.GroupBy(m => Int(m, "type")))
                    found.Add((10, group.Key == 0 ? "Exploration en dirigeable" : "Exploration sous-marine", Short(group.Select(m => m.TryGetProperty("name", out var n) && n.TryGetProperty("fr", out var fr) ? Clean(System.Text.RegularExpressions.Regex.Replace(fr.GetString() ?? "", "<[^>]*>", "")) : ""))));
                break;
            case 10:
                found.Add((5, "Sur les monstres", Short(many.Select(m => (Name: beasts.TryGetRow((uint)Math.Max(0, Int(m, "id")), out var b) ? Clean(b.Singular.ExtractText()) : "", At: Place(m))).Where(m => m.Name.Length > 0).OrderByDescending(m => m.At.Length > 0).Select(m => m.At.Length > 0 ? $"{m.Name}, {m.At}" : m.Name))));
                break;
            case 13: found.Add((9, "Carte au trésor", Short(ids.Select(i => ItemName(i))))); break;
            case 14: found.Add((6, "ALÉA", Short(many.Select(m => (fates.TryGetRow((uint)Int(m, "id"), out var f) ? Clean(f.Name.ExtractText()) : "", Place(m))).Where(f => f.Item1.Length > 0).Select(f => f.Item2.Length > 0 ? $"{f.Item1}, {f.Item2}" : f.Item1)))); break;
            case 15: found.Add((14, "Mission de servant", Array.Empty<string>())); break;
            case 18: found.Add((7, "Quête", Short(ids.Select(i => quests.TryGetRow((uint)i, out var q) ? Clean(q.Name.ExtractText()) : "")))); break;
            case 19: found.Add((8, "Haut fait", Short(ids.Select(i => feats.TryGetRow((uint)i, out var a) ? Clean(a.Name.ExtractText()) : "")))); break;
            case 21: found.Add((8, "Boutique en ligne", Array.Empty<string>())); break;
            case 22: case 23: found.Add((0, "Île des félicités", Array.Empty<string>())); break;
        }
    }

    // Un titre qui doit dire quoi, mais dont les noms manquent, ne dit rien d'utile : seuls ces trois-là se suffisent.
    return found.Where(f => f.Lines.Length > 0 || f.Title is "Mission de servant" or "Boutique en ligne" or "Île des félicités")
        .OrderBy(f => f.Rank).DistinctBy(f => f.Title).Select(f => string.Join("|", f.Lines.Prepend(f.Title))).ToList();
}

var (written, kinds) = (0, new Dictionary<string, int>());
using (var file = new StreamWriter(new GZipStream(File.Create(args[2]), CompressionLevel.SmallestSize), new UTF8Encoding(false)) { NewLine = "\n" })
    foreach (var entry in extracts.EnumerateObject().Where(p => uint.TryParse(p.Name, out _)).OrderBy(p => uint.Parse(p.Name)))
    {
        var id = int.Parse(entry.Name);
        if (ItemName(id).Length == 0 || !entry.Value.TryGetProperty("sources", out var sources)) continue;
        var blocks = Blocks(id, sources);
        if (blocks.Count == 0) continue;
        foreach (var block in blocks) kinds[block.Split('|')[0]] = kinds.GetValueOrDefault(block.Split('|')[0]) + 1;
        file.WriteLine(id + "\t" + string.Join("\t", blocks));
        written++;
    }

var gear = items.Where(i => i.EquipSlotCategory.RowId is not (0 or 17) && i.Name.ExtractText().Length > 0).Select(i => i.RowId).ToHashSet();
var have = new HashSet<uint>();
using (var read = new StreamReader(new GZipStream(File.OpenRead(args[2]), CompressionMode.Decompress))) while (read.ReadLine() is { } line) have.Add(uint.Parse(line[..line.IndexOf('\t')]));
Console.WriteLine($"{written} objets, {new FileInfo(args[2]).Length / 1024} Ko ; équipement : {gear.Count(have.Contains)} / {gear.Count}");
foreach (var (kind, count) in kinds.OrderByDescending(k => k.Value)) Console.WriteLine($"  {kind} : {count}");
