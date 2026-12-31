using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Game.Addon.Lifecycle;
using Dalamud.Game.Addon.Lifecycle.AddonArgTypes;
using Dalamud.Game.ClientState.Conditions;
using FFXIVClientStructs.FFXIV.Component.GUI;

namespace JolieAuras;

// Affichage des dix barres d'action du jeu, par transparence : les raccourcis restent actifs.
public sealed unsafe class Hotbars : IDisposable
{
    // Opacité d'origine des barres que le plugin a modifiées.
    private readonly Dictionary<int, byte> original = new();

    private static AtkUnitBase* Find(string name) => Addons.Find(name);

    private static AtkUnitBase* Bar(int index) => Find(BarNames[index]);

    private static readonly string[] BarNames = Enumerable.Range(0, 10).Select(i => i == 0 ? "_ActionBar" : $"_ActionBar{i:00}").ToArray();

    private const int InventoryKey = 100;
    private const string InventoryAddon = "_BagWidget";
    private const int StoryKey = 99;
    private const string StoryAddon = "ScenarioTree";

    // Cadres du jeu remplacés par ceux de JolieAuras : groupe, cible (en un ou plusieurs morceaux) focalisation, et barre de PV et de PM.
    private const int FrameKey = 101;
    private static readonly string[] FrameAddons = { "_PartyList", "_TargetInfo", "_TargetInfoMainTarget", "_TargetInfoBuffDebuff", "_TargetInfoCastBar", "_FocusTargetInfo", "_ParameterWidget", "_AllianceList1", "_AllianceList2",
        "_Status", "_StatusCustom0", "_StatusCustom1", "_StatusCustom2", "_StatusCustom3", "_EnemyList", "_Exp", "_CastBar" };

    public Hotbars()
    {
        Plugin.AddonLifecycle.RegisterListener(AddonEvent.PreDraw, FrameAddons.Append(StoryAddon), KeepHidden);
        Plugin.AddonLifecycle.RegisterListener(AddonEvent.PreDraw, GaugeAddon, HideGauge);
    }

    // Jauge de mission : pas dessinée, mais intacte. Son opacité dit si le jeu la montre vraiment, il ne faut pas l'écraser.
    private const string GaugeAddon = "_ContentGauge";
    private bool hideGauge;

    private void HideGauge(AddonEvent type, AddonArgs args)
    {
        if (hideGauge && Overlay.GaugeShown) args.PreventOriginal();
    }

    // Le jeu remet son opacité quand il les anime : cachés de nouveau juste avant d'être dessinés.
    private void KeepHidden(AddonEvent type, AddonArgs args)
    {
        var at = Array.IndexOf(FrameAddons, args.AddonName);
        var addon = (AtkUnitBase*)args.Addon.Address;
        if (!original.ContainsKey(args.AddonName == StoryAddon ? StoryKey : FrameKey + at) || addon == null || addon->RootNode == null) return;
        addon->RootNode->Color.A = 0;
        // Barre d'incantation : ses morceaux s'animent chacun de leur côté et l'opacité ne les cache pas toujours tous. Pas dessinée du tout.
        if (args.AddonName == "_CastBar") args.PreventOriginal();
    }

