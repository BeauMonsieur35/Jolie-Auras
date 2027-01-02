using System.Numerics;
using Dalamud.Bindings.ImGui;

namespace JolieAuras;

// Page Général : une police, une couleur de texte, une texture ou un fond mis d'un coup dans les parties cochées des modules.
public sealed partial class SettingsWindow
{
    // Un réglage qu'on peut changer d'un coup. Off : décoché au départ.
    private sealed record Part(string Module, string Name, Func<string> Get, Action<string> Set, bool Off = false, string Id = "")
    {
        public string Key => $"{Module}/{(Id.Length > 0 ? Id : Name)}";
    }

    private string? wantedFont, wantedInk, wantedTexture, wantedBack;
    private readonly HashSet<string> openModules = new();
    // Ce qui a été remplacé la dernière fois, pour revenir en arrière tant que le jeu tourne.
    private readonly Dictionary<string, List<Action>> undo = new();

    // Un réglage commun : ses parties, celles qui sont cochées, et la valeur à leur mettre.
    private sealed record Wide(string Label, List<Part> Parts, Dictionary<string, bool> Picks, Func<Part, bool> Start, string Value, string What, string Warning);

    private void DrawGlobalText()
    {
        Ui.Card("Textes", "Met la même police et la même couleur à tous les textes cochés, module par module.");
        var parts = FontParts();
        // Au départ : les textes en Expressway, les autres ont une police choisie exprès.
        bool Start(Part part) => !part.Off && part.Get() == Fonts.Expressway;
        wantedFont ??= Common(parts, Config.FontPicks, Start, Fonts.Expressway);
        Ui.Row("Police");
        Ui.List(FontLabel(wantedFont), () =>
        {
            foreach (var (name, label) in Fonts.Choices)
                if (ImGui.Selectable(label, name == wantedFont)) wantedFont = name;
        });
        Ui.EndRow();

        // Au départ : seulement les textes blancs.
        var inks = TextParts(true);
        static bool Pale(Part part) => !part.Off && InkMove.White(Tone(part.Get()));
        // Textes encore tout blancs : le blanc cassé est proposé.
        if (wantedInk == null && (wantedInk = Common(inks, Config.InkPicks, Pale, Tone(Ui.Ink))) == Tone(Vector4.One)) wantedInk = Tone(Ui.Ink);
        // Un simple choix : rien n'est encore changé dans les réglages.
        var before = touched;
        One("Couleur", Tone(wantedInk), v => wantedInk = Tone(v));
        touched = before;
        Sample(new TextLook { Font = wantedFont, Size = 24, Color = Tone(wantedInk), Outline = true, OutlineColor = new Vector4(0, 0, 0, 1) }, ImGui.GetCursorScreenPos().X);
        if (wantedFont == Fonts.Expressway) ExpresswayFile();
        Global("textes",
            new Wide("Modules : police", parts, Config.FontPicks, Start, wantedFont, $"la police {FontLabel(wantedFont)}",
                "Police : chacune a sa largeur et sa hauteur. La taille et la place de certains textes ne correspondront peut-être plus, il faudra alors les reprendre dans leur module."),
            new Wide("Modules : couleur", inks, Config.InkPicks, Pale, wantedInk, "cette couleur",
                "Couleur : tous les textes cochés prennent exactement celle-ci. Un texte coloré exprès, coché à la main, perd la sienne."));
        Ui.EndCard();
    }

    private void DrawGlobalTexture()
    {
        Ui.Card("Texture des barres", "Met la même texture à toutes les barres cochées, module par module.");
        var parts = TextureParts();
        bool Start(Part part) => !part.Off;
        wantedTexture ??= Common(parts, Config.TexturePicks, Start, string.Empty);
        // Un simple choix : rien n'est encore changé dans les réglages.
        var before = touched;
        Texture(wantedTexture, v => wantedTexture = v);
        touched = before;
        TextureSample(wantedTexture);
        Global("texture", parts, Config.TexturePicks, Start, wantedTexture, wantedTexture.Length == 0 ? "la texture unie" : $"la texture {wantedTexture.Replace("perso:", string.Empty)}",
            "Attention : une texture éclaircit ou assombrit les couleurs. Certaines barres et leurs textes seront peut-être moins lisibles, il faudra alors les reprendre dans leur module.");
        Ui.EndCard();
    }

