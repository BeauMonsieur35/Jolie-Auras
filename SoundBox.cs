using System.IO;
using System.Runtime.InteropServices;
using Dalamud.Game.Config;
using TerraFX.Interop.Windows;
using static TerraFX.Interop.Windows.Windows;

namespace JolieAuras;

// Sons du dossier « Sons » (mp3, wav, ogg, m4a, flac) : décodés par Windows, puis joués hors du fil du jeu.
public static unsafe class SoundBox
{
    private static readonly string[] Kinds = { ".mp3", ".wav", ".ogg", ".m4a", ".flac", ".wma" };
    private const double Longest = 20; // secondes gardées d'un fichier
    private static string[] files = Array.Empty<string>();
    private static DateTime nextLook;
    private static volatile bool closing;
    private static int playing;
    private static string lastName = string.Empty;

    public static string Folder => Path.Combine(Plugin.PluginInterface.GetPluginConfigDirectory(), "Sons");

    public static void Start()
    {
        closing = false;
        try { Directory.CreateDirectory(Folder); }
        catch (Exception e) { Plugin.Log.Warning(e, "Dossier des sons impossible à créer"); }
    }

    // Dossier sans aucun son : on y met ceux fournis avec le plugin. Un dossier déjà garni n'est jamais touché.
    public static void Fill()
    {
        const string prefix = "JolieAuras.Sons.";
        try
        {
            nextLook = default;
            if (Files().Length > 0) return;
            var assembly = typeof(SoundBox).Assembly;
            foreach (var name in assembly.GetManifestResourceNames().Where(n => n.StartsWith(prefix, StringComparison.Ordinal)))
            {
                using var from = assembly.GetManifestResourceStream(name)!;
                using var to = File.Create(Path.Combine(Folder, name[prefix.Length..]));
                from.CopyTo(to);
            }
        }
        catch (Exception e) { Plugin.Log.Warning(e, "Sons fournis impossibles à copier"); }
        nextLook = default;
    }

    // Déchargement : le son en cours s'arrête tout de suite.
    public static void Stop()
    {
        closing = true;
        for (var i = 0; i < 100 && Volatile.Read(ref playing) > 0; i++) Thread.Sleep(10);
    }

    public static string[] Files()
    {
        if (DateTime.UtcNow < nextLook) return files;
        nextLook = DateTime.UtcNow.AddSeconds(1);
        try { files = Directory.GetFiles(Folder).Where(f => Kinds.Contains(Path.GetExtension(f).ToLowerInvariant())).Select(f => Path.GetFileName(f)!)
            .OrderBy(f => int.TryParse(Path.GetFileNameWithoutExtension(f), out var n) ? n : int.MaxValue).ThenBy(f => f).ToArray(); }
        catch { files = Array.Empty<string>(); }
        return files;
    }

    // Volume principal du jeu, de 0 à 1 ; 0 s'il est coupé.
    public static float GameVolume() =>
        Plugin.GameConfig.TryGet(SystemConfigOption.IsSndMaster, out uint off) && off != 0 ? 0
        : Plugin.GameConfig.TryGet(SystemConfigOption.SoundMaster, out uint value) ? Math.Min(value, 100u) / 100f : 1;

    // name vide : un son au hasard. volume : part du volume du jeu, en pour cent.
    public static void Play(string name, int volume)
    {
        var all = Files();
        var loud = GameVolume() * Math.Clamp(volume, 0, 100) / 100f;
        if (all.Length == 0 || loud <= 0 || closing || Volatile.Read(ref playing) >= 3) return;
        if (!all.Contains(name))
        {
            // Au hasard, mais jamais deux fois de suite le même.
            var others = all.Length > 1 ? all.Where(f => f != lastName).ToArray() : all;
            name = others[Random.Shared.Next(others.Length)];
        }

        lastName = name;
        var path = Path.Combine(Folder, name);
        Interlocked.Increment(ref playing);
        new Thread(() =>
        {
            try
            {
                var (data, rate, channels) = Decode(path);
                Send(data, rate, channels, loud);
            }
            catch (Exception e) { Plugin.Log.Warning(e, $"Son illisible : {Path.GetFileName(path)}"); }
            finally { Interlocked.Decrement(ref playing); }
        }) { IsBackground = true, Name = "JolieAuras son" }.Start();
    }

