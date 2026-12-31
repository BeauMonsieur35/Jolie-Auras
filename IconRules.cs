using System.Numerics;

namespace JolieAuras;

// Conditions d'une icône, façon WeakAuras : une règle = des conditions (toutes vraies) puis des effets sur l'icône.
public enum CondType
{
    Ready,        // l'action est utilisable (prête, apprise, ressource suffisante)
    Active,       // action prête, ou effet présent (selon le type d'icône)
    Cooldown,     // action en recharge
    Unavailable,  // action non apprise
    EffectActive, // un effet choisi est présent (sur moi ou sur la cible)
    TimeBelow,    // le temps restant (effet suivi, sinon recharge) est inférieur ou égal à N secondes
    NoCharge,     // plus aucune charge
    InCombat,
    TargetEnemy,  // la cible est un ennemi
    LackMp,       // pas assez de mana
    OutOfRange,   // cible hors de portée
}

public enum ActType
{
    Glow,       // surbrillance (couleur)
    Blink,      // clignotement (vitesse)
    Gray,       // icône en niveaux de gris
    Fade,       // transparence (opacité)
    Pulse,      // l'icône respire
    Hide,       // l'icône disparaît (en jeu, pas pendant les réglages) ; prioritaire sur le réglage de base
    Show,       // l'icône est affichée, même si le réglage de base la cacherait
    ShowCost,   // coût en mana affiché
    HideCost,   // coût en mana caché
    EffectIcon, // l'icône de l'effet suivi remplace celle de l'action tant qu'il est actif
    TextColor,  // couleur du temps affiché
    EffectSweep, // balayage de recharge qui suit la durée de l effet suivi
}

public sealed class IconCond
{
    public CondType Type { get; set; }
    // Inverse la condition (« pas prête », « effet absent »...).
    public bool Not { get; set; }
    public uint EffectId { get; set; }
    public bool OnTarget { get; set; }
    public int Seconds { get; set; } = 5;

    public IconCond Clone() => (IconCond)MemberwiseClone();
}

public sealed class IconAct
{
    public ActType Type { get; set; }
    public Vector4 Color { get; set; } = Vector4.One;
    public float Alpha { get; set; } = 0.45f;
    public int Speed { get; set; } = 4;

    public IconAct Clone() => (IconAct)MemberwiseClone();
}

public sealed class IconRule
{
    public Guid Key { get; set; } = Guid.NewGuid();
    public bool Enabled { get; set; } = true;
    public List<IconCond> If { get; set; } = new();
    public List<IconAct> Then { get; set; } = new();

    public IconRule Clone() => new()
    {
        Enabled = Enabled,
        If = If.Select(c => c.Clone()).ToList(),
        Then = Then.Select(a => a.Clone()).ToList(),
    };
}

// Résultat des règles pour une icône : ce qu'il faut changer à l'affichage.
public sealed class Look
{
    public static readonly Look None = new();

    public Vector4? Glow;
    public bool Blink;
    public int BlinkSpeed = 4;
    public bool Gray;
    public float? Fade;
    public bool Pulse;
    // Visibilité décidée par une règle (null = réglage de base de l'icône).
    public bool? Show;
    // 0 = réglage général, 1 = affiché, 2 = caché.
    public int Cost;
    public bool EffectIcon;
    public bool EffectSweep;
    public Vector4? TextColor;
}

public static class IconRules
{
    // Reprend les anciennes options de l'icône sous forme de règles (une seule fois par icône).
    public const int Version = 4;

    public static void Migrate(Entry e)
    {
        if (e.RulesVersion >= Version) return;
        ToRules(e);
        OwnGlow(e);
        e.RulesVersion = Version;
    }

    // Icône d'un effet : la règle « si cet effet est présent, surbrillance » devient le réglage « Surbrillance si actif ».
    // Pas avec une autre surbrillance dans les règles : leur ordre compte.
    private static void OwnGlow(Entry e)
    {
        if (e.Kind == Kind.Cooldown || e.Rules.Count(r => r.Then.Any(a => a.Type == ActType.Glow)) != 1) return;
        var rule = e.Rules.FirstOrDefault(r => r is { Enabled: true, If: [{ Not: false }], Then: [{ Type: ActType.Glow }] }
            && (r.If[0].Type == CondType.Active || (r.If[0].Type == CondType.EffectActive && r.If[0].EffectId == e.Id && r.If[0].OnTarget == (e.Kind == Kind.Debuff))));
        if (rule == null) return;
        (e.GlowActive, e.GlowActiveColor) = (true, rule.Then[0].Color);
        e.Rules.Remove(rule);
    }

