using System.Globalization;
using System.IO.Compression;
using System.Reflection;
using System.Text.RegularExpressions;

namespace JolieAuras;

// Une ligne d'une chronologie cactbot.
public sealed class TimelineEntry
{
    public double Time;
    public string Name = string.Empty;
    public bool Shown;                 // nom affiché (ne commence pas par « -- », pas masqué)
    public string Type = string.Empty; // StartsUsing, Ability, SystemLogMessage ou InCombat : sert au recalage
    public uint[] Ids = Array.Empty<uint>();
    public string Source = string.Empty;
    public bool Boss = true;           // faux : lancée par un renfort, pas par le boss
    public bool Small;                 // petite attaque répétée sans arrêt et sans incantation
    public uint? Param;                // SystemLogMessage : quelle arène
    public double Before = 2.5, After = 2.5;
    public string? Jump;               // étiquette ou temps
    public bool ForceJump;

    private static readonly Regex CountRx = new(@"\s*(?<count>(?:#|x)?\d+)\??$");

    // Nom sans son numéro : « Exaflare #2 » et « Exaflare #3 » sont le même sort.
    public string Base => CountRx.Replace(Name, string.Empty);

    // Nom dans la langue du jeu, d'après les identifiants. « Heavensfall x3 » garde son « x3 ».
    public string NameIn(Func<uint, (string English, string Local)> read)
    {
        if (Ids.Length == 0 || Type == "SystemLogMessage") return Name;
        var names = Ids.Select(read).Where(n => n.English.Length > 0 && n.Local.Length > 0 && !n.Local.StartsWith("_rsv")).Distinct().OrderByDescending(n => n.English.Length).ToList();
        string? One(string text)
        {
            foreach (var (english, local) in names)
            {
                // Le jeu écrit « æ », cactbot parfois « ae ».
                var start = text.StartsWith(english, StringComparison.OrdinalIgnoreCase) ? english : english.Replace("æ", "ae").Replace("Æ", "Ae");
                if (!text.StartsWith(start, StringComparison.OrdinalIgnoreCase) || (text.Length > start.Length && char.IsLetter(text[start.Length]))) continue;
                return char.ToUpper(local[0]) + local[1..] + text[start.Length..].Replace("(random)", "(au hasard)", StringComparison.OrdinalIgnoreCase);
            }

            return null;
        }

        // Deux sorts possibles : « Fire III/Blizzard III ».
        var parts = Name.Split('/');
        if (parts.Length > 1 && parts.Select(p => One(p.Trim())).ToList() is var each && each.All(p => p != null)) return string.Join(" / ", each);
        if (One(Name) is { } known) return known;
        // Élément tiré au hasard : cactbot écrit « Element » à la place du feu, de la glace…
        if (names.Count < 2 || !Regex.IsMatch(Name, @"\bElement\b")) return Name;
        var count = CountRx.Match(Name);
        return "Élément au hasard" + (count.Success ? " " + count.Groups["count"].Value.TrimStart('#', 'x') : string.Empty);
    }
}

// Un fichier de chronologie cactbot (ui/raidboss/data).
public sealed class Timeline
{
    public readonly List<TimelineEntry> Entries = new();
    private readonly Dictionary<string, double> labels = new();
    // Donjons et raids à plusieurs boss : le départ est la fermeture de l'arène, pas l'entrée en combat.
    public bool Sealed;

    private static readonly Regex LineRx = new(@"^(?<time>\d+(?:\.\d+)?)\s+(?:label\s+""(?<label>[^""]+)""|""(?<name>[^""]*)""(?<rest>.*))$");
    private static readonly Regex TypeRx = new(@"^\s*(?<off>#)?\s*(?<type>\w+)\s*\{(?<params>[^}]*)\}");
    private static readonly Regex IdRx = new(@"\bid:\s*(?<ids>\[(?:\s*(?:""[^""]*""|'[^']*')\s*,?)+\s*\]|""[^""]*""|'[^']*')");
    private static readonly Regex SourceRx = new(@"\bsource:\s*\[?\s*""(?<name>[^""]+)""");
    private static readonly Regex ParamRx = new(@"\bparam1:\s*[""'](?<hex>[0-9A-Fa-f]+)[""']");
    private static readonly Regex HexRx = new(@"[""'](?<hex>[0-9A-Fa-f\[\]()|-]+)[""']");
    private static readonly Regex WindowRx = new(@"\bwindow\s+(?<a>\d+(?:\.\d+)?)(?:,(?<b>\d+(?:\.\d+)?))?");
    private static readonly Regex JumpRx = new(@"\b(?<force>force)?jump\s+(?:""(?<label>[^""]+)""|(?<time>\d+(?:\.\d+)?))");

