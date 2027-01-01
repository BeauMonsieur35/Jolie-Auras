using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Game;
using Dalamud.Game.ClientState.Objects.Types;
using FFXIVClientStructs.FFXIV.Client.Game;
using FFXIVClientStructs.FFXIV.Client.Game.UI;

namespace JolieAuras;

// Module « Potion de combat » : une icône comme les autres, dans un groupe à elle, qui montre la meilleure potion des sacs pour le job.
public sealed partial class Plugin
{
    // Le groupe du module, et tous les groupes affichés à l'écran.
    public Group PotionGroup
    {
        get
        {
            if (Config.Potion is { Entries.Count: > 0 } ready) return ready;
            var group = Config.Potion ?? new Group { Name = "Potion de combat", Enabled = false };
            // L'effet « Médicamenté » (49) est suivi : sa durée sur l'icône, et une surbrillance tant qu'il dure.
            group.Entries.Add(new Entry { Kind = Kind.Cooldown, IsItem = true, TrackBuff = GameData.Medicated, GlowTracked = true });
            if (Config.Potion == null)
            {
                var screen = ImGui.GetMainViewport().Size;
                group.Position = new Vector2(MathF.Round(screen.X / 2 - group.IconSize / 2), MathF.Round(screen.Y * 0.62f));
            }

            return Config.Potion = group;
        }
    }

    public IEnumerable<Group> Placed => Config.Potion is { Entries.Count: > 0 } potion ? Groups.Append(potion) : Groups;
    public bool IsPotion(Group group) => ReferenceEquals(group, Config.Potion);
}

public sealed partial class GameData
{
    public const uint Medicated = 49;

    // Bonus en % de la caractéristique, avec un maximum ; qualité normale puis supérieure.
    private sealed record PotionItem(uint Id, uint Icon, string Name, ushort Level, int Percent, int Max, int HqPercent, int HqMax, int Seconds);

    private readonly Dictionary<uint, List<PotionItem>> potionCache = new();
    private (uint Job, uint Id, bool Hq, bool Owned, double At) potionPick;

    // La caractéristique principale vient des données du jeu : 1 force, 2 dextérité, 4 intelligence, 5 esprit (0 : artisans et récolteurs).
    private uint MainStat(uint job) => data.GetExcelSheet<Lumina.Excel.Sheets.ClassJob>().TryGetRow(job, out var row) ? (uint)row.PrimaryStat : 0;

    // Potions du jeu pour la caractéristique de ce job, de la plus forte à la plus faible.
    private List<PotionItem> PotionsFor(uint job)
    {
        var stat = MainStat(job);
        if (potionCache.TryGetValue(stat, out var cached)) return cached;
        var word = stat switch { 1 => "Strength", 2 => "Dexterity", 4 => "Intelligence", 5 => "Mind", _ => null };
        return potionCache[stat] = word == null ? new List<PotionItem>()
            : everyPotion.GetAwaiter().GetResult().Where(p => p.English.EndsWith("of " + word, StringComparison.Ordinal)).Select(p => p.Item).OrderByDescending(p => p.Level).ToList();
    }

    // Toutes les potions de caractéristique, avec leur nom anglais.
    private readonly Task<List<(string English, PotionItem Item)>> everyPotion;

    private List<(string English, PotionItem Item)> ReadPotions()
    {
        var list = new List<(string, PotionItem)>();
        var local = data.GetExcelSheet<Lumina.Excel.Sheets.Item>();
        var effects = data.GetExcelSheet<Lumina.Excel.Sheets.ItemFood>();
        foreach (var row in data.GetExcelSheet<Lumina.Excel.Sheets.Item>(ClientLanguage.English))
        {
            if (row.ItemUICategory.RowId != 44) continue;
            if (!local.TryGetRow(row.RowId, out var item) || item.ItemAction.ValueNullable is not { } action) continue;
            if (action.Data[0] != Medicated || !effects.TryGetRow(action.Data[1], out var effect)) continue;
            var bonus = effect.Params[0];
            list.Add((row.Name.ExtractText(), new PotionItem(row.RowId, item.Icon, item.Name.ExtractText(), (ushort)row.LevelItem.RowId, bonus.Value, bonus.Max, bonus.ValueHQ, bonus.MaxHQ, action.Data[2])));
        }

        return list;
    }

    // La potion qui rapporte le plus, parmi celles qu'on a. Synchronisé, la caractéristique baisse et les plafonds ne jouent plus :
    // à gain égal, la moins précieuse est choisie.
    private static (PotionItem? Item, bool Hq) BestPotion(IEnumerable<PotionItem> potions, int stat, Func<uint, bool, bool> owned)
    {
        (PotionItem? Item, bool Hq) best = (null, false);
        var most = 0;
        foreach (var potion in potions.OrderBy(p => p.Level))
        {
            foreach (var hq in new[] { false, true })
            {
                if (!owned(potion.Id, hq)) continue;
                var (percent, max) = hq ? (potion.HqPercent, potion.HqMax) : (potion.Percent, potion.Max);
                // Une potion deux fois plus longue rapporte deux fois plus.
                var gain = (int)Math.Min((long)stat * percent / 100, max) * potion.Seconds;
                if (gain <= most) continue;
                (best, most) = ((potion, hq), gain);
            }
        }

        return best;
    }

