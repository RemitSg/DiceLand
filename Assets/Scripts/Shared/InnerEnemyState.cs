using System.Collections.Generic;
using UnityEngine;
using static InnerMove;
using Trigger = EnemySkill_SO.DiceEffectTrigger;

// Serialized in enemy and skill assets. Append new entries without renumbering existing ones.
public enum InnerEnemyKind
{
    None = 0,
    Glider = 1,
    Boiler = 2,
    Warrant = 3,
    Lighthouse = 4,
    Mushroom = 5,
    Storm = 6,
    Heart = 7,
    Angel = 8,
    King = 9,
    Boxer = 10,
    Dragon = 11,
    Moon = 12,
    Pawn = 13
}

public enum InnerMove
{
    None = 0,
    Forage = 1,
    Cover = 2,
    Dive = 3,
    Smoke = 4,
    Stoke = 5,
    Boot = 6,
    Furnace = 7,
    Vent = 8,
    Identify = 9,
    Collect = 10,
    Curl = 11,
    Pincer = 12,
    Ebb = 13,
    Surge = 14,
    Spores = 15,
    Hold = 16,
    Sneeze = 17,
    Shower = 18,
    StaticCharge = 19,
    Rumble = 20,
    Lightning = 21,
    Leap = 22,
    Pulse = 23,
    Reflow = 24,
    Chart = 25,
    Rescue = 26,
    Retest = 27,
    Step = 28,
    Castle = 29,
    LoneKing = 30,
    Advance = 31,
    Diagonal = 32,
    Jab = 33,
    Guard = 34,
    Swing = 35,
    Heavy = 36,
    Feint = 37,
    Ink = 38,
    Blank = 39,
    Scales = 40,
    Ascend = 41,
    Thunder = 42,
    PaintEye = 43,
    Shatter = 44,
    Orbit = 45,
    Pull = 46,
    Fall = 47
}

// Each combatant owns its plan and counters, even when several share a ScriptableObject.
internal sealed class InnerEnemyState
{
    private readonly BattleEnemyController owner;
    private readonly InnerMove[] plan = new InnerMove[3];
    private int round;
    private int pressure, shutdownRound, coalRound, diveRound;
    private int nextMushroom, promotionRound, leaveWallRound;
    private int playerScore, boxerScore;
    private bool lit, countered;
    private BattleAllyController recordedAlly, firstHit;
    private int recordedRound;
    private readonly HashSet<BattleAllyController> charged = new HashSet<BattleAllyController>();

    internal InnerEnemyKind Kind => owner.enemyData.innerKind;
    private BattleStatus_SO Passive => owner.enemyData.innerPassiveStatus;
    internal bool HasPlan => round > 0;
    internal bool ShutDown => round > 0 && round == shutdownRound;
    internal bool Collapsed { get; set; }
    internal bool CanPaint => Kind == InnerEnemyKind.Dragon && leaveWallRound == 0 && !owner.IsDead;
    internal int NextMinimumBonus { get; private set; }
    internal Sprite PassiveSprite { get; private set; }

    private void ShowPassive(bool active)
    {
        Sprite sprite = active ? owner.enemyData.innerPassiveSprite : null;
        if (PassiveSprite == sprite) return;
        Sprite previousIdle = owner.GetCurrentStageSprite();
        PassiveSprite = sprite;
        owner.RefreshPassiveVisual(previousIdle);
    }

    internal static InnerEnemyState Create(BattleEnemyController enemy)
    {
        return enemy.enemyData != null && enemy.enemyData.innerKind != InnerEnemyKind.None
            ? new InnerEnemyState(enemy) : null;
    }

    private InnerEnemyState(BattleEnemyController enemy) => owner = enemy;

    internal EnemySkill_SO SkillForSlot(int slot)
    {
        if (slot < 0 || slot >= plan.Length || plan[slot] == None)
            return null;
        foreach (EnemySkill_SO skill in owner.enemyData.skillPool)
            if (skill != null && skill.innerMove == plan[slot])
                return skill;
        return null;
    }

    private void SetPlan(InnerMove first, InnerMove second = None, InnerMove third = None)
    {
        plan[0] = first;
        plan[1] = second;
        plan[2] = third;
    }

