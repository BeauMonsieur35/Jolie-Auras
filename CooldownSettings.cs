using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Textures;

namespace JolieAuras;

// Onglet « Cooldown tracker » (expérimental).
public sealed partial class SettingsWindow
{
    public uint CooldownJob { get; private set; } = 19;
    private bool cooldownJobChosen;
    private string cooldownSearch = "";

    private static readonly string[] CdSides = { "En dessous", "Au-dessus", "À gauche", "À droite" };
    private static readonly Side[] CdSideValues = { Side.Below, Side.Above, Side.Left, Side.Right };
    private static readonly string[] CdAligns = { "À gauche", "Au centre", "À droite" };
    private static readonly Align[] CdAlignValues = { Align.Start, Align.Center, Align.End };
    private static readonly string[] CdVisibility = { "Toujours", "Seulement si prêt", "Masquer les sorts disponibles non lancés", "Seulement pendant l'effet" };

    private void DrawCooldownTracker()
    {
        var c = Config.Cooldowns;
        var changed = false;

        bool Check(string label, bool value, Action<bool> set)
        {
            if (!ImGui.Checkbox(label + "##cdt", ref value)) return false;
            set(value);
            return changed = true;
        }

        void Number(string label, int value, int min, int max, Action<int> set)
        {
            if (!Slim(label + "##cdt", ref value, min, max)) return;
            set(Math.Clamp(value, min, max));
            changed = true;
        }

        void Pick(string label, string[] names, int value, Action<int> set)
        {
            ImGui.SetNextItemWidth(260);
            if (!ImGui.Combo(label + "##cdt", ref value, names, names.Length)) return;
            set(value);
            changed = true;
        }

        void Tint(string label, Vector4 value, Action<Vector4> set)
        {
            ImGui.SameLine();
            if (!ImGui.ColorEdit4(label + "##cdtglow", ref value, ImGuiColorEditFlags.NoInputs | ImGuiColorEditFlags.AlphaBar)) return;
            set(value);
            changed = true;
        }

        Check("Activer le Cooldown tracker (expérimental)", c.Enabled, v => c.Enabled = v);
        if (!c.Enabled) { if (changed) plugin.Save(); return; }
        Check("Aperçu", c.Preview, v => c.Preview = v);
        if (c.Preview)
        {
            ImGui.SameLine();
            Check("À 8 joueurs", c.PreviewFull, v => c.PreviewFull = v);
        }

        Ui.Section("Emplacement");
        Check("Ancrer aux cadres de groupe de DelvUI", c.Anchored, v => c.Anchored = v);
        var found = c.Anchored && DelvAnchors.PartyFrames(4, ImGui.GetMainViewport().Size) != null;
        if (c.Anchored && !found) ImGui.TextColored(new Vector4(1f, 0.6f, 0.3f, 1), "Cadres de groupe de DelvUI introuvables ou désactivés : le bloc libre est utilisé.");
        if (found)
        {
            Pick("Côté", CdSides, Math.Max(0, Array.IndexOf(CdSideValues, c.Side)), v => c.Side = CdSideValues[v]);
            Number("Décalage horizontal", c.OffsetX, -300, 300, v => c.OffsetX = v);
            Number("Décalage vertical", c.OffsetY, -300, 300, v => c.OffsetY = v);
        }
        else
        {
            ImGui.TextDisabled("Déverrouille pour le déplacer à la souris.");
            Check("Nom des joueurs", c.ShowNames, v => c.ShowNames = v);
            if (c.ShowNames) Number("Taille du nom", c.NameSize, 10, 40, v => c.NameSize = v);
            Number("Espace entre les joueurs", c.RowGap, 0, 60, v => c.RowGap = v);
        }

        Number("Taille des icônes", c.IconSize, 14, 80, v => c.IconSize = v);
        Number("Espacement", c.Spacing, 0, 20, v => c.Spacing = v);
        Number("Icônes par ligne", c.PerLine, 1, 20, v => c.PerLine = v);
        // Sur les côtés d'un cadre, les icônes se rangent toujours contre lui.
        if (!found || c.Side is Side.Below or Side.Above) Pick("Défilement", CdAligns, Math.Max(0, Array.IndexOf(CdAlignValues, c.Align)), v => c.Align = CdAlignValues[v]);
        Check("Resserrer quand une icône disparaît", c.Collapse, v => c.Collapse = v);

        Ui.Section("Sorts affichés");
        DrawCooldownJob(c, ref changed);

        Ui.Section("Affichage");
        Check("Sorts offensifs", c.Offense, v => c.Offense = v);
        ImGui.SameLine();
        Check("Sorts défensifs et soins", c.Defense, v => c.Defense = v);
        Check("Mes propres sorts", c.ShowSelf, v => c.ShowSelf = v);
        Check("Quand je suis hors groupe", c.ShowSolo, v => c.ShowSolo = v);
        Check("En instance seulement", c.DutyOnly, v => c.DutyOnly = v);
        Check("En combat seulement", c.CombatOnly, v => c.CombatOnly = v);
        Pick("Afficher l'icône", CdVisibility, Math.Clamp(c.Visibility, 0, 3), v => c.Visibility = v);

        Ui.Section("Pendant l'effet");
        if (found)
        {
            Check("Icône au milieu de la barre de vie", c.ActiveOnBar, v => c.ActiveOnBar = v);
            if (c.ActiveOnBar)
            {
                SubBegin();
                Number("Taille de l'icône active", c.ActiveSize, 14, 80, v => c.ActiveSize = v);
                Number("Décalage horizontal##act", c.ActiveX, -300, 300, v => c.ActiveX = v);
                Number("Décalage vertical##act", c.ActiveY, -100, 100, v => c.ActiveY = v);
                SubEnd();
            }
        }

        Check("Surbrillance", c.Glow, v => c.Glow = v);
        if (c.Glow)
        {
            Tint("Défensif", c.GlowDefense, v => c.GlowDefense = v);
            Tint("Offensif", c.GlowOffense, v => c.GlowOffense = v);
            Tint("Autres", c.GlowColor, v => c.GlowColor = v);
        }

        Check("Durée restante", c.ShowDuration, v => c.ShowDuration = v);
        if (c.ShowDuration) changed |= CooldownText("dur", c.Effect(Config));

        // Sans recharges affichées, leurs réglages ne servent à rien.
        if (c.Visibility != 3)
        {
            Ui.Section("Pendant la recharge");
            Check("Balayage de recharge", c.Sweep, v => c.Sweep = v);
            Check("Icône en gris", c.GrayCooling, v => c.GrayCooling = v);
            Number("Opacité (%)", c.CoolingAlpha, 10, 100, v => c.CoolingAlpha = v);
            Check("Temps de recharge", c.ShowTime, v => c.ShowTime = v);
            if (c.ShowTime)
            {
                // Police, couleurs et contour : ceux du « Texte de recharge » des icônes.
                var time = c.Time(Config);
                SubBegin();
                Number("Taille du texte##time", time.Size, 8, 80, v => c.TimeSize = v);
                Number("Décalage horizontal##time", time.X, -40, 40, v => c.TimeX = v);
                Number("Décalage vertical##time", time.Y, -40, 40, v => c.TimeY = v);
                SubEnd();
            }

            Ui.Section("Charges");
            changed |= CooldownText("ch", c.ChargeText());
        }

        if (c.Charges.Font == Fonts.Expressway || c.EffectText?.Font == Fonts.Expressway) ExpresswayInfo();

        if (changed) plugin.Save();
    }

