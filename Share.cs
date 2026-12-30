using System.IO.Compression;
using System.Text;
using System.Text.RegularExpressions;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace JolieAuras;

// Partage d'un profil : tout tient dans un texte à copier-coller (JSON compressé).
public static class Share
{
    private const string Mark = "JolieAuras1:";
    // Un texte trafiqué ne doit pas remplir la mémoire une fois décompressé.
    private const int MaxSize = 20_000_000;

    // Jamais partagé : personnages et profils, chemins et états propres à ce PC, et les barres du jeu (elles pourraient disparaître chez l'autre).
    private static readonly string[] Personal =
    {
        nameof(Config.Version), nameof(Config.Profiles), nameof(Config.DefaultProfile), nameof(Config.Assignments), nameof(Config.Characters), nameof(Config.Groups),
        nameof(Config.ExpresswayPath), nameof(Config.Locked), nameof(Config.MeterDefaultChecked), nameof(Config.BarBackMigrated),
        nameof(Config.MeterEnabled), nameof(Config.MeterHidden), nameof(Config.MeterPreview), nameof(Config.FlyPreview), nameof(Config.JobPanel), nameof(Config.JobRollSkip), nameof(Config.JobRollMin), nameof(Config.JobRollMax), nameof(Config.FateHidden),
        nameof(Config.Bars), nameof(Config.InventoryMode), nameof(Config.StoryMode), nameof(Config.RecordFights),
    };

    // Aucun nom de type n'est lu dans le texte reçu.
    private static JsonSerializer Serializer => JsonSerializer.Create(new JsonSerializerSettings
    {
        TypeNameHandling = TypeNameHandling.None,
        ObjectCreationHandling = ObjectCreationHandling.Replace,
        NullValueHandling = NullValueHandling.Ignore,
    });

    public static string Export(Config config, Profile profile)
    {
        var json = new JObject { ["Profile"] = JObject.FromObject(profile, Serializer), ["Settings"] = Settings(config) }.ToString(Formatting.None);
        using var packed = new MemoryStream();
        using (var brotli = new BrotliStream(packed, CompressionLevel.SmallestSize, true)) brotli.Write(Encoding.UTF8.GetBytes(json));
        return Mark + Convert.ToBase64String(packed.ToArray());
    }

    // Nul si le texte n'est pas un partage JolieAuras valide.
    public static (Profile Profile, JObject? Settings)? Read(string? text)
    {
        try
        {
            text = Regex.Replace(text ?? string.Empty, @"\s", string.Empty).Trim('`');
            if (!text.StartsWith(Mark, StringComparison.Ordinal)) return null;
            using var brotli = new BrotliStream(new MemoryStream(Convert.FromBase64String(text[Mark.Length..])), CompressionMode.Decompress);
            using var plain = new MemoryStream();
            var part = new byte[81920];
            int read;
            while ((read = brotli.Read(part)) > 0)
            {
                plain.Write(part, 0, read);
                if (plain.Length > MaxSize) return null;
            }

            var root = JObject.Parse(Encoding.UTF8.GetString(plain.ToArray()));
            if (root["Profile"] is not JObject shared) return null;
            var profile = NewKeys(shared);
            if (profile == null) return null;
            var settings = root["Settings"] as JObject;
            // Lu une fois à blanc : un réglage illisible refuse tout l'import, au lieu d'en appliquer la moitié.
            settings?.ToObject<Config>(Serializer);
            return (profile, settings);
        }
        catch (Exception exception)
        {
            Plugin.Log.Warning(exception, "Profil partagé illisible.");
            return null;
        }
    }

    // Copie complète d'un profil, où les barres restent collées à leurs groupes.
    public static Profile Copy(Profile profile) => NewKeys(JObject.FromObject(profile, Serializer))!;

    // Chaque identifiant est remplacé partout par le même nouveau : les liens entre groupes et barres restent bons.
    private static Profile? NewKeys(JObject profile)
    {
        var map = new Dictionary<string, string>();
        var text = Regex.Replace(profile.ToString(Formatting.None), "\"([0-9a-fA-F]{8}(?:-[0-9a-fA-F]{4}){3}-[0-9a-fA-F]{12})\"", m =>
        {
            var old = m.Groups[1].Value.ToLowerInvariant();
            if (!map.TryGetValue(old, out var fresh)) map[old] = fresh = Guid.NewGuid().ToString();
            return $"\"{fresh}\"";
        });
        return JObject.Parse(text).ToObject<Profile>(Serializer);
    }

    // Les valeurs vides sont écrites aussi, pour que revenir en arrière les remette vides.
    // Tous les réglages hors profils : incantation, nameplates, journal, textes...
    public static JObject Settings(Config config)
    {
        var all = JObject.FromObject(config, new JsonSerializer { NullValueHandling = NullValueHandling.Include });
        foreach (var name in Personal) all.Remove(name);
        return all;
    }

    // Seuls les réglages présents dans le texte changent.
    public static void Apply(Config config, JObject settings)
    {
        var read = settings.ToObject<Config>(Serializer);
        if (read == null) return;
        foreach (var property in typeof(Config).GetProperties())
            if (property is { CanRead: true, CanWrite: true } && !Personal.Contains(property.Name) && settings.ContainsKey(property.Name))
                property.SetValue(config, property.GetValue(read));
    }
}