    internal void PlanRound(int number, IReadOnlyList<BattleAllyController> allies, IReadOnlyList<BattleEnemyController> enemies)
    {
        if (round == number || owner.IsDead || number < 1)
            return;

        round = number;
        bool odd = round % 2 != 0;
        if (recordedRound < round)
            recordedAlly = null;

        switch (Kind)
        {
            case InnerEnemyKind.Glider:
                bool lead = true;
                foreach (var other in enemies)
                    if (Alive(other, Kind) && other.FormationSlotIndex < owner.FormationSlotIndex)
                        lead = false;
                SetPlan(round == diveRound ? Dive : lead ? Forage : Cover);
                ShowPassive(round == diveRound);
                break;
            case InnerEnemyKind.Boiler:
                pressure = 0;
                owner.TryTransitionToStage(ShutDown ? 1 : 0);
                ShowPassive(shutdownRound > 0 && round > shutdownRound);
                if (ShutDown) SetPlan(Vent);
                else SetPlan(Smoke, Stoke, round % 3 == 0 ? Furnace : Boot);
                break;
            case InnerEnemyKind.Warrant:
                ShowPassive(recordedAlly != null && recordedRound == round);
                SetPlan(Curl, odd ? Identify : Collect);
                break;
            case InnerEnemyKind.Lighthouse:
                SetPlan(Pincer, lit ? Surge : Ebb);
                lit = true;
                ShowPassive(false);
                break;
            case InnerEnemyKind.Mushroom:
                PlanMushrooms(enemies);
                break;
            case InnerEnemyKind.Storm:
                charged.Clear();
                bool anyCurrent = false;
                if (allies != null)
                    foreach (var ally in allies)
                        if (ally != null && !ally.IsDead && ally.GetStatusStacks(Passive) > 0)
                            anyCurrent = true;
                SetPlan(Shower, StaticCharge, anyCurrent ? Lightning : Rumble);
                break;
            case InnerEnemyKind.Heart:
                bool contract = owner.CurrentHP % 2 != 0;
                owner.TryTransitionToStage(contract ? 0 : 1);
                SetPlan(contract ? Leap : Reflow, Pulse);
                break;
            case InnerEnemyKind.Angel:
                SetPlan(Chart, odd ? Rescue : Retest);
                break;
            case InnerEnemyKind.King:
                SetPlan(Step, LowestPawn(enemies) != null ? Castle : LoneKing);
                break;
            case InnerEnemyKind.Pawn:
                if (promotionRound == 0)
                {
                    promotionRound = 3;
                    foreach (var piece in enemies)
                        if (piece != null && piece.Inner?.Kind == Kind && piece.FormationSlotIndex < owner.FormationSlotIndex)
                            promotionRound++;
                }
                if (round >= promotionRound)
                    owner.TryTransitionToStage(1);
                SetPlan(owner.CurrentStageIndex == 0 ? Advance : Diagonal);
                break;
            case InnerEnemyKind.Boxer:
                int bout = round % 3;
                if (bout == 0 && boxerScore > playerScore)
                    owner.AddStatus(Passive, "strength", "临时强壮", 1);
                if (bout == 0 && playerScore > boxerScore && allies != null)
                    foreach (var ally in allies)
                        if (ally != null && !ally.IsDead)
                            ally.AddStatus(Passive, "strength", "临时强壮", 1);
                SetPlan(bout == 0 ? Heavy : Jab, bout == 2 ? Swing : Guard, Feint);
                break;
            case InnerEnemyKind.Dragon:
                if (leaveWallRound == round)
                {
                    ShowPassive(false);
                    owner.TryTransitionToStage(1);
                }
                if (owner.CurrentStageIndex == 0) SetPlan(Ink, Blank, Scales);
                else SetPlan(Ascend, Thunder);
                break;
            case InnerEnemyKind.Moon:
                SetPlan(Shatter, Orbit, odd ? Pull : Fall);
                break;
        }
    }

    private void PlanMushrooms(IReadOnlyList<BattleEnemyController> enemies)
    {
        int count = 0, left = int.MaxValue, next = int.MaxValue;
        foreach (var other in enemies)
        {
            if (!Alive(other, Kind)) continue;
            count++;
            int slot = other.FormationSlotIndex;
            left = Mathf.Min(left, slot);
            if (slot >= nextMushroom) next = Mathf.Min(next, slot);
        }
        if (next == int.MaxValue) next = left;
        nextMushroom = next + 1;
        SetPlan(count == 1 ? Sneeze : owner.FormationSlotIndex == next ? Hold : Spores);
    }

    internal static bool Alive(BattleEnemyController enemy, InnerEnemyKind kind) =>
        enemy != null && !enemy.IsDead && enemy.Inner?.Kind == kind;

    private static BattleEnemyController LowestPawn(IReadOnlyList<BattleEnemyController> enemies)
    {
        BattleEnemyController lowest = null;
        foreach (var other in enemies)
            if (Alive(other, InnerEnemyKind.Pawn) && (lowest == null || other.CurrentHP < lowest.CurrentHP ||
                other.CurrentHP == lowest.CurrentHP && other.FormationSlotIndex < lowest.FormationSlotIndex))
                lowest = other;
        return lowest;
    }

