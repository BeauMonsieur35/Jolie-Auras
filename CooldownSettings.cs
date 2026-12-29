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
    private static readonly Align[] CdAlignValues = { Align.Start, Align.Center, Align.End };
    private static readonly string[] CdVisibility = { "Toujours", "Seulement si prêt", "Masquer si prêt", "Seulement pendant l'effet" };
}
