using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Game.ClientState.Conditions;
using Dalamud.Game.ClientState.Objects.Enums;
using Dalamud.Game.ClientState.Objects.Types;
using Dalamud.Interface.Utility;
using Lumina.Excel.Sheets;
using ActionManager = FFXIVClientStructs.FFXIV.Client.Game.ActionManager;
using GameObjectStruct = FFXIVClientStructs.FFXIV.Client.Game.Object.GameObject;

namespace JolieAuras;

// Barre de vie des boss, façon Dark Souls : grande barre ornée, vie perdue en jaune avant de fondre, derniers dégâts en chiffres.
public enum BossStyle { Classic, Crown, Thread }

public sealed class BossLifeConfig
{
    public bool Enabled { get; set; }
    public BossStyle Style { get; set; } = BossStyle.Thread;
    public bool HidePlate { get; set; } = true; // la nameplate du boss, tant que sa barre est là
    // Nulle : placée au premier affichage.
    public Vector2? Position { get; set; }
    public int Width { get; set; } = 1000;
    public int Height { get; set; } = 25;
    public int Alpha { get; set; } = 100;
    public int Most { get; set; } = 3;     // barres affichées en même temps
    public int Step { get; set; } = 40;    // d'une barre à l'autre

    public string Texture { get; set; } = string.Empty;
    public bool Relief { get; set; } = true; // plus clair en haut, plus sombre en bas ; sans texture seulement
    public Vector4 Color { get; set; } = new(0.62f, 0.13f, 0.1f, 1f);
    public bool ShowTrail { get; set; } = true;
    public Vector4 TrailColor { get; set; } = new(0.84f, 0.68f, 0.27f, 1f);
    public Vector4 BackColor { get; set; } = new(0.05f, 0.04f, 0.035f, 0.87f);

    public bool Border { get; set; } = true;
    public int BorderWidth { get; set; } = 1;
    public Vector4 BorderColor { get; set; } = new(0, 0, 0, 1);

    public bool Frame { get; set; } = true;
    public Vector4 FrameColor { get; set; } = new(0.78f, 0.66f, 0.4f, 1f);
    public bool Tips { get; set; } = true;
    public int TipSize { get; set; } = 100;
    public Vector4 GemColor { get; set; } = new(0.62f, 0.12f, 0.09f, 1f);

    public bool ShowName { get; set; } = true;
    public string NameTag { get; set; } = "[nom]";
    public Align NameAlign { get; set; } = Align.Center;
    public CdText Name { get; set; } = new() { Font = Fonts.Expressway, Points = 32, Y = -28, Color = new Vector4(0.97f, 0.94f, 0.86f, 1f) };
    public bool ShowLeft { get; set; } = true;
    public string LeftTag { get; set; } = "[pourcent:precis]";
    public Align LeftAlign { get; set; } = Align.Start;
    public CdText Left { get; set; } = new() { Font = Fonts.Expressway, Points = 22, Y = 16 };
    public bool ShowRight { get; set; } = true;
    public string RightTag { get; set; } = "[degats]";
    public Align RightAlign { get; set; } = Align.End;
    public CdText Right { get; set; } = new() { Font = Fonts.Expressway, Points = 22, Y = 16 };

    public bool ShowCast { get; set; } = true;
    public int CastWidth { get; set; } = 775;
    public int CastHeight { get; set; } = 35;
    public int CastY { get; set; } = -32;   // sous la barre de vie
    public string CastTexture { get; set; } = string.Empty;
    public Vector4 CastColor { get; set; } = new(0.56f, 0.56f, 0.6f, 1f);
    public Vector4 InterruptColor { get; set; } = new(0.88f, 0.66f, 0.18f, 1f);
    public bool CastBorder { get; set; } = true;
    public int CastBorderWidth { get; set; } = 1;
    public Vector4 CastBorderColor { get; set; } = new(0, 0, 0, 1);
    public bool ShowCastName { get; set; } = true;
    public string CastNameTag { get; set; } = "[sort]";
    public Align CastNameAlign { get; set; } = Align.Start;
    public CdText CastName { get; set; } = new() { Font = Fonts.Expressway, Points = 22, Y = 40 };
    public bool ShowCastTime { get; set; } = true;
    public string CastTimeTag { get; set; } = "[temps]";
    public Align CastTimeAlign { get; set; } = Align.End;
    public CdText CastTime { get; set; } = new() { Font = Fonts.Expressway, Points = 22, Y = 40 };

