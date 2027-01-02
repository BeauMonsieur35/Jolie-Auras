using System.Globalization;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Game.Chat;
using Dalamud.Game.ClientState.Conditions;
using Dalamud.Game.ClientState.Objects.Types;
using Dalamud.Interface.Utility;

namespace JolieAuras;

// Prochaines capacités du boss, en barres, d'après les chronologies de cactbot.
public sealed class BossBarConfig
{
    public bool Enabled { get; set; }
    public Vector2 Position { get; set; } = new(500, 250);
    // Icônes qui descendent dans une colonne, à la place des barres.
    public bool Fall { get; set; }
    public int IconSize { get; set; } = 50;
    public MechanicStyle IconStyle { get; set; }
    // Barres : la même icône au début de chaque barre, à sa hauteur.
    public bool BarIcons { get; set; } = true;
    [Newtonsoft.Json.JsonIgnore] public bool Icons => Fall || BarIcons;
    public int FallHeight { get; set; } = 500;
    public Vector4 ColumnColor { get; set; } = new(1f, 0.99f, 0.96f, 0.75f);
    public bool NamesLeft { get; set; }
    public int Width { get; set; } = 280;
    public int Height { get; set; } = 26;
    public int Alpha { get; set; } = 100;
    public int Rows { get; set; } = 5;
    public int Gap { get; set; } = 4;
    // La prochaine en bas : les suivantes montent.
    public bool Upward { get; set; }
    // Secondes à l'avance.
    public int Ahead { get; set; } = 30;
    // Sans les capacités des renforts.
    public bool BossOnly { get; set; }
    // Avec les petites attaques que le boss répète sans arrêt.
    public bool Small { get; set; }
    // Icônes corrigées d'après qui est touché pendant tes combats.
    public bool Learn { get; set; } = true;

    public string Texture { get; set; } = string.Empty;
    public Vector4 Color { get; set; } = new(0.25f, 0.48f, 0.78f, 1f);
    public Vector4 SoonColor { get; set; } = new(0.86f, 0.25f, 0.22f, 1f);
    public int Soon { get; set; } = 5;
    public Vector4 BackColor { get; set; } = new(0.184f, 0.18f, 0.18f, 0.9f);
    public bool Drain { get; set; }
    public bool Border { get; set; } = true;
    public int BorderWidth { get; set; } = 1;
    public Vector4 BorderColor { get; set; } = new(0, 0, 0, 1);

    public bool ShowName { get; set; } = true;
    public CdText Name { get; set; } = new() { Font = Fonts.Expressway, Points = 18 };
    public Align NameAlign { get; set; } = Align.Start;
    public bool ShowTime { get; set; } = true;
    public CdText Time { get; set; } = new() { Font = Fonts.Expressway, Points = 18 };
    public Align TimeAlign { get; set; } = Align.End;
}

public sealed partial class Overlay
{
    private TimelineRun? bossRun;
    private uint bossZone = uint.MaxValue;
    private Vector2? bossDrag;
    private readonly Dictionary<ulong, (uint Action, float Total)> bossCasts = new();
    private readonly Dictionary<TimelineEntry, string> bossNames = new();
    internal bool ActConnected => meter.ActConnected;

    private readonly MechanicLearner learner = new();
    private static string LearnedPath => Path.Combine(Plugin.PluginInterface.GetPluginConfigDirectory(), "Mecaniques.json");
    private Dictionary<uint, uint> learnParty = new();
    private double learnPartyAt;
    private bool learnFighting;
    internal BossLog BossLog { get; } = new(BossLog.DefaultFolder);
    private uint recordZone;

    private static double Clock => Environment.TickCount64 / 1000.0;

    private void StartBoss()
    {
        if (Config.BossBars is { Enabled: true, Learn: true }) LoadLearned();
        MeterClient.EnemyLine += OnBossLine;
        MeterClient.ActionUsed += OnBossAction;
        Plugin.Chat.LogMessage += OnBossMessage;
    }

    private bool learnLoaded;

    private void LoadLearned()
    {
        if (learnLoaded) return;
        learnLoaded = true;
        learner.Load(LearnedPath);
    }

    private void StopBoss()
    {
        BossLog.Dispose();
        learner.Save(LearnedPath);
        Mechanics.Learner = null;
        MeterClient.EnemyLine -= OnBossLine;
        MeterClient.ActionUsed -= OnBossAction;
        Plugin.Chat.LogMessage -= OnBossMessage;
    }

