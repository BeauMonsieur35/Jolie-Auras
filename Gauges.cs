using System.Numerics;
using Dalamud.Game.ClientState.JobGauge.Enums;
using Dalamud.Game.ClientState.JobGauge.Types;
using Dalamud.Plugin.Services;

namespace JolieAuras;

// Comment une valeur de jauge se lit : un nombre de charges, une jauge sur 100, ou un temps en secondes.
public enum GaugeUnit { Count, Gauge, Seconds }

// Une ressource propre à un job : son identifiant (enregistré), son nom, le job, son maximum et sa lecture.
// Alt : la jauge a un deuxième état (ex. Glace ombrale au lieu de Feu astral), dessiné avec la deuxième couleur de la barre.
public sealed record GaugeDef(string Id, uint Job, string Label, GaugeUnit Unit, float Max, Func<IJobGauges, float> Read, Func<IJobGauges, bool>? Alt = null, string AltLabel = "", Func<IJobGauges, bool[]>? Cells = null, Func<IJobGauges, int[]>? CellCards = null);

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

    // Maximum réel selon le niveau (synchronisation comprise) : Pistosabreur, 2 cartouches avant le niveau 88.
    public static float MaxFor(GaugeDef def, int level) => def.Id switch
    {
        "gnb.ammo" => level >= 88 ? 3 : 2,
        // Astromancien : 3 cartes, plus la carte de l'Arcane mineur (niveau 70).
        "ast.arcana" => level >= 70 ? 4 : 3,
        _ => def.Max,
    };

    public static readonly GaugeDef[] All =
    {
        // Tanks
        Gauge("pld.oath", PLD, "Jauge de serment", g => g.Get<PLDGauge>().OathGauge),
        Gauge("war.beast", WAR, "Jauge de férocité", g => g.Get<WARGauge>().BeastGauge),
        Gauge("drk.blood", DRK, "Sang", g => g.Get<DRKGauge>().Blood),
        Timer("drk.darkside", DRK, "Durée de Ténèbres", 60, g => Sec(g.Get<DRKGauge>().DarksideTimeRemaining)),
        Count("gnb.ammo", GNB, "Cartouches", 3, g => g.Get<GNBGauge>().Ammo),

        // Soigneurs
        Count("whm.lily", WHM, "Lys", 3, g => g.Get<WHMGauge>().Lily),
        Count("whm.bloodlily", WHM, "Lys de sang", 3, g => g.Get<WHMGauge>().BloodLily),
        Count("sch.aetherflow", SCH, "Flux d'éther", 3, g => g.Get<SCHGauge>().Aetherflow),
        Gauge("sch.fairy", SCH, "Jauge de la fée", g => g.Get<SCHGauge>().FairyGauge),
        Timer("sch.seraph", SCH, "Durée de Séraphin", 22, g => Sec(g.Get<SCHGauge>().SeraphTimer)),
        // Une case par carte (allumée quand la carte est tirée), la 4e pour l'Arcane mineur ; l'autre couleur marque le tirage ombral.
        new("ast.arcana", AST, "Cartes (3, ou 4 avec Arcane mineur)", GaugeUnit.Count, 4,
            g =>
            {
                var gauge = g.Get<ASTGauge>();
                return (gauge.Card1 != CardType.None ? 1 : 0) + (gauge.Card2 != CardType.None ? 1 : 0) + (gauge.Card3 != CardType.None ? 1 : 0) + (gauge.DrawnCrownCard != CardType.None ? 1 : 0);
            },
            g => g.Get<ASTGauge>().ActiveDraw == DrawType.Umbral, "Tirage ombral",
            g =>
            {
                var gauge = g.Get<ASTGauge>();
                return new[] { gauge.Card1 != CardType.None, gauge.Card2 != CardType.None, gauge.Card3 != CardType.None, gauge.DrawnCrownCard != CardType.None };
            },
            // Type de la carte de chaque case (0 = aucune), pour la couleur propre à chaque carte.
            g =>
            {
                var gauge = g.Get<ASTGauge>();
                return new[] { (int)gauge.Card1, (int)gauge.Card2, (int)gauge.Card3, (int)gauge.DrawnCrownCard };
            }),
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
        Count("sam.sen", SAM, "Sen", 3, g =>
        {
            var gauge = g.Get<SAMGauge>();
            return (gauge.HasSetsu ? 1 : 0) + (gauge.HasGetsu ? 1 : 0) + (gauge.HasKa ? 1 : 0);
        }),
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
        Gauge("pct.palette", PCT, "Palette", g => g.Get<PCTGauge>().PalleteGauge),
        Count("pct.paint", PCT, "Peinture blanche", 5, g => g.Get<PCTGauge>().Paint),
    };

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
    // Les 8 cartes de l'Astromancien : type du jeu, action (nom et icône), couleur par défaut (astral orange, ombral bleu).
    public static readonly (int Type, uint Action, Vector4 Default)[] AstCards =
    {
        ((int)CardType.Balance, 4401, new Vector4(1f, 0.45f, 0.15f, 1f)),
        ((int)CardType.Arrow, 4402, new Vector4(0.45f, 0.75f, 1f, 1f)),
        ((int)CardType.Spire, 4406, new Vector4(1f, 0.82f, 0.2f, 1f)),
        ((int)CardType.Lord, 7444, new Vector4(0.9f, 0.25f, 0.25f, 1f)),
        ((int)CardType.Bole, 4404, new Vector4(0.4f, 0.85f, 0.35f, 1f)),
        ((int)CardType.Ewer, 4405, new Vector4(0.3f, 0.75f, 1f, 1f)),
        ((int)CardType.Spear, 4403, new Vector4(0.4f, 0.45f, 1f, 1f)),
        ((int)CardType.Lady, 7445, new Vector4(0.95f, 0.6f, 0.8f, 1f)),
    };

    public static IEnumerable<GaugeDef> For(uint job) => All.Where(g => g.Job == job);
}
