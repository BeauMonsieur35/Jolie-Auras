using System.Numerics;
using System.Text.RegularExpressions;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.ManagedFontAtlas;
using Dalamud.Interface.Utility;

namespace JolieAuras;

// Infobulle JolieAuras : icône et nom, cases (recharge, portée…), puis la description du jeu rangée en blocs, chiffres à droite.
public static class TooltipText
{
    public static readonly Vector4 Damage = new(1f, 0.55f, 0.4f, 1f);
    public static readonly Vector4 Heal = new(0.5f, 1f, 0.55f, 1f);
    public static readonly Vector4 Time = new(0.5f, 0.85f, 1f, 1f);
    public static readonly Vector4 Condition = new(0.95f, 0.6f, 1f, 1f);
    public static readonly Vector4 Gcd = new(0.2f, 0.78f, 0.7f, 1f);
    public static readonly Vector4 OffGcd = new(0.98f, 0.5f, 0.75f, 1f);
    public static readonly Vector4 Number = new(1f, 0.97f, 0.7f, 1f);
    private static readonly Vector4 Normal = Ui.Cream;
    // Toujours jaune : ne suit pas la couleur du liseré.
    private static readonly Vector4 Title = new(1f, 0.76f, 0.12f, 1f);

    // Une ligne : une phrase (Label vide), ou un nom à gauche et sa valeur à droite.
    public readonly record struct Line(string Label, string Text, Vector4 Color);

    // Un bloc : la description principale (sans titre) ou un effet, avec son trait doré.
    public sealed class Block
    {
        public string Title = string.Empty;
        public readonly List<Line> Lines = new();
    }

    private const RegexOptions Any = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant;
    private static readonly Regex Numbers = new(@"\d+(?:[.,]\d+)?(?:\s?(?:%|s\b))?", Any);
    // « Puissance : 60 Durée : 15s » : un ou plusieurs noms suivis chacun d'un nombre, et rien d'autre.
    private static readonly Regex Pairs = new(@"^(?:\s*(?<k>[^:.\d][^:.]{1,59}?)\s*:\s*(?<v>\d+(?:[.,]\d+)?\s?(?:%|s|PR|PM|PV|PT|MP|HP|GP|CP)?)(?=\s|\.|$)\.?)+\s*$", Any);
    private static readonly Regex Named = new(@"^(?<k>[^:.]{2,60}?)\s*:\s*(?<v>\S.*)$", Any);
    private static readonly Regex Extra = new(@"^(?:effets? additionnels?|additional effects?)$", Any);
    // Ces noms parlent de l'action entière, pas du dernier effet cité.
    private static readonly Regex General = new(@"^(?:combo\b|condition|maximum|puissance du combo|combo |rear combo|flank combo|coût|.* cost$)", Any);
    private static readonly Regex Requirement = new(@"^(?:condition|combo|combo action)$", Any);
    private static readonly Regex Follows = new(@"^(?:cet effet|ces effets|this effect|these effects)\b", Any);
    private static readonly Regex Timing = new(@"\b(?:durée|duration|recharge|recast|délai)\b", Any);
    private static readonly Regex Power = new(@"\b(?:puissance|potency)\b", Any);
    private static readonly Regex Healing = new(@"\b(?:soins?|PV|HP|cure|heal\w*|barrière|barrier)\b", Any);
    private static readonly Regex Hitting = new(@"\b(?:attaques?|attacks?|deals?|dégâts périodiques|damage over time|inflige)\b", Any);
    private static readonly Regex Grants = new(@"^(?:vous )?(?:octroie|grants)\s+(?:l'effet\s+)?(?<n>.+?)(?:\s+(?:à la cible|au lanceur|to target|to self))?\.?$", Any);

    // « consomme une Cartouche d'éther » : la ressource seule, avec son nombre s'il y en a plusieurs.
    private static readonly Regex Spends = new(@"^consomme\s+(?<c>une?|deux|trois|\d+)\s+(?:(?:degrés?|vésicules?)\s+(?:de\s+|d'))?(?<n>.+)$", Any);

    private static string Spent(string value)
    {
        if (Spends.Match(value) is not { Success: true } match) return Regex.Replace(value, @"^consomme\s+(\p{L})", m => m.Groups[1].Value.ToUpper(), Any);
        var count = match.Groups["c"].Value.ToLowerInvariant() switch { "un" or "une" => "1", "deux" => "2", "trois" => "3", var number => number };
        return Upper(match.Groups["n"].Value) + (count == "1" ? string.Empty : $" x{count}");
    }

    private static string Upper(string text) => text.Length == 0 ? text : char.ToUpper(text[0]) + text[1..];
    private static string Spaced(string value) => Regex.Replace(value.Trim(), @"^(\d+(?:[.,]\d+)?)s$", "$1 s");

