using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Game.ClientState.Conditions;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace JolieAuras;

// Réglages d'un cadre selon le rôle ou le job. Le cadre porte toujours les réglages affichés à l'écran (Worn) ;
// un rôle ne garde que ce qui diffère de « Tous » : le reste continue de le suivre.
public static class FrameRoles
{
    public const uint Tanks = 1001, Healers = 1004, Dps = 1002;

    // Jamais propres à un rôle : l'interrupteur du module, l'aperçu, et le rangement lui-même.
    private static readonly string[] Shared =
    {
        nameof(UnitFrameConfig.Enabled), nameof(UnitFrameConfig.Worn), nameof(UnitFrameConfig.Common), nameof(UnitFrameConfig.Own), nameof(PartyFrameConfig.PreviewFour),
        nameof(PartyFrameConfig.PlaceByJob), nameof(PartyFrameConfig.PlaceJob), nameof(PartyFrameConfig.CommonPlace), nameof(PartyFrameConfig.JobPlaces),
    };

    private static readonly JsonSerializerSettings Json = new() { ObjectCreationHandling = ObjectCreationHandling.Replace };
    private static readonly JsonMergeSettings Over = new() { MergeArrayHandling = MergeArrayHandling.Replace, MergeNullValueHandling = MergeNullValueHandling.Merge };

    // Tous les réglages du cadre, avec ce à quoi il est attaché. Attaché : sa place vient de là, elle n'est pas gardée.
    public static JObject Read(UnitFrameConfig frame, Link? link)
    {
        var all = JObject.Parse(JsonConvert.SerializeObject(frame, Json));
        foreach (var name in Shared) all.Remove(name);
        if (link != null) all.Remove(nameof(UnitFrameConfig.Position));
        all[nameof(Link)] = link == null ? JValue.CreateNull() : JObject.Parse(JsonConvert.SerializeObject(link, Json));
        return all;
    }

    public static Link? Write(UnitFrameConfig frame, JObject all)
    {
        var values = (JObject)all.DeepClone();
        var link = values[nameof(Link)] is JObject held ? held.ToObject<Link>() : null;
        values.Remove(nameof(Link));
        foreach (var name in Shared) values.Remove(name);
        JsonConvert.PopulateObject(values.ToString(Formatting.None), frame, Json);
        return link;
    }

    // Ce qui change de « from » à « to ».
    public static JObject Diff(JObject from, JObject to)
    {
        var diff = new JObject();
        foreach (var part in to.Properties())
        {
            var old = from[part.Name];
            if (old != null && JToken.DeepEquals(old, part.Value)) continue;
            // Une place ou une couleur est gardée entière, un attachement aussi.
            if (old is JObject a && part.Value is JObject b && part.Name != nameof(Link) && !Whole(b))
            {
                var inner = Diff(a, b);
                if (inner.Count > 0) diff[part.Name] = inner;
            }
            else diff[part.Name] = part.Value.DeepClone();
        }

        return diff;
    }

    private static bool Whole(JObject value) => value.Properties().All(p => p.Name is "X" or "Y" or "Z" or "W");

    public static JObject Merge(JObject common, JObject? own)
    {
        var all = (JObject)common.DeepClone();
        if (own != null) all.Merge(own, Over);
        return all;
    }

    public static JObject Full(string common, string? own) => Merge(JObject.Parse(common), own == null ? null : JObject.Parse(own));

    // Range les réglages à l'écran à leur nom ; pareils que « Tous », il n'y a rien à garder.
    public static void Keep(UnitFrameConfig frame, Link? link)
    {
        if (frame.Worn == 0 || frame.Common == null) return;
        var diff = Diff(JObject.Parse(frame.Common), Read(frame, link));
        if (diff.Count == 0) frame.Own.Remove(frame.Worn);
        else frame.Own[frame.Worn] = diff.ToString(Formatting.None);
    }

    // Met au cadre les réglages d'un rôle, d'un job, ou de « Tous » (0). Rend ce à quoi il est attaché.
    public static Link? Wear(UnitFrameConfig frame, Link? link, uint key)
    {
        Keep(frame, link);
        var common = frame.Worn != 0 && frame.Common != null ? frame.Common : Read(frame, link).ToString(Formatting.None);
        var held = Write(frame, Full(common, frame.Own.GetValueOrDefault(key)));
        (frame.Worn, frame.Common) = (key, key == 0 ? null : common);
        return held;
    }

