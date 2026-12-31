using System.Buffers.Binary;
using System.IO.Compression;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Textures;
using Dalamud.Interface.Textures.TextureWraps;

namespace JolieAuras;

// Un dessin d'aura : le croissant de gauche, et celui de droite quand il est différent. Job : celui à qui il est proposé en premier.
public sealed record AuraArt(string Id, string Name, uint Job, string Left, string? Right = null);

// Dessins des auras de proc (dossier TexturesAuras), avec leurs couleurs d'origine ou dans une autre.
public sealed class ProcArt : IDisposable
{
    public static readonly AuraArt[] All =
    {
        new("or", "Lumière dorée", 19, "or"),
        new("ailes_ange", "Ailes d'ange", 19, "ailes_ange"),
        new("epees", "Épées de lumière", 19, "epees"),
        new("energie", "Énergie rouge", 21, "energie"),
        new("lave", "Lave", 21, "lave"),
        new("haches", "Coups de hache", 21, "haches"),
        new("ombre_violette", "Ombre violette", 32, "ombre_violette"),
        new("flammes_noires", "Flammes noires", 32, "flammes_noires"),
        new("eclats", "Éclats de ténèbres", 32, "eclats"),
        new("foudre_bleue", "Foudre bleue", 37, "foudre_bleue"),
        new("poudre", "Étincelles", 37, "poudre"),
        new("pistolame", "Coups de pistolame", 37, "pistolame"),
        new("lys", "Lys", 24, "lys"),
        new("sainte", "Lumière sacrée", 24, "sainte"),
        new("eau_vent", "Eau et vent", 24, "eau_vent"),
        new("ailes", "Ailes de fée", 28, "ailes"),
        new("runes", "Runes", 28, "runes"),
        new("poussiere", "Poussière de fée", 28, "poussiere"),
        new("etoiles", "Étoiles", 33, "etoiles"),
        new("constellation", "Constellation", 33, "constellation"),
        new("soleil_lune", "Soleil et lune", 33, "soleil", "lune_bleue"),
        new("soleil", "Soleil", 33, "soleil"),
        new("lune_bleue", "Lune bleue", 33, "lune_bleue"),
        new("givre_clair", "Givre clair", 40, "givre_clair"),
        new("ether", "Flux d'éther", 40, "ether"),
        new("noulithes", "Noulithes", 40, "noulithes"),
        new("feu_or", "Flammes dorées", 20, "feu_or"),
        new("chakras", "Chakras", 20, "chakras"),
        new("foudre_doree", "Foudre dorée", 20, "foudre_doree"),
        new("feu_bleu", "Souffle du dragon", 22, "feu_bleu"),
        new("oeil_rouge", "Œil rouge", 22, "oeil_rouge"),
        new("eclair_dragon", "Éclair du dragon", 22, "eclair_dragon"),
        new("ombre_rose", "Ombre rose", 30, "ombre_rose"),
        new("suiton", "Suiton", 30, "suiton"),
        new("lames_ombre", "Lames de l'ombre", 30, "lames_ombre"),
        new("sabre", "Coups de sabre", 34, "sabre"),
        new("braises", "Flammes et braises", 34, "braises"),
        new("lune", "Lune", 34, "lune"),
        new("ombre_rouge", "Ombre rouge", 39, "ombre_rouge"),
        new("faux", "Faux", 39, "faux"),
        new("ames", "Âmes errantes", 39, "ames"),
        new("serpents", "Deux serpents", 41, "serpents"),
        new("venin", "Venin", 41, "venin"),
        new("lames", "Coups de lames", 41, "lames"),
        new("cordes", "Cordes et notes", 23, "cordes"),
        new("vent", "Vent", 23, "vent"),
        new("tempete", "Tempête", 23, "tempete"),
        new("aurore", "Aurore", 23, "aurore"),
        new("foudre_turquoise", "Foudre turquoise", 31, "foudre_turquoise"),
        new("surchauffe", "Surchauffe", 31, "surchauffe"),
        new("circuits", "Circuits", 31, "circuits"),
        new("soie", "Rubans de soie", 38, "soie"),
        new("eventail", "Éventail", 38, "eventail"),
        new("pas", "Pas de lumière", 38, "pas"),
        new("feu_givre", "Feu et givre", 25, "feu", "givre"),
        new("feu", "Flammes", 25, "feu"),
        new("givre", "Givre", 25, "givre"),
        new("foudre_violette", "Foudre violette", 25, "foudre_violette"),
        new("runes_tenebres", "Runes de ténèbres", 25, "runes_tenebres"),
        new("feu_vert", "Flammes vertes", 27, "feu_vert"),
        new("phenix", "Phénix", 27, "phenix"),
        new("gemmes", "Trois gemmes", 27, "gemmes"),
        new("feu_foudre", "Feu et foudre", 35, "feu_rouge", "foudre_blanche"),
        new("deux_magies", "Deux magies", 35, "magie_rouge", "magie_blanche"),
        new("rapiere", "Coups de rapière", 35, "sabre", "rapiere_blanche"),
        new("feu_rouge", "Flammes rouges", 35, "feu_rouge"),
        new("foudre_blanche", "Foudre blanche", 35, "foudre_blanche"),
        new("peinture", "Peinture", 42, "peinture_rose", "peinture_bleue"),
        new("peinture_rose", "Peinture rose", 42, "peinture_rose"),
        new("peinture_bleue", "Peinture bleue", 42, "peinture_bleue"),
        new("taches", "Taches de couleur", 42, "taches"),
        new("nuage", "Nuage de couleurs", 42, "nuage"),
        new("muse", "Muse étoilée", 42, "muse"),
    };