    // Source principale : les lignes d'IINACT. Sans lui, les trois mêmes informations sont lues dans le jeu.
    private void OnBossLine(string[] line)
    {
        if (BossLog.Running) BossLog.Line(line, LearnParty(), EnemyName);
        if (bossRun is not { } run || line.Length < 5) return;
        static uint Hex(string text) => uint.TryParse(text, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var v) ? v : 0;
        if (line[0] == "41") run.Message(Hex(line[3]), line.Skip(4).Take(3).Select(Hex).ToArray(), Clock);
        else
        {
            run.Sync(line[0] == "20" ? "StartsUsing" : "Ability", Hex(line[4]), Clock);
            if (Config.BossBars.Learn && line[0] != "20") learner.Line(line, Clock, LearnParty().Count, id => learnParty.TryGetValue(id, out var job) ? job : null);
        }
    }

    // Le groupe et ses jobs, relus toutes les deux secondes. Les morts ne comptent pas.
    private Dictionary<uint, uint> LearnParty()
    {
        if (Clock - learnPartyAt < 2) return learnParty;
        learnPartyAt = Clock;
        learnParty = new Dictionary<uint, uint>();
        foreach (var member in cooldownBook.Members())
            if (Plugin.Objects.SearchByEntityId(member.Id) is IBattleChara { CurrentHp: > 0 }) learnParty[member.Id] = member.Job;
        return learnParty;
    }

    private void OnBossAction(uint caster, uint action)
    {
        if (!MeterClient.FromAct && caster >> 28 == 4) bossRun?.Sync("Ability", action, Clock);
    }

    private void OnBossMessage(ILogMessage message)
    {
        if (MeterClient.FromAct || bossRun == null) return;
        var values = new List<uint>();
        for (var i = 0; i < message.ParameterCount; i++)
            if (message.TryGetIntParameter(i, out var value)) values.Add((uint)value);
        bossRun.Message(message.LogMessageId, values, Clock);
    }

    // Numéro de l'ennemi dans le jeu, le même dans toutes les langues. Null : familier ou chocobo d'un joueur.
    private static uint? EnemyName(uint id) => Plugin.Objects.SearchByEntityId(id) is not IBattleNpc npc ? 0 : npc.OwnerId >> 28 == 1 ? null : npc.NameId;

    // Dans les donjons, défis et raids seulement. Marche aussi quand la chronologie est éteinte.
    private void RecordBoss()
    {
        uint zone = Config.RecordFights && !Plugin.ClientState.IsPvP && Plugin.Condition[ConditionFlag.BoundByDuty] ? Plugin.ClientState.TerritoryType : 0;
        if (zone != recordZone)
        {
            recordZone = zone;
            if (zone == 0) BossLog.Stop();
            else BossLog.Start(zone, DateTime.Now, typeof(Overlay).Assembly.GetName().Version?.ToString() ?? string.Empty);
        }

        if (zone == 0) return;
        if (!Config.BossBars.Enabled) meter.ReadEnemies();
        BossLog.Fight(Plugin.Condition[ConditionFlag.InCombat]);
    }

    private void FollowBoss()
    {
        uint zone = Plugin.ClientState.TerritoryType;
        if (zone != bossZone)
        {
            bossZone = zone;
            bossCasts.Clear();
            bossNames.Clear();
            bossRun = Timeline.ForZone(zone) is { } timeline ? new TimelineRun(timeline) : null;
        }

        bossRun?.SetCombat(Plugin.Condition[ConditionFlag.InCombat], Clock);
        meter.ReadEnemies();
        if (Config.BossBars.Learn) LoadLearned();
        Mechanics.Learner = Config.BossBars.Learn ? learner : null;
        learner.Update(Clock);
        // Enregistré à la fin de chaque combat.
        var fighting = Plugin.Condition[ConditionFlag.InCombat];
        if (learnFighting && !fighting) learner.Save(LearnedPath);
        learnFighting = fighting;
        if (bossRun is not { } run) return;
        if (!MeterClient.FromAct)
            foreach (var thing in Plugin.Objects)
            {
                if (thing is not IBattleNpc npc) continue;
                if (!npc.IsCasting) { bossCasts.Remove(npc.GameObjectId); continue; }
                var cast = (npc.CastActionId, npc.TotalCastTime);
                if (bossCasts.TryGetValue(npc.GameObjectId, out var known) && known == cast) continue;
                bossCasts[npc.GameObjectId] = cast;
                run.Sync("StartsUsing", npc.CastActionId, Clock, null, npc.CurrentCastTime);
            }

        run.Update(Clock);
    }