    private static double Number(string s) => double.Parse(s, CultureInfo.InvariantCulture);
    private static uint Hex(string s) => uint.TryParse(s, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var v) ? v : 0;

    // « 83A[5-7] » ou « 82A(9|C) » : tous les identifiants possibles. Vide si l'écriture n'est pas comprise.
    public static IEnumerable<uint> Expand(string pattern)
    {
        var at = 0;
        List<string>? Any()
        {
            var all = new List<string>();
            var line = new List<string> { string.Empty };
            while (at < pattern.Length && pattern[at] != ')')
            {
                var c = pattern[at++];
                if (c == '|') { all.AddRange(line); line = new List<string> { string.Empty }; continue; }
                List<string>? next;
                if (c == '(')
                {
                    next = Any();
                    if (next == null || at >= pattern.Length) return null;
                    at++;
                }
                else if (c == '[')
                {
                    var end = pattern.IndexOf(']', at);
                    if (end <= at) return null;
                    next = new List<string>();
                    for (; at < end; at++)
                    {
                        if (at + 2 < end && pattern[at + 1] == '-')
                        {
                            for (var v = Hex(pattern[at].ToString()); v <= Hex(pattern[at + 2].ToString()); v++) next.Add(v.ToString("X"));
                            at += 2;
                        }
                        else next.Add(pattern[at].ToString());
                    }

                    at++;
                }
                else if (Uri.IsHexDigit(c)) next = new List<string> { c.ToString() };
                else return null;
                line = line.SelectMany(l => next.Select(n => l + n)).ToList();
                if (line.Count > 256) return null;
            }

            all.AddRange(line);
            return all;
        }

        var found = Any();
        return found == null || at < pattern.Length ? Array.Empty<uint>() : found.Select(Hex).Where(id => id != 0).Distinct();
    }

    public static Timeline Parse(string text)
    {
        var timeline = new Timeline();
        var hidden = new HashSet<string>();
        foreach (var raw in text.Split('\n'))
        {
            var line = raw.Trim();
            if (line.StartsWith("hideall ")) { hidden.Add(line[8..].Trim().Trim('"')); continue; }
            if (line.Length == 0 || line.StartsWith('#')) continue;
            var m = LineRx.Match(line);
            if (!m.Success) continue;
            var time = Number(m.Groups["time"].Value);
            if (m.Groups["label"].Success) { timeline.labels[m.Groups["label"].Value] = time; continue; }

            var entry = new TimelineEntry { Time = time, Name = m.Groups["name"].Value };
            var rest = m.Groups["rest"].Value;
            var type = TypeRx.Match(rest);
            var off = type.Groups["off"].Success;
            if (type.Success)
            {
                var ids = IdRx.Match(type.Groups["params"].Value);
                if (ids.Success) entry.Ids = HexRx.Matches(ids.Groups["ids"].Value).SelectMany(h => Expand(h.Groups["hex"].Value)).Distinct().ToArray();
                var source = SourceRx.Match(type.Groups["params"].Value);
                if (source.Success) entry.Source = source.Groups["name"].Value;
                var param = ParamRx.Match(type.Groups["params"].Value);
                if (param.Success) entry.Param = Hex(param.Groups["hex"].Value);
                // Ligne mise en commentaire : pas de recalage, mais l'identifiant sert à traduire le nom.
                var kind = type.Groups["type"].Value;
                if (!off && (kind == "InCombat" || (kind is "StartsUsing" or "Ability" or "SystemLogMessage" && entry.Ids.Length > 0))) entry.Type = kind;
            }

            if (!off)
            {
                var window = WindowRx.Match(rest);
                if (window.Success)
                {
                    var a = Number(window.Groups["a"].Value);
                    (entry.Before, entry.After) = window.Groups["b"].Success ? (a, Number(window.Groups["b"].Value)) : (a / 2, a / 2);
                }

                var jump = JumpRx.Match(rest);
                if (jump.Success)
                {
                    entry.Jump = jump.Groups["label"].Success ? jump.Groups["label"].Value : jump.Groups["time"].Value;
                    entry.ForceJump = jump.Groups["force"].Success;
                }
            }

            entry.Shown = entry.Name.Length > 0 && !entry.Name.StartsWith("--") && !hidden.Contains(entry.Name);
            if (entry.Shown || entry.Type.Length > 0 || entry.Jump != null) timeline.Entries.Add(entry);
        }

        // Ligne sans identifiant : celui du même sort ailleurs dans le combat, pour son nom et son icône (elle ne recale rien).
        var same = timeline.Entries.Where(e => e.Ids.Length > 0 && e.Shown && e.Type != "SystemLogMessage").GroupBy(e => e.Base).ToDictionary(g => g.Key, g => g.First().Ids);
        foreach (var e in timeline.Entries)
            if (e.Ids.Length == 0 && e.Shown && e.Type.Length == 0 && same.TryGetValue(e.Base, out var ids)) e.Ids = ids;

        timeline.Entries.Sort((a, b) => a.Time.CompareTo(b.Time));
        timeline.Sealed = timeline.Entries.Any(e => e.Type == "SystemLogMessage" && e.Name == "Start") || timeline.Entries.Count(e => e.Type == "SystemLogMessage") > 0 && timeline.Entries.All(e => e.Type != "InCombat");
        timeline.FindBosses();
        // Les fichiers de cactbot sont triés à la main : une répétition y est une vraie mécanique.
        if (text.Contains("# Tiré des journaux de combat.")) timeline.FindSmall();
        return timeline;
    }

