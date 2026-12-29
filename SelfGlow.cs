using Dalamud.Game.ClientState.Conditions;
using Dalamud.Plugin.Services;
using FFXIVClientStructs.FFXIV.Client.Game.Object;

namespace JolieAuras;

// Contour lumineux autour de son propre personnage : celui du jeu, dessiné sur son écran seulement.
public sealed class SelfGlowConfig
{
    public bool Enabled { get; set; }
    public bool CombatOnly { get; set; }
    // Partie cachée par un boss ou un décor : son contour reste visible.
    public bool Through { get; set; } = true;
    // Cercle de la hitbox, au sol.
    public bool Ring { get; set; } = true;
    // En pourcentage : 100, la vraie hitbox.
    public int RingSize { get; set; } = 100;
    // Point au centre, en pourcentage : ne dépend pas de la taille du cercle.
    public int DotSize { get; set; } = 100;
    public System.Numerics.Vector4 RingColor { get; set; } = SelfShape.Gold;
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
        var on = c.Enabled && (!c.CombatOnly || Plugin.Condition[ConditionFlag.InCombat])
                 && !Plugin.Condition[ConditionFlag.WatchingCutscene] && !Plugin.Condition[ConditionFlag.WatchingCutscene78] && !Plugin.Condition[ConditionFlag.OccupiedInCutSceneEvent];
        // Doré : le jaune du jeu, qui n'a que quelques couleurs toutes faites.
        Paint(on ? ObjectHighlightColor.Yellow : ObjectHighlightColor.None);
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
    private void DrawSelfGlowPage()
    {
        var c = Config.SelfGlow;
        Ui.Split();
        Ui.Card("Contour", "Autour de ton personnage, sur ton écran seulement.");
        Tog("Visible à travers", c.Through, v => c.Through = v, "Caché par un boss ou un décor, le contour de ton personnage reste visible.");
        TogTint("Cercle de hitbox", c.Ring, v => c.Ring = v, c.RingColor, v => c.RingColor = v, "À tes pieds. La pointe montre où tu regardes. Le point au centre est l'endroit que touchent les zones des ennemis.");
        if (c.Ring || Ui.Collecting)
        {
            Num("Taille du cercle", c.RingSize, 30, 200, v => c.RingSize = v, "100 % : la vraie hitbox.", "%d %%");
            Num("Taille du point", c.DotSize, 50, 600, v => c.DotSize = v, "Celui du centre. Il garde sa taille quand celle du cercle change.", "%d %%");
        }

        Tog("En combat seulement", c.CombatOnly, v => c.CombatOnly = v);
        Ui.EndCard();
        Ui.Join();
    }
}
