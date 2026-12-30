using System.Numerics;
using Dalamud.Game.ClientState.JobGauge.Enums;
using Dalamud.Game.ClientState.JobGauge.Types;
using Dalamud.Plugin.Services;

namespace JolieAuras;

// Comment une valeur de jauge se lit : un nombre de charges, une jauge sur 100, ou un temps en secondes.
public enum GaugeUnit { Count, Gauge, Seconds }

// Une ressource propre à un job : son identifiant (enregistré), son nom, le job, son maximum et sa lecture.
// Alt : la jauge a un deuxième état (ex. Glace ombrale au lieu de Feu astral), dessiné avec la deuxième couleur de la barre.
public sealed record GaugeDef(string Id, uint Job, string Label, GaugeUnit Unit, float Max, Func<IJobGauges, float> Read, Func<IJobGauges, bool>? Alt = null, string AltLabel = "")
{
    // Une case par élément, chacune pleine ou vide de son côté, avec sa couleur de départ.
    public Func<IJobGauges, bool[]>? Cells { get; init; }
    public Vector4[]? CellColors { get; init; }
    public string[]? CellNames { get; init; }
    // Dessins proposés pour chaque case, avec la forme « Symboles » (voir Shapes).
    public int[][]? Symbols { get; init; }
    // Niveau où chaque case est débloquée.
    public int[]? CellLevels { get; init; }
    // Dégradé proposé pour cette jauge, à la place d'une couleur unie.
    public Vector4[]? Gradient { get; init; }
}

public static class Gauges
{
    // Identifiants de job du jeu.
    private const uint PLD = 19, MNK = 20, WAR = 21, DRG = 22, BRD = 23, WHM = 24, BLM = 25, SMN = 27, SCH = 28,
        AST = 33, NIN = 30, MCH = 31, DRK = 32, GNB = 37, DNC = 38, RPR = 39, SGE = 40, VPR = 41, PCT = 42, SAM = 34, RDM = 35;

    // Les durées de jauge sont données en millisecondes par le jeu.
    private static float Sec(int ms) => ms / 1000f;
    // La documentation ne dit pas l'unité pour l'invocation : au-dessus de 100, ce ne peut être que des millisecondes.
    private static float SecOrSeconds(int raw) => raw > 100 ? raw / 1000f : raw;

    private static GaugeDef Count(string id, uint job, string label, float max, Func<IJobGauges, float> read) => new(id, job, label, GaugeUnit.Count, max, read);
    private static GaugeDef Gauge(string id, uint job, string label, Func<IJobGauges, float> read) => new(id, job, label, GaugeUnit.Gauge, 100, read);
    private static GaugeDef Timer(string id, uint job, string label, float max, Func<IJobGauges, float> read) => new(id, job, label, GaugeUnit.Seconds, max, read);

    // Cartouches au-delà du maximum normal : seul Cartouche de sang en donne (son effet dure 30 s).
    private const string ExtraAmmo = "gnb.extra";

    // Maximum réel selon le niveau (synchronisation comprise) : Pistosabreur, 2 cartouches avant le niveau 88 ;
    // Rôdeur vipère, 2 Âmes ophidiennes avant le 88, et 4 charges de Réminiscence avant le 96.
    public static float MaxFor(GaugeDef def, int level) => def.Id switch
    {
        "gnb.ammo" or ExtraAmmo or "vpr.coil" => level >= 88 ? 3 : 2,
        "vpr.tribute" => level >= 96 ? 5 : 4,
        _ => def.CellLevels is { } levels ? Math.Max(1, levels.Count(l => level >= l)) : def.Max,
    };

    // Cases qui ont un nom, dans l'ordre choisi pour cette barre.
    public static List<int> CellOrder(TrackerBar bar, GaugeDef def)
    {
        var all = Enumerable.Range(0, def.CellNames?.Length ?? 0).ToList();
        return bar.CellOrder is { } order && order.Count == all.Count && all.All(order.Contains) ? order.ToList() : all;
    }

    public static Vector4 CellColor(TrackerBar bar, GaugeDef def, int cell) =>
        cell < bar.SegmentColors.Count ? bar.SegmentColors[cell] : def.CellColors is { } colors && cell < colors.Length ? colors[cell] : bar.Color;

