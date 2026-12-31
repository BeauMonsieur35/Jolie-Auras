using System.Numerics;
using Dalamud.Bindings.ImGui;

namespace JolieAuras;

// Page « Jauges de job » : mana et jauges des jobs, en barre ou en formes.
public sealed partial class SettingsWindow
{
    private static readonly string[] BarRuleTypes = { "Si inférieur ou égal à", "Effet présent", "Si supérieur ou égal à" };

    internal string BarName(TrackerBar b, bool state = true)
    {
        var title = b.Name.Length > 0 ? b.Name
            : b.Source == BarSource.Mana ? "Mana"
            : b.Source == BarSource.Health ? "Points de vie"
            : b.Source == BarSource.Gauge ? Gauges.Find(b.GaugeId)?.Label ?? "Jauge"
            : b.Id != 0 ? plugin.Data.EntryName(new Entry { Kind = b.Kind, Id = b.Id }) : "Jauge vide";
        return b.Enabled || !state ? title : $"{title} (désactivée)";
    }

    private void DrawBarPage(int tab)
    {
        var bar = ChosenBar(SceneJob());
        if (bar == null) { Ui.Note("Aucune jauge pour ce job."); return; }
        ImGui.PushID(bar.Key.ToString());
        if (tab == 0) DrawBarShape(bar);
        else DrawBarColors(bar);
        ImGui.PopID();
    }

    private void CopyBar(TrackerBar bar)
    {
        var copy = TrackerBar.CopyAll(new[] { bar })[0];
        copy.Position = bar.Position + new Vector2(0, (bar.AsShapes ? bar.ShapeSize : bar.Height) + 6);
        // Au-dessus des icônes : la place libre suivante, pas par-dessus l'originale.
        if (copy is { FollowGroup: not null, FollowAbove: true }) copy.FollowGap = FreeGap(copy);
        later = () => { plugin.Bars.Add(copy); selectedBar = copy.Key; };
    }

    private void CopyBarStyle(TrackerBar bar)
    {
        foreach (var other in plugin.Bars.Where(b => b.JobId == bar.JobId && b != bar))
        {
            other.Width = bar.Width; other.Height = bar.Height;
            (other.ShapeSize, other.ShapeGap) = (bar.ShapeSize, bar.ShapeGap);
            // Les symboles sont propres à leur jauge.
            if (bar.Shape < Shapes.Names.Length) other.Shape = bar.Shape;
            // Barre et formes ont chacune leur échelle et leur taille de texte.
            if (other.AsShapes == bar.AsShapes) (other.Scale, other.TextSize, other.TimeSize) = (bar.Scale, bar.TextSize, bar.TimeSize);
            (other.Alpha, other.TimeFont, other.TimeOutline, other.TimeOutlineColor, other.TimeOutlineWidth) = (bar.Alpha, bar.TimeFont, bar.TimeOutline, bar.TimeOutlineColor, bar.TimeOutlineWidth);
            (other.Outline, other.OutlineWidth, other.OutlineColor, other.OutlineFull) = (bar.Outline, bar.OutlineWidth, bar.OutlineColor, bar.OutlineFull);
            other.BackColor = bar.BackColor; other.Texture = bar.Texture;
            other.SegmentMerged = bar.SegmentMerged; other.SegmentGap = bar.SegmentGap;
            other.TextFont = bar.TextFont;
            other.TextOutline = bar.TextOutline; other.TextOutlineColor = bar.TextOutlineColor; other.TextOutlineWidth = bar.TextOutlineWidth;
        }

        touched = true;
    }

