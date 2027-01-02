using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Game.ClientState.Conditions;
using Dalamud.Interface.Textures;
using FFXIVClientStructs.FFXIV.Client.Game;
using FFXIVClientStructs.FFXIV.Client.Game.UI;
using FFXIVClientStructs.FFXIV.Component.GUI;

namespace JolieAuras;

// À côté de chaque quête suivie à l'écran : un bouton qui téléporte à l'éthérite la plus proche de son objectif.
public sealed partial class Overlay
{
    private const uint TeleportAction = 5;
    private static readonly Vector4 CrystalBlue = new(0.5f, 0.84f, 1, 1), CrystalRing = new(0.95f, 0.77f, 0.38f, 1);

    private readonly record struct QuestStop(uint Quest, string Name, string Plain, uint Aetheryte, string Place, uint Cost);
    // Titre d'une ligne de la liste : le texte et l'icône de la quête qui l'accompagne.
    private readonly record struct ToDoText(string Plain, Vector2 Min, Vector2 Max);

    // Jolie-UI récrit cette liste dans sa police : il dit où se trouve chaque texte.
    private static readonly Dalamud.Plugin.Ipc.ICallGateSubscriber<Dictionary<nint, Vector4>> Rewritten = Plugin.PluginInterface.GetIpcSubscriber<Dictionary<nint, Vector4>>("JolieUI.Quests");

    private static Vector4? WrittenAt(nint node)
    {
        try { return Rewritten.HasFunction && Rewritten.InvokeFunc().TryGetValue(node, out var at) ? at : null; }
        catch (Dalamud.Plugin.Ipc.Exceptions.IpcError) { return null; } // parti entre-temps
    }

    // Lit les décors du jeu : préparé à part, une seule fois, pour ne pas figer l'image.
    private Task<AetheryteFinder>? finderLoad;
    private List<QuestStop> questStops = new();
    private DateTime questStopsRead = DateTime.MinValue;
    private uint teleportListZone;

    private unsafe void DrawQuestTeleport(List<(Vector2 Min, Vector2 Max)> covers)
    {
        if (!Config.QuestTeleport) return;
        if (Plugin.Condition[ConditionFlag.BoundByDuty] || Plugin.Condition[ConditionFlag.BetweenAreas]) return;
        var addon = Addons.Find("_ToDoList");
        if (addon == null || addon->RootNode == null || !addon->IsVisible) return;

        if ((DateTime.UtcNow - questStopsRead).TotalSeconds >= 1)
        {
            questStopsRead = DateTime.UtcNow;
            questStops = ReadQuestStops();
        }

        if (questStops.Count == 0) return;
        var texts = new List<ToDoText>();
        Collect(addon->RootNode, 1f, texts, new List<(Vector2, Vector2)>(), 0);

        var viewport = ImGui.GetMainViewport();
        var scale = addon->Scale;
        var size = new Vector2(MathF.Round(Math.Clamp(Config.QuestTeleportSize, 12, 48) * scale));
        var ready = ActionManager.Instance()->GetActionStatus(ActionType.Action, TeleportAction) == 0;
        foreach (var stop in questStops)
        {
            var line = texts.FirstOrDefault(t => IsTitle(t.Plain, stop.Plain));
            if (line.Plain == null) continue;

            var gap = 4 * scale;
            var left = line.Min.X - gap - size.X;
            var right = line.Max.X + gap;
            // Du côté choisi, sauf si le bouton sortait de l'écran.
            var x = Config.QuestTeleportRight ? right + size.X > viewport.Size.X ? left : right : left < 0 ? right : left;
            var at = viewport.Pos + new Vector2(x, (line.Min.Y + line.Max.Y - size.Y) / 2) + new Vector2(Config.QuestTeleportX, Config.QuestTeleportY) * scale;
            var tip = $"Téléportation : {stop.Place}" + (stop.Cost > 0 ? $" ({stop.Cost} gils)" : string.Empty) + (ready ? string.Empty : "\nImpossible pour le moment");
            if (MapSquare($"##jolieaurasquest{stop.Quest}", at, size, scale, covers, tip,
                    (draw, min, max, tint) => Crystal(draw, min, max, ready ? (Config.QuestTeleportThemed ? Ui.Gold : CrystalBlue) with { W = (tint >> 24) / 255f } : new Vector4(0.45f, 0.45f, 0.45f, 0.8f), ready && !Config.QuestTeleportThemed)).Left && ready)
            {
                var telepo = Telepo.Instance();
                if (telepo == null) continue;
                telepo->UpdateAetheryteList();
                if (!telepo->Teleport(stop.Aetheryte, 0)) Plugin.Log.Warning($"Téléportation refusée par le jeu : {stop.Place}");
            }
        }
    }

