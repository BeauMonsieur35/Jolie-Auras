using Dalamud.Hooking;
using FFXIVClientStructs.FFXIV.Client.Game;
using GameObjectStruct = FFXIVClientStructs.FFXIV.Client.Game.Object.GameObject;

namespace JolieAuras;

// Action au survol : la touche pressée vise la personne du cadre sous la souris, sans changer de cible.
public sealed partial class Overlay
{
    private Hook<ActionManager.Delegates.UseAction>? castHook;
    private ulong castOver; // personne du cadre survolé, 0 : aucune
    private long castOverAt;

    internal static bool RedirectOn => Plugin.PluginInterface.InstalledPlugins.Any(p => p.InternalName == "Redirect" && p.IsLoaded);

    // Redirect a déjà changé la cible de cette action : ce n'est plus ma cible ni moi.
    private static bool Chosen(ulong target) => target is not (0 or 0xE0000000) && target != Plugin.Targets.Target?.GameObjectId
        && target != Plugin.Targets.SoftTarget?.GameObjectId && target != Plugin.Objects.LocalPlayer?.GameObjectId;

    private unsafe void StartHoverCast()
    {
        try
        {
            castHook = Plugin.GameInterop.HookFromAddress<ActionManager.Delegates.UseAction>(ActionManager.Addresses.UseAction.Value, OnUseAction);
            castHook.Enable();
        }
        catch (Exception e)
        {
            Plugin.Log.Warning(e, "Action au survol : indisponible");
        }
    }

    private unsafe void SetCastOver(nint frame)
    {
        castOver = frame == nint.Zero ? 0 : (ulong)((GameObjectStruct*)frame)->GetGameObjectId();
        castOverAt = Environment.TickCount64;
    }

    private unsafe bool OnUseAction(ActionManager* manager, ActionType type, uint id, ulong target, uint extra, ActionManager.UseActionMode mode, uint route, bool* area)
    {
        try
        {
            // Seulement la touche elle-même : une action mise en attente garde la cible choisie à ce moment-là, une macro garde la sienne.
            if (mode == ActionManager.UseActionMode.None && type == ActionType.Action && Config.Locked && Shared.HoverCast) target = HoverTarget(manager, id, target) ?? target;
        }
        catch (Exception e)
        {
            Plugin.Log.Warning(e, "Action au survol");
        }

        return castHook!.Original(manager, type, id, target, extra, mode, route, area);
    }

    // Rien si l'action ne peut pas viser cette personne (attaque sur un allié, soin sur un ennemi, zone à placer au sol) : elle part comme d'habitude.
    private unsafe ulong? HoverTarget(ActionManager* manager, uint id, ulong target)
    {
        // Interface cachée depuis : plus rien n'est survolé.
        if (castOver == 0 || Environment.TickCount64 - castOverAt > 500) return null;
        if (RedirectOn && Chosen(target)) return null;
        var real = manager->GetAdjustedActionId(id);
        if (!Plugin.DataManager.GetExcelSheet<Lumina.Excel.Sheets.Action>().TryGetRow(real, out var row) || row.TargetArea) return null;
        if (Plugin.Objects.SearchById(castOver) is not { } person) return null;
        return ActionManager.CanUseActionOnTarget(real, (GameObjectStruct*)person.Address) ? castOver : null;
    }
}
