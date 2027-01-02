using System.Numerics;
using Dalamud.Plugin.Ipc;

namespace JolieAuras;

// Le journal se règle aussi dans Jolie-UI, par-dessus nos réglages : il lit nos valeurs pour partir des mêmes, et nous fait dessiner l'aperçu dans sa fenêtre.
internal sealed class JournalLink : IDisposable
{
    private readonly ICallGateProvider<string> asked = Plugin.PluginInterface.GetIpcProvider<string>("JolieAuras.Journal");
    private readonly ICallGateProvider<Vector2, Vector2, bool, bool> sampled = Plugin.PluginInterface.GetIpcProvider<Vector2, Vector2, bool, bool>("JolieAuras.Journal.Sample");

    public JournalLink(Func<Overlay> display)
    {
        asked.RegisterFunc(() => display().SayJournal());
        sampled.RegisterFunc((min, max, detail) =>
        {
            display().SampleJournal(min, max, detail);
            return true;
        });
    }

    public void Dispose()
    {
        asked.UnregisterFunc();
        sampled.UnregisterFunc();
    }
}
