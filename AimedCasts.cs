using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Game.ClientState.Objects.SubKinds;
using Dalamud.Game.ClientState.Objects.Types;
using Dalamud.Interface.Textures;
using Dalamud.Interface.Utility;
using FFXIVClientStructs.FFXIV.Client.Game;
using GameObjectStruct = FFXIVClientStructs.FFXIV.Client.Game.Object.GameObject;

namespace JolieAuras;

// Sorts qui me visent : une icône et le temps qui reste, tant qu'un ennemi incante sur moi.
public sealed class AimedCastConfig
{
    public bool Enabled { get; set; }
    // Coin en haut à gauche de l'icône. Vide : au milieu, un peu au-dessus de mon personnage.
    public Vector2? Position { get; set; }
    public int IconSize { get; set; } = 64;
    public int Alpha { get; set; } = 100;
    public int Max { get; set; } = 3;
    // Les sorts plus rapides à incanter ne sont pas affichés.
    public float MinCast { get; set; } = 1.5f;
    public MechanicStyle IconStyle { get; set; }
    public bool Sweep { get; set; } = true;
    public bool Border { get; set; } = true;
    public int BorderWidth { get; set; } = 1;
    public Vector4 BorderColor { get; set; } = new(0, 0, 0, 1);
    public bool CombatOnly { get; set; }
    public bool CalmOnly { get; set; } // seulement hors combat

    // Taille 0 : elle suit celle de l'icône.
    public bool ShowTime { get; set; } = true;
    public Align TimeAlign { get; set; } = Align.Center;
    public CdText Time { get; set; } = new() { Font = Fonts.Expressway };
    public int Low { get; set; } = 2;
    public Vector4 LowColor { get; set; } = new(1f, 0.45f, 0.38f, 1f);
    public bool ShowName { get; set; } = true;
    public CdText Name { get; set; } = new() { Font = Fonts.Expressway, Points = 18 };
    public bool ShowFoe { get; set; } = true;
    public CdText Foe { get; set; } = new() { Font = Fonts.Expressway, Points = 15, Color = new Vector4(0.79f, 0.76f, 0.71f, 1f) };
}

public sealed partial class Overlay
{
    internal const string AimedId = "sortsvises", AimedName = "Sorts qui me visent";
    // Image que le jeu donne à presque tous les sorts d'ennemis : elle ne dit rien.
    private const uint BlankIcon = 405;

    private readonly record struct AimedCast(string Name, string Foe, uint Icon, Mechanic Kind, float Left, float Total);

    private Vector2? aimedDrag;

    private static Vector2 AimedSize(AimedCastConfig c) => new(MathF.Round(Math.Clamp(c.IconSize, 16, 200) * ImGuiHelpers.GlobalScale));
    private static Vector2 AimedPlace(AimedCastConfig c) => c.Position ?? ImGui.GetMainViewport().Size * new Vector2(0.5f, 0.32f) - AimedSize(c) / 2;

    private static unsafe List<AimedCast> ReadAimed(IBattleChara player, int most, float shortest)
    {
        var found = new Dictionary<uint, AimedCast>();
        var sheet = Plugin.DataManager.GetExcelSheet<Lumina.Excel.Sheets.Action>();
        foreach (var thing in Plugin.Objects)
        {
            if (thing is not IBattleNpc { IsCasting: true, TotalCastTime: > 0 } foe || foe.CastTargetObjectId != player.GameObjectId) continue;
            // Petite marge : 1,5 s peut être lu 1,4999.
            if (foe.TotalCastTime < shortest - 0.01f) continue;
            // Attaquable (action 7 : attaque automatique), ou aide invisible d'un boss ; jamais un allié.
            if (foe.CastActionType != 1 || Friendly(foe) || !sheet.TryGetRow(foe.CastActionId, out var action)) continue;
            var left = foe.TotalCastTime - foe.CurrentCastTime;
            if (left <= 0) continue;
            // Le même sort lancé par plusieurs ennemis : une seule icône, le plus proche de partir.
            if (found.TryGetValue(action.RowId, out var known) && known.Left <= left) continue;
            var kind = Mechanics.Of(action.RowId);
            if (kind == Mechanic.Other && foe.IsCastInterruptible) kind = Mechanic.Interrupt;
            found[action.RowId] = new AimedCast(action.Name.ExtractText(), foe.Name.TextValue, action.Icon == BlankIcon ? 0u : action.Icon, kind, left, foe.TotalCastTime);
        }

        return found.Values.OrderBy(f => f.Left).Take(Math.Clamp(most, 1, 8)).ToList();

        // Pas attaquable, et soit à un joueur (fée, familier), soit soignable (action 120 : Soin) comme un allié contrôlé par le jeu.
        static bool Friendly(IBattleNpc npc) => !ActionManager.CanUseActionOnTarget(7, (GameObjectStruct*)npc.Address)
            && (Plugin.Objects.SearchByEntityId(npc.OwnerId) is IPlayerCharacter || ActionManager.CanUseActionOnTarget(120, (GameObjectStruct*)npc.Address));
    }