    // Donne aux réglages à l'écran ceux d'un autre rôle.
    public static Link? Copy(UnitFrameConfig frame, Link? link, uint from)
    {
        Keep(frame, link);
        var common = frame.Worn != 0 && frame.Common != null ? frame.Common : Read(frame, link).ToString(Formatting.None);
        return Write(frame, Full(common, frame.Own.GetValueOrDefault(from)));
    }

    // Un changement fait pour tout le monde (page Général) : « Tous » et chaque rôle le prennent.
    public static void Spread(UnitFrameConfig frame, JObject before, JObject after)
    {
        var change = Diff(before, after);
        if (change.Count == 0) return;
        var was = frame.Worn != 0 && frame.Common != null ? JObject.Parse(frame.Common) : before;
        var common = Merge(was, change);
        foreach (var key in frame.Own.Keys.ToList())
        {
            var own = Diff(common, Merge(Merge(was, JObject.Parse(frame.Own[key])), change));
            if (own.Count == 0) frame.Own.Remove(key);
            else frame.Own[key] = own.ToString(Formatting.None);
        }

        if (frame.Worn != 0) frame.Common = common.ToString(Formatting.None);
    }
}

public sealed partial class Overlay
{
    private static readonly (string Id, Func<Config, UnitFrameConfig> Of)[] RoleFrames =
    {
        ("cadrejoueur", c => c.PlayerFrame), ("cadrecible", c => c.TargetFrame), ("cadrecibledecible", c => c.TargetTargetFrame), ("cadrefocus", c => c.FocusFrame),
        ("cadregroupe", c => c.PartyFrames), ("cadrealliance1", c => c.AllianceOne), ("cadrealliance2", c => c.AllianceTwo),
    };

    private (uint? Pick, uint Job) rolesFor = (null, uint.MaxValue);
    private bool rolesFight;

    private static uint RoleKey(uint job) => RoleOf(job) switch { 1 => FrameRoles.Tanks, 4 => FrameRoles.Healers, 0 => 0, _ => FrameRoles.Dps };

    private Link? LinkOf(string id) => Config.Links?.GetValueOrDefault(id);

    private void Hold(string id, Link? link)
    {
        if (link != null) (Config.Links ??= new())[id] = link;
        else Config.Links?.Remove(id);
        linkPlaces.Remove(id);
    }

    // Chaque cadre porte les réglages du job, sinon du rôle, sinon ceux de tous. Pendant les réglages : ceux qu'on a choisi de régler.
    private void FollowRoles(uint job)
    {
        EnsureAnchor();
        var fight = Plugin.Condition[ConditionFlag.InCombat];
        // Fenêtre fermée, ou un combat commence : retour à mon rôle.
        if (!plugin.Settings.IsOpen || (fight && !rolesFight)) plugin.Settings.FrameKey = null;
        rolesFight = fight;
        var now = (plugin.Settings.FrameKey, job);
        var turn = now != rolesFor;
        rolesFor = now;
        var changed = false;
        foreach (var (id, of) in RoleFrames)
        {
            var frame = of(Config);
            if (frame is PartyFrameConfig { PlaceByJob: true } party) { FromPlaces(id, party); changed = true; }
            if (turn) FrameRoles.Keep(frame, LinkOf(id));
            bool Has(uint key) => key != 0 && (frame.Own.ContainsKey(key) || (!turn && frame.Worn == key));
            var role = RoleKey(job);
            var wanted = plugin.Settings.FrameKey ?? (Has(job) ? job : Has(role) ? role : 0);
            if (wanted == frame.Worn) continue;
            Hold(id, FrameRoles.Wear(frame, LinkOf(id), wanted));
            changed = true;
        }

        if (changed) plugin.Save();
    }

    internal void CopyRole(UnitFrameConfig frame, uint from)
    {
        foreach (var (id, of) in RoleFrames)
            if (of(Config) == frame) Hold(id, FrameRoles.Copy(frame, LinkOf(id), from));
    }

    // Un changement de la page Général vaut pour tous les rôles.
    internal void ForAllRoles(Action change)
    {
        var frames = RoleFrames.Select(f => (f.Id, Frame: f.Of(Config))).ToList();
        foreach (var (id, frame) in frames) FrameRoles.Keep(frame, LinkOf(id));
        var before = frames.Select(f => FrameRoles.Read(f.Frame, LinkOf(f.Id))).ToList();
        change();
        for (var i = 0; i < frames.Count; i++) FrameRoles.Spread(frames[i].Frame, before[i], FrameRoles.Read(frames[i].Frame, LinkOf(frames[i].Id)));
    }

