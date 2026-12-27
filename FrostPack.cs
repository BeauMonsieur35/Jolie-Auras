using System.IO.Compression;
using System.Net.Http;
using System.Security.Cryptography;

namespace JolieAuras;

// Pack Frost UI (de Sevii) : téléchargement vérifié et mise en place dans le dossier des mods. Ne parle ni au jeu ni à Penumbra.
internal static class FrostPack
{
    public const string Folder = "frost_ui"; // même dossier qu'avec Aetherment, qui peut ainsi reprendre le mod
    public const string Address = "https://raw.githubusercontent.com/BeauMonsieur35/Jolie-Auras/frostui/FrostUI.zip";
    public const string Hash = "bb5181193f0c71e380443fa59ae2572451f01edf68f67960020cde3623e0e6c2";
    private const long MaxSize = 100_000_000;

    // Télécharge dans « file » ; le contenu doit être exactement celui du pack préparé pour cette version.
    public static async Task Download(string address, string file, string hash, Action<float> progress, CancellationToken stop)
    {
        using var http = new HttpClient { Timeout = TimeSpan.FromMinutes(15) };
        using var answer = await http.GetAsync(address, HttpCompletionOption.ResponseHeadersRead, stop).ConfigureAwait(false);
        answer.EnsureSuccessStatusCode();
        var size = answer.Content.Headers.ContentLength ?? 0;
        await using (var from = await answer.Content.ReadAsStreamAsync(stop).ConfigureAwait(false))
        await using (var to = File.Create(file))
        {
            var buffer = new byte[81920];
            long done = 0;
            int read;
            while ((read = await from.ReadAsync(buffer, stop).ConfigureAwait(false)) > 0)
            {
                done += read;
                if (done > MaxSize) throw new InvalidDataException("fichier trop gros");
                await to.WriteAsync(buffer.AsMemory(0, read), stop).ConfigureAwait(false);
                if (size > 0) progress((float)done / size);
            }
        }

        await using var check = File.OpenRead(file);
        var found = Convert.ToHexString(await SHA256.HashDataAsync(check, stop).ConfigureAwait(false));
        if (!found.Equals(hash, StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException("fichier incomplet ou modifié");
    }

    // Décompresse à côté, puis renomme : le dossier du mod n'apparaît qu'une fois complet. Un dossier déjà là n'est jamais touché.
    public static void Unpack(string file, string root, CancellationToken stop)
    {
        var target = Path.Combine(root, Folder);
        if (Directory.Exists(target)) throw new IOException($"le dossier « {Folder} » existe déjà dans tes mods");
        var part = Path.Combine(root, $"{Folder}_{Guid.NewGuid():N}");
        try
        {
            ZipFile.ExtractToDirectory(file, part);
            if (!File.Exists(Path.Combine(part, "meta.json"))) throw new InvalidDataException("pack incomplet");
            stop.ThrowIfCancellationRequested();
            Directory.Move(part, target);
        }
        finally
        {
            if (Directory.Exists(part)) Directory.Delete(part, true);
        }
    }
}
