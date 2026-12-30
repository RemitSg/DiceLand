using System.Collections.Generic;
using Trigger = EnemySkill_SO.DiceEffectTrigger;

public partial class BattleSkillInfoOverlay
{
    private void AppendWeaponRules(List<string> lines, EnemySkill_SO skill, int die, string label,
        EnemySkill_SO.DiceEffectSettings settings, HashSet<int> mergedCosts)
    {
        string Value(string text) => BuildColoredToken(text, valueHighlightColor);
        string Target(string text) => BuildColoredToken(text, targetHighlightColor);
        bool english = GameText.LanguageCode == GameText.English;
        void Add(Trigger trigger, string text)
        {
            string timing = BuildColoredToken(GetGeneralEffectTriggerLabel(trigger), triggerHighlightColor);
            lines.Add(label + (english ? ": " : "：") + timing + " " + text);
        }

        switch (skill.mechanic, die)
        {
            case (BattleSkillMechanic.PawnPromotion, 2) when skill.mechanicSkillData != null:
                var granted = skill.mechanicSkillData;
                Add(Trigger.OnHit, english
                    ? $"Gain {Target(granted.LocalizedName)} ({Value(granted.energyCost.ToString())} Energy) for the rest of this battle. Does not stack."
                    : $"使 {Target("自己")} 获得临时技能「{Target(granted.LocalizedName)}」（能耗 {Value(granted.energyCost.ToString())}），持续至本场战斗结束，不重复获得");
                break;
            case (BattleSkillMechanic.Checkmate, 0):
                Add(Trigger.OnSkillUse, english
                    ? $"If allies targeted every active Speed Slot of the target when orders were committed, the next die of this skill gains {Value("+3")} Power."
                    : $"若确认行动时 {Target("当前目标")} 的所有可行动速度槽均被友方选中 ，则 使该技能的下一个骰子威力 {Value("+3")}");
                break;
            case (BattleSkillMechanic.GlidingDive, 0):
                Add(Trigger.OnHit, english
                    ? $"If you targeted at least {Value("2")} different enemy Speed Slots when orders were committed, gain {Value("1")} stack of Luck."
                    : $"若确认行动时 自身指定了至少 {Value("2")} 个不同的敌方速度槽 ，则 使 {Target("自己")} 获得 {Value("1")} 层 {Value("幸运")}");
                break;
            case (BattleSkillMechanic.CollectBounty, 0):
                // Describe the existing two-mark cost together with the conditional recipient.
                if (settings.statusStackOperationEffects != null)
                    for (int i = 0; i < settings.statusStackOperationEffects.Length; i++)
                    {
                        var cost = settings.statusStackOperationEffects[i];
                        if (cost.trigger == Trigger.OnHit && cost.stackAmount == 2 && cost.statusData != null &&
                            cost.statusData.StatusId == "refracted_mark") mergedCosts.Add(i);
                    }
                Add(Trigger.OnHit, english
                    ? $"Spend {Value("2")} Refracted Marks on the target to gain {Value("1")} stack of Luck next round. If this hit kills the target, all allies gain it instead."
                    : $"消耗 {Target("当前目标")} {Value("2")} 层 {Value("折光印")}，来使 {Target("自己")} 于 下回合 获得 {Value("1")} 层 {Value("幸运")}。若本次命中击杀目标，改为使 {Target("全体友方")} 获得该效果");
                break;
            case (BattleSkillMechanic.BoilerVents, 1):
                Add(Trigger.OnHit, english
                    ? $"Distribute {Value("7")} stacks of Burn one by one among living enemies in formation order, starting at the target's position."
                    : $"从 {Target("当前目标")} 所在位置起，按站位依次给 {Target("存活的敌人")} 各施加 {Value("1")} 层 {Value("燃烧")}，循环至共施加 {Value("7")} 层");
                break;
            case (BattleSkillMechanic.InkNegativeSpace, 0):
                Add(Trigger.OnSkillUse, english
                    ? $"If the target has no Darkness, each other enemy with at least {Value("2")} Darkness gains {Value("1")} stack of Misfortune next round."
                    : $"若 {Target("当前目标")} 没有 {Value("黑暗")} ，则 使拥有至少 {Value("2")} 层 {Value("黑暗")} 的 {Target("其它敌人")} 于 下回合 获得 {Value("1")} 层 {Value("厄运")}");
                break;
        }
    }
}