    // Ancienne « disposition selon le job » : chaque job garde la même place, dans ses propres réglages.
    private void FromPlaces(string id, PartyFrameConfig party)
    {
        var places = new Dictionary<uint, PartyPlace>(party.JobPlaces);
        if (party.PlaceJob != 0) places[party.PlaceJob] = party.Place;
        var link = LinkOf(id);
        var common = At(MyJob, party.CommonPlace ?? party.Place);
        foreach (var (job, place) in places)
            if (FrameRoles.Diff(common, At(job, place)) is { Count: > 0 } own) party.Own[job] = own.ToString(Formatting.None);
        Hold(id, FrameRoles.Write(party, common));
        (party.PlaceByJob, party.PlaceJob, party.CommonPlace, party.JobPlaces) = (false, 0, null, new());

        JObject At(uint job, PartyPlace place)
        {
            party.Place = place;
            if (link == null || PieceOf(id) is not { } mine) return FrameRoles.Read(party, link);
            // Attaché : l'écart qui le met à cette place.
            if ((link.To == JobIcons ? AnchorBox(job) : PieceOf(link.To)?.Box) is not { } to) return FrameRoles.Read(party, link);
            var held = new Link { To = link.To, Side = link.Side, FromTop = true };
            Measure(held, to, mine.Box);
            return FrameRoles.Read(party, held);
        }
    }
}

public sealed partial class SettingsWindow
{
    // Le rôle ou le job dont on règle les cadres ; nul : celui du moment.
    internal uint? FrameKey;

    private static readonly string[] RoleNames = { "Tous", "Tanks", "Soigneurs", "DPS" };
    private static readonly uint[] RoleKeys = { 0, FrameRoles.Tanks, FrameRoles.Healers, FrameRoles.Dps };

    private string KeyName(uint key) => Array.IndexOf(RoleKeys, key) is >= 0 and var at ? RoleNames[at] : plugin.Data.JobName(key);

    // En haut de chaque onglet d'un cadre : pour qui on règle.
    private void RoleCard(UnitFrameConfig c)
    {
        Ui.Card("Pour qui je règle", "Choisis un rôle : tout ce que tu changes ensuite sur ce cadre, sa place comprise, ne vaut que pour lui. Le reste continue de suivre « Tous ».\nLe cadre prend tout de suite cet aspect à l'écran. Il revient à ton rôle quand tu fermes les réglages, ou quand un combat commence.\nSeul l'interrupteur du cadre est commun à tous.");
        Ui.Row("Je règle pour");
        var at = Array.IndexOf(RoleKeys, c.Worn);
        if (Ui.Segments(ref at, RoleNames)) FrameKey = RoleKeys[at];
        Ui.EndRow();
        Ui.Row("Un seul job", "Pour un job différent du reste de son rôle. Ses réglages passent avant ceux du rôle.");
        Ui.List(at < 0 ? KeyName(c.Worn) : "Aucun", () =>
        {
            if (ImGui.Selectable("Aucun", at >= 0) && at < 0) FrameKey = 0;
            JobList(at < 0 ? c.Worn : 0, false, 0, id => FrameKey = id);
        }, 0, "jobcadre");
        Ui.EndRow();
        Ui.Row("Copier depuis", "Remplace les réglages choisis au-dessus par ceux d'un autre rôle, place comprise. Copier « Tous » leur fait de nouveau tout suivre.");
        Ui.List("Choisir", () =>
        {
            foreach (var key in RoleKeys.Concat(c.Own.Keys.Where(k => !RoleKeys.Contains(k)).Order()))
                if (key != c.Worn && ImGui.Selectable($"{KeyName(key)}##copie{key}")) later = () => { plugin.Display.CopyRole(c, key); touched = true; };
        }, 0, "copierole");
        Ui.EndRow();
        var own = c.Own.Keys.Where(k => k != c.Worn).OrderByDescending(k => k > 1000).ThenBy(k => k).Select(KeyName).ToList();
        if (own.Count > 0) Ui.Note("Ont déjà leurs propres réglages : " + string.Join(", ", own) + ".");
        Ui.EndCard();
    }
}
