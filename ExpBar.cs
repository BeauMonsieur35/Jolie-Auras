using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility;
using FFXIVClientStructs.FFXIV.Client.Game.UI;
using FFXIVClientStructs.FFXIV.Client.UI.Agent;

namespace JolieAuras;

// Barre d'expérience, avec le bonus de repos à la suite.
public sealed class ExpBarConfig
{
    public bool Enabled { get; set; }
    public bool HideGame { get; set; } = true;
    // Nulle : placée au premier affichage.
    public Vector2? Position { get; set; }
    public int Width { get; set; } = 860;
    public int Height { get; set; } = 10;
    public int Alpha { get; set; } = 100;
    public bool CombatOnly { get; set; }
    public bool CalmOnly { get; set; } // seulement hors combat
    // Niveau baissé par un donjon ou un ALÉA : on ne gagne pas la même expérience.
    public bool HideSynced { get; set; } = true;
    public string Texture { get; set; } = string.Empty;
    public Vector4 Color { get; set; } = new(0.827f, 0.651f, 0.31f, 1f);
    public Vector4 BackColor { get; set; } = new(0.231f, 0.227f, 0.227f, 1f);
    public bool ShowRest { get; set; } = true;
    public Vector4 RestColor { get; set; } = new(0.431f, 0.773f, 0.812f, 0.5f);
    public bool Border { get; set; } = true;
    public int BorderWidth { get; set; } = 1;
    public Vector4 BorderColor { get; set; } = new(0, 0, 0, 1);

    public bool ShowLeft { get; set; } = true;
    public string LeftTag { get; set; } = "[job]  Niv. [niveau]  EXP [exp:court] / [max:court]";
    public Align LeftAlign { get; set; } = Align.Start;
    public CdText Left { get; set; } = new() { Font = Fonts.Expressway, Points = 20 };
    public bool ShowRight { get; set; } = true;
    public string RightTag { get; set; } = "[pourcent]";
    public Align RightAlign { get; set; } = Align.End;
    public CdText Right { get; set; } = new() { Font = Fonts.Expressway, Points = 20 };
}

public sealed partial class Overlay
{
    internal readonly record struct ExpState(string Job, int Level, float Now, float Most, float Rest);

    internal static readonly (string Label, string Tag)[] ExpTags =
    {
        ("Job, niveau et expérience", "[job]  Niv. [niveau]  EXP [exp:court] / [max:court]"), ("Job et niveau", "[job]  Niv. [niveau]"), ("Expérience", "[exp:court] / [max:court]"),
        ("Expérience en entier", "[exp] / [max]"), ("Pourcentage", "[pourcent]"), ("Ce qu'il manque", "[reste:court]"), ("Bonus de repos", "[repos]"),
    };

    internal const string ExpHelp = "Écris ce que tu veux autour des tags.\n[job] [niveau] [pourcent]\n[exp] [exp:court] [max] [max:court]\n[reste] [reste:court] : ce qu'il manque pour le niveau suivant.\n[repos] : bonus de repos, en pourcentage du niveau.";

    private Vector2? expDrag;

    internal static string ExpFill(string tag, in ExpState s)
    {
        var left = MathF.Max(0, s.Most - s.Now);
        return tag.Replace("[job]", s.Job).Replace("[niveau]", s.Level.ToString()).Replace("[pourcent]", $"{(s.Most > 0 ? MathF.Floor(s.Now / s.Most * 1000) / 10 : 0).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture).Replace('.', ',')} %")
            .Replace("[exp:court]", PlateNumber(s.Now)).Replace("[exp]", WholeNumber(s.Now)).Replace("[max:court]", PlateNumber(s.Most)).Replace("[max]", WholeNumber(s.Most))
            .Replace("[reste:court]", PlateNumber(left)).Replace("[reste]", WholeNumber(left)).Replace("[repos]", s.Rest > 0 && s.Most > 0 ? $"{s.Rest / s.Most * 100:0} %" : string.Empty).Trim();
    }

    // Rien au niveau maximum, ni quand le niveau est baissé (au choix).
    private unsafe ExpState? ReadExp(uint job)
    {
        var hud = AgentHUD.Instance();
        if (hud == null || hud->ExpNeededExperience == 0 || hud->ExpFlags.HasFlag(AgentHudExpFlag.MaxLevel)) return null;
        var state = PlayerState.Instance();
        if (Config.ExpBar.HideSynced && (hud->ExpFlags.HasFlag(AgentHudExpFlag.Synced) || (state != null && Convert.ToBoolean(state->IsLevelSynced)))) return null;
        return new ExpState(plugin.Data.JobName(job), hud->ExpLevel, hud->ExpCurrentExperience, hud->ExpNeededExperience, hud->ExpRestedExperience);
    }

    private static Vector2 ExpSize(ExpBarConfig c) => new(MathF.Round(c.Width * ImGuiHelpers.GlobalScale), MathF.Max(2, MathF.Round(c.Height * ImGuiHelpers.GlobalScale)));