    // Potion du job en cours, relue deux fois par seconde. Sans aucune dans les sacs : la plus forte du jeu, « Owned » faux.
    private unsafe (PotionItem? Item, bool Owned) MyPotion(uint job)
    {
        var all = PotionsFor(job);
        var now = ImGui.GetTime();
        var same = potionPick.Job == job && potionPick.Id != 0;
        // Pendant l'effet, la potion bue reste affichée, même si c'était la dernière (et son bonus ne fausse pas le calcul).
        var drunk = same && potionPick.Owned && Plugin.Objects.LocalPlayer is { } me && BuffLeft(Medicated, false, me, null) != null;
        if (!drunk && (!same || now - potionPick.At > 0.5))
        {
            var state = PlayerState.Instance();
            var stat = state != null ? state->Attributes[(int)MainStat(job)] : 0;
            var inventory = InventoryManager.Instance();
            var (best, hq) = inventory == null ? (null, false) : BestPotion(all, stat > 0 ? stat : int.MaxValue, (id, high) => inventory->GetInventoryItemCount(id, high) > 0);
            potionPick = (job, (best ?? all.FirstOrDefault())?.Id ?? 0, hq, best != null, now);
        }

        return (all.FirstOrDefault(p => p.Id == potionPick.Id), potionPick.Owned);
    }

    // Boit la potion montrée, en qualité supérieure si c'est la meilleure. Pas prête : le jeu refuse et le dit lui-même.
    public unsafe void DrinkPotion(IBattleChara player)
    {
        potionPick.At = 0; // les sacs, relus au moment du clic
        var manager = ActionManager.Instance();
        if (manager == null || MyPotion(player.ClassJob.RowId) is not { Owned: true, Item: { } item }) return;
        // Le jeu ajoute un million au numéro d'un objet de qualité supérieure.
        manager->UseAction(ActionType.Item, item.Id + (potionPick.Hq ? 1000000u : 0u), 0xE0000000, 65535);
    }

    // Module masqué quand les sacs n'ont aucune potion pour ce job.
    public bool HasPotion(IBattleChara player) => MyPotion(player.ClassJob.RowId).Owned;

    // Potion montrée pour un job : celle du moment s'il est joué, sinon la plus forte.
    private (uint Id, uint Icon, string Name) PickPotion(uint job)
    {
        var item = job == Plugin.Objects.LocalPlayer?.ClassJob.RowId ? MyPotion(job).Item : PotionsFor(job).FirstOrDefault();
        return item != null ? (item.Id, item.Icon, item.Name) : (0, 0, "Potion");
    }

    // Cet objet est-il celui de l'icône ? « exact » : la potion montrée ; sinon toute potion de la caractéristique du job.
    public bool IsSameItem(Entry entry, uint item, uint job, bool exact)
    {
        // Le jeu ajoute un million au numéro d'un objet de qualité supérieure.
        if (item >= 1000000) item -= 1000000;
        if (entry.Id != 0) return item == entry.Id;
        return exact ? PickPotion(job).Id == item : PotionsFor(job).Any(p => p.Id == item);
    }
}

public sealed partial class SettingsWindow
{
    // Mêmes réglages qu'une icône de la page « Icônes ».
    private void DrawPotionPage(int tab)
    {
        var group = plugin.PotionGroup;
        var entry = group.Entries[0];
        IconRules.Migrate(entry);
        ImGui.PushID("potion");
        if (tab == 1) DrawIconConditions(group, entry);
        else
        {
            Ui.Columns();
            Ui.Card("Apparence", "La plus forte de tes sacs pour ton job, à ton niveau synchronisé. Elle change avec le job.\nUn clic sur l'icône la boit. Sans potion, l'icône est masquée.");
            Num("Taille", (int)MathF.Round(group.IconSize), 20, 160, v => group.IconSize = v);
            AlphaRow(group.Alpha, v => group.Alpha = v);
            Ui.EndCard();
            DrawAnchorCards(group);
            Ui.SecondColumn();
            Ui.Card("Quand l'afficher");
            VisibleRow(group.CombatOnly, group.CalmOnly, (a, b) => (group.CombatOnly, group.CalmOnly) = (a, b));
            Ui.EndCard();
            Ui.Card("Textes");
            KeysRow(group);
            Ui.EndCard();
            DrawIconCards(group, entry);
            Ui.Join();
        }

        ImGui.PopID();
    }
}
