namespace JolieAuras;

public enum CdKind { Offense, Defense, Utility, Custom }

// Une recharge suivie pour le groupe. Next : versions améliorées et leur niveau. Same : autres actions qui comptent comme une utilisation.
public sealed record CdInfo(uint Id, CdKind Kind, int Effect, bool On = true)
{
    public (int Level, uint Id)[] Next { get; init; } = Array.Empty<(int, uint)>();
    public uint[] Same { get; init; } = Array.Empty<uint>();

    // Version de l'action à ce niveau.
    public uint At(int level)
    {
        var id = Id;
        foreach (var (from, next) in Next)
            if (level >= from) id = next;
        return id;
    }

    public bool Matches(uint action) => action == Id || Next.Any(n => n.Id == action) || Same.Contains(action);
}

// Recharges proposées au départ pour chaque job (liste comparée à celle de DelvUI et aux descriptions du jeu).
public static class CooldownList
{
    private const CdKind O = CdKind.Offense, D = CdKind.Defense, U = CdKind.Utility;

    private static readonly CdInfo[] Tank =
    {
        new(7535, D, 10), new(7531, D, 20), new(7548, U, 6, false), new(7533, U, 0, false), new(7537, U, 0, false),
    };

    private static readonly CdInfo[] Healer = { new(7561, U, 0, false), new(7562, U, 21, false), new(7571, U, 0, false) };
    private static readonly CdInfo[] Melee = { new(7549, D, 10), new(7541, D, 0, false), new(7542, D, 20, false), new(7548, U, 6, false) };
    private static readonly CdInfo[] Ranged = { new(7541, D, 0, false), new(7548, U, 6, false) };
    private static readonly CdInfo[] Caster = { new(7560, D, 10), new(7561, U, 0, false), new(7562, U, 21, false) };

    // Final technique (selon le nombre de pas) : la recharge part au Pas technique, l'effet au Final.
    public static readonly uint[] TechnicalFinish = { 16004, 16193, 16194, 16195, 16196 };
    public const uint TechnicalStep = 15998;

    private static readonly Dictionary<uint, CdInfo[]> own = new()
    {
        [19] = new CdInfo[] // Paladin
        {
            new(20, O, 20), new(7383, O, 30, false) { Next = new[] { (96, 36921u) } },
            new(3540, D, 30), new(7385, D, 18), new(17, D, 15) { Next = new[] { (92, 36920u) } }, new(22, D, 10), new(27, D, 12, false), new(30, D, 10),
        },
        [21] = new CdInfo[] // Guerrier
        {
            new(38, O, 15) { Next = new[] { (70, 7389u) } }, new(52, O, 0, false),
            new(7388, D, 30), new(44, D, 15) { Next = new[] { (92, 36923u) } }, new(40, D, 10), new(3551, D, 8) { Next = new[] { (82, 25751u) }, Same = new[] { 16464u } }, new(3552, D, 0, false), new(43, D, 10),
        },
        [32] = new CdInfo[] // Chevalier noir
        {
            new(3625, O, 15) { Next = new[] { (68, 7390u) } }, new(16472, O, 22),
            new(16471, D, 15), new(3636, D, 15) { Next = new[] { (92, 36927u) } }, new(3634, D, 10), new(25754, D, 10), new(3638, D, 10),
        },
        [37] = new CdInfo[] // Pistosabreur
        {
            new(16138, O, 20), new(16164, O, 0, false),
            new(16160, D, 15), new(16148, D, 15) { Next = new[] { (92, 36935u) } }, new(16140, D, 20), new(16161, D, 7) { Next = new[] { (82, 25758u) } }, new(16151, D, 18, false), new(16152, D, 10),
        },
        [24] = new CdInfo[] // Mage blanc
        {
            new(136, O, 15), new(16536, D, 20), new(3569, D, 24), new(25862, D, 20), new(140, D, 0), new(25861, D, 8), new(3570, D, 0), new(7433, D, 10, false), new(3571, D, 0, false), new(7432, D, 15, false),
        },
        [28] = new CdInfo[] // Érudit
        {
            new(7436, O, 20), new(25868, D, 20), new(16538, D, 20) { Same = new[] { 805u } }, new(188, D, 15), new(3585, D, 0), new(25867, D, 10), new(37014, D, 20),
            new(16545, D, 22), new(16537, D, 21, false) { Same = new[] { 803u } }, new(7434, D, 0, false), new(16542, D, 15, false), new(3587, D, 30, false),
        },
        [33] = new CdInfo[] // Astromancien
        {
            new(16552, O, 20), new(3606, O, 15, false), new(16559, D, 20), new(3613, D, 18), new(16553, D, 15), new(7439, D, 20), new(25874, D, 15), new(25873, D, 8), new(16557, D, 10, false), new(3612, D, 20, false), new(16556, D, 30, false), new(3614, D, 0, false),
        },
        [40] = new CdInfo[] // Sage
        {
            new(24298, D, 15), new(24310, D, 20), new(24311, D, 15), new(24288, D, 15) { Next = new[] { (60, 24302u) } }, new(24318, D, 0), new(24305, D, 15), new(24303, D, 15), new(24317, D, 10), new(37035, D, 20), new(24300, D, 30, false), new(24294, D, 15, false),
        },
        [20] = new CdInfo[] { new(7396, O, 20), new(7395, O, 20), new(25766, O, 15, false), new(65, D, 15), new(7394, D, 10) }, // Moine
        [22] = new CdInfo[] { new(3557, O, 20), new(85, O, 20), new(3555, O, 20, false) }, // Chevalier dragon
        [30] = new CdInfo[] // Ninja
        {
            new(2248, O, 20) { Next = new[] { (66, 36957u) } }, new(2258, O, 15) { Next = new[] { (92, 36958u) } }, new(16493, O, 30, false), new(7403, O, 6, false), new(2241, D, 20),
        },
        [34] = new CdInfo[] { new(16482, O, 0), new(7499, O, 20), new(16481, O, 0, false) }, // Samouraï
        [39] = new CdInfo[] { new(24405, O, 20), new(24393, O, 0, false), new(24404, D, 5) }, // Faucheur
        [41] = new CdInfo[] { new(34647, O, 0) }, // Rôdeur vipère
        [23] = new CdInfo[] { new(118, O, 20), new(25785, O, 20), new(101, O, 20), new(107, O, 0, false), new(7405, D, 15), new(7408, D, 15) }, // Barde
        [31] = new CdInfo[] { new(2878, O, 10), new(7414, O, 0), new(16889, D, 15), new(2887, D, 10) }, // Machiniste
        [38] = new CdInfo[] { new(TechnicalStep, O, 20) { Same = TechnicalFinish }, new(16011, O, 20), new(16013, O, 0, false), new(16012, D, 15), new(16015, D, 0), new(16014, D, 15, false) }, // Danseur
        [25] = new CdInfo[] { new(3573, O, 20), new(158, O, 0), new(7421, O, 15, false), new(25796, O, 0, false), new(157, D, 20) }, // Mage noir
        [27] = new CdInfo[] { new(25801, O, 20), new(25799, D, 30), new(36997, D, 0, false) }, // Invocateur
        [35] = new CdInfo[] { new(7520, O, 20), new(7521, O, 0), new(25857, D, 10) }, // Mage rouge
        [42] = new CdInfo[] { new(35349, O, 20) { Same = new[] { 34675u } }, new(34685, D, 10) }, // Pictomancien
    };

