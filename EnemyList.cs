using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Game.ClientState.Objects.Types;
using Dalamud.Interface.Textures;
using Dalamud.Interface.Utility;
using FFXIVClientStructs.FFXIV.Client.Game.UI;
using FFXIVClientStructs.FFXIV.Client.UI.Arrays;

namespace JolieAuras;

// Liste d'inimitié : tous les ennemis en combat avec moi. Chaque ligne est un cadre, comme ceux du groupe.
public sealed class EnemyListConfig : UnitFrameConfig
{
    public EnemyListConfig()
    {
        Position = new Vector2(-1); // placée au premier affichage, selon l'écran
        (Width, Height, ShowLevel, ShowJob) = (200, 20, false, false);
        Color = new Vector4(0.626f, 0f, 0f, 1f);
        BackColor = new Vector4(0.128f, 0.124f, 0.124f, 1f);
        (TargetBorder, TargetBorderWidth) = (true, 1);
        (NameAlign, Name) = (Align.End, new CdText { Font = Fonts.Expressway, Points = 16, X = -6 });
        (HealthAlign, HealthTag, Health) = (Align.Start, "[pourcent]", new CdText { Font = Fonts.Expressway, Points = 16, X = 8 });
        (ShowCastIcon, CastHeight, CastGap) = (false, 8, 0);
        CastColor = new Vector4(0f, 0.635f, 0.988f, 1f);
        InterruptColor = new Vector4(1f, 0.341f, 0.443f, 1f);
        (CastNameAlign, Cast) = (Align.Center, new CdText { Font = Fonts.Expressway, Points = 14 });
        ShowCastTime = false;
        Buffs = new FrameEffects { Show = false, Apart = true, Place = FramePlace.Right, X = 16, Border = true };
        Debuffs = new FrameEffects { Apart = true, Place = FramePlace.Left, X = -14, Size = 24, Gap = 2, Max = 4, HidePermanent = false, Border = true, Time = new CdText { Font = Fonts.Expressway, Points = 15 } };
    }

    public int Gap { get; set; } = 22;
    public bool Upward { get; set; }
    // Icône du jeu : carré rouge quand l'ennemi m'attaque, puis orange, jaune et vert.
    public bool ShowThreat { get; set; } = true;
    public int ThreatSize { get; set; } = 24;
    public int ThreatX { get; set; }
    public int ThreatY { get; set; }
    // Lettre de la liste du jeu, remplacée par le signe posé sur l'ennemi.
    public bool ShowLetter { get; set; } = true;
    public CdText Letter { get; set; } = new() { Font = Fonts.Expressway, Points = 18 };
    public Align LetterAlign { get; set; } = Align.End;
    public bool ShowSign { get; set; } = true;
    public int SignSize { get; set; } = 30;
}

public sealed partial class Overlay
{
    private Vector2? enemyDrag;

    // Ordre de la liste du jeu, pour que les lettres soient les mêmes ; à défaut, celui de l'inimitié.
    private unsafe List<FrameUnit> ReadEnemies(EnemyListConfig config, IBattleChara player)
    {
        var units = new List<FrameUnit>();
        if (!Config.Locked)
        {
            var threat = new[] { 100, 80, 55, 10 };
            for (var i = 0; i < threat.Length; i++)
            {
                var sample = SampleUnit(config, player, i, 0, true);
                (sample.Name, sample.Hp, sample.Threat, sample.Letter, sample.Sign) = ($"Ennemi {i + 1}", MathF.Round(sample.MaxHp * (1 - i * 0.22f)), threat[i], ((char)('A' + i)).ToString(), i == 1 ? 61201u : 0);
                if (i > 0) sample.Cast = null;
                if (i > 1) { sample.Buffs.Clear(); sample.Debuffs.Clear(); }
                units.Add(sample);
            }

            return units;
        }

        var state = UIState.Instance();
        if (state == null) return units;
        var hated = new Dictionary<uint, (int Threat, string Name)>();
        var order = new List<uint>();
        for (var i = 0; i < Math.Min(state->Hater.HaterCount, state->Hater.Haters.Length); i++)
        {
            ref var one = ref state->Hater.Haters[i];
            if (one.EntityId is 0 or 0xE0000000 || !hated.TryAdd(one.EntityId, (one.Enmity, one.NameString))) continue;
            order.Add(one.EntityId);
        }

        var life = new Dictionary<uint, float>();
        var list = EnemyListNumberArray.Instance();
        if (list != null)
        {
            var known = new List<uint>();
            for (var i = 0; i < Math.Min(list->EnemyCount, list->Enemies.Length); i++)
            {
                var id = (uint)list->Enemies[i].EntityId;
                if (id is 0 or 0xE0000000 || known.Contains(id)) continue;
                known.Add(id);
                life[id] = list->Enemies[i].RemainingHPPercent;
            }

            // Une liste du jeu éteinte garde d'anciens ennemis : elle ne compte que si elle parle bien de ce combat.
            if (known.Count > 0 && (order.Count == 0 ? known.All(id => Plugin.Objects.SearchByEntityId(id) is IBattleNpc { IsDead: false } there && there.StatusFlags.HasFlag(Dalamud.Game.ClientState.Objects.Enums.StatusFlags.InCombat)) : known.Any(order.Contains)))
                order = known;
        }

        foreach (var id in order.Take(8))
        {
            FrameUnit unit;
            if (Plugin.Objects.SearchByEntityId(id) is { } there && there.Address != nint.Zero) unit = ReadUnit(config, there, player, null);
            else
            {
                // Trop loin pour être chargé : ce que la liste du jeu en dit.
                if (!hated.TryGetValue(id, out var far) || far.Name.Length == 0) continue;
                unit = new FrameUnit { Index = -1, Name = far.Name, Hostile = true, Far = true, Hp = life.GetValueOrDefault(id, 100), MaxHp = 100 };
                ColorFar(config, unit);
            }

            unit.Letter = ((char)('A' + units.Count)).ToString();
            unit.Threat = hated.TryGetValue(id, out var known) ? known.Threat : unit.Object is IBattleChara npc && npc.TargetObjectId == player.GameObjectId ? 100 : 0;
            unit.Sign = unit.Object == null ? 0 : SignOf(unit.Object.GameObjectId);
            units.Add(unit);
        }

        return units;
    }

