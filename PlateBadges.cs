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

// Badges d'une nameplate : quête, ALÉA, bestiaire, rang.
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

    // Quêtes : au-dessus, comme le jeu. Le reste : à côté de la barre.
    private unsafe (List<uint> Quests, List<uint> Badges) BadgesOf(NameplateConfig config, IBattleNpc npc)
    {
        List<uint> quests = new(), badges = new();
        if (!config.ShowMarker && !config.MarkerQuest) return (quests, badges);
        var raw = (GameObjectStruct*)npc.Address;
        gameBadges.TryGetValue(npc.Address, out var game);
        // Un seul badge d'ALÉA : celui de la carte, avec son sigle ; sinon celui du jeu, puis le badge vide.
        var fate = raw->FateId != 0 ? Plugin.Fates.FirstOrDefault(f => f.FateId == raw->FateId)?.MapIconId ?? 0 : 0;
        var other = false;
        foreach (var (icon, name) in new[] { ((uint)Math.Max(0, (int)raw->NamePlateIconId), false), ((uint)Math.Max(0, game.Marker), false), ((uint)Math.Max(0, game.Name), true) })
        {
            if (icon == 0 || badges.Contains(icon) || quests.Contains(icon)) continue;
            if (PlainFate(icon) || icon is FateIcon or (>= 60500 and < 60600) or (>= 60720 and < 60740))
            {
                if (fate == 0 || PlainFate(fate)) fate = icon;
                continue;
            }

            if (icon is < 71000 or >= 72000) other = true;
            if (!name && config.MarkerQuest) quests.Add(icon);
            // Statut d'un joueur (novice, mentor...) resté sur une nameplate que le jeu réutilise : pas pour un ennemi.
            if (name && config.ShowMarker && config.MarkerRank && (icon is < 61500 or >= 61600)) badges.Add(icon);
        }

        if (fate == 0 && raw->FateId != 0) fate = FateIcon;
        if (!config.ShowMarker) return (quests, badges);
        if (config.MarkerFate && fate != 0) badges.Add(fate);
        // Le jeu ne donne rien pour le bestiaire : on l'ajoute.
        if (config.MarkerHunt && !other && hunted.Contains(npc.NameId)) badges.Add(HuntIcon);
        return (quests, badges);
    }

    // Certaines icônes du jeu (objectif de quête) sont toutes petites au milieu d'une grande image vide : on ne garde que le dessin.
    private static readonly Dictionary<uint, (Vector2 From, Vector2 To)> iconArt = new();

    private static (Vector2 From, Vector2 To) ArtOf(uint icon)
    {
        if (iconArt.TryGetValue(icon, out var known)) return known;
        var whole = (Vector2.Zero, Vector2.One);
        try
        {
            var path = $"ui/icon/{icon / 1000 * 1000:000000}/{icon:000000}";
            var file = Plugin.DataManager.GetFile<Lumina.Data.Files.TexFile>(path + "_hr1.tex") ?? Plugin.DataManager.GetFile<Lumina.Data.Files.TexFile>(path + ".tex");
            if (file == null) return iconArt[icon] = whole;
            int wide = file.Header.Width, high = file.Header.Height, left = wide, top = high, right = -1, low = -1;
            var pixels = file.ImageData;
            for (var y = 0; y < high; y++)
                for (var x = 0; x < wide; x++)
                    if (pixels[(y * wide + x) * 4 + 3] > 40)
                        (left, top, right, low) = (Math.Min(left, x), Math.Min(top, y), Math.Max(right, x), Math.Max(low, y));
            if (right < left) return iconArt[icon] = whole;
            // Toujours un carré : l'icône n'est pas déformée.
            var side = Math.Min(Math.Min(wide, high), Math.Max(right - left, low - top) + 1 + wide / 32);
            var corner = new Vector2(Math.Clamp((left + right + 1 - side) / 2f, 0, wide - side), Math.Clamp((top + low + 1 - side) / 2f, 0, high - side));
            var size = new Vector2(wide, high);
            return iconArt[icon] = (corner / size, (corner + new Vector2(side)) / size);
        }
        catch { return iconArt[icon] = whole; }
    }

    private static void DrawArt(ImDrawListPtr draw, uint icon, Vector2 at, float side)
    {
        if (!Plugin.Textures.TryGetFromGameIcon(new GameIconLookup(icon), out var texture)) return;
        var (from, to) = ArtOf(icon);
        draw.AddImage(texture.GetWrapOrEmpty().Handle, at, at + new Vector2(side), from, to, ImGui.GetColorU32(Vector4.One));
    }

    // Au-dessus du nom et des effets, au milieu.
    private static void DrawQuests(NameplateConfig config, List<uint> quests, Vector2 min, float wide, float top, float global, float scale)
    {
        if (quests.Count == 0) return;
        var side = Snap(config.QuestSize * scale);
        var gap = Snap(2 * scale);
        var at = new Vector2(Snap(min.X + (wide - quests.Count * (side + gap) + gap) / 2 + config.QuestX * global), Snap(top - side - 3 * scale + config.QuestY * global));
        foreach (var icon in quests)
        {
            DrawArt(ImGui.GetWindowDrawList(), icon, at, side);
            at.X += side + gap;
        }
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
            DrawArt(draw, icon, at, side);
            at.X += side + gap;
        }
    }
}
