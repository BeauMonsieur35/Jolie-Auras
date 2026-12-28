using Dalamud.Game.ClientState.JobGauge.Types;
using Dalamud.Game.ClientState.Objects.Types;

namespace JolieAuras;

// Peinture intelligente (Pictomancien) : une seule icône pour peindre un tableau, puis pour s'en servir.
public enum Canvas { None, Creature, Weapon, Landscape }

public sealed partial class GameData
{
    private const uint HammerTime = 3680;
    private static readonly HashSet<uint> Starstruck = new() { 3681, 4118 };

    // Tableau de cette action : celle qui peint (Picto) ou celle qui s'en sert (Imagi), versions du moment comprises.
    public static Canvas CanvasOf(uint id) => id switch
    {
        34689 or 35347 or (>= 34664 and <= 34667) or (>= 34670 and <= 34673) => Canvas.Creature,
        34690 or 35348 or 34668 or 34674 => Canvas.Weapon,
        34691 or 35349 or 34669 or 34675 => Canvas.Landscape,
        _ => Canvas.None,
    };

    public static bool CanPaint(Entry entry) => entry.Kind == Kind.Cooldown && !entry.IsItem && CanvasOf(entry.Id) != Canvas.None;

    // Étape du moment, en action de base : le jeu choisit ensuite la version (Pompon, Ailes...) selon le niveau. 0 : option éteinte.
    public static uint PaintStep(Entry entry, IBattleChara player)
    {
        if (!entry.AutoPaint || !CanPaint(entry) || player.ClassJob.RowId != 42) return 0;
        var gauge = Plugin.JobGauges.Get<PCTGauge>();
        bool Has(Func<uint, bool> wanted) => player.StatusList.Any(s => wanted(s.StatusId));
        return PaintStep(CanvasOf(entry.Id), gauge.CreatureMotifDrawn, gauge.WeaponMotifDrawn, gauge.LandscapeMotifDrawn, Has(s => s == HammerTime), Has(Starstruck.Contains));
    }

    internal static uint PaintStep(Canvas canvas, bool creature, bool weapon, bool landscape, bool hammer, bool star) => canvas switch
    {
        Canvas.Creature => creature ? 35347u : 34689u,
        // Le marteau sorti passe avant tout : ses trois coups se suivent.
        Canvas.Weapon => hammer ? 34678u : weapon ? 35348u : 34690u,
        // Prisme d'étoiles, donné par Imagi Ciel.
        Canvas.Landscape => star ? 34681u : landscape ? 35349u : 34691u,
        _ => 0,
    };

    internal static bool IsPainting(uint step) => step is 34689 or 34690 or 34691;

    // L'action qui se sert du tableau : c'est elle qui a une recharge.
    internal static uint MuseOf(Canvas canvas) => canvas switch { Canvas.Creature => 35347, Canvas.Weapon => 35348, Canvas.Landscape => 35349, _ => 0 };

    private State ReadPaint(uint step, uint entry, IBattleChara player, IBattleChara? target)
    {
        // Le jeu fait briller l'Imagi, le marteau et le prisme dès qu'ils sont prêts, donc presque tout le temps : pas ici.
        // Seul le combo du marteau brille : après le premier de ses trois coups, tant qu'il en reste.
        var combo = step == 34678 && player.StatusList.Any(s => s.StatusId == HammerTime && (s.Param & 0xFF) is 1 or 2);
        var state = ReadCooldown(step, true, false, player, target) with { Highlighted = combo };
        var muse = MuseOf(CanvasOf(entry));
        if (step == muse || state.Unavailable) return state;
        // Marteau sorti : pas de compteur, seuls ses coups comptent.
        if (step == 34678) return state with { Active = true, Remaining = 0, Duration = 0 };
        // À peindre : le parchemin (Picto Animal, Arme, Paysage), bien différent de l'icône de l'Imagi.
        if (IsPainting(step) && data.GetExcelSheet<Lumina.Excel.Sheets.Action>().TryGetRow(step, out var motif)) state = state with { IconId = motif.Icon };
        return WithMuse(state, ReadCooldown(muse, false, false, player, target), IsPainting(step), Plugin.Condition[Dalamud.Game.ClientState.Conditions.ConditionFlag.InCombat]);
    }

    // Autre chose à faire que l'Imagi (peindre, prisme) : l'icône reste claire, comme un bouton disponible,
    // avec le compteur de l'Imagi par-dessus. Sans durée, pas de balayage sombre.
    internal static State WithMuse(State state, State muse, bool painting, bool inCombat)
    {
        state = state with { Active = true, Remaining = muse.Remaining, Duration = 0 };
        // Peindre est instantané hors combat : l'icône brille. En combat il y a une incantation : jamais.
        return painting ? state with { Highlighted = !inCombat, HasCharges = muse.HasCharges, Charges = muse.Charges } : state;
    }
}
