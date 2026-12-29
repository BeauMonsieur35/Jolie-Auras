using Dalamud.Game.ClientState.Conditions;
using Dalamud.Plugin.Services;
using FFXIVClientStructs.FFXIV.Client.Game.Object;

namespace JolieAuras;

// Contour lumineux autour de son propre personnage : celui du jeu, dessiné sur son écran seulement.
public sealed class SelfGlowConfig
{
    public bool Enabled { get; set; }
    // Couleurs du jeu, les seules possibles.
    public ObjectHighlightColor Color { get; set; } = ObjectHighlightColor.Blue;
    public bool CombatOnly { get; set; }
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
        var on = c.Enabled && c.Color != ObjectHighlightColor.None
                 && (!c.CombatOnly || Plugin.Condition[ConditionFlag.InCombat])
                 && !Plugin.Condition[ConditionFlag.WatchingCutscene] && !Plugin.Condition[ConditionFlag.WatchingCutscene78] && !Plugin.Condition[ConditionFlag.OccupiedInCutSceneEvent];
        Paint(on ? c.Color : ObjectHighlightColor.None);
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
    private static readonly string[] GlowNames = { "Rouge", "Vert", "Bleu", "Jaune", "Orange", "Magenta", "Noir" };

    private void DrawSelfGlowPage()
    {
        var c = Config.SelfGlow;
        Ui.Split();
        Ui.Card("Contour", "Autour de ton personnage, sur ton écran seulement.");
        Pick("Couleur", GlowNames, (int)c.Color - 1, v => c.Color = (ObjectHighlightColor)(v + 1), "Les couleurs prévues par le jeu.");
        Tog("En combat seulement", c.CombatOnly, v => c.CombatOnly = v);
        Ui.EndCard();
        Ui.Join();
    }
}