    // Mêmes réglages de texte que pour les icônes.
    private bool CooldownText(string id, CdText text)
    {
        ImGui.PushID("cdtext" + id);
        SubBegin();
        var changed = false;
        var color = text.Color;
        if (ImGui.ColorEdit4("Couleur", ref color, ImGuiColorEditFlags.NoInputs | ImGuiColorEditFlags.AlphaBar)) { text.Color = color; changed = true; }
        var font = text.Font;
        ImGui.SetNextItemWidth(260);
        if (FontCombo(id, ref font)) { text.Font = font; changed = true; }
        var size = text.Points;
        if (Slim("Taille du texte", ref size, 8, 80)) { text.Points = Math.Clamp(size, 8, 80); changed = true; }
        var x = text.X;
        if (Slim("Décalage horizontal", ref x, -40, 40)) { text.X = x; changed = true; }
        var y = text.Y;
        if (Slim("Décalage vertical", ref y, -40, 40)) { text.Y = y; changed = true; }
        var outline = text.Outline;
        var outlineColor = text.OutlineColor;
        var width = text.OutlineWidth;
        ImGui.PushItemWidth(260);
        if (OutlineEdit(id, "Contour", ref outline, "Couleur du contour", ref outlineColor, ref width))
        { text.Outline = outline; text.OutlineColor = outlineColor; text.OutlineWidth = width; changed = true; }
        ImGui.PopItemWidth();
        SubEnd();
        ImGui.PopID();
        return changed;
    }

