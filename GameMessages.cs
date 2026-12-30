using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Game.Addon.Lifecycle;
using Dalamud.Game.Addon.Lifecycle.AddonArgTypes;
using Dalamud.Interface.Utility;
using FFXIVClientStructs.FFXIV.Component.GUI;

namespace JolieAuras;

// Messages que le jeu affiche au milieu de l'écran : déplacés, sans toucher à leur aspect.
public sealed class GameMessageConfig
{
    public bool Enabled { get; set; }
    public MessagePlace Notice { get; set; } = new();
    public MessagePlace Hint { get; set; } = new() { Down = 0.17f };
}

public sealed class MessagePlace
{
    public bool Move { get; set; } = true;
    // Vide : centré, en haut de l'écran.
    public Vector2? Position { get; set; }
    // Place de départ, en part de la hauteur de l'écran.
    public float Down { get; set; } = 0.1f;
    public int Zoom { get; set; } = 100;
}

public sealed unsafe class GameMessages : IDisposable
{
    public const string NoticeAddon = "_WideText";
    public const string HintAddon = "_TextGimmickHint";
    public const string ChallengeAddon = "_TextContentsNote"; // carnet de défis : mis à la place des annonces
    public const string FeatAddon = "_TextAchievementUnlocked"; // « Haut fait accompli ! » : pareil
    private static readonly string[] Addons = { NoticeAddon, HintAddon, ChallengeAddon, FeatAddon };

    // Place choisie par le jeu, et dernière place mise par le plugin, pour chaque fenêtre.
    private readonly Dictionary<nint, (Vector2 Own, Vector2 Scale, Vector2 Set)> places = new();
    private readonly Func<Config> config;

    public GameMessages(Func<Config> config)
    {
        this.config = config;
        Plugin.AddonLifecycle.RegisterListener(AddonEvent.PreDraw, Addons, Move);
        Plugin.AddonLifecycle.RegisterListener(AddonEvent.PreFinalize, Addons, Forget);
    }

    private void Forget(AddonEvent type, AddonArgs args) => places.Remove(args.Addon.Address);

    private void Move(AddonEvent type, AddonArgs args)
    {
        var addon = (AtkUnitBase*)args.Addon.Address;
        if (addon == null || addon->RootNode == null) return;
        var all = config().Messages;
        var place = args.AddonName == HintAddon ? all.Hint : all.Notice;
        if (!all.Enabled || !place.Move)
        {
            Restore(args.Addon.Address);
            return;
        }

        var root = addon->RootNode;
        var now = new Vector2(root->X, root->Y);
        // Le jeu l'a replacée lui-même : c'est sa nouvelle place d'origine.
        if (!places.TryGetValue(args.Addon.Address, out var known)) known = (now, new Vector2(root->ScaleX, root->ScaleY), now);
        else if (Vector2.Distance(now, known.Set) > 1) known.Own = now;

        var scale = known.Scale * place.Zoom / 100f;
        var middle = Corner(place) + Size(place) / 2;
        var origin = new Vector2(root->OriginX, root->OriginY);
        // L'agrandissement se fait autour du point d'origine de la fenêtre : la place en tient compte.
        var at = middle - new Vector2(root->Width, root->Height) * scale / 2 - origin * (Vector2.One - scale);
        at = new Vector2(MathF.Round(at.X), MathF.Round(at.Y));
        root->SetScale(scale.X, scale.Y);
        root->SetPositionFloat(at.X, at.Y);
        known.Set = at;
        places[args.Addon.Address] = known;
    }

    private void Restore(nint address)
    {
        if (!places.Remove(address, out var known)) return;
        var root = ((AtkUnitBase*)address)->RootNode;
        root->SetScale(known.Scale.X, known.Scale.Y);
        if (Vector2.Distance(new Vector2(root->X, root->Y), known.Set) <= 1) root->SetPositionFloat(known.Own.X, known.Own.Y);
    }

