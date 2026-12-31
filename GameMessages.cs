using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Game.Addon.Lifecycle;
using Dalamud.Game.Addon.Lifecycle.AddonArgTypes;
using Dalamud.Interface.Utility;
using FFXIVClientStructs.FFXIV.Component.GUI;

namespace JolieAuras;

// Messages que le jeu affiche au milieu de l'écran : déplacés, sans toucher à leur aspect. Les textes rouges peuvent se cacher.
public sealed class GameMessageConfig
{
    public bool Enabled { get; set; }
    public MessagePlace Notice { get; set; } = new();
    public MessagePlace Hint { get; set; } = new() { Down = 0.17f };
    // Textes rouges cachés, par sorte.
    public bool HideErrors { get; set; }
    public bool HideCosts { get; set; } = true;
    public bool HideRecast { get; set; } = true;
    public bool HideReach { get; set; } = true;
    public bool HideActions { get; set; } = true;
    public bool HideOthers { get; set; } // inventaire plein, téléportation… : souvent utiles
}

public sealed class MessagePlace
{
    public bool Move { get; set; } = true;
    // Vide : centré, en haut de l'écran.
    public Vector2? Position { get; set; }
    // Place de départ, en part de la hauteur de l'écran.
    public float Down { get; set; } = 0.1f;
    public int Zoom { get; set; } = 100;
    public int Alpha { get; set; } = 100;
}

public sealed unsafe class GameMessages : IDisposable
{
    public const string NoticeAddon = "_WideText";
    public const string HintAddon = "_TextGimmickHint";
    public const string ChallengeAddon = "_TextContentsNote"; // carnet de défis : mis à la place des annonces
    public const string FeatAddon = "_TextAchievementUnlocked"; // « Haut fait accompli ! » : pareil
    public const string ErrorAddon = "_TextError";
    private static readonly string[] Addons = { NoticeAddon, HintAddon, ChallengeAddon, FeatAddon };

    // Place choisie par le jeu, et dernière place mise par le plugin, pour chaque fenêtre.
    private readonly Dictionary<nint, (Vector2 Own, Vector2 Scale, Vector2 Set)> places = new();
    // Pareil pour l'opacité : le jeu la change quand le message apparaît et disparaît.
    private readonly Dictionary<nint, (byte Own, byte Set)> fades = new();
    private readonly Func<Config> config;

    public GameMessages(Func<Config> config)
    {
        this.config = config;
        Plugin.AddonLifecycle.RegisterListener(AddonEvent.PreDraw, Addons, Move);
        Plugin.AddonLifecycle.RegisterListener(AddonEvent.PreFinalize, Addons, Forget);
        Plugin.AddonLifecycle.RegisterListener(AddonEvent.PreDraw, ErrorAddon, Silence);
    }

    private enum Fault { Cost, Recast, Reach, Action }

    // Messages du jeu pour chaque sorte ; ceux qui n'y sont pas vont avec « Tous les autres ».
    private static readonly (Fault Kind, uint[] Ids)[] Faults =
    {
        (Fault.Cost, [567, 568, 569, 570, 571]),
        (Fault.Recast, [582]),
        (Fault.Reach, [562, 563, 564, 565, 566, 597, 598, 599, 606, 648, 1315, 1316, 1317, 3235, 3236, 3237, 9979, 10448]),
        (Fault.Action, [572, 573, 574, 575, 576, 579, 580, 581]),
    };

    private Dictionary<string, Fault>? faults; // par texte, dans la langue du jeu

    // Texte rouge : pas dessiné du tout s'il est d'une sorte à cacher.
    private void Silence(AddonEvent type, AddonArgs args)
    {
        var c = config().Messages;
        var addon = (AtkUnitBase*)args.Addon.Address;
        if (!c.Enabled || !c.HideErrors || addon == null) return;
        var node = addon->GetNodeById(2);
        if (node == null || node->Type != NodeType.Text) return;
        var text = new Lumina.Text.ReadOnly.ReadOnlySeStringSpan(((AtkTextNode*)node)->NodeText.AsSpan()).ExtractText().Trim();
        if (faults == null)
        {
            faults = new();
            var sheet = Plugin.DataManager.GetExcelSheet<Lumina.Excel.Sheets.LogMessage>();
            foreach (var (kind, ids) in Faults)
                foreach (var id in ids)
                    if (sheet.TryGetRow(id, out var row) && row.Text.ExtractText().Trim() is { Length: > 0 } known) faults.TryAdd(known, kind);
        }

        var hide = !faults.TryGetValue(text, out var fault) ? c.HideOthers : fault switch { Fault.Cost => c.HideCosts, Fault.Recast => c.HideRecast, Fault.Reach => c.HideReach, _ => c.HideActions };
        if (hide) args.PreventOriginal();
    }