    private void DrawGlobalBack()
    {
        Ui.Card("Fond des barres", "Met le même fond, couleur et transparence, à toutes les barres cochées, module par module.");
        var parts = BackParts();
        bool Start(Part part) => !part.Off;
        wantedBack ??= Common(parts, Config.BackPicks, Start, string.Empty);
        // Un simple choix : rien n'est encore changé dans les réglages.
        var before = touched;
        One("Couleur", Tone(wantedBack), v => wantedBack = Tone(v));
        touched = before;
        var at = ImGui.GetCursorScreenPos();
        var size = new Vector2(Ui.Right - at.X, ImGui.GetFontSize() * 1.4f);
        ImGui.GetWindowDrawList().AddRectFilled(at, at + size, ImGui.GetColorU32(Tone(wantedBack)));
        ImGui.GetWindowDrawList().AddRectFilled(at, at + size with { X = size.X * 0.5f }, ImGui.GetColorU32(Config.StripColor));
        ImGui.Dummy(size);
        Global("fond", parts, Config.BackPicks, Start, wantedBack, "ce fond",
            "Attention : sur un fond trop clair ou trop transparent, certaines barres et leurs textes seront peut-être moins lisibles, il faudra alors les reprendre dans leur module.");
        Ui.EndCard();
    }

    // Une couleur, écrite telle quelle dans un texte et relue sans rien perdre.
    private static string Tone(Vector4 c) => string.Join(' ', new[] { c.X, c.Y, c.Z, c.W }.Select(v => v.ToString("R", System.Globalization.CultureInfo.InvariantCulture)));

    private static Vector4 Tone(string text)
    {
        var v = text.Split(' ').Select(t => float.TryParse(t, System.Globalization.CultureInfo.InvariantCulture, out var n) ? n : 0).ToArray();
        return v.Length == 4 ? new Vector4(v[0], v[1], v[2], v[3]) : new Vector4(0.184f, 0.18f, 0.18f, 0.9f);
    }

    private static bool Picked(Part part, Dictionary<string, bool> picks, Func<Part, bool> start) => picks.TryGetValue(part.Key, out var on) ? on : start(part);

    // La valeur la plus répandue parmi les parties cochées.
    private static string Common(List<Part> parts, Dictionary<string, bool> picks, Func<Part, bool> start, string none) =>
        parts.Where(p => Picked(p, picks, start)).GroupBy(p => p.Get()).Where(g => none.Length == 0 || g.Key.Length > 0).OrderByDescending(g => g.Count()).FirstOrDefault()?.Key ?? none;

    private void Global(string id, List<Part> parts, Dictionary<string, bool> picks, Func<Part, bool> start, string value, string what, string warning) =>
        Global(id, new Wide("Modules à changer", parts, picks, start, value, what, warning));