    private void DrawBarShape(TrackerBar bar)
    {
        Ui.Columns();
        Ui.Card("Apparence");
        var named = NamedCells(bar);
        Seg("Style", new[] { "Barre", "Formes" }, bar.AsShapes ? 1 : 0, v => bar.SwitchTo(v == 1), "Chacun garde sa taille, sa place et ses textes quand tu passes de l'un à l'autre.");
        if (bar.AsShapes)
        {
            Ui.Row("Forme");
            var symbols = bar.Source == BarSource.Gauge ? Gauges.Find(bar.GaugeId)?.Symbols : null;
            var shape = bar.Shape < Shapes.Names.Length || symbols != null ? bar.Shape : 0;
            var choices = Enumerable.Range(0, Shapes.Names.Length).Select(i => (i, Shapes.NameOf(i))).ToList();
            if (symbols != null) choices.Add((symbols[0][0], "Symboles : un dessin par case"));
            if (Ui.ShapeChoice(ref shape, choices)) { bar.Shape = shape; touched = true; }
            Ui.EndRow();
            Num("Taille", bar.ShapeSize, 8, 100, v => bar.ShapeSize = v);
            var single = bar.Source == BarSource.Gauge && Gauges.Find(bar.GaugeId)?.Unit == GaugeUnit.Count;
            if (!single && !(bar.DrkSegments && DarkMana(bar)))
                Num("Nombre de formes", bar.ShapeCount, 1, 30, v => bar.ShapeCount = v, "La jauge est partagée entre elles : chacune se remplit de bas en haut.");
            if (BarsOverlay.CountOf(bar) > 1) Num("Écart", bar.ShapeGap, 0, 60, v => bar.ShapeGap = v);
        }
        else
        {
            Num("Largeur", (int)bar.Width, 60, 600, v => bar.Width = v);
            Num("Hauteur", (int)bar.Height, 2, 80, v => bar.Height = v);
            Num("Échelle", bar.Scale, 50, 300, v => bar.Scale = v, "Agrandit la barre, l'icône, le contour et les séparations. Le texte garde sa taille.", "%d %%");
        }

        AlphaRow(bar.Alpha, v => bar.Alpha = v);
        var blend = bar.Source == BarSource.Gauge && Gauges.Find(bar.GaugeId)?.Gradient != null;
        if (blend) Seg("Style de couleur", new[] { "Unie", "Dégradé" }, bar.Gradient ? 1 : 0, v => bar.Gradient = v == 1, "Dégradé : du rouge au violet, dans l'ordre de l'arc-en-ciel.");
        if (named != null) DrawNamedCells(bar, named);
        else if (!blend || !bar.Gradient) One("Couleur", bar.Color, v => bar.Color = v);
        if (bar.Source == BarSource.Gauge && Gauges.Find(bar.GaugeId) is { Alt: not null } two)
            One($"Couleur {two.AltLabel}", bar.AltColor, v => bar.AltColor = v);
        One("Fond", bar.BackColor, v => bar.BackColor = v);
        Texture(bar.Texture, v => bar.Texture = v);
        Edge("Contour", bar.Outline, v => bar.Outline = v, bar.OutlineWidth, 10, v => bar.OutlineWidth = v, bar.OutlineColor, v => bar.OutlineColor = v);
        if (bar.Outline) Tog("Contour si plein", bar.OutlineFull, v => bar.OutlineFull = v, "Seulement autour de ce qui est plein : chaque forme ou case séparée, sinon toute la barre.");
        Seg("Remplissage", new[] { "Se remplit", "Se vide" }, bar.Reverse ? 0 : 1, v => bar.Reverse = v == 0);
        Tog(bar.AsShapes ? "Remplissage fluide" : "Barre fluide", bar.Smooth, v => bar.Smooth = v);
        Tog("Icône", bar.ShowIcon, v => bar.ShowIcon = v);
        Ui.EndCard();
        DrawBarAnchor(bar);

        Ui.SecondColumn();
        Ui.Card("Quand l'afficher");
        VisibleRow(bar.CombatOnly, bar.CalmOnly, (a, b) => (bar.CombatOnly, bar.CalmOnly) = (a, b));
        if (bar.Source is BarSource.Action or BarSource.Gauge)
            Tog("Masquer si vide", bar.HideWhenIdle, v => bar.HideWhenIdle = v, "Quand il n'y a rien à suivre : effet absent, action prête, jauge vide.");
        Ui.EndCard();
        DrawBarTexts(bar);
        Ui.Card("Suivi");
        var name = bar.Name;
        if (Ui.Input("Nom", ref name, "Automatique", 40)) { bar.Name = name; touched = true; }
        Ui.Row("Suivre");
        // Les anciennes barres (action, effet, points de vie) gardent ce qu'elles suivent.
        Ui.List(bar.Source switch
        {
            BarSource.Mana => "Mana",
            BarSource.Gauge => Gauges.Find(bar.GaugeId)?.Label ?? "Choisir",
            BarSource.Health => "Points de vie",
            _ => bar.Id != 0 ? "Action ou effet" : "Choisir",
        }, () => BarChoices(bar, bar.JobId, def => { Gauges.Choose(bar, def); touched = true; }));
        Ui.EndRow();
        if (bar.Source == BarSource.Action && bar.Id != 0)
        {
            var kind = bar.Kind switch { Kind.Cooldown => "Recharge", Kind.Buff => "Buff sur moi", _ => "Débuff sur la cible" };
            Ui.Row(bar.Id != 0 ? kind : "Action ou effet");
            if (Ui.PlaceButton((bar.Id != 0 ? plugin.Data.EntryName(new Entry { Kind = bar.Kind, Id = bar.Id }) : "Choisir") + "##quoi")) OpenBarPicker(bar);
            Ui.EndRow();
            if (bar.Kind != Kind.Cooldown) Num("Durée maximale", bar.MaxDuration, 0, 120, v => bar.MaxDuration = v, "De l'effet, pour savoir quand la barre est pleine. 0 : automatique.", "%d s");
        }

        if (plugin.Bars.Any(b => b.JobId == bar.JobId && b != bar))
        {
            Ui.Row("Copier le style", "Taille, forme, contour, fond, texture et texte. Jamais la couleur, ni ce que la jauge suit.");
            if (Ui.PlaceButton("Vers les autres jauges")) CopyBarStyle(bar);
            Ui.EndRow();
        }

        Ui.EndCard();
        if (bar.AsShapes) DrawShapeParts(bar);
        else DrawBarSegments(bar);
        Ui.Join();
    }

