using System.Buffers.Binary;
using System.IO.Compression;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Textures;
using Dalamud.Interface.Textures.TextureWraps;

namespace JolieAuras;

// La texture choisie, fondue dans un coup de pinceau : ses bords et ses fibres restent, son motif passe dessus.
// Chaque mélange est préparé une fois, à part ; en attendant, la peinture est nue. Commun à Jolie-UI et à Jolie-Auras.
internal static class Weave
{
    private sealed class Made { public required Task<(int Wide, int High, byte[] Pixels)?> Work; public IDalamudTextureWrap? Image; }

    private static readonly Dictionary<ImTextureID, string> names = new(); // image de texture : où la lire
    private static readonly Dictionary<(string Paint, string Cloth), Made> made = new();

    // À chaque lecture d'une texture : ressource du plugin ou fichier.
    public static IDalamudTextureWrap? Know(IDalamudTextureWrap? image, string source)
    {
        if (image == null) return null;
        if (names.Count > 400) names.Clear();
        names[image.Handle] = source;
        return image;
    }

    public static ImTextureID? Get(string paint, ImTextureID cloth)
    {
        if (!names.TryGetValue(cloth, out var source)) return null;
        if (!made.TryGetValue((paint, source), out var one))
            made[(paint, source)] = one = new Made { Work = Task.Run(() => Mix(paint, source)) };
        if (one.Image == null && one.Work is { IsCompletedSuccessfully: true, Result: { } done })
            one.Image = Plugin.Textures.CreateFromRaw(RawImageSpecification.Rgba32(done.Wide, done.High), done.Pixels, "Peinture");
        return one.Image?.Handle;
    }

    public static void Stop()
    {
        foreach (var one in made.Values) one.Image?.Dispose();
        made.Clear();
        names.Clear();
    }

    private static (int, int, byte[])? Mix(string paint, string source)
    {
        try
        {
            if (Read($"Encre.{paint}.png") is not { } under || Read(source) is not { } cloth) return null;
            return (under.Wide, under.High, Blend(under, cloth));
        }
        catch (Exception e)
        {
            Plugin.Log.Warning(e, $"Texture {source} non posée sur la peinture");
            return null;
        }
    }

    // L'image de peinture compte onze parts carrées : la texture entière en couvre huit, et repart à l'envers pour ne pas montrer de raccord.
    internal static byte[] Blend((int Wide, int High, byte[] Pixels) under, (int Wide, int High, byte[] Pixels) cloth)
    {
        var (to, part) = ((byte[])under.Pixels.Clone(), under.Wide / 11f);
        // Les tons clairs de la texture deviennent la couleur pleine : la barre ne s'assombrit pas.
        var tones = new int[256];
        for (var i = 0; i < cloth.Pixels.Length; i += 4) tones[Tone(cloth.Pixels, i)]++;
        var (white, left) = (255, cloth.Pixels.Length / 4 / 10);
        while (white > 60 && (left -= tones[white]) > 0) white--;

        var (across, down) = (cloth.Wide / (part * 8), cloth.High / (float)under.High);
        for (var y = 0; y < under.High; y++)
            for (var x = 0; x < under.Wide; x++)
            {
                var at = (y * under.Wide + x) * 4;
                if (to[at + 3] == 0) continue;
                // Moyenne de ce que couvre ce point : net en grand, sans grésillement en petit.
                float sum = 0;
                var (x0, y0) = ((x - part + under.Wide) * across, y * down);
                var (nx, ny) = (Math.Max(1, (int)MathF.Round(across)), Math.Max(1, (int)MathF.Round(down)));
                for (var j = 0; j < ny; j++)
                    for (var i = 0; i < nx; i++)
                    {
                        var turn = (int)(x0 + i) % (cloth.Wide * 2);
                        sum += Tone(cloth.Pixels, (Math.Min(cloth.High - 1, (int)y0 + j) * cloth.Wide + (turn < cloth.Wide ? turn : cloth.Wide * 2 - 1 - turn)) * 4);
                    }

                var shade = MathF.Min(1.06f, sum / (nx * ny) / white);
                for (var c = 0; c < 3; c++) to[at + c] = (byte)MathF.Min(255, (255 - (255 - to[at + c]) * 0.55f) * shade);
            }

        return to;

        // Une texture à trous laisse voir un ton plus sombre.
        static int Tone(byte[] from, int i) => (int)((0.299f * from[i] + 0.587f * from[i + 1] + 0.114f * from[i + 2]) * (0.45f + 0.55f * from[i + 3] / 255f));
    }