    // Barre de puissance : la jauge de mission du jeu, toujours en Fil d'or.
    public bool Power { get; set; } = true;
    public bool PowerHideGame { get; set; } = true;
    public bool PowerAbove { get; set; } // au-dessus du nom ; sinon sous l'incantation
    public int PowerWidth { get; set; } = 600;
    public int PowerHeight { get; set; } = 25;
    public int PowerY { get; set; }
    public string PowerTexture { get; set; } = string.Empty;
    public Vector4 PowerColor { get; set; } = new(0.5f, 0.33f, 0.86f, 1f);
    public bool ShowPowerName { get; set; } = true;
    public string PowerNameTag { get; set; } = "[nom]";
    public Align PowerNameAlign { get; set; } = Align.Start;
    public CdText PowerName { get; set; } = new() { Font = Fonts.Expressway, Points = 20, Y = -17 };
    public bool ShowPowerValue { get; set; } = true;
    public string PowerValueTag { get; set; } = "[valeur]";
    public Align PowerValueAlign { get; set; } = Align.End;
    public CdText PowerValue { get; set; } = new() { Font = Fonts.Expressway, Points = 20, Y = -17 };

    // Mesures conseillées : très fin et serré pour le Fil d'or, plus haut pour les autres.
    private sealed record Layout(int Height, int Step, int TextY, int CastWidth, int CastHeight, int CastY, int CastPoints, int CastTextY);
    private static Layout Advised(BossStyle style) => style == BossStyle.Thread ? new(25, 40, 16, 775, 35, -32, 22, 40) : new(16, 90, 26, 400, 18, 13, 17, 0);

    // Même cadre, mais chaque texte à sa place de départ : la barre de puissance se règle dessus, sans suivre un texte qu'on déplace.
    internal BossLifeConfig AtRest()
    {
        var rest = new BossLifeConfig
        {
            Style = Style, Tips = Tips, ShowName = ShowName, NameAlign = NameAlign, ShowLeft = ShowLeft, ShowRight = ShowRight,
            ShowCast = ShowCast, CastHeight = CastHeight, CastY = CastY, ShowCastName = ShowCastName, ShowCastTime = ShowCastTime,
        };
        var (text, points, cast) = (Advised(Style).TextY, Advised(Style).CastPoints, Advised(Style).CastTextY);
        (rest.Left.Y, rest.Right.Y, rest.CastName.Points, rest.CastTime.Points, rest.CastName.Y, rest.CastTime.Y) = (text, text, points, points, cast, cast);
        return rest;
    }

    // Change de style. Les mesures suivent seulement si personne n'y a touché.
    public void Wear(BossStyle style)
    {
        var mine = new Layout(Height, Step, Left.Y, CastWidth, CastHeight, CastY, CastName.Points, CastName.Y);
        var kept = mine == Advised(Style) && Right.Y == Left.Y && CastTime.Points == CastName.Points && CastTime.Y == CastName.Y;
        Style = style;
        if (!kept) return;
        (Height, Step, var text, CastWidth, CastHeight, CastY, var points, var cast) = Advised(style);
        (Left.Y, Right.Y, CastName.Points, CastTime.Points, CastName.Y, CastTime.Y) = (text, text, points, points, cast, cast);
    }
}

public sealed partial class Overlay
{
    internal static readonly (string Label, string Tag)[] BossTags = TextTags.Life.Prepend(("Derniers dégâts", "[degats]")).Concat(TextTags.Names).ToArray();
    internal const string BossTagHelp = "[degats] : vie que le boss vient de perdre.\n" + TextTags.Help;

    private const double Leaving = 1; // secondes pour s'effacer

    private sealed class BossSeen
    {
        public IBattleNpc? Object;
        public ulong Id;
        public string Name = string.Empty;
        public int Level;
        public float Hp, MaxHp, Shield, Distance;
        public (string Name, uint Icon, float Now, float Total, bool Interruptible)? Cast;
        public bool Attackable, Boss, Fought;
        public double AttackAt = -10, Since, Seen, ShownAt = -10;
        // Vie perdue encore en jaune, et derniers dégâts.
        public float Trail = -1, Lost;
        public double HoldTo, LostFrom = -10, LostAt = -10;
    }

