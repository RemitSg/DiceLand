using System.Collections.Generic;
using UnityEngine;

public partial class BattleButton
{
    private BattleStatus_SO pendingSporeCloud;
    private readonly Dictionary<SpeedButton, int> stormCosts = new Dictionary<SpeedButton, int>();

    private bool HandleInnerDeath(BattleEnemyController defeated)
    {
        if (defeated.Inner.Collapsed) return true;
        if (activeRoundEnemies == null) return false;

        switch (defeated.Inner.Kind)
        {
            case InnerEnemyKind.King:
                foreach (var pawn in activeRoundEnemies)
                {
                    if (!InnerEnemyState.Alive(pawn, InnerEnemyKind.Pawn)) continue;
                    pawn.Inner.Collapsed = true;
                    pawn.KillInstantly();
                }
                break;
            case InnerEnemyKind.Mushroom:
                // Each death can recurse, but the cloud is shared by the entire group.
                pendingSporeCloud = defeated.enemyData.innerPassiveStatus;
                foreach (var victim in activeRoundEnemies)
                    if (victim != defeated && InnerEnemyState.Alive(victim, InnerEnemyKind.Mushroom))
                        victim.TakeDamage(3);
                break;
        }
        return false;
    }

    private void ApplyPendingSporeCloud(BattleAllyController[] allies)
    {
        if (pendingSporeCloud == null) return;
        var poison = pendingSporeCloud;
        pendingSporeCloud = null;
        foreach (var ally in allies)
            if (ally != null && !ally.IsDead)
                ally.AddStatus(poison, poison.StatusId, poison.DisplayName, 1);
    }

    private string GetPaintEyeRestriction(SpeedButton selected)
    {
        bool valid = false;
        if (activeRoundEnemies != null)
            foreach (var enemy in activeRoundEnemies)
                if (enemy != null && enemy.Inner?.CanPaint == true &&
                    (selected == null || selected.ConnectedTarget == null ||
                     selected.ConnectedTarget.GetComponentInParent<BattleEnemyController>() == enemy))
                    valid = true;
        if (!valid) return GameText.LanguageCode == GameText.English
            ? "Requires the Ink Dragon before its eye is painted." : "仅可指定尚未点睛的壁上墨龙";
        if (activeRoundAllies != null)
            foreach (var ally in activeRoundAllies)
            {
                if (ally == null || ally.IsDead) continue;
                foreach (var slot in ally.SpeedButtons)
                    if (slot != selected && slot != null && slot.ConnectedTarget != null &&
                        ally.GetSelectedSkillForButton(slot)?.innerMove == InnerMove.PaintEye)
                        return GameText.LanguageCode == GameText.English
                            ? "Paint the Eye can be used once per party per battle." : "全队每场战斗最多使用 1 次点睛";
            }
        return null;
    }

    // Snapshot each connected slot at the same point as the shared energy debit.
    // Canceled actions never reach OnInnerPlayerAction.
    private void CaptureStormCosts()
    {
        stormCosts.Clear();
        if (activeRoundEnemies == null || activeRoundAllies == null) return;
        foreach (var storm in activeRoundEnemies)
        {
            if (!InnerEnemyState.Alive(storm, InnerEnemyKind.Storm)) continue;
            foreach (var ally in activeRoundAllies)
            {
                if (ally == null || ally.IsDead) continue;
                foreach (var slot in ally.SpeedButtons)
                    if (slot != null)
                        stormCosts[slot] = BattleSharedEnergyReservationCollectorService.CalculateReservedEnergyForAllyButton(ally, slot);
            }
            break;
        }
    }

    private void OnInnerPlayerAction(BattleAllyController ally, BattleEnemyController enemy, SpeedButton slot)
    {
        if (slot != null && stormCosts.TryGetValue(slot, out int paid))
        {
            stormCosts.Remove(slot);
            foreach (var storm in activeRoundEnemies)
                if (InnerEnemyState.Alive(storm, InnerEnemyKind.Storm))
                    storm.Inner.PlayerUsed(ally, paid);
        }
        if (ally.SelectedSkill?.innerMove != InnerMove.PaintEye || enemy.Inner?.CanPaint != true) return;
        enemy.Inner.Paint();
        foreach (var member in activeRoundAllies)
            if (member != null)
                member.RevokeTemporarySkill(ally.SelectedSkill);
    }

    private void ReverseMoonSpeeds(BattleAllyController[] allies, BattleEnemyController[] enemies)
    {
        if (currentRound % 2 != 0 || !System.Array.Exists(enemies, e => InnerEnemyState.Alive(e, InnerEnemyKind.Moon)))
            return;

        int min = int.MaxValue, max = int.MinValue;
        void Include(IReadOnlyList<SpeedButton> slots)
        {
            foreach (var slot in slots)
                if (slot != null && !slot.IsActionDisabled)
                {
                    min = Mathf.Min(min, slot.Speed);
                    max = Mathf.Max(max, slot.Speed);
                }
        }

        foreach (var ally in allies)
            if (ally != null && !ally.IsDead) Include(ally.SpeedButtons);
        foreach (var enemy in enemies)
            if (enemy != null && !enemy.IsDead) Include(enemy.SpeedButtons);
        if (min > max) return;
        foreach (var ally in allies)
            if (ally != null && !ally.IsDead) ally.ReverseSpeed(min + max);
        foreach (var enemy in enemies)
            if (enemy != null && !enemy.IsDead) enemy.ReverseSpeed(min + max);
        BattleLog($"引力倒转 · 各有效速度槽变为 {min} + {max} − 原速度");
    }
}