    // Listes à cocher, un seul bouton Appliquer, avertissement et retour en arrière.
    private void Global(string id, params Wide[] wides)
    {
        ImGui.PushID(id);
        var changes = new List<(Wide Wide, List<Part> Parts)>();
        foreach (var wide in wides)
        {
            ImGui.PushID(wide.Label);
            var chosen = wide.Parts.Where(p => Picked(p, wide.Picks, wide.Start)).ToList();
            Ui.Row(wide.Label, "Ouvre un module pour choisir chaque partie. Une partie décochée garde son réglage actuel.");
            if (Ui.PlaceButton($"{chosen.Count} sur {wide.Parts.Count}")) ImGui.OpenPopup("parties");
            ImGui.PushStyleColor(ImGuiCol.Border, Ui.Gold with { W = 0.7f });
            var list = ImGui.BeginPopup("parties");
            ImGui.PopStyleColor();
            if (list)
            {
                Ui.Torn();
                var kept = Ui.Keep();
                PartList(wide.Parts, wide.Picks, wide.Start);
                Ui.Return(kept);
                ImGui.EndPopup();
            }

            Ui.EndRow();
            ImGui.PopID();
            if (chosen.Where(p => p.Get() != wide.Value).ToList() is { Count: > 0 } some) changes.Add((wide, some));
        }

        var count = changes.Sum(c => c.Parts.Count);
        Ui.Row(count == 0 ? "Rien à changer##etat" : $"{count} à changer##etat");
        ImGui.BeginDisabled(count == 0);
        if (Ui.PlaceButton("Appliquer")) ImGui.OpenPopup("confirmer");
        ImGui.EndDisabled();
        if (undo.TryGetValue(id, out var steps) && Ui.PlaceButton("Revenir en arrière"))
        {
            plugin.Display.ForAllRoles(() => { foreach (var step in steps) step(); });
            undo.Remove(id);
            touched = true;
        }

        ImGui.PushStyleColor(ImGuiCol.Border, Ui.Gold with { W = 0.7f });
        var open = ImGui.BeginPopup("confirmer");
        ImGui.PopStyleColor();
        if (open)
        {
            Ui.Torn();
            ImGui.PushTextWrapPos(ImGui.GetFontSize() * 24);
            foreach (var (wide, some) in changes)
                ImGui.TextUnformatted($"Mettre {wide.What} dans {some.Count} partie{(some.Count > 1 ? "s" : string.Empty)} de {some.Select(p => p.Module).Distinct().Count()} module(s) ?");
            ImGui.PushStyleColor(ImGuiCol.Text, new Vector4(1f, 0.6f, 0.3f, 1));
            foreach (var (wide, _) in changes) ImGui.TextUnformatted(wide.Warning);
            ImGui.PopStyleColor();
            ImGui.PopTextWrapPos();
            if (Ui.GoldButton("Oui, appliquer"))
            {
                undo[id] = changes.SelectMany(c => c.Parts).Select(p => { var old = p.Get(); return (Action)(() => p.Set(old)); }).ToList();
                foreach (var (wide, some) in changes)
                {
                    // Le choix est retenu tel quel pour la prochaine fois : lu avant que les valeurs changent.
                    var kept = wide.Parts.Select(p => (p.Key, On: Picked(p, wide.Picks, wide.Start))).ToList();
                    plugin.Display.ForAllRoles(() => { foreach (var part in some) part.Set(wide.Value); });
                    foreach (var (key, on) in kept) wide.Picks[key] = on;
                }

                touched = true;
                ImGui.CloseCurrentPopup();
            }

            ImGui.SameLine();
            if (ImGui.Button("Annuler")) ImGui.CloseCurrentPopup();
            ImGui.EndPopup();
        }

        Ui.EndRow();
        ImGui.PopID();
    }

