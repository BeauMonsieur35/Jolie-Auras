using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Game.Addon.Lifecycle;
using Dalamud.Game.Addon.Lifecycle.AddonArgTypes;
using Dalamud.Game.ClientState.Objects.Enums;
using Dalamud.Game.ClientState.Objects.Types;
using Dalamud.Interface.GameFonts;
using Dalamud.Interface.Textures;
using Dalamud.Interface.Utility;
using FFXIVClientStructs.FFXIV.Client.Game.UI;
using FFXIVClientStructs.FFXIV.Client.UI;
using FFXIVClientStructs.FFXIV.Common.Component.BGCollision;
using AtkResNode = FFXIVClientStructs.FFXIV.Component.GUI.AtkResNode;
using NodeType = FFXIVClientStructs.FFXIV.Component.GUI.NodeType;
using ActionManager = FFXIVClientStructs.FFXIV.Client.Game.ActionManager;
using CameraManager = FFXIVClientStructs.FFXIV.Client.Game.Control.CameraManager;
using GameObjectStruct = FFXIVClientStructs.FFXIV.Client.Game.Object.GameObject;
using UIModule = FFXIVClientStructs.FFXIV.Client.UI.UIModule;

namespace JolieAuras;

// L'ordre est enregistré dans la configuration : ajouter à la fin seulement.
public enum PlateRuleType
{
    Aggro, NoAggro, Threat, OtherTank, MyEffect, MyEffectMissing, MyEffectEnding, AnyEffect, HealthBelow,
    Casting, Interruptible, CastOnMe, IsTarget, IsFocus, OutOfRange, OutOfCombat, NameContains,
    // Cadres de groupe et de cible seulement.
    Dispellable, Dead,
    // Nameplates seulement : ma place autour de l'ennemi.
    FromFront, FromFlank, FromBack,
}

public enum PlateRole { All, Tank, NotTank, Healer, Dps, Melee }
public enum PlatePart { Health, Border, Name }

// Règle de couleur : pour chaque partie de la nameplate, la première règle vraie s'applique.
public sealed class PlateRule
{
    public PlateRuleType Type { get; set; }
    public PlateRole Role { get; set; }
    // Un seul job (0 : selon le rôle).
    public uint Job { get; set; }
    public PlatePart Part { get; set; }
    // Pourcentage ou secondes, selon la condition.
    public float Value { get; set; } = 30;
    // Effet reconnu à son nom (0 : n'importe quel effet posé par moi).
    public uint Id { get; set; }
    public string Text { get; set; } = string.Empty;
    public Vector4 Color { get; set; } = new(0.9f, 0.5f, 0.12f, 1f);

    public bool Fits(byte role, uint job) => Job != 0 ? GameData.SameJob(Job, job) : Role switch
    {
        PlateRole.Tank => role == 1, PlateRole.NotTank => role != 1, PlateRole.Healer => role == 4, PlateRole.Dps => role is 2 or 3, PlateRole.Melee => role == 2, _ => true,
    };
}

// Nameplates des ennemis.
public sealed class NameplateConfig
{
    public bool Enabled { get; set; }
    public bool OnlyInCombat { get; set; }
    public int OffsetX { get; set; }
    public int OffsetY { get; set; }
    // Écarte vers le haut celles qui se chevauchent.
    public bool Stack { get; set; } = true;
    public int StackGap { get; set; } = 4;

    // Barre de vie.
    public int Width { get; set; } = 180;
    public int Height { get; set; } = 16;
    public string Texture { get; set; } = string.Empty;
    public Vector4 Color { get; set; } = new(0.78f, 0.28f, 0.25f, 1f);
    public Vector4 IdleColor { get; set; } = new(0.83f, 0.69f, 0.24f, 1f);
    public Vector4 BackColor { get; set; } = new(0x3B / 255f, 0x3B / 255f, 0x3F / 255f, 0.9f);
    public Vector4 ShieldColor { get; set; } = new(1, 1, 1, 0.35f);
    public ShieldLook Shield { get; set; } = new();
    public bool Border { get; set; } = true;
    public int BorderWidth { get; set; } = 1;
    public Vector4 BorderColor { get; set; } = new(0, 0, 0, 1);

    // Cible.
    public int TargetScale { get; set; } = 120;
    public bool TargetBorder { get; set; } = true;
    // La vie glisse vers sa nouvelle valeur.
    public bool Smooth { get; set; } = true;
    public int TargetBorderWidth { get; set; } = 2;
    public Vector4 TargetBorderColor { get; set; } = Vector4.One;

    // Tags des textes. Nuls : ceux qui correspondent aux anciens formats.
    public string? NameTag { get; set; }
    public string? LevelTag { get; set; }
    public string? PercentTag { get; set; }
    public string? ValueTag { get; set; }
    public string? DistanceTag { get; set; }
    public string? VictimTag { get; set; }
    public string? CastTag { get; set; }
    public string? CastTimeTag { get; set; }
    public string? CastTargetTag { get; set; }
    [Newtonsoft.Json.JsonIgnore] public string LevelShown => LevelTag ?? (LevelWord ? "Niv. [niveau]" : "[niveau]");
    [Newtonsoft.Json.JsonIgnore] public string PercentShown => PercentTag ?? (PercentDecimal ? "[pourcent:precis]" : "[pourcent]");
    [Newtonsoft.Json.JsonIgnore] public string ValueShown => ValueTag ?? ValueFormat switch { 1 => "[valeur]", 2 => "[valeur:court] / [max:court]", 3 => "[valeur] / [max]", _ => "[valeur:court]" };
    // Textes ajoutés.
    public List<FrameText>? Texts { get; set; }

    // Textes. Nuls : pas encore créés, Ready les reprend des anciens réglages.
    public bool CutName { get; set; }
    public CdText? Level { get; set; }
    public bool LevelWord { get; set; } = true;
    public bool ShowPercent { get; set; }
    public CdText? Percent { get; set; }
    public Align PercentAlign { get; set; } = Align.Start;
    public bool PercentDecimal { get; set; }
    public bool ShowValue { get; set; }
    public CdText? Value { get; set; }
    public Align ValueAlign { get; set; } = Align.End;
    // 0 : 54,0k, 1 : 54 000, 2 : 54,0k / 100,0k, 3 : 54 000 / 100 000.
    public int ValueFormat { get; set; }
    public bool ShowDistance { get; set; }
    public Align DistanceAlign { get; set; } = Align.End;
    public CdText Distance { get; set; } = new() { Font = Fonts.Expressway, Points = 14 };
    // Nom de celui que l'ennemi vise, sous la nameplate.
    public bool ShowVictim { get; set; }
    public Align VictimAlign { get; set; } = Align.Center;
    public CdText Victim { get; set; } = new() { Font = Fonts.Expressway, Points = 14 };
    // Icône de quête ou de marque (taille 0 : pas encore calculée).
    public int MarkerSize { get; set; }
    public bool MarkerFate { get; set; } = true;
    public bool MarkerHunt { get; set; } = true;
    // Icône que le jeu met devant le nom : rang de l'ennemi.
    public bool MarkerRank { get; set; } = true;
    // Ancien réglage.
    public bool MarkerAbove { get; set; }
    // Place des badges contre la barre, sans lien avec le nom (nulle : ancien réglage, converti une fois).
    public FramePlace? MarkerPlace { get; set; }
    public Align MarkerAlign { get; set; } = Align.Start;
    public int MarkerX { get; set; }
    public int MarkerY { get; set; }

    // Effets de l'ennemi (les réglages « Effect… » plus bas sont les anciens).
    public FrameEffects? Debuffs { get; set; }
    public FrameEffects Buffs { get; set; } = new() { Show = false, Place = FramePlace.Right };

