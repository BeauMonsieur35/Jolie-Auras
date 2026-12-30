using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Windowing;

namespace JolieAuras;

// Échap ferme la fenêtre active, sans ouvrir le menu du jeu. C'est Dalamud qui s'en charge : il ne connaît que ses propres fenêtres,
// alors chacune des nôtres a une doublure du même nom, qui se dessine dedans sans rien montrer.
internal static class Escape
{
    private sealed class Double : Dalamud.Interface.Windowing.Window
    {
        public Action Close = () => { };
        public bool Seen, Popup;

        public Double(string id) : base(id, ImGuiWindowFlags.NoDecoration)
        {
            RespectCloseHotkey = true;
            DisableWindowSounds = DisableFadeInFadeOut = true;
            AllowPinning = AllowClickthrough = AllowBackgroundBlur = InhibitAtkCollision = false;
        }

        // Avant qu'Échap soit lu : un petit menu ouvert se ferme en premier.
        public override void Draw() => Popup = IsFocused && ImGui.IsPopupOpen(string.Empty, ImGuiPopupFlags.AnyPopup);
    }

    private static readonly WindowSystem System = new(typeof(Escape).Namespace);
    private static readonly Dictionary<string, Double> Known = new();
    private static long ignored; // Échap vient de fermer un petit menu

    // À appeler quand une fenêtre est dessinée. id : « ### » et la suite de son nom.
    public static void Watch(string id, Action close)
    {
        if (!Known.TryGetValue(id, out var window))
        {
            Known[id] = window = new Double(id);
            System.AddWindow(window);
        }

        (window.Seen, window.Close) = (true, close);
    }

    // À la fin du dessin, une fois toutes les fenêtres faites.
    public static void Draw()
    {
        // Une fenêtre absente à cette image n'a pas de doublure : elle apparaîtrait vide.
        foreach (var window in Known.Values) window.IsOpen = window.Seen;
        System.Draw();
        foreach (var window in Known.Values)
        {
            var closed = window.Seen && !window.IsOpen;
            window.Seen = false;
            if (!closed) continue;
            window.IsOpen = true;
            if (Environment.TickCount64 < ignored) continue;
            if (!window.Popup) { window.Close(); continue; }
            ignored = Environment.TickCount64 + 200;
            ImGuiP.ClosePopupToLevel(0, true);
        }
    }
}