    public static AuraArt Of(string id) => All.FirstOrDefault(a => a.Id == id) ?? All[0];

    private sealed class Dyed
    {
        public IDalamudTextureWrap? Texture;
        public DateTime Used;
    }

    private readonly Dictionary<string, (int Width, int Height, byte[] Pixels)?> plain = new();
    private readonly Dictionary<(string File, uint Color), Dyed> dyed = new();

    public ImTextureID? Get(string file, Vector4? color)
    {
        if (color is not { } tint)
            return Plugin.Textures.GetFromManifestResource(typeof(ProcArt).Assembly, $"JolieAuras.TexturesAuras.{file}.png").GetWrapOrDefault()?.Handle;

        var now = DateTime.UtcNow;
        var key = (file, ImGui.ColorConvertFloat4ToU32(tint with { W = 1 }));
        if (!dyed.TryGetValue(key, out var found))
        {
            Sweep(true); // pendant le choix d'une couleur, il s'en crée beaucoup
            dyed[key] = found = new Dyed { Texture = Dye(file, tint) };
        }

        found.Used = now;
        return found.Texture?.Handle;
    }

    // Libère ce qui ne sert plus : autre job, autre couleur, module éteint.
    private DateTime swept;

    public void Sweep(bool force = false)
    {
        var now = DateTime.UtcNow;
        if (dyed.Count == 0 && plain.Count == 0 || !force && (now - swept).TotalSeconds < 5) return;
        swept = now;
        foreach (var old in dyed.Where(d => (now - d.Value.Used).TotalSeconds > 3).Select(d => d.Key).ToList())
        {
            dyed[old].Texture?.Dispose();
            dyed.Remove(old);
        }

        foreach (var file in plain.Keys.Where(f => dyed.Keys.All(d => d.File != f)).ToList()) plain.Remove(file);
    }

    private IDalamudTextureWrap? Dye(string file, Vector4 tint)
    {
        try
        {
            if (!plain.TryGetValue(file, out var image))
            {
                using var stream = typeof(ProcArt).Assembly.GetManifestResourceStream($"JolieAuras.TexturesAuras.{file}.png");
                plain[file] = image = stream == null ? null : ReadPng(stream);
            }

            if (image is not { } picture) return null;
            return Plugin.Textures.CreateFromRaw(RawImageSpecification.Rgba32(picture.Width, picture.Height), Paint(picture.Pixels, tint));
        }
        catch (Exception e)
        {
            Plugin.Log.Warning(e, "Aura d'une autre couleur impossible");
            return null;
        }
    }