    private readonly Dictionary<ulong, BossSeen> bosses = new();
    private uint bossesZone;
    private readonly BossPhase arena = new(); // arène fermée ou défi ; à part du Journal, qui peut être coupé
    private Vector2? bossLifeDrag;
    // Boss dont la barre est à l'écran, et instant du dernier dessin : leur nameplate se cache, la nôtre comme celle du jeu.
    private readonly HashSet<nint> barred = new();
    private double barredAt = -10;

    private bool Barred(nint address) => barred.Count > 0 && ImGui.GetTime() - barredAt < 0.3 && barred.Contains(address);

    private static Vector2 BossLifeSize(BossLifeConfig c) => new(MathF.Round(c.Width * ImGuiHelpers.GlobalScale), MathF.Max(2, MathF.Round(c.Height * ImGuiHelpers.GlobalScale)));

    private void DrawBossLife(IBattleChara player, List<(Vector2 Min, Vector2 Max)> covers)
    {
        var c = Config.BossLife;
        arena.Update();
        barred.Clear();
        if (!c.Enabled) { bosses.Clear(); return; }
        var time = ImGui.GetTime();
        var viewport = ImGui.GetMainViewport();
        var size = BossLifeSize(c);
        if (c.Position is not { } place)
        {
            c.Position = place = new Vector2((viewport.Size.X - size.X) / 2, MathF.Round(viewport.Size.Y * 0.16f));
            plugin.Save();
        }

        var list = ReadBosses(c, player, time);
        // Déverrouillé : un exemple.
        if (list.Count == 0 && !Config.Locked) list.Add(new BossSeen
        {
            Id = 1, Name = "Ozma, le Calice noir", Level = 100, Hp = 14_227_200, MaxHp = 22_800_000, Trail = 0.69f, Lost = 48_213, HoldTo = time + 9, LostAt = time, LostFrom = time, Since = time - 9, ShownAt = time,
            Cast = ("Trou noir", 0, 2.6f, 4.7f, false),
        });
        if (list.Count == 0) return;

        var at = viewport.Pos + new Vector2(Snap(place.X), Snap(place.Y));
        ImGuiHelpers.ForceNextWindowMainViewport();
        ImGui.SetNextWindowPos(viewport.Pos, ImGuiCond.Always);
        ImGui.SetNextWindowSize(viewport.Size, ImGuiCond.Always);
        ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, Vector2.Zero);
        if (ImGui.Begin("##joliebarreboss", ImGuiWindowFlags.NoDecoration | ImGuiWindowFlags.NoBackground | ImGuiWindowFlags.NoInputs | ImGuiWindowFlags.NoSavedSettings | ImGuiWindowFlags.NoFocusOnAppearing | ImGuiWindowFlags.NoNav | ImGuiWindowFlags.NoMove | ImGuiWindowFlags.NoBringToFrontOnFocus))
        {
            var row = 0;
            // La couronne et le nom au-dessus d'elle prennent plus de place.
            var room = CrownLift(c, size.Y, ImGuiHelpers.GlobalScale) + CrownDrop(c, ImGuiHelpers.GlobalScale);
            // Vers le milieu de l'écran, pour ne jamais en sortir.
            var way = place.Y + size.Y / 2 < viewport.Size.Y / 2 ? -1 : 1;
            foreach (var boss in list)
            {
                // La première à sa place, les suivantes au-dessus, ou en dessous si elle est en haut de l'écran.
                var min = at - new Vector2(0, way * Snap(row++ * (c.Step * ImGuiHelpers.GlobalScale + room)));
                if (covers.Any(o => min.X < o.Max.X && min.X + size.X > o.Min.X && min.Y < o.Max.Y && min.Y + size.Y > o.Min.Y)) continue;
                var alpha = MathF.Min((float)Math.Clamp((time - boss.Since) / 0.5, 0, 1), 1 - (float)Math.Clamp((time - boss.ShownAt) / Leaving, 0, 1));
                ImGui.PushStyleVar(ImGuiStyleVar.Alpha, MathF.Max(0.01f, alpha * Math.Clamp(c.Alpha, 10, 100) / 100f));
                DrawBossBar(c, boss, min, size, time);
                if (c.HidePlate && boss.Object is { } shown) { barred.Add(shown.Address); barredAt = time; }
                ImGui.PopStyleVar();
            }

            // Une seule pour tous les boss : au-dessus de la barre la plus haute, ou sous la plus basse.
            var far = at.Y - way * Snap((list.Count - 1) * (c.Step * ImGuiHelpers.GlobalScale + room));
            var (top, low) = (MathF.Min(at.Y, far), MathF.Max(at.Y, far));
            if (!covers.Any(o => at.X < o.Max.X && at.X + size.X > o.Min.X && top < o.Max.Y && low + size.Y > o.Min.Y))
            {
                ImGui.PushStyleVar(ImGuiStyleVar.Alpha, Math.Clamp(c.Alpha, 10, 100) / 100f);
                DrawBossGauge(c, list[0].Id == 1, at.X, top, low, size);
                ImGui.PopStyleVar();
            }
        }

