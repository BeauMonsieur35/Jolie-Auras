using System.Globalization;
using System.IO;
using System.Text.Json;

namespace JolieAuras;

// Ce que les combats montrent d'un sort : combien de fois il a touché quelqu'un, et qui. Aucun nom de joueur n'est gardé.
public sealed class Seen
{
    public int Casts { get; set; }
    public int All { get; set; }      // au moins trois quarts du groupe
    public int Solo { get; set; }     // une seule personne
    public int Tank { get; set; }     // une seule personne, et c'est un tank
    public int Apart { get; set; }    // un coup séparé par personne, au même moment
    public int Push { get; set; }
    public int Pull { get; set; }
    public int Held { get; set; }     // immobilise : prison, gel, pétrification…
    public int Deadly { get; set; }   // au moins deux fois toute la vie de quelqu'un
}

// Apprend le type des sorts de boss avec les lignes d'IINACT. L'heure et le groupe sont donnés : rejouable avec de vieux journaux.
public sealed class MechanicLearner
{
    private const double Together = 1.2; // secondes : coups d'une même mécanique

    // Effets qui empêchent de bouger : entrave, sommeil, pétrification, gel, avalement…
    private static readonly HashSet<uint> Holding = new()
    {
        1, 3, 13, 280, 292, 401, 421, 437, 457, 468, 486, 487, 504, 564, 609, 610, 667, 770, 822, 901, 926, 930, 961, 990, 1055, 1150, 1254, 1287, 1348, 1363, 1391, 1399, 1417, 1460,
        1477, 1497, 1510, 1511, 1596, 1614, 1726, 1731, 1758, 1768, 1908, 1947, 2252, 2285, 2286, 2407, 2658, 2821, 2824, 2975, 2983, 3007, 3219, 3249, 3283, 3287, 3324, 3421, 3466,
        3479, 3480, 3481, 3519, 3552, 3697, 3755, 3782, 4150, 4445, 4537, 4578, 4891, 4894, 5058, 5408, 5429, 5455, 5555,
    };

    private sealed class Cast
    {
        public double At;
        public readonly HashSet<uint> Hit = new();
        public readonly Dictionary<uint, HashSet<uint>> Sources = new();
        public bool Push, Pull, Held, Deadly;
        public bool Tank;
        public int Party;
    }

    private readonly Dictionary<uint, Cast> open = new();
    private readonly List<uint> closing = new();
    public Dictionary<uint, Seen> Known { get; private set; } = new();
    public int Version { get; private set; } // change à chaque chose apprise
    private int saved;

    // line : une ligne 21 ou 22 d'IINACT. job : celui d'un membre du groupe, null pour quelqu'un d'autre.
    public void Line(string[] line, double now, int party, Func<uint, uint?> job)
    {
        if (line.Length < 10 || line[0] is not ("21" or "22") || party < 4) return;
        if (!Hex(line[6], out var target) || target >> 28 != 1 || !Hex(line[4], out var action) || !Hex(line[2], out var source)) return;
        bool damage = false, push = false, pull = false, held = false;
        long hurt = 0;
        for (var i = 8; i + 1 < line.Length && i < 24; i += 2)
        {
            if (!Hex(line[i], out var effect)) continue;
            Hex(line[i + 1], out var value);
            switch (effect & 255)
            {
                case 3 or 5 or 6:
                    damage = true;
                    // Dégâts : les 16 bits du haut, plus un octet de poids fort quand le coup dépasse 65 535.
                    hurt += (value >> 16) + ((value & 0xFF00) == 0x4000 ? (long)(value & 255) << 16 : 0);
                    break;
                case 0x1F: push = true; break;
                case 0x20 or 0x21: pull = true; break;
                case 0x0E: held |= Holding.Contains(value >> 16); break;
            }
        }

        if (!damage && !push && !pull && !held || job(target) is not { } role) return;

        if (open.TryGetValue(action, out var cast) && now - cast.At > Together) { Close(action, cast); cast = null; }
        if (cast == null) open[action] = cast = new Cast { At = now, Party = party };
        cast.Hit.Add(target);
        cast.Push |= push;
        cast.Pull |= pull;
        cast.Held |= held;
        cast.Deadly |= line.Length > 25 && long.TryParse(line[25], out var life) && life > 0 && hurt >= life * 2;
        cast.Tank = role is 1 or 3 or 19 or 21 or 32 or 37;
        if (!cast.Sources.TryGetValue(source, out var hits)) cast.Sources[source] = hits = new HashSet<uint>();
        hits.Add(target);
    }