    // Ce qu'une barre peut suivre : la mana, puis les jauges du job (pour « tous les jobs », celles de ton job actuel).
    private void BarChoices(TrackerBar? bar, uint barJob, Action<GaugeDef?> choose)
    {
        if (ImGui.Selectable("Mana", bar?.Source == BarSource.Mana)) choose(null);
        foreach (var def in Gauges.For(barJob != 0 ? barJob : Plugin.Objects.LocalPlayer?.ClassJob.RowId ?? 0))
            if (ImGui.Selectable($"{def.Label}###{def.Id}", bar?.Source == BarSource.Gauge && bar.GaugeId == def.Id)) choose(def);
    }

    // Place de la jauge : libre, collée à un groupe d'icônes ou à une autre jauge, ou attachée à n'importe quel autre élément.
    private void DrawBarAnchor(TrackerBar bar)
    {
        var id = Overlay.IdOf(bar);
        var group = plugin.Groups.FirstOrDefault(g => g.Key == bar.FollowGroup);
        var parent = bar.FollowGroup == null ? plugin.Bars.FirstOrDefault(b => b.Key == bar.FollowBar) : null;
        var link = Config.Links?.GetValueOrDefault(id);
        var stuck = group != null || parent != null;
        Ui.Card("Position", "Déverrouille pour déplacer à la souris.\nX et Y : distance entre le point de fixation et le milieu de l'élément. Y monte quand le nombre grandit.");
        PlaceRows(id);
        var pieces = plugin.Display.Pieces().Where(p => !p.Id.StartsWith("g:") && !p.Id.StartsWith("b:")).ToList();
        var name = group?.Name ?? (parent != null ? BarName(parent) : link == null ? "Rien" : pieces.FirstOrDefault(p => p.Id == link.To).Name ?? "Élément absent");
        Ui.Row("Attacher à", "Suit cet élément quand il bouge, avec un écart constant.\nPlusieurs jauges attachées l'une à l'autre forment un bloc.");
        Ui.List(name, () =>
        {
            if (ImGui.Selectable("Rien", !stuck && link == null)) { plugin.Display.Loosen(bar); plugin.Display.Attach(id, null); touched = true; }
            foreach (var g in plugin.Groups.Where(g => g.JobId == bar.JobId || g.JobId == 0 || bar.JobId == 0))
                if (ImGui.Selectable($"Icônes : {g.Name}###{g.Key}", g == group)) { plugin.Display.Attach(id, null); (bar.FollowGroup, bar.FollowBar) = (g.Key, null); touched = true; }
            foreach (var other in plugin.Bars.Where(b => b.Key != bar.Key && !Holds(b)))
                if (ImGui.Selectable($"Jauge : {BarName(other)}###{other.Key}", other == parent)) { plugin.Display.Attach(id, null); (bar.FollowGroup, bar.FollowBar) = (null, other.Key); touched = true; }
            foreach (var (to, label) in pieces.Where(p => !plugin.Display.Follows(p.Id, id)))
                if (ImGui.Selectable($"{label}###{to}", !stuck && to == link?.To)) { plugin.Display.Loosen(bar); plugin.Display.Attach(id, to); touched = true; }
        });
        Ui.EndRow();
        if (stuck)
        {
            if (group != null) Pick("Côté", LinkSides[..2], bar.FollowAbove ? 0 : 1, v => bar.FollowAbove = v == 0);
            else Pick("Côté", LinkSides, bar.BarSide, v => bar.BarSide = v);
            Num("Écart", bar.FollowGap, 0, 100, v => bar.FollowGap = v);
            Num("Décalage X", (int)MathF.Round(bar.FollowOffset.X), -1000, 1000, v => bar.FollowOffset = bar.FollowOffset with { X = v });
            Num("Décalage Y", -(int)MathF.Round(bar.FollowOffset.Y), -1000, 1000, v => bar.FollowOffset = bar.FollowOffset with { Y = -v });
        }
        else LinkRows(id, link);

        Ui.EndCard();

        // Vrai si cette autre jauge suit déjà la nôtre.
        bool Holds(TrackerBar other)
        {
            for (var turns = 0; turns < 50 && other is { FollowGroup: null, FollowBar: { } next }; turns++)
            {
                if (next == bar.Key) return true;
                if (plugin.Bars.FirstOrDefault(b => b.Key == next) is not { } up) return false;
                other = up;
            }

            return false;
        }
    }