        ImGui.End();
        ImGui.PopStyleVar();
        if (!Config.Locked) DragModule("barreboss", at, size, place, ref bossLifeDrag, p => c.Position = p);
    }

    // Seulement en instance (donjon, défi, raid, combat de quête), et seulement les boss.
    private unsafe List<BossSeen> ReadBosses(BossLifeConfig c, IBattleChara player, double time)
    {
        uint zone = Plugin.ClientState.TerritoryType;
        if (zone != bossesZone) { bossesZone = zone; bosses.Clear(); }
        var flags = Plugin.Condition;
        var duty = flags[ConditionFlag.BoundByDuty] || flags[ConditionFlag.BoundByDuty56] || flags[ConditionFlag.BoundByDuty95];
        var fighting = duty && !Plugin.ClientState.IsPvP && flags[ConditionFlag.InCombat];
        if (fighting)
        {
            var sheet = Plugin.DataManager.GetExcelSheet<BNpcBase>();
            foreach (var thing in Plugin.Objects)
            {
                if (thing is not IBattleNpc npc || npc.BattleNpcKind != BattleNpcSubKind.Combatant || npc.Address == nint.Zero || npc.MaxHp == 0) continue;
                if (!bosses.TryGetValue(npc.GameObjectId, out var boss))
                    bosses[npc.GameObjectId] = boss = new BossSeen { Id = npc.GameObjectId, Boss = sheet.TryGetRow(npc.BaseId, out var row) && row.Rank is 2 or 6 };
                boss.Seen = time;
                boss.Object = npc;
                if (time - boss.AttackAt > 1)
                {
                    boss.AttackAt = time;
                    boss.Attackable = ActionManager.CanUseActionOnTarget(7, (GameObjectStruct*)npc.Address);
                }

                // Il s'est battu au moins une fois : ses doubles invisibles ne comptent pas.
                if (boss.Attackable && npc.IsTargetable && npc.StatusFlags.HasFlag(StatusFlags.InCombat)) boss.Fought = true;
                if (boss.Fought) Follow(c, boss, npc, player, time);
            }
        }

        // Parti : on ne lit plus rien de lui, sa barre s'efface avec ce qu'on savait.
        foreach (var boss in bosses.Values) if (boss.Seen != time) boss.Object = null;
        foreach (var gone in bosses.Where(b => time - b.Value.Seen > 3).Select(b => b.Key).ToList()) bosses.Remove(gone);

        var here = fighting ? bosses.Values.Where(b => b.Fought && b.Seen == time && b.Object is { IsDead: false, CurrentHp: > 0 }).ToList() : new List<BossSeen>();
        var known = here.Where(b => b.Boss).ToList();
        // Boss que le jeu ne marque pas : arène fermée, défi ou combat de quête, celui qui a de loin le plus de vie, et ceux qui en ont presque autant (les trois Garm).
        if (known.Count == 0 && here.Count > 0 && (arena.Open != 0 || QuestFight(zone)))
        {
            var big = here.MaxBy(b => b.MaxHp)!;
            if (big.MaxHp >= player.MaxHp * (QuestFight(zone) ? 2.5f : 8)) known.AddRange(here.Where(b => b.MaxHp >= big.MaxHp * 0.75f));
        }

        // Entre deux phases, le boss ne peut plus être visé : sa barre reste, sauf si un autre se bat.
        if (known.Exists(b => b.Object!.IsTargetable)) known.RemoveAll(b => !b.Object!.IsTargetable);
        // Même nom et même vie entamée : un seul boss en plusieurs morceaux. Au complet, ce sont plusieurs ennemis pas encore touchés.
        foreach (var boss in known.OrderBy(b => b.Id).DistinctBy(b => (b.Name, b.Hp, b.MaxHp, b.Hp >= b.MaxHp ? b.Id : 0)).OrderByDescending(b => b.MaxHp).Take(Math.Clamp(c.Most, 1, 6)))
        {
            if (time - boss.ShownAt > Leaving) (boss.Since, boss.Trail) = (time, -1);
            boss.ShownAt = time;
        }

        // Ordre fixe : le premier arrivé garde sa place. Celui qui vient de tomber s'efface.
        return bosses.Values.Where(b => time - b.ShownAt < Leaving).OrderBy(b => b.Since).ThenBy(b => b.Id).ToList();
    }

    // Combat de quête : une instance hors de l'outil de mission, ou rangée avec les combats de quête.
    private static bool QuestFight(uint zone) => Plugin.DataManager.GetExcelSheet<TerritoryType>().TryGetRow(zone, out var row)
        && (row.ContentFinderCondition.ValueNullable is not { RowId: not 0 } duty || duty.ContentType.RowId == 7);

    private void Follow(BossLifeConfig c, BossSeen boss, IBattleNpc npc, IBattleChara player, double time)
    {
        var before = boss.Hp;
        if (boss.Name.Length == 0)
        {
            var name = PlainName(npc.Name.TextValue);
            boss.Name = name.Length > 0 ? char.ToUpper(name[0]) + name[1..] : name;
        }

        (boss.Level, boss.Hp, boss.Shield) = (npc.Level, npc.CurrentHp, npc.ShieldPercentage / 100f);
        boss.Distance = MathF.Max(0, Vector3.Distance(player.Position, npc.Position) - npc.HitboxRadius);
        var same = boss.MaxHp == npc.MaxHp;
        boss.MaxHp = npc.MaxHp;
        if (npc.IsCasting && npc.TotalCastTime > 0)
        {
            var (name, icon) = CastLook(new Cast((byte)npc.CastActionType, npc.CastActionId, 0, 0, 0));
            boss.Cast = (name.Length > 0 ? name : "Incantation", icon, npc.CurrentCastTime, npc.TotalCastTime, npc.IsCastInterruptible);
        }
        else boss.Cast = null;

        // Le jaune attend un peu après le premier coup, puis fond vers la vraie vie, même sous les coups de tout un groupe.
        var life = Math.Clamp(boss.Hp / boss.MaxHp, 0, 1);
        if (!same || boss.Trail < life) boss.Trail = life;
        if (same && boss.Hp < before)
        {
            if (boss.Trail - before / boss.MaxHp < 0.0005f) boss.HoldTo = time + 0.6;
            // Dégâts additionnés pendant deux secondes et demie, puis on repart de zéro.
            if (time - boss.LostFrom > 2.5) (boss.Lost, boss.LostFrom) = (0, time);
            boss.Lost += before - boss.Hp;
            boss.LostAt = time;
        }

        if (time > boss.HoldTo) boss.Trail = life + (boss.Trail - life) * MathF.Exp(-3 * ImGui.GetIO().DeltaTime);
    }

    private void DrawBossBar(BossLifeConfig c, BossSeen boss, Vector2 min, Vector2 size, double time)
    {
        var scale = ImGuiHelpers.GlobalScale;
        var draw = ImGui.GetWindowDrawList();
        var max = min + size;
        var life = Math.Clamp(boss.Hp / MathF.Max(1, boss.MaxHp), 0, 1);
        if (Shared.Smooth && boss.Id != 1) life = Glide(c, boss.Id, 0, life);

        BossSkin(draw, c, min, max, life, boss.Trail, scale);

        var source = new TagSource(boss.Object, boss.Name, false, boss.Level, 0, boss.Hp, boss.MaxHp, 0, 0, boss.Shield, boss.Distance, false, boss.Cast, string.Empty, string.Empty);
        var pad = 4 * scale;
        // Les dégâts s'effacent deux secondes après le dernier coup.
        var fresh = (float)Math.Clamp(2.5 - (time - boss.LostAt), 0, 1);
        Text(c.ShowName, c.Name, c.NameTag, c.NameAlign, CrownLift(c, size.Y, scale));
        Text(c.ShowLeft, c.Left, c.LeftTag, c.LeftAlign);
        Text(c.ShowRight, c.Right, c.RightTag, c.RightAlign);

        if (!c.ShowCast || boss.Cast is not { } cast) return;
        var box = new Vector2(MathF.Round(c.CastWidth * scale), MathF.Max(2, MathF.Round(c.CastHeight * scale)));
        var from = new Vector2(Snap(min.X + (size.X - box.X) / 2), max.Y + Snap(c.CastY * scale) + CrownDrop(c, scale));
        CastSkin(draw, c, from, from + box, Math.Clamp(cast.Now / cast.Total, 0, 1), cast.Interruptible ? c.InterruptColor : c.CastColor, scale);
        CastTexts(source, c.CastNameTag, c.CastTimeTag, from, box, 6 * scale, 1, c.ShowCastName ? c.CastName : null, c.CastNameAlign, c.ShowCastTime ? c.CastTime : null, c.CastTimeAlign);

        void Text(bool on, CdText style, string tag, Align align, float up = 0)
        {
            if (!on) return;
            var hits = tag.Contains("[degats]");
            if (hits && (boss.Lost < 1 || fresh <= 0)) tag = tag.Replace("[degats]", string.Empty);
            var text = Fill(tag.Replace("[degats]", WholeNumber(boss.Lost)), source);
            if (text.Length == 0) return;
            // Seul, il s'efface en douceur.
            if (hits && tag.Trim() == "[degats]") ImGui.PushStyleVar(ImGuiStyleVar.Alpha, ImGui.GetStyle().Alpha * fresh);
            else hits = false;
            PlateText(style, text, min - new Vector2(0, up), size, pad, align, 1, style.Color);
            if (hits) ImGui.PopStyleVar();
        }
    }

    private static void BossFill(string texture, bool relief, Vector2 min, Vector2 max, float part, Vector4 color)
    {
        if (texture.Length > 0 || !relief) { PlateFill(texture, min, max, part, color); return; }
        if (part <= 0) return;
        var draw = ImGui.GetWindowDrawList();
        var middle = new Vector2(min.X + (max.X - min.X) * part, Snap(min.Y + (max.Y - min.Y) * 0.55f));
        uint high = Shade(1.28f), mid = Shade(0.9f), low = Shade(0.6f);
        draw.AddRectFilledMultiColor(min, middle, high, high, mid, mid);
        draw.AddRectFilledMultiColor(new Vector2(min.X, middle.Y), new Vector2(middle.X, max.Y), mid, mid, low, low);

        uint Shade(float by) => ImGui.GetColorU32(new Vector4(MathF.Min(1, color.X * by), MathF.Min(1, color.Y * by), MathF.Min(1, color.Z * by), color.W));
    }

    // Double filet doré autour de la barre, séparé par un trait sombre.
    private static void BossFrame(Vector2 min, Vector2 max, Vector4 color, float scale, bool twice = true)
    {
        var one = MathF.Max(1, MathF.Round(scale));
        PlateBorder(min, max, one, new Vector4(0, 0, 0, color.W));
        PlateBorder(min - new Vector2(one), max + new Vector2(one), one, color);
        if (!twice) return;
        PlateBorder(min - new Vector2(3 * one), max + new Vector2(3 * one), 2 * one, new Vector4(0.09f, 0.07f, 0.045f, color.W));
        PlateBorder(min - new Vector2(4 * one), max + new Vector2(4 * one), one, new Vector4(color.X * 0.65f, color.Y * 0.62f, color.Z * 0.55f, color.W));
    }

    // Pointe au bout de la barre. side : -1 à gauche, 1 à droite.
    private static void BossTip(ImDrawListPtr draw, Vector2 at, int side, float part, BossLifeConfig c, float scale)
    {
        Vector2 P(float away, float down) => at + new Vector2(side * away, down) * part;
        var dark = ImGui.GetColorU32(new Vector4(0.09f, 0.07f, 0.045f, c.FrameColor.W));
        var gold = ImGui.GetColorU32(c.FrameColor);
        var thick = MathF.Max(1, 1.5f * scale);
        // Le creux des bords : un trapèze contre la barre, puis la pointe.
        draw.AddQuadFilled(P(4, -18), P(4, 18), P(16, 9), P(16, -9), dark);
        draw.AddTriangleFilled(P(16, -9), P(16, 9), P(44, 0), dark);
        Vector2[] edge = [P(4, -18), P(16, -9), P(44, 0), P(16, 9), P(4, 18)];
        for (var i = 0; i < edge.Length; i++) draw.AddLine(edge[i], edge[(i + 1) % edge.Length], gold, thick);
        draw.AddQuadFilled(P(3, 0), P(11, -8), P(19, 0), P(11, 8), ImGui.GetColorU32(c.GemColor));
        draw.AddQuad(P(3, 0), P(11, -8), P(19, 0), P(11, 8), gold, thick);
    }
}

