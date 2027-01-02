using System.Globalization;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Game.ClientState.Objects.SubKinds;
using Dalamud.Interface.Utility;
using Dalamud.Utility;
using FFXIVClientStructs.FFXIV.Client.Game;
using FFXIVClientStructs.FFXIV.Client.Game.UI;
using FFXIVClientStructs.FFXIV.Client.UI.Agent;
using FFXIVClientStructs.FFXIV.Client.UI.Info;
using Lumina.Excel.Sheets;
using GameFramework = FFXIVClientStructs.FFXIV.Client.System.Framework.Framework;

namespace JolieAuras;

public enum InfoStyle { Block, Cells, Pills }

// Barre découpée en cases ; chaque case montre une info du jeu au choix.
public sealed class InfoBar
{
    public Guid Key { get; set; } = Guid.NewGuid();
    public bool Enabled { get; set; } = true;
    // Nulle : placée au premier affichage.
    public Vector2? Position { get; set; }
    // Identifiants de Overlay.Infos. Vide ici : la lecture du fichier s'ajouterait à une liste déjà remplie.
    public List<string> Slots { get; set; } = new();
    public InfoStyle Style { get; set; } = InfoStyle.Cells;
    public int Width { get; set; } = 760;
    // Une case sous l'autre. Hauteur : alors celle d'une case.
    public bool Column { get; set; }
    public int ColumnWidth { get; set; } // 0 : celle de la case la plus large
    // Attachée au-dessus ou en dessous d'un élément : elle prend sa largeur.
    public bool MatchWidth { get; set; } = true;
    [Newtonsoft.Json.JsonIgnore] public float Followed; // largeur suivie, au pixel près ; 0 : celle des réglages
    public int Height { get; set; } = 26;
    public int Gap { get; set; } = 8;
    public int Alpha { get; set; } = 100;
    public string Texture { get; set; } = string.Empty;
    public Vector4 BackColor { get; set; } = new(0.106f, 0.106f, 0.118f, 0.91f);
    // Allure du fond : 0, celle du thème de Jolie-UI ; Window, comme nos fenêtres ; Mine, texture et couleur d'ici sans le thème ; au-delà, un contour de Looks.
    public const int Window = -1, Mine = -2;
    public int Skin { get; set; }
    public bool SkinFollows { get; set; } = true; // « Window » : couleur et opacité des fenêtres, sinon « BackColor »
    public bool Border { get; set; } = true;
    public int BorderWidth { get; set; } = 1;
    public Vector4 BorderColor { get; set; } = new(0, 0, 0, 1);
    // Trait en haut des pastilles. Couleur nulle : celle du plugin.
    public bool Line { get; set; } = true;
    public Vector4? LineColor { get; set; }
    // Aspect de Frost UI : il remplace le fond et la bordure, sans toucher à ces réglages. Le texte garde les siens.
    public bool Frost { get; set; }
    public bool FrostLine { get; set; } = true; // trait d'accent : en haut de la barre, à gauche des pastilles

    public bool ShowName { get; set; } = true;
    public CdText Text { get; set; } = new() { Font = Fonts.Expressway, Points = 18 };
    public Vector4? ValueColor { get; set; }
    public Vector4 AlertColor { get; set; } = new(0.95f, 0.69f, 0.3f, 1f);
    public bool Details { get; set; } = true;
    // Un clic sur une case ouvre la fenêtre du jeu correspondante.
    public bool Clicks { get; set; } = true;
    public bool HideInCombat { get; set; } // seulement hors combat
    public bool CombatOnly { get; set; }
    // Icône, nom ou les deux, case par case ; sinon le choix commun (Buttons, et InfoLook pour les infos).
    public Dictionary<string, ButtonLook> Looks { get; set; } = new();
    public ButtonLook? InfoLook { get; set; }
    public ButtonLook LookOf(string id) => Looks.TryGetValue(id, out var own) ? own : id.StartsWith("b:") ? Buttons : InfoLook ?? (ShowName ? ButtonLook.Both : ButtonLook.Icon);
    // Taille des icônes, en % de la hauteur de la barre ; au-delà de 100, elles en débordent.
    public int IconShare { get; set; } = 100;
    // Cachée tant que la souris n'est pas à sa place.
    public bool HoverOnly { get; set; }
    [Newtonsoft.Json.JsonIgnore] public float Shown; // 0 à 1 : apparition au survol
    public Align TextAlign { get; set; } = Align.Center;
    public ButtonLook Buttons { get; set; } // cases « bouton » : icône, nom, ou les deux

    public static InfoBar Create() => new() { Slots = new List<string> { "durabilite", "sac", "gils", "heure" } };
}

public sealed class InfoBarsConfig
{
    public bool Enabled { get; set; }
    public List<InfoBar> Bars { get; set; } = new();
    // En dessous, la valeur prend la couleur d'alerte.
    public int LowGear { get; set; } = 30;
    public int LowBag { get; set; } = 10;
    // Écriture des gils : 0 en entier, 1 avec une décimale (12,3 M), 2 sans décimale (12 M).
    public int GilShort { get; set; }
}

public sealed partial class Overlay
{
    // Before et After entourent la valeur, dans la couleur du texte.
    private readonly record struct InfoText(string Before, string Value, string After = "", bool Alert = false);
    private readonly record struct InfoLine(string Name, string Value, bool Alert = false);

    internal static readonly (string Id, string Name)[] Infos =
    {
        ("durabilite", "Durabilité"), ("sac", "Sac"), ("arsenal", "Arsenal"), ("amis", "Amis"), ("chocobo", "Chocobo"), ("gils", "Gils"), ("heure", "Heure"), ("eorzea", "Heure d'Éorzéa"),
        ("poetique", "Tomes poétiques"), ("tomes", "Tomes sans limite"), ("tomeslimites", "Tomes limités par semaine"), ("sceaux", "Sceaux de compagnie"), ("mgp", "MGP"),
        ("ilvl", "Niveau d'objet"), ("experience", "Expérience"), ("ips", "IPS"), ("coordonnees", "Coordonnées"), ("zone", "Zone"), ("serveur", "Serveur"), ("meteo", "Météo"),
    };

    internal static string InfoName(string id) => Infos.FirstOrDefault(i => i.Id == id).Name ?? ButtonOf(id).Name ?? "Vide";
    internal static string IdOf(InfoBar bar) => IdOf("info:", bar.Key);

    private static readonly (int Slot, string Name)[] GearSlots =
    {
        (0, "Arme"), (1, "Main gauche"), (2, "Tête"), (3, "Torse"), (4, "Mains"), (6, "Jambes"), (7, "Pieds"),
        (8, "Oreilles"), (9, "Cou"), (10, "Poignets"), (11, "Bague"), (12, "Bague"),
    };

    private const int InfoPause = 250; // millisecondes entre deux lectures d'une même info
    private readonly Dictionary<string, (long At, InfoText Text)> infoTexts = new();
    private Vector2? infoDrag;
    // Gils en arrivant sur ce personnage : pour le gain depuis la connexion.
    private (ulong Who, long Gil) gilStart;