    // Un cristal d'éthérite, bleu ciel ou à la couleur du thème : la grande pierre taillée, et deux éclats qui flottent autour. Le bleu a un reflet et une bague dorée.
    private static void Crystal(ImDrawListPtr draw, Vector2 min, Vector2 max, Vector4 color, bool ring)
    {
        var size = max - min;
        Vector2 At(float x, float y) => min + size * new Vector2(x, y);
        uint Shade(float light) => ImGui.GetColorU32(new Vector4(color.X * light, color.Y * light, color.Z * light, color.W));
        draw.AddQuadFilled(At(0.5f, 0), At(0.5f, 0.42f), At(0.5f, 1), At(0.24f, 0.36f), Shade(1));
        draw.AddQuadFilled(At(0.5f, 0), At(0.76f, 0.36f), At(0.5f, 1), At(0.5f, 0.42f), Shade(0.62f));
        draw.AddQuadFilled(At(0.1f, 0.5f), At(0.19f, 0.66f), At(0.1f, 0.88f), At(0.01f, 0.66f), Shade(0.8f));
        draw.AddQuadFilled(At(0.9f, 0.5f), At(0.99f, 0.66f), At(0.9f, 0.88f), At(0.81f, 0.66f), Shade(0.8f));
        if (!ring) return;
        draw.AddTriangleFilled(At(0.5f, 0), At(0.5f, 0.42f), At(0.24f, 0.36f), ImGui.GetColorU32(new Vector4(0.78f, 0.94f, 1, color.W)));
        draw.AddQuadFilled(At(0.27f, 0.45f), At(0.5f, 0.53f), At(0.5f, 0.66f), At(0.325f, 0.58f), ImGui.GetColorU32(CrystalRing with { W = color.W }));
        draw.AddQuadFilled(At(0.5f, 0.53f), At(0.73f, 0.45f), At(0.675f, 0.58f), At(0.5f, 0.66f), ImGui.GetColorU32(new Vector4(0.68f, 0.55f, 0.27f, color.W)));
    }

    // Quêtes acceptées dont l'objectif a une éthérite débloquée à proximité.
    private unsafe List<QuestStop> ReadQuestStops()
    {
        var result = new List<QuestStop>();
        var quests = QuestManager.Instance();
        var map = Map.Instance();
        var state = UIState.Instance();
        var telepo = Telepo.Instance();
        if (quests == null || map == null || state == null || telepo == null) return result;
        if (finderLoad == null)
        {
            finderLoad = Task.Run(() => new AetheryteFinder(Plugin.DataManager.GameData));
            finderLoad.ContinueWith(t => Plugin.Log.Error(t.Exception!, "Lecture des passages entre zones impossible"), TaskContinuationOptions.OnlyOnFaulted);
        }

        if (!finderLoad.IsCompletedSuccessfully) return result;
        var finder = finderLoad.Result;

        // Les prix dépendent de la zone où l'on se trouve : liste relue à chaque changement.
        if (teleportListZone != Plugin.ClientState.TerritoryType)
        {
            teleportListZone = Plugin.ClientState.TerritoryType;
            telepo->UpdateAetheryteList();
        }

        var names = Plugin.DataManager.GetExcelSheet<Lumina.Excel.Sheets.Quest>();
        foreach (var quest in quests->NormalQuests)
        {
            if (quest.QuestId == 0) continue;
            var id = quest.QuestId + 65536u;
            if (!names.TryGetRow(id, out var row)) continue;

            // Les repères que le jeu met sur la carte ; à défaut, les lieux écrits dans la quête pour l'étape en cours.
            var places = new List<(uint Territory, Vector3 At)>();
            foreach (ref var marker in map->QuestMarkers)
            {
                if ((marker.ObjectiveId & 0xFFFF) != quest.QuestId) continue;
                foreach (ref var point in marker.MarkerData.AsSpan())
                    if (point.TerritoryTypeId != 0) places.Add((point.TerritoryTypeId, new Vector3(point.Position.X, point.Position.Y, point.Position.Z)));
            }

            places.AddRange(finder.QuestPlaces(id, quest.Sequence));
            var aetheryte = places.Select(p => finder.Nearest(p.Territory, p.At, a => UIState.Instance()->IsAetheryteUnlocked(a))).FirstOrDefault(a => a != 0);
            if (aetheryte == 0) continue;

            uint cost = 0;
            foreach (ref var info in telepo->TeleportList.AsSpan())
                if (info.AetheryteId == aetheryte && info.SubIndex == 0) { cost = info.GilCost; break; }
            var name = row.Name.ExtractText();
            result.Add(new QuestStop(id, name, PlainTitle(name), aetheryte, finder.NameOf(aetheryte), cost));
        }

        return result;
    }