    private void PartList(List<Part> parts, Dictionary<string, bool> picks, Func<Part, bool> start)
    {
        var em = ImGui.GetFontSize();
        void Mark(IEnumerable<Part> some, bool on)
        {
            foreach (var part in some) picks[part.Key] = on;
            touched = true;
        }

        if (ImGui.Button("Tout")) Mark(parts, true);
        ImGui.SameLine();
        if (ImGui.Button("Rien")) Mark(parts, false);
        ImGui.SameLine();
        if (ImGui.Button("Choix de départ")) { foreach (var part in parts) picks.Remove(part.Key); touched = true; }

        if (ImGui.BeginChild("modules", new Vector2(em * 22, em * 24)))
        {
            Ui.Right = ImGui.GetCursorScreenPos().X + ImGui.GetContentRegionAvail().X - em * 0.4f;
            foreach (var module in parts.GroupBy(p => p.Module))
            {
                var list = module.ToList();
                var count = list.Count(p => Picked(p, picks, start));
                var unfolded = openModules.Contains(module.Key);
                var at = ImGui.GetCursorScreenPos();
                Ui.Row($"{(unfolded ? "-" : "+")}  {module.Key}  ({count}/{list.Count})##module");
                var all = count == list.Count;
                if (Ui.Switch(ref all)) Mark(list, all);
                Ui.EndRow();
                // Le reste de la ligne ouvre ou ferme le module.
                if (ImGui.IsWindowHovered() && ImGui.IsMouseHoveringRect(at, new Vector2(Ui.Right - em * 2.4f, ImGui.GetItemRectMax().Y)))
                {
                    ImGui.SetMouseCursor(ImGuiMouseCursor.Hand);
                    if (ImGui.IsMouseClicked(ImGuiMouseButton.Left) && !openModules.Remove(module.Key)) openModules.Add(module.Key);
                }

                if (!unfolded) continue;
                ImGui.Indent(em * 1.4f);
                foreach (var part in list)
                {
                    Ui.Row($"{part.Name}##{part.Key}");
                    var on = Picked(part, picks, start);
                    if (Ui.Switch(ref on)) Mark(new[] { part }, on);
                    Ui.EndRow();
                }

                ImGui.Unindent(em * 1.4f);
            }
        }

        ImGui.EndChild();
    }

    private List<Part> FontParts() => TextParts(false);