    private void DrawInfoBars(IPlayerCharacter player, List<(Vector2 Min, Vector2 Max)> covers)
    {
        if (!Config.InfoBars.Enabled) return;
        WatchGil();
        var viewport = ImGui.GetMainViewport();
        var index = 0;
        foreach (var bar in Config.InfoBars.Bars)
        {
            var turn = index++;
            if (!bar.Enabled || ShownSlots(bar).Count == 0) continue;
            var size = InfoSize(bar);
            if (bar.Position is not { } place)
            {
                // Première fois : en bas au milieu, l'une au-dessus de l'autre.
                place = new Vector2(MathF.Round((viewport.Size.X - size.X) / 2), viewport.Size.Y - (turn + 1) * (size.Y + 6 * ImGuiHelpers.GlobalScale));
                bar.Position = place;
                plugin.Save();
            }

            if (Config.Locked && Hushed(bar.CombatOnly, bar.HideInCombat)) continue;
            // Une colonne posée en bas de l'écran remonte, pour rester entière.
            if (bar.Column && Vector2.Max(Vector2.Zero, Vector2.Min(place, viewport.Size - size)) is var whole && whole != place) bar.Position = place = whole;
            var at = viewport.Pos + new Vector2(Snap(place.X), Snap(place.Y));
            if (covers.Any(o => at.X < o.Max.X && at.X + size.X > o.Min.X && at.Y < o.Max.Y && at.Y + size.Y > o.Min.Y)) continue;
            if (Config.Locked && bar.HoverOnly)
            {
                var pointer = ImGui.GetMousePos();
                var over = pointer.X >= at.X && pointer.Y >= at.Y && pointer.X < at.X + size.X && pointer.Y < at.Y + size.Y && !UnderWindow();
                // Vite là, un peu plus lente à partir.
                bar.Shown = Math.Clamp(bar.Shown + ImGui.GetIO().DeltaTime * (over ? 8 : -3), 0, 1);
                if (bar.Shown <= 0) continue;
            }
            else bar.Shown = 1;

            DrawInfoBar(bar, player, at, size);
            if (!Config.Locked)
            {
                DragModule(IdOf(bar), at, size, place, ref infoDrag, p => bar.Position = p);
                continue;
            }

            var cells = InfoCells(bar, at, size);
            ClickInfo(bar, cells);
            var mouse = ImGui.GetMousePos();
            foreach (var (id, from, box) in cells)
            {
                // Un bouton dit toujours à quoi il sert.
                if (!IsButton(id) && (!bar.Details || !Config.Tooltips)) continue;
                if (mouse.X < from.X || mouse.Y < from.Y || mouse.X >= from.X + box.X || mouse.Y >= from.Y + box.Y) continue;
                if (!UnderWindow()) InfoCard(bar, id, player);
                break;
            }
        }
    }

    // Fenêtre du jeu ouverte par chaque info : numéro dans le menu principal du jeu, ou action générale (Réparation).
    private static (uint Menu, uint Action, string Name) InfoMenu(string id) => id switch
    {
        "durabilite" => (0, 6, "Réparation"),
        "sac" => (10, 0, "Inventaire"),
        "arsenal" => (25, 0, "Arsenal"),
        "amis" => (13, 0, "Liste d'amis"),
        "chocobo" => (42, 0, "Compagnon"),
        "gils" or "poetique" or "tomes" or "tomeslimites" or "sceaux" => (66, 0, "Devises"),
        "mgp" => (65, 0, "Gold Saucer"),
        "heure" or "eorzea" => (5, 0, "Calendrier"),
        "ilvl" or "experience" => (2, 0, "Personnage"),
        "ips" => (47, 0, "Paramètres graphiques"),
        "coordonnees" or "zone" or "meteo" => (16, 0, "Carte"),
        _ => (0, 0, string.Empty),
    };

    private static unsafe bool MenuOpen(uint menu)
    {
        var ui = FFXIVClientStructs.FFXIV.Client.UI.UIModule.Instance();
        return ui != null && ui->IsMainCommandUnlocked(menu);
    }

    private static unsafe void OpenMenu(uint menu)
    {
        if (MenuOpen(menu)) FFXIVClientStructs.FFXIV.Client.UI.UIModule.Instance()->ExecuteMainCommand(menu);
    }

    private static unsafe void OpenInfo(string id)
    {
        var (menu, action, _) = InfoMenu(id);
        // Comme un clic dans le menu du jeu : un second clic referme la fenêtre.
        if (menu != 0) OpenMenu(menu);
        else if (action != 0)
        {
            var actions = FFXIVClientStructs.FFXIV.Client.Game.ActionManager.Instance();
            if (actions != null) actions->UseAction(FFXIVClientStructs.FFXIV.Client.Game.ActionType.GeneralAction, action);
        }
    }

    // Fenêtre invisible posée sur les cases à cliquer : elle seule prend la souris.
    private void ClickInfo(InfoBar c, List<(string Id, Vector2 At, Vector2 Size)> all)
    {
        var cells = all.Where(s => IsButton(s.Id) || (c.Clicks && InfoMenu(s.Id).Name.Length > 0)).ToList();
        if (cells.Count == 0) return;
        var at = cells[0].At;
        var size = cells[^1].At + cells[^1].Size - at;
        ImGuiHelpers.ForceNextWindowMainViewport();
        ImGui.SetNextWindowPos(at, ImGuiCond.Always);
        ImGui.SetNextWindowSize(size, ImGuiCond.Always);
        ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, Vector2.Zero);
        ImGui.PushStyleVar(ImGuiStyleVar.WindowMinSize, Vector2.One);
        if (ImGui.Begin($"##jolieinfoclic{c.Key}", ImGuiWindowFlags.NoDecoration | ImGuiWindowFlags.NoBackground | ImGuiWindowFlags.NoMove | ImGuiWindowFlags.NoSavedSettings | ImGuiWindowFlags.NoFocusOnAppearing | ImGuiWindowFlags.NoBringToFrontOnFocus | ImGuiWindowFlags.NoNav))
            for (var i = 0; i < cells.Count; i++)
            {
                var (id, from, box) = cells[i];
                ImGui.SetCursorScreenPos(from);
                var pressed = ImGui.InvisibleButton("##case" + i, Vector2.Max(box, Vector2.One));
                if (IsButton(id))
                {
                    if (pressed) PressButton(id, false);
                    else if (ImGui.IsItemClicked(ImGuiMouseButton.Right)) PressButton(id, true);
                }
                else if (pressed) OpenInfo(id);
                if (!ImGui.IsItemHovered()) continue;
                ImGui.SetMouseCursor(ImGuiMouseCursor.Hand);
                ImGui.GetWindowDrawList().AddRectFilled(from, from + box, ImGui.GetColorU32(new Vector4(1, 1, 1, ImGui.IsItemActive() ? 0.05f : 0.12f)));
            }

