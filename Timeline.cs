using System.Globalization;
using System.Numerics;
using System.Reflection;
using System.Text.RegularExpressions;
using Dalamud.Bindings.ImGui;
using Dalamud.Game.ClientState.Conditions;
using Dalamud.Game.ClientState.Objects.Types;
using Dalamud.Interface.GameFonts;
using Dalamud.Interface.Utility;

namespace JolieAuras;

// Une ligne d'une chronologie cactbot.
public sealed class TimelineEntry
{
    public double Time;
    public string Name = "";
    public bool Shown;            // nom affiché (ne commence pas par « -- », pas masqué)
    public string Type = "";      // StartsUsing ou Ability : sert au recalage
    public uint[] Ids = Array.Empty<uint>();
    public double Before = 2.5, After = 2.5;
    public string? Jump;          // étiquette ou temps
    public bool ForceJump;
}

// Lecture d'un fichier de chronologie cactbot (ui/raidboss/data) et calcul du chrono.
// L'affichage est à part (TimelineOverlay) : ce calcul ne dessine rien.
public sealed class Timeline
{
    public uint Zone;
    public string Title = "";
    public readonly List<TimelineEntry> Entries = new();
    public readonly Dictionary<string, double> Labels = new();

    private static readonly Regex LineRx = new(@"^(?<time>\d+(?:\.\d+)?)\s+(?:label\s+""(?<label>[^""]+)""|""(?<name>[^""]*)""(?<rest>.*))$");
    private static readonly Regex TypeRx = new(@"^\s*(?<off>#)?(?<type>\w+)\s*\{(?<params>[^}]*)\}");
    private static readonly Regex IdRx = new(@"\bid:\s*(?<ids>\[[^\]]*\]|""[^""]*""|'[^']*')");
    private static readonly Regex HexRx = new(@"[""'](?<hex>[0-9A-Fa-f]+)[""']");
    private static readonly Regex WindowRx = new(@"\bwindow\s+(?<a>\d+(?:\.\d+)?)(?:,(?<b>\d+(?:\.\d+)?))?");
    private static readonly Regex JumpRx = new(@"\b(?<force>force)?jump\s+(?:""(?<label>[^""]+)""|(?<time>\d+(?:\.\d+)?))");

    private static double Number(string s) => double.Parse(s, CultureInfo.InvariantCulture);

    public static Timeline Parse(string text)
    {
        var timeline = new Timeline();
        var hidden = new HashSet<string>();
        foreach (var raw in text.Split('\n'))
        {
            var line = raw.Trim();
            if (line.StartsWith("### ")) { if (timeline.Title.Length == 0) timeline.Title = line[4..].Trim(); continue; }
            if (line.StartsWith("# ZoneId:")) { uint.TryParse(line[9..].Trim(), out timeline.Zone); continue; }
            if (line.StartsWith("hideall ")) { hidden.Add(line[8..].Trim().Trim('"')); continue; }
            if (line.Length == 0 || line.StartsWith('#')) continue;

            // Commentaire de fin de ligne : « # texte » (un « #Ability » collé n'en est pas un).
            var comment = Regex.Match(line, @"\s#\s");
            if (comment.Success) line = line[..comment.Index];

            var m = LineRx.Match(line);
            if (!m.Success) continue;
            var time = Number(m.Groups["time"].Value);
            if (m.Groups["label"].Success) { timeline.Labels[m.Groups["label"].Value] = time; continue; }

            var entry = new TimelineEntry { Time = time, Name = m.Groups["name"].Value };
            var rest = m.Groups["rest"].Value;

            var type = TypeRx.Match(rest);
            if (type.Success && !type.Groups["off"].Success && type.Groups["type"].Value is "StartsUsing" or "Ability")
            {
                var ids = IdRx.Match(type.Groups["params"].Value);
                if (ids.Success)
                {
                    var list = new List<uint>();
                    foreach (Match h in HexRx.Matches(ids.Groups["ids"].Value))
                        if (uint.TryParse(h.Groups["hex"].Value, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var id)) list.Add(id);
                    if (list.Count > 0) { entry.Type = type.Groups["type"].Value; entry.Ids = list.ToArray(); }
                }
            }
            else if (type.Success && type.Groups["off"].Success)
            {
                // « #Ability » : pas de recalage, mais l'identifiant sert à traduire le nom.
                var ids = IdRx.Match(type.Groups["params"].Value);
                if (ids.Success)
                {
                    var h = HexRx.Match(ids.Groups["ids"].Value);
                    if (h.Success && uint.TryParse(h.Groups["hex"].Value, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var id))
                        entry.Ids = new[] { id };
                }
            }

            var window = WindowRx.Match(rest);
            if (window.Success)
            {
                var a = Number(window.Groups["a"].Value);
                if (window.Groups["b"].Success) { entry.Before = a; entry.After = Number(window.Groups["b"].Value); }
                else { entry.Before = a / 2; entry.After = a / 2; }
            }

            var jump = JumpRx.Match(rest);
            if (jump.Success)
            {
                entry.Jump = jump.Groups["label"].Success ? jump.Groups["label"].Value : jump.Groups["time"].Value;
                entry.ForceJump = jump.Groups["force"].Success;
            }

            entry.Shown = !entry.Name.StartsWith("--") && !hidden.Contains(entry.Name) && entry.Name.Length > 0;
            if (entry.Shown || entry.Type.Length > 0 || entry.Jump != null) timeline.Entries.Add(entry);
        }

        timeline.Entries.Sort((a, b) => a.Time.CompareTo(b.Time));
        return timeline;
    }