    // Tous les textes réglables : leur police, ou leur couleur (tint).
    private List<Part> TextParts(bool tint)
    {
        var c = Config;
        var parts = new List<Part>();
        void Ink(string module, string name, Func<Vector4> get, Action<Vector4> set, string id = "", bool off = false)
        {
            if (tint) parts.Add(new Part(module, name, () => Tone(get()), v => set(Tone(v)), off, id));
        }

        void Add(string module, string name, Func<string> get, Action<string> set, bool off = false, string id = "")
        {
            if (!tint) parts.Add(new Part(module, name, get, set, off, id));
        }

        void Text(string module, string name, CdText? text, bool off = false) 
        {
            if (text == null) return;
            Add(module, name, () => text.Font, v => text.Font = v, off);
            Ink(module, name, () => text.Color, v => text.Color = v, off: off);
        }

        void Many(string module, string name, List<FrameText>? texts)
        {
            if (texts is { Count: > 0 }) Add(module, name, () => texts[0].Style.Font, v => { foreach (var text in texts) text.Style.Font = v; });
            for (var i = 0; i < (texts?.Count ?? 0); i++)
            {
                var style = texts![i].Style;
                Ink(module, $"Texte ajouté {i + 1}", () => style.Color, v => style.Color = v);
            }
        }

        Add("Icônes", "Temps de recharge", () => c.CooldownFont, v => c.CooldownFont = v);
        Ink("Icônes", "Temps de recharge", () => c.CooldownColor, v => c.CooldownColor = v);
        foreach (var tier in c.CooldownByTime ? c.Tiers ?? new() : new List<Tier>())
            Ink("Icônes", $"Temps sous {tier.Seconds:0.#} s", () => tier.Color, v => tier.Color = v);
        Add("Icônes", "Charges", () => c.StackFont, v => c.StackFont = v, true);
        Ink("Icônes", "Charges", () => c.StackColor, v => c.StackColor = v, off: true);
        Add("Icônes", "Coût en mana", () => c.CostFont, v => c.CostFont = v, true);
        Ink("Icônes", "Coût en mana", () => c.CostColor, v => c.CostColor = v, off: true);
        Add("Icônes", "Raccourci clavier", () => c.KeybindFont, v => c.KeybindFont = v, true);
        Ink("Icônes", "Raccourci clavier", () => c.KeybindColor, v => c.KeybindColor = v);
        foreach (var group in plugin.Placed)
        {
            if (group.KeyText is not { } keys) continue;
            Add("Icônes", $"{group.Name} : raccourcis", () => keys.Font, v => keys.Font = v, true, "touches" + group.Key);
            Ink("Icônes", $"{group.Name} : raccourcis", () => keys.Color, v => keys.Color = v, "touches" + group.Key);
        }

        var entries = plugin.Profile.Groups.SelectMany(g => g.Entries).ToList();
        if (entries.Count > 0) Add("Icônes", "Textes personnalisés", () => entries[0].CustomTextFont, v => { foreach (var entry in entries) entry.CustomTextFont = v; }, true);
        foreach (var entry in entries.Where(e => e.Kind != Kind.Cooldown && e.Texts != null))
        {
            var (texts, name) = (entry.Texts!, plugin.Data.EntryName(entry));
            Add("Icônes", $"{name} : temps", () => texts.Time.Font, v => texts.Time.Font = v, id: "temps" + entry.Key);
            Ink("Icônes", $"{name} : temps", () => texts.Time.Color, v => texts.Time.Color = v, "temps" + entry.Key);
            Add("Icônes", $"{name} : charges", () => texts.Stacks.Font, v => texts.Stacks.Font = v, id: "charges" + entry.Key);
            Ink("Icônes", $"{name} : charges", () => texts.Stacks.Color, v => texts.Stacks.Color = v, "charges" + entry.Key);
        }

        foreach (var entry in tint ? entries : new())
        {
            if (entry.CustomText.Length > 0) Ink("Icônes", $"{plugin.Data.EntryName(entry)} : texte", () => entry.CustomTextColor, v => entry.CustomTextColor = v, "texte" + entry.Key);
            if (entry.TrackBuff != 0) Ink("Icônes", $"{plugin.Data.EntryName(entry)} : temps de l'effet", () => entry.TrackColor, v => entry.TrackColor = v, "effet" + entry.Key);
        }

        foreach (var bar in plugin.Bars.OrderBy(b => b.JobId))
        {
            Add("Jauges de job", $"{plugin.Data.JobName(bar.JobId)} : {BarName(bar)}", () => bar.TextFont, v => { bar.TextFont = v; bar.TimeFont = null; }, id: bar.Key.ToString());
            Ink("Jauges de job", $"{plugin.Data.JobName(bar.JobId)} : {BarName(bar)} : nom", () => bar.TextColor, v => bar.TextColor = v, "nom" + bar.Key);
            Ink("Jauges de job", $"{plugin.Data.JobName(bar.JobId)} : {BarName(bar)} : temps", () => bar.TimeColor, v => bar.TimeColor = v, "temps" + bar.Key);
        }

        foreach (var (name, timer) in Timers())
        {
            Text(name, "Nom", timer.Name);
            Text(name, "Temps", timer.Time);
        }

        Text("Sort prêt", "Texte", c.SpellReady.Style);
        Text("Dernier sort", "Nom", c.LastCast.Name);
        Text(AimedPage, "Temps", c.AimedCasts.Time);
        Text(AimedPage, "Nom du sort", c.AimedCasts.Name);
        Text(AimedPage, "Nom de l'ennemi", c.AimedCasts.Foe);
        for (var i = 0; i < c.ProcAuras.Items.Count; i++) Text(ProcPage, $"{i + 1}. {ProcName(c.ProcAuras.Items[i])} : temps", c.ProcAuras.Items[i].Time);
        foreach (var (name, frame) in AllFrames())
        {
            Text(name, "Nom", frame.Name);
            Text(name, "Vie", frame.Health);
            Text(name, "Mana", frame.ManaText);
            Text(name, "Invulnérable", frame.Safe);
            Text(name, "Temps des buffs", frame.Buffs.Time);
            Text(name, "Temps des débuffs", frame.Debuffs.Time);
            Text(name, "Charges des buffs", frame.Buffs.Stacks);
            Text(name, "Charges des débuffs", frame.Debuffs.Stacks);
            Text(name, "Nom du sort", frame.Cast);
            Text(name, "Temps d'incantation", frame.CastTime);
            Many(name, "Textes ajoutés", frame.Texts);
            if (frame is AllianceFrameConfig alliance) Text(name, "Titre", alliance.Title);
            if (frame is EnemyListConfig enemies) Text(name, "Lettre", enemies.Letter);
        }

        for (var i = 0; i < 4; i++)
        {
            Text("Buffs et débuffs", $"{Overlay.AuraNames[i]} : nom", c.Auras.Block(i).Name);
            Text("Buffs et débuffs", $"{Overlay.AuraNames[i]} : temps", c.Auras.Block(i).Time);
            Text("Buffs et débuffs", $"{Overlay.AuraNames[i]} : charges", c.Auras.Block(i).Stacks);
        }

        Text("Cooldown tracker", "Noms", c.Cooldowns.Names());
        Add("Cooldown tracker", "Temps de recharge", () => c.Cooldowns.TimeFont ?? c.CooldownFont, v => c.Cooldowns.TimeFont = v);
        Ink("Cooldown tracker", "Temps de recharge", () => c.Cooldowns.TimeColor ?? c.CooldownColor, v => c.Cooldowns.TimeColor = v);
        Text("Cooldown tracker", "Durée de l'effet", c.Cooldowns.EffectText);
        Text("Cooldown tracker", "Charges", c.Cooldowns.Charges, true);

        var plates = c.Nameplates;
        Text("Nameplates", "Nom", plates.Name);
        Text("Nameplates", "Niveau", plates.Level);
        Text("Nameplates", "Pourcentage", plates.Percent);
        Text("Nameplates", "Valeur", plates.Value);
        Text("Nameplates", "Distance", plates.Distance);
        Text("Nameplates", "Qui il vise", plates.Victim);
        Text("Nameplates", "Temps des débuffs", plates.Debuffs?.Time);
        Text("Nameplates", "Temps des buffs", plates.Buffs.Time);
        Text("Nameplates", "Charges des débuffs", plates.Debuffs?.Stacks);
        Text("Nameplates", "Charges des buffs", plates.Buffs.Stacks);
        Text("Nameplates", "Nom du sort", plates.Cast);
        Text("Nameplates", "Temps d'incantation", plates.CastTime);
        Text("Nameplates", "Cible du sort", plates.CastTarget);
        Many("Nameplates", "Textes ajoutés", plates.Texts);
        Text("Noms", "Nom", c.People.Name);
        Text("Noms", "Titre", c.People.Title);
        foreach (var (name, look) in new[] { ("Moi", c.People.Me), ("Groupe", c.People.Party), ("Amis", c.People.Friends), ("Autres joueurs", c.People.Others), ("PNJ", c.People.Npcs), ("Familiers", c.People.Pets), ("Objets", c.People.Things) })
            Ink("Noms", $"Qui : {name}", () => look.Color, v => look.Color = v);
        Text("Barre d'expérience", "Texte de gauche", c.ExpBar.Left);
        Text("Barre d'expérience", "Texte de droite", c.ExpBar.Right);
        for (var i = 0; i < c.InfoBars.Bars.Count; i++)
        {
            var info = c.InfoBars.Bars[i];
            Add("Barres d'info", $"Barre {i + 1}", () => info.Text.Font, v => info.Text.Font = v, id: info.Key.ToString());
            Ink("Barres d'info", $"Barre {i + 1}", () => info.Text.Color, v => info.Text.Color = v, info.Key.ToString());
            Ink("Barres d'info", $"Barre {i + 1} : valeurs", () => info.ValueColor ?? Ui.Gold, v => info.ValueColor = v, "valeurs" + info.Key);
        }

        Text("Quêtes", "Liste des ALÉA", c.FateText);
        Add("Journal", "Barres", () => c.MeterFont, v => c.MeterFont = v);
        Add("Journal", "Titre", () => c.MeterTitleFont, v => c.MeterTitleFont = v);
        Add("Journal", "Temps de combat", () => c.MeterTimeFont, v => c.MeterTimeFont = v);
        Ink("Journal", "Barres", () => c.MeterTextColor, v => c.MeterTextColor = v);
        Ink("Journal", "Titre", () => c.MeterTitleColor, v => c.MeterTitleColor = v);
        Ink("Journal", "Temps de combat", () => c.MeterTimeColor, v => c.MeterTimeColor = v);
        Ink("Journal", "Temps, combat fini", () => c.MeterTimeEndedColor, v => c.MeterTimeEndedColor = v);
        if (!c.MeterMenuLikeBars) Text("Journal", "Menus", c.MeterMenuText);
        Add("Textes flottants", "Dégâts et soins", () => c.FlyFont.Length > 0 ? c.FlyFont : Fonts.Expressway, v => c.FlyFont = v);
        Ink("Textes flottants", "Dégâts : normal", () => c.FlyColor, v => c.FlyColor = v);
        Ink("Textes flottants", "Dégâts : critique", () => c.FlyCritColor, v => c.FlyCritColor = v);
        Ink("Textes flottants", "Dégâts : coup direct", () => c.FlyDirectColor, v => c.FlyDirectColor = v);
        Ink("Textes flottants", "Dégâts : critique direct", () => c.FlyCritDirectColor, v => c.FlyCritDirectColor = v);
        Ink("Textes flottants", "Soins", () => c.FlyHealColor, v => c.FlyHealColor = v);
        Ink("Textes flottants", "Boucliers", () => c.FlyShieldColor, v => c.FlyShieldColor = v);
        Ink("Textes flottants", "Nom du sort", () => c.FlyNameColor, v => c.FlyNameColor = v);
        Text("Chronologie des boss", "Nom", c.BossBars.Name);
        Text("Chronologie des boss", "Temps", c.BossBars.Time);
        Add("Infobulle", "Texte", () => c.TipFont, v => c.TipFont = v, true);
        Ink("Infobulle", "Texte", () => c.TipColor, v => c.TipColor = v);
        return parts;
    }