        ImGui.End();
        ImGui.PopStyleVar(2);
    }

    private void DrawInfoBar(InfoBar c, IPlayerCharacter player, Vector2 at, Vector2 size)
    {
        using var own = Looks.Of("infos");
        using var skin = c.Skin == 0 || c.Frost ? null : Looks.As(Math.Max(0, c.Skin));
        var plank = c.Skin == InfoBar.Window && !c.Frost;
        var scale = ImGuiHelpers.GlobalScale;
        var viewport = ImGui.GetMainViewport();
        ImGuiHelpers.ForceNextWindowMainViewport();
        ImGui.SetNextWindowPos(viewport.Pos, ImGuiCond.Always);
        ImGui.SetNextWindowSize(viewport.Size, ImGuiCond.Always);
        ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, Vector2.Zero);
        if (ImGui.Begin($"##jolieinfo{c.Key}", ImGuiWindowFlags.NoDecoration | ImGuiWindowFlags.NoBackground | ImGuiWindowFlags.NoInputs | ImGuiWindowFlags.NoSavedSettings | ImGuiWindowFlags.NoFocusOnAppearing | ImGuiWindowFlags.NoNav | ImGuiWindowFlags.NoMove | ImGuiWindowFlags.NoBringToFrontOnFocus))
        {
            ImGui.PushStyleVar(ImGuiStyleVar.Alpha, Math.Clamp(c.Alpha, 10, 100) / 100f * c.Shown);
            var draw = ImGui.GetWindowDrawList();
            var pills = c.Style == InfoStyle.Pills;
            var frost = c.Frost ? FrostLook() : null;
            void Plank(Vector2 min, Vector2 max) => Theme.Plank(draw, min, max, c.SkinFollows ? Ui.BackColor : c.BackColor, c.Line || !pills ? c.LineColor ?? Theme.Worn : Vector4.Zero);
            if (plank && !pills) Plank(at, at + size);
            else if (!pills) PlateFill(frost == null ? c.Texture : string.Empty, at, at + size, 1, frost?.Window ?? c.BackColor, textured: false);
            // Frost UI : bordure et trait prennent leur place, le contenu se centre dans le reste.
            var rim = FrostRim(c);
            var line = FrostHead(c);
            if (line > 0) draw.AddRectFilled(at + new Vector2(rim), at + new Vector2(size.X - rim, rim + line), ImGui.GetColorU32(frost!.Accent));
            var cells = InfoCells(c, at, size);
            var between = plank ? Theme.Worn with { W = 0.3f } : c.BorderColor; // un trait noir ne se verrait pas sur l'encre
            for (var i = 0; i < cells.Count; i++)
            {
                var (id, from, box) = cells[i];
                if (pills && frost != null)
                {
                    var stripe = FrostStripe(c);
                    var thin = MathF.Max(1, MathF.Round(scale));
                    PlateFill(string.Empty, from, from + box, 1, frost.Tab, textured: false);
                    if (stripe > 0)
                    {
                        draw.AddRectFilled(from, from + new Vector2(stripe - thin, box.Y), ImGui.GetColorU32(frost.Accent));
                        draw.AddRectFilled(from + new Vector2(stripe - thin, 0), from + new Vector2(stripe, box.Y), ImGui.GetColorU32(frost.TabEdge));
                    }

                    if (!Looks.Painting) PlateBorder(from, from + box, thin, frost.TabEdge);
                    from.X += stripe;
                    box.X -= stripe;
                }
                else if (pills && plank) Plank(from, from + box);
                else if (pills)
                {
                    PlateFill(c.Texture, from, from + box, 1, c.BackColor, textured: false);
                    if (c.Border) FrameEdge(true, from, from + box, c.BorderWidth * scale, c.BorderColor);
                    if (c.Line) draw.AddRectFilled(from, from + new Vector2(box.X, MathF.Max(1, MathF.Round(2 * scale))), ImGui.GetColorU32(c.LineColor ?? Theme.Worn));
                }
                else if (c.Style == InfoStyle.Cells && i > 0 && c.Column)
                {
                    var thick = MathF.Max(1, MathF.Round(frost == null ? c.BorderWidth * scale : rim));
                    var top = Snap(from.Y) - MathF.Floor(thick / 2);
                    draw.AddRectFilled(new Vector2(at.X, top), new Vector2(at.X + size.X, top + thick), ImGui.GetColorU32(frost?.WindowEdge ?? between));
                }
                else if (c.Style == InfoStyle.Cells && i > 0)
                    UprightLine(draw, from.X, at.Y + rim + line, at.Y + size.Y, frost == null ? c.BorderWidth * scale : rim, ImGui.GetColorU32(frost?.WindowEdge ?? between));

                // En colonne, le trait a sa place au-dessus des cases.
                var head = c.Column ? 0 : line;
                from.Y += rim + head;
                box.Y = MathF.Max(1, box.Y - rim * 2 - head);

                if (IsButton(id)) DrawInfoButton(c, id, player, from, box);
                else WriteInfo(c, id, InfoOf(id, player), from, box);
            }

            // En peinture, le coup de pinceau fait office de bord : pas de trait droit par-dessus.
            if (rim > 0)
            {
                if (!Looks.Painting) PlateBorder(at, at + size, rim, frost!.WindowEdge);
            }
            else if (!pills && !plank && c.Border) FrameEdge(true, at, at + size, c.BorderWidth * scale, c.BorderColor);
            ImGui.PopStyleVar();
        }

        ImGui.End();
        ImGui.PopStyleVar();
    }

    // Ce qu'une case écrit : nom, valeur, unité.
    // Heure, zone, chocobo... : pas de nom dans leur texte, celui de la liste ne s'écrit que si on l'a choisi pour cette case.
    private static (string Before, string Value, string After) InfoWords(InfoBar c, string id, InfoText info)
    {
        if (c.LookOf(id) == ButtonLook.Icon) return (string.Empty, info.Value, string.Empty);
        var title = info.Before.Length > 0 ? info.Before : info.After.Length == 0 && c.Looks.ContainsKey(id) ? InfoName(id) : string.Empty;
        return (title.Length > 0 ? title + " " : string.Empty, info.Value, info.After.Length > 0 ? " " + info.After : string.Empty);
    }

    // La plus longue valeur de chaque info, tous ses chiffres à zéro : sa place est gardée, pour que rien ne bouge quand la valeur raccourcit.
    private readonly Dictionary<string, string> widest = new()
    {
        ["ips"] = "000", ["chocobo"] = "00:00", ["durabilite"] = "000 %", ["sac"] = "000 / 000", ["coordonnees"] = "X 00.0  Y 00.0",
    };

    private string Roomy(string id, string value)
    {
        var known = widest.GetValueOrDefault(id, string.Empty);
        if (!value.Any(char.IsAsciiDigit)) return id == "chocobo" ? known : value; // pas de compagnon : la place de son temps reste
        var zeros = string.Concat(value.Select(l => char.IsAsciiDigit(l) ? '0' : l));
        // Zone, monde et météo sont des noms : jamais retenus.
        if (id is "zone" or "serveur" or "meteo") return value;
        if (zeros.Length > known.Length) widest[id] = known = zeros;
        return known;
    }

    // Place du trait d'accent à gauche d'une pastille.
    private static float FrostStripe(InfoBar c) => c is { Frost: true, FrostLine: true, Style: InfoStyle.Pills } ? MathF.Max(2, MathF.Round(5 * ImGuiHelpers.GlobalScale)) : 0;

    // Frost UI, hors pastilles : épaisseur de la bordure, puis du trait d'accent en haut.
    private static float FrostRim(InfoBar c) => c.Frost && c.Style != InfoStyle.Pills ? MathF.Max(1, MathF.Round(2 * ImGuiHelpers.GlobalScale)) : 0;
    private static float FrostHead(InfoBar c) => FrostRim(c) > 0 && c.FrostLine ? MathF.Max(1, MathF.Round(3 * ImGuiHelpers.GlobalScale)) : 0;

    private FrostColors frostLook = FrostColors.Usual;
    private string frostFrom = string.Empty;
    private DateTime frostAt;

    // Relu de temps en temps : le mod peut être chargé après nous, ou changé en cours de jeu.
    private FrostColors FrostLook()
    {
        if ((DateTime.UtcNow - frostAt).TotalSeconds < 3) return frostLook;
        frostAt = DateTime.UtcNow;
        var files = FrostColors.Files.Select(GrayIcons.Modded).ToArray();
        var from = string.Join('|', files);
        if (from == frostFrom) return frostLook;
        frostFrom = from;
        try
        {
            // Un autre mod d'interface, ou aucun : les couleurs habituelles de Frost UI.
            var looks = files.Select(f => f.Contains("frost", StringComparison.OrdinalIgnoreCase) ? GrayIcons.Read(f)?.ImageData : null).ToArray();
            frostLook = FrostColors.From(looks[0], looks[1], looks[2]);
        }
        catch (Exception e)
        {
            Plugin.Log.Warning(e, "Couleurs de Frost UI non lues");
            frostLook = FrostColors.Usual;
        }

        return frostLook;
    }

    // Icône, nom et valeur, centrés ensemble. Trop long : le nom s'efface, puis la valeur est raccourcie.
    private void WriteInfo(InfoBar c, string id, InfoText info, Vector2 at, Vector2 box)
    {
        using var font = InfoFont(c);
        var icon = c.LookOf(id) == ButtonLook.Name ? 0 : InfoIcon(id);
        var side = icon == 0 ? 0 : MathF.Round(MathF.Min(box.Y * IconZoom(c), box.X * 0.5f));
        var shift = icon == 0 ? 0 : side + IconGap;
        var room = MathF.Max(0, box.X - 8 * ImGuiHelpers.GlobalScale - shift);
        var (before, value, after) = InfoWords(c, id, info);
        var spare = MathF.Max(0, ImGui.CalcTextSize(Roomy(id, value)).X - ImGui.CalcTextSize(value).X);
        if (ImGui.CalcTextSize(before + value + after).X > room)
        {
            (before, after) = (string.Empty, string.Empty);
            value = Shorten(value, room);
        }

        var first = ImGui.CalcTextSize(before).X;
        var middle = ImGui.CalcTextSize(value);
        // Placé d'après la place gardée : l'icône et le nom ne bougent pas avec la valeur.
        var wide = MathF.Min(shift + first + middle.X + ImGui.CalcTextSize(after).X + spare, MathF.Max(shift + first + middle.X, box.X - 8 * ImGuiHelpers.GlobalScale));
        var start = at + new Vector2(Snap(c.TextAlign switch { Align.Start => 4 * ImGuiHelpers.GlobalScale, Align.End => box.X - wide - 4 * ImGuiHelpers.GlobalScale, _ => (box.X - wide) / 2 } + c.Text.X), Snap((box.Y - middle.Y) / 2 + c.Text.Y));
        var width = c.Text.Outline ? c.Text.OutlineWidth : 0;
        if (icon != 0) PaintGameIcon(ImGui.GetWindowDrawList(), icon, new Vector2(start.X - Snap(c.Text.X), at.Y + Snap((box.Y - side) / 2)), side, 1);
        start.X += shift;
        if (before.Length > 0) Outlined(start, before, c.Text.OutlineColor, width, c.Text.Color);
        Outlined(start with { X = start.X + Snap(first) }, value, c.Text.OutlineColor, width, info.Alert ? c.AlertColor : c.ValueColor ?? Theme.Worn);
        if (after.Length > 0) Outlined(start with { X = start.X + Snap(first + middle.X) }, after, c.Text.OutlineColor, width, c.Text.Color);
    }

    // L'icône du jeu qui va avec chaque info : celle d'un de ses menus dès que possible, pour rester dans le style du mod d'interface
    // (Frost UI ne redessine que ces icônes-là) ; sinon celle de sa monnaie, ou du temps qu'il fait.
    private static unsafe uint InfoIcon(string id)
    {
        switch (id)
        {
            case "durabilite": return 16;
            case "sac": return 2;
            case "arsenal": return 32;
            case "amis": return 18;
            case "chocobo": return 49;
            case "gils": return 63;
            case "heure" or "eorzea": return HourMark;
            case "poetique": return TomeIcon(1);
            case "tomes": return TomeIcon(2);
            case "tomeslimites": return TomeIcon(3);
            case "sceaux": return PlayerState.Instance() == null || PlayerState.Instance()->GrandCompany is 0 or > 3 ? 65004u : 65003u + PlayerState.Instance()->GrandCompany;
            case "mgp": return 65025;
            case "ilvl": return 1;
            case "experience": return 4;
            case "serveur": return 65;
            case "ips": return 37;
            case "coordonnees" or "zone": return 7;
            case "meteo":
                return WeatherManager.Instance() != null && Plugin.DataManager.GetExcelSheet<Weather>().GetRowOrDefault(WeatherManager.Instance()->GetCurrentWeather()) is { } sky ? (uint)sky.Icon : 0;
            default: return 0;
        }

        static uint TomeIcon(int kind)
        {
            foreach (var (rank, item) in TomeItems())
                if (rank == kind && Plugin.DataManager.GetExcelSheet<Item>().GetRowOrDefault(item) is { } row) return row.Icon;
            return 65023;
        }
    }

    // Détail au survol : la même fenêtre que les autres infobulles.
    private void InfoCard(InfoBar c, string id, IPlayerCharacter player)
    {
        var lines = IsButton(id) ? ButtonLines(id) : InfoLines(id, player);
        if (c.Clicks && InfoMenu(id) is { Name.Length: > 0 } menu) lines.Add(new("Clic", menu.Name));
        if (lines.Count == 0) return;
        var made = TipSet(false);
        Ui.PushStyle();
        ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, new Vector2(MathF.Round(made.Size * 2 / 3f)) * ImGuiHelpers.GlobalScale);
        Ui.BeginTip();
        if (Theme.Ink && Extras.Tips) Theme.Scrap(); else Ui.Strip();
        var gold = ImGui.GetColorU32(Ui.Gold);
        using (TipFace(made.Title, made.Big))
        {
            var top = ImGui.GetCursorScreenPos();
            ImGui.GetWindowDrawList().AddText(top, gold, InfoName(id));
            ImGui.Dummy(ImGui.CalcTextSize(InfoName(id)));
        }

        using (TipFace(made.Text, made.Size))
        {
            var em = ImGui.GetFontSize();
            var wide = MathF.Max(em * 12, lines.Max(l => ImGui.CalcTextSize(l.Name).X + ImGui.CalcTextSize(l.Value).X) + em * 2);
            foreach (var line in lines)
            {
                var at = ImGui.GetCursorScreenPos();
                var draw = ImGui.GetWindowDrawList();
                draw.AddText(at, ImGui.GetColorU32(Config.TipColor), line.Name);
                draw.AddText(at with { X = at.X + wide - ImGui.CalcTextSize(line.Value).X }, line.Alert ? ImGui.GetColorU32(c.AlertColor) : gold, line.Value);
                ImGui.Dummy(new Vector2(wide, em));
            }
        }

        ImGui.EndTooltip();
        ImGui.PopStyleVar();
        Ui.PopStyle();
    }

    private InfoText InfoOf(string id, IPlayerCharacter player)
    {
        var now = Environment.TickCount64;
        if (infoTexts.TryGetValue(id, out var known) && now - known.At < InfoPause) return known.Text;
        var text = ReadInfo(id, player);
        infoTexts[id] = (now, text);
        return text;
    }

    private const string Nothing = "-";
    private static string Whole(long value) => value.ToString("#,0", Spaced);

    // Toujours arrondi en dessous : jamais plus que ce qu'on possède.
    private static string ShortGil(long value, int way)
    {
        if (way == 0 || value < 1000) return Whole(value);
        var (unit, sign) = value >= 1_000_000_000 ? (1_000_000_000L, "Md") : value >= 1_000_000 ? (1_000_000L, "M") : (1000L, "k");
        var tenths = value / (unit / 10);
        return way == 1 && tenths % 10 != 0 ? $"{tenths / 10},{tenths % 10} {sign}" : $"{tenths / 10} {sign}";
    }

    private static string HourOf(DateTime time) => time.ToString("HH:mm", CultureInfo.InvariantCulture);

    private unsafe InfoText ReadInfo(string id, IPlayerCharacter player)
    {
        var items = InventoryManager.Instance();
        switch (id)
        {
            case "durabilite":
            {
                var gear = GearState();
                if (gear.Count == 0) return new("Durabilité", Nothing);
                var low = gear.Min(g => g.Value);
                return new("Durabilité", $"{low} %", Alert: low <= Config.InfoBars.LowGear);
            }
            case "sac":
                if (items == null) return new("Sac", Nothing);
                var free = (int)items->GetEmptySlotsInBag();
                return new("Sac", $"{BagSlots - free} / {BagSlots}", Alert: free <= Config.InfoBars.LowBag);
            case "arsenal":
            {
                var chest = Arsenal();
                return chest.Count == 0 ? new("Arsenal", Nothing) : new("Arsenal", $"{chest.Sum(c => c.Used)} / {chest.Sum(c => c.Size)}", Alert: chest.Any(c => c.Used >= c.Size));
            }
            case "amis":
            {
                var friends = Friends();
                return new("Amis", friends.Count == 0 ? Nothing : $"{friends.Count(f => f.Online)} / {friends.Count}");
            }
            case "chocobo":
            {
                var left = ChocoboLeft();
                return new(string.Empty, left <= 0 ? Nothing : Minutes(left), Alert: left > 0 && left < ChocoboSoon);
            }
            case "gils": return new(string.Empty, items == null ? Nothing : ShortGil(items->GetGil(), Config.InfoBars.GilShort), "gils");
            case "heure": return new(string.Empty, HourOf(DateTime.Now));
            case "eorzea": return new("HE", HourOf(EorzeaNow()));
            case "poetique": return new("Poétique", Tomes(1));
            case "tomes": return new("Tomes", Tomes(2));
            case "tomeslimites": return new("Tomes limités", Tomes(3));
            case "sceaux":
            {
                var company = PlayerState.Instance() == null ? (byte)0 : PlayerState.Instance()->GrandCompany;
                return new("Sceaux", items == null || company == 0 ? Nothing : Whole(items->GetCompanySeals(company)));
            }
            case "mgp": return new("MGP", items == null ? Nothing : Whole(items->GetGoldSaucerCoin()));
            case "ilvl": return new("Niv. d'objet", GearLevel() is var level and > 0 ? level.ToString() : Nothing);
            case "experience":
            {
                var hud = AgentHUD.Instance();
                if (hud == null || hud->ExpNeededExperience == 0 || hud->ExpFlags.HasFlag(AgentHudExpFlag.MaxLevel)) return new("EXP", "niveau max");
                return new("EXP", ExpFill("[pourcent]", new ExpState(string.Empty, hud->ExpLevel, hud->ExpCurrentExperience, hud->ExpNeededExperience, hud->ExpRestedExperience)));
            }
            case "ips": return new("IPS", GameFramework.Instance() == null ? Nothing : $"{GameFramework.Instance()->FrameRate:0}");
            case "coordonnees":
            {
                var spot = player.GetMapCoordinates();
                return new(string.Empty, $"X {spot.X.ToString("0.0", Spaced)}  Y {spot.Y.ToString("0.0", Spaced)}");
            }
            case "zone": return new(string.Empty, ZoneName() is { Length: > 0 } zone ? zone : Nothing);
            // En visite sur un autre monde : la couleur d'alerte.
            case "serveur": return new(string.Empty, player.CurrentWorld.ValueNullable?.Name.ExtractText() is { Length: > 0 } world ? world : Nothing, Alert: player.CurrentWorld.RowId != player.HomeWorld.RowId);
            case "meteo": return new(string.Empty, WeatherManager.Instance() == null ? Nothing : WeatherName(WeatherManager.Instance()->GetCurrentWeather()));
            default: return new(string.Empty, string.Empty);
        }
    }

    private unsafe List<InfoLine> InfoLines(string id, IPlayerCharacter player)
    {
        var lines = new List<InfoLine>();
        var items = InventoryManager.Instance();
        if (items == null) return lines;
        switch (id)
        {
            case "durabilite":
                foreach (var (name, value) in GearState()) lines.Add(new(name, $"{value} %", value <= Config.InfoBars.LowGear));
                break;
            case "sac":
                var free = (int)items->GetEmptySlotsInBag();
                lines.Add(new("Occupé", (BagSlots - free).ToString()));
                lines.Add(new("Libre", free.ToString(), free <= Config.InfoBars.LowBag));
                break;
            case "arsenal":
                foreach (var (name, used, size) in Arsenal()) lines.Add(new(name, $"{used} / {size}", used >= size));
                break;
            case "amis":
                var friends = Friends();
                if (friends.Count == 0) { lines.Add(new("Liste pas encore reçue", "ouvre-la une fois")); break; }
                var here = friends.Where(f => f.Online).OrderBy(f => f.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
                if (here.Count == 0) lines.Add(new("Personne en ligne", string.Empty));
                foreach (var (name, _, place) in here.Take(20)) lines.Add(new(name, place));
                if (here.Count > 20) lines.Add(new("Et encore", (here.Count - 20).ToString()));
                break;
            case "chocobo":
                var ui = UIState.Instance();
                if (ui == null) break;
                ref var bird = ref ui->Buddy.CompanionInfo;
                var left = ChocoboLeft();
                lines.Add(new("Temps restant", left > 0 ? Minutes(left) : "pas invoqué", left > 0 && left < ChocoboSoon));
                if (bird.Rank > 0 && bird.NameString.Length > 0) lines.Add(new(bird.NameString, $"rang {bird.Rank}"));
                if (left > 0 && Plugin.DataManager.GetExcelSheet<BuddyAction>().GetRowOrDefault(bird.ActiveCommand)?.Name.ExtractText() is { Length: > 0 } order) lines.Add(new("Ordre", order));
                lines.Add(new("Légumes de Gysahl", items->GetInventoryItemCount(GysahlGreens).ToString()));
                break;
            case "gils":
                if (Config.InfoBars.GilShort != 0) lines.Add(new("En tout", Whole(items->GetGil())));
                var gain = items->GetGil() - gilStart.Gil;
                lines.Add(new("Depuis la connexion", (gain > 0 ? "+" : string.Empty) + Whole(gain)));
                break;
            case "heure" or "eorzea":
                lines.Add(new("Date", DateTime.Now.ToString("d MMMM yyyy", CultureInfo.GetCultureInfo("fr-FR"))));
                lines.Add(new("Heure locale", HourOf(DateTime.Now)));
                lines.Add(new("Heure du serveur", HourOf(DateTime.UtcNow)));
                lines.Add(new("Heure d'Éorzéa", HourOf(EorzeaNow())));
                break;
            case "poetique" or "tomes" or "tomeslimites":
                foreach (var (kind, item) in TomeItems().OrderBy(t => t.Key))
                    if (Plugin.DataManager.GetExcelSheet<Item>().GetRowOrDefault(item) is { } row) lines.Add(new(row.Name.ExtractText(), Tomes(kind)));
                lines.Add(new("Limités, cette semaine", $"{items->GetWeeklyAcquiredTomestoneCount()} / {InventoryManager.GetLimitedTomestoneWeeklyLimit()}"));
                break;
            case "sceaux":
                var company = PlayerState.Instance() == null ? (byte)0 : PlayerState.Instance()->GrandCompany;
                if (company == 0) break;
                if (Plugin.DataManager.GetExcelSheet<Lumina.Excel.Sheets.GrandCompany>().GetRowOrDefault(company) is { } army) lines.Add(new("Compagnie", army.Name.ExtractText()));
                lines.Add(new("Sceaux", Whole(items->GetCompanySeals(company))));
                break;
            case "ilvl":
                foreach (var (name, level) in GearLevels()) lines.Add(new(name, level.ToString()));
                break;
            case "experience":
                var hud = AgentHUD.Instance();
                if (hud == null || hud->ExpNeededExperience == 0 || hud->ExpFlags.HasFlag(AgentHudExpFlag.MaxLevel)) break;
                lines.Add(new("Actuelle", Whole(hud->ExpCurrentExperience)));
                lines.Add(new("Niveau suivant", Whole(hud->ExpNeededExperience)));
                lines.Add(new("Il manque", Whole(Math.Max(0, (long)hud->ExpNeededExperience - hud->ExpCurrentExperience))));
                if (hud->ExpRestedExperience > 0) lines.Add(new("Bonus de repos", Whole(hud->ExpRestedExperience)));
                break;
            case "zone" or "coordonnees":
                var spot = player.GetMapCoordinates();
                if (Plugin.DataManager.GetExcelSheet<TerritoryType>().GetRowOrDefault(Plugin.ClientState.TerritoryType) is { PlaceNameRegion.ValueNullable: { } region }) lines.Add(new("Région", region.Name.ExtractText()));
                lines.Add(new("Zone", ZoneName()));
                lines.Add(new("Coordonnées", $"X {spot.X.ToString("0.0", Spaced)}  Y {spot.Y.ToString("0.0", Spaced)}"));
                break;
            case "serveur":
                if (player.CurrentWorld.ValueNullable is { } world)
                {
                    lines.Add(new("Monde actuel", world.Name.ExtractText(), player.CurrentWorld.RowId != player.HomeWorld.RowId));
                    if (world.DataCenter.ValueNullable is { } center) lines.Add(new("Centre de données", center.Name.ExtractText()));
                }

                if (player.HomeWorld.ValueNullable is { } home) lines.Add(new("Monde d'origine", home.Name.ExtractText()));
                break;
            case "meteo":
                var sky = WeatherManager.Instance();
                if (sky == null) break;
                lines.Add(new("En ce moment", WeatherName(sky->GetCurrentWeather())));
                // La météo change toutes les 8 heures d'Éorzéa, soit 1400 secondes.
                var next = (DateTimeOffset.UtcNow.ToUnixTimeSeconds() / 1400 + 1) * 1400;
                for (var i = 1; i <= 3; i++, next += 1400)
                    if (WeatherName(sky->GetWeatherForDaytime((ushort)Plugin.ClientState.TerritoryType, i)) is { Length: > 1 } name)
                        lines.Add(new($"À {HourOf(DateTimeOffset.FromUnixTimeSeconds(next).LocalDateTime)}", name));
                break;
        }

        return lines;
    }

    private const int BagSlots = 140;
    private const uint GysahlGreens = 4868;
    private const float ChocoboSoon = 300; // moins de cinq minutes : couleur d'alerte

    // Au-dessus d'une seconde entamée, comme le jeu : « 0:01 » juste avant la fin.
    private static string Minutes(float seconds) => $"{(int)MathF.Ceiling(seconds) / 60}:{(int)MathF.Ceiling(seconds) % 60:00}";

    private static unsafe float ChocoboLeft() => UIState.Instance() == null ? 0 : UIState.Instance()->Buddy.CompanionInfo.TimeLeft;

    private static readonly (InventoryType Type, string Name)[] ArsenalParts =
    {
        (InventoryType.ArmoryMainHand, "Arme"), (InventoryType.ArmoryOffHand, "Main gauche"), (InventoryType.ArmoryHead, "Tête"), (InventoryType.ArmoryBody, "Torse"),
        (InventoryType.ArmoryHands, "Mains"), (InventoryType.ArmoryLegs, "Jambes"), (InventoryType.ArmoryFeets, "Pieds"), (InventoryType.ArmoryEar, "Oreilles"),
        (InventoryType.ArmoryNeck, "Cou"), (InventoryType.ArmoryWrist, "Poignets"), (InventoryType.ArmoryRings, "Bagues"),
    };

    // Sans les cristaux de job : ils ne gênent jamais le rangement.
    private static unsafe List<(string Name, int Used, int Size)> Arsenal()
    {
        var list = new List<(string, int, int)>();
        var items = InventoryManager.Instance();
        if (items == null) return list;
        foreach (var (type, name) in ArsenalParts)
        {
            var part = items->GetInventoryContainer(type);
            if (part == null || !part->IsLoaded) continue;
            var used = 0;
            for (var i = 0; i < part->Size; i++)
                if (part->GetInventorySlot(i) is var item && item != null && item->ItemId != 0) used++;
            list.Add((name, used, (int)part->Size));
        }

        return list;
    }

    // Ce que le jeu sait déjà : rien n'est demandé au serveur. Il met la liste à jour quand on l'ouvre.
    private static unsafe List<(string Name, bool Online, string Place)> Friends()
    {
        var list = new List<(string, bool, string)>();
        var known = InfoProxyFriendList.Instance();
        if (known == null || known->CharData == null) return list;
        foreach (ref readonly var friend in known->CharDataSpan)
        {
            if (friend.ContentId == 0 || friend.WaitingForFriendListApproval) continue;
            var online = friend.State.HasFlag(InfoProxyCommonList.CharacterData.OnlineStatus.Online);
            var place = online ? Plugin.DataManager.GetExcelSheet<TerritoryType>().GetRowOrDefault(friend.Location)?.PlaceName.ValueNullable?.Name.ExtractText() : null;
            list.Add((friend.NameString, online, place is { Length: > 0 } ? place : online ? "En ligne" : string.Empty));
        }

        return list;
    }

    private static unsafe List<(string Name, int Value)> GearState()
    {
        var list = new List<(string, int)>();
        var worn = InventoryManager.Instance() == null ? null : InventoryManager.Instance()->GetInventoryContainer(InventoryType.EquippedItems);
        if (worn == null || !worn->IsLoaded) return list;
        foreach (var (slot, name) in GearSlots)
        {
            var item = worn->GetInventorySlot(slot);
            // 30 000 : neuf. Arrondi vers le bas, comme dans le jeu.
            if (item != null && item->ItemId != 0) list.Add((name, item->Condition / 300));
        }

        return list;
    }

    private static unsafe List<(string Name, int Level)> GearLevels()
    {
        var list = new List<(string, int)>();
        var worn = InventoryManager.Instance() == null ? null : InventoryManager.Instance()->GetInventoryContainer(InventoryType.EquippedItems);
        if (worn == null || !worn->IsLoaded) return list;
        foreach (var (slot, name) in GearSlots)
        {
            var item = worn->GetInventorySlot(slot);
            if (item == null || item->ItemId == 0 || Plugin.DataManager.GetExcelSheet<Item>().GetRowOrDefault(item->ItemId) is not { } row) continue;
            list.Add((name, (int)row.LevelItem.RowId));
        }

        return list;
    }

    // Moyenne des douze emplacements ; une arme à deux mains compte aussi pour la main gauche.
    private static unsafe int GearLevel()
    {
        var levels = GearLevels();
        if (levels.Count == 0) return 0;
        var sum = levels.Sum(l => l.Level);
        var weapon = InventoryManager.Instance()->GetInventoryContainer(InventoryType.EquippedItems)->GetInventorySlot(0);
        if (levels[0].Name == "Arme" && Plugin.DataManager.GetExcelSheet<Item>().GetRowOrDefault(weapon->ItemId) is { EquipSlotCategory.ValueNullable: { OffHand: < 0 } }) sum += levels[0].Level;
        return sum / 12;
    }

    // Mémoquartz en service : 1 poétique, 2 sans limite, 3 limité par semaine. Le jeu les remplace au fil des mises à jour.
    private static Dictionary<uint, uint>? tomeItems;
    private static Dictionary<uint, uint> TomeItems() => tomeItems ??= Plugin.DataManager.GetExcelSheet<TomestonesItem>()
        .Where(t => t.Tomestones.RowId is >= 1 and <= 3).GroupBy(t => t.Tomestones.RowId).ToDictionary(g => g.Key, g => g.Last().Item.RowId);

    private static unsafe string Tomes(uint kind) =>
        InventoryManager.Instance() != null && TomeItems().TryGetValue(kind, out var item) ? Whole(InventoryManager.Instance()->GetTomestoneCount(item)) : Nothing;

    private static unsafe DateTime EorzeaNow() => GameFramework.Instance() == null ? DateTime.UnixEpoch : DateTime.UnixEpoch.AddSeconds(GameFramework.Instance()->ClientTime.EorzeaTime);

    private static string ZoneName() => Plugin.DataManager.GetExcelSheet<TerritoryType>().GetRowOrDefault(Plugin.ClientState.TerritoryType)?.PlaceName.ValueNullable?.Name.ExtractText() ?? string.Empty;

    private static string WeatherName(byte id) => id != 0 && Plugin.DataManager.GetExcelSheet<Weather>().GetRowOrDefault(id)?.Name.ExtractText() is { Length: > 0 } name ? name : Nothing;

    private unsafe void WatchGil()
    {
        if (plugin.CharacterId == 0 || gilStart.Who == plugin.CharacterId) return;
        var items = InventoryManager.Instance();
        var purse = items == null ? null : items->GetInventoryContainer(InventoryType.Currency);
        if (purse != null && purse->IsLoaded) gilStart = (plugin.CharacterId, items->GetGil());
    }
}