    // Seulement les lettres et les chiffres : les symboles et retours à la ligne du jeu ne gênent pas la comparaison.
    private static string PlainTitle(string text) => new(text.Where(char.IsLetterOrDigit).Select(char.ToLowerInvariant).ToArray());

    private static bool IsTitle(string shown, string title) =>
        title.Length > 0 && ((shown.Contains(title) && shown.Length <= title.Length + 12)
                             || (shown.Length >= 12 && title.StartsWith(shown))); // titre coupé par le jeu

    // Tous les textes visibles de la liste, avec leur place à l'écran (élargie aux petites icônes de la même ligne).
    private static unsafe void Collect(AtkResNode* node, float scale, List<ToDoText> texts, List<(Vector2 Min, Vector2 Max)> images, int depth)
    {
        if (depth > 12) return;
        for (; node != null; node = node->PrevSiblingNode)
        {
            if (!node->IsVisible()) continue;
            var own = scale * node->ScaleX;
            var min = new Vector2(node->ScreenX, node->ScreenY);
            if (node->Type == NodeType.Text)
            {
                var text = (AtkTextNode*)node;
                var plain = PlainTitle(new Lumina.Text.ReadOnly.ReadOnlySeStringSpan(text->NodeText.AsSpan()).ExtractText());
                if (plain.Length == 0) continue;
                ushort width = 0, height = 0;
                text->GetTextDrawSize(&width, &height, null, 0, -1, false);
                var drawn = Math.Min(width, node->Width) * own;
                var tall = Math.Clamp(height, (ushort)1, Math.Max((ushort)1, node->Height)) * own;
                var room = node->Width * own - drawn;
                // Alignement du jeu : 0 à 8, trois colonnes (gauche, centre, droite).
                min.X += ((int)text->AlignmentType % 3) switch { 1 => room / 2, 2 => room, _ => 0 };
                // Les lettres minuscules sont un peu plus bas que le milieu de la ligne.
                texts.Add(WrittenAt((nint)node) is { } at
                    ? new ToDoText(plain, new Vector2(at.X, at.Y + text->FontSize * own * 0.08f), new Vector2(at.Z, at.W + text->FontSize * own * 0.08f))
                    : new ToDoText(plain, min, min + new Vector2(drawn, tall)));
            }
            else if (node->Type == NodeType.Image)
            {
                if (node->Width is > 0 and <= 40) images.Add((min, min + new Vector2(node->Width, node->Height) * own));
            }
            else if ((int)node->Type >= 1000)
            {
                var component = ((AtkComponentNode*)node)->Component;
                if (component == null) continue;
                var inTexts = new List<ToDoText>();
                var inImages = new List<(Vector2 Min, Vector2 Max)>();
                Collect(component->UldManager.RootNode, own, inTexts, inImages, depth + 1);
                foreach (var t in inTexts)
                {
                    var (a, b) = (t.Min, t.Max);
                    foreach (var (iMin, iMax) in inImages)
                        if (iMin.Y < t.Max.Y && iMax.Y > t.Min.Y) { a.X = MathF.Min(a.X, iMin.X); b.X = MathF.Max(b.X, iMax.X); }
                    texts.Add(t with { Min = a, Max = b });
                }
            }

            if ((int)node->Type < 1000 && node->ChildNode != null) Collect(node->ChildNode, own, texts, images, depth + 1);
        }
    }
}