    public void Update(Config config)
    {
        // Déconnecté : les barres vont être recréées par le jeu, les anciennes valeurs ne valent plus rien.
        if (Plugin.Objects.LocalPlayer == null)
        {
            original.Clear();
            return;
        }

        // Pendant la modification de la disposition du HUD, tout doit rester visible.
        var layout = Find("_HudLayoutScreen");
        // Glisser une action (depuis une barre, le livre de sorts…) : toutes les barres restent visibles, pour pouvoir la déposer.
        var stage = AtkStage.Instance();
        var dragging = stage != null && stage->DragDropManager.IsDragging;
        var editing = (layout != null && layout->IsVisible) || dragging;
        var combat = Plugin.Condition[ConditionFlag.InCombat];
        hideGauge = !editing && config.BossLife is { Enabled: true, Power: true, PowerHideGame: true };

        for (var i = 0; i < config.Bars.Length; i++)
            Apply(i, Bar(i), config.Bars[i], editing, combat);

        Apply(InventoryKey, Find(InventoryAddon), config.InventoryMode, editing, combat);
        Apply(StoryKey, Find(StoryAddon), config.StoryMode, editing, combat);
        // Buffs et débuffs du jeu : cachés quand le module affiche les deux sortes.
        var auras = config.Auras;
        // Un bloc laissé à un cadre éteint ne compte pas : plus rien ne montrerait ses effets.
        bool Seen(AuraBlock block, UnitFrameConfig frame, FrameEffects row) => auras.Enabled && auras.HideGame && block.Show && (!block.InFrame || (frame.Enabled && row.Show));
        var mine = Seen(auras.MyBuffs, config.PlayerFrame, config.PlayerFrame.Buffs) && Seen(auras.MyDebuffs, config.PlayerFrame, config.PlayerFrame.Debuffs);
        var theirs = Seen(auras.TargetBuffs, config.TargetFrame, config.TargetFrame.Buffs) && Seen(auras.TargetDebuffs, config.TargetFrame, config.TargetFrame.Debuffs);
        for (var i = 0; i < FrameAddons.Length; i++)
        {
            if (FrameAddons[i].StartsWith("_Status"))
            {
                // Les effets divers (nourriture, bonus d'expérience…) restent toujours : le module ne les remplace pas.
                Apply(FrameKey + i, Find(FrameAddons[i]), mine && FrameAddons[i] != "_StatusCustom2" ? BarMode.Never : BarMode.Normal, editing, combat);
                continue;
            }

            if (FrameAddons[i] is "_EnemyList" or "_Exp" or "_CastBar")
            {
                var ours = FrameAddons[i] switch
                {
                    // Quand la nôtre se tait (en combat ou hors combat), celle du jeu revient.
                    "_Exp" => config.ExpBar is { Enabled: true, HideGame: true } && !Overlay.Hushed(config.ExpBar.CombatOnly, config.ExpBar.CalmOnly),
                    "_CastBar" => config.CastBar is { Enabled: true, HideGame: true } && !Overlay.Hushed(config.CastBar.CombatOnly, config.CastBar.CalmOnly),
                    _ => config.EnemyList is { Enabled: true, HideGame: true } && !Overlay.Hushed(config.EnemyList.CombatOnly, config.EnemyList.CalmOnly) && !Plugin.ClientState.IsPvP,
                };
                Apply(FrameKey + i, Find(FrameAddons[i]), ours ? BarMode.Never : BarMode.Normal, editing, combat);
                continue;
            }

            UnitFrameConfig frame = FrameAddons[i] switch
            {
                "_PartyList" => config.PartyFrames, "_FocusTargetInfo" => config.FocusFrame, "_ParameterWidget" => config.PlayerFrame,
                "_AllianceList1" => config.AllianceOne, "_AllianceList2" => config.AllianceTwo, _ => config.TargetFrame,
            };
            Apply(FrameKey + i, Find(FrameAddons[i]), (frame.Enabled && frame.HideGame) || (theirs && FrameAddons[i] == "_TargetInfoBuffDebuff") || (config.TargetCast is { Enabled: true, HideGame: true } && FrameAddons[i] == "_TargetInfoCastBar") ? BarMode.Never : BarMode.Normal, editing, combat);
        }
    }

    private void Apply(int key, AtkUnitBase* addon, BarMode mode, bool editing, bool combat)
    {
        if (addon == null || addon->RootNode == null) return;

        if (mode == BarMode.Normal || editing)
        {
            Restore(key, addon);
            return;
        }

        var visible = mode switch
        {
            BarMode.Combat => combat || Hovered(addon),
            BarMode.Hover => Hovered(addon),
            _ => false,
        };

        if (visible)
        {
            Restore(key, addon);
        }
        else
        {
            // Une barre recréée à la reconnexion apparaît en fondu (opacité 0) : jamais 0 comme opacité d'origine,
            // sinon le survol la remettrait à 0 et elle resterait invisible.
            if (!original.ContainsKey(key))
            {
                var alpha = addon->RootNode->Color.A;
                original[key] = alpha == 0 ? (byte)255 : alpha;
            }

            addon->RootNode->Color.A = 0;
        }
    }

    private static bool Hovered(AtkUnitBase* bar)
    {
        var min = ImGui.GetMainViewport().Pos + new Vector2(bar->X, bar->Y);
        var max = min + new Vector2(bar->RootNode->Width, bar->RootNode->Height) * bar->Scale;
        var mouse = ImGui.GetMousePos();
        return mouse.X >= min.X && mouse.X <= max.X && mouse.Y >= min.Y && mouse.Y <= max.Y;
    }

    private void Restore(int index, AtkUnitBase* bar)
    {
        if (original.Remove(index, out var alpha)) bar->RootNode->Color.A = alpha;
    }

    public void Dispose()
    {
        Plugin.AddonLifecycle.UnregisterListener(KeepHidden);
        Plugin.AddonLifecycle.UnregisterListener(HideGauge);
        for (var i = 0; i < FrameAddons.Length; i++)
        {
            var frame = Find(FrameAddons[i]);
            if (frame != null && frame->RootNode != null) Restore(FrameKey + i, frame);
        }

        for (var i = 0; i < 10; i++)
        {
            var bar = Bar(i);
            if (bar != null && bar->RootNode != null) Restore(i, bar);
        }

        var inventory = Find(InventoryAddon);
        if (inventory != null && inventory->RootNode != null) Restore(InventoryKey, inventory);
        var story = Find(StoryAddon);
        if (story != null && story->RootNode != null) Restore(StoryKey, story);
    }
}