    // Les classes de départ utilisent la liste de leur job.
    private static uint JobOf(uint id) => id switch { 1 => 19, 2 => 20, 3 => 21, 4 => 22, 5 => 23, 6 => 24, 7 => 25, 26 => 27, 29 => 30, _ => id };

    private static readonly Dictionary<uint, CdInfo[]> all = new();

    public static IReadOnlyList<CdInfo> Of(uint job)
    {
        job = JobOf(job);
        if (all.TryGetValue(job, out var known)) return known;
        if (!own.TryGetValue(job, out var mine)) return Array.Empty<CdInfo>();
        var role = job switch
        {
            19 or 21 or 32 or 37 => Tank,
            24 or 28 or 33 or 40 => Healer,
            20 or 22 or 30 or 34 or 39 or 41 => Melee,
            23 or 31 or 38 => Ranged,
            _ => Caster,
        };
        return all[job] = mine.Concat(role).OrderBy(c => c.Kind).ToArray();
    }

    public static uint Job(uint id) => JobOf(id);

    // Recharges raccourcies par un trait (le tableau du jeu donne la valeur de base).
    public static float Recast(uint action, int level, float normal) => action switch
    {
        7405 or 16012 or 16889 or 3585 or 24300 when level >= 88 => 90,
        7561 when level >= 94 => 40,
        3606 when level >= 68 => 60,
        158 when level >= 84 => 100,
        24294 or 7496 or 16481 when level >= 94 => 60,
        16542 when level >= 98 => 60,
        _ => normal,
    };

    // Charges données par un trait.
    public static int Charges(uint action, int level, int normal) => action switch
    {
        3614 when level >= 98 => 3,
        3614 when level >= 78 => 2,
        7499 when level >= 76 => 2,
        16151 when level >= 84 => 2,
        7432 or 16556 or 25799 when level >= 88 => 2,
        3570 when level >= 98 => 2,
        _ => normal,
    };

    public static float Effect(uint action, int level, float normal) => action switch
    {
        7535 or 7549 or 7560 when level >= 98 => 15, // affaiblissements de rôle
        3551 => 6, // Intuition pure, avant son amélioration
        25758 => 8,
        _ => normal,
    };
}