    public static readonly GaugeDef[] All =
    {
        // Tanks
        Gauge("pld.oath", PLD, "Jauge de serment", g => g.Get<PLDGauge>().OathGauge),
        Gauge("war.beast", WAR, "Jauge de férocité", g => g.Get<WARGauge>().BeastGauge),
        Gauge("drk.blood", DRK, "Sang", g => g.Get<DRKGauge>().Blood),
        Timer("drk.darkside", DRK, "Durée de Ténèbres", 60, g => Sec(g.Get<DRKGauge>().DarksideTimeRemaining)),
        Count("gnb.ammo", GNB, "Cartouches", 3, g => g.Get<GNBGauge>().Ammo),
        Count(ExtraAmmo, GNB, "Cartouches en excédent (Cartouche de sang)", 3,
            g => Math.Max(0, g.Get<GNBGauge>().Ammo - ((Plugin.Objects.LocalPlayer?.Level ?? 100) >= 88 ? 3 : 2))),

        // Soigneurs
        Count("whm.lily", WHM, "Lys", 3, g => g.Get<WHMGauge>().Lily),
        Count("whm.bloodlily", WHM, "Lys de sang", 3, g => g.Get<WHMGauge>().BloodLily),
        Count("sch.aetherflow", SCH, "Flux d'éther", 3, g => g.Get<SCHGauge>().Aetherflow),
        Gauge("sch.fairy", SCH, "Jauge de la fée", g => g.Get<SCHGauge>().FairyGauge),
        Timer("sch.seraph", SCH, "Durée de Séraphin", 22, g => Sec(g.Get<SCHGauge>().SeraphTimer)),
        // Étoile terrestre : elle se charge 10 s (la barre se remplit), puis devient stellaire 10 s (autre couleur, la barre se vide).
        new("ast.star", AST, "Étoile terrestre (charge puis durée)", GaugeUnit.Seconds, 10,
            g => StarValue(out var _), g => { StarValue(out var giant); return giant; }, "Étoile chargée"),
        Count("sge.addersgall", SGE, "Addersgall", 3, g => g.Get<SGEGauge>().Addersgall),
        Count("sge.addersting", SGE, "Dards (Addersting)", 3, g => g.Get<SGEGauge>().Addersting),

        // Mêlée
        Count("mnk.chakra", MNK, "Chakras", 5, g => g.Get<MNKGauge>().Chakra),
        Timer("drg.lotd", DRG, "Durée de Vie du dragon", 30, g => Sec(g.Get<DRGGauge>().LOTDTimer)),
        Count("drg.eye", DRG, "Yeux du dragon", 2, g => g.Get<DRGGauge>().EyeCount),
        Count("drg.focus", DRG, "Focus de Firstmind", 2, g => g.Get<DRGGauge>().FirstmindsFocusCount),
        Gauge("nin.ninki", NIN, "Ninki", g => g.Get<NINGauge>().Ninki),
        Count("nin.kazematoi", NIN, "Kazematoi", 5, g => g.Get<NINGauge>().Kazematoi),
        Gauge("sam.kenki", SAM, "Kenki", g => g.Get<SAMGauge>().Kenki),
        Count("sam.meditation", SAM, "Méditation", 3, g => g.Get<SAMGauge>().MeditationStacks),
        Count("sam.sen", SAM, "Sen", 3, g => Sens(g).Count(held => held)) with
        {
            Cells = Sens,
            CellNames = new[] { "Getsu", "Ka", "Setsu" },
            CellLevels = new[] { 30, 40, 50 },
            CellColors = new Vector4[] { new(0.30f, 0.52f, 0.96f, 1), new(0.92f, 0.32f, 0.42f, 1), new(0.86f, 0.94f, 1f, 1) },
        },
        Gauge("rpr.soul", RPR, "Jauge d'âme", g => g.Get<RPRGauge>().Soul),
        Gauge("rpr.shroud", RPR, "Jauge de l'ombre", g => g.Get<RPRGauge>().Shroud),
        Count("rpr.lemure", RPR, "Lemure", 5, g => g.Get<RPRGauge>().LemureShroud),
        Count("rpr.void", RPR, "Void", 5, g => g.Get<RPRGauge>().VoidShroud),
        Count("vpr.coil", VPR, "Rattling Coil", 3, g => g.Get<VPRGauge>().RattlingCoilStacks),
        Gauge("vpr.offering", VPR, "Offrande du serpent", g => g.Get<VPRGauge>().SerpentOffering),
        Count("vpr.tribute", VPR, "Tribut anguin", 5, g => g.Get<VPRGauge>().AnguineTribute),

        // Distance physique
        Gauge("brd.soul", BRD, "Voix de l'âme", g => g.Get<BRDGauge>().SoulVoice),
        Count("brd.repertoire", BRD, "Répertoire", 3, g => g.Get<BRDGauge>().Repertoire),
        Timer("brd.song", BRD, "Durée du chant", 45, g => Sec(g.Get<BRDGauge>().SongTimer)),
        Gauge("mch.heat", MCH, "Chaleur", g => g.Get<MCHGauge>().Heat),
        Gauge("mch.battery", MCH, "Batterie", g => g.Get<MCHGauge>().Battery),
        Gauge("dnc.esprit", DNC, "Esprit", g => g.Get<DNCGauge>().Esprit),
        Count("dnc.feathers", DNC, "Plumes", 4, g => g.Get<DNCGauge>().Feathers),

        // Magiciens
        Count("blm.polyglot", BLM, "Polyglottes", 3, g => g.Get<BLMGauge>().PolyglotStacks),
        Count("blm.hearts", BLM, "Cœurs ombraux", 3, g => g.Get<BLMGauge>().UmbralHearts),
        new("blm.element", BLM, "Feu astral / Glace ombrale", GaugeUnit.Count, 3,
            g => Math.Max(g.Get<BLMGauge>().AstralFireStacks, g.Get<BLMGauge>().UmbralIceStacks), g => g.Get<BLMGauge>().UmbralIceStacks > 0, "Glace ombrale"),
        Count("blm.fire", BLM, "Feu astral", 3, g => g.Get<BLMGauge>().AstralFireStacks),
        Count("blm.ice", BLM, "Glace ombrale", 3, g => g.Get<BLMGauge>().UmbralIceStacks),
        Timer("blm.enochian", BLM, "Durée du changement d'aspect", 15, g => Sec(g.Get<BLMGauge>().EnochianTimer)),
        Count("smn.aetherflow", SMN, "Aetherflow", 2, g => g.Get<SMNGauge>().AetherflowStacks),
        Count("smn.attunement", SMN, "Attunement", 4, g => g.Get<SMNGauge>().AttunementCount),
        Timer("smn.summon", SMN, "Durée de l'invocation", 15, g => SecOrSeconds(g.Get<SMNGauge>().SummonTimerRemaining)),
        Gauge("rdm.white", RDM, "Mana blanc", g => g.Get<RDMGauge>().WhiteMana),
        Gauge("rdm.black", RDM, "Mana noir", g => g.Get<RDMGauge>().BlackMana),
        Count("rdm.stacks", RDM, "Piles de mana", 3, g => g.Get<RDMGauge>().ManaStacks),
        Gauge("pct.palette", PCT, "Palette", g => g.Get<PCTGauge>().PalleteGauge) with
        {
            // L'ordre du spectre : rouge, orange, jaune, vert, cyan, bleu, violet.
            Gradient = new Vector4[] { new(0.93f, 0.24f, 0.27f, 1), new(0.97f, 0.55f, 0.20f, 1), new(0.97f, 0.83f, 0.25f, 1), new(0.38f, 0.80f, 0.38f, 1), new(0.24f, 0.78f, 0.88f, 1), new(0.28f, 0.45f, 0.95f, 1), new(0.58f, 0.30f, 0.90f, 1) },
        },
        Count("pct.paint", PCT, "Peinture blanche", 5, g => g.Get<PCTGauge>().Paint),
        Count("pct.canvas", PCT, "Tableaux peints", 3, g => Canvases(g).Count(painted => painted)) with
        {
            Cells = Canvases,
            CellNames = new[] { "Arme", "Animal", "Paysage" },
            Symbols = Shapes.Paintings,
            CellLevels = new[] { 50, 30, 70 },
            CellColors = new Vector4[] { new(0.85f, 0.32f, 0.27f, 1), new(0.70f, 0.78f, 0.25f, 1), new(0.58f, 0.42f, 0.90f, 1) },
        },
    };

