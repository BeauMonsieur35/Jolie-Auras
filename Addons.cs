using FFXIVClientStructs.FFXIV.Client.UI;
using FFXIVClientStructs.FFXIV.Component.GUI;

namespace JolieAuras;

// Éléments de l'interface du jeu retrouvés par leur nom. Le plugin en cherche des dizaines à chaque image :
// la liste du jeu est lue une seule fois, au début du dessin, au lieu d'être parcourue pour chaque nom.
internal static unsafe class Addons
{
    private static readonly Dictionary<ulong, nint> table = new();
    private static readonly HashSet<(string Name, bool Found)> compared = new();
    private static bool ready, off;

    // Au début du dessin.
    public static void Read()
    {
        ready = false;
        var manager = RaptureAtkUnitManager.Instance();
        if (off || manager == null) return;
        table.Clear();
        ref var units = ref manager->AtkUnitManager.AllLoadedUnitsList;
        for (var i = 0; i < Math.Min(units.Count, units.Entries.Length); i++)
        {
            var addon = units.Entries[i].Value;
            // Deux du même nom : le premier, comme le jeu.
            if (addon != null) table.TryAdd(Key(addon->Name), (nint)addon);
        }

        ready = true;
    }

    // À la fin du dessin : la liste ne vaut plus rien.
    public static void Forget() => ready = false;

    public static AtkUnitBase* Find(string name)
    {
        if (!ready) return Ask(name);
        var found = table.GetValueOrDefault(Key(name));
        // La première fois, vérifié auprès du jeu : au moindre désaccord, on revient pour de bon à sa propre recherche.
        if (compared.Add((name, found != 0)) && (nint)Ask(name) != found)
        {
            (off, ready) = (true, false);
            Plugin.Log.Warning($"Liste des fenêtres différente de celle du jeu ({name}) : recherche directe");
            return Ask(name);
        }

        return (AtkUnitBase*)found;
    }

    private static AtkUnitBase* Ask(string name) => (AtkUnitBase*)Plugin.GameGui.GetAddonByName(name).Address;

    // Empreinte d'un nom (FNV-1a) ; ceux du jeu s'arrêtent au premier zéro.
    internal static ulong Key(ReadOnlySpan<byte> name)
    {
        var key = 14695981039346656037UL;
        foreach (var c in name)
        {
            if (c == 0) break;
            key = (key ^ c) * 1099511628211UL;
        }

        return key;
    }

    internal static ulong Key(string name)
    {
        var key = 14695981039346656037UL;
        foreach (var c in name) key = (key ^ (byte)c) * 1099511628211UL;
        return key;
    }
}