    // Range la description du jeu. Une forme inconnue reste une phrase simple : rien n'est perdu.
    public static List<Block> Parse(string text)
    {
        var blocks = new List<Block> { new() };
        var said = string.Empty; // dernière phrase lue : dit si une puissance soigne ou frappe
        Block Now() => blocks[^1];
        void Leave() { if (Now().Title.Length > 0) blocks.Add(new Block()); }
        Vector4 Tint(string label) =>
            Timing.IsMatch(label) ? Time
            : Power.IsMatch(label) ? Healing.IsMatch(label) || (Healing.IsMatch(said) && !Hitting.IsMatch(said)) ? Heal : Damage
            : Requirement.IsMatch(label) ? Condition : Number;
        void Row(string label, string value)
        {
            if (General.IsMatch(label)) { Leave(); if (Power.IsMatch(label)) said = string.Empty; }
            Now().Lines.Add(new Line(Upper(label), Requirement.IsMatch(label) ? Spent(value) : Spaced(value), Tint(label)));
        }

        foreach (var raw in text.Replace("\r", string.Empty).Replace('\u00a0', ' ').Replace('\u202f', ' ').Split('\n'))
        {
            var line = raw.Trim();
            if (line.Length == 0) continue;
            if (Pairs.Match(line) is { Success: true } pairs)
            {
                for (var i = 0; i < pairs.Groups["k"].Captures.Count; i++)
                    Row(pairs.Groups["k"].Captures[i].Value.Trim(), pairs.Groups["v"].Captures[i].Value);
                continue;
            }

            if (Named.Match(line) is { Success: true } named)
            {
                var (label, value) = (named.Groups["k"].Value.Trim(), named.Groups["v"].Value.Trim());
                if (Extra.IsMatch(label))
                {
                    said = value;
                    // Un effet court donne son nom au bloc.
                    var brief = value.Length <= 34;
                    var block = new Block { Title = brief ? Upper(value.TrimEnd('.')) : Upper(label) };
                    if (!brief) block.Lines.Add(new Line(string.Empty, Upper(value), Normal));
                    blocks.Add(block);
                    continue;
                }

                if (General.IsMatch(label) || (value.Length <= 30 && !value.EndsWith('.'))) { Row(label, value.TrimEnd('.')); continue; }

                // « Clarté de corindon : réduit… » explique l'effet que le bloc d'avant vient d'octroyer : un seul bloc pour les deux.
                said = value;
                var last = Now();
                var given = last.Lines.FindIndex(l => l.Label.Length == 0 && Grants.Match(l.Text) is { Success: true } g && g.Groups["n"].Value.Equals(label, StringComparison.OrdinalIgnoreCase));
                var inTitle = last.Title.Length > 0 && Grants.Match(last.Title) is { Success: true } t && t.Groups["n"].Value.Equals(label, StringComparison.OrdinalIgnoreCase);
                var words = new Line(string.Empty, Upper(value), Normal);
                if (last.Title.Length > 0 && (given >= 0 || inTitle))
                {
                    // « Bonus du combo » reste dit : seul « Effet additionnel » laisse toute la place au nom.
                    last.Title = inTitle || Extra.IsMatch(last.Title) ? Upper(label) : $"{last.Title} : {Upper(label)}";
                    if (given >= 0) last.Lines[given] = words;
                    else last.Lines.Insert(0, words);
                    continue;
                }

                blocks.Add(new Block { Title = Upper(label), Lines = { words } });
                continue;
            }

            if (!Follows.IsMatch(line)) Leave();
            said = line;
            Now().Lines.Add(new Line(string.Empty, line, Normal));
        }

        blocks.RemoveAll(b => b.Title.Length == 0 && b.Lines.Count == 0);
        return blocks;
    }

    private static string parsedText = "\0";
    private static List<Block> parsed = new();