    // Samouraï : lune (Gekko), fleur (Kasha), neige (Yukikaze).
    private static bool[] Sens(IJobGauges gauges)
    {
        var gauge = gauges.Get<SAMGauge>();
        return new[] { gauge.HasGetsu, gauge.HasKa, gauge.HasSetsu };
    }

    // Barre de Sen d'avant, d'une seule couleur : chaque case prend celle de son Sen. Une seule fois.
    public static void PaintSens(TrackerBar bar)
    {
        if (bar.Source != BarSource.Gauge || bar.GaugeId != "sam.sen" || bar.SegmentColorsOn || Find(bar.GaugeId)?.CellColors is not { } colors) return;
        (bar.SegmentColorsOn, bar.SegmentColors) = (true, colors.ToList());
    }

    // Pictomancien : marteau, animal, paysage.
    private static bool[] Canvases(IJobGauges gauges)
    {
        var gauge = gauges.Get<PCTGauge>();
        return new[] { gauge.WeaponMotifDrawn, gauge.CreatureMotifDrawn, gauge.LandscapeMotifDrawn };
    }

    // Barre créée avec l'ancien ordre (animal, marteau, paysage) : ses couleurs de départ suivent le nouveau.
    public static void SortCanvases(TrackerBar bar)
    {
        if (bar.GaugeId != "pct.canvas" || bar.SegmentColors.Count < 3 || Find(bar.GaugeId)?.CellColors is not { } colors) return;
        if (bar.SegmentColors[0] == colors[1] && bar.SegmentColors[1] == colors[0]) (bar.SegmentColors[0], bar.SegmentColors[1]) = (colors[0], colors[1]);
    }

