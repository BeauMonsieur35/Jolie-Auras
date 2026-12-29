using System.Numerics;
using System.Text;
using Dalamud.Bindings.ImGui;
using Dalamud.Game.ClientState.Objects.Types;

namespace JolieAuras;

// Texte ajouté à une nameplate ou à un cadre.
public sealed class FrameText
{
    public bool Show { get; set; } = true;
    public string Tag { get; set; } = "[pourcent]";
    public FramePlace Place { get; set; } = FramePlace.Inside;
    public Align Align { get; set; } = Align.Center;
    public CdText Style { get; set; } = new() { Font = Fonts.Expressway, Points = 16 };
}

// Tags : [nom], [pourcent], [valeur]... remplacés par ce qu'on lit sur la personne affichée.
public static class TextTags
{
    public static readonly (string Label, string Tag)[] Names =
    {
        ("Nom", "[nom]"), ("Prénom", "[prenom]"), ("Initiales", "[initiales]"), ("Niveau et nom", "Niv. [niveau] [nom]"),
        ("Niveau et prénom", "Niv. [niveau] [prenom]"), ("Niveau et initiales", "Niv. [niveau] [initiales]"), ("Nom et distance", "[nom] [distance]"),
    };

    public static readonly (string Label, string Tag)[] Life =
    {
        ("Vie en %", "[pourcent]"), ("Vie en % avec décimale", "[pourcent:precis]"), ("Vie : 54,0k", "[valeur:court]"), ("Vie : 54 000", "[valeur]"),
        ("Vie : 54,0k   54 %", "[valeur:court]   [pourcent]"), ("Vie : 54,0k / 100,0k", "[valeur:court] / [max:court]"), ("Vie : 54 000 / 100 000", "[valeur] / [max]"),
        ("Vie manquante", "[manque:court]"), ("Vie maximum", "[max:court]"),
    };

    public static readonly (string Label, string Tag)[] Mana = { ("Mana : 10 000", "[mana]"), ("Mana : 10,0k", "[mana:court]"), ("Mana en %", "[mana:pourcent]") };

    public static readonly (string Label, string Tag)[] Levels = { ("Niv. 100", "Niv. [niveau]"), ("100", "[niveau]") };

    public static readonly (string Label, string Tag)[] Casts =
    {
        ("Nom du sort", "[sort]"), ("Temps restant", "[temps]"), ("Temps restant / total", "[temps] / [total]"), ("Temps écoulé / total", "[ecoule] / [total]"),
        ("Nom et temps", "[sort] [temps]"), ("Cible du sort", "[cible:sort]"), ("Nom et cible", "[sort] > [cible:sort]"),
    };

    public static readonly (string Label, string Tag)[] Others =
    {
        ("Distance", "[distance]"), ("Sa cible", "[cible]"), ("Job", "[job]"), ("Bouclier", "[bouclier]"), ("Bouclier en %", "[bouclier:pourcent]"), ("Mana", "[mana]"), ("Mana en %", "[mana:pourcent]"),
    };

    public static readonly (string Label, string Tag)[] All = Life.Concat(Names).Concat(Levels).Concat(Others).Concat(Casts).ToArray();

    public const string Help = "Écris ce que tu veux autour des tags.\n[nom] [prenom] [initiales] [niveau] [job]\n[pourcent] [pourcent:precis] [valeur] [max] [manque]\n[bouclier] [bouclier:pourcent] [mana] [mana:pourcent]\n[distance] [cible]\n[sort] [temps] [ecoule] [total] [cible:sort]\nAjoute :court pour 54,0k, par exemple [valeur:court].";
}

public sealed partial class Overlay
{
    // Ce que les tags peuvent lire.
    private readonly record struct TagSource(IGameObject? Object, string Name, bool Player, int Level, uint Job, float Hp, float MaxHp, float Mp, float MaxMp, float Shield, float Distance, bool Dead,
        (string Name, uint Icon, float Now, float Total, bool Interruptible)? Cast, string Victim, string CastTarget);

    private static TagSource Source(Plate p) => new(p.Object, p.Name, false, p.Level, 0, p.Hp, p.MaxHp, 0, 0, p.Shield, p.Distance, false, p.Cast, p.Victim, p.CastTarget);
    private static TagSource Source(FrameUnit u) => new(u.Object, u.Name, u.Player, u.Level, u.Hostile ? 0 : u.Job, u.Hp, u.MaxHp, u.Mp, u.Hostile ? 0 : u.MaxMp, u.Shield, u.Distance, u.Dead, u.Cast, u.Victim, u.CastTarget);

    private static readonly string[] LifeTags = { "[pourcent", "[valeur", "[max", "[manque" };
    private static readonly string[] NameTags = { "[nom", "[prenom", "[initiales" };

