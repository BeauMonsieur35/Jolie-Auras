using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Game.ClientState.Objects.SubKinds;
using Dalamud.Game.ClientState.Objects.Types;
using Dalamud.Interface.Textures;
using FFXIVClientStructs.FFXIV.Client.Game;
using FFXIVClientStructs.FFXIV.Client.UI;
using FFXIVClientStructs.FFXIV.Client.UI.Arrays;
using GameObjectStruct = FFXIVClientStructs.FFXIV.Client.Game.Object.GameObject;
using PlayerStateStruct = FFXIVClientStructs.FFXIV.Client.Game.UI.PlayerState;

namespace JolieAuras;

// Badges d'une nameplate : quête, ALÉA, bestiaire.
public sealed partial class Overlay
{
    private const uint FateIcon = 60093, HuntIcon = 21;

    // Badges d'ALÉA sans sigle : le jeu en a deux séries identiques, une par taille.
    private static bool PlainFate(uint icon) => icon is 61530 or 61538 or 61580 or 61588;

    private readonly Dictionary<nint, (int Marker, int Name)> gameBadges = new();
    private readonly HashSet<uint> hunted = new();
    private double huntedAt = -10;

    // Icônes que le jeu met lui-même sur ses nameplates : la grande au-dessus et la petite devant le nom.
    private unsafe void ReadGameBadges()
    {
        gameBadges.Clear();
        var ui = UIModule.Instance();
        var module = ui == null ? null : ui->GetUI3DModule();
        var numbers = NamePlateNumberArray.Instance();
        if (module == null || numbers == null) return;
        var data = numbers->ObjectData;
        var icons = new Dictionary<int, (int, int)>();
        for (var i = 0; i < Math.Min(data.Length, numbers->ActiveNamePlateCount); i++) icons[data[i].NamePlateObjectIndex] = (data[i].MarkerIconId, data[i].NameIconId);
        var infos = module->NamePlateObjectInfoPointers;
        for (var i = 0; i < Math.Min(infos.Length, module->NamePlateObjectInfoCount); i++)
        {
            var info = infos[i].Value;
            if (info != null && info->GameObject != null && icons.TryGetValue(info->NamePlateIndex, out var found)) gameBadges[(nint)info->GameObject] = found;
        }
    }

    // Ennemis qu'il reste à vaincre dans le bestiaire : page en cours de la classe, et de la grande compagnie.
    private unsafe void ReadHunted(IBattleChara player, double time)
    {
        if (time - huntedAt < 2) return;
        huntedAt = time;
        hunted.Clear();
        var notes = MonsterNoteManager.Instance();
        var me = PlayerStateStruct.Instance();
        if (notes == null || me == null) return;
        Page((int)player.ClassJob.Value.MonsterNote.RowId);
        if (me->GrandCompany is >= 1 and <= 3) Page(7 + me->GrandCompany);

        void Page(int index)
        {
            // Lignes de la feuille : la classe d'origine fois 10 000, ou la grande compagnie fois 1 000 000.
            var first = index switch { >= 0 and <= 6 => (index + 1) * 10_000, 7 => 260_000, 11 => 290_000, >= 8 and <= 10 => (index - 7) * 1_000_000, _ => 0 };
            if (first == 0) return;
            var sheet = Plugin.DataManager.GetExcelSheet<Lumina.Excel.Sheets.MonsterNote>();
            ref var log = ref notes->RankData[index];
            if (log.Rank is < 0 or > 4) return;
            for (var entry = 0; entry < 10; entry++)
            {
                if (!sheet.TryGetRow((uint)(first + log.Rank * 10 + entry + 1), out var row)) continue;
                for (var k = 0; k < 4 && k < row.MonsterNoteTarget.Count; k++)
                    if (log.RankData[entry].Counts[k] < row.Count[k] && row.MonsterNoteTarget[k].ValueNullable is { } wanted && wanted.BNpcName.RowId != 0) hunted.Add(wanted.BNpcName.RowId);
            }
        }
    }

    private unsafe List<uint> BadgesOf(NameplateConfig config, IBattleNpc npc)
    {
        var badges = new List<uint>();
        if (!config.ShowMarker) return badges;
        var raw = (GameObjectStruct*)npc.Address;
        gameBadges.TryGetValue(npc.Address, out var game);
        // Un seul badge d'ALÉA : celui de la carte, avec son sigle ; sinon celui du jeu, puis le badge vide.
        var fate = raw->FateId != 0 ? Plugin.Fates.FirstOrDefault(f => f.FateId == raw->FateId)?.MapIconId ?? 0 : 0;
        var other = false;
        foreach (var icon in new[] { (uint)Math.Max(0, (int)raw->NamePlateIconId), (uint)Math.Max(0, game.Marker), (uint)Math.Max(0, game.Name) })
        {
            if (icon == 0 || badges.Contains(icon)) continue;
            if (PlainFate(icon) || icon is FateIcon or (>= 60500 and < 60600) or (>= 60720 and < 60740))
            {
                if (fate == 0 || PlainFate(fate)) fate = icon;
                continue;
            }

            if (icon is < 71000 or >= 72000) other = true;
            if (config.MarkerQuest) badges.Add(icon);
        }

        if (fate == 0 && raw->FateId != 0) fate = FateIcon;
        if (config.MarkerFate && fate != 0) badges.Add(fate);
        // Le jeu ne donne rien pour le bestiaire : on l'ajoute.
        if (config.MarkerHunt && !other && hunted.Contains(npc.NameId)) badges.Add(HuntIcon);
        return badges;
    }

    // Devant le nom, ou centrés au-dessus de toute la nameplate.
    private static void DrawBadges(NameplateConfig config, List<uint> badges, Vector2 min, Vector2 size, float global, float scale)
    {
        if (!config.ShowMarker || badges.Count == 0) return;
        var draw = ImGui.GetWindowDrawList();
        var side = Snap(config.MarkerSize * scale);
        var gap = Snap(2 * scale);
        // Compté depuis la barre : le nom, sa taille ou sa place n'y changent rien.
        var inside = Spot(config.MarkerPlace ?? FramePlace.Above, config.MarkerAlign, Vector2.Zero, size, new Vector2(badges.Count * (side + gap) - gap, side), 3 * scale) + new Vector2(config.MarkerX, config.MarkerY) * global;
        var at = min + new Vector2(Snap(inside.X), Snap(inside.Y));
        // À gauche, le premier reste contre la barre et les suivants s'éloignent.
        foreach (var icon in config.MarkerPlace is FramePlace.Left or FramePlace.LeftTop or FramePlace.LeftBottom ? Enumerable.Reverse(badges) : badges)
        {
            if (!Plugin.Textures.TryGetFromGameIcon(new GameIconLookup(icon), out var texture)) continue;
            draw.AddImage(texture.GetWrapOrEmpty().Handle, at, at + new Vector2(side), Vector2.Zero, Vector2.One, ImGui.GetColorU32(Vector4.One));
            at.X += side + gap;
        }
    }
}
