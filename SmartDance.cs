using Dalamud.Game.ClientState.Objects.Types;
using FFXIVClientStructs.FFXIV.Client.Game;

namespace JolieAuras;

// Smart Dancing (Danseur) : l'icône de la danse montre le pas à faire, puis le final. Les autres icônes gardent alors leur action.
public sealed partial class GameData
{
    private const uint StandardStep = 15997, TechnicalStep = 15998;

    // Dernière lecture d'une icône Smart Dancing, pour chaque danse : sans elle, les autres icônes montrent les pas comme le jeu.
    private readonly Dictionary<uint, long> smartDanceAt = new();

    internal static bool IsDanceMove(uint id) => id is >= 15999 and <= 16002;

    // Le pas n'est sur aucune barre : il remplace une action monocible et sa version de zone (description du jeu). Leur touche, connue avant même la danse.
    public string DanceKey(uint move)
    {
        var (single, area) = move switch { 15999 => (15989u, 15993u), 16000 => (15990u, 15994u), 16001 => (15991u, 15995u), _ => (15992u, 15996u) };
        foreach (var id in new[] { single, area, move })
            if (Keybinds.Of(id, this) is { Length: > 0 } key) return key;
        return string.Empty;
    }

    public static bool CanDance(Entry entry) => entry.Kind == Kind.Cooldown && !entry.IsItem && (entry.Id is StandardStep or TechnicalStep || entry.Alternate is StandardStep or TechnicalStep);

    // Danse en cours : Pas classique (effet 1818) ou Pas technique (1819), 0 sinon.
    private static uint DanceOf(IBattleChara player)
    {
        if (player.ClassJob.RowId != 38) return 0;
        foreach (var status in player.StatusList)
            if (status.StatusId is 1818 or 1819) return status.StatusId == 1818 ? StandardStep : TechnicalStep;
        return 0;
    }

    // Ce que montre l'icône pendant sa danse : le prochain pas, puis le final une fois tous les pas faits. Nul : pas sa danse.
    private unsafe State? ReadDance(Entry entry, IBattleChara player, IBattleChara? target)
    {
        if (!entry.SmartDance || !CanDance(entry) || player.ClassJob.RowId != 38) return null;
        foreach (var id in new[] { entry.Id, entry.Alternate })
            if (id is StandardStep or TechnicalStep) smartDanceAt[id] = Environment.TickCount64;
        var dance = DanceOf(player);
        if (dance == 0 || (entry.Id != dance && entry.Alternate != dance)) return null;
        var gauges = JobGaugeManager.Instance();
        var step = gauges == null ? 0u : (uint)gauges->Dancer.CurrentStep;
        // Le jeu transforme lui-même la danse en son final.
        if (step is 0 or > 4) return ReadCooldown(dance, false, false, player, target) with { Highlighted = true };
        return ReadCooldown(15998 + step, false, false, player, target) with { Highlighted = true };
    }

    // Une icône Smart Dancing s'occupe de la danse en cours.
    private bool DanceTaken(IBattleChara player) =>
        smartDanceAt.Count > 0 && DanceOf(player) is > 0 and var dance && Environment.TickCount64 - smartDanceAt.GetValueOrDefault(dance, -10_000) < 500;
}
