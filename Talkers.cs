using Dalamud.Bindings.ImGui;
using FFXIVClientStructs.FFXIV.Client.UI.Agent;
using GameObjectStruct = FFXIVClientStructs.FFXIV.Client.Game.Object.GameObject;
using ObjectKind = FFXIVClientStructs.FFXIV.Client.Game.Object.ObjectKind;

namespace JolieAuras;

// PNJ qui parlent dans une bulle : leur nom se cache le temps du dialogue, il ne la recouvre plus.
public sealed partial class Overlay
{
    private readonly HashSet<ulong> talkers = new();
    private int talkersAt = -1;

    // Le jeu range dans une seule liste toutes les bulles ouvertes, avec le numéro de celui qui parle.
    private unsafe bool Talks(GameObjectStruct* who)
    {
        if (!Config.HideTalkingNames || who == null || who->ObjectKind == ObjectKind.Pc) return false;
        if (talkersAt != ImGui.GetFrameCount())
        {
            talkersAt = ImGui.GetFrameCount();
            talkers.Clear();
            var log = AgentScreenLog.Instance();
            if (log != null)
                for (var i = 0; i < log->BalloonQueue.Count; i++) talkers.Add(log->BalloonQueue[i].ObjectId);
        }

        return talkers.Count > 0 && talkers.Contains(who->GetGameObjectId());
    }
}