    private List<Part> TextureParts()
    {
        var c = Config;
        var parts = new List<Part>();
        void Add(string module, string name, Func<string> get, Action<string> set, bool off = false, string id = "") => parts.Add(new Part(module, name, get, set, off, id));

        foreach (var bar in plugin.Bars.OrderBy(b => b.JobId))
        {
            Add("Jauges de job", $"{plugin.Data.JobName(bar.JobId)} : {BarName(bar)}", () => bar.Texture, v => bar.Texture = v, true, bar.Key.ToString());
        }

        foreach (var (name, timer) in Timers()) Add(name, "Barre", () => timer.Texture, v => timer.Texture = v);
        foreach (var (name, frame) in AllFrames()) Add(name, "Vie, mana et incantation", () => frame.Texture, v => frame.Texture = v);
        if (c.AllFrames is { } shared) Add("Tous les cadres", "Bouclier", () => shared.Shield.Texture, v => shared.Shield.Texture = v);
        for (var i = 0; i < 4; i++)
        {
            var block = c.Auras.Block(i);
            Add("Buffs et débuffs", Overlay.AuraNames[i], () => block.Texture, v => block.Texture = v);
        }

        var plates = c.Nameplates;
        Add("Nameplates", "Vie", () => plates.Texture, v => { plates.CastTexture ??= plates.Texture; plates.Texture = v; });
        Add("Nameplates", "Bouclier", () => plates.Shield.Texture, v => plates.Shield.Texture = v);
        Add("Nameplates", "Incantation", () => plates.CastTexture ?? plates.Texture, v => plates.CastTexture = v);
        Add("Noms", "Vie", () => c.People.Texture, v => c.People.Texture = v);
        Add("Barre d'expérience", "Barre", () => c.ExpBar.Texture, v => c.ExpBar.Texture = v);
        for (var i = 0; i < c.InfoBars.Bars.Count; i++)
        {
            var info = c.InfoBars.Bars[i];
            Add("Barres d'info", $"Barre {i + 1}", () => info.Texture, v => info.Texture = v, id: info.Key.ToString());
        }

        Add("Journal", "Barres", () => c.MeterTexture, v => c.MeterTexture = v);
        Add("Chronologie des boss", "Barres", () => c.BossBars.Texture, v => c.BossBars.Texture = v);
        return parts;
    }