    private string Fill(string tag, in TagSource s)
    {
        if (!tag.Contains('[')) return tag;
        // À terre, ou sans points de vie : le texte de vie n'a plus de sens.
        if (s.Dead || s.MaxHp <= 0)
        {
            var life = false;
            foreach (var t in LifeTags) life |= tag.Contains(t);
            var named = false;
            foreach (var t in NameTags) named |= tag.Contains(t);
            if (life && !named) return s.Dead && (tag.Contains("[pourcent") || tag.Contains("[valeur")) ? "Mort" : string.Empty;
        }

        if (s.Level <= 0) tag = tag.Replace("Niv. [niveau]", string.Empty);
        var text = new StringBuilder();
        var dead = false;
        for (var i = 0; i < tag.Length;)
        {
            var end = tag[i] == '[' ? tag.IndexOf(']', i) : -1;
            if (end < 0) { text.Append(tag[i++]); continue; }
            var word = tag[(i + 1)..end];
            if (s.Dead && LifeTags.Any(t => ("[" + word).StartsWith(t))) { if (!dead) text.Append("Mort"); dead = true; }
            // Tag inconnu : laissé tel quel, pour voir la faute.
            else text.Append(Read(word, s) ?? $"[{word}]");
            i = end + 1;
        }

        return text.ToString().Trim();
    }

    private string? Read(string word, in TagSource s)
    {
        var life = s.MaxHp > 0 ? Math.Clamp(s.Hp / s.MaxHp, 0, 1) : 0;
        var shield = s.MaxHp * s.Shield;
        var lost = MathF.Max(0, s.MaxHp - s.Hp);
        return word switch
        {
            "nom" => s.Name,
            "prenom" or "prénom" => First(s, false),
            "initiales" => First(s, true),
            "niveau" => s.Level > 0 ? s.Level.ToString() : string.Empty,
            "job" => s.Job != 0 ? plugin.Data.JobName(s.Job) : string.Empty,
            "pourcent" => s.MaxHp > 0 ? $"{MathF.Ceiling(life * 100):0} %" : string.Empty,
            "pourcent:precis" or "pourcent:précis" => s.MaxHp > 0 ? Tenth(MathF.Ceiling(life * 1000) / 10) + " %" : string.Empty,
            "valeur" => WholeNumber(s.Hp),
            "valeur:court" => PlateNumber(s.Hp),
            "max" => WholeNumber(s.MaxHp),
            "max:court" => PlateNumber(s.MaxHp),
            "manque" => lost > 0 ? WholeNumber(lost) : string.Empty,
            "manque:court" => lost > 0 ? PlateNumber(lost) : string.Empty,
            "bouclier" or "bouclier:court" => shield > 0 ? PlateNumber(shield) : string.Empty,
            "bouclier:pourcent" => s.Shield > 0 ? $"{s.Shield * 100:0} %" : string.Empty,
            "mana" => s.MaxMp > 0 ? WholeNumber(s.Mp) : string.Empty,
            "mana:court" => s.MaxMp > 0 ? PlateNumber(s.Mp) : string.Empty,
            "mana:pourcent" => s.MaxMp > 0 ? $"{s.Mp / s.MaxMp * 100:0} %" : string.Empty,
            "distance" => s.Distance >= 0 ? $"{s.Distance:0} m" : string.Empty,
            "cible" => Overlay.TargetOf(s.Object)?.Name.TextValue ?? s.Victim,
            "sort" => s.Cast?.Name ?? string.Empty,
            "temps" => s.Cast is { } c ? Tenth(MathF.Max(0, c.Total - c.Now)) : string.Empty,
            "ecoule" or "écoulé" => s.Cast is { } c ? Tenth(c.Now) : string.Empty,
            "total" => s.Cast is { } c ? Tenth(c.Total) : string.Empty,
            "cible:sort" => s.Cast == null ? string.Empty : s.Object is IBattleChara b ? Plugin.Objects.SearchById(b.CastTargetObjectId)?.Name.TextValue ?? string.Empty : s.CastTarget,
            _ => null,
        };

        static string Tenth(float value) => value.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture).Replace('.', ',');

