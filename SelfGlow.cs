using Dalamud.Game.ClientState.Conditions;
using Dalamud.Plugin.Services;
using FFXIVClientStructs.FFXIV.Client.Game.Object;

namespace JolieAuras;

// Contour lumineux autour de son propre personnage : celui du jeu, dessiné sur son écran seulement.
public sealed class SelfGlowConfig
{
    public bool Enabled { get; set; }
    public bool CombatOnly { get; set; }
    public bool CalmOnly { get; set; } // seulement hors combat
    // Rang dans Colors.
    public int Color { get; set; }
    // Partie cachée par un boss ou un décor : son contour reste visible.
    public bool Through { get; set; } = true;
    // Cercle de la hitbox, au sol.
    public bool Ring { get; set; } = true;
    // En pourcentage : 100, la vraie hitbox.
    public int RingSize { get; set; } = 100;
    // Point au centre, en pourcentage : ne dépend pas de la taille du cercle.
    public int DotSize { get; set; } = 100;
    public System.Numerics.Vector4 RingColor { get; set; } = SelfShape.Gold;

    // Le contour du jeu n'a que ces couleurs toutes faites ; celui de la partie cachée, dessiné par le plugin, prend la plus proche.
    internal static readonly (string Name, ObjectHighlightColor Game, System.Numerics.Vector4 Mine)[] Colors =
    {
        ("Doré", ObjectHighlightColor.Yellow, SelfShape.Gold),
        ("Orange", ObjectHighlightColor.Orange, new(1, 0.55f, 0.15f, 1)),
        ("Rouge", ObjectHighlightColor.Red, new(1, 0.27f, 0.25f, 1)),
        ("Rose", ObjectHighlightColor.Magenta, new(1, 0.35f, 0.85f, 1)),
        ("Bleu", ObjectHighlightColor.Blue, new(0.3f, 0.6f, 1, 1)),
        ("Vert", ObjectHighlightColor.Green, new(0.35f, 0.95f, 0.4f, 1)),
    };

    internal (string Name, ObjectHighlightColor Game, System.Numerics.Vector4 Mine) Tint() => Colors[Math.Clamp(Color, 0, Colors.Length - 1)];
}

public sealed class SelfGlow : IDisposable
{
    private readonly Func<SelfGlowConfig> config;
    // Contour posé par le plugin : lui seul est retiré ensuite, jamais celui du jeu.
    private bool lit;

    public SelfGlow(Func<SelfGlowConfig> config)
    {
        this.config = config;
        Plugin.Framework.Update += Update;
    }

    public void Dispose()
    {
        Plugin.Framework.Update -= Update;
        Plugin.Framework.RunOnFrameworkThread(() => Paint(ObjectHighlightColor.None));
    }

    private void Update(IFramework framework)
    {
        var c = config();
        var on = c.Enabled && !Overlay.Hushed(c.CombatOnly, c.CalmOnly)
                 && !Plugin.Condition[ConditionFlag.WatchingCutscene] && !Plugin.Condition[ConditionFlag.WatchingCutscene78] && !Plugin.Condition[ConditionFlag.OccupiedInCutSceneEvent];
        Paint(on ? c.Tint().Game : ObjectHighlightColor.None);
    }

    private unsafe void Paint(ObjectHighlightColor color)
    {
        if (color == ObjectHighlightColor.None && !lit) return;
        var self = Plugin.Objects.LocalPlayer;
        // Personnage absent ou en cours de chargement : on réessaie à l'image suivante.
        if (self == null || self.Address == nint.Zero) return;
        var body = (GameObject*)self.Address;
        if (body->DrawObject == null) return;
        // Le jeu l'efface de lui-même (survol, monture, changement de tenue) : remis seulement quand il a changé.
        if (body->DrawObject->OutlineColor != color) body->Highlight(color);
        lit = color != ObjectHighlightColor.None;
    }
}

public sealed partial class SettingsWindow
{
    private void DrawSelfGlowCard()
    {
        var c = Config.SelfGlow;
        if (!TogCard("Surbrillance joueur", c.Enabled, v => c.Enabled = v, "Un contour autour de ton personnage, sur ton écran seulement.")) { Ui.EndCard(); return; }
        Pick("Couleur", SelfGlowConfig.Colors.Select(x => x.Name).ToArray(), c.Color, v => c.Color = v, "Les couleurs que le jeu permet pour ce contour.");
        Tog("Visible à travers", c.Through, v => c.Through = v, "Caché par un boss ou un décor, le contour de ton personnage reste visible.");
        TogTint("Cercle de hitbox", c.Ring, v => c.Ring = v, c.RingColor, v => c.RingColor = v, "À tes pieds. La pointe montre où tu regardes. Le point au centre est l'endroit que touchent les zones des ennemis.");
        if (c.Ring || Ui.Collecting)
        {
            Num("Taille du cercle", c.RingSize, 30, 200, v => c.RingSize = v, "100 % : la vraie hitbox.", "%d %%");
            Num("Taille du point", c.DotSize, 50, 600, v => c.DotSize = v, "Celui du centre. Il garde sa taille quand celle du cercle change.", "%d %%");
        }

        VisibleRow(c.CombatOnly, c.CalmOnly, (a, b) => (c.CombatOnly, c.CalmOnly) = (a, b));
        Ui.EndCard();
    }
}