    internal bool TryGetTarget(EnemySkill_SO skill, List<SpeedButton> candidates, out SpeedButton target)
    {
        target = null;
        if (skill == null) return false;
        if (skill.innerMove == Collect || skill.innerMove == Retest)
        {
            if (recordedRound != round || recordedAlly == null || recordedAlly.IsDead) return false;
            foreach (var button in candidates)
                if (button != null && button.GetComponentInParent<BattleAllyController>() == recordedAlly)
                {
                    target = button;
                    return true;
                }
        }
        if (skill.innerMove == Diagonal)
        {
            foreach (var button in candidates)
            {
                var ally = button != null ? button.GetComponentInParent<BattleAllyController>() : null;
                if (ally == null || ally.IsDead) continue;
                if (ally.GetStatusStacks(skill.targetPriorityStatusData) > 0) return false; // Normal marked-target selection.
                if (target == null || ally.CurrentHP < target.GetComponentInParent<BattleAllyController>().CurrentHP)
                    target = button;
            }
        }
        return target != null;
    }

    internal bool RegisterDirectHit()
    {
        if (Kind == InnerEnemyKind.Boiler && shutdownRound == 0 && ++pressure == 4)
            shutdownRound = round + 1;
        bool wasLit = lit;
        lit = false;
        if (wasLit) ShowPassive(true);
        return wasLit;
    }

    internal int ApplyDirectHitLimit(int damage, bool lampWasLit)
    {
        if (Kind == InnerEnemyKind.Dragon && owner.CurrentStageIndex == 0)
            return Mathf.Min(2, damage);
        return lampWasLit ? Mathf.Max(0, damage - 3) : damage;
    }

    internal void RecordClash(BattleAllyController ally, int die, bool playerWon, bool defense)
    {
        if (Kind == InnerEnemyKind.Boxer && round % 3 != 0)
        {
            if (playerWon) playerScore += defense ? 2 : 1;
            else boxerScore += defense ? 2 : 1;
        }
        if (Kind == InnerEnemyKind.Warrant && die == 0 && playerWon && owner.SelectedSkill?.innerMove == Identify)
        {
            recordedAlly = ally;
            recordedRound = round + 1;
            ShowPassive(true);
            ally.QueueStatusForRoundStart(Passive, "targetTemp", "临时标记", 1, 1, 1);
        }
    }

    internal void PlayerUsed(BattleAllyController ally, int paid)
    {
        if (Kind == InnerEnemyKind.Storm && paid >= 3 && charged.Add(ally))
            ally.AddStatus(Passive, "current", "电流", 2);
    }

    internal void Paint()
    {
        if (!CanPaint) return;
        leaveWallRound = round + 1;
        ShowPassive(true);
    }

    internal void BeginAction()
    {
        if (owner.SelectedSkill?.innerMove == Dive)
            ShowPassive(false);
        countered = false;
        firstHit = null;
        NextMinimumBonus = 0;
    }

    private bool Marked(BattleAllyController target) => recordedRound == round && target != null &&
        target == recordedAlly && target.GetStatusStacks(Passive) > 0;

    internal void EndRound()
    {
        if (Kind == InnerEnemyKind.Boxer && round % 3 == 0)
            playerScore = boxerScore = 0;

        // Keep a new portrait or diagnosis until its follow-up round has actually ended.
        if (recordedRound <= 0 || recordedRound != round) return;

        recordedAlly = null;
        recordedRound = 0;
        if (Kind == InnerEnemyKind.Warrant)
            ShowPassive(false);
    }

    internal int PowerBonus(EnemySkill_SO skill, int die, BattleAllyController target)
    {
        if (die != 0 || skill == null || round == 0) return 0;
        switch (skill.innerMove)
        {
            case Furnace:
            case Boot: return coalRound == round ? 1 : 0;
            case Collect: return Marked(target) ? 2 : 0;
            case Retest: return recordedRound == round ? 1 : 0;
            default: return 0;
        }
    }

    internal void ResolveEffect(BattleAllyController target, int die, Trigger trigger,
        IReadOnlyList<BattleAllyController> allies, IReadOnlyList<BattleEnemyController> enemies)
    {
        var skill = owner.SelectedSkill;
        if (skill == null) return;
        var move = skill.innerMove;
        if (trigger == Trigger.OnSkillUse && die == 0 && move == Rescue)
            RescueLowest(allies, enemies);

        if (trigger == Trigger.OnClashWin)
        {
            switch (move)
            {
                case Stoke:
                    coalRound = round + 1;
                    break;
                case Curl:
                case Rescue:
                    if (die == 0) NextMinimumBonus = 2;
                    break;
                case Ebb:
                    if (countered || target == null || target.IsDead) break;
                    countered = true;
                    target.TakeDamage(Mathf.Min(3, 1 + target.GetStatusStacks(skill.mechanicStatusData)));
                    break;
                case Castle:
                    var pawn = LowestPawn(enemies);
                    if (pawn == null) break;
                    pawn.Heal(2);
                    owner.AddStatus(skill.mechanicStatusData, "shield", "护盾", 2);
                    break;
            }
        }

        if (trigger != Trigger.OnHit || target == null) return;
        if (die == 0) firstHit = target;
        switch (move)
        {
            case Forage:
            case Cover:
                diveRound = round + 1;
                ShowPassive(true);
                break;
            case Collect:
                if (die == 1 && Marked(target)) target.TakeDamage(2);
                break;
            case Lightning:
                int stacks = target.GetStatusStacks(Passive);
                if (stacks <= 0) break;
                target.TakeDamage(Mathf.Min(4, stacks));
                target.ClearStatus(Passive, "current");
                break;
            case Retest:
                if (die == 1 && recordedRound == round && target == recordedAlly) target.TakeDamage(2);
                break;
            case Heavy:
            case Thunder:
                if (die == 0) NextMinimumBonus = 2;
                break;
            case LoneKing:
            case Swing:
                if (die == 1 && firstHit == target) target.TakeDamage(move == Swing ? 1 : 2);
                break;
        }
    }