    public double? JumpTarget(TimelineEntry entry)
    {
        if (entry.Jump == null) return null;
        if (Labels.TryGetValue(entry.Jump, out var t)) return t;
        return double.TryParse(entry.Jump, NumberStyles.Float, CultureInfo.InvariantCulture, out t) ? t : null;
    }
}

// Le chrono d'un combat : démarre à l'entrée en combat, se recale sur les capacités des boss.
public sealed class TimelineRun
{
    public readonly Timeline Timeline;
    private double baseTime;
    private DateTime baseReal;
    private double last;

    public TimelineRun(Timeline timeline)
    {
        Timeline = timeline;
        baseReal = DateTime.UtcNow;
    }

    public double Now => baseTime + (DateTime.UtcNow - baseReal).TotalSeconds;

    private void Set(double time)
    {
        baseTime = time;
        baseReal = DateTime.UtcNow;
        last = time;
    }

    // Capacité vue dans le jeu (late : secondes déjà écoulées depuis le vrai moment).
    public void Sync(string type, uint id, double late = 0)
    {
        var t = Now - late;
        TimelineEntry? best = null;
        foreach (var e in Timeline.Entries)
        {
            if (e.Type != type || Array.IndexOf(e.Ids, id) < 0) continue;
            if (t < e.Time - e.Before || t > e.Time + e.After) continue;
            if (best == null || Math.Abs(e.Time - t) < Math.Abs(best.Time - t)) best = e;
        }

        if (best == null) return;
        var target = Timeline.JumpTarget(best);
        Set((target ?? best.Time) + late);
    }

    // Sauts forcés : si le chrono dépasse leur moment sans recalage, il saute quand même.
    public void Update()
    {
        var now = Now;
        foreach (var e in Timeline.Entries)
        {
            if (!e.ForceJump || e.Time <= last || e.Time > now) continue;
            var target = Timeline.JumpTarget(e);
            if (target == null) continue;
            Set(target.Value + (now - e.Time));
            return;
        }

        last = now;
    }

    // Prochaines capacités affichées, en suivant les sauts forcés (sinon les branches suivantes apparaîtraient).
    public List<(TimelineEntry Entry, double Remaining)> Upcoming(double horizon, double keep = 0.5)
    {
        var list = new List<(TimelineEntry, double)>();
        var from = Now - keep;
        var shift = -Now; // temps restant = e.Time + shift
        var jumps = 0;
        var entries = Timeline.Entries;
        var i = 0;
        while (i < entries.Count)
        {
            var e = entries[i++];
            if (e.Time < from) continue;
            var remaining = e.Time + shift;
            if (remaining > horizon) break;
            if (e.Shown) list.Add((e, remaining));
            if (e.ForceJump && Timeline.JumpTarget(e) is { } target && jumps++ < 4)
            {
                // Suite de l'affichage après le saut.
                shift = remaining - target;
                from = target + 0.001;
                i = entries.FindIndex(x => x.Time >= from);
                if (i < 0) break;
            }
        }

        return list;
    }
}