    // Signe posé sur quelqu'un : attaquer, entraver, ignorer, carré...
    private static unsafe uint SignOf(ulong id)
    {
        var marks = MarkingController.Instance();
        if (marks == null || id == 0) return 0;
        for (var i = 0; i < marks->Markers.Length; i++)
            if ((ulong)marks->Markers[i] == id && Plugin.DataManager.GetExcelSheet<Lumina.Excel.Sheets.Marker>().TryGetRow((uint)i + 1, out var row)) return (uint)row.Icon;
        return 0;
    }

    private static List<(Vector2 Pos, Vector2 Size)> EnemySpots(EnemyListConfig config, int count)
    {
        var scale = ImGuiHelpers.GlobalScale;
        var size = new Vector2(MathF.Round(config.Width * scale), MathF.Round(config.Height * scale));
        var step = MathF.Round(size.Y + config.Gap * scale) * (config.Upward ? -1 : 1);
        var from = new Vector2(Snap(config.Position.X), Snap(config.Position.Y));
        return Enumerable.Range(0, count).Select(i => (from + new Vector2(0, i * step), size)).ToList();
    }

    private void DrawEnemyList(IBattleChara player, List<(Vector2 Min, Vector2 Max)> covers, ref nint hovered)
    {
        var config = Config.EnemyList;
        if (!config.Enabled || !FrameWanted(config) || (Config.Locked && Plugin.ClientState.IsPvP)) return;
        var viewport = ImGui.GetMainViewport();
        if (config.Position == new Vector2(-1))
        {
            // Première fois : à la place de celle de DelvUI, sinon à droite du milieu.
            var size = new Vector2(config.Width, config.Height) * ImGuiHelpers.GlobalScale;
            config.Position = (DelvAnchors.Origin("Enemy List/General.json", viewport.Size) ?? viewport.Size / 2 + new Vector2(535, -330)) - size / 2;
            plugin.Save();
        }

        var units = ReadEnemies(config, player);
        if (units.Count == 0) return;
        var spots = EnemySpots(config, units.Count);
        DrawFrameList("inimitie", config, units, spots, covers, ref hovered);
        if (Config.Locked) return;
        var low = new Vector2(spots[0].Pos.X, spots.Min(s => s.Pos.Y));
        var high = new Vector2(spots[0].Pos.X + spots[0].Size.X, spots.Max(s => s.Pos.Y + s.Size.Y));
        var place = config.Position;
        DragModule("inimitie", viewport.Pos + low, high - low, low, ref enemyDrag, p => config.Position = place + p - low);
        DragEffects("inimitie", config, units[0], spots[0].Pos, spots[0].Size);
    }

    // Par-dessus la ligne : inimitié au bord gauche, lettre ou signe au bord droit.
    private void DrawEnemyMarks(EnemyListConfig config, FrameUnit unit, Vector2 min, Vector2 size, float scale)
    {
        var draw = ImGui.GetWindowDrawList();
        if (config.ShowThreat)
        {
            // Rouge : c'est moi qu'il attaque. En dessous : de moins en moins près de la prendre.
            var level = unit.Threat >= 100 ? 3 : unit.Threat >= 75 ? 2 : unit.Threat >= 50 ? 1 : 0;
            var side = MathF.Round(config.ThreatSize * scale);
            var at = min + new Vector2(Snap(config.ThreatX * scale - side / 2), Snap((size.Y - side) / 2 + config.ThreatY * scale));
            // Place des quatre icônes dans l'image du jeu (256 x 336).
            draw.AddImage(Plugin.Textures.GetFromGame("ui/uld/EnemyList_hr1.tex").GetWrapOrEmpty().Handle, at, at + new Vector2(side),
                new Vector2(level * 48 / 256f, 160 / 336f), new Vector2((level + 1) * 48 / 256f, 208 / 336f), ImGui.GetColorU32(Vector4.One));
        }

        if (config.ShowSign && unit.Sign != 0)
        {
            var side = MathF.Round(config.SignSize * scale);
            var at = min + new Vector2(size.X - Snap(side / 2) + Snap(config.Letter.X), Snap((size.Y - side) / 2) + Snap(config.Letter.Y));
            draw.AddImage(Plugin.Textures.GetFromGameIcon(new GameIconLookup(unit.Sign)).GetWrapOrEmpty().Handle, at, at + new Vector2(side), Vector2.Zero, Vector2.One, ImGui.GetColorU32(Vector4.One));
        }
        // Au milieu du bord choisi : le droit au départ.
        else if (config.ShowLetter) PlateText(config.Letter, unit.Letter, min with { X = min.X + config.LetterAlign switch { Align.Start => 0, Align.Center => size.X / 2, _ => size.X } - 20 * scale }, new Vector2(40 * scale, size.Y), 0, Align.Center, 1, config.Letter.Color);
    }
}

