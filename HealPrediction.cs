using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Game.ClientState.Objects.Types;

namespace JolieAuras;

// Prédiction de soins sur les cadres Joueur et Groupe : ce que les incantations en cours vont rendre.
public sealed partial class Overlay
{
    private readonly HealBook healBook = new();
    private readonly Dictionary<uint, (float Mine, float Others)> comingHeals = new();
    private uint healZone;

    private void OnHealSeen(uint caster, uint action, uint target, uint amount, bool critical)
    {
        if (HealsWanted && Plugin.Objects.SearchByEntityId(target) is IBattleChara chara) healBook.Seen(caster, action, target, amount, critical, chara.CurrentHp, Environment.TickCount64 / 1000.0,
            Plugin.Objects.SearchByEntityId(caster) is IBattleChara healer ? HealPower.Potency(action, healer.Level) : 0);
    }

    private bool HealsWanted => Shared.ShowHeals && (Config.PlayerFrame.Enabled || Config.PartyFrames.Enabled || Config.AllianceOne.Enabled || Config.AllianceTwo.Enabled
        || Config.TargetFrame.Enabled || Config.TargetTargetFrame.Enabled || Config.FocusFrame.Enabled);

    private void ReadHeals(IBattleChara player)
    {
        comingHeals.Clear();
        if (!HealsWanted) return;
        // Autre zone : le niveau peut être synchronisé, les anciens montants ne valent plus rien.
        uint zone = Plugin.ClientState.TerritoryType;
        if (zone != healZone) { healZone = zone; healBook.Clear(); }

        var now = Environment.TickCount64 / 1000.0;
        foreach (var (caster, target, amount) in healBook.Landings(id => (Plugin.Objects.SearchByEntityId(id) as IBattleChara)?.CurrentHp, now)) Add(caster, target, amount);

        List<uint>? party = null;
        var sheet = Plugin.DataManager.GetExcelSheet<Lumina.Excel.Sheets.Action>();
        foreach (var thing in Plugin.Objects)
        {
            if (thing is not IBattleChara { IsCasting: true, TotalCastTime: > 0 } caster || (byte)caster.CastActionType != 1) continue;
            var amount = healBook.Expected(caster.EntityId, caster.CastActionId, caster.CurrentCastTime, caster.TotalCastTime, now,
                HealPower.Potency(caster.CastActionId, caster.Level), HealPower.PerPotency(caster.Level, caster.MaxHp, caster.ClassJob.RowId != 0 && caster.ClassJob.Value.Role == 1));
            if (amount == 0 || !sheet.TryGetRow(caster.CastActionId, out var action) || action.CanTargetHostile) continue;
            var aimed = Plugin.Objects.SearchById(caster.CastTargetObjectId) ?? caster;
            // Soin sur une seule personne ; sinon, cercle autour de la cible ou du lanceur, pour son groupe seulement.
            if (action.EffectRange == 0 || action.CastType == 1) { Add(caster.EntityId, aimed.EntityId, amount); continue; }
            if (action.CastType is not (2 or 5)) continue;
            party ??= cooldownBook.Members().Select(m => m.Id).Append(player.EntityId).Distinct().ToList();
            if (!party.Contains(caster.EntityId)) continue;
            foreach (var id in party)
                if (Plugin.Objects.SearchByEntityId(id) is { } there && new Vector2(there.Position.X - aimed.Position.X, there.Position.Z - aimed.Position.Z).Length() <= action.EffectRange) Add(caster.EntityId, id, amount);
        }

        void Add(uint caster, uint target, uint amount)
        {
            var (mine, others) = comingHeals.GetValueOrDefault(target);
            comingHeals[target] = FromMe(caster, player) ? (mine + amount, others) : (mine, others + amount);
        }
    }

    // À la suite de la vie : mes soins, puis ceux des autres, sans dépasser le cadre. Rend la fin de la partie peinte.
    private static float DrawHeals(FrameShared config, FrameUnit unit, Vector2 min, Vector2 low, float life, Vector2 corner)
    {
        if (unit.Dead || unit.MaxHp <= 0) return life;
        var draw = ImGui.GetWindowDrawList();
        var wide = low.X - min.X;
        foreach (var (amount, color) in new[] { (unit.MyHeal, config.MyHealColor), (config.OthersHeals ? unit.OtherHeal : 0, config.OtherHealColor) })
        {
            var end = MathF.Min(1, life + amount / unit.MaxHp);
            if (end <= life) continue;
            Looks.Fill(draw, new Vector2(min.X + wide * life, min.Y), new Vector2(min.X + wide * end, low.Y), min, corner, ImGui.GetColorU32(color));
            life = end;
        }

        return life;
    }
}