    private static bool DarkMana(TrackerBar bar) => bar.Source == BarSource.Mana && (bar.JobId == 32 || bar.JobId == 0 && Plugin.Objects.LocalPlayer?.ClassJob.RowId == 32);

    // Couleurs des formes, une à une.
    private void DrawShapeParts(TrackerBar bar)
    {
        if (NamedCells(bar) != null) return;
        var dark = DarkMana(bar);
        var several = BarsOverlay.CountOf(bar) > 1;
        Ui.Card("Formes");
        if (dark) Tog("Une forme pour 3000 PM", bar.DrkSegments, v => { bar.DrkSegments = v; if (v) bar.PartialDim = true; }, "Chevalier noir.");
        if (several)
        {
            Tog("Une couleur par forme", bar.SegmentColorsOn, v => bar.SegmentColorsOn = v);
            if (bar.SegmentColorsOn) DrawCellColors(bar, dark);
        }

        TogTint("Part en cours", bar.PartialDim, v => bar.PartialDim = v, bar.PartialColor, v => bar.PartialColor = v, "Couleur, souvent plus transparente, de la forme qui se remplit.");
        Ui.EndCard();
    }

    // Segments : barre continue avec traits, ou une case par part.
    private void DrawBarSegments(TrackerBar bar)
    {
        var dark = DarkMana(bar);
        Ui.Card("Segments");
        // Cases qui ont un nom : leur nombre et leurs couleurs ne dépendent pas des segments.
        if (NamedCells(bar) != null)
        {
            Seg("Cases", new[] { "Séparées", "Fusionnées" }, bar.SegmentMerged ? 1 : 0, v => bar.SegmentMerged = v == 1, "Fusionnées : un trait noir entre les cases.");
            var space = bar.SegmentGap;
            if (!bar.SegmentMerged && Ui.Number("Écart", ref space, 0, 10)) { bar.SegmentGap = space; touched = true; }
            Ui.EndCard();
            return;
        }

        if (dark) Tog("Segments de 3000 PM", bar.DrkSegments, v => { bar.DrkSegments = v; if (v) bar.PartialDim = true; }, "Chevalier noir.");
        Tog("Une case par part", bar.Segmented, v => bar.Segmented = v);
        var cells = bar.Segmented || dark && bar.DrkSegments;
        if (cells)
        {
            Seg("Cases", new[] { "Séparées", "Fusionnées" }, bar.SegmentMerged ? 1 : 0, v => bar.SegmentMerged = v == 1, "Fusionnées : un trait noir entre les cases.");
            if (!(dark && bar.DrkSegments)) Num("Nombre de cases", bar.SegmentCount, 1, 30, v => bar.SegmentCount = v);
            var gap = bar.SegmentGap;
            if (!bar.SegmentMerged && Ui.Number("Écart", ref gap, 0, 10)) { bar.SegmentGap = gap; touched = true; }
            Tog("Une couleur par case", bar.SegmentColorsOn, v => bar.SegmentColorsOn = v);
            if (bar.SegmentColorsOn) DrawCellColors(bar, dark);
        }
        else
        {
            Edge("Traits de séparation", bar.Split, v => bar.Split = v, bar.SplitWidth, 6, v => bar.SplitWidth = v, bar.SplitColor, v => bar.SplitColor = v);
            if (bar.Split) Num("Nombre de parts", bar.SplitCount, 2, 30, v => bar.SplitCount = v);
        }

        if (cells || bar.Split && bar.SplitCount > 1)
            TogTint("Part en cours", bar.PartialDim, v => bar.PartialDim = v, bar.PartialColor, v => bar.PartialColor = v, "Couleur, souvent plus transparente, de la part qui se remplit.");
        Ui.EndCard();
    }