public sealed class TimelineOverlay : IDisposable
{
    private readonly Plugin plugin;
    private readonly Fonts fonts = new();
    private readonly Dictionary<ulong, (uint Action, float Total)> casting = new();
    private readonly Dictionary<uint, string> names = new();
    private TimelineRun? run;
    private bool wasInCombat;

    private Config Config => plugin.Config;

    public TimelineOverlay(Plugin plugin)
    {
        this.plugin = plugin;
        Load();
        MeterClient.ActionUsed += OnAction;
    }

    public void Dispose()
    {
        MeterClient.ActionUsed -= OnAction;
        fonts.Dispose();
    }

    // Index : zone -> fichier. Une chronologie n'est lue qu'au moment d'entrer dans sa zone.
    private readonly Dictionary<uint, string> files = new();
    private readonly Dictionary<uint, Timeline?> parsed = new();

    private void Load()
    {
        try
        {
            var assembly = Assembly.GetExecutingAssembly();
            using var stream = assembly.GetManifestResourceStream("JolieAuras.Timelines.index.txt")!;
            using var reader = new StreamReader(stream);
            string? line;
            while ((line = reader.ReadLine()) != null)
            {
                var parts = line.Split(' ', 2);
                if (parts.Length == 2 && uint.TryParse(parts[0], out var zone)) files[zone] = parts[1].Trim();
            }
        }
        catch (Exception e)
        {
            Plugin.Log.Warning(e, "Index des chronologies illisible");
        }
    }

    private Timeline? TimelineFor(uint zone)
    {
        if (parsed.TryGetValue(zone, out var known)) return known;
        Timeline? timeline = null;
        if (files.TryGetValue(zone, out var file))
        {
            try
            {
                using var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("JolieAuras.Timelines." + file)!;
                using var reader = new StreamReader(stream);
                timeline = Timeline.Parse(reader.ReadToEnd());
            }
            catch (Exception e)
            {
                Plugin.Log.Warning(e, $"Chronologie illisible : {file}");
            }
        }

        return parsed[zone] = timeline;
    }

    // Fin d'une capacité (effet d'action) lancée par un ennemi.
    private void OnAction(uint casterId, uint actionId)
    {
        if (casterId >> 28 != 4) return;
        run?.Sync("Ability", actionId);
    }

    // Nom dans la langue du jeu, à partir de l'identifiant de la capacité ; sinon le nom anglais de cactbot.
    private string NameOf(TimelineEntry e)
    {
        if (!Config.TlTranslate || e.Ids.Length == 0) return e.Name;
        var id = e.Ids[0];
        if (!names.TryGetValue(id, out var local))
        {
            local = "";
            try
            {
                var en = Plugin.DataManager.GetExcelSheet<Lumina.Excel.Sheets.Action>(Dalamud.Game.ClientLanguage.English);
                var game = Plugin.DataManager.GetExcelSheet<Lumina.Excel.Sheets.Action>();
                if (en.TryGetRow(id, out var enRow) && game.TryGetRow(id, out var row))
                {
                    var english = enRow.Name.ExtractText();
                    var translated = row.Name.ExtractText();
                    // Clé « anglais|traduit » : on remplace le début du nom cactbot (« Brutal Rain x3+ » garde « x3+ »).
                    if (english.Length > 0 && translated.Length > 0) local = english + "|" + translated;
                }
            }
            catch { local = ""; }
            names[id] = local;
        }

        if (local.Length == 0) return e.Name;
        var sep = local.IndexOf('|');
        var englishName = local[..sep];
        return e.Name.StartsWith(englishName, StringComparison.OrdinalIgnoreCase) ? local[(sep + 1)..] + e.Name[englishName.Length..] : e.Name;
    }

