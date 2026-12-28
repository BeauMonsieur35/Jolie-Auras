using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Text;
using System.Threading.Tasks;

namespace JolieAuras;

// Ce que lancent les ennemis pendant tes donjons, écrit dans un fichier à envoyer soi-même. Rien ne part tout seul.
// Aucun nom : les joueurs deviennent 10000001, 10000002… et les ennemis sont notés par leur numéro dans le jeu.
//   V|version du format|version du plugin|zone|jour
//   P|joueur|job        la première fois qu'on voit quelqu'un du groupe
//   N|temps|vivants     nombre de membres du groupe en vie
//   F|temps|1 ou 0      début et fin de combat
//   20, 21, 22, 41      lignes d'IINACT, sans les noms, avec les secondes depuis l'entrée à la place de l'heure
public sealed class BossLog : IDisposable
{
    private const int Most = 300; // fichiers gardés

    public static string DefaultFolder => Path.Combine(Plugin.PluginInterface.GetPluginConfigDirectory(), "Partage");
    private readonly string folder;
    private readonly object sync = new();
    private Task work = Task.CompletedTask; // écritures, une à la fois et dans l'ordre
    private readonly StringBuilder text = new();
    private readonly Dictionary<uint, uint> players = new();
    private readonly HashSet<uint> known = new();
    private string? file;
    private string head = string.Empty;
    private DateTimeOffset? began;
    private double last;
    private int alive = -1;
    private bool fighting;

    public BossLog(string folder) => this.folder = folder;

    public bool Running => file != null;

    // Une zone, un fichier.
    public void Start(uint zone, DateTime now, string version)
    {
        Stop();
        file = Path.Combine(folder, $"{now:yyyyMMdd-HHmmss}-{zone}-{Random.Shared.Next(0x10000):x4}.log.gz");
        head = $"V|1|{version}|{zone}|{now:yyyy-MM-dd}\n";
    }

    public void Stop()
    {
        if (file == null) return;
        Fight(false);
        Write();
        file = null;
        head = string.Empty;
        players.Clear();
        known.Clear();
        (began, last, alive) = (null, 0, -1);
    }

    private static uint Hex(string value) => uint.TryParse(value, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var v) ? v : 0;
    private static string Time(double t) => t.ToString("0.000", CultureInfo.InvariantCulture);

    private string Alias(string id)
    {
        var value = Hex(id);
        if (value >> 28 != 1) return id;
        if (!players.TryGetValue(value, out var alias)) players[value] = alias = 0x10000001u + (uint)players.Count;
        return alias.ToString("X8");
    }

    // party : jobs des membres du groupe en vie. npc : numéro de l'ennemi, null pour le familier d'un joueur.
    public void Line(string[] line, IReadOnlyDictionary<uint, uint> party, Func<uint, uint?> npc)
    {
        if (file == null || line.Length < 7 || line[0] is not ("20" or "21" or "22" or "41")) return;
        if (!DateTimeOffset.TryParse(line[1], CultureInfo.InvariantCulture, DateTimeStyles.None, out var time)) return;
        began ??= time;
        last = Math.Max(0, (time - began.Value).TotalSeconds);
        // Longueurs fixes : la fin des lignes (position des joueurs, empreinte) n'est pas gardée.
        var parts = line.Take(line[0] switch { "41" => 7, "20" => 13, _ => 26 }).ToArray();
        parts[1] = Time(last);
        if (line[0] == "41") parts[2] = string.Empty;
        else
        {
            if (npc(Hex(line[2])) is not { } name) return;
            parts[3] = name.ToString();
            parts[5] = parts[7] = string.Empty;
            foreach (var (id, job) in party) if (known.Add(id)) text.Append("P|").Append(Alias(id.ToString("X8"))).Append('|').Append(job).Append('\n');
            parts[6] = Alias(line[6]);
            if (party.Count != alive) text.Append("N|").Append(parts[1]).Append('|').Append(alive = party.Count).Append('\n');
        }

        text.AppendJoin('|', parts).Append('\n');
        // Garde-fou : un très long combat est écrit en plusieurs fois.
        if (text.Length > 2_000_000) Write();
    }

    public void Fight(bool on)
    {
        if (file == null || on == fighting) return;
        fighting = on;
        text.Append("F|").Append(Time(last)).Append('|').Append(on ? '1' : '0').Append('\n');
        if (!on) Write();
    }

    // Ajouté au fichier à la fin de chaque combat, sans bloquer le jeu. Sans ligne d'IINACT, aucun fichier.
    private void Write()
    {
        if (file == null || began == null) { text.Clear(); return; }
        var (path, part) = (file, head + text);
        (head, _) = (string.Empty, text.Clear());
        if (part.Length == 0) return;
        Queue(() =>
        {
            Directory.CreateDirectory(folder);
            var fresh = !File.Exists(path);
            using (var writer = new StreamWriter(new GZipStream(new FileStream(path, FileMode.Append), CompressionLevel.Optimal))) writer.Write(part);
            if (fresh) foreach (var old in Files(folder).Skip(Most)) File.Delete(old);
        });
    }

    // Du plus récent au plus ancien.
    private static IEnumerable<string> Files(string folder) => Directory.Exists(folder) ? Directory.GetFiles(folder, "*.log.gz").OrderByDescending(f => f, StringComparer.Ordinal) : Array.Empty<string>();

    public int Count => Files(folder).Count();

    // Tous les fichiers dans une seule archive, prête à envoyer. done reçoit son chemin.
    public void Pack(Action<string> done) => Queue(() =>
    {
        var path = Path.Combine(folder, "JolieAuras-combats.zip");
        using (var zip = new ZipArchive(File.Create(path), ZipArchiveMode.Create))
            foreach (var one in Files(folder)) zip.CreateEntryFromFile(one, Path.GetFileName(one), CompressionLevel.NoCompression);
        done(path);
    });

    private void Queue(Action action)
    {
        lock (sync)
            work = work.ContinueWith(_ =>
            {
                try { action(); }
                catch (Exception e) { Plugin.Log.Warning(e, "Combats à partager non enregistrés"); }
            }, TaskScheduler.Default);
    }

    public void Dispose()
    {
        Stop();
        Task end;
        lock (sync) end = work;
        try { end.Wait(TimeSpan.FromSeconds(3)); } catch { /* rien de plus à faire */ }
    }
}