    private static GaugeDef? NamedCells(TrackerBar bar) => bar.Source == BarSource.Gauge && Gauges.Find(bar.GaugeId) is { CellNames: not null } def ? def : null;

    // Une ligne par case : son nom, sa couleur, et les flèches pour changer sa place (la première est à gauche).
    private void DrawNamedCells(TrackerBar bar, GaugeDef def)
    {
        while (bar.SegmentColors.Count < def.CellNames!.Length) bar.SegmentColors.Add(Gauges.CellColor(bar, def, bar.SegmentColors.Count));
        var order = Gauges.CellOrder(bar, def);
        (int, int)? edit = null;
        for (var i = 0; i < order.Count; i++)
        {
            var cell = order[i];
            ImGui.PushID("case" + cell);
            Ui.Row(def.CellNames[cell], i == 0 ? "Les flèches changent l'ordre : la première ligne est la case de gauche." : string.Empty);
            if (Ui.Order(false) is { } move) edit = (i, move);
            Tint(bar.SegmentColors[cell], v => bar.SegmentColors[cell] = v);
            if (bar.AsShapes && bar.Shape == Shapes.Symbols && def.Symbols is { } symbols)
            {
                var pick = Shapes.Pick(bar, cell, symbols[cell].Length);
                if (Ui.ShapeChoice(ref pick, symbols[cell].Select(f => (f, Shapes.NameOf(f))).ToList()))
                {
                    bar.SymbolPicks = Enumerable.Range(0, symbols.Length).Select(c => c == cell ? pick : Shapes.Pick(bar, c, symbols[c].Length)).ToList();
                    touched = true;
                }
            }

            Ui.EndRow();
            ImGui.PopID();
        }

        if (edit == null) return;
        Reorder(order, edit);
        bar.CellOrder = order;
    }

