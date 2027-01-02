using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Game.ClientState.Conditions;
using FFXIVClientStructs.FFXIV.Client.Game;
using FFXIVClientStructs.FFXIV.Client.System.String;
using FFXIVClientStructs.FFXIV.Client.UI;

namespace JolieAuras;

// À côté d'un objectif « En mode de discussion Dire, saisir… » : un bouton qui écrit la phrase demandée dans ce canal.
public sealed partial class Overlay
{
    // Phrases de chaque quête, lues une seule fois.
    private readonly Dictionary<uint, List<QuestPhrases.Step>> questPhrases = new();
    private List<QuestPhrases.Step> saySteps = new();
    private DateTime sayRead = DateTime.MinValue;
    private double saidAt = -10;

    private unsafe void DrawQuestSay(List<(Vector2 Min, Vector2 Max)> covers)
    {
        if (!Config.QuestSay || Plugin.Condition[ConditionFlag.BetweenAreas]) return;
        var addon = Addons.Find("_ToDoList");
        if (addon == null || addon->RootNode == null || !addon->IsVisible) return;

        if ((DateTime.UtcNow - sayRead).TotalSeconds >= 1)
        {
            sayRead = DateTime.UtcNow;
            saySteps = ReadSaySteps();
        }

        if (saySteps.Count == 0) return;
        var texts = new List<ToDoText>();
        Collect(addon->RootNode, 1f, texts, new List<(Vector2, Vector2)>(), 0);

        var viewport = ImGui.GetMainViewport();
        var scale = addon->Scale;
        var size = new Vector2(MathF.Round(Math.Clamp(Config.QuestSaySize, 12, 48) * scale));
        // Une phrase à la fois : un double clic ne l'écrit pas deux fois.
        var ready = ImGui.GetTime() - saidAt > 2;
        var index = 0;
        foreach (var line in texts)
        {
            // Seuls les objectifs en cours sont dans la liste du jeu.
            var step = saySteps.FirstOrDefault(s => IsStep(line.Plain, s));
            if (step.Phrase == null) continue;

            var gap = 4 * scale;
            var left = line.Min.X - gap - size.X - (Theme.Led ? (line.Max.X - line.Min.X) * 0.1f : 0); // comme le bouton de téléportation
            var right = line.Max.X + gap;
            var x = Config.QuestSayRight ? right + size.X > viewport.Size.X ? left : right : left < 0 ? right : left;
            var at = viewport.Pos + new Vector2(x, (line.Min.Y + line.Max.Y - size.Y) / 2) + new Vector2(Config.QuestSayX, Config.QuestSayY) * scale;
            if (MapSquare($"##jolieaurasdire{index++}", at, size, scale, covers, $"Dire : {step.Phrase}\nPlace-toi d'abord à l'endroit indiqué par la quête.",
                    (draw, min, max, tint) => Bubble(draw, min, max, ready ? tint : ImGui.GetColorU32(new Vector4(0.45f, 0.45f, 0.45f, 0.8f)))).Left && ready)
            {
                saidAt = ImGui.GetTime();
                Say(step.Phrase);
            }
        }
    }

    // Le début de l'objectif et la phrase : le jeu ajoute parfois un compte (1/3) ou un nom de lieu.
    private static bool IsStep(string shown, QuestPhrases.Step step)
    {
        var start = PlainTitle(step.Start);
        var phrase = PlainTitle(step.Phrase);
        return phrase.Length > 0 && shown.Contains(phrase) && shown.Contains(start[..Math.Min(8, start.Length)]);
    }

    private unsafe List<QuestPhrases.Step> ReadSaySteps()
    {
        var result = new List<QuestPhrases.Step>();
        var quests = QuestManager.Instance();
        if (quests == null) return result;
        foreach (ref var quest in quests->NormalQuests) if (quest.QuestId != 0) result.AddRange(PhrasesOf(quest.QuestId + 65536u));
        foreach (ref var quest in quests->DailyQuests) if (quest.QuestId != 0) result.AddRange(PhrasesOf(quest.QuestId + 65536u));
        return result;
    }

    private List<QuestPhrases.Step> PhrasesOf(uint quest)
    {
        if (questPhrases.TryGetValue(quest, out var known)) return known;
        var steps = new List<QuestPhrases.Step>();
        try
        {
            if (Plugin.DataManager.GetExcelSheet<Lumina.Excel.Sheets.Quest>().TryGetRow(quest, out var row))
                steps = QuestPhrases.Read(Plugin.DataManager.Excel, row.Id.ExtractText(), Plugin.DataManager.GameData.Options.DefaultExcelLanguage);
        }
        catch (Exception exception)
        {
            Plugin.Log.Warning(exception, $"Textes de la quête {quest} illisibles");
        }

        return questPhrases[quest] = steps;
    }

    // « /say » est compris par le jeu dans toutes les langues.
    private static unsafe void Say(string phrase)
    {
        var ui = UIModule.Instance();
        if (ui == null) return;
        var message = Utf8String.FromString("/say " + phrase);
        ui->ProcessChatBoxEntry(message);
        message->Dtor(true);
    }

    // Bulle de discussion avec ses trois points.
    private static void Bubble(ImDrawListPtr draw, Vector2 min, Vector2 max, uint color)
    {
        var size = max - min;
        var low = min + size * new Vector2(1, 0.74f);
        draw.AddRectFilled(min + size * new Vector2(0, 0.06f), low, color, size.X * 0.2f);
        draw.AddTriangleFilled(min + size * new Vector2(0.2f, 0.7f), min + size * new Vector2(0.2f, 1f), min + size * new Vector2(0.52f, 0.7f), color);
        for (var i = 0; i < 3; i++) draw.AddCircleFilled(min + size * new Vector2(0.25f + i * 0.25f, 0.4f), MathF.Max(1, size.X * 0.075f), 0xFF262626, 12);
    }
}
