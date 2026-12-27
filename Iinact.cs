using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;

namespace JolieAuras;

// Aide à l'installation d'IINACT, qui donne ses chiffres au journal de combat.
// Un plugin ne peut pas en installer un autre : on copie l'adresse de son dépôt et on ouvre les bonnes fenêtres de Dalamud.
internal static class Iinact
{
    private const string Name = "IINACT";
    private const string Repo = "https://raw.githubusercontent.com/marzent/IINACT/main/repo.json"; // adresse donnée par son auteur (iinact.com)

    private static DateTime nextCheck;
    private static bool installed, loaded, copied;

    // État de la connexion, avec à côté ce qu'il faut pour installer ou activer IINACT quand il manque.
    public static void Draw(string status)
    {
        if (DateTime.UtcNow >= nextCheck)
        {
            nextCheck = DateTime.UtcNow.AddSeconds(2);
            var found = Plugin.PluginInterface.InstalledPlugins.Where(p => p.InternalName == Name).ToList();
            installed = found.Count > 0;
            loaded = found.Any(p => p.IsLoaded);
        }

        if (loaded) { copied = false; Ui.Note(status); return; }

        ImGui.AlignTextToFramePadding();
        ImGui.TextColored(Ui.Muted, installed ? "IINACT est désactivé" : "IINACT n'est pas installé");
        ImGui.SameLine(0, ImGui.GetFontSize());
        if (installed)
        {
            if (Ui.GoldButton("Ouvrir les plugins##iinact")) Plugin.PluginInterface.OpenPluginInstallerTo(PluginInstallerOpenKind.InstalledPlugins, Name);
            return;
        }

        if (Ui.GoldButton("1. Copier son adresse##iinact"))
        {
            ImGui.SetClipboardText(Repo);
            Plugin.PluginInterface.OpenDalamudSettingsTo(SettingsOpenKind.Experimental, string.Empty);
            copied = true;
        }

        ImGui.SameLine();
        if (Ui.GoldButton("2. Télécharger IINACT##iinact")) Plugin.PluginInterface.OpenPluginInstallerTo(PluginInstallerOpenKind.AllPlugins, Name);
        if (copied) Ui.Note("Adresse copiée. Colle-la (Ctrl+V) dans les dépôts de plugins personnalisés, clique sur +, enregistre, puis clique sur le bouton 2.");
    }
}
