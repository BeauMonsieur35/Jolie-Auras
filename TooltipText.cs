using System.Numerics;
using System.Text.RegularExpressions;
using Dalamud.Bindings.ImGui;

namespace JolieAuras;

// Texte de l'infobulle JolieAuras : certains termes sont colorés (dégâts, soins, mana, durées, effets, conditions).
public static class TooltipText
{
    public static readonly Vector4 Damage = new(1f, 0.55f, 0.4f, 1f);
    public static readonly Vector4 Heal = new(0.5f, 1f, 0.55f, 1f);
    public static readonly Vector4 Mana = new(0.6f, 0.7f, 1f, 1f);
    public static readonly Vector4 Time = new(0.5f, 0.85f, 1f, 1f);
    public static readonly Vector4 Effect = new(1f, 0.85f, 0.4f, 1f);
    public static readonly Vector4 Condition = new(0.95f, 0.6f, 1f, 1f);
    public static readonly Vector4 Number = new(1f, 0.97f, 0.7f, 1f);
    public static readonly Vector4 Normal = new(0.88f, 0.88f, 0.88f, 1f);

    // Les groupes sont testés dans l'ordre : le premier qui correspond donne la couleur. Termes français et anglais.
    private static readonly (Regex Pattern, Vector4 Color)[] Rules =
    {
        (new Regex(@"\d+(?:[.,]\d+)?\s?(?:secondes?|sec|s|minutes?|min|seconds?)\b", RegexOptions.IgnoreCase), Time),
        (new Regex(@"\b(?:dur[ée]e|delai|délai|recharge|recast|incantation|cast time|duration|cooldown)\b", RegexOptions.IgnoreCase), Time),
        (new Regex(@"\b(?:d[ée]g[âa]ts?|puissance|potency|damage|dommages?|critique|critical)\b", RegexOptions.IgnoreCase), Damage),
        (new Regex(@"\b(?:soins?|soigne\w*|rend\w*|restaure\w*|r[ée]g[ée]n[ée]r\w*|PV|HP|heal\w*|restores?|recover\w*)\b", RegexOptions.IgnoreCase), Heal),
        (new Regex(@"\b(?:PM|MP|mana)\b", RegexOptions.IgnoreCase), Mana),
        (new Regex(@"\b(?:bonus|augmente\w*|r[ée]duit\w*|r[ée]duction|effets?|barri[èe]re|bouclier|shield\w*|increases?|reduces?|effects?|vuln[ée]rabilit[ée]\w*)\b", RegexOptions.IgnoreCase), Effect),
        (new Regex(@"\b(?:combo|encha[îi]nement|condition|requiert|requis\w*|uniquement|only|requires?|cible|target|portée|range)\b", RegexOptions.IgnoreCase), Condition),
        (new Regex(@"\d+(?:[.,]\d+)?%?"), Number),
    };

    private static readonly Regex Splitter = new(string.Join("|", Rules.Select(r => "(" + r.Pattern + ")")), RegexOptions.IgnoreCase);

    // Découpe un texte en morceaux colorés.
    public static IEnumerable<(string Text, Vector4 Color)> Colorize(string text)
    {
        var last = 0;
        foreach (Match match in Splitter.Matches(text))
        {
            if (match.Length == 0) continue;
            if (match.Index > last) yield return (text[last..match.Index], Normal);
            var color = Normal;
            for (var i = 0; i < Rules.Length; i++)
                if (match.Groups[i + 1].Success) { color = Rules[i].Color; break; }
            yield return (match.Value, color);
            last = match.Index + match.Length;
        }

        if (last < text.Length) yield return (text[last..], Normal);
    }

    // Dessine le texte avec retour à la ligne aux mots, dans la fenêtre courante (par exemple une infobulle).
    public static void Draw(string text, float width, Vector4 edge = default, int thick = 0)
    {
        var draw = ImGui.GetWindowDrawList();
        var start = ImGui.GetCursorScreenPos();
        var lineHeight = ImGui.GetTextLineHeightWithSpacing();
        float x = 0, y = 0, maxX = 0;

        var lines = text.Replace("\r", string.Empty).Split('\n');
        for (var l = 0; l < lines.Length; l++)
        {
            if (l > 0) { x = 0; y += lineHeight; }
            foreach (var (part, color) in Colorize(lines[l]))
            {
                // Mots et espaces séparés, pour couper la ligne entre deux mots.
                foreach (var word in Regex.Split(part, @"(?<=\s)|(?=\s)").Where(w => w.Length > 0))
                {
                    var size = ImGui.CalcTextSize(word);
                    var space = string.IsNullOrWhiteSpace(word);
                    if (x > 0 && !space && x + size.X > width) { x = 0; y += lineHeight; }
                    if (x == 0 && space) continue;
                    for (var ring = thick; ring > 0 && !space; ring--)
                        foreach (var offset in Overlay.Around) draw.AddText(start + new Vector2(x, y) + offset * ring, ImGui.GetColorU32(edge), word);
                    draw.AddText(start + new Vector2(x, y), ImGui.GetColorU32(color), word);
                    x += size.X;
                    maxX = MathF.Max(maxX, x);
                }
            }
        }

        ImGui.Dummy(new Vector2(MathF.Max(maxX, 1), y + lineHeight));
    }
}