    // Incantation : chaque texte a son style.
    public string? CastTexture { get; set; }
    public Vector4? CastBack { get; set; }
    public Align CastNameAlign { get; set; } = Align.Start;
    public CdText? CastTime { get; set; }
    public Align CastTimeAlign { get; set; } = Align.End;
    public bool ShowCastTarget { get; set; }
    public Align CastTargetAlign { get; set; } = Align.Center;
    public CdText CastTarget { get; set; } = new() { Font = Fonts.Expressway, Points = 14 };
    public int CastIconSize { get; set; }
    public bool CastIconRight { get; set; }
    public int CastIconX { get; set; }
    public int CastIconY { get; set; }

    // Réglages ajoutés après coup : au premier passage, ils donnent exactement le même affichage que les anciens.
    public void Ready()
    {
        Level ??= Name.Copy();
        if (Percent == null || Value == null)
        {
            Percent = Health.Copy();
            Value = Health.Copy();
            (Percent.X, Percent.Y, Value.X, Value.Y) = (Health.X, Health.Y, Health.X, Health.Y);
            ShowPercent = ShowHealth && HealthFormat <= 1;
            ShowValue = ShowHealth && HealthFormat != 1;
            ValueFormat = HealthFormat == 3 ? 2 : 0;
            if (HealthFormat != 0) PercentAlign = ValueAlign = Align.Center;
        }

        if (MarkerSize <= 0) MarkerSize = Math.Clamp((int)MathF.Round((Name.Points + 2) * 1.4f), 8, 100);
        Debuffs ??= new FrameEffects
        {
            Show = ShowEffects, OnlyMine = OnlyMine, HidePermanent = false, Size = EffectSize, Gap = EffectGap, Max = EffectMax, X = EffectX, Y = EffectY,
            Place = FramePlace.Above, Align = Align.Center, ShowTime = ShowEffectTime, Time = EffectTime, Low = EffectLow, LowColor = EffectLowColor,
        };
        if (MarkerPlace == null)
        {
            // Même endroit qu'avant pour un nom à gauche ; au-dessus : par-dessus le nom et les débuffs.
            var line = Name.Points + 2;
            if (MarkerAbove)
            {
                MarkerAlign = Align.Center;
                if (ShowName) MarkerY -= line;
                if (Debuffs is { Show: true, Place: FramePlace.Above }) MarkerY -= Debuffs.Size + 3;
            }
            else
            {
                MarkerX += 1;
                MarkerY -= (line + Height) / 2;
            }

            MarkerPlace = MarkerAbove ? FramePlace.Above : FramePlace.Left;
        }

        CastTexture ??= Texture;
        CastBack ??= BackColor;
        if (CastTime == null) { CastTime = Cast.Copy(); (CastTime.X, CastTime.Y) = (Cast.X, Cast.Y); }
        if (CastIconSize <= 0) CastIconSize = Math.Clamp(Height + CastGap + CastHeight, 8, 150);
    }

    public bool ShowName { get; set; } = true;
    public bool ShowLevel { get; set; } = true;
    public bool ShowMarker { get; set; } = true;
    public Align NameAlign { get; set; } = Align.Center;
    public CdText Name { get; set; } = new() { Font = Fonts.Expressway, Points = 18 };
    public bool ShowHealth { get; set; } = true;
    // 0 : pourcentage à gauche et valeur à droite, 1 : pourcentage, 2 : valeur, 3 : valeur / maximum.
    public int HealthFormat { get; set; }
    public CdText Health { get; set; } = new() { Font = Fonts.Expressway, Points = 15 };

    // Débuffs, au-dessus du nom.
    public bool ShowEffects { get; set; } = true;
    public bool OnlyMine { get; set; } = true;
    public int EffectSize { get; set; } = 28;
    public int EffectGap { get; set; } = 3;
    public int EffectMax { get; set; } = 6;
    public int EffectX { get; set; }
    public int EffectY { get; set; }
    public bool ShowEffectTime { get; set; } = true;
    public CdText EffectTime { get; set; } = new() { Font = Fonts.Expressway, Points = 16 };
    public int EffectLow { get; set; } = 5;
    public Vector4 EffectLowColor { get; set; } = new(1f, 0.45f, 0.38f, 1f);

    // Incantation, sous la barre de vie.
    public bool ShowCast { get; set; } = true;
    public int CastHeight { get; set; } = 14;
    public int CastGap { get; set; } = 3;
    public Vector4 CastColor { get; set; } = new(0.55f, 0.55f, 0.58f, 1f);
    public Vector4 InterruptColor { get; set; } = new(0.88f, 0.66f, 0.18f, 1f);
    public bool ShowCastIcon { get; set; }
    public bool ShowCastName { get; set; } = true;
    public bool ShowCastTime { get; set; } = true;
    public CdText Cast { get; set; } = new() { Font = Fonts.Expressway, Points = 14 };

    // Distance (en mètres) et transparence (en %).
    public int MaxDistance { get; set; } = 50;
    // Les ennemis en combat avec moi restent au bord de l'écran quand la caméra ne les voit plus.
    public bool StayOnScreen { get; set; } = true;
    // Ma portée : au-delà, la nameplate devient transparente (0, ancien réglage : 30 m).
    public int Range { get; set; } = 30;
    public int RangeAlpha { get; set; } = 60;
    public int OtherAlpha { get; set; } = 85;
    public int IdleAlpha { get; set; } = 100;
    // Derrière un mur (0 : masquée).
    public int WallAlpha { get; set; }

    // Nul tant qu'elles n'ont pas été créées : une liste déjà remplie serait doublée au chargement.
    public List<PlateRule>? Rules { get; set; }

    // Jamais enregistrée : relue en plus de Rules, elle doublerait les conditions à chaque chargement.
    [Newtonsoft.Json.JsonIgnore] public List<PlateRule> AllRules => Rules ??= new List<PlateRule>
    {
        new() { Type = PlateRuleType.Aggro, Role = PlateRole.NotTank, Color = new Vector4(0.88f, 0.48f, 0.12f, 1f) },
        new() { Type = PlateRuleType.NoAggro, Role = PlateRole.Tank, Color = new Vector4(0.72f, 0.32f, 0.85f, 1f) },
    };
}

public sealed partial class Overlay
{
    // Mémoire d'un ennemi d'une image à l'autre : ce qui coûte cher n'est relu que de temps en temps.
    private sealed class PlateMemory
    {
        public double Seen, WallAt = -1, AttackAt = -1;
        public bool Wall, Attackable;
        public float Alpha, Lift;
        public Vector2 Corner; // coin dessiné à l'image précédente
        // Noms : hauteur au-dessus du personnage, place voulue et vitesse à l'image précédente, et s'il est posé.
        public float Height, Speed;
        public Vector2 Wanted;
        public bool Resting;
        public double PlacedAt = -10;
    }

    private readonly record struct PlateEffect(uint Icon, float Left, bool Mine, int Count = 0, int Most = 0);

    // Tout ce qu'une nameplate affiche à cet instant.
    private sealed class Plate
    {
        public ulong Id;
        public IGameObject? Object;
        public Vector2 Foot;
        public string Name = string.Empty, Victim = string.Empty, CastTarget = string.Empty;
        public int Level;
        public List<uint> Badges = new();
        public float Hp, MaxHp, Shield, Distance, Alpha = 1, Scale = 1, Lift;
        public bool IsTarget, InCombat, Stay;
        public Vector4 Color, BorderColor, NameColor;
        public float BorderWidth;
        public List<PlateEffect> Effects = new(), Buffs = new();
        public (string Name, uint Icon, float Now, float Total, bool Interruptible)? Cast;
        public Vector2 Min, Max;
        public Vector2 ClickMin, ClickMax; // nom, barre et incantation
    }