    // Liste d'un job : cocher, décocher, ranger, ajouter.
    private void DrawCooldownJob(CdConfig config, ref bool changed)
    {
        if (!cooldownJobChosen && Plugin.Objects.LocalPlayer is { } player)
        {
            cooldownJobChosen = true;
            if (CooldownList.Of(player.ClassJob.RowId).Count > 0) CooldownJob = CooldownList.Job(player.ClassJob.RowId);
        }

        ImGui.SetNextItemWidth(260);
        if (ImGui.BeginCombo("Job##cdt", plugin.Data.JobName(CooldownJob)))
        {
            foreach (var (id, name, _) in plugin.Data.Jobs())
                if (CooldownList.Job(id) == id && CooldownList.Of(id).Count > 0 && ImGui.Selectable($"{name}##cdtj{id}", id == CooldownJob)) CooldownJob = id;
            ImGui.EndCombo();
        }

        var list = plugin.Cooldowns.AllOf(CooldownJob);
        var sheet = Plugin.DataManager.GetExcelSheet<Lumina.Excel.Sheets.Action>();
        var edited = false;
        (int From, int To)? move = null;
        var remove = -1;
        var side = ImGui.GetFrameHeight();
        for (var i = 0; i < list.Count; i++)
        {
            var (info, on) = list[i];
            var id = info.At(100);
            if (!sheet.TryGetRow(id, out var row)) continue;
            ImGui.PushID($"cdt{info.Id}");
            if (ImGui.Checkbox("##on", ref on)) { list[i] = (info, on); edited = true; }
            ImGui.SameLine();
            if (ImGui.ArrowButton("##up", ImGuiDir.Up) && i > 0) move = (i, i - 1);
            ImGui.SameLine(0, 2);
            if (ImGui.ArrowButton("##down", ImGuiDir.Down) && i < list.Count - 1) move = (i, i + 1);
            ImGui.SameLine();
            ImGui.Image(Plugin.Textures.GetFromGameIcon(new GameIconLookup(row.Icon)).GetWrapOrEmpty().Handle, new Vector2(side));
            ImGui.SameLine();
            ImGui.AlignTextToFramePadding();
            if (on) ImGui.TextUnformatted(row.Name.ExtractText()); else ImGui.TextDisabled(row.Name.ExtractText());
            ImGui.SameLine();
            var kind = info.Kind switch { CdKind.Offense => "offensif", CdKind.Defense => "défensif", CdKind.Utility => "utilitaire", _ => "ajouté" };
            ImGui.TextColored(Ui.Muted, $"{CooldownBook.RecastOf(id, 100):0.#} s, {kind}");
            if (info.Kind == CdKind.Custom)
            {
                ImGui.SameLine();
                if (ImGui.SmallButton("Retirer")) remove = i;
            }

            ImGui.PopID();
        }

        if (move is { } m) { (list[m.From], list[m.To]) = (list[m.To], list[m.From]); edited = true; }
        if (remove >= 0) { list.RemoveAt(remove); edited = true; }

        ImGui.SetNextItemWidth(260);
        if (ImGui.BeginCombo("##cdtadd", "Ajouter un sort"))
        {
            ImGui.SetNextItemWidth(-1);
            ImGui.InputTextWithHint("##cdtsearch", "Rechercher", ref cooldownSearch, 40);
            foreach (var action in plugin.Data.JobActions(CooldownJob))
            {
                // Seulement les sorts qui ont leur propre recharge.
                if (CooldownBook.RecastOf(action.Id, 100) < 10 || list.Any(l => l.Info.Matches(action.Id))) continue;
                if (cooldownSearch.Length > 0 && !action.Name.Contains(cooldownSearch, StringComparison.CurrentCultureIgnoreCase)) continue;
                if (!ImGui.Selectable($"{action.Name}##cdta{action.Id}")) continue;
                list.Add((new CdInfo(action.Id, CdKind.Custom, 0), true));
                edited = true;
            }

            ImGui.EndCombo();
        }

        if (config.Jobs.ContainsKey(CooldownJob))
        {
            ImGui.SameLine();
            if (ImGui.Button("Remettre la liste de départ##cdt")) { config.Jobs.Remove(CooldownJob); changed = true; return; }
        }

        if (!edited) return;
        config.Jobs[CooldownJob] = list.Select(l => new CdChoice { Id = l.Info.Id, On = l.On }).ToList();
        changed = true;
    }
}