    // Dans chaque arène, le boss est celui qui lance le plus de capacités (ou les boss, s'ils se les partagent).
    private void FindBosses()
    {
        var arena = 0;
        foreach (var fight in Entries.GroupBy(e => e.Type == "SystemLogMessage" ? ++arena : arena).ToList())
        {
            var counts = fight.Where(e => e.Source.Length > 0).GroupBy(e => e.Source).ToDictionary(g => g.Key, g => g.Count());
            if (counts.Count == 0) continue;
            var most = counts.Values.Max();
            foreach (var e in fight) e.Boss = e.Source.Length == 0 || counts[e.Source] * 2 >= most;
        }
    }

    // Dans une même arène : au moins dix fois, toutes les 5,5 secondes ou moins, jamais incantée.
    private void FindSmall()
    {
        var cast = Entries.Where(e => e.Type == "StartsUsing").SelectMany(e => e.Ids).ToHashSet();
        var arena = 0;
        foreach (var fight in Entries.GroupBy(e => e.Type == "SystemLogMessage" ? ++arena : arena).ToList())
            foreach (var same in fight.Where(e => e.Shown && e.Type == "Ability").GroupBy(e => e.Base))
            {
                var hits = same.OrderBy(e => e.Time).ToList();
                if (hits.Count < 10 || hits.Any(e => e.Ids.Any(cast.Contains))) continue;
                var gaps = hits.Zip(hits.Skip(1), (a, b) => b.Time - a.Time).Order().ToList();
                if (gaps[gaps.Count / 2] <= 5.5) foreach (var e in hits) e.Small = true;
            }
    }

    public double? JumpTarget(TimelineEntry entry)
    {
        if (entry.Jump == null) return null;
        if (labels.TryGetValue(entry.Jump, out var t)) return t;
        return double.TryParse(entry.Jump, NumberStyles.Float, CultureInfo.InvariantCulture, out t) ? t : null;
    }

    // --- Chronologies livrées avec le plugin : une archive, lue seulement pour la zone où l'on est.
    private static Dictionary<uint, string>? index;

    public static Timeline? ForZone(uint zone)
    {
        try
        {
            using var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("JolieAuras.Timelines.cactbot.zip");
            if (stream == null) return null;
            using var archive = new ZipArchive(stream, ZipArchiveMode.Read);
            string Text(string name)
            {
                using var reader = new StreamReader(archive.GetEntry(name)!.Open());
                return reader.ReadToEnd();
            }

            index ??= Text("index.txt").Split('\n').Select(l => l.Trim().Split(' ', 2)).Where(p => p.Length == 2 && uint.TryParse(p[0], out _)).ToDictionary(p => uint.Parse(p[0]), p => p[1]);
            return index.TryGetValue(zone, out var file) ? Parse(Text(file)) : null;
        }
        catch (Exception e)
        {
            Plugin.Log.Warning(e, $"Chronologie illisible (zone {zone})");
            return null;
        }
    }
}

// Suit un combat dans sa chronologie. Ne lit pas le jeu et ne dessine rien : l'heure (en secondes) est toujours donnée,
// pour pouvoir rejouer un journal de combat.
public sealed class TimelineRun
{
    // Recalage de secours, quand une durée a changé depuis l'écriture de la chronologie.
    private const double Rescue = 6;