    private void RescueLowest(IReadOnlyList<BattleAllyController> allies, IReadOnlyList<BattleEnemyController> enemies)
    {
        // Compare exact ratios. Visiting players first preserves their priority on ties.
        int hp = 1, max = 1;
        BattleAllyController player = null;
        BattleEnemyController enemy = null;
        foreach (var unit in allies)
        {
            if (unit == null || unit.IsDead || (long)unit.CurrentHP * max >= (long)hp * unit.MaxHP) continue;
            hp = unit.CurrentHP;
            max = unit.MaxHP;
            player = unit;
        }
        foreach (var unit in enemies)
        {
            if (unit == null || unit.IsDead || (long)unit.CurrentHP * max >= (long)hp * unit.MaxHP) continue;
            hp = unit.CurrentHP;
            max = unit.MaxHP;
            enemy = unit;
        }
        if (enemy != null)
            enemy.Heal(4);
        else if (player != null && player.Heal(4) > 0)
        {
            recordedAlly = player;
            recordedRound = round + 1;
        }
    }

    internal static int ReverseSpeed(IReadOnlyList<SpeedButton> slots, int sum, int fallback)
    {
        int? first = null;
        foreach (var slot in slots)
        {
            if (slot == null || slot.IsActionDisabled) continue;
            slot.ReverseSpeed(sum);
            first ??= slot.Speed;
        }
        return first ?? fallback;
    }

    internal string Hint()
    {
        bool en = GameText.LanguageCode == GameText.English;
        switch (Kind)
        {
            case InnerEnemyKind.Glider:
                return diveRound > round ? (en ? "Dive next round" : "下回合俯冲") : "";
            case InnerEnemyKind.Boiler:
                if (ShutDown) return en ? "Shutdown" : "停机";
                if (shutdownRound > round) return en ? "4/4 · Shutdown next" : "压力 4/4 · 即将停机";
                if (shutdownRound > 0) return en ? "Broken gauge" : "压力表已碎";
                return en ? $"Pressure {pressure}/4" : $"压力 {pressure}/4";
            case InnerEnemyKind.Warrant:
                return recordedAlly != null ? (en ? "Wanted · " : "画像 · ") + recordedAlly.GetSettlementDisplayName()
                    : en ? "Blank portrait" : "画像留白";
            case InnerEnemyKind.Lighthouse:
                return lit ? (en ? "Beacon on" : "塔灯亮") : (en ? "Beacon out" : "塔灯灭");
            case InnerEnemyKind.Heart:
                return owner.CurrentHP % 2 == 0 ? (en ? "Next · Relax" : "下一拍 · 舒张") : (en ? "Next · Contract" : "下一拍 · 收缩");
            case InnerEnemyKind.Angel:
                return recordedAlly != null ? (en ? "Misdiagnosis · " : "误诊 · ") + recordedAlly.GetSettlementDisplayName() : "";
            case InnerEnemyKind.Pawn:
                if (owner.CurrentStageIndex == 1) return en ? "Queen" : "后";
                return (en ? "Promotion in " : "升变倒计时 ") + (promotionRound - round);
            case InnerEnemyKind.Boxer:
                return en ? $"Team {playerScore} vs {boxerScore} Champ" : $"我方 {playerScore}  比  {boxerScore} 拳王";
            case InnerEnemyKind.Dragon:
                if (leaveWallRound > round) return en ? "Flying next round" : "下回合离墙";
                return CanPaint ? (en ? "Paper · Max 2" : "纸上身 · 伤害上限 2") : (en ? "Airborne" : "已离墙");
            case InnerEnemyKind.Moon:
                return round % 2 == 0 ? (en ? "Gravity reversed" : "引力倒转") : (en ? "Reversal next round" : "下回合倒转");
            default: return "";
        }
    }
}