    private readonly Dictionary<ulong, PlateMemory> plateMemory = new();
    // Ennemis dont la nameplate du jeu est remplacée, et instant du dernier dessin.
    private readonly HashSet<nint> plateOwners = new();
    private double platesAt = -10;
    // Morceaux de nameplates du jeu rendus transparents, avec leur opacité d'avant.
    private readonly Dictionary<nint, byte> plateHidden = new();

    private void StartNameplates()
    {
        Plugin.AddonLifecycle.RegisterListener(AddonEvent.PreDraw, "NamePlate", HideGamePlates);
        Plugin.AddonLifecycle.RegisterListener(AddonEvent.PreFinalize, "NamePlate", ForgetGamePlates);
        StartPlateClicks();
    }

    private void StopNameplates()
    {
        plateHook?.Dispose();
        plateNodes.Clear();
        plateSpots.Clear();
        Plugin.AddonLifecycle.UnregisterListener(HideGamePlates);
        Plugin.AddonLifecycle.UnregisterListener(ForgetGamePlates);
        plateOwners.Clear();
        RestoreGamePlates();
    }

    private void ForgetGamePlates(AddonEvent type, AddonArgs args)
    {
        plateHidden.Clear();
        plateNodes.Clear();
    }

    // Le nom et la barre du jeu deviennent transparents, sans être retirés : ils gardent leur clic pour cibler.
    // Son icône de quête reste : c'est la seule, JolieAuras n'en dessine pas.
    private unsafe void HideGamePlates(AddonEvent type, AddonArgs args)
    {
        ListenPlateClicks();
        plateNodes.Clear();
        var addon = (AddonNamePlate*)args.Addon.Address;
        var ui = UIModule.Instance();
        if (addon == null || addon->NamePlateObjectArray == null || ui == null) return;
        var module = ui->GetUI3DModule();
        if (module == null) return;

        Span<bool> ours = stackalloc bool[AddonNamePlate.NumNamePlateObjects];
        var slots = ours.Length;
        // Interface cachée, cinématique, option coupée : celles du jeu reviennent.
        var replaced = (Config.Nameplates.Enabled || Config.People.Enabled) && ImGui.GetTime() - platesAt < 0.3;
        if (replaced || Config.HideTalkingNames)
        {
            var infos = module->NamePlateObjectInfoPointers;
            var count = Math.Min(infos.Length, module->NamePlateObjectInfoCount);
            for (var i = 0; i < count; i++)
            {
                var info = infos[i].Value;
                if (info == null || info->GameObject == null || info->NamePlateIndex >= slots) continue;
                if (!replaced || !plateOwners.Contains((nint)info->GameObject))
                {
                    // Une barre d'ennemi reste, même s'il parle.
                    ours[info->NamePlateIndex] |= info->NamePlateObjectKind != UIObjectKind.BattleNpcEnemy && Talks(info->GameObject);
                    continue;
                }

                ours[info->NamePlateIndex] = true;
                ref var slot = ref addon->NamePlateObjectArray[info->NamePlateIndex];
                if (slot.NameplateCollision != null) plateNodes[(nint)slot.NameplateCollision] = (nint)info->GameObject;
            }
        }

        for (var i = 0; i < slots; i++) FadePlate(ref addon->NamePlateObjectArray[i], ours[i]);
    }

    private unsafe void FadePlate(ref AddonNamePlate.NamePlateObject slot, bool hide)
    {
        if (slot.RootComponentNode == null || slot.RootComponentNode->Component == null || (!hide && plateHidden.Count == 0)) return;
        ref var parts = ref slot.RootComponentNode->Component->UldManager;
        for (var i = 0; i < parts.NodeListCount; i++)
        {
            var node = parts.NodeList[i];
            if (node == null || node == (AtkResNode*)slot.MarkerIcon) continue;
            // Le nom a son conteneur ; la barre de vie est faite d'images posées à côté.
            if (node != slot.NameContainer && (node->Type != NodeType.Image || IsUnder(node, slot.NameContainer))) continue;
            if (hide)
            {
                plateHidden.TryAdd((nint)node, node->Color.A);
                node->SetAlpha(0);
            }
            else if (plateHidden.Remove((nint)node, out var before)) node->SetAlpha(before == 0 ? (byte)255 : before);
        }

        static bool IsUnder(AtkResNode* node, AtkResNode* parent) => parent != null && node->ParentNode == parent;
    }

    private unsafe void RestoreGamePlates()
    {
        var addon = (AddonNamePlate*)Plugin.GameGui.GetAddonByName("NamePlate").Address;
        if (addon == null || addon->NamePlateObjectArray == null) return;
        for (var i = 0; i < AddonNamePlate.NumNamePlateObjects; i++) FadePlate(ref addon->NamePlateObjectArray[i], false);
        plateHidden.Clear();
    }

    private void DrawNameplates(IBattleChara player, List<(Vector2 Min, Vector2 Max)> covers, ref nint hovered)
    {
        plateOwners.Clear();
        plateSpots.Clear();
        var time = ImGui.GetTime();
        foreach (var gone in plateMemory.Where(m => time - m.Value.Seen > 2).Select(m => m.Key).ToList()) plateMemory.Remove(gone);
        if (!Config.Nameplates.Enabled && !Config.People.Enabled) return;
        DrawPeople(player, covers, time);
        // Les ennemis après : ils passent devant.
        DrawEnemies(player, covers, time);
        if (plateSpots.Count == 0) return;
        hovered = PlateUnder(ImGui.GetMousePos() - ImGui.GetMainViewport().Pos).Address;
        ClickPlates(time);
    }

    private void DrawEnemies(IBattleChara player, List<(Vector2 Min, Vector2 Max)> covers, double time)
    {
        var config = Config.Nameplates;
        if (!config.Enabled) return;
        config.Ready();
        platesAt = time;
        var plates = ReadPlates(config, player, time);
        if (Away("Nameplates")) return; // lues quand même : celles du jeu restent cachées aussi

        var scale = ImGuiHelpers.GlobalScale;
        foreach (var plate in plates) Measure(config, plate, scale);
        var screen = ImGui.GetMainViewport();
        foreach (var plate in plates)
            if (plate.Stay) Contain(plate, screen.Pos, screen.Pos + screen.Size);
        if (config.Stack) Unstack(config, plates, scale, screen.Pos.Y, screen.Pos.Y + screen.Size.Y);
        if (plates.Count == 0) return;

        var viewport = ImGui.GetMainViewport();
        ImGuiHelpers.ForceNextWindowMainViewport();
        ImGui.SetNextWindowPos(viewport.Pos, ImGuiCond.Always);
        ImGui.SetNextWindowSize(viewport.Size, ImGuiCond.Always);
        ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, Vector2.Zero);
        if (ImGui.Begin("##jolienameplates", ImGuiWindowFlags.NoDecoration | ImGuiWindowFlags.NoBackground | ImGuiWindowFlags.NoInputs | ImGuiWindowFlags.NoSavedSettings | ImGuiWindowFlags.NoFocusOnAppearing | ImGuiWindowFlags.NoNav | ImGuiWindowFlags.NoMove | ImGuiWindowFlags.NoBringToFrontOnFocus))
        {
            PlatesOverDelvUi();
            // Les plus lointaines d'abord, la cible en dernier : elle passe devant.
            foreach (var plate in plates.OrderBy(p => p.IsTarget).ThenByDescending(p => p.Distance))
            {
                var up = new Vector2(0, plate.Lift);
                Vector2 min = plate.Min - up, max = plate.Max - up;
                if (plate.Alpha < 0.02f || covers.Any(c => min.X < c.Max.X && max.X > c.Min.X && min.Y < c.Max.Y && max.Y > c.Min.Y)) continue;
                ImGui.PushStyleVar(ImGuiStyleVar.Alpha, plate.Alpha);
                DrawPlate(config, plate, scale);
                ImGui.PopStyleVar();
                // La dernière dessinée est devant.
                if (plate.Object is { } npc) plateSpots.Add((npc.Address, npc.GameObjectId, plate.ClickMin - viewport.Pos, plate.ClickMax - viewport.Pos));
            }
        }