    // Nom dans la langue du jeu, cherché une seule fois par ligne.
    private string BossName(TimelineEntry entry)
    {
        if (bossNames.TryGetValue(entry, out var name)) return name;
        static string Read(Dalamud.Game.ClientLanguage? language, uint id) => Plugin.DataManager.GetExcelSheet<Lumina.Excel.Sheets.Action>(language).TryGetRow(id, out var row) ? row.Name.ExtractText() : string.Empty;
        return bossNames[entry] = entry.NameIn(id => (Read(Dalamud.Game.ClientLanguage.English, id), Read(null, id)));
    }

    private static Vector2 BossSize(BossBarConfig c, int rows) => c.Fall ? FallSize(c) : new Vector2(c.Width, rows * c.Height + (rows - 1) * c.Gap) * ImGuiHelpers.GlobalScale;

    private void DrawBoss(List<(Vector2 Min, Vector2 Max)> covers)
    {
        var c = Config.BossBars;
        RecordBoss();
        if (!c.Enabled) { (bossRun, bossZone) = (null, uint.MaxValue); return; }
        FollowBoss();
        List<(string Name, float Left, Mechanic Kind, int Key)> rows;
        // Chute : un peu plus loin, pour savoir d'avance lesquelles seront côte à côte.
        var horizon = c.Fall ? c.Ahead + 6 : c.Ahead;
        if (!Config.Locked)
        {
            // Déverrouillé : un exemple qui défile.
            var names = new[] { ("Tank buster", Mechanic.Tank, 3), ("Dégâts de zone", Mechanic.All, 9), ("Explosion", Mechanic.Zone, 15), ("Se regrouper", Mechanic.Stack, 21), ("Souffle", Mechanic.Zone, 27), ("Poison", Mechanic.Puddle, 27), ("Regard", Mechanic.Look, 34), ("S'écarter", Mechanic.Spread, 41), ("Charge", Mechanic.Push, 48), ("Chaînes", Mechanic.Tether, 54), ("Prison", Mechanic.Prison, 60), ("Coup mortel", Mechanic.Death, 66) };
            const int turn = 72;
            rows = names.Select((n, i) => (n.Item1, (float)((n.Item3 - ImGui.GetTime() % turn + turn) % turn), n.Item2, i)).Where(r => r.Item2 <= horizon).OrderBy(r => r.Item2).ToList();
        }
        else rows = bossRun?.Upcoming(Clock, horizon).Where(u => (!c.BossOnly || u.Entry.Boss) && (c.Small || !u.Entry.Small)).Select(u => (BossName(u.Entry), (float)u.Left, c.Icons ? Mechanics.Of(u.Entry) : Mechanic.Other, u.Entry.GetHashCode())).ToList() ?? new();
        // Le même sort peut revenir deux fois à l'avance (boucle) : chacun glisse de son côté.
        for (var i = rows.Count - 1; i > 0; i--)
            if (rows.FindIndex(r => r.Key == rows[i].Key) < i) rows[i] = rows[i] with { Key = HashCode.Combine(rows[i].Key, rows.Take(i).Count(r => r.Key == rows[i].Key)) };
        if (!c.Fall && rows.Count > c.Rows) rows.RemoveRange(c.Rows, rows.Count - c.Rows);

        var viewport = ImGui.GetMainViewport();
        var full = BossSize(c, c.Rows);
        var at = viewport.Pos + new Vector2(Snap(c.Position.X), Snap(c.Position.Y));
        if (covers.Any(o => at.X < o.Max.X && at.X + full.X > o.Min.X && at.Y < o.Max.Y && at.Y + full.Y > o.Min.Y)) return;
        // Rien à montrer : surtout ne pas préparer de fenêtre, la suivante prendrait sa taille (tout l'écran).
        if (rows.Count > 0) DrawBossRows(c, at, rows);
        if (!Config.Locked) DragModule("boss", at, full, c.Position, ref bossDrag, p => c.Position = p);
    }

