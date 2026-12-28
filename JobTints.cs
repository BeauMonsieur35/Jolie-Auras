using System.Numerics;

namespace JolieAuras;

// Couleur de chaque job, la même dans tous les modules (cadres, journal de combat, journal détaillé). Réglable dans la page Général.
public static class JobTints
{
    internal static Config? Settings;

    // Une ligne par rôle dans les réglages.
    public static readonly (string Role, (string Job, uint Id)[] Jobs)[] Rows =
    {
        ("Tanks", new[] { ("PLD", 19u), ("WAR", 21u), ("DRK", 32u), ("GNB", 37u) }),
        ("Soigneurs", new[] { ("WHM", 24u), ("SCH", 28u), ("AST", 33u), ("SGE", 40u) }),
        ("DPS mêlée", new[] { ("MNK", 20u), ("DRG", 22u), ("NIN", 30u), ("SAM", 34u), ("RPR", 39u), ("VPR", 41u) }),
        ("DPS distance", new[] { ("BRD", 23u), ("MCH", 31u), ("DNC", 38u) }),
        ("DPS magie", new[] { ("BLM", 25u), ("SMN", 27u), ("RDM", 35u), ("PCT", 42u), ("BLU", 36u) }),
    };

    private static readonly Dictionary<string, Vector4> Defaults = new()
    {
        ["PLD"] = Hex(0xA8D2E6), ["WAR"] = Hex(0xCF2621), ["DRK"] = Hex(0xD126CC), ["GNB"] = Hex(0x796D30),
        ["WHM"] = Hex(0xFFF0DC), ["SCH"] = Hex(0x8657FF), ["AST"] = Hex(0xFFE74A), ["SGE"] = Hex(0x80A0F0),
        ["MNK"] = Hex(0xD69C00), ["DRG"] = Hex(0x4164CD), ["NIN"] = Hex(0xAF1964), ["SAM"] = Hex(0xE46D04), ["RPR"] = Hex(0x965A90), ["VPR"] = Hex(0x108210),
        ["BRD"] = Hex(0x91BA5E), ["MCH"] = Hex(0x6EE1D6), ["DNC"] = Hex(0xE2B0AF),
        ["BLM"] = Hex(0xA579D6), ["SMN"] = Hex(0x2D9B78), ["RDM"] = Hex(0xE87B7B), ["PCT"] = Hex(0xFC92E1), ["BLU"] = Hex(0x3366FF),
    };

    // Une classe de base a la couleur de son job.
    private static readonly Dictionary<string, string> Bases = new()
    {
        ["GLA"] = "PLD", ["MRD"] = "WAR", ["CNJ"] = "WHM", ["PGL"] = "MNK", ["LNC"] = "DRG", ["ROG"] = "NIN", ["ARC"] = "BRD", ["THM"] = "BLM", ["ACN"] = "SMN",
    };

    private static readonly Dictionary<uint, string> names = new();

    // D'après l'abréviation anglaise. Nulle : métier de récolte ou d'artisanat, allié sans job.
    public static Vector4? Of(string job)
    {
        job = Bases.GetValueOrDefault(job, job);
        if (!Defaults.TryGetValue(job, out var color)) return null;
        return Settings?.JobColors is { } mine && mine.TryGetValue(job, out var own) ? own : color;
    }

    public static Vector4? Of(uint id)
    {
        if (!names.TryGetValue(id, out var job))
            names[id] = job = Plugin.DataManager.GetExcelSheet<Lumina.Excel.Sheets.ClassJob>(Dalamud.Game.ClientLanguage.English).TryGetRow(id, out var row)
                ? row.Abbreviation.ExtractText().ToUpperInvariant() : string.Empty;
        return Of(job);
    }

    private static Vector4 Hex(uint rgb) => new(((rgb >> 16) & 0xFF) / 255f, ((rgb >> 8) & 0xFF) / 255f, (rgb & 0xFF) / 255f, 1);
}