    private List<Part> BackParts()
    {
        var c = Config;
        var parts = new List<Part>();
        void Add(string module, string name, Func<Vector4> get, Action<Vector4> set, string id = "") => parts.Add(new Part(module, name, () => Tone(get()), v => set(Tone(v)), false, id));

        foreach (var bar in plugin.Bars.OrderBy(b => b.JobId))
            Add("Jauges de job", $"{plugin.Data.JobName(bar.JobId)} : {BarName(bar)}", () => bar.BackColor, v => bar.BackColor = v, bar.Key.ToString());
        foreach (var (name, timer) in Timers()) Add(name, "Barre", () => timer.BackColor, v => timer.BackColor = v);
        // Style sombre : il a son propre fond.
        foreach (var (name, frame) in AllFrames())
            if (frame.ColorMode == FrameColor.Dark) Add(name, "Vie, mana et incantation", () => frame.DarkBack, v => frame.DarkBack = v);
            else Add(name, "Vie, mana et incantation", () => frame.BackColor, v => frame.BackColor = v);
        for (var i = 0; i < 4; i++)
        {
            var block = c.Auras.Block(i);
            Add("Buffs et débuffs", Overlay.AuraNames[i], () => block.BackColor, v => block.BackColor = v);
        }

        var plates = c.Nameplates;
        Add("Nameplates", "Vie", () => plates.BackColor, v => { plates.CastBack ??= plates.BackColor; plates.BackColor = v; });
        Add("Nameplates", "Incantation", () => plates.CastBack ?? plates.BackColor, v => plates.CastBack = v);
        Add("Noms", "Vie", () => c.People.BackColor, v => c.People.BackColor = v);
        Add("Barre d'expérience", "Barre", () => c.ExpBar.BackColor, v => c.ExpBar.BackColor = v);
        for (var i = 0; i < c.InfoBars.Bars.Count; i++)
        {
            var info = c.InfoBars.Bars[i];
            Add("Barres d'info", $"Barre {i + 1}", () => info.BackColor, v => info.BackColor = v, info.Key.ToString());
        }

        Add("Journal", "Barres", () => c.MeterRowBg, v => c.MeterRowBg = v);
        Add("Chronologie des boss", "Barres", () => c.BossBars.BackColor, v => c.BossBars.BackColor = v);
        return parts;
    }