    private void DrawCellColors(TrackerBar bar, bool dark)
    {
        var gauge = bar.Source == BarSource.Gauge ? Gauges.Find(bar.GaugeId) : null;
        var cells = dark && bar.DrkSegments ? 3
            : gauge?.Unit == GaugeUnit.Count ? (int)Gauges.MaxFor(gauge, Plugin.Objects.LocalPlayer?.Level ?? 100)
            : bar.AsShapes ? bar.ShapeCount : bar.SegmentCount;
        cells = Math.Clamp(cells, 1, 30);
        while (bar.SegmentColors.Count < cells) bar.SegmentColors.Add(bar.Color);
        while (bar.SegmentAltColors.Count < cells) bar.SegmentAltColors.Add(bar.AltColor);
        for (var from = 0; from < cells; from += 5)
        {
            var to = Math.Min(from + 5, cells);
            var word = bar.AsShapes ? "Forme" : "Case";
            Tints(to - from > 1 ? $"{word}s {from + 1} à {to}" : $"{word} {to}", string.Empty,
                Enumerable.Range(from, to - from).Select(i => (string.Empty, bar.SegmentColors[i], (Action<Vector4>)(v => bar.SegmentColors[i] = v))).ToArray());
        }
    }

    private void DrawBarColors(TrackerBar bar)
    {
        var job = bar.JobId != 0 ? bar.JobId : Plugin.Objects.LocalPlayer?.ClassJob.RowId ?? 0;
        Ui.Split();
        if (bar.Source == BarSource.Mana)
        {
            Ui.Card("Mana");
            Ui.Row("Coût du sort", "Pendant une incantation : la mana dépensée et gagnée, en transparence. Pour le Mage noir, le gain des sorts de Glace est une estimation.");
            var preview = bar.CostPreview;
            if (Ui.Switch(ref preview)) { bar.CostPreview = preview; touched = true; }
            var opacity = bar.PreviewOpacity;
            if (Ui.Box(ref opacity, 5, 90, "%d %%")) { bar.PreviewOpacity = opacity; touched = true; }
            Ui.EndRow();
            Tog("Rêve lucide", bar.LucidPreview, v => bar.LucidPreview = v, "La mana qu'il va encore rendre, en transparence.");
            if (job == 32)
            {
                // Le fond garde ce qu'il montre quand on ne touche qu'à la barre.
                void Part() => (bar.DarkArtsBackOn, bar.DarkArtsBackColor) = (bar.DarkArtsBack(), bar.DarkArtsBackTint());
                TogTint("Art ténébreux : barre", bar.DarkArtsColorOn, v => { Part(); bar.DarkArtsColorOn = v; }, bar.DarkArtsColor, v => { Part(); bar.DarkArtsColor = v; }, "Autre couleur de la partie remplie tant qu'il est actif.");
                TogTint("Art ténébreux : fond", bar.DarkArtsBack(), v => bar.DarkArtsBackOn = v, bar.DarkArtsBackTint(), v => bar.DarkArtsBackColor = v, "Autre couleur du fond tant qu'il est actif : visible même sans mana.");
            }

            if (job == 25)
                TogTint("Cœurs ombraux", bar.HeartsColorOn, v => bar.HeartsColorOn = v, bar.HeartsColor, v => bar.HeartsColor = v, "Autre couleur quand j'en ai.");
            // Un repère n'a de sens que sur une barre.
            if (job == 25 && !bar.AsShapes)
            {
                TogTint("Repère de mana", bar.ManaMark, v => bar.ManaMark = v, bar.ManaMarkColor, v => bar.ManaMarkColor = v);
                if (bar.ManaMark)
                {
                    var mark = bar.ManaMarkValue;
                    if (Ui.Amount("Valeur du repère", ref mark, 100, "En PM.")) { bar.ManaMarkValue = Math.Clamp(mark, 0, 10000); touched = true; }
                    Num("Largeur du repère", bar.ManaMarkWidth, 1, 10, v => bar.ManaMarkWidth = v);
                    Num("Hauteur du repère", bar.ManaMarkHeight, 10, 100, v => bar.ManaMarkHeight = v, "En pourcentage de la barre.", "%d %%");
                }
            }

            Ui.EndCard();
        }

        if (bar.Source == BarSource.Gauge)
        {
            Ui.Card("Jauge");
            // Mage noir, Sage, Mage blanc : la prochaine charge se remplit petit à petit.
            if (bar.GaugeId is "blm.polyglot" or "sge.addersgall" or "whm.lily")
            {
                Ui.Row("Prochaine charge", "Montre sa progression, en transparence.");
                var progress = bar.PolyProgress;
                if (Ui.Switch(ref progress)) { bar.PolyProgress = progress; touched = true; }
                var opacity = bar.PolyProgressOpacity;
                if (Ui.Box(ref opacity, 5, 90, "%d %%")) { bar.PolyProgressOpacity = opacity; touched = true; }
                Ui.EndRow();
            }

            TogTint("Excédent", bar.Overflow, v => bar.Overflow = v, bar.OverflowColor, v => bar.OverflowColor = v, "Au-delà du maximum de base, la jauge se repeint de cette couleur depuis le début, par-dessus les conditions.");
            Ui.EndCard();
        }

        if (bar.Source == BarSource.Action && bar.Kind == Kind.Cooldown)
        {
            Ui.Card("Action disponible");
            TogTint("Barre pleine", bar.ShowReady, v => bar.ShowReady = v, bar.ReadyColor, v => bar.ReadyColor = v);
            Tog("Écrire « Prêt »", bar.ReadyText, v => bar.ReadyText = v, "Demande « Barre pleine ».");
            Ui.EndCard();
        }

        Ui.Join();
        DrawBarRules(bar);
    }