    private readonly Timeline timeline;
    private bool running, combat;
    private double baseTime, baseAt, last, startedAt, outSince;
    private readonly Dictionary<(string Type, uint Id), double> seen = new();
    private double slip, slipAt; // petit recalage encore à montrer : les icônes glissent au lieu de sauter

    public TimelineRun(Timeline timeline) => this.timeline = timeline;

    public bool Running => running;
    public double Clock(double now) => baseTime + (now - baseAt);

    private void Set(double time, double now)
    {
        var jump = Clock(now) - time;
        (slip, slipAt) = (Math.Abs(jump) < 2 ? Slip(now) + jump : 0, now);
        (baseTime, baseAt, last) = (time, now, time);
    }

    private double Slip(double now) => slip * Math.Exp(-(now - slipAt) * 5);

    private void Start(double now)
    {
        running = true;
        startedAt = now;
        seen.Clear();
        Set(0, now);
        slip = 0;
    }

    public void SetCombat(bool fighting, double now)
    {
        if (fighting && !combat)
        {
            if (!running && !timeline.Sealed) Start(now);
            if (running) Sync("InCombat", 0, now);
        }
        else if (!fighting && combat) outSince = now;
        combat = fighting;
    }

    public void Update(double now)
    {
        if (!running) return;
        // Combat fini ou perdu. L'arène se ferme parfois juste avant l'entrée en combat.
        if (!combat && now - outSince > 3 && now - startedAt > 20) { running = false; return; }
        var clock = Clock(now);
        foreach (var e in timeline.Entries)
        {
            if (!e.ForceJump || e.Time <= last || e.Time > clock || timeline.JumpTarget(e) is not { } target) continue;
            var rest = Slip(now); // le saut ne se voit pas : le recalage en cours continue
            Set(target + (clock - e.Time), now);
            slip = rest;
            return;
        }

        last = clock;
    }

    // Message du jeu : fermeture ou ouverture d'une arène, par exemple.
    public void Message(uint id, IReadOnlyList<uint> values, double now)
    {
        if (running) { Sync("SystemLogMessage", id, now, values); return; }
        if (!timeline.Entries.Any(e => e.Type == "SystemLogMessage" && e.Ids.Contains(id) && (e.Param is not { } p || values.Contains(p)))) return;
        Start(now);
        if (!Sync("SystemLogMessage", id, now, values)) running = false;
    }

    // Capacité vue dans le jeu. « late » : secondes déjà écoulées depuis le vrai moment.
    public bool Sync(string type, uint id, double now, IReadOnlyList<uint>? values = null, double late = 0)
    {
        if (!running) return false;
        var clock = Clock(now) - late;
        TimelineEntry? best = null, near = null;
        foreach (var e in timeline.Entries)
        {
            if (e.Type != type || (type != "InCombat" && Array.IndexOf(e.Ids, id) < 0) || (e.Param is { } p && values?.Contains(p) == false)) continue;
            var gap = Math.Abs(e.Time - clock);
            if (clock >= e.Time - e.Before && clock <= e.Time + e.After && (best == null || gap < Math.Abs(best.Time - clock))) best = e;
            if (gap <= Rescue && (near == null || gap < Math.Abs(near.Time - clock))) near = e;
        }

        // Plusieurs cibles, ou plusieurs lanceurs en même temps : une seule fois.
        if (type is "Ability" or "StartsUsing")
        {
            if (seen.TryGetValue((type, id), out var at) && now - at <= 1.5) return false;
            best ??= near;
        }

        if (best == null) return false;
        seen[(type, id)] = now;
        Set((timeline.JumpTarget(best) ?? best.Time) + late, now);
        return true;
    }

    // Prochaines capacités, en suivant les sauts forcés.
    public List<(TimelineEntry Entry, double Left)> Upcoming(double now, double horizon, double keep = 0.5)
    {
        var list = new List<(TimelineEntry, double)>();
        if (!running) return list;
        var clock = Clock(now);
        var from = clock - keep;
        var shift = -clock - Slip(now); // temps restant = Time + shift
        var jumps = 0;
        for (var i = 0; i < timeline.Entries.Count; i++)
        {
            var e = timeline.Entries[i];
            if (e.Time < from) continue;
            var left = e.Time + shift;
            if (left > horizon) break;
            if (e.Shown) list.Add((e, left));
            if (!e.ForceJump || timeline.JumpTarget(e) is not { } target || jumps++ >= 4) continue;
            shift = left - target;
            from = target + 0.001;
            i = timeline.Entries.FindIndex(x => x.Time >= from) - 1;
            if (i < -1) break;
        }

        return list;
    }
}
