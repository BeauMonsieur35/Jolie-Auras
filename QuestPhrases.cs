using System.Text;
using Lumina.Data;
using Lumina.Excel;
using Lumina.Text.ReadOnly;

namespace JolieAuras;

// Textes d'une quête : une clé (TEXT_..._TODO_00) et sa phrase, dans une feuille propre à chaque quête.
[Lumina.Excel.Sheet]
public readonly struct QuestLine(ExcelPage page, uint offset, uint row) : IExcelRow<QuestLine>
{
    public ExcelPage ExcelPage => page;
    public uint RowOffset => offset;
    public uint RowId => row;
    public ReadOnlySeString Key => page.ReadString(offset, offset);
    public ReadOnlySeString Text => page.ReadString(offset + 4, offset);

    static QuestLine IExcelRow<QuestLine>.Create(ExcelPage page, uint offset, uint row) => new(page, offset, row);
}

// Objectifs « En mode de discussion Dire, saisir une phrase contenant… » : la phrase à écrire pour chacun.
public static class QuestPhrases
{
    // Start : début de l'objectif, tel que le jeu l'affiche ; Phrase : ce qu'il faut écrire.
    public readonly record struct Step(string Start, string Phrase);

    private static readonly (char Open, char Close)[] Quotes = { ('“', '”'), ('„', '“'), ('«', '»'), ('「', '」'), ('『', '』'), ('"', '"'), ('”', '”') };

    // id : nom interne de la quête (LUCKMC104_03325).
    public static List<Step> Read(ExcelModule excel, string id, Language language)
    {
        var steps = new List<Step>();
        if (id.Length < 5) return steps;
        var name = $"quest/{id[^5..][..3]}/{id}";
        // Le texte français dit clairement quels objectifs demandent d'écrire ; la phrase est prise dans la langue du jeu.
        var wanted = new HashSet<uint>();
        foreach (var line in excel.GetSheet<QuestLine>(Language.French, name))
            if (line.Key.ExtractText().Contains("_TODO_") && line.Text.ExtractText().Contains("mode de discussion")) wanted.Add(line.RowId);
        if (wanted.Count == 0) return steps;

        var lines = excel.GetSheet<QuestLine>(language, name).Select(l => (l.RowId, Key: l.Key.ExtractText(), Text: Clean(l.Text.ExtractText()))).Where(l => l.Text.Length > 0).ToList();
        // Mots attendus par le jeu, quand la quête les donne à part.
        var keys = lines.Where(l => l.Key.Contains("_SAYTODO_") || l.Key.Contains("_SAY_")).Select(l => l.Text).ToList();
        foreach (var line in lines.Where(l => wanted.Contains(l.RowId)))
        {
            var phrase = Quoted(line.Text);
            if (phrase.Length == 0 || (keys.Count == 1 && !phrase.Contains(keys[0], StringComparison.OrdinalIgnoreCase))) phrase = keys.Count > 0 ? keys[0] : string.Empty;
            // Sans phrase connue (nom à deviner, traduction automatique) : pas de bouton.
            if (phrase.Length is > 0 and < 200) steps.Add(new Step(line.Text, phrase));
        }

        return steps;
    }

    private static string Quoted(string text)
    {
        foreach (var (open, close) in Quotes)
        {
            for (var from = text.IndexOf(open); from >= 0;)
            {
                var to = text.IndexOf(close, from + 1);
                if (to < 0) break;
                var phrase = text[(from + 1)..to].Trim();
                // Le nom du canal est parfois entre guillemets, lui aussi (allemand, japonais).
                if (phrase.Length > 0 && phrase is not ("Sagen" or "Say")) return phrase;
                from = text.IndexOf(open, to + 1);
            }
        }

        return string.Empty;
    }

    // Espaces insécables et retours à la ligne en espaces simples, césures retirées : comme au clavier.
    private static string Clean(string text)
    {
        var clean = new StringBuilder();
        foreach (var c in text)
        {
            if (c == '\u00AD') continue;
            if (char.IsWhiteSpace(c) || char.IsControl(c)) { if (clean.Length > 0 && clean[^1] != ' ') clean.Append(' '); }
            else clean.Append(c);
        }

        return clean.ToString().Trim();
    }
}