    // Règles de couleur : sous un seuil, au-dessus, ou quand un effet est présent. La première vraie s'applique.
    private void DrawBarRules(TrackerBar bar)
    {
        if (Ui.CardButton("Conditions", "+ Condition", "La première condition vraie change la couleur de la jauge.")) { bar.Rules.Add(new ColorRule()); touched = true; }
        (int, int)? edit = null;
        var em = ImGui.GetFontSize();
        for (var i = 0; i < bar.Rules.Count; i++)
        {
            var rule = bar.Rules[i];
            Ui.Row("##regle" + i);
            if (Ui.Order() is { } move) edit = (i, move);
            Ui.FromLeft = true;
            Tint(rule.Color, v => rule.Color = v);
            Choice(BarRuleTypes, rule.Type, v => rule.Type = v, em * 11, "type");
            if (rule.Type == 1)
            {
                if (Ui.PlaceButton((rule.BuffId != 0 ? plugin.Data.EntryName(new Entry { Kind = Kind.Buff, Id = rule.BuffId }) : "Choisir un effet") + "##effet")) { OpenBarPicker(bar); pickerRule = rule.Key; }
            }
            else
            {
                // Seuil en % de la barre ou en valeur réelle (secondes, jauge, mana, points de vie).
                if (rule.UseValue)
                {
                    var value = rule.Value;
                    if (Ui.Typed(ref value, em * 5)) { rule.Value = Math.Max(0, value); touched = true; }
                }
                else
                {
                    var percent = (float)rule.Percent;
                    if (Ui.Typed(ref percent, em * 5, "%.0f")) { rule.Percent = Math.Clamp((int)percent, 0, 100); touched = true; }
                }

                Choice(new[] { "%", "valeur" }, rule.UseValue ? 1 : 0, v => rule.UseValue = v == 1, em * 5, "unite");
            }

            Ui.EndRow();
        }

        Reorder(bar.Rules, edit);
        Ui.EndCard();
    }