    private void Follow()
    {
        var inCombat = Plugin.Condition[ConditionFlag.InCombat];
        if (inCombat && !wasInCombat)
        {
            casting.Clear();
            var timeline = Config.TlEnabled ? TimelineFor(Plugin.ClientState.TerritoryType) : null;
            run = timeline != null ? new TimelineRun(timeline) : null;
        }
        else if (!inCombat && wasInCombat) run = null;
        wasInCombat = inCombat;
        if (run == null) return;

        // Début des incantations des ennemis.
        foreach (var obj in Plugin.Objects)
        {
            if (obj is not IBattleNpc npc) continue;
            if (!npc.IsCasting) { casting.Remove(npc.GameObjectId); continue; }
            var action = npc.CastActionId;
            if (casting.TryGetValue(npc.GameObjectId, out var known) && known.Action == action && known.Total == npc.TotalCastTime) continue;
            casting[npc.GameObjectId] = (action, npc.TotalCastTime);
            run.Sync("StartsUsing", action, npc.CurrentCastTime);
        }

        run.Update();
    }

    public void Draw()
    {
        Follow();

        var preview = Config.TlPreview && plugin.Settings.IsOpen;
        if (!Config.TlEnabled && !preview) return;

        List<(string Name, double Remaining)> items;
        if (preview)
        {
            var clock = (DateTime.UtcNow - DateTime.UnixEpoch).TotalSeconds;
            var fake = new[] { ("Tank buster", 3.0), ("Dégâts de zone", 9.0), ("Regroupement", 16.0), ("Dispersion", 24.0), ("Dégâts de zone", 31.0) };
            items = fake.Select(f => (f.Item1, (f.Item2 - clock % 36 + 36) % 36)).OrderBy(f => f.Item2).ToList();
        }
        else
        {
            if (run == null) return;
            items = run.Upcoming(Config.TlVisible).Select(u => (NameOf(u.Entry), u.Remaining)).ToList();
        }

        var alertOn = Config.TlAlert;
        var main = items.Where(i => !alertOn || i.Remaining > Config.TlAlertThreshold).Take(Config.TlMaxRows).ToList();
        var alert = alertOn ? items.Where(i => i.Remaining <= Config.TlAlertThreshold).Take(3).ToList() : new();

        DrawList("main", Config.TlPos, main, 1f, preview, p => Config.TlPos = p);
        if (alertOn) DrawList("alert", Config.TlAlertPos, alert, Config.TlAlertScale / 100f, preview, p => Config.TlAlertPos = p);
    }

