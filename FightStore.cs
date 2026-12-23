using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Threading.Tasks;
using Newtonsoft.Json;

namespace JolieAuras;

// Combats du journal détaillé gardés sur le disque : un petit fichier compressé par combat, dans le dossier du plugin.
public sealed class FightStore : IDisposable
{
    private readonly string folder;
    private readonly object sync = new();
    private Task work; // lectures et écritures, une à la fois et dans l'ordre
    private volatile List<LogFight>? loaded;

    public FightStore() : this(Path.Combine(Plugin.PluginInterface.GetPluginConfigDirectory(), "Combats")) { }

    public FightStore(string folder)
    {
        this.folder = folder;
        work = Task.Run(Load);
    }

    private string PathOf(DateTime start) => Path.Combine(folder, start.ToString("yyyyMMdd-HHmmss-fff", CultureInfo.InvariantCulture) + ".json.gz");

    private void Load()
    {
        var fights = new List<LogFight>();
        try
        {
            if (Directory.Exists(folder))
                foreach (var file in Directory.GetFiles(folder, "*.json.gz").OrderByDescending(f => f, StringComparer.Ordinal).Take(100))
                {
                    try
                    {
                        using var reader = new StreamReader(new GZipStream(File.OpenRead(file), CompressionMode.Decompress));
                        if (JsonConvert.DeserializeObject<LogFight>(reader.ReadToEnd()) is { Players.Count: > 0 } fight) fights.Add(fight);
                    }
                    catch (Exception e) { Warn(e, "Combat enregistré illisible"); }
                }
        }
        catch (Exception e) { Warn(e, "Combats enregistrés illisibles"); }

        loaded = fights;
    }

    private static void Warn(Exception e, string text) => Plugin.Log.Warning(e, text);

    // Combats lus au démarrage, du plus récent au plus ancien ; donnés une seule fois.
    public List<LogFight>? TakeLoaded()
    {
        var result = loaded;
        if (result != null) loaded = null;
        return result;
    }

    private void Queue(Action action)
    {
        lock (sync)
            work = work.ContinueWith(_ =>
            {
                try { action(); }
                catch (Exception e) { Warn(e, "Combat non enregistré"); }
            }, TaskScheduler.Default);
    }

    // Mis en texte tout de suite (le combat peut encore changer), écrit ensuite sans bloquer le jeu.
    public void Save(LogFight fight)
    {
        var text = JsonConvert.SerializeObject(fight, new JsonSerializerSettings { DefaultValueHandling = DefaultValueHandling.Ignore });
        var path = PathOf(fight.Start);
        Queue(() =>
        {
            Directory.CreateDirectory(folder);
            // Écrit à côté puis renommé : une coupure ne laisse jamais un fichier à moitié écrit.
            using (var writer = new StreamWriter(new GZipStream(File.Create(path + ".tmp"), CompressionLevel.Optimal))) writer.Write(text);
            File.Move(path + ".tmp", path, true);
        });
    }

    public void Delete(DateTime start)
    {
        var path = PathOf(start);
        Queue(() => { if (File.Exists(path)) File.Delete(path); });
    }

    public void Dispose()
    {
        Task last;
        lock (sync) last = work;
        try { last.Wait(TimeSpan.FromSeconds(3)); } catch { /* rien de plus à faire */ }
    }
}