    private void DrawBossRows(BossBarConfig c, Vector2 at, List<(string Name, float Left, Mechanic Kind, int Key)> rows)
    {
        using var plain = Looks.Aside(); // la chronologie garde son allure, quel que soit le thème
        var scale = ImGuiHelpers.GlobalScale;
        var viewport = ImGui.GetMainViewport();
        ImGuiHelpers.ForceNextWindowMainViewport();
        ImGui.SetNextWindowPos(viewport.Pos, ImGuiCond.Always);
        ImGui.SetNextWindowSize(viewport.Size, ImGuiCond.Always);
        ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, Vector2.Zero);
        if (ImGui.Begin("##jolieboss", ImGuiWindowFlags.NoDecoration | ImGuiWindowFlags.NoBackground | ImGuiWindowFlags.NoInputs | ImGuiWindowFlags.NoSavedSettings | ImGuiWindowFlags.NoFocusOnAppearing | ImGuiWindowFlags.NoNav | ImGuiWindowFlags.NoMove | ImGuiWindowFlags.NoBringToFrontOnFocus))
        {
            ImGui.PushStyleVar(ImGuiStyleVar.Alpha, Math.Clamp(c.Alpha, 10, 100) / 100f);
            var size = new Vector2(MathF.Round(c.Width * scale), MathF.Round(c.Height * scale));
            if (c.Fall) DrawFall(c, at, rows);
            else for (var i = 0; i < rows.Count; i++)
            {
                var (name, left, kind, _) = rows[i];
                var min = at + new Vector2(0, MathF.Round((c.Upward ? c.Rows - 1 - i : i) * (c.Height + c.Gap) * scale));
                var max = min + size;
                var part = Math.Clamp(left / Math.Max(1, c.Ahead), 0, 1);
                if (c.BarIcons)
                {
                    // Prise dans la largeur : la barre garde sa taille et sa place.
                    var side = min + new Vector2(size.Y);
                    BossIcon(c.IconStyle, c.Color, kind, min, side, 0);
                    IconRim(c.Border, min, side, c.BorderWidth * scale, c.BorderColor);
                    min.X = side.X + MathF.Round(2 * scale);
                }

                var box = max - min;
                Looks.Fill(ImGui.GetWindowDrawList(), min, max, min, max, ImGui.GetColorU32(c.BackColor));
                PlateFill(c.Texture, min, max, c.Drain ? part : 1 - part, left <= c.Soon ? c.SoonColor : c.Color);
                FrameEdge(c.Border, min, max, c.BorderWidth * scale, c.BorderColor);
                var pad = 6 * scale;
                var room = box.X - 2 * pad;
                if (c.ShowTime)
                {
                    var wide = PlateText(c.Time, BossTime(left), min, box, pad, c.TimeAlign, 1, c.Time.Color).Width;
                    if (c.TimeAlign != c.NameAlign) room -= wide + pad;
                }

                if (c.ShowName) PlateText(c.Name, name, min, box, pad, c.NameAlign, 1, c.Name.Color, room);
            }

            ImGui.PopStyleVar();
        }

        ImGui.End();
        ImGui.PopStyleVar();
    }

    // Pour la page de réglages : la zone actuelle est-elle connue ?
    internal string BossState() => bossRun == null ? "Aucune chronologie pour cette zone." : bossRun.Running ? "Combat suivi en ce moment." : "Chronologie prête pour cette zone.";
}

public sealed partial class SettingsWindow
{
    private int shared;
    private double sharedAt = -10;

