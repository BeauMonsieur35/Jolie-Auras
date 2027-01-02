using System.IO.Compression;

namespace JolieAuras;

// Les icônes de job de Frost UI, de Sevii (github.com/Sevii77/frost_ui), licence CC-BY 4.0 : voir images/frost/LICENCE-frost-ui.txt. Sans retouche. Ce fichier est commun à Jolie-UI et à Jolie-Auras.
internal static class JobArt
{
    public const string Home = "https://github.com/Sevii77/frost_ui";
    public const int Side = 56;
    private const int Count = 43;

    // Toutes à la suite, en bleu, vert, rouge, opacité.
    private static readonly Lazy<byte[]> All = new(() =>
    {
        using var packed = typeof(JobArt).Assembly.GetManifestResourceStream("Frost.jobs.gz") ?? throw new InvalidOperationException("Icônes de job absentes du plugin");
        using var opened = new GZipStream(packed, CompressionMode.Decompress);
        using var made = new MemoryStream();
        opened.CopyTo(made);
        return made.ToArray();
    });

    public static byte[]? Picture(uint job) => job is > 0 and <= Count ? All.Value.AsSpan((int)(job - 1) * Side * Side * 4, Side * Side * 4).ToArray() : null;
}