    private void DrawBarTexts(TrackerBar bar)
    {
        Ui.Card("Textes");
        static TextLook Name(TrackerBar b) => new() { Font = b.TextFont, Size = b.TextSize, Color = b.TextColor, Outline = b.TextOutline, OutlineColor = b.TextOutlineColor, OutlineWidth = b.TextOutlineWidth, X = b.NameX, Y = b.NameY, ReachX = 300, ReachY = 300 };
        static TextLook Time(TrackerBar b) => new()
        {
            Font = b.TimeFont ?? b.TextFont, Size = b.TimeSize ?? b.TextSize, Color = b.TimeColor, Outline = b.TimeOutline ?? b.TextOutline, OutlineColor = b.TimeOutlineColor ?? b.TextOutlineColor,
            OutlineWidth = b.TimeOutlineWidth ?? b.TextOutlineWidth, X = b.TimeX, Y = b.TimeY, ReachX = 300, ReachY = 300,
        };

        // Style de départ : celui d'une jauge créée depuis l'aperçu.
        static TrackerBar Fresh() => new() { TextFont = Fonts.Expressway, TextSize = 20 };
        var name = Name(bar);
        name.Normal = () => { var look = Name(Fresh()); look.Align = BarAlign(Fresh().NameAlign); return look; };
        if (TextRow("Nom", bar.ShowName, v => bar.ShowName = v, name, string.Empty, BarAlign(bar.NameAlign), v => bar.NameAlign = (int)v))
        {
            (bar.TextFont, bar.TextSize, bar.TextColor, bar.NameX, bar.NameY) = (name.Font, name.Size, name.Color, name.X, name.Y);
            (bar.TextOutline, bar.TextOutlineColor, bar.TextOutlineWidth) = (name.Outline, name.OutlineColor, name.OutlineWidth);
        }

        var (was, time) = (Time(bar), Time(bar));
        time.Normal = () => { var look = Time(bar); (look.Color, look.X, look.Y, look.Align) = (Fresh().TimeColor, 0, 0, Align.Center); (look.Font, look.Size, look.Outline, look.OutlineColor, look.OutlineWidth) = (bar.TextFont, bar.TextSize, bar.TextOutline, bar.TextOutlineColor, bar.TextOutlineWidth); return look; };
        if (TextRow("Temps ou charges", bar.ShowTime, v => bar.ShowTime = v, time, "Tant que tu n'y touches pas : même police, taille et contour que le nom.", BarAlign(bar.TimeAlign), v => bar.TimeAlign = (int)v))
        {
            (bar.TimeColor, bar.TimeX, bar.TimeY) = (time.Color, time.X, time.Y);
            if (time.Reset) (bar.TimeFont, bar.TimeSize, bar.TimeOutline, bar.TimeOutlineColor, bar.TimeOutlineWidth) = (null, null, null, null, null);
            else
            {
                // Seulement ce qui a changé : le reste continue de suivre le nom.
                if (time.Font != was.Font) bar.TimeFont = time.Font;
                if (time.Size != was.Size) bar.TimeSize = time.Size;
                if (time.Outline != was.Outline) bar.TimeOutline = time.Outline;
                if (time.OutlineColor != was.OutlineColor) bar.TimeOutlineColor = time.OutlineColor;
                if (time.OutlineWidth != was.OutlineWidth) bar.TimeOutlineWidth = time.OutlineWidth;
            }
        }

        var format = bar.TextFormat;
        if (Ui.Input("Texte libre", ref format, "[nom] [temps] [valeur] [max]", 80, "Vide : le texte habituel. Balises : [nom] [temps] [pourcent] [valeur] [max] [manque]. Ajoute :court pour 8.4k, par exemple [valeur:court].")) { bar.TextFormat = format; touched = true; }
        Ui.EndCard();
    }

    // Enregistré comme Align : 0 centré, 1 à gauche, 2 à droite.
    private static Align BarAlign(int align) => (Align)Math.Clamp(align, 0, 2);
}