public sealed partial class SettingsWindow
{
    private static readonly string[] EnemyTabs = { "Liste", "Couleurs", "Textes", "Effets", "Incantation" };

    private void DrawEnemyPage(int tab)
    {
        var c = Config.EnemyList;
        if (tab > 2) { DrawFramePage(c, tab); return; }
        Ui.Columns();
        if (tab == 0)
        {
            Ui.Card("Apparence", "Clic gauche : cibler. Clic droit : menu.");
            Num("Largeur", c.Width, 40, 800, v => c.Width = v);
            Num("Hauteur", c.Height, 4, 200, v => c.Height = v);
            Num("Écart", c.Gap, 0, 200, v => c.Gap = v, "Entre deux ennemis. L'incantation se met dedans.");
            Seg("S'étend vers", new[] { "Le bas", "Le haut" }, c.Upward ? 1 : 0, v => c.Upward = v == 1);
            Num("Opacité", c.Alpha, 10, 100, v => c.Alpha = v, format: "%d %%");
            Texture(c.Texture, v => c.Texture = v);
            Edge("Bordure", c.Border, v => c.Border = v, c.BorderWidth, 6, v => c.BorderWidth = v, c.BorderColor, v => c.BorderColor = v);
            Edge("Bordure de ma cible", c.TargetBorder, v => c.TargetBorder = v, c.TargetBorderWidth, 8, v => c.TargetBorderWidth = v, c.TargetBorderColor, v => c.TargetBorderColor = v);
            Ui.EndCard();
            PositionCard("inimitie");
            Ui.SecondColumn();
            Ui.Card("Quand l'afficher");
            VisibleRow(c.CombatOnly, c.CalmOnly, (a, b) => (c.CombatOnly, c.CalmOnly) = (a, b));
            Tog("Cacher celle du jeu", c.HideGame, v => c.HideGame = v);
            Ui.EndCard();
            if (TogCard("Icône d'inimitié", c.ShowThreat, v => c.ShowThreat = v, "Carré rouge : l'ennemi t'attaque.\nTriangle orange : ton inimitié dépasse 75 %.\nTriangle jaune : elle dépasse 50 %.\nRond vert : en dessous."))
            {
                Num("Taille", c.ThreatSize, 8, 100, v => c.ThreatSize = v);
                Num("Décalage X", c.ThreatX, -300, 300, v => c.ThreatX = v);
                Num("Décalage Y", -c.ThreatY, -300, 300, v => c.ThreatY = -v);
            }

            Ui.EndCard();
            if (TogCard("Signes", c.ShowSign, v => c.ShowSign = v, "Attaquer, entraver, ignorer... À la place de la lettre."))
                Num("Taille", c.SignSize, 10, 100, v => c.SignSize = v);
            Ui.EndCard();
        }
        else if (tab == 1)
        {
            Ui.Card("Couleurs");
            One("Barre de vie", c.Color, v => c.Color = v);
            Ui.EndCard();
            Ui.SecondColumn();
            Ui.Card("Autres couleurs");
            One("Fond", c.BackColor, v => c.BackColor = v);
            Ui.EndCard();
        }
        else
        {
            Ui.Card("Textes");
            TagText("Nom", c.ShowName, v => c.ShowName = v, TextTags.Names, c.NameShown, v => c.NameTag = v, c.Name, c.NameAlign, v => c.NameAlign = v);
            TagText("Points de vie", c.ShowHealth, v => c.ShowHealth = v, TextTags.Life, c.HealthShown, v => c.HealthTag = v, c.Health, c.HealthAlign, v => c.HealthAlign = v);
            TextRow("Lettre", c.ShowLetter, v => c.ShowLetter = v, c.Letter, c.LetterAlign, v => c.LetterAlign = v, "La même que dans la liste du jeu.");
            Ui.EndCard();
        }

        Ui.Join();
        if (tab == 1) DrawFrameConditions(c);
        if (tab == 2) ExtraTexts(c.Texts ??= new List<FrameText>());
    }
}