    internal static Vector2 Size(MessagePlace place) => new Vector2(460, 44) * ImGuiHelpers.GlobalScale * place.Zoom / 100f;

    internal static Vector2 Corner(MessagePlace place)
    {
        var screen = ImGuiHelpers.MainViewport.Size;
        return place.Position ?? new Vector2(MathF.Round((screen.X - Size(place).X) / 2), MathF.Round(screen.Y * place.Down));
    }

    public void Dispose()
    {
        Plugin.AddonLifecycle.UnregisterListener(Move, Forget);
        foreach (var name in Addons)
            for (var i = 1; i <= 2; i++)
            {
                var addon = (AtkUnitBase*)Plugin.GameGui.GetAddonByName(name, i).Address;
                if (addon != null && addon->RootNode != null) Restore((nint)addon);
            }
    }
}

public sealed partial class Overlay
{
    private Vector2? noticeDrag, hintDrag;

    // Déverrouillé : un exemple à la place de chaque message, à déplacer à la souris.
    private void DrawMessagePlaces()
    {
        var c = Config.Messages;
        if (!c.Enabled || Config.Locked) return;
        if (c.Notice.Move) DrawMessagePlace("annonces", "Fermeture de l'arène dans 15 secondes.", c.Notice, ref noticeDrag);
        if (c.Hint.Move) DrawMessagePlace("conseils", "Conseil affiché pendant un combat", c.Hint, ref hintDrag);
    }

    private void DrawMessagePlace(string id, string text, MessagePlace place, ref Vector2? drag)
    {
        var viewport = ImGui.GetMainViewport();
        var corner = GameMessages.Corner(place);
        var size = GameMessages.Size(place);
        var at = viewport.Pos + corner;
        ImGuiHelpers.ForceNextWindowMainViewport();
        ImGui.SetNextWindowPos(viewport.Pos, ImGuiCond.Always);
        ImGui.SetNextWindowSize(viewport.Size, ImGuiCond.Always);
        ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, Vector2.Zero);
        if (ImGui.Begin($"##jolie{id}", ImGuiWindowFlags.NoDecoration | ImGuiWindowFlags.NoBackground | ImGuiWindowFlags.NoInputs | ImGuiWindowFlags.NoSavedSettings | ImGuiWindowFlags.NoFocusOnAppearing | ImGuiWindowFlags.NoNav | ImGuiWindowFlags.NoMove | ImGuiWindowFlags.NoBringToFrontOnFocus))
        {
            ImGui.GetWindowDrawList().AddRectFilled(at, at + size, ImGui.GetColorU32(new Vector4(0, 0, 0, 0.55f)));
            PlateText(new CdText { Font = Fonts.Expressway, Points = 20 }, text, at, size, 6, Align.Center, place.Zoom / 100f, Vector4.One);
        }

        ImGui.End();
        ImGui.PopStyleVar();
        DragModule(id, at, size, corner, ref drag, p => place.Position = p);
    }
}

public sealed partial class SettingsWindow
{
    private void DrawMessagesPage()
    {
        var c = Config.Messages;
        Ui.Split();
        MessageCard("Annonces", "« Fermeture de l'arène dans… », les autres annonces du jeu, les défis du carnet et les hauts faits.\nDéverrouille pour les déplacer à la souris.", c.Notice);
        Ui.SecondColumn();
        MessageCard("Conseils", "Les conseils affichés pendant certains combats.\nDéverrouille pour les déplacer à la souris.", c.Hint);
        Ui.Join();
    }

    private void MessageCard(string title, string help, MessagePlace place)
    {
        Ui.Card(title, help);
        Tog("Déplacer", place.Move, v => place.Move = v);
        Num("Taille" + "##" + title, place.Zoom, 50, 200, v => place.Zoom = v, format: "%d %%");
        if (place.Position != null || Ui.Collecting)
        {
            Ui.Row("Position##" + title);
            if (Ui.PlaceButton("Remettre en haut")) { place.Position = null; touched = true; }
            Ui.EndRow();
        }

        Ui.EndCard();
    }
}