    public void Update(double now)
    {
        if (open.Count == 0) return;
        closing.Clear();
        foreach (var (action, cast) in open) if (now - cast.At > Together) closing.Add(action);
        foreach (var action in closing) Close(action, open[action]);
    }

    private void Close(uint action, Cast cast)
    {
        open.Remove(action);
        if (!Known.TryGetValue(action, out var seen)) Known[action] = seen = new Seen();
        // Les proportions suffisent : de vieux combats finissent par compter moins que les nouveaux.
        if (seen.Casts >= 200) { seen.Casts /= 2; seen.All /= 2; seen.Solo /= 2; seen.Tank /= 2; seen.Apart /= 2; seen.Push /= 2; seen.Pull /= 2; seen.Held /= 2; seen.Deadly /= 2; }
        seen.Casts++;
        if (cast.Hit.Count >= Math.Ceiling(cast.Party * 0.75)) seen.All++;
        if (cast.Hit.Count == 1) seen.Solo++;
        if (cast.Hit.Count == 1 && cast.Tank) seen.Tank++;
        if (cast.Sources.Count >= 2 && cast.Hit.Count >= 2 && cast.Sources.Values.All(h => h.Count == 1)) seen.Apart++;
        if (cast.Push) seen.Push++;
        if (cast.Pull) seen.Pull++;
        if (cast.Held) seen.Held++;
        if (cast.Deadly) seen.Deadly++;
        Version++;
    }

    // Type déduit des combats, ou null s'ils n'en disent pas assez. small : petit cercle sans annonce ; ground : zone annoncée au sol.
    public Mechanic? Of(uint action, bool small, bool ground)
    {
        if (!Known.TryGetValue(action, out var s) || s.Casts < 1) return null;
        float Part(int count) => (float)count / s.Casts;
        if (Part(s.Deadly) >= 0.5f) return Mechanic.Death;
        if (Part(s.Push) >= 0.5f) return Mechanic.Push;
        if (Part(s.Pull) >= 0.5f) return Mechanic.Pull;
        if (s.Casts < 2 || ground) return null;
        if (Part(s.Apart) >= 0.6f) return Mechanic.Spread;
        if (Part(s.Held) >= 0.5f) return Mechanic.Prison;
        if (Part(s.All) >= 0.7f) return small ? Mechanic.Stack : Mechanic.All;
        if (s.Casts < 3) return null;
        return s.Tank == s.Casts ? Mechanic.Tank : null;
    }

    // Vrai si les combats contredisent ce qu'on devinait.
    public bool Denies(uint action, Mechanic guess) => Known.TryGetValue(action, out var s) && s.Casts >= 3 && guess switch
    {
        Mechanic.Tank => s.Tank * 2 < s.Casts,
        Mechanic.All => s.All * 10 < s.Casts * 3,
        _ => false,
    };

    private static bool Hex(string text, out uint value) => uint.TryParse(text, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out value);

    public void Load(string path)
    {
        try
        {
            // Première fois : on part de ce que des combats déjà analysés ont montré.
            using var start = typeof(MechanicLearner).Assembly.GetManifestResourceStream("JolieAuras.Timelines.vus.json");
            if (File.Exists(path)) Known = JsonSerializer.Deserialize<Dictionary<uint, Seen>>(File.ReadAllText(path)) ?? new();
            else if (start != null) Known = JsonSerializer.Deserialize<Dictionary<uint, Seen>>(start) ?? new();
        }
        catch (Exception e) { Plugin.Log.Warning(e, "Mécaniques apprises illisibles : on repart de zéro."); Known = new(); }
        Version++;
        saved = Version;
    }

    public void Save(string path)
    {
        if (saved == Version) return;
        saved = Version;
        try { File.WriteAllText(path, JsonSerializer.Serialize(Known)); }
        catch (Exception e) { Plugin.Log.Warning(e, "Mécaniques apprises non enregistrées."); }
    }
}