    private static void ToRules(Entry e)
    {
        if (e.RulesVersion >= 3) return;
        if (e.RulesVersion >= 1)
        {
            // Versions 1 et 2 : l'affichage, la transparence (v1) et le coût en mana (v1 et v2) avaient été convertis en règles.
            // Ce sont des réglages de base : les règles ainsi créées sont retirées.
            if (e.RulesVersion == 1) RemoveBaseRules(e);
            RemoveCostRule(e);
            e.RulesVersion = 3;
            return;
        }

        e.RulesVersion = 3;

        IconRule Rule(IconCond[] conds, params IconAct[] acts) => new() { If = conds.ToList(), Then = acts.ToList() };
        IconCond Cond(CondType type, bool not = false, uint effect = 0, bool onTarget = false, int seconds = 5) =>
            new() { Type = type, Not = not, EffectId = effect, OnTarget = onTarget, Seconds = seconds };
        IconAct Act(ActType type, Vector4? color = null, float alpha = 0.45f, int speed = 4) =>
            new() { Type = type, Color = color ?? Vector4.One, Alpha = alpha, Speed = speed };

        var rules = new List<IconRule>();

        if (e.GlowUsable && e.Kind == Kind.Cooldown) rules.Add(Rule(new[] { Cond(CondType.Ready) }, Act(ActType.Glow, e.GlowUsableColor)));
        if (e.GlowWhenMissing && e.TrackBuff != 0 && e.Kind == Kind.Cooldown)
            rules.Add(Rule(new[] { Cond(CondType.Ready), Cond(CondType.EffectActive, true, e.TrackBuff, e.TrackBuffOnTarget) }, Act(ActType.Glow, e.GlowMissingColor)));
        if (e.GlowBuff != 0)
            rules.Add(Rule(new[] { Cond(CondType.EffectActive, false, e.GlowBuff, e.GlowBuffOnTarget) }, Act(ActType.Glow, e.GlowBuffColor)));
        if (e.GlowTracked && e.TrackBuff != 0)
            rules.Add(Rule(new[] { Cond(CondType.EffectActive, false, e.TrackBuff, e.TrackBuffOnTarget) }, Act(ActType.Glow, e.GlowBuffColor)));
        if (e.TrackShowIcon && e.TrackBuff != 0) rules.Add(Rule(Array.Empty<IconCond>(), Act(ActType.EffectIcon)));
        if (e.Pulse) rules.Add(Rule(new[] { Cond(CondType.Ready) }, Act(ActType.Pulse)));
        if (e.Blink) rules.Add(Rule(new[] { Cond(CondType.TimeBelow, seconds: e.BlinkBelow) }, Act(ActType.Blink, speed: e.BlinkSpeed)));

        e.Rules.AddRange(rules);
    }

    // Surbrillance pendant un effet suivi (« Durée d'un effet ») : une règle ordinaire, « si l'effet est présent, surbrillance ».
    public static IEnumerable<(uint Id, bool OnTarget)> Tracks(Entry e) =>
        (e.TrackBuff != 0 ? new[] { (e.TrackBuff, e.TrackBuffOnTarget) } : Array.Empty<(uint, bool)>()).Concat(e.ExtraTracks.Select(t => (t.Id, t.OnTarget)));

    private static IconRule? GlowOf(Entry e, (uint Id, bool OnTarget) track) => e.Rules.FirstOrDefault(r => r.Then.Any(a => a.Type == ActType.Glow)
        && r.If.Count == 1 && r.If[0] is { Type: CondType.EffectActive, Not: false } c && c.EffectId == track.Id && c.OnTarget == track.OnTarget);

    // Couleur en place, ou rien si aucun effet suivi n'allume l'icône.
    public static Vector4? TrackGlow(Entry e) => Tracks(e).Select(t => GlowOf(e, t)).FirstOrDefault(r => r is { Enabled: true })?.Then.First(a => a.Type == ActType.Glow).Color;

    // Allume l'icône pendant chaque effet suivi, dans cette couleur ; sans couleur : l'éteint.
    public static void SetTrackGlow(Entry e, Vector4? color)
    {
        foreach (var track in Tracks(e).ToList())
        {
            var rule = GlowOf(e, track);
            if (color is not { } tint) { if (rule != null) Unglow(e, rule); continue; }
            if (rule == null)
            {
                rule = new IconRule { If = { new IconCond { Type = CondType.EffectActive, EffectId = track.Id, OnTarget = track.OnTarget } }, Then = { new IconAct { Type = ActType.Glow } } };
                e.Rules.Add(rule);
            }

            rule.Enabled = true;
            foreach (var act in rule.Then.Where(a => a.Type == ActType.Glow)) act.Color = tint;
        }
    }

    // Effet qui n'est plus suivi : sa surbrillance s'en va avec lui.
    public static void DropTrackGlow(Entry e, uint id, bool onTarget)
    {
        if (GlowOf(e, (id, onTarget)) is { } rule) Unglow(e, rule);
    }

    // Les autres effets de la règle (texte, clignotement...) restent.
    private static void Unglow(Entry e, IconRule rule)
    {
        rule.Then.RemoveAll(a => a.Type == ActType.Glow);
        if (rule.Then.Count == 0) e.Rules.Remove(rule);
    }