    private void DrawExpBar(uint job, List<(Vector2 Min, Vector2 Max)> covers)
    {
        var c = Config.ExpBar;
        if (!c.Enabled || (Config.Locked && Hushed(c.CombatOnly, c.CalmOnly))) return;
        var viewport = ImGui.GetMainViewport();
        var size = ExpSize(c);
        if (c.Position is not { } place)
        {
            // Première fois : à la place de celle de DelvUI, sinon en haut au milieu.
            place = DelvAnchors.Find("Other Elements/Experience Bar.json", viewport.Size)?.Pos ?? new Vector2((viewport.Size.X - size.X) / 2, 15 * ImGuiHelpers.GlobalScale);
            c.Position = place;
            plugin.Save();
        }

        // Déverrouillé : un exemple, même au niveau maximum.
        var state = ReadExp(job) ?? (Config.Locked ? null : new ExpState(plugin.Data.JobName(job), 87, 8_450_000, 15_290_000, 4_200_000));
        if (state is not { } exp) return;
        var at = viewport.Pos + new Vector2(Snap(place.X), Snap(place.Y));
        if (covers.Any(o => at.X < o.Max.X && at.X + size.X > o.Min.X && at.Y < o.Max.Y && at.Y + size.Y > o.Min.Y)) return;
        DrawExp(c, exp, at, size);
        if (!Config.Locked) DragModule("experience", at, size, place, ref expDrag, p => c.Position = p);
    }

    private void DrawExp(ExpBarConfig c, ExpState exp, Vector2 at, Vector2 size)
    {
        using var own = Looks.Of("experience");
        var scale = ImGuiHelpers.GlobalScale;
        var viewport = ImGui.GetMainViewport();
        ImGuiHelpers.ForceNextWindowMainViewport();
        ImGui.SetNextWindowPos(viewport.Pos, ImGuiCond.Always);
        ImGui.SetNextWindowSize(viewport.Size, ImGuiCond.Always);
        ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, Vector2.Zero);
        if (ImGui.Begin("##jolieexperience", ImGuiWindowFlags.NoDecoration | ImGuiWindowFlags.NoBackground | ImGuiWindowFlags.NoInputs | ImGuiWindowFlags.NoSavedSettings | ImGuiWindowFlags.NoFocusOnAppearing | ImGuiWindowFlags.NoNav | ImGuiWindowFlags.NoMove | ImGuiWindowFlags.NoBringToFrontOnFocus))
        {
            ImGui.PushStyleVar(ImGuiStyleVar.Alpha, Math.Clamp(c.Alpha, 10, 100) / 100f);
            var max = at + size;
            var part = Math.Clamp(exp.Now / MathF.Max(1, exp.Most), 0, 1);
            Looks.Ground(ImGui.GetWindowDrawList(), at, max, ImGui.GetColorU32(c.BackColor));
            // Le repos se voit à la suite : l'expérience passe par-dessus.
            var rest = Math.Clamp(exp.Rest / MathF.Max(1, exp.Most), 0, 1 - part);
            if (c.ShowRest && rest > 0) PlateFill(c.Texture, at with { X = at.X + size.X * part }, max with { X = at.X + size.X * (part + rest) }, 1, c.RestColor, (at, max));
            PlateFill(c.Texture, at, max, part, c.Color);
            FrameEdge(c.Border, at, max, c.BorderWidth * scale, c.BorderColor);
            if (c.ShowLeft) PlateText(c.Left, ExpFill(c.LeftTag, exp), at, size, 5 * scale, c.LeftAlign, 1, c.Left.Color);
            if (c.ShowRight) PlateText(c.Right, ExpFill(c.RightTag, exp), at, size, 5 * scale, c.RightAlign, 1, c.Right.Color);
            ImGui.PopStyleVar();
        }

        ImGui.End();
        ImGui.PopStyleVar();
    }
}

public sealed partial class SettingsWindow
{
    private void DrawExpPage()
    {
        var c = Config.ExpBar;
        Ui.Columns();
        Ui.Card("Apparence", "Au niveau maximum, la barre ne s'affiche pas.");
        Num("Largeur", c.Width, 50, 3000, v => c.Width = v);
        Num("Hauteur", c.Height, 2, 60, v => c.Height = v);
        AlphaRow(c.Alpha, v => c.Alpha = v);
        One("Couleur", c.Color, v => c.Color = v);
        One("Fond", c.BackColor, v => c.BackColor = v);
        TogTint("Bonus de repos", c.ShowRest, v => c.ShowRest = v, c.RestColor, v => c.RestColor = v, "À la suite de l'expérience : ce que le repos en ville te fait gagner en plus.");
        Texture(c.Texture, v => c.Texture = v);
        Edge("Bordure", c.Border, v => c.Border = v, c.BorderWidth, 6, v => c.BorderWidth = v, c.BorderColor, v => c.BorderColor = v);
        Ui.EndCard();
        PositionCard("experience");
        Ui.SecondColumn();
        Ui.Card("Quand l'afficher");
        VisibleRow(c.CombatOnly, c.CalmOnly, (a, b) => (c.CombatOnly, c.CalmOnly) = (a, b));
        Tog("Cacher celle du jeu", c.HideGame, v => c.HideGame = v);
        Tog("Cacher si mon niveau est baissé", c.HideSynced, v => c.HideSynced = v, "Dans un donjon ou un ALÉA de plus bas niveau.");
        Ui.EndCard();
        Ui.Card("Textes");
        TagText("Texte 1", c.ShowLeft, v => c.ShowLeft = v, Overlay.ExpTags, c.LeftTag, v => c.LeftTag = v, c.Left, c.LeftAlign, v => c.LeftAlign = v, tagHelp: Overlay.ExpHelp);
        TagText("Texte 2", c.ShowRight, v => c.ShowRight = v, Overlay.ExpTags, c.RightTag, v => c.RightTag = v, c.Right, c.RightAlign, v => c.RightAlign = v, tagHelp: Overlay.ExpHelp);
        Ui.EndCard();
        Ui.Join();
    }
}