    private (string Name, TimerBarConfig Bar)[] Timers() => new (string, TimerBarConfig)[] { ("Incantation du joueur", Config.CastBar), ("Incantation de la cible", Config.TargetCast), ("GCD", Config.GcdBar) };

    private (string Name, UnitFrameConfig Frame)[] AllFrames() => new (string, UnitFrameConfig)[]
    {
        ("Joueur", Config.PlayerFrame), ("Groupe", Config.PartyFrames), ("Alliance 1", Config.AllianceOne), ("Alliance 2", Config.AllianceTwo),
        ("Cible", Config.TargetFrame), ("Cible de la cible", Config.TargetTargetFrame), ("Focalisation", Config.FocusFrame), ("Liste d'inimitié", Config.EnemyList),
    };

    // Aperçu : une barre remplie aux trois quarts, de la couleur du liseré.
    private void TextureSample(string name)
    {
        var at = ImGui.GetCursorScreenPos();
        var size = new Vector2(Ui.Right - at.X, ImGui.GetFontSize() * 1.4f);
        var draw = ImGui.GetWindowDrawList();
        var end = at + size with { X = size.X * 0.75f };
        draw.AddRectFilled(at, at + size, ImGui.GetColorU32(new Vector4(0, 0, 0, 0.6f)));
        if (name.Length > 0 && BarsOverlay.BarTexture(name, true) is { } texture) draw.AddImage(texture.Handle, at, end, Vector2.Zero, new Vector2(0.75f, 1), ImGui.GetColorU32(Config.StripColor));
        else draw.AddRectFilled(at, end, ImGui.GetColorU32(Config.StripColor));
        ImGui.Dummy(size);
    }
}
