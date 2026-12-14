using System.Collections.Generic;
using Trigger = EnemySkill_SO.DiceEffectTrigger;

public partial class BattleSkillInfoOverlay
{
    private static bool InnerEnglish => GameText.LanguageCode == GameText.English;

    private static string InnerTargetRule(EnemySkill_SO skill)
    {
        switch (skill?.innerMove)
        {
            case InnerMove.Collect: return InnerEnglish ? "Target priority: The character in the portrait." : "目标偏好：优先攻击画像中的目标";
            case InnerMove.Retest: return InnerEnglish ? "Target priority: The recorded patient." : "目标偏好：优先攻击「误诊」章记录的目标";
            case InnerMove.Diagonal: return InnerEnglish ? "Target priority: A character with at least 1 Temporary Mark, otherwise the character with the lowest HP." : "目标偏好：优先攻击具有 1 层 临时标记 的目标，若无此类目标，则优先攻击血量最低的目标";
            case InnerMove.PaintEye: return InnerEnglish ? "Requires the Ink Dragon as target.\nOnce per battle for the entire party." : "施放条件：仅可指定壁上墨龙\n全队每场战斗最多使用 1 次。";
            default: return null;
        }
    }

    // The shared formatter handles ordinary dice. These rules depend on encounter state.
    private void AppendInnerRules(List<string> lines, EnemySkill_SO skill, int die, string label)
    {
        string Value(string text) => BuildColoredToken(text, valueHighlightColor);
        string Target(string text) => BuildColoredToken(text, targetHighlightColor);

        void Add(Trigger trigger, string text, bool power = false)
        {
            string timing = power ? GetPowerModifierTriggerLabel(trigger) : GetGeneralEffectTriggerLabel(trigger);
            lines.Add(label + (InnerEnglish ? ": " : "：") + BuildColoredToken(timing, triggerHighlightColor) + " " + text);
        }

        void Minimum(Trigger trigger) => Add(trigger, InnerEnglish
            ? $"Increase the minimum Power of the next die of this skill by {Value("+2")}."
            : $"使该技能的下一个骰子威力范围最小值 {Value("+2")}");

        switch (skill.innerMove, die)
        {
            case (InnerMove.Stoke, 0):
                Add(Trigger.OnClashWin, InnerEnglish
                    ? $"Next round, the first attack die of Iron Boot or Open Furnace gains {Value("+1")} Power."
                    : $"下 {Value("1")} 个回合「铁靴」或「开炉」的第 1 攻击骰威力 {Value("+1")}");
                break;
            case (InnerMove.Collect, 0):
                Add(Trigger.OnSkillUse, InnerEnglish
                    ? $"If the target is in the portrait and has {Value("Temporary Mark")}, gain {Value("+2")} Power."
                    : $"若 {Target("当前目标")}为画像中的角色且拥有 {Value("临时标记")} ，则 威力 {Value("+2")}", true);
                break;
            case (InnerMove.Collect, 1):
                Add(Trigger.OnHit, InnerEnglish
                    ? $"If the target is in the portrait and has {Value("Temporary Mark")}, deal {Value("2")} extra damage."
                    : $"若 {Target("当前目标")}为画像中的角色且拥有 {Value("临时标记")} ，则 对目标额外造成 {Value("2")} 点伤害");
                break;
            case (InnerMove.Curl, 0):
                Minimum(Trigger.OnClashWin);
                break;
            case (InnerMove.Ebb, 0):
            case (InnerMove.Ebb, 1):
                Add(Trigger.OnClashWin, InnerEnglish
                    ? $"Once per Ebb Tide, counter for {Value("1")} damage plus {Value("1")} per stack of {Value("Erosion")} on the target, up to {Value("3")} damage."
                    : $"若 本次「退潮」尚未触发反击 ，则 对 {Target("当前目标")} 造成 {Value("1")} 点伤害，目标每拥有 {Value("1")} 层 {Value("水蚀")} ，伤害 {Value("+1")}，最多造成 {Value("3")} 点伤害");
                break;
            case (InnerMove.Lightning, 0):
                Add(Trigger.OnHit, InnerEnglish
                    ? $"Burst {Value("Shock")} on the target for {Value("1")} damage per stack (up to {Value("4")}), then clear {Value("Shock")}."
                    : $"对 {Target("当前目标")} 引发 {Value("1")} 重 {Value("电流")} 爆发，造成 {Value("1")} x 层数 的额外伤害（最多 {Value("4")} 点），并清空 {Value("电流")}");
                break;
            case (InnerMove.Rescue, 0):
                Add(Trigger.OnSkillUse, InnerEnglish
                    ? $"Restore {Value("4")} HP to the living unit with the lowest HP percentage."
                    : $"使 {Target("全场生命比例最低的存活单位")} 恢复 {Value("4")} 点生命");
                Minimum(Trigger.OnClashWin);
                break;
            case (InnerMove.Retest, 0):
                Add(Trigger.OnSkillUse, InnerEnglish
                    ? $"If the user has a Misdiagnosis, gain {Value("+1")} Power."
                    : $"若 自身拥有「误诊」章 ，则 威力 {Value("+1")}", true);
                break;
            case (InnerMove.Retest, 1):
                Add(Trigger.OnHit, InnerEnglish
                    ? $"If the target is the recorded patient, deal {Value("2")} extra damage."
                    : $"若 {Target("当前目标")}为「误诊」章记录的角色 ，则 对目标额外造成 {Value("2")} 点伤害");
                break;
            case (InnerMove.Castle, 0):
                Add(Trigger.OnClashWin, InnerEnglish
                    ? $"If a pawn or queen is alive, restore {Value("2")} HP to the one with the lowest HP."
                    : $"若 场上存在存活的棋兵或后 ，则 使 血量最低的存活棋兵或后 恢复 {Value("2")} 点生命");
                Add(Trigger.OnClashWin, InnerEnglish
                    ? $"If a pawn or queen is alive, gain {Value("2")} {Value("Shield")}."
                    : $"若 场上存在存活的棋兵或后 ，则 使 {Target("自己")} 获得 {Value("2")} 层 {Value("护盾")}");
                break;
            case (InnerMove.LoneKing, 1):
                Add(Trigger.OnAllDiceHit, InnerEnglish
                    ? $"If both attacks hit the same target, deal {Value("2")} extra damage."
                    : $"若 各段命中同一目标 ，则 对目标额外造成 {Value("2")} 点伤害");
                break;
            case (InnerMove.Swing, 1):
                Add(Trigger.OnAllDiceHit, InnerEnglish
                    ? $"If both attacks hit the same target, deal {Value("1")} extra damage."
                    : $"若 各段命中同一目标 ，则 对目标额外造成 {Value("1")} 点伤害");
                break;
            case (InnerMove.Heavy, 0):
            case (InnerMove.Thunder, 0):
                Minimum(Trigger.OnHit);
                break;
            case (InnerMove.PaintEye, 0):
                Add(Trigger.OnSkillUse, InnerEnglish
                    ? $"The Ink Dragon leaves the wall at the start of the next round."
                    : $"使 {Target("壁上墨龙")} 于 下 {Value("1")} 个回合开始时 离墙");
                break;
        }
    }
}