    private void DrawList(string id, Vector2 position, List<(string Name, double Remaining)> items, float zoom, bool preview, Action<Vector2> move)
    {
        var scale = ImGuiHelpers.GlobalScale * zoom;
        var width = Config.TlWidth * scale;
        var height = Config.TlHeight * scale;
        var gap = 2 * scale;
        var rows = Math.Max(items.Count, preview ? 1 : 0);
        if (rows == 0) return;
        var size = new Vector2(width, rows * height + (rows - 1) * gap);
        var origin = ImGui.GetMainViewport().Pos + position;

        var flags = ImGuiWindowFlags.NoDecoration | ImGuiWindowFlags.NoBackground | ImGuiWindowFlags.NoMove
                    | ImGuiWindowFlags.NoSavedSettings | ImGuiWindowFlags.NoFocusOnAppearing | ImGuiWindowFlags.NoNav;
        if (!preview) flags |= ImGuiWindowFlags.NoInputs;

        ImGuiHelpers.ForceNextWindowMainViewport();
        ImGui.SetNextWindowPos(origin, ImGuiCond.Always);
        ImGui.SetNextWindowSize(size, ImGuiCond.Always);
        ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, Vector2.Zero);
        ImGui.PushStyleVar(ImGuiStyleVar.WindowMinSize, Vector2.One);
        if (ImGui.Begin($"##jolieauras-timeline-{id}", flags))
        {
            var draw = ImGui.GetWindowDrawList();
            using (fonts.Push(Config.TlFont.Length > 0 ? Config.TlFont : Fonts.Expressway, GameFontFamily.Axis, Config.TlFontSize * scale, Config.ExpresswayPath))
            {
                if (items.Count == 0 && preview)
                {
                    draw.AddRectFilled(origin, origin + size, ImGui.GetColorU32(new Vector4(0, 0, 0, 0.35f)));
                    draw.AddText(origin + new Vector2(4, 2) * scale, ImGui.GetColorU32(Ui.Muted), id == "alert" ? "Zone d'alerte" : "Chronologie");
                }

                var texture = Config.TlTexture.Length > 0 ? BarsOverlay.BarTexture(Config.TlTexture) : null;
                for (var r = 0; r < items.Count; r++)
                {
                    var (name, remaining) = items[r];
                    var top = origin + new Vector2(0, r * (height + gap));
                    var end = top + new Vector2(width, height);
                    var urgent = remaining <= Config.TlUrgent;
                    var color = urgent ? Config.TlUrgentColor : Config.TlBarColor;

                    if (Config.TlBackground) draw.AddRectFilled(top, end, ImGui.GetColorU32(Config.TlBgColor));
                    // La barre se remplit à mesure que la capacité approche.
                    var share = (float)Math.Clamp(1 - remaining / Math.Max(1, Config.TlVisible), 0, 1);
                    var fillEnd = new Vector2(top.X + width * share, end.Y);
                    if (texture != null) draw.AddImage(texture.Handle, top, fillEnd, Vector2.Zero, new Vector2(share, 1), ImGui.GetColorU32(color));
                    else draw.AddRectFilled(top, fillEnd, ImGui.GetColorU32(color));
                    if (Config.TlBorder) draw.AddRect(top, end, ImGui.GetColorU32(new Vector4(0, 0, 0, 1)));

                    var time = Math.Max(0, remaining).ToString(remaining < 10 ? "0.0" : "0", CultureInfo.CurrentCulture);
                    var nameSize = ImGui.CalcTextSize(name);
                    var timeSize = ImGui.CalcTextSize(time);
                    var pad = 5 * scale;
                    var y = top.Y + (height - nameSize.Y) / 2;
                    var nameX = Config.TlTextRight ? end.X - pad - nameSize.X : top.X + pad;
                    var timeX = Config.TlTextRight ? top.X + pad : end.X - pad - timeSize.X;
                    draw.PushClipRect(top, end, true);
                    Outlined(draw, new Vector2(nameX, y), Config.TlTextColor, name, scale);
                    Outlined(draw, new Vector2(timeX, y), Config.TlTextColor, time, scale);
                    draw.PopClipRect();
                }
            }

            // Aperçu : on fait glisser l'emplacement à la souris.
            if (preview)
            {
                ImGui.SetCursorScreenPos(origin);
                ImGui.InvisibleButton($"##drag-timeline-{id}", size);
                if (ImGui.IsItemHovered()) ImGui.SetTooltip(id == "alert" ? "Glisser pour déplacer la zone d'alerte" : "Glisser pour déplacer la chronologie");
                if (ImGui.IsItemActive() && ImGui.IsMouseDragging(ImGuiMouseButton.Left)) move(position + ImGui.GetIO().MouseDelta);
                if (ImGui.IsItemDeactivated()) plugin.Save();
            }
        }

        ImGui.End();
        ImGui.PopStyleVar(2);
    }

    private static void Outlined(ImDrawListPtr draw, Vector2 at, Vector4 color, string text, float scale)
    {
        var outline = ImGui.GetColorU32(new Vector4(0, 0, 0, 1));
        var w = Math.Max(1, MathF.Round(scale));
        foreach (var o in new[] { new Vector2(-1, 0), new Vector2(1, 0), new Vector2(0, -1), new Vector2(0, 1) })
            draw.AddText(at + o * w, outline, text);
        draw.AddText(at, ImGui.GetColorU32(color), text);
    }

    public string Status
    {
        get
        {
            var zone = Plugin.ClientState.TerritoryType;
            if (run != null) return $"En cours : {run.Timeline.Title} ({run.Now:0} s)";
            var t = TimelineFor(zone);
            return t != null ? $"Chronologie prête : {t.Title}" : $"Pas de chronologie pour cette zone ({zone}). Combats connus : {files.Count}.";
        }
    }
}