    // Autre teinte, même matière : l'éclat reste, et ce qui était presque blanc le reste.
    internal static byte[] Paint(byte[] from, Vector4 tint)
    {
        // Pâleur habituelle du dessin : au-delà, c'est son cœur lumineux.
        double sum = 0, weight = 0;
        for (var i = 0; i < from.Length; i += 4)
        {
            int most = Math.Max(from[i], Math.Max(from[i + 1], from[i + 2])), least = Math.Min(from[i], Math.Min(from[i + 1], from[i + 2]));
            if (most == 0 || from[i + 3] == 0) continue;
            sum += (double)least / most * from[i + 3];
            weight += from[i + 3];
        }

        var usual = Math.Min(0.85f, weight > 0 ? (float)(sum / weight) : 0);
        var to = new byte[from.Length];
        for (var i = 0; i < from.Length; i += 4)
        {
            int most = Math.Max(from[i], Math.Max(from[i + 1], from[i + 2])), least = Math.Min(from[i], Math.Min(from[i + 1], from[i + 2]));
            var white = most == 0 ? 0 : Math.Clamp(((float)least / most - usual) / (1 - usual), 0, 1);
            to[i] = (byte)(most * (tint.X + (1 - tint.X) * white));
            to[i + 1] = (byte)(most * (tint.Y + (1 - tint.Y) * white));
            to[i + 2] = (byte)(most * (tint.Z + (1 - tint.Z) * white));
            to[i + 3] = from[i + 3];
        }

        return to;
    }

    // Lecture de nos propres images seulement : 8 bits, rouge vert bleu et transparence, sans entrelacement.
    internal static (int Width, int Height, byte[] Pixels)? ReadPng(Stream stream)
    {
        using var memory = new MemoryStream();
        stream.CopyTo(memory);
        var file = memory.ToArray();
        int width = 0, height = 0;
        using var packed = new MemoryStream();
        for (var at = 8; at + 12 <= file.Length;)
        {
            var length = BinaryPrimitives.ReadInt32BigEndian(file.AsSpan(at));
            var type = System.Text.Encoding.ASCII.GetString(file, at + 4, 4);
            if (type == "IHDR")
            {
                (width, height) = (BinaryPrimitives.ReadInt32BigEndian(file.AsSpan(at + 8)), BinaryPrimitives.ReadInt32BigEndian(file.AsSpan(at + 12)));
                if (file[at + 16] != 8 || file[at + 17] != 6 || file[at + 20] != 0) return null;
            }
            else if (type == "IDAT") packed.Write(file, at + 8, length);

            at += 12 + length;
        }

        if (width == 0 || height == 0) return null;
        packed.Position = 0;
        using var open = new ZLibStream(packed, CompressionMode.Decompress);
        var row = width * 4;
        var pixels = new byte[row * height];
        for (var y = 0; y < height; y++)
        {
            var filter = open.ReadByte();
            open.ReadExactly(pixels, y * row, row);
            for (var x = 0; x < row; x++)
            {
                var here = y * row + x;
                int left = x >= 4 ? pixels[here - 4] : 0, up = y > 0 ? pixels[here - row] : 0, corner = x >= 4 && y > 0 ? pixels[here - row - 4] : 0;
                pixels[here] += (byte)(filter switch { 1 => left, 2 => up, 3 => (left + up) / 2, 4 => Nearest(left, up, corner), _ => 0 });
            }
        }

        return (width, height, pixels);

        static int Nearest(int left, int up, int corner)
        {
            var guess = left + up - corner;
            int a = Math.Abs(guess - left), b = Math.Abs(guess - up), c = Math.Abs(guess - corner);
            return a <= b && a <= c ? left : b <= c ? up : corner;
        }
    }

    public void Dispose()
    {
        foreach (var texture in dyed.Values) texture.Texture?.Dispose();
        dyed.Clear();
    }
}
