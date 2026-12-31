using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Game.ClientState.Objects.Types;
using Dalamud.Hooking;
using FFXIVClientStructs.FFXIV.Client.Game;
using FFXIVClientStructs.FFXIV.Component.GUI;
using GameFramework = FFXIVClientStructs.FFXIV.Client.System.Framework.Framework;

namespace JolieAuras;

// Clic sur une nameplate : court, sans glisser (sinon c'est la caméra), et sur la même du début à la fin.
public sealed class ShortClick
{
    private const double Longest = 0.5;
    private const float Slip = 6;

    private bool held;
    private (ulong Id, Vector2 At, double Time) start;
    private (ulong Id, int Frames) released;

    // Rend la nameplate à cibler, deux images après le clic : le jeu a eu le temps de la cibler lui-même.
    public ulong Step(bool down, Vector2 mouse, ulong under, bool blocked, double time)
    {
        ulong result = 0;
        if (released.Id != 0 && --released.Frames <= 0) (result, released.Id) = (released.Id, 0);
        if (down && !held) start = (blocked ? 0 : under, mouse, time);
        if (blocked || Vector2.Distance(mouse, start.At) > Slip) start.Id = 0;
        if (!down && held)
        {
            if (start.Id != 0 && start.Id == under && time - start.Time <= Longest) released = (under, 2);
            start.Id = 0;
        }

        held = down;
        return result;
    }
}

public sealed partial class Overlay
{
    private Hook<AtkResNode.Delegates.CheckCollisionAtCoords>? plateHook;
    // Zones de clic du jeu pour les nameplates remplacées, avec leur ennemi (0 : la zone ne sert plus).
    private readonly Dictionary<nint, nint> plateNodes = new();
    // Place de nos nameplates à l'écran, de l'arrière vers l'avant.
    private readonly List<(nint Address, ulong Id, Vector2 Min, Vector2 Max)> plateSpots = new();
    private readonly ShortClick plateClick = new();

    // Le jeu demande si la souris touche une nameplate : on répond avec la taille des nôtres. Survol, clics et caméra restent ceux du jeu.
    private unsafe void StartPlateClicks()
    {
        try
        {
            plateHook = Plugin.GameInterop.HookFromAddress<AtkResNode.Delegates.CheckCollisionAtCoords>(AtkResNode.Addresses.CheckCollisionAtCoords.Value, OnPlateCollision);
        }
        catch (Exception e)
        {
            Plugin.Log.Warning(e, "Zone de clic des nameplates : celle du jeu reste en place");
        }
    }

    // Le jeu pose cette question pour chaque morceau d'interface : on n'écoute que quand des nameplates sont remplacées.
    private void ListenPlateClicks()
    {
        var wanted = Config.Nameplates.Enabled || Config.People.Enabled || Config.HideTalkingNames;
        if (plateHook == null || plateHook.IsEnabled == wanted) return;
        if (wanted) plateHook.Enable();
        else plateHook.Disable();
    }

    private unsafe bool OnPlateCollision(AtkResNode* node, short x, short y, bool inclusive)
    {
        if (plateNodes.Count == 0 || !plateNodes.TryGetValue((nint)node, out var owner)) return plateHook!.Original(node, x, y, inclusive);
        return owner != nint.Zero && PlateUnder(new Vector2(x, y)).Address == owner;
    }

    // Celle de devant à cet endroit de l'écran.
    private (nint Address, ulong Id) PlateUnder(Vector2 at)
    {
        for (var i = plateSpots.Count - 1; i >= 0; i--)
        {
            var (address, id, min, max) = plateSpots[i];
            if (at.X >= min.X && at.X <= max.X && at.Y >= min.Y && at.Y <= max.Y) return (address, id);
        }

        return default;
    }

    // Au cas où le jeu n'a pas de nameplate à cet endroit (ennemi trop loin, option coupée) : on cible nous-mêmes.
    private unsafe void ClickPlates(double time)
    {
        var framework = GameFramework.Instance();
        var actions = ActionManager.Instance();
        var stage = AtkStage.Instance();
        var over = stage == null || stage->AtkCollisionManager == null ? null : stage->AtkCollisionManager->IntersectingAddon;
        var blocked = ImGui.GetIO().WantCaptureMouse || framework == null || framework->WindowInactive
            // Zone au sol en cours de placement : le clic la pose. Clic droit tenu : la caméra ou la course.
            || (actions != null && actions->AreaTargetingActionId != 0) || (GetAsyncKeyState(0x02) & 0x8000) != 0
            // Souris sur une barre ou une fenêtre du jeu.
            || (over != null && over->NameString != "NamePlate");
        var mouse = ImGui.GetMousePos() - ImGui.GetMainViewport().Pos;
        var id = plateClick.Step((GetAsyncKeyState(0x01) & 0x8000) != 0, mouse, PlateUnder(mouse).Id, blocked, time);
        if (id == 0 || Plugin.Targets.Target?.GameObjectId == id) return;
        if (Plugin.Objects.SearchById(id) is IBattleNpc { IsTargetable: true } npc) Plugin.Targets.Target = npc;
    }
}