        // Prénom ou initiales : pour les joueurs seulement.
        static string First(in TagSource s, bool letters)
        {
            var words = s.Name.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            return !s.Player || words.Length < 2 ? s.Name : letters ? string.Join(" ", words.Select(w => w[..1] + ".")) : words[0];
        }
    }

    // Textes ajoutés. « around » : tout ce qui est occupé ; « inside » : la place des textes dans la barre.
    private void DrawExtraTexts(List<FrameText>? texts, in TagSource source, Vector2 around, Vector2 aroundSize, Vector2 inside, Vector2 insideSize, float pad, float global, float zoom)
    {
        if (texts == null) return;
        foreach (var extra in texts)
        {
            if (!extra.Show || Fill(extra.Tag, source) is not { Length: > 0 } text) continue;
            var line = Snap((extra.Style.Points + 4) * global * zoom);
            var (min, size, align, gap) = extra.Place switch
            {
                FramePlace.Above => (around - new Vector2(0, line), new Vector2(aroundSize.X, line), extra.Align, 0f),
                FramePlace.Below => (around + new Vector2(0, aroundSize.Y), new Vector2(aroundSize.X, line), extra.Align, 0f),
                FramePlace.Left => (inside with { X = around.X - aroundSize.X }, insideSize with { X = aroundSize.X }, Align.End, pad),
                FramePlace.Right => (inside with { X = around.X + aroundSize.X }, insideSize with { X = aroundSize.X }, Align.Start, pad),
                FramePlace.LeftTop => (new Vector2(around.X - aroundSize.X, inside.Y), new Vector2(aroundSize.X, line), Align.End, pad),
                FramePlace.LeftBottom => (new Vector2(around.X - aroundSize.X, inside.Y + insideSize.Y - line), new Vector2(aroundSize.X, line), Align.End, pad),
                FramePlace.RightTop => (new Vector2(around.X + aroundSize.X, inside.Y), new Vector2(aroundSize.X, line), Align.Start, pad),
                FramePlace.RightBottom => (new Vector2(around.X + aroundSize.X, inside.Y + insideSize.Y - line), new Vector2(aroundSize.X, line), Align.Start, pad),
                FramePlace.InsideTop => (inside, insideSize with { Y = line }, extra.Align, pad),
                FramePlace.InsideBottom => (inside + new Vector2(0, insideSize.Y - line), insideSize with { Y = line }, extra.Align, pad),
                _ => (inside, insideSize, extra.Align, pad),
            };
            PlateText(extra.Style, text, min, size, gap, align, zoom, extra.Style.Color);
        }
    }
}

public sealed partial class SettingsWindow
{
    // Carte complète d'un texte : la même pour les nameplates, les cadres et leurs incantations.
    private void TextCard(string title, bool on, Action<bool> set, (string Label, string Tag)[] choices, string tag, Action<string> setTag, CdText style, Align align, Action<Align> setAlign,
        string help = "", FramePlace? place = null, Action<FramePlace>? setPlace = null, Action? more = null, string tagHelp = TextTags.Help)
    {
        if (TogCard(title, on, set, help))
        {
            Ui.Row("Affichage");
            var at = Array.FindIndex(choices, c => c.Tag == tag);
            Ui.List(at < 0 ? "Personnalisé" : choices[at].Label, () =>
            {
                for (var i = 0; i < choices.Length; i++)
                    if (ImGui.Selectable($"{choices[i].Label}##{i}", i == at)) { setTag(choices[i].Tag); touched = true; }
            });
            Ui.EndRow();
            var text = tag;
            if (Ui.Input("Tag", ref text, "[nom] [pourcent] [valeur]", 120, tagHelp)) { setTag(text); touched = true; }
            Ui.Row("Police et couleur");
            Style(style, 0);
            Ui.EndRow();
            Num("Taille", style.Points, 8, 80, v => style.Points = v);
            if (place is { } side) FramePlacing(side, setPlace!, align, setAlign);
            else Seg("Alignement", LongAligns, Math.Max(0, Array.IndexOf(CdAlignValues, align)), v => setAlign(CdAlignValues[v]));
            Num("Décalage X", style.X, -300, 300, v => style.X = v);
            Num("Décalage Y", -style.Y, -300, 300, v => style.Y = -v);
            more?.Invoke();
        }

        Ui.EndCard();
    }

    private void ExtraTexts(List<FrameText> texts)
    {
        if (Ui.CardButton("Mes textes", "+ Texte", "Ajoute autant de textes que tu veux : vie, distance, cible, mana...")) { texts.Add(new FrameText()); touched = true; }
        Ui.EndCard();
        if (texts.Count == 0) return;
        FrameText? gone = null;
        Ui.Split();
        for (var column = 0; column < 2; column++)
        {
            if (column == 1) Ui.SecondColumn();
            for (var i = column; i < texts.Count; i += 2)
            {
                var t = texts[i];
                TextCard($"Texte {i + 1}", t.Show, v => t.Show = v, TextTags.All, t.Tag, v => t.Tag = v, t.Style, t.Align, v => t.Align = v, string.Empty, t.Place, v => t.Place = v, () =>
                {
                    Ui.Row("##retirer");
                    if (Ui.PlaceButton("Retirer ce texte")) gone = t;
                    Ui.EndRow();
                });
            }
        }

        Ui.Join();
        if (gone == null) return;
        texts.Remove(gone);
        touched = true;
    }
}