    // Son entier en 16 bits.
    public static (byte[] Data, uint Rate, uint Channels) Decode(string path)
    {
        const uint first = 0xFFFFFFFD; // premier flux audio
        ThrowIfFailed(CoInitializeEx(null, 0));
        IMFSourceReader* reader = null;
        IMFMediaType* wanted = null, real = null;
        var started = false;
        try
        {
            ThrowIfFailed(MFStartup(0x00020070, 0));
            started = true;
            fixed (char* url = path) ThrowIfFailed(MFCreateSourceReaderFromURL(url, null, &reader));
            ThrowIfFailed(MFCreateMediaType(&wanted));
            Guid major = new("73647561-0000-0010-8000-00AA00389B71"), pcm = new("00000001-0000-0010-8000-00AA00389B71");
            Guid majorKey = new("48eba18e-f8c9-4687-bf11-0a74c9f96a8f"), subKey = new("f7e34c9a-42e8-4714-b74b-cb29d72c35e5");
            Guid bitsKey = new("f2deb57f-40fa-4764-aa33-ed4f2d1ff669"), rateKey = new("5faeeae7-0290-4c31-9e8a-c534f68d9dba"), channelsKey = new("37e48bf5-645e-4c5b-89de-ada9e29b696a");
            ThrowIfFailed(wanted->SetGUID(&majorKey, &major));
            ThrowIfFailed(wanted->SetGUID(&subKey, &pcm));
            ThrowIfFailed(wanted->SetUINT32(&bitsKey, 16));
            ThrowIfFailed(reader->SetCurrentMediaType(first, null, wanted));
            ThrowIfFailed(reader->GetCurrentMediaType(first, &real));
            uint rate, channels;
            ThrowIfFailed(real->GetUINT32(&rateKey, &rate));
            ThrowIfFailed(real->GetUINT32(&channelsKey, &channels));

            using var all = new MemoryStream();
            while (all.Length < Longest * rate * channels * 2 && !closing)
            {
                uint flags;
                IMFSample* sample = null;
                ThrowIfFailed(reader->ReadSample(first, 0, null, &flags, null, &sample));
                if (sample != null)
                {
                    IMFMediaBuffer* buffer = null;
                    try
                    {
                        ThrowIfFailed(sample->ConvertToContiguousBuffer(&buffer));
                        byte* bytes;
                        uint length;
                        ThrowIfFailed(buffer->Lock(&bytes, null, &length));
                        all.Write(new ReadOnlySpan<byte>(bytes, (int)length));
                        buffer->Unlock();
                    }
                    finally
                    {
                        if (buffer != null) buffer->Release();
                        sample->Release();
                    }
                }

                if ((flags & 3) != 0) break; // erreur ou fin du fichier
            }

            return (all.ToArray(), rate, channels);
        }
        finally
        {
            if (real != null) real->Release();
            if (wanted != null) wanted->Release();
            if (reader != null) reader->Release();
            if (started) MFShutdown();
            CoUninitialize();
        }
    }

    private static void Send(byte[] data, uint rate, uint channels, float volume)
    {
        if (data.Length == 0) return;
        foreach (ref var value in MemoryMarshal.Cast<byte, short>(data.AsSpan())) value = (short)(value * volume);
        var format = new Format { Tag = 1, Channels = (ushort)channels, Rate = rate, Bytes = rate * channels * 2, Block = (ushort)(channels * 2), Bits = 16 };
        nint device;
        if (waveOutOpen(&device, 0xFFFFFFFF, &format, 0, 0, 0) != 0) return;
        fixed (byte* start = data)
        {
            var head = new Header { Data = start, Length = (uint)data.Length };
            if (waveOutPrepareHeader(device, &head, (uint)sizeof(Header)) == 0)
            {
                if (waveOutWrite(device, &head, (uint)sizeof(Header)) == 0)
                    while ((Volatile.Read(ref head.Flags) & 1) == 0)
                    {
                        if (closing) waveOutReset(device);
                        Thread.Sleep(15);
                    }

                waveOutUnprepareHeader(device, &head, (uint)sizeof(Header));
            }
        }

        waveOutClose(device);
    }

    [StructLayout(LayoutKind.Sequential, Pack = 2)]
    private struct Format { public ushort Tag, Channels; public uint Rate, Bytes; public ushort Block, Bits, Extra; }

    [StructLayout(LayoutKind.Sequential)]
    private struct Header { public byte* Data; public uint Length, Recorded; public nint User; public uint Flags, Loops; public nint Next, Reserved; }

    [DllImport("winmm.dll")] private static extern uint waveOutOpen(nint* device, uint id, Format* format, nint callback, nint instance, uint flags);
    [DllImport("winmm.dll")] private static extern uint waveOutPrepareHeader(nint device, Header* header, uint size);
    [DllImport("winmm.dll")] private static extern uint waveOutWrite(nint device, Header* header, uint size);
    [DllImport("winmm.dll")] private static extern uint waveOutUnprepareHeader(nint device, Header* header, uint size);
    [DllImport("winmm.dll")] private static extern uint waveOutReset(nint device);
    [DllImport("winmm.dll")] private static extern uint waveOutClose(nint device);
}