public sealed partial class SettingsWindow
{
    private Guid? selectedInfo;

    private void SwitchInfoBars(bool on)
    {
        Config.InfoBars.Enabled = on;
        if (on && Config.InfoBars.Bars.Count == 0) Config.InfoBars.Bars.Add(InfoBar.Create());
    }

    private void DrawInfoPage()
    {
        var all = Config.InfoBars;
        var bar = all.Bars.FirstOrDefault(b => b.Key == selectedInfo) ?? all.Bars.FirstOrDefault();
        string Name(InfoBar b) => $"Barre {all.Bars.IndexOf(b) + 1}";
        Ui.Row("##barreinfo");
        Ui.FromLeft = true;
        if (bar != null)
            Ui.List(Name(bar), () =>
            {
                foreach (var b in all.Bars)
                    if (ImGui.Selectable($"{Name(b)}###{b.Key}", b == bar)) selectedInfo = b.Key;
            }, ImGui.GetFontSize() * 11, "barre");
        if (Ui.PlaceButton("Ajouter"))
        {
            var created = InfoBar.Create();
            later = () => all.Bars.Add(created);
            selectedInfo = created.Key;
        }

        if (bar != null)
        {
            if (DeleteButton()) { later = () => { all.Bars.Remove(bar); Config.Links?.Remove(Overlay.IdOf(bar)); }; selectedInfo = null; }
            if (OnButton(bar.Enabled)) { bar.Enabled = !bar.Enabled; touched = true; }
            if (Ui.PlaceButton("Dupliquer"))
            {
                var copy = Newtonsoft.Json.JsonConvert.DeserializeObject<InfoBar>(Newtonsoft.Json.JsonConvert.SerializeObject(bar))!;
                (copy.Key, copy.Position) = (Guid.NewGuid(), bar.Position - (bar.Column ? new Vector2(40, 0) : new Vector2(0, bar.Height + 6)) * Dalamud.Interface.Utility.ImGuiHelpers.GlobalScale);
                later = () => all.Bars.Add(copy);
                selectedInfo = copy.Key;
            }
        }

        Ui.EndRow();
        if (bar == null) { Ui.Note("Aucune barre d'info."); return; }
        Ui.Gap();
        ImGui.PushID(bar.Key.ToString());
        DrawInfoSettings(all, bar);
        ImGui.PopID();
    }