    private void DrawAimed(IBattleChara player, List<(Vector2 Min, Vector2 Max)> covers)
    {
        var c = Config.AimedCasts;
        if (!c.Enabled || (Config.Locked && Hushed(c.CombatOnly, c.CalmOnly))) return;
        var casts = ReadAimed(player, c.Max, c.MinCast);
        if (casts.Count == 0)
        {
            if (Config.Locked) return;
            // Déverrouillé : un exemple, en boucle.
            casts.Add(new AimedCast("Tranchoir", "Boss d'exemple", 0, Mechanic.Tank, 5 - (float)(ImGui.GetTime() % 5), 5));
        }

        var viewport = ImGui.GetMainViewport();
        var (size, place) = (AimedSize(c), AimedPlace(c));
        var at = viewport.Pos + new Vector2(Snap(place.X), Snap(place.Y));
        if (covers.Any(o => at.X < o.Max.X && at.X + size.X > o.Min.X && at.Y < o.Max.Y && at.Y + size.Y > o.Min.Y)) return;

        ImGuiHelpers.ForceNextWindowMainViewport();
        ImGui.SetNextWindowPos(viewport.Pos, ImGuiCond.Always);
        ImGui.SetNextWindowSize(viewport.Size, ImGuiCond.Always);
        ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, Vector2.Zero);
        if (ImGui.Begin("##joliesortsvises", ImGuiWindowFlags.NoDecoration | ImGuiWindowFlags.NoBackground | ImGuiWindowFlags.NoInputs | ImGuiWindowFlags.NoSavedSettings | ImGuiWindowFlags.NoFocusOnAppearing | ImGuiWindowFlags.NoNav | ImGuiWindowFlags.NoBringToFrontOnFocus))
        {
            ImGui.PushStyleVar(ImGuiStyleVar.Alpha, Math.Clamp(c.Alpha, 10, 100) / 100f);
            // Assez d'écart pour que les textes de deux sorts ne se touchent pas.
            var scale = ImGuiHelpers.GlobalScale;
            var step = size.X + 10 * scale;
            if (casts.Count > 1)
                foreach (var cast in casts)
                    step = MathF.Max(step, MathF.Max(c.ShowName ? TextWidth(c.Name, cast.Name, 1) : 0, c.ShowFoe ? TextWidth(c.Foe, cast.Foe, 1) : 0) + 14 * scale);
            // Côte à côte, au milieu de la place choisie : le plus urgent à gauche.
            for (var i = 0; i < casts.Count; i++) DrawAimedCast(c, casts[i], at + new Vector2(Snap((i - (casts.Count - 1) / 2f) * step), 0), size, scale);
            ImGui.PopStyleVar();
        }

