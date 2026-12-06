using Dalamud.Bindings.ImGui;
using Dalamud.Interface.GameFonts;
using Dalamud.Interface.ManagedFontAtlas;

namespace JolieAuras;

// Polices du jeu, à la taille demandée par chaque groupe.
public sealed class Fonts : IDisposable
{
    private readonly Dictionary<(GameFontFamily Family, int Size), IFontHandle> handles = new();

    public IDisposable Push(GameFontFamily family, float size)
    {
        var key = (family, Math.Max(8, (int)MathF.Round(size)));
        if (!handles.TryGetValue(key, out var handle))
        {
            // Pendant qu'on fait glisser un curseur, on réutilise une police déjà prête.
            var close = handles.Where(h => h.Key.Family == family)
                .OrderBy(h => Math.Abs(h.Key.Size - key.Item2))
                .Select(h => h.Value)
                .FirstOrDefault();
            if (close != null && ImGui.IsMouseDown(ImGuiMouseButton.Left)) return close.Push();

            handle = Plugin.PluginInterface.UiBuilder.FontAtlas.NewGameFontHandle(new GameFontStyle(family, key.Item2));
            handles[key] = handle;
        }

        return handle.Push();
    }

    public void Dispose()
    {
        foreach (var handle in handles.Values) handle.Dispose();
        handles.Clear();
    }
}