    // Jauge choisie pour une barre : à charges, une case par charge ; une couleur par case si chacune a la sienne. Rien : la mana.
    public static void Choose(TrackerBar bar, GaugeDef? def)
    {
        var before = bar.Source == BarSource.Gauge ? Find(bar.GaugeId) : null;
        var had = before?.CellColors != null;
        if (def == null)
        {
            bar.Source = BarSource.Mana;
            if (before?.Unit == GaugeUnit.Count) bar.Segmented = false;
            if (had) (bar.SegmentColorsOn, bar.SegmentColors) = (false, new List<Vector4>());
            return;
        }

        bar.Source = BarSource.Gauge;
        bar.GaugeId = def.Id;
        // Visible seulement quand il y a des cartouches en trop (« Masquer si vide » reste modifiable).
        if (def.Id == ExtraAmmo) bar.HideWhenIdle = true;
        else if (before?.Id == ExtraAmmo) bar.HideWhenIdle = false;
        bar.CellOrder = null;
        bar.Segmented = def.Unit == GaugeUnit.Count;
        bar.Gradient = def.Gradient != null;
        if (bar.Segmented) bar.SegmentCount = (int)def.Max;
        if (def.CellColors is { } colors) (bar.SegmentColorsOn, bar.SegmentColors) = (true, colors.ToList());
        else if (had) (bar.SegmentColorsOn, bar.SegmentColors) = (false, new List<Vector4>());
    }

    private static HashSet<uint>? earthlyIds, giantIds;

    // Statuts de l'étoile : « Earthly Dominance » (charge, 10 s) puis « Giant Dominance » (chargée, 10 s), trouvés par leur nom anglais.
    private static void LoadStarIds()
    {
        earthlyIds = new HashSet<uint> { 1224 };
        giantIds = new HashSet<uint> { 1248 };
        try
        {
            foreach (var row in Plugin.DataManager.GetExcelSheet<Lumina.Excel.Sheets.Status>(Dalamud.Game.ClientLanguage.English))
            {
                var name = row.Name.ExtractText();
                if (name == "Earthly Dominance") earthlyIds.Add(row.RowId);
                else if (name == "Giant Dominance") giantIds.Add(row.RowId);
            }
        }
        catch { }
    }

    // 0 à 10 : monte pendant la charge, redescend ensuite (giant = l'étoile est chargée).
    private static float StarValue(out bool giant)
    {
        giant = false;
        if (earthlyIds == null) LoadStarIds();
        var me = Plugin.Objects.LocalPlayer;
        if (me == null) return 0;
        foreach (var status in me.StatusList)
        {
            if (giantIds!.Contains(status.StatusId)) { giant = true; return Math.Clamp(Math.Abs(status.RemainingTime), 0, 10); }
            if (earthlyIds!.Contains(status.StatusId)) return Math.Clamp(10 - Math.Abs(status.RemainingTime), 0, 10);
        }

        return 0;
    }

    public static GaugeDef? Find(string id) => All.FirstOrDefault(g => g.Id == id);

    // Les jauges d'un job : seules celles-là sont proposées à ses barres.
    public static IEnumerable<GaugeDef> For(uint job) => All.Where(g => g.Job == job);
}