public sealed partial class SettingsWindow
{
    private void DrawBossLifePage(int tab)
    {
        var c = Config.BossLife;
        Ui.Columns();
        if (tab == 0)
        {
            Ui.Card("Apparence", "S'affiche seulement en combat contre un boss : donjon, défi, raid ou combat de quête.\nDéverrouille pour voir un exemple et la déplacer à la souris.");
            Seg("Style", new[] { "Classique", "Couronne", "Fil d'or" }, (int)c.Style, v => c.Wear((BossStyle)v), "Couronne : cadre doré, une couronne au milieu.\nFil d'or : une barre très fine entre deux filets.\nL'incantation est assortie, et tes couleurs restent les mêmes. Si tu n'as pas changé les tailles, elles s'adaptent au style.");
            Num("Largeur", c.Width, 100, 3000, v => c.Width = v);
            Num("Hauteur", c.Height, 4, 80, v => c.Height = v);
            Num("Opacité", c.Alpha, 10, 100, v => c.Alpha = v, format: "%d %%");
            One("Vie", c.Color, v => c.Color = v);
            One("Fond", c.BackColor, v => c.BackColor = v);
            TogTint("Vie perdue", c.ShowTrail, v => c.ShowTrail = v, c.TrailColor, v => c.TrailColor = v, "La vie que le boss vient de perdre reste un instant, puis fond.");
            Texture(c.Texture, v => c.Texture = v);
            Tog("Relief", c.Relief, v => c.Relief = v, "Plus clair en haut, plus sombre en bas. Seulement avec la texture « Unie ».");
            Ui.EndCard();
            PositionCard("barreboss");
            Ui.SecondColumn();
            Ui.Card("Nameplate");
            Tog("Cacher celle du boss", c.HidePlate, v => c.HidePlate = v, "Tant que sa barre est affichée. Celles des renforts restent.");
            Ui.EndCard();
            Ui.Card("Ornements");
            Edge("Bordure", c.Border, v => c.Border = v, c.BorderWidth, 6, v => c.BorderWidth = v, c.BorderColor, v => c.BorderColor = v);
            TogTint("Cadre", c.Frame, v => c.Frame = v, c.FrameColor, v => c.FrameColor = v);
            TogTint("Pointes", c.Tips, v => c.Tips = v, c.GemColor, v => c.GemColor = v, "La couleur est celle des pierres. Le reste suit le cadre.\nStyle Couronne : la couronne aussi.\nStyle Fil d'or : des losanges, sans pierre.");
            Num("Taille des pointes", c.TipSize, 30, 300, v => c.TipSize = v, format: "%d %%");
            Ui.EndCard();
            Ui.Card("Plusieurs boss", "Une barre chacun, l'une au-dessus de l'autre. En haut de l'écran, elles descendent.");
            Num("Barres au plus", c.Most, 1, 6, v => c.Most = v);
            Num("Écart", c.Step, 20, 300, v => c.Step = v);
            Ui.EndCard();
        }
        else if (tab == 1)
        {
            Ui.Card("Textes");
            TagText("Nom", c.ShowName, v => c.ShowName = v, TextTags.Names, c.NameTag, v => c.NameTag = v, c.Name, c.NameAlign, v => c.NameAlign = v, tagHelp: Overlay.BossTagHelp);
            TagText("Texte 1", c.ShowLeft, v => c.ShowLeft = v, Overlay.BossTags, c.LeftTag, v => c.LeftTag = v, c.Left, c.LeftAlign, v => c.LeftAlign = v, tagHelp: Overlay.BossTagHelp);
            TagText("Texte 2", c.ShowRight, v => c.ShowRight = v, Overlay.BossTags, c.RightTag, v => c.RightTag = v, c.Right, c.RightAlign, v => c.RightAlign = v, tagHelp: Overlay.BossTagHelp);
            Ui.EndCard();
        }
        else if (tab == 3)
        {
            if (TogCard("Barre de puissance", c.Power, v => c.Power = v, "La jauge que le jeu montre pendant certains combats, comme « Puissance magique de Titania ». Toujours en Fil d'or."))
            {
                Tog("Cacher celle du jeu", c.PowerHideGame, v => c.PowerHideGame = v, "Seulement tant que la nôtre est affichée.");
                Seg("Place", new[] { "Au-dessus", "En dessous" }, c.PowerAbove ? 0 : 1, v => c.PowerAbove = v == 0, "Au-dessus du nom du boss, ou sous son incantation.");
                Num("Largeur", c.PowerWidth, 50, 3000, v => c.PowerWidth = v);
                Num("Hauteur", c.PowerHeight, 4, 80, v => c.PowerHeight = v);
                Num("Décalage Y", -c.PowerY, -300, 300, v => c.PowerY = -v);
                One("Couleur", c.PowerColor, v => c.PowerColor = v);
                Texture(c.PowerTexture, v => c.PowerTexture = v);
            }

            Ui.EndCard();
            Ui.SecondColumn();
            Ui.Card("Textes");
            TagText("Nom de la puissance", c.ShowPowerName, v => c.ShowPowerName = v, Overlay.GaugeNames, c.PowerNameTag, v => c.PowerNameTag = v, c.PowerName, c.PowerNameAlign, v => c.PowerNameAlign = v, tagHelp: Overlay.GaugeHelp);
            TagText("Valeur", c.ShowPowerValue, v => c.ShowPowerValue = v, Overlay.GaugeValues, c.PowerValueTag, v => c.PowerValueTag = v, c.PowerValue, c.PowerValueAlign, v => c.PowerValueAlign = v, tagHelp: Overlay.GaugeHelp);
            Ui.EndCard();
        }
        else
        {
            if (TogCard("Incantation", c.ShowCast, v => c.ShowCast = v, "Le sort que le boss prépare, sous sa vie."))
            {
                Num("Largeur", c.CastWidth, 50, 3000, v => c.CastWidth = v);
                Num("Hauteur", c.CastHeight, 4, 60, v => c.CastHeight = v);
                Num("Décalage Y", -c.CastY, -300, 300, v => c.CastY = -v);
                One("Couleur", c.CastColor, v => c.CastColor = v);
                One("À interrompre", c.InterruptColor, v => c.InterruptColor = v);
                Texture(c.CastTexture, v => c.CastTexture = v);
                Edge("Bordure", c.CastBorder, v => c.CastBorder = v, c.CastBorderWidth, 6, v => c.CastBorderWidth = v, c.CastBorderColor, v => c.CastBorderColor = v);
            }

            Ui.EndCard();
            Ui.SecondColumn();
            Ui.Card("Textes");
            TagText("Nom du sort", c.ShowCastName, v => c.ShowCastName = v, TextTags.Casts, c.CastNameTag, v => c.CastNameTag = v, c.CastName, c.CastNameAlign, v => c.CastNameAlign = v);
            TagText("Temps", c.ShowCastTime, v => c.ShowCastTime = v, TextTags.Casts, c.CastTimeTag, v => c.CastTimeTag = v, c.CastTime, c.CastTimeAlign, v => c.CastTimeAlign = v);
            Ui.EndCard();
        }

        Ui.Join();
    }
}