        ImGui.End();
        ImGui.PopStyleVar();
        if (!Config.Locked) DragModule(AimedId, at, size, place, ref aimedDrag, p => c.Position = p);
    }

    private void DrawAimedCast(AimedCastConfig c, AimedCast cast, Vector2 at, Vector2 size, float scale)
    {
        // Sa vraie icône quand il en a une, sinon le dessin de la mécanique.
        if (cast.Icon != 0) ImGui.GetWindowDrawList().AddImage(Plugin.Textures.GetFromGameIcon(new GameIconLookup(cast.Icon)).GetWrapOrEmpty().Handle, at, at + size, new Vector2(0.07f), new Vector2(0.93f), ImGui.GetColorU32(Vector4.One));
        else BossIcon(c.IconStyle, new Vector4(0.6f, 0.2f, 0.18f, 1f), cast.Kind, at, at + size, 0);
        if (c.Sweep) DrawSweep(at, size, Math.Clamp(1 - cast.Left / cast.Total, 0, 1), true);
        if (c.Border) PlateBorder(at, at + size, c.BorderWidth * scale, c.BorderColor);
        if (c.ShowTime)
        {
            var style = c.Time.Copy();
            (style.Points, style.X, style.Y) = ((int)MathF.Round(StackPoints(c.Time, c.IconSize) * (c.Time.Points > 0 ? 1 : scale)), c.Time.X, c.Time.Y);
            PlateText(style, $"{MathF.Ceiling(cast.Left):0}", at, size, c.TimeAlign == Align.Center ? 0 : 4 * scale, c.TimeAlign, 1, cast.Left <= c.Low ? c.LowColor : c.Time.Color);
        }

        // Le sort puis l'ennemi, l'un sous l'autre.
        var top = 5 * scale;
        Line(c.ShowName, c.Name, cast.Name);
        Line(c.ShowFoe, c.Foe, cast.Foe);

        void Line(bool shown, CdText style, string text)
        {
            if (!shown || text.Length == 0) return;
            var high = Snap(style.Points * 1.15f);
            PlateText(style, text, at + new Vector2(0, size.Y + Snap(top)), new Vector2(size.X, high), 0, Align.Center, 1, style.Color);
            top += high;
        }
    }
}

public sealed partial class SettingsWindow
{
    private const string AimedPage = Overlay.AimedName;

    private void DrawAimedPage()
    {
        var c = Config.AimedCasts;
        Ui.Columns();
        Ui.Card("Apparence");
        Num("Taille", c.IconSize, 16, 200, v => c.IconSize = v);
        AlphaRow(c.Alpha, v => c.Alpha = v);
        Num("Nombre maximum", c.Max, 1, 8, v => c.Max = v, "Plusieurs sorts en même temps : côte à côte, le plus urgent à gauche.");
        Pick("Style des icônes", new[] { "Couleurs", "Doré", "Plein", "Rétro" }, (int)c.IconStyle, v => c.IconStyle = (MechanicStyle)v,
            "Presque tous les sorts d'ennemis ont la même image dans le jeu : c'est le dessin de la mécanique qui s'affiche.\nUne étoile : mécanique inconnue.");
        Tog("Balayage", c.Sweep, v => c.Sweep = v, "L'icône s'assombrit au fil de l'incantation.");
        Edge("Bordure", c.Border, v => c.Border = v, c.BorderWidth, 6, v => c.BorderWidth = v, c.BorderColor, v => c.BorderColor = v);
        Ui.EndCard();
        PositionCard(Overlay.AimedId);
        Ui.SecondColumn();
        Ui.Card("Quand l'afficher", "Quand un ennemi incante un sort directement sur toi.\nUne zone au sol ou un marqueur au-dessus de ta tête ne sont pas toujours reconnus : le jeu ne dit pas qu'ils te visent.");
        VisibleRow(c.CombatOnly, c.CalmOnly, (a, b) => (c.CombatOnly, c.CalmOnly) = (a, b));
        var shortest = c.MinCast;
        if (Ui.Number("Incantation minimum", ref shortest, 0f, 10f, "Les sorts plus rapides à incanter ne s'affichent pas.", "%.1f s")) { c.MinCast = shortest; touched = true; }
        Ui.EndCard();
        Ui.Card("Textes");
        AutoRow("Temps", c.ShowTime, v => c.ShowTime = v, c.Time, c.TimeAlign, v => c.TimeAlign = v, Overlay.StackPoints(new CdText(), c.IconSize), Ui.Ink, Align.Center, string.Empty);
        EndingRow(c.Low, v => c.Low = v, c.LowColor, v => c.LowColor = v);
        TextRow("Nom du sort", c.ShowName, v => c.ShowName = v, c.Name);
        TextRow("Nom de l'ennemi", c.ShowFoe, v => c.ShowFoe = v, c.Foe);
        Ui.EndCard();
        Ui.Join();
    }
}