    private void Forget(AddonEvent type, AddonArgs args)
    {
        places.Remove(args.Addon.Address);
        fades.Remove(args.Addon.Address);
    }

    private void Fade(nint address, int alpha)
    {
        var root = ((AtkUnitBase*)address)->RootNode;
        var now = root->Color.A;
        var known = fades.TryGetValue(address, out var last) && last.Set == now ? last.Own : now;
        if (alpha >= 100)
        {
            if (fades.Remove(address)) root->Color.A = known;
            return;
        }

        var set = (byte)(known * Math.Clamp(alpha, 10, 100) / 100);
        root->Color.A = set;
        fades[address] = (known, set);
    }

    private void Move(AddonEvent type, AddonArgs args)
    {
        var addon = (AtkUnitBase*)args.Addon.Address;
        if (addon == null || addon->RootNode == null) return;
        var all = config().Messages;
        var place = args.AddonName == HintAddon ? all.Hint : all.Notice;
        Fade(args.Addon.Address, all.Enabled ? place.Alpha : 100);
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
        Plugin.AddonLifecycle.UnregisterListener(Move, Forget, Silence);
        foreach (var name in Addons)
            for (var i = 1; i <= 2; i++)
            {
                var addon = (AtkUnitBase*)Plugin.GameGui.GetAddonByName(name, i).Address;
                if (addon == null || addon->RootNode == null) continue;
                Fade((nint)addon, 100);
                Restore((nint)addon);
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
            ImGui.PushStyleVar(ImGuiStyleVar.Alpha, Math.Clamp(place.Alpha, 10, 100) / 100f);
            ImGui.GetWindowDrawList().AddRectFilled(at, at + size, ImGui.GetColorU32(new Vector4(0, 0, 0, 0.55f)));
            PlateText(new CdText { Font = Fonts.Expressway, Points = 20 }, text, at, size, 6, Align.Center, place.Zoom / 100f, Vector4.One);
            ImGui.PopStyleVar();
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
        Ui.Columns();
        MessageCard("Annonces", "« Fermeture de l'arène dans… », les autres annonces du jeu, les défis du carnet et les hauts faits.", "annonces", c.Notice);
        MessageCard("Conseils", "Les conseils affichés pendant certains combats.", "conseils", c.Hint);
        Ui.SecondColumn();
        if (TogCard("Cacher les textes rouges", c.HideErrors, v => c.HideErrors = v, "Les erreurs que le jeu écrit au milieu de l'écran, comme « Vous n'avez pas assez de PM ». Leur son reste."))
        {
            Tog("Pas assez de PM, PV...", c.HideCosts, v => c.HideCosts = v);
            Tog("Action pas encore prête", c.HideRecast, v => c.HideRecast = v);
            Tog("Cible et portée", c.HideReach, v => c.HideReach = v, "« La cible est hors de portée », « La cible n'est pas en vue », « Cible invalide »...");
            Tog("Action impossible", c.HideActions, v => c.HideActions = v, "« Utilisation impossible durant un déplacement », « Les conditions ne sont pas remplies »...");
            Tog("Tous les autres", c.HideOthers, v => c.HideOthers = v, "Inventaire plein, téléportation impossible... Souvent utiles : montrés au départ.");
        }

        Ui.EndCard();
        Ui.Join();
    }

    // Deux éléments sur la même page : apparence et position dans la même carte.
    private void MessageCard(string title, string help, string id, MessagePlace place)
    {
        Ui.Card(title, help + "\nDéverrouille pour les déplacer à la souris.\nX et Y : distance entre le point de fixation et le milieu de l'élément.");
        ImGui.PushID(id);
        Num("Taille", place.Zoom, 50, 200, v => place.Zoom = v, format: "%d %%");
        AlphaRow(place.Alpha, v => place.Alpha = v);
        Tog("Déplacer", place.Move, v => place.Move = v, "Désactivé : le jeu garde sa place à lui.");
        if (place.Move || Ui.Collecting)
        {
            PlaceRows(id);
            AttachRows(id);
        }

        ImGui.PopID();
        Ui.EndCard();
    }
}