    private void DrawBossPage()
    {
        var c = Config.BossBars;
        void Look() =>
            Pick("Style des icônes", new[] { "Couleurs", "Doré", "Plein", "Rétro" }, (int)c.IconStyle, v => c.IconStyle = (MechanicStyle)v,
                "Couleurs et Plein : la couleur dit quoi faire.\nRouge : ça fait mal. Doré : change de place. Turquoise : avec les autres. Violet : on te déplace. Bleu : réagis vite.");

        Ui.Columns();
        Ui.Card("Apparence", "Barres : une barre par capacité.\nChute : des icônes descendent, et le sort part quand elles touchent la ligne du bas.");
        Seg("Style", new[] { "Barres", "Chute" }, c.Fall ? 1 : 0, v => c.Fall = v == 1);
        if (c.Fall)
        {
            Look();
            Num("Taille des icônes", c.IconSize, 24, 96, v => c.IconSize = v);
            Num("Hauteur", c.FallHeight, 150, 1200, v => c.FallHeight = v);
        }
        else
        {
            Num("Largeur", c.Width, 50, 1000, v => c.Width = v);
            Num("Hauteur", c.Height, 4, 100, v => c.Height = v);
            Tog("Icône", c.BarIcons, v => c.BarIcons = v, "Au début de chaque barre, à sa hauteur : tank buster, zone, se regrouper...");
            if (c.BarIcons || Ui.Collecting) Look();
        }

        Num("Opacité", c.Alpha, 10, 100, v => c.Alpha = v, format: "%d %%");
        if (c.Fall) One("Colonne", c.ColumnColor, v => c.ColumnColor = v);
        else
        {
            One("Couleur", c.Color, v => c.Color = v);
            One("Fond", c.BackColor, v => c.BackColor = v);
            Texture(c.Texture, v => c.Texture = v);
        }

        Edge("Bordure", c.Border, v => c.Border = v, c.BorderWidth, 6, v => c.BorderWidth = v, c.BorderColor, v => c.BorderColor = v);
        if (!c.Fall) Seg("Remplissage", new[] { "Se remplit", "Se vide" }, c.Drain ? 1 : 0, v => c.Drain = v == 1);
        Ui.EndCard();

        PositionCard("boss");
        Ui.Card("Bientôt", "La couleur change juste avant la capacité.");
        Num("Durée", c.Soon, 0, 15, v => c.Soon = v, format: "%d s");
        One("Couleur", c.SoonColor, v => c.SoonColor = v);
        Ui.EndCard();

        Ui.SecondColumn();
        Ui.Card("Capacités", plugin.Display.BossState() + "\nRien ne s'affiche contre les monstres hors boss.");
        Num("À l'avance", c.Ahead, 5, 60, v => c.Ahead = v, format: "%d s");
        if (!c.Fall)
        {
            Num("Nombre de barres", c.Rows, 1, 12, v => c.Rows = v);
            Num("Écart", c.Gap, 0, 40, v => c.Gap = v);
            Seg("La prochaine", new[] { "En haut", "En bas" }, c.Upward ? 1 : 0, v => c.Upward = v == 1);
        }

        Tog("Boss seulement", c.BossOnly, v => c.BossOnly = v, "Sans les capacités des renforts qui apparaissent pendant le combat.");
        Tog("Petites attaques", c.Small, v => c.Small = v, "Les attaques sans incantation que le boss répète toutes les 3 à 5 secondes, comme « Feu » de Sire Charibert.");
        if (c.Icons) Tog("Apprendre de mes combats", c.Learn, v => c.Learn = v, "Regarde qui est touché par chaque sort et corrige les icônes : tank buster, dégâts sur tout le monde, se regrouper, s'écarter, repoussée, prison, coup mortel.\nIl faut IINACT et un groupe d'au moins quatre personnes.");
        Ui.EndCard();

        Ui.Card("Textes");
        if (c.Fall)
        {
            Seg("Place", new[] { "À gauche", "À droite" }, c.NamesLeft ? 0 : 1, v => c.NamesLeft = v == 0, "Côté des icônes où s'écrivent le nom et le temps.");
            TextRow("Nom du sort", c.ShowName, v => c.ShowName = v, c.Name);
            TextRow("Temps", c.ShowTime, v => c.ShowTime = v, c.Time);
        }
        else
        {
            TextRow("Nom du sort", c.ShowName, v => c.ShowName = v, c.Name, c.NameAlign, v => c.NameAlign = v);
            TextRow("Temps", c.ShowTime, v => c.ShowTime = v, c.Time, c.TimeAlign, v => c.TimeAlign = v);
        }

        Ui.EndCard();

        if (TogCard("Combats à partager", Config.RecordFights, v => Config.RecordFights = v, "Écrit sur ton PC ce que lancent les ennemis dans tes donjons, défis et raids, pour améliorer la chronologie. Rien n'est envoyé tout seul.\nAucun nom de joueur : seulement les sorts des ennemis, qui ils touchent (joueur 1, joueur 2…), les jobs et la vie.\nIl faut IINACT."))
        {
            if (ImGui.GetTime() - sharedAt > 2 || Ui.Collecting) (shared, sharedAt) = (plugin.Display.BossLog.Count, ImGui.GetTime());
            // Aucun fichier : on dit pourquoi.
            Ui.Row(shared == 0 && !plugin.Display.ActConnected ? "IINACT n'est pas connecté" : shared == 0 ? "Fais un donjon pour commencer" : shared == 1 ? "1 fichier" : shared + " fichiers");
            if (Ui.PlaceButton("Préparer l'envoi") && shared > 0)
                plugin.Display.BossLog.Pack(path => System.Diagnostics.Process.Start("explorer.exe", $"/select,\"{path}\""));
            Ui.EndRow();
        }

        Ui.EndCard();
        Ui.Join();
    }
}