        ImGui.End();
        ImGui.PopStyleVar();
    }

    // Nos nameplates restent derrière nos autres modules, et tout ce que DelvUI affiche passe derrière elles.
    private static unsafe void PlatesOverDelvUi()
    {
        var plates = ImGuiP.GetCurrentWindow();
        ref var windows = ref ImGui.GetCurrentContext().Windows;
        for (var i = 0; i < windows.Size; i++)
        {
            var other = windows[i];
            if (other.Handle == plates.Handle) break;
            if (other.RootWindow.Handle != other.Handle || !Named(other, "##jolie"u8) || Named(other, "##joliepersonnes"u8)) continue;
            ImGuiP.BringWindowToDisplayBehind(plates, other);
            break;
        }

        // De l'arrière vers l'avant : DelvUI garde son propre ordre. Ses fenêtres de réglages ne bougent pas.
        List<ImGuiWindowPtr>? moved = null;
        for (var i = ImGuiP.FindWindowDisplayIndex(plates) + 1; i < windows.Size; i++)
        {
            var other = windows[i];
            if (other.RootWindow.Handle == other.Handle && (other.Flags & ImGuiWindowFlags.NoBringToFrontOnFocus) != 0
                && (Named(other, "DelvUI_HUD"u8) || (Named(other, "DelvUI_"u8) && Named(other, "Config_"u8)))) (moved ??= new()).Add(other);
        }

        if (moved == null) return;
        foreach (var other in moved) ImGuiP.BringWindowToDisplayBehind(other, plates);
    }

    private static unsafe bool Named(ImGuiWindowPtr window, ReadOnlySpan<byte> part) =>
        System.Runtime.InteropServices.MemoryMarshal.CreateReadOnlySpanFromNullTerminated(window.Name).IndexOf(part) >= 0;

    // Ennemi à terre. Une fois mort, le jeu dit qu'on ne peut plus l'attaquer : on garde ce qu'on savait de lui vivant.
    private bool DeadEnemy(IBattleNpc npc, double time)
    {
        if (!npc.IsDead && npc.CurrentHp > 0) return false;
        if (!plateMemory.TryGetValue(npc.GameObjectId, out var memory)) return npc.StatusFlags.HasFlag(StatusFlags.Hostile);
        memory.Seen = time;
        return memory.Attackable || npc.StatusFlags.HasFlag(StatusFlags.Hostile);
    }

    private unsafe List<Plate> ReadPlates(NameplateConfig config, IBattleChara player, double time)
    {
        var plates = new List<Plate>();
        // En JcJ, on laisse l'affichage du jeu.
        if (Plugin.ClientState.IsPvP) return plates;

        var threat = new Dictionary<uint, int>();
        var state = UIState.Instance();
        if (state != null)
            for (var i = 0; i < Math.Min(state->Hater.HaterCount, state->Hater.Haters.Length); i++)
                threat[state->Hater.Haters[i].EntityId] = state->Hater.Haters[i].Enmity;

        if (config.ShowMarker)
        {
            ReadGameBadges();
            if (config.MarkerHunt) ReadHunted(player, time);
        }

        var target = Plugin.Targets.Target?.GameObjectId ?? 0;
        var focus = Plugin.Targets.FocusTarget?.GameObjectId ?? 0;
        var role = player.ClassJob.Value.Role; // 1 tank, 2 corps à corps, 3 distance, 4 soigneur
        var range = config.Range > 0 ? config.Range : 30;
        var actions = ActionManager.Instance();
        var step = Math.Clamp(ImGui.GetIO().DeltaTime * 10, 0, 1);

        foreach (var thing in Plugin.Objects)
        {
            if (thing is not IBattleNpc npc || npc.BattleNpcKind is not (BattleNpcSubKind.Combatant or BattleNpcSubKind.BNpcPart)) continue;
            // Mort, en attendant qu'il disparaisse : ni notre nameplate, ni celle du jeu.
            if (npc.Address != nint.Zero && DeadEnemy(npc, time)) plateOwners.Add(npc.Address);
            if (npc.IsDead || npc.CurrentHp == 0 || !npc.IsTargetable || npc.Address == nint.Zero) continue;
            var id = npc.GameObjectId;
            if (!plateMemory.TryGetValue(id, out var memory)) plateMemory[id] = memory = new PlateMemory();
            memory.Seen = time;

            var raw = (GameObjectStruct*)npc.Address;
            // Attaquable (action 7 : attaque automatique) : écarte les alliés que le jeu range avec les ennemis.
            if (time - memory.AttackAt > 1)
            {
                memory.AttackAt = time;
                memory.Attackable = actions != null && ActionManager.CanUseActionOnTarget(7, raw);
            }

            if (!memory.Attackable) continue;
            plateOwners.Add(npc.Address);

            var hated = threat.TryGetValue(npc.EntityId, out var enmity);
            var fighting = hated || npc.StatusFlags.HasFlag(StatusFlags.InCombat);
            var isTarget = id == target;
            if (config.OnlyInCombat && !fighting && !isTarget) continue;

            var away = MathF.Max(0, new Vector2(player.Position.X - npc.Position.X, player.Position.Z - npc.Position.Z).Length() - player.HitboxRadius - npc.HitboxRadius);
            if (away > config.MaxDistance && !isTarget) continue;

            FFXIVClientStructs.FFXIV.Common.Math.Vector3 spot = default;
            raw->GetNamePlateWorldPosition(&spot);
            Vector3 world = spot;
            if (world == Vector3.Zero) world = npc.Position + new Vector3(0, raw->GetHeight() + 0.4f, 0);
            var front = Plugin.GameGui.WorldToScreen(world, out var foot, out var seen);
            var stay = config.StayOnScreen && (hated || (isTarget && fighting));
            if (!(front && seen))
            {
                if (!stay) { memory.Alpha = 0; continue; }
                var screen = ImGui.GetMainViewport();
                foot = EdgeSpot(foot, front, screen.Pos, screen.Size);
                // Hors de la vue, un mur entre lui et la caméra ne veut rien dire.
                (memory.Wall, memory.WallAt) = (false, time);
            }
            else if (time - memory.WallAt > 0.15)
            {
                memory.WallAt = time;
                memory.Wall = !isTarget && BehindWall(world) && BehindWall(npc.Position + new Vector3(0, MathF.Max(0.5f, raw->GetHeight() / 2), 0));
            }

            var outOfRange = away > range;
            var alpha = 1f;
            if (!isTarget)
            {
                if (target != 0) alpha *= config.OtherAlpha / 100f;
                if (!fighting) alpha *= config.IdleAlpha / 100f;
                if (memory.Wall) alpha *= config.WallAlpha / 100f;
            }

            if (outOfRange) alpha *= config.RangeAlpha / 100f;
            memory.Alpha += (alpha - memory.Alpha) * step;
            if (memory.Alpha < 0.02f) continue;

            var plate = new Plate
            {
                Id = id,
                Object = npc,
                Foot = foot,
                Name = npc.Name.TextValue,
                Level = npc.Level,
                Badges = BadgesOf(config, npc),
                Hp = npc.CurrentHp,
                MaxHp = MathF.Max(1, npc.MaxHp),
                Shield = npc.ShieldPercentage / 100f,
                Distance = away,
                Alpha = memory.Alpha,
                Scale = isTarget ? config.TargetScale / 100f : 1,
                IsTarget = isTarget,
                InCombat = fighting,
                Stay = stay,
            };
            if (npc.IsCasting && npc.TotalCastTime > 0)
            {
                var (name, icon) = CastLook(new Cast((byte)npc.CastActionType, npc.CastActionId, 0, 0, 0));
                plate.Cast = (name.Length > 0 ? name : "Incantation", icon, npc.CurrentCastTime, npc.TotalCastTime, npc.IsCastInterruptible);
            }

            ReadEffects(config, plate, npc, player);
            // Aggro : 100 % d'inimitié ; à défaut de liste (ennemi hors groupe), celui qu'il vise.
            var aggro = hated ? enmity >= 100 : fighting && npc.TargetObjectId == player.GameObjectId;
            ColorPlate(config, plate, rule => rule.Type switch
            {
                PlateRuleType.Aggro => aggro,
                PlateRuleType.NoAggro => fighting && !aggro,
                PlateRuleType.Threat => hated && enmity >= rule.Value,
                PlateRuleType.OtherTank => !aggro && npc.TargetObject is IBattleChara other && other.GameObjectId != player.GameObjectId && other.ClassJob.RowId != 0 && other.ClassJob.Value.Role == 1,
                PlateRuleType.MyEffect => PlateEffectLeft(npc, player, rule.Id, true) != null,
                PlateRuleType.MyEffectMissing => PlateEffectLeft(npc, player, rule.Id, true) == null,
                PlateRuleType.MyEffectEnding => PlateEffectLeft(npc, player, rule.Id, true) is { } left && left > 0 && left <= rule.Value,
                PlateRuleType.AnyEffect => PlateEffectLeft(npc, player, rule.Id, false) != null,
                PlateRuleType.HealthBelow => plate.Hp / plate.MaxHp * 100 <= rule.Value,
                PlateRuleType.Casting => plate.Cast != null,
                PlateRuleType.Interruptible => plate.Cast is { Interruptible: true },
                PlateRuleType.CastOnMe => plate.Cast != null && npc.CastTargetObjectId == player.GameObjectId,
                PlateRuleType.IsTarget => isTarget,
                PlateRuleType.IsFocus => id == focus,
                PlateRuleType.OutOfRange => outOfRange,
                PlateRuleType.OutOfCombat => !fighting,
                PlateRuleType.NameContains => rule.Text.Trim().Length > 0 && GameData.Found(plate.Name, rule.Text),
                // Seulement ma cible et les ennemis en combat ; jamais ceux qui n'ont ni dos ni flanc.
                PlateRuleType.FromFront or PlateRuleType.FromFlank or PlateRuleType.FromBack => (fighting || isTarget) && HasSides(npc) && SideOf(player, npc) == rule.Type,
                _ => false,
            }, role, player.ClassJob.RowId);
            plates.Add(plate);
        }

        return plates;
    }

    // Couleurs de base, puis première règle vraie pour chaque partie.
    private static void ColorPlate(NameplateConfig config, Plate plate, Func<PlateRule, bool> holds, byte role, uint job)
    {
        plate.Color = plate.InCombat ? config.Color : config.IdleColor;
        plate.NameColor = config.Name.Color;
        var marked = plate.IsTarget && config.TargetBorder;
        plate.BorderColor = marked ? config.TargetBorderColor : config.BorderColor;
        plate.BorderWidth = marked ? config.TargetBorderWidth : config.Border ? config.BorderWidth : 0;

        bool bar = false, border = false, name = false;
        foreach (var rule in config.AllRules)
        {
            if (rule.Part switch { PlatePart.Health => bar, PlatePart.Border => border, _ => name }) continue;
            if (!rule.Fits(role, job) || !holds(rule)) continue;
            switch (rule.Part)
            {
                case PlatePart.Health: plate.Color = rule.Color; bar = true; break;
                case PlatePart.Border: plate.BorderColor = rule.Color; plate.BorderWidth = MathF.Max(plate.BorderWidth, MathF.Max(1, config.BorderWidth)); border = true; break;
                default: plate.NameColor = rule.Color; name = true; break;
            }
        }
    }

    // Où je me trouve autour de l'ennemi : 90° devant lui, 90° derrière, le reste sur ses flancs.
    private static PlateRuleType SideOf(IBattleChara player, IBattleChara target)
    {
        var angle = MathF.Atan2(player.Position.X - target.Position.X, player.Position.Z - target.Position.Z) - target.Rotation;
        var turn = MathF.Abs(MathF.IEEERemainder(angle, 2 * MathF.PI));
        return turn < MathF.PI / 4 ? PlateRuleType.FromFront : turn > 3 * MathF.PI / 4 ? PlateRuleType.FromBack : PlateRuleType.FromFlank;
    }

    // Faux pour un ennemi au cercle entier, que l'on frappe toujours au bon endroit.
    private static bool HasSides(IBattleNpc npc) =>
        !Plugin.DataManager.GetExcelSheet<Lumina.Excel.Sheets.BNpcBase>().TryGetRow(npc.BaseId, out var row) || !row.IsOmnidirectional;

    // Posé par moi, ou par mon familier.
    private static bool FromMe(uint source, IBattleChara player) =>
        source == player.EntityId || (source is not (0 or 0xE0000000) && Plugin.Objects.SearchByEntityId(source)?.OwnerId == player.EntityId);

    private static bool Harmful(uint id) =>
        Plugin.DataManager.GetExcelSheet<Lumina.Excel.Sheets.Status>().TryGetRow(id, out var row) && row.StatusCategory == 2;

    // Temps restant de l'effet cherché, ou nul s'il est absent (id 0 : n'importe quel débuff).
    private static float? PlateEffectLeft(IBattleChara npc, IBattleChara player, uint id, bool mine)
    {
        var name = id != 0 ? StatusName(id) : string.Empty;
        float? best = null;
        foreach (var status in npc.StatusList)
        {
            if (status.StatusId == 0 || (mine && !FromMe(status.SourceId, player))) continue;
            if (id == 0 ? !Harmful(status.StatusId) : status.StatusId != id && (name.Length == 0 || StatusName(status.StatusId) != name)) continue;
            var left = MathF.Abs(status.RemainingTime);
            // Plusieurs effets : c'est le premier à finir qui compte.
            if (best == null || left < best) best = left;
        }

        return best;
    }

    private static void ReadEffects(NameplateConfig config, Plate plate, IBattleChara npc, IBattleChara player)
    {
        if (config.Debuffs is not { } debuffs || (!debuffs.Show && !config.Buffs.Show)) return;
        var sheet = Plugin.DataManager.GetExcelSheet<Lumina.Excel.Sheets.Status>();
        foreach (var status in npc.StatusList)
        {
            if (status.StatusId == 0 || !sheet.TryGetRow(status.StatusId, out var row) || row.Icon == 0) continue;
            var harmful = row.StatusCategory == 2;
            var wanted = harmful ? debuffs : config.Buffs;
            if (!wanted.Show) continue;
            var mine = FromMe(status.SourceId, player);
            var left = MathF.Abs(status.RemainingTime);
            if ((wanted.OnlyMine && !mine) || (wanted.HidePermanent && (left is <= 0 or > 600 || row.IsPermanent))) continue;
            // Effet à charges : l'icône du jeu qui porte leur nombre.
            var stacks = row.MaxStacks > 1 ? Math.Clamp((int)status.Param, 1, row.MaxStacks) - 1 : 0;
            (harmful ? plate.Effects : plate.Buffs).Add(new PlateEffect(row.Icon + (uint)stacks, left, mine, row.MaxStacks > 1 ? stacks + 1 : 0, row.MaxStacks));
        }

        plate.Effects = Sort(plate.Effects, debuffs.Max);
        plate.Buffs = Sort(plate.Buffs, config.Buffs.Max);

        // Les miens d'abord, puis ceux qui finissent le plus tôt ; sans durée, à la fin.
        static List<PlateEffect> Sort(List<PlateEffect> list, int most) =>
            list.OrderByDescending(e => e.Mine).ThenBy(e => e.Left <= 0).ThenBy(e => e.Left).Take(Math.Clamp(most, 1, 30)).ToList();
    }

    // Vrai quand le décor se trouve entre la caméra et ce point.
    private static unsafe bool BehindWall(Vector3 point)
    {
        var cameras = CameraManager.Instance();
        if (cameras == null) return false;
        var camera = cameras->GetActiveCamera();
        if (camera == null) return false;
        Vector3 eye = camera->SceneCamera.Position;
        var way = point - eye;
        var length = way.Length();
        return length > 1 && BGCollisionModule.RaycastMaterialFilter(eye, way / length, out _, length - 0.5f);
    }

    private static Plate SamplePlate(NameplateConfig config, int level, bool target, bool fighting)
    {
        var viewport = ImGui.GetMainViewport();
        var plate = new Plate
        {
            Foot = viewport.Pos + new Vector2(viewport.Size.X / 2, viewport.Size.Y * 0.3f),
            Name = "Ennemi d'exemple", Victim = "Ma cible", CastTarget = "Cible du sort", Distance = 12, Level = level, Hp = 54000, MaxHp = 100000, Shield = 0.15f, IsTarget = target, InCombat = fighting, Scale = target ? config.TargetScale / 100f : 1,
            Cast = !fighting ? null : ("Incantation", 0, (float)(ImGui.GetTime() % 3), 3, true),
        };
        if (config.MarkerRank) plate.Badges.Add(61707);
        if (config.MarkerFate) plate.Badges.Add(60501);
        if (config.MarkerHunt) plate.Badges.Add(HuntIcon);
        foreach (var (id, left, buff) in new[] { (1200u, 18f, false), (1201u, 4f, false), (49u, 25f, true) })
            if ((buff ? config.Buffs.Show : config.Debuffs?.Show == true) && Plugin.DataManager.GetExcelSheet<Lumina.Excel.Sheets.Status>().TryGetRow(id, out var row) && row.Icon != 0)
                (buff ? plate.Buffs : plate.Effects).Add(new PlateEffect(row.Icon, left, true, id == 1200 ? 3 : 0));
        ColorPlate(config, plate, _ => false, 0, 0);
        return plate;
    }

    // Place occupée, du haut des débuffs au bas de l'incantation : sert aux chevauchements.
    private void Measure(NameplateConfig config, Plate plate, float global)
    {
        var scale = global * plate.Scale;
        var width = config.Width * scale;
        var top = config.Height * scale;
        if (config.ShowName) top += config.Name.Points * plate.Scale + 2 * scale;
        var low = config.ShowCast && plate.Cast != null ? (config.CastGap + config.CastHeight) * scale : 0;
        foreach (var (wanted, count) in new[] { (config.Debuffs, plate.Effects.Count), (config.Buffs, plate.Buffs.Count) })
        {
            if (wanted == null || count == 0) continue;
            var high = wanted.Size * (Config.Mask ? 1 : 4 / 3f) * scale + 3 * scale;
            if (wanted.Place == FramePlace.Above) top += high;
            if (wanted.Place == FramePlace.Below) low = (config.ShowCast ? (config.CastGap + config.CastHeight) * scale : 0) + high;
        }

        if (config.ShowMarker && config.MarkerPlace == FramePlace.Above && plate.Badges.Count > 0) top = MathF.Max(top, (config.Height + config.MarkerSize + 3) * scale - config.MarkerY * global);
        plate.Foot += new Vector2(config.OffsetX, -config.OffsetY) * global;
        plate.Min = new Vector2(plate.Foot.X - width / 2, plate.Foot.Y - top);
        plate.Max = new Vector2(plate.Foot.X + width / 2, plate.Foot.Y + low);
    }

    // Point visé pour un ennemi hors de la vue. Derrière la caméra, il est poussé jusqu'au bord, du côté où il se trouve.
    private static Vector2 EdgeSpot(Vector2 at, bool front, Vector2 from, Vector2 size)
    {
        var way = (at - from - size / 2) / (size / 2);
        if (!float.IsFinite(way.X) || !float.IsFinite(way.Y)) way = new Vector2(0, 1);
        way = Vector2.Clamp(way, new Vector2(-10), new Vector2(10));
        var reach = MathF.Max(MathF.Abs(way.X), MathF.Abs(way.Y));
        if (!front && reach < 1) way = reach < 0.001f ? new Vector2(0, 1) : way / reach;
        return from + size / 2 + way * size / 2;
    }

    // Ramène toute la nameplate dans l'écran.
    private static void Contain(Plate plate, Vector2 from, Vector2 to)
    {
        const float edge = 6;
        var move = new Vector2(
            MathF.Max(0, from.X + edge - plate.Min.X) - MathF.Max(0, plate.Max.X - to.X + edge),
            MathF.Max(0, from.Y + edge - plate.Min.Y) - MathF.Max(0, plate.Max.Y - to.Y + edge));
        plate.Foot += move;
        plate.Min += move;
        plate.Max += move;
    }

    private void Unstack(NameplateConfig config, List<Plate> plates, float global, float screenTop, float screenLow)
    {
        var gap = config.StackGap * global;
        var step = Math.Clamp(ImGui.GetIO().DeltaTime * 12, 0, 1);
        var placed = new List<(Vector2 Min, Vector2 Max)>();
        // La cible garde sa place, puis les plus proches ; les autres montent.
        // Celle qui est montée le reste tant qu'elle n'est pas nettement plus proche (1 m) : deux ennemis côte à côte n'échangent pas sans arrêt.
        foreach (var plate in plates.OrderByDescending(p => p.IsTarget).ThenBy(p => p.Distance + (plateMemory.TryGetValue(p.Id, out var known) && known.Lift > 1 ? 1 : 0)))
        {
            var lift = 0f;
            for (var tries = 0; tries < 12; tries++)
            {
                float top = plate.Min.Y - lift, low = plate.Max.Y - lift;
                var hit = placed.Where(o => plate.Min.X < o.Max.X && plate.Max.X > o.Min.X && top < o.Max.Y + gap && low > o.Min.Y - gap).Select(o => (float?)o.Min.Y).Min();
                if (hit is not { } edge) break;
                lift += low - (edge - gap) + 0.5f;
            }

            // Plus de place en haut de l'écran : celle qui doit rester visible descend.
            if (plate.Stay && plate.Min.Y - lift < screenTop)
            {
                lift = 0;
                for (var tries = 0; tries < 12; tries++)
                {
                    float top = plate.Min.Y - lift, low = plate.Max.Y - lift;
                    var hit = placed.Where(o => plate.Min.X < o.Max.X && plate.Max.X > o.Min.X && top < o.Max.Y + gap && low > o.Min.Y - gap).Select(o => (float?)o.Max.Y).Max();
                    if (hit is not { } edge) break;
                    lift -= edge + gap - top + 0.5f;
                }

                if (plate.Max.Y - lift > screenLow) lift = 0;
            }

            placed.Add((plate.Min - new Vector2(0, lift), plate.Max - new Vector2(0, lift)));
            if (!plateMemory.TryGetValue(plate.Id, out var memory)) { plate.Lift = lift; continue; }
            // Glissement en douceur, sinon elles sauteraient à chaque pas.
            memory.Lift += (lift - memory.Lift) * step;
            plate.Lift = memory.Lift;
        }
    }

    private void DrawPlate(NameplateConfig config, Plate plate, float global)
    {
        using var own = Looks.Of("nameplates");
        var draw = ImGui.GetWindowDrawList();
        var scale = global * plate.Scale;
        var size = new Vector2(MathF.Round(config.Width * scale), MathF.Max(2, MathF.Round(config.Height * scale)));
        var min = new Vector2(plate.Foot.X - size.X / 2, plate.Foot.Y - plate.Lift - size.Y);
        if (plateMemory.TryGetValue(plate.Id, out var memory)) min = memory.Corner = new Vector2(Steady(memory.Corner.X, min.X), Steady(memory.Corner.Y, min.Y));
        else min = new Vector2(Snap(min.X), Snap(min.Y));
        var max = min + size;
        var pad = 4 * scale;

        // Vie, puis bouclier par-dessus.
        var life = Math.Clamp(plate.Hp / plate.MaxHp, 0, 1);
        if (config.Smooth) life = Glide(config, plate.Id, 0, life);
        Looks.Ground(draw, min, max, ImGui.GetColorU32(config.BackColor));
        PlateFill(config.Texture, min, max, life, plate.Color);
        DrawShield(config.Shield, config.ShieldColor, plate.Shield, life, min, max, global);

        FrameEdge(true, min, max, plate.BorderWidth * global, plate.BorderColor, plate.BorderWidth > 0 && plate.BorderColor != config.BorderColor);

        var source = Source(plate);
        if (config.ShowPercent && config.Percent is { } percent)
            PlateText(percent, Fill(config.PercentShown, source), min, size, pad, config.PercentAlign, plate.Scale, percent.Color);
        if (config.ShowValue && config.Value is { } value)
            PlateText(value, Fill(config.ValueShown, source), min, size, pad, config.ValueAlign, plate.Scale, value.Color);

        var top = min.Y;
        var line = Snap(config.Name.Points * plate.Scale + 2 * scale);
        if (config.ShowDistance)
            PlateText(config.Distance, Fill(config.DistanceTag ?? "[distance]", source), new Vector2(min.X, top - line), new Vector2(size.X, line), 0, config.DistanceAlign, plate.Scale, config.Distance.Color);
        if (config.ShowName)
        {
            top -= line;
            // Niveau puis nom, chacun son style, alignés ensemble.
            var level = config.ShowLevel && plate.Level > 0 && config.Level != null ? Fill(config.LevelShown, source) + " " : string.Empty;
            var before = level.Length > 0 ? TextWidth(config.Level!, level, plate.Scale) : 0;
            float? room = config.CutName ? MathF.Max(0, size.X - before) : null;
            var name = Fill(config.NameTag ?? "[nom]", source);
            var wide = before + MathF.Min(TextWidth(config.Name, name, plate.Scale), room ?? float.MaxValue);
            var left = min.X + Snap(config.NameAlign switch { Align.Start => 0, Align.Center => (size.X - wide) / 2, _ => size.X - wide });
            // Une condition qui colore le nom colore aussi le niveau. Le décalage du nom emmène le niveau.
            if (level.Length > 0) PlateText(config.Level!, level, new Vector2(left + config.Name.X, top + config.Name.Y), new Vector2(before, line), 0, Align.Start, plate.Scale, plate.NameColor != config.Name.Color ? plate.NameColor : config.Level!.Color);
            PlateText(config.Name, name, new Vector2(left + Snap(before), top), new Vector2(wide - before, line), 0, Align.Start, plate.Scale, plate.NameColor, room);
        }

        (plate.ClickMin, plate.ClickMax) = (new Vector2(min.X, top), max);
        if (config.ShowCast && plate.Cast != null) plate.ClickMax.Y += Snap(config.CastGap * scale) + MathF.Max(2, Snap(config.CastHeight * scale));

        DrawBadges(config, plate.Badges, min, size, global, scale);

        // Au-dessus du nom, sous la place de l'incantation, ou de chaque côté de la barre.
        var below = max.Y + (config.ShowCast ? Snap(config.CastGap * scale) + MathF.Max(2, Snap(config.CastHeight * scale)) : 0);
        foreach (var (wanted, list) in new[] { (config.Debuffs, plate.Effects), (config.Buffs, plate.Buffs) })
        {
            if (wanted == null) continue;
            var side = wanted.Place is FramePlace.Above or FramePlace.Below;
            DrawEffects(wanted, list, side ? new Vector2(min.X, top) : min, side ? new Vector2(size.X, below - top) : size, global, plate.Scale);
        }

        if (config.ShowCastTarget && plate.Cast != null && Fill(config.CastTargetTag ?? "[cible:sort]", source) is { Length: > 0 } aimed)
            PlateText(config.CastTarget, aimed, new Vector2(min.X, below), new Vector2(size.X, Snap((config.CastTarget.Points + 4) * scale)), 0, config.CastTargetAlign, plate.Scale, config.CastTarget.Color);
        if (config.ShowCastTarget) below += Snap((config.CastTarget.Points + 4) * scale);
        if (config.ShowVictim && Fill(config.VictimTag ?? "[cible]", source) is { Length: > 0 } victim)
            PlateText(config.Victim, victim, new Vector2(min.X, below), new Vector2(size.X, Snap((config.Victim.Points + 4) * scale)), 0, config.VictimAlign, plate.Scale, config.Victim.Color);
        if (config.ShowVictim) below += Snap((config.Victim.Points + 4) * scale);
        DrawExtraTexts(config.Texts, source, new Vector2(min.X, top), new Vector2(size.X, below - top), min, size, pad, global, plate.Scale);

        if (!config.ShowCast || plate.Cast is not { } cast) return;
        var castMin = new Vector2(min.X, max.Y + MathF.Round(config.CastGap * scale));
        var castSize = new Vector2(size.X, MathF.Max(2, MathF.Round(config.CastHeight * scale)));
        var castMax = castMin + castSize;
        Looks.Ground(draw, castMin, castMax, ImGui.GetColorU32(config.CastBack ?? config.BackColor));
        PlateFill(config.CastTexture ?? config.Texture, castMin, castMax, Math.Clamp(cast.Now / cast.Total, 0, 1), cast.Interruptible ? config.InterruptColor : config.CastColor);
        FrameEdge(config.Border, castMin, castMax, config.BorderWidth * global, config.BorderColor);
        if (config.ShowCastIcon && cast.Icon != 0)
        {
            var side = Snap(config.CastIconSize * scale);
            var at = new Vector2(config.CastIconRight ? max.X + Snap(3 * scale) : min.X - side - Snap(3 * scale), min.Y) + new Vector2(Snap(config.CastIconX * global), Snap(config.CastIconY * global));
            Looks.Icon(draw, Plugin.Textures.GetFromGameIcon(new GameIconLookup(cast.Icon)).GetWrapOrEmpty().Handle, at, at + new Vector2(side), new Vector2(0.07f), new Vector2(0.93f), ImGui.GetColorU32(Vector4.One));
            IconRim(config.Border, at, at + new Vector2(side), config.BorderWidth * global, config.BorderColor);
        }

        CastTexts(source, config.CastTag ?? "[sort]", config.CastTimeTag ?? "[temps]", castMin, castSize, pad, plate.Scale, config.ShowCastName ? config.Cast : null, config.CastNameAlign, config.ShowCastTime ? config.CastTime : null, config.CastTimeAlign);
    }

    // Nom du sort et temps restant ; le nom s'arrête avant le temps quand ils sont sur la même ligne.
    private void CastTexts(in TagSource source, string nameTag, string timeTag, Vector2 min, Vector2 size, float pad, float zoom, CdText? name, Align nameAlign, CdText? time, Align timeAlign)
    {
        var room = size.X - pad * 2;
        if (time != null)
        {
            var wide = PlateText(time, Fill(timeTag, source), min, size, pad, timeAlign, zoom, time.Color).Width;
            if (name != null && MathF.Abs(name.Y - time.Y) < time.Points) room -= wide + pad;
        }

        if (name != null) PlateText(name, Fill(nameTag, source), min, size, pad, nameAlign, zoom, name.Color, room);
    }

    // Rangée d'effets posée contre un cadre ou une nameplate. Tout est arrondi depuis le cadre : rien ne tremble quand il bouge.
    // Même habillage que les icônes de sorts : carrées, avec le cadre de l'interface. Sinon, la forme d'origine : trois quarts de large.
    private Vector2 EffectIcon(FrameEffects wanted, float scale) => new(Snap(wanted.Size * scale), Snap(wanted.Size * (Config.Mask ? 1 : 4 / 3f) * scale));

    private Vector2 EffectRow(FrameEffects wanted, int count, float scale)
    {
        var (icon, gap) = (EffectIcon(wanted, scale), Snap(wanted.Gap * scale));
        return new Vector2(count * (icon.X + gap) - gap, icon.Y);
    }

    // « spot » : place imposée, comptée depuis le cadre.
    private void DrawEffects(FrameEffects wanted, List<PlateEffect> list, Vector2 min, Vector2 size, float global, float zoom, Vector2? spot = null)
    {
        if (!wanted.Show || list.Count == 0) return;
        var draw = ImGui.GetWindowDrawList();
        var scale = global * zoom;
        var gap = Snap(wanted.Gap * scale);
        var icon = EffectIcon(wanted, scale);
        var framed = Config.Mask && !wanted.Border && Looks.Icons == 0;
        var inside = spot ?? Spot(wanted.Place, wanted.Align, Vector2.Zero, size, EffectRow(wanted, list.Count, scale), 3 * scale) + new Vector2(wanted.X, wanted.Y) * global;
        var at = min + new Vector2(Snap(inside.X), Snap(inside.Y));
        foreach (var effect in list)
        {
            Looks.Icon(draw, EffectPicture(effect.Icon, effect.Count, effect.Most, out var write), at, at + icon, Config.Mask || Looks.Icons > 0 ? new Vector2(0.12f, 0.21f) : Vector2.Zero, Config.Mask || Looks.Icons > 0 ? new Vector2(0.88f, 0.79f) : Vector2.One, ImGui.GetColorU32(Vector4.One));
            if (framed) DrawPart(at, icon, 0, 0);
            IconRim(wanted.Border, at, at + icon, wanted.BorderWidth * global, wanted.BorderColor);
            if (wanted.ShowTime && effect.Left > 0)
                PlateText(wanted.Time, effect.Left >= 60 ? $"{MathF.Floor(effect.Left / 60):0}m" : $"{MathF.Ceiling(effect.Left):0}", at, icon, 0, Align.Center, zoom, effect.Left <= wanted.Low ? wanted.LowColor : wanted.Time.Color);
            if (wanted.ShowStacks && write) StackText(wanted.Stacks, wanted.StacksAlign, wanted.Size, effect.Count, at, icon, scale);
            at.X += icon.X + gap;
        }
    }

    private static readonly System.Globalization.NumberFormatInfo Spaced = new() { NumberGroupSeparator = " " };
    internal static string WholeNumber(float value) => value.ToString("#,0", Spaced);

    private float TextWidth(CdText style, string text, float zoom)
    {
        using var font = fonts.Push(style.Font, GameFontFamily.Axis, Math.Clamp(style.Points * zoom, 8, 120), Config.ExpresswayPath);
        return ImGui.CalcTextSize(text).X;
    }

    // Pixel entier le plus proche. MathF.Round va au nombre pair pour les demis : 10,5 et 11,5 donneraient un écart différent.
    private static float Snap(float value) => MathF.Floor(value + 0.5f);

    // Pixel gardé tant que la place voulue n'en est pas vraiment sortie : le léger balancement de l'ennemi ne fait pas trembler la nameplate.
    private static float Steady(float before, float wanted) => MathF.Abs(wanted - before) < 0.8f ? before : Snap(wanted);

    // box : l'élément entier, quand ceci n'en est qu'un morceau.
    private static void PlateFill(string name, Vector2 min, Vector2 max, float part, Vector4 color, (Vector2 Min, Vector2 Max)? box = null, bool textured = true)
    {
        if (part <= 0) return;
        var end = new Vector2(min.X + (max.X - min.X) * part, max.Y);
        var whole = box ?? (min, max);
        // Une barre sans texture n'est qu'un fond.
        if (!textured && Looks.Painting) { Looks.Ground(ImGui.GetWindowDrawList(), min, end, ImGui.GetColorU32(color)); return; }
        if (BarsOverlay.BarTexture(name, !textured) is { } texture) Looks.Fill(ImGui.GetWindowDrawList(), min, end, whole.Min, whole.Max, ImGui.GetColorU32(color), texture.Handle, Vector2.Zero, new Vector2(part, 1));
        else Looks.Fill(ImGui.GetWindowDrawList(), min, end, whole.Min, whole.Max, ImGui.GetColorU32(color));
    }

    // Bordure d'un cadre ou d'une barre : celle du thème s'il y en a un, sinon la sienne. mark : sa couleur a un sens, le thème la garde.
    public static void FrameEdge(bool own, Vector2 min, Vector2 max, float width, Vector4 color, bool mark = false, ImDrawListPtr? list = null)
    {
        if (Looks.Frames > 0) Looks.Frame(list ?? ImGui.GetWindowDrawList(), min, max, mark ? color : null);
        else if (own) PlateBorder(min, max, width, color, list);
    }

    // La même chose pour une icône.
    public static void IconRim(bool own, Vector2 min, Vector2 max, float width, Vector4 color, bool mark = false)
    {
        if (Looks.Icons > 0) Looks.Rim(ImGui.GetWindowDrawList(), min, max, 1, mark ? color : null);
        else if (own) PlateBorder(min, max, width, color);
    }

    // La bordure de tous les modules. Le trait tombe sur des pixels entiers, du côté intérieur : à cheval sur deux pixels, il serait gris et flou.
    public static void PlateBorder(Vector2 min, Vector2 max, float width, Vector4 color, ImDrawListPtr? list = null)
    {
        if (width <= 0) return;
        var thick = MathF.Max(1, MathF.Round(width));
        var inset = new Vector2((thick - 1) / 2);
        (list ?? ImGui.GetWindowDrawList()).AddRect(new Vector2(Snap(min.X), Snap(min.Y)) + inset, new Vector2(Snap(max.X), Snap(max.Y)) - inset, ImGui.GetColorU32(color), 0, ImDrawFlags.None, thick);
    }

    // Trait vertical net, centré sur x.
    public static void UprightLine(ImDrawListPtr draw, float x, float top, float low, float width, uint color)
    {
        var thick = MathF.Max(1, MathF.Round(width));
        var from = Snap(x) - MathF.Floor(thick / 2);
        draw.AddRectFilled(new Vector2(from, top), new Vector2(from + thick, low), color);
    }

    private static string PlateNumber(float value) => (value >= 1_000_000 ? (value / 1_000_000).ToString("0.00", System.Globalization.CultureInfo.InvariantCulture) + "M"
        : value >= 10_000 ? (value / 1000).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + "k" : WholeNumber(value)).Replace('.', ',');

    // Texte dans un cadre, au milieu de sa hauteur ; donne son bord gauche et sa largeur.
    private (float Left, float Width) PlateText(CdText style, string text, Vector2 min, Vector2 box, float pad, Align align, float zoom, Vector4 color, float? room = null)
    {
        using var font = fonts.Push(style.Font, GameFontFamily.Axis, Math.Clamp(style.Points * zoom, 8, 120), Config.ExpresswayPath);
        if (room is { } most) text = Shorten(text, MathF.Max(0, most));
        var wide = ImGui.CalcTextSize(text);
        // Arrondi compté depuis le cadre, jamais depuis l'écran : sinon le texte saute d'un pixel par rapport à la barre quand elle bouge.
        var inside = new Vector2(align switch { Align.Start => pad, Align.Center => (box.X - wide.X) / 2, _ => box.X - pad - wide.X }, (box.Y - wide.Y) / 2) + new Vector2(style.X, style.Y);
        var place = min + new Vector2(Snap(inside.X), Snap(inside.Y));
        Outlined(place, text, style.OutlineColor, style.Outline ? style.OutlineWidth : 0, color);
        return (place.X, wide.X);
    }
}