    private static (int Wide, int High, byte[] Pixels)? Read(string source)
    {
        using Stream? stream = Path.IsPathRooted(source) ? File.OpenRead(source) : typeof(Weave).Assembly.GetManifestResourceStream(source);
        return stream == null ? null : Png(stream);
    }

    // PNG de 8 bits par couleur, sans entrelacement : gris, rouge vert bleu, avec ou sans transparence, ou palette.
    private static (int, int, byte[])? Png(Stream stream)
    {
        using var memory = new MemoryStream();
        stream.CopyTo(memory);
        var file = memory.ToArray();
        int wide = 0, high = 0, kind = 0;
        byte[] inks = [], clear = [];
        using var packed = new MemoryStream();
        for (var at = 8; at + 12 <= file.Length;)
        {
            var length = BinaryPrimitives.ReadInt32BigEndian(file.AsSpan(at));
            if (length < 0 || at + 12 + length > file.Length) return null;
            switch (System.Text.Encoding.ASCII.GetString(file, at + 4, 4))
            {
                case "IHDR":
                    (wide, high, kind) = (BinaryPrimitives.ReadInt32BigEndian(file.AsSpan(at + 8)), BinaryPrimitives.ReadInt32BigEndian(file.AsSpan(at + 12)), file[at + 17]);
                    if (file[at + 16] != 8 || file[at + 20] != 0) return null;
                    break;
                case "PLTE": inks = file.AsSpan(at + 8, length).ToArray(); break;
                case "tRNS": clear = file.AsSpan(at + 8, length).ToArray(); break;
                case "IDAT": packed.Write(file, at + 8, length); break;
            }

            at += 12 + length;
        }

        var step = kind switch { 0 or 3 => 1, 2 => 3, 4 => 2, 6 => 4, _ => 0 };
        if (step == 0 || wide is <= 0 or > 4096 || high is <= 0 or > 4096) return null;
        packed.Position = 0;
        using var open = new ZLibStream(packed, CompressionMode.Decompress);
        var row = wide * step;
        var raw = new byte[row * high];
        for (var y = 0; y < high; y++)
        {
            var filter = open.ReadByte();
            open.ReadExactly(raw, y * row, row);
            for (var x = 0; x < row; x++)
            {
                var here = y * row + x;
                int before = x >= step ? raw[here - step] : 0, up = y > 0 ? raw[here - row] : 0, corner = x >= step && y > 0 ? raw[here - row - step] : 0;
                raw[here] += (byte)(filter switch { 1 => before, 2 => up, 3 => (before + up) / 2, 4 => Nearest(before, up, corner), _ => 0 });
            }
        }

        if (step == 4) return (wide, high, raw);
        var pixels = new byte[wide * high * 4];
        for (var i = 0; i < wide * high; i++)
        {
            var from = i * step;
            (pixels[i * 4], pixels[i * 4 + 1], pixels[i * 4 + 2], pixels[i * 4 + 3]) = kind switch
            {
                2 => (raw[from], raw[from + 1], raw[from + 2], (byte)255),
                3 => raw[from] * 3 + 2 < inks.Length ? (inks[raw[from] * 3], inks[raw[from] * 3 + 1], inks[raw[from] * 3 + 2], raw[from] < clear.Length ? clear[raw[from]] : (byte)255) : default,
                _ => (raw[from], raw[from], raw[from], step == 2 ? raw[from + 1] : (byte)255),
            };
        }

        return (wide, high, pixels);

        static int Nearest(int left, int up, int corner)
        {
            var guess = left + up - corner;
            int a = Math.Abs(guess - left), b = Math.Abs(guess - up), c = Math.Abs(guess - corner);
            return a <= b && a <= c ? left : b <= c ? up : corner;
        }
    }
}
