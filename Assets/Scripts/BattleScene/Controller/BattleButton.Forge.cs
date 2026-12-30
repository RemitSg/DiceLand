using System.Collections.Generic;
using Trigger = EnemySkill_SO.DiceEffectTrigger;
using Timing = EnemySkill_SO.StatusApplyTiming;

public partial class BattleButton
{
    private readonly HashSet<SpeedButton> coveredEnemySlots = new HashSet<SpeedButton>();
    private readonly HashSet<BattleEnemyController> surroundedEnemies = new HashSet<BattleEnemyController>();
    private readonly HashSet<BattleAllyController> splitAttackers = new HashSet<BattleAllyController>();

    // Record the party's orders before a death, a redirect or a disconnected line can erase them.
    private void CaptureWeaponTargets()
    {
        coveredEnemySlots.Clear();
        surroundedEnemies.Clear();
        splitAttackers.Clear();
        if (activeRoundAllies == null || activeRoundEnemies == null) return;
        foreach (var ally in activeRoundAllies)
        {
            if (ally == null || ally.IsDead) continue;
            SpeedButton first = null;
            foreach (var slot in ally.SpeedButtons)
            {
                if (slot == null || slot.IsActionDisabled || slot.ConnectedTarget == null) continue;
                var target = slot.ConnectedTarget;
                coveredEnemySlots.Add(target);
                if (first == null) first = target;
                else if (first != target) splitAttackers.Add(ally);
            }
        }

        foreach (var enemy in activeRoundEnemies)
            if (enemy != null && !enemy.IsDead && AllSlotsCovered(enemy))
                surroundedEnemies.Add(enemy);
    }

    private bool AllSlotsCovered(BattleEnemyController target)
    {
        bool hasSlot = false;
        foreach (var slot in target.SpeedButtons)
        {
            if (slot == null || slot.IsActionDisabled) continue;
            if (!coveredEnemySlots.Contains(slot)) return false;
            hasSlot = true;
        }
        return hasSlot;
    }

    // These effects depend on orders, kills or other units. Ordinary die effects stay in the skill assets.
    private void ApplyWeaponMechanic(BattleAllyController ally, BattleEnemyController enemy, int die, Trigger trigger)
    {
        var skill = ally != null ? ally.SelectedSkill : null;
        if (skill == null || enemy == null || skill.mechanic == BattleSkillMechanic.None) return;
        var status = skill.mechanicStatusData;
        switch (skill.mechanic, die, trigger)
        {
            case (BattleSkillMechanic.Checkmate, 0, Trigger.OnSkillUse):
                if (surroundedEnemies.Contains(enemy)) pendingAllyNextDicePowerBonus += 3;
                break;
            case (BattleSkillMechanic.PawnPromotion, 2, Trigger.OnHit):
                var granted = skill.mechanicSkillData;
                if (granted == null || ally.IsTemporarySkill(granted)) return;
                var available = ally.GetAvailableSkills();
                if (available != null && System.Array.IndexOf(available, granted) >= 0) return;
                ally.GrantTemporarySkill(granted);
                BattleLog($"{ally.GetDebugDisplayName()}[{skill.LocalizedName}] 获得临时技能 {granted.LocalizedName}");
                break;
            case (BattleSkillMechanic.GlidingDive, 0, Trigger.OnHit):
                if (status != null && splitAttackers.Contains(ally))
                    ApplyAllyBuiltInStatusToAlly(ally, ally, skill.LocalizedName, status, status.StatusId,
                        status.DisplayName, 1, Timing.Immediate, 1, 1);
                break;
            case (BattleSkillMechanic.CollectBounty, 0, Trigger.OnHit):
                if (status == null || enemy.GetStatusStacks("refracted_mark") < 2) return;
                // The existing stack operation spends the two marks after this check.
                foreach (var recipient in GetLivingAllies())
                    if (enemy.IsDead || recipient == ally)
                        ApplyAllyBuiltInStatusToAlly(ally, recipient, skill.LocalizedName, status, status.StatusId,
                            status.DisplayName, 1, Timing.NextRoundStart, 1, 1);
                break;
            case (BattleSkillMechanic.BoilerVents, 1, Trigger.OnHit):
                if (status != null) DistributeSteam(ally, enemy, skill, status);
                break;
            case (BattleSkillMechanic.InkNegativeSpace, 0, Trigger.OnSkillUse):
                if (status == null || enemy.GetStatusStacks("darkness") != 0) return;
                foreach (var other in GetLivingEnemies())
                    if (other != enemy && other.GetStatusStacks("darkness") >= 2)
                        ApplyAllyBuiltInStatusToEnemy(ally, other, skill.LocalizedName, status, status.StatusId,
                            status.DisplayName, 1, Timing.NextRoundStart, 1, 1);
                break;
        }
    }

    private void DistributeSteam(BattleAllyController ally, BattleEnemyController target, EnemySkill_SO skill, BattleStatus_SO burn)
    {
        var enemies = GetLivingEnemies();
        if (enemies.Count == 0) return;
        enemies.Sort((a, b) => a.FormationSlotIndex.CompareTo(b.FormationSlotIndex));
        int first = enemies.FindIndex(e => e.FormationSlotIndex >= target.FormationSlotIndex);
        if (first < 0) first = 0;
        // One application per enemy so a status modifier is not triggered once for every vent.
        const int vents = 7;
        for (int i = 0; i < enemies.Count && i < vents; i++)
        {
            int stacks = vents / enemies.Count + (i < vents % enemies.Count ? 1 : 0);
            var recipient = enemies[(first + i) % enemies.Count];
            ApplyResolvedStatusEffect(ally, recipient, new EnemySkill_SO.StatusEffectEntry
            {
                effectName = skill.LocalizedName, statusData = burn, stackAmount = stacks,
                applyTiming = Timing.Immediate, applyAfterRoundStarts = 1, applyRepeatCount = 1
            }, 0);
        }
    }
}