    // Dessine toute l'infobulle dans la fenêtre courante. icon : 0 sans image ; tall : icône d'effet, plus haute que large.
    public static void Card(ImTextureID? icon, bool tall, string name, string kind, Func<IDisposable?> titleFont, Func<IDisposable?> headFont, IReadOnlyList<(string Label, string Value)> facts, string description, Vector4 body, Vector4 edge = default, int thick = 0, bool? gcd = null)
    {
        if (description != parsedText) (parsedText, parsed) = (description, Parse(description));

        var draw = ImGui.GetWindowDrawList();
        var origin = ImGui.GetCursorScreenPos();
        var em = ImGui.GetFontSize();
        var width = MathF.Round(em * 23);
        var step = MathF.Round(em * 1.35f);
        var muted = ImGui.GetColorU32(Ui.Muted);
        float y = 0;

        void Put(float x, float top, string text, uint color)
        {
            var at = new Vector2(MathF.Round(origin.X + x), MathF.Round(origin.Y + top));
            for (var ring = thick; ring > 0; ring--)
                foreach (var offset in Overlay.Around) draw.AddText(at + offset * ring, ImGui.GetColorU32(edge), text);
            draw.AddText(at, color, text);
        }

        // Texte courant : la couleur choisie.
        Vector4 Ink(Vector4 color) => color == Normal ? body : color;

        // Phrase avec retour à la ligne entre deux mots ; seuls les nombres sont colorés.
        void Sentence(float x, string text, Vector4 color)
        {
            var at = x;
            foreach (var word in Regex.Split(text, @"(?<=\d)\s(?=%)|\s+").Where(w => w.Length > 0))
            {
                var wide = ImGui.CalcTextSize(word).X;
                if (at > x && at + wide > width) { at = x; y += step; }
                var last = 0;
                var pen = at;
                void Piece(string piece, Vector4 tint)
                {
                    if (piece.Length == 0) return;
                    Put(pen, y, piece, ImGui.GetColorU32(tint));
                    pen += ImGui.CalcTextSize(piece).X;
                }

                foreach (Match match in Numbers.Matches(word))
                {
                    Piece(word[last..match.Index], Ink(color));
                    Piece(match.Value, color == Normal ? Number : color);
                    last = match.Index + match.Length;
                }

                Piece(word[last..], Ink(color));
                at += wide + ImGui.CalcTextSize(" ").X;
            }

            y += step;
        }

        // Icône, nom et type.
        var head = MathF.Round(em * 2.7f);
        var left = 0f;
        if (icon is { } picture)
        {
            var size = new Vector2(tall ? MathF.Round(head * 0.75f) : head, head);
            draw.AddImage(picture, origin, origin + size);
            left = size.X + em * 0.65f;
        }

        var big = MathF.Round(em * 22 / 18);
        using (titleFont())
        {
            // Un nom trop long élargit l'infobulle plutôt que d'être coupé.
            width = MathF.Max(width, MathF.Ceiling(left + ImGui.CalcTextSize(name).X + (gcd == null ? 0 : em)));
            Put(left, kind.Length > 0 ? 0 : (head - ImGui.GetFontSize()) / 2, name, ImGui.GetColorU32(body));
        }

        if (kind.Length > 0) Put(left, big * 1.2f, kind, muted);

        // Coin de couleur en haut à droite : GCD ou oGCD, écrit juste dessous.
        if (gcd is { } main)
        {
            var (tint, word) = main ? (Gcd, "GCD") : (OffGcd, "oGCD");
            var pad = ImGui.GetStyle().WindowPadding;
            var corner = origin + new Vector2(width + pad.X, -pad.Y);
            var side = em * 1.5f;
            // Sous le liseré, et arrondi comme le coin de la fenêtre.
            var under = MathF.Max(2, MathF.Round(3 * ImGuiHelpers.GlobalScale));
            var round = ImGui.GetStyle().WindowRounding;
            draw.PushClipRect(corner + new Vector2(-side, under), corner + new Vector2(0, side), false);
            draw.PathClear();
            draw.PathLineTo(corner - new Vector2(side, 0));
            draw.PathArcTo(corner + new Vector2(-round, round), round, -MathF.PI / 2, 0, 12);
            draw.PathLineTo(corner + new Vector2(0, side));
            draw.PathFillConvex(ImGui.GetColorU32(tint));
            draw.PopClipRect();
            Put(width - ImGui.CalcTextSize(word).X, big * 1.2f, word, ImGui.GetColorU32(tint));
        }

        y = head + em * 0.5f;

        // Cases, deux par ligne.
        var gap = MathF.Round(em * 0.45f);
        var cell = (width - gap) / 2;
        var tallCell = MathF.Round(em * 1.65f);
        for (var i = 0; i < facts.Count; i++)
        {
            var (label, value) = facts[i];
            var x = i % 2 * (cell + gap);
            var from = origin + new Vector2(x, y);
            draw.AddRectFilled(from, from + new Vector2(cell, tallCell), ImGui.GetColorU32(Ui.Night(0.13f)), MathF.Round(em * 0.4f));
            var top = y + (tallCell - em) / 2;
            Put(x + em * 0.5f, top, label, muted);
            Put(x + cell - em * 0.5f - ImGui.CalcTextSize(value).X, top, value, ImGui.GetColorU32(Vector4.One));
            if (i % 2 == 1 || i == facts.Count - 1) y += tallCell + gap;
        }

        for (var b = 0; b < parsed.Count; b++)
        {
            var block = parsed[b];
            if (b > 0) y += em * 0.4f;
            var x = block.Title.Length > 0 ? MathF.Round(em * 0.7f) : 0;
            var start = y;
            if (block.Title.Length > 0)
                using (headFont()) Sentence(x, block.Title, Title);
            foreach (var line in block.Lines)
            {
                if (line.Label.Length == 0) { Sentence(x, line.Text, line.Color); continue; }
                Put(x, y, line.Label, muted);
                var wide = ImGui.CalcTextSize(line.Text).X;
                // Valeur trop longue pour tenir à droite : dessous, sur plusieurs lignes.
                if (x + ImGui.CalcTextSize(line.Label).X + em + wide > width) { y += step; Sentence(x, line.Text, line.Color); continue; }
                Put(width - wide, y, line.Text, ImGui.GetColorU32(Ink(line.Color)));
                y += step;
            }

            if (x > 0) draw.AddRectFilled(origin + new Vector2(0, start), origin + new Vector2(MathF.Max(2, MathF.Round(2 * ImGuiHelpers.GlobalScale)), y - (step - em) / 2), ImGui.GetColorU32(Title with { W = 0.35f }));
        }

        ImGui.Dummy(new Vector2(width, y - (step - em)));
    }
}