    private void DrawInfoSettings(InfoBarsConfig all, InfoBar c)
    {
        Ui.Columns();
        Ui.Card("Apparence");
        Tog("Style Frost UI", c.Frost, v => c.Frost = v, "La barre prend l'aspect des fenêtres de Frost UI, ou de ses onglets en pastilles, avec la couleur d'accent du mod.\nRemplace le fond, la texture et la bordure. Éteint, tes réglages reviennent. Le texte garde toujours les siens.");
        Pick("Style", new[] { "D'un bloc", "En cases", "En pastilles" }, (int)c.Style, v => c.Style = (InfoStyle)v);
        Pick("Sens", new[] { "En ligne", "En colonne" }, c.Column ? 1 : 0, v =>
        {
            // Une colonne garde sa propre largeur, même attachée ; « Même largeur » peut se rallumer.
            if (v == 1 && !c.Column) c.MatchWidth = false;
            c.Column = v == 1;
        }, "En colonne : une case sous l'autre.");
        // Réglée par l'élément suivi, sinon à la main.
        // Une barre de boutons prend juste leur largeur.
        if (c.Column)
        {
            if (!plugin.Display.WidthFollows(Overlay.IdOf(c)))
            {
                Pick("Largeur", new[] { "Automatique", "À la main" }, c.ColumnWidth > 0 ? 1 : 0, v => c.ColumnWidth = v == 0 ? 0 : c.ColumnWidth > 0 ? c.ColumnWidth : plugin.Display.ColumnWide(c), "Automatique : la place de la case la plus large.");
                if (c.ColumnWidth > 0) Num("Largeur de la colonne", c.ColumnWidth, 10, 1000, v => c.ColumnWidth = v);
            }
        }
        else if (!plugin.Display.WidthFollows(Overlay.IdOf(c)) && !Overlay.OnlyButtons(c)) Num("Largeur", c.Width, 60, 4000, v => c.Width = v);
        Num(c.Column ? "Hauteur d'une case" : "Hauteur", c.Height, 10, 80, v => c.Height = v);
        AlphaRow(c.Alpha, v => c.Alpha = v);
        if (c.Frost || Ui.Collecting) Tog("Trait de couleur", c.FrostLine, v => c.FrostLine = v, "La couleur d'accent de Frost UI : en haut de la barre, ou à gauche de chaque pastille.");
        if (!c.Frost || Ui.Collecting)
        {
            string Called(int skin) => skin switch { 0 => "Comme le thème", InfoBar.Window => "Comme les fenêtres", InfoBar.Mine => "Ma texture", _ => Looks.NameOf(skin) };
            Ui.Row("Style du fond", "Pour cette barre seulement.\nComme le thème : le style choisi dans Jolie-UI.\nComme les fenêtres : leur encre et leurs bords déchirés.\nMa texture : la texture, la couleur et la bordure d'ici, même avec le thème.");
            Ui.List(Called(c.Skin), () =>
            {
                foreach (var skin in new[] { 0, InfoBar.Window, InfoBar.Mine }) Skin(skin);
                ImGui.Separator();
                foreach (var skin in Looks.Offered) Skin(skin);

                void Skin(int skin)
                {
                    if (ImGui.Selectable(Called(skin), c.Skin == skin)) (c.Skin, touched) = (skin, true);
                }
            }, id: "fondbarre");
            Ui.EndRow();
            var plank = c.Skin == InfoBar.Window;
            if (plank || Ui.Collecting) Tog("Couleur des fenêtres", c.SkinFollows, v => c.SkinFollows = v, "Allumé : leur couleur et leur opacité. Éteint : celles que tu choisis ici.");
            if (!plank || !c.SkinFollows || Ui.Collecting) One("Couleur du fond", c.BackColor, v => c.BackColor = v);
            if (!plank && c.Skin < Looks.Paint || Ui.Collecting) Texture(c.Texture, v => c.Texture = v);
            if (!plank && c.Skin <= 0 || Ui.Collecting) Edge("Bordure", c.Border, v => c.Border = v, c.BorderWidth, 6, v => c.BorderWidth = v, c.BorderColor, v => c.BorderColor = v);
        }

        if (c.Style == InfoStyle.Pills)
        {
            Num("Écart", c.Gap, 0, 60, v => c.Gap = v);
            if (!c.Frost && !(c.Skin == InfoBar.Window && Theme.On) || Ui.Collecting) TogTint("Liseré", c.Line, v => c.Line = v, c.LineColor ?? Theme.Worn, v => c.LineColor = v);
        }

        Ui.EndCard();
        PositionCard(Overlay.IdOf(c));
        Ui.Card("Menu du jeu", "Le menu principal du jeu, avec ses sept boutons. Attaché à la mini-carte, il se pose contre son cadre et prend sa largeur.\nSur « Rien », il reprend la place et la taille de la disposition du jeu.");
        AttachRows(Overlay.MenuId);
        Ui.EndCard();
        Ui.SecondColumn();
        Ui.Card("Quand l'afficher");
        VisibleRow(c.CombatOnly, c.HideInCombat, (a, b) => (c.CombatOnly, c.HideInCombat) = (a, b));
        Tog("Au survol seulement", c.HoverOnly, v => c.HoverOnly = v, "La barre reste cachée et apparaît quand la souris passe à sa place. Toujours visible quand le plugin est déverrouillé.");
        Ui.EndCard();
        Ui.Card("Textes");
        TextRow("Texte", null, null, c.Text, c.TextAlign, v => c.TextAlign = v);
        One("Couleur des valeurs", c.ValueColor ?? Theme.Worn, v => c.ValueColor = v);
        Ui.EndCard();
        Ui.Card("Infos et boutons", "Choisis ce que montre chaque case, de gauche à droite (ou de haut en bas) : une info, un bouton de la mini-carte ou un menu du jeu.");
        Num("Nombre de cases", c.Slots.Count, 1, 40, v =>
        {
            while (c.Slots.Count > v) c.Slots.RemoveAt(c.Slots.Count - 1);
            // Case de plus : la première info pas encore montrée.
            while (c.Slots.Count < v) c.Slots.Add(Overlay.Infos.Select(i => i.Id).FirstOrDefault(i => !c.Slots.Contains(i)) ?? Overlay.Infos[0].Id);
        });
        Ui.Row("Toutes les cases", "Icône, nom ou les deux, pour toutes les cases d'un coup. Chaque case a ensuite son propre choix. La valeur d'une info s'écrit toujours.");
        var shown = c.Slots.Select(c.LookOf).Distinct().ToList();
        LookList(shown.Count == 1 ? shown[0].ToString() : string.Empty, v =>
        {
            (c.Buttons, c.InfoLook) = (v, v);
            c.Looks.Clear();
        }, "toutes");
        Ui.EndRow();
        (int, int)? edit = null;
        for (var i = 0; i < c.Slots.Count; i++)
        {
            var at = i;
            ImGui.PushID(at);
            Ui.Row($"Case {at + 1}");
            if (Ui.Order(false) is { } move) edit = (at, move);
            LookList(c.LookOf(c.Slots[at]).ToString(), v => c.Looks[c.Slots[at]] = v, "aspect");
            var chosen = Overlay.ButtonOf(c.Slots[at]);
            Ui.List(chosen.Id == null ? Overlay.InfoName(c.Slots[at]) : $"Bouton {chosen.Name}{(plugin.Display.ButtonHere(chosen) ? string.Empty : " (absent)")}", () =>
            {
                ImGui.TextColored(Ui.Gold, "Infos");
                foreach (var (id, name) in Overlay.Infos) Choice(id, name);
                ImGui.TextColored(Ui.Gold, "Boutons");
                foreach (var b in Overlay.InfoButtons.Where(b => !b.Mirror && b.Menu == 0 && plugin.Display.ButtonHere(b))) Choice(b.Id, b.Name);
                ImGui.TextColored(Ui.Gold, "Menus du jeu");
                foreach (var b in Overlay.InfoButtons.Where(b => b.Menu != 0)) Choice(b.Id, b.Name);
                ImGui.TextColored(Ui.Gold, "Objets-clefs");
                foreach (var b in Overlay.KeyItems()) Choice(b.Id, b.Name);
                if (!Overlay.MirrorHere) return;
                ImGui.TextColored(Ui.Gold, "Jolie-Miroir");
                foreach (var b in Overlay.InfoButtons.Where(b => b.Mirror)) Choice(b.Id, b.Name);

                void Choice(string id, string name)
                {
                    if (ImGui.Selectable($"{name}###{id}", id == c.Slots[at])) { c.Slots[at] = id; touched = true; }
                }
            });
            Ui.EndRow();
            ImGui.PopID();
        }

        Reorder(c.Slots, edit);
        if (c.Slots.Any(id => c.LookOf(id) != ButtonLook.Name) || Ui.Collecting)
            Num("Taille des icônes", c.IconShare, 50, 200, v => c.IconShare = v, "Par rapport à la hauteur de la barre. Au-delà de 100 %, les icônes dépassent de la barre.", "%d %%");
        if (c.Slots.Contains("gils") || Ui.Collecting)
            Pick("Écriture des gils", new[] { "12 345 678", "12,3 M", "12 M" }, all.GilShort, v => all.GilShort = v, "k : milliers, M : millions, Md : milliards.\nVaut pour toutes les barres d'info. Le montant exact reste visible au survol.");
        Tog("Cliquer pour ouvrir", c.Clicks, v => c.Clicks = v, "Un clic sur une case ouvre sa fenêtre du jeu : inventaire, devises, carte, réparation... Quand le plugin est verrouillé.");
        Tog("Détail au survol", c.Details, v => c.Details = v, "Par exemple la durabilité de chaque pièce. Quand le plugin est verrouillé.");
        Ui.EndCard();
        Ui.Card("Alertes", "La valeur change de couleur. Ces deux seuils servent à toutes les barres d'info.");
        One("Couleur", c.AlertColor, v => c.AlertColor = v);
        Num("Durabilité sous", all.LowGear, 0, 100, v => all.LowGear = v, format: "%d %%");
        Num("Places libres sous", all.LowBag, 0, 100, v => all.LowBag = v);
        Ui.EndCard();
        Ui.Join();
    }

    private static readonly (ButtonLook Look, string Name)[] LookNames = { (ButtonLook.Both, "Icône et nom"), (ButtonLook.Icon, "Icône"), (ButtonLook.Name, "Nom") };

    // current vide : les cases n'ont pas toutes le même choix.
    private void LookList(string current, Action<ButtonLook> set, string id) =>
        Ui.List(LookNames.FirstOrDefault(l => l.Look.ToString() == current).Name ?? "Selon la case", () =>
        {
            foreach (var (look, name) in LookNames)
                if (ImGui.Selectable(name, look.ToString() == current)) { set(look); touched = true; }
        }, ImGui.GetFontSize() * 8, id);
}