    // Retire la règle sans condition créée pour le coût en mana (CostMode).
    private static void RemoveCostRule(Entry e)
    {
        var wanted = e.CostMode == 1 ? ActType.ShowCost : e.CostMode == 2 ? ActType.HideCost : (ActType?)null;
        if (wanted == null) return;
        var rule = e.Rules.FirstOrDefault(r => r.If.Count == 0 && r.Then.Count == 1 && r.Then[0].Type == wanted);
        if (rule != null) e.Rules.Remove(rule);
    }

    // Retire les règles créées par la première conversion pour l'affichage (Visibility) et la transparence (Fade).
    private static void RemoveBaseRules(Entry e)
    {
        static bool Is(IconCond c, CondType type, bool not) => c.Type == type && c.Not == not;
        var hide = e.Rules.FirstOrDefault(r => r.Then.Count == 1 && r.Then[0].Type == ActType.Hide && e.Visibility switch
        {
            Visibility.WhenActive => r.If.Count == 2 && Is(r.If[0], CondType.Active, true) && Is(r.If[1], CondType.Unavailable, true),
            Visibility.WhenInactive => r.If.Count == 2 && Is(r.If[0], CondType.Active, false) && Is(r.If[1], CondType.Unavailable, true),
            Visibility.WhenUsable => r.If.Count == 1 && Is(r.If[0], CondType.Ready, true),
            _ => false,
        });
        if (hide != null) e.Rules.Remove(hide);

        if (e.Fade)
        {
            var fade = e.Rules.FirstOrDefault(r => r.Then.Count == 1 && r.Then[0].Type == ActType.Fade && r.If.Count == 1 && Is(r.If[0], CondType.Active, true));
            if (fade != null) e.Rules.Remove(fade);
        }
    }

    // Ce qui n'a de sens que pour une action : pas proposé sur l'icône d'un effet.
    public static bool Suits(CondType type, Entry e) => e.Kind == Kind.Cooldown
        || type is not (CondType.Ready or CondType.Cooldown or CondType.Unavailable or CondType.NoCharge or CondType.LackMp or CondType.OutOfRange);
    public static bool Suits(ActType type, Entry e) => e.Kind == Kind.Cooldown
        || type is not (ActType.ShowCost or ActType.HideCost or ActType.EffectIcon or ActType.EffectSweep);

    public static string Label(CondType type, bool not, Entry e) => type switch
    {
        CondType.Active when e.Kind != Kind.Cooldown => not ? "Cet effet est ABSENT" : "Cet effet est actif",
        CondType.EffectActive when e.Kind != Kind.Cooldown => not ? "Un autre effet est ABSENT" : "Un autre effet est présent",
        _ => Label(type, not),
    };

    // Texte de la condition, dans son sens normal ou inversé (« pas utilisable », « effet absent »...).
    public static string Label(CondType type, bool not) => !not ? Label(type) : type switch
    {
        CondType.Ready => "L'action n'est PAS utilisable",
        CondType.Active => "L'action n'est PAS prête / l'effet est ABSENT",
        CondType.Cooldown => "L'action n'est PAS en recharge",
        CondType.Unavailable => "L'action est apprise",
        CondType.EffectActive => "Un effet est ABSENT",
        CondType.TimeBelow => "Temps restant supérieur à (ou aucun)",
        CondType.NoCharge => "Il reste au moins une charge",
        CondType.InCombat => "Je ne suis PAS en combat",
        CondType.TargetEnemy => "Ma cible n'est PAS un ennemi",
        CondType.LackMp => "La mana est suffisante",
        CondType.OutOfRange => "La cible est à portée",
        _ => "PAS : " + Label(type),
    };

    public static string Label(CondType type) => type switch
    {
        CondType.Ready => "L'action est utilisable",
        CondType.Active => "L'action est prête / l'effet est actif",
        CondType.Cooldown => "L'action est en recharge",
        CondType.Unavailable => "L'action n'est pas apprise",
        CondType.EffectActive => "Un effet est présent",
        CondType.TimeBelow => "Temps restant inférieur ou égal à",
        CondType.NoCharge => "Plus aucune charge",
        CondType.InCombat => "Je suis en combat",
        CondType.TargetEnemy => "Ma cible est un ennemi",
        CondType.LackMp => "Il manque de la mana",
        CondType.OutOfRange => "La cible est hors de portée",
        _ => type.ToString(),
    };

    public static string Label(ActType type) => type switch
    {
        ActType.Glow => "Surbrillance",
        ActType.Blink => "Clignoter",
        ActType.Gray => "Icône grise",
        ActType.Fade => "Transparence",
        ActType.Pulse => "Pulser",
        ActType.Hide => "Cacher l'icône",
        ActType.Show => "Afficher l'icône",
        ActType.ShowCost => "Afficher le coût en mana",
        ActType.HideCost => "Cacher le coût en mana",
        ActType.EffectIcon => "Icône de l'effet suivi",
        ActType.TextColor => "Couleur du temps",
        ActType.EffectSweep => "Simuler un temps de recharge",
        _ => type.ToString(),
    };
}
