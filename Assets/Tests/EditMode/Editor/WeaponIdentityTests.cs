using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using Trigger = EnemySkill_SO.DiceEffectTrigger;

public sealed class WeaponIdentityTests
{
    private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
    // Keep the referenced equipment loaded while the EditMode sandbox opens and closes scenes.
    private static WeaponCatalog_SO weapons;
    private EnemyGroup_SO group;
    private AgentBattleSession session;
    private BattleButton battle;
    private BattleAllyController wielder, partner;
    private BattleEnemyController[] enemies;

    [OneTimeSetUp]
    public void LoadWeapons() => weapons = AssetDatabase.LoadAssetAtPath<WeaponCatalog_SO>("Assets/Data/Weapons/WeaponCatalog.asset");

    [OneTimeTearDown]
    public void ReleaseWeapons() => weapons = null;

    private static BattleStatus_SO Status(string name) => AssetDatabase.LoadAssetAtPath<BattleStatus_SO>(
        "Assets/Data/Battle/" + (name.Contains("/") ? name : name + "/" + name) + ".asset");

    private void Start(int id, int count = 2, int groupId = 46)
    {
        var roster = AssetDatabase.LoadAssetAtPath<EnemyRoster_SO>("Assets/Data/Enemies/EnemyGroup/EnemyRoster.asset");
        var data = groupId == 16
            ? AssetDatabase.LoadAssetAtPath<EnemyData_SO>("Assets/Data/Enemies/Enemies/016 CrimsonBroodmother/CrimsonBroodmother_Data.asset")
            : roster.GetDangerPool(MapDangerBand.Inner).standardGroups.Single(g => g.groupID == groupId).enemies[0];
        group = ScriptableObject.CreateInstance<EnemyGroup_SO>();
        group.enemies = Enumerable.Repeat(data, count).ToList();

        var weapon = weapons.GetWeaponById(id);
        RunPartyMemberState Equipped(Weapon_SO item)
        {
            var member = InnerForgeTests.Bearer(item);
            member.memberId = "weapon_" + item.id;
            member.weaponData = item;
            return member;
        }

        var companion = weapons.GetWeaponById(weapon.weaponType == weapons.GetWeaponById(9).weaponType ? 106 : 9);
        session = new AgentBattleSession(new AgentBattleRequest { seed = 95 }, new BattleEncounterData
        {
            enemyGroup = group, tileType = MapTileType.Battle,
            partyMembers = new List<RunPartyMemberState> { Equipped(weapon), Equipped(companion) }
        }, null);
        var root = (GameObject)typeof(AgentBattleSession).GetField("root", Private).GetValue(session);
        battle = root.GetComponentInChildren<BattleButton>(true);
        battle.AddTemporarySharedEnergy(12);
        var party = root.GetComponentsInChildren<BattleAllyController>(true);
        wielder = party.Single(a => a.PersistentMemberId == "weapon_" + id);
        partner = party.Single(a => a != wielder);
        enemies = root.GetComponentsInChildren<BattleEnemyController>(true).Where(e => e.enemyData != null).OrderBy(e => e.FormationSlotIndex).ToArray();
        Assert.AreEqual(count, enemies.Length);
        Select(3);
    }

    [TearDown]
    public void Cleanup()
    {
        session?.Dispose();
        if (group != null) Object.DestroyImmediate(group);
    }

    private void Select(int index)
    {
        var slot = wielder.SpeedButtons[0];
        Assert.IsTrue(wielder.SetSelectedSkillIndexForButton(slot, index));
        wielder.ActivateSelectedSkillForButton(slot);
        Assert.AreSame(wielder.GetAvailableSkills()[index], wielder.SelectedSkill);
    }

    private object Invoke(string method, params object[] args) =>
        typeof(BattleButton).GetMethod(method, Private).Invoke(battle, args);

    private void TriggerDie(int die, Trigger trigger, int target = 0, int damage = 0) =>
        Invoke("ApplyAllyTriggeredEffects", wielder, enemies[target], die, trigger, damage);

    private static void NextRound(object unit) =>
        unit.GetType().GetMethod("ResolvePendingStatusesAtRoundStart", Private).Invoke(unit, null);

    [Test]
    public void BurstEntriesAreExclusiveToCurrentIncludingEnemySkills()
    {
        int bursts = 0;
        foreach (string guid in AssetDatabase.FindAssets("t:EnemySkill_SO", new[] { "Assets/Data" }))
        {
            var path = AssetDatabase.GUIDToAssetPath(guid);
            var skill = AssetDatabase.LoadAssetAtPath<EnemySkill_SO>(path);
            if (skill.diceEffectSettings == null) continue;
            foreach (var die in skill.diceEffectSettings)
            {
                if (die.statusBurstEffects == null) continue;
                foreach (var effect in die.statusBurstEffects)
                {
                    Assert.IsTrue(effect.IsCurrentBurst, path);
                    bursts++;
                }
            }
        }
        Assert.Greater(bursts, 0);
        var stale = new EnemySkill_SO.StatusBurstDamageEffectEntry
        {
            statusType = EnemySkill_SO.DiceStatusType.Electro, statusData = Status("Erode"), damagePerStack = 2
        };
        Assert.IsFalse(stale.IsCurrentBurst);
    }

    [Test]
    public void BloodTriggersTheSecondStageAndExecutionTradesThreeStacksForWeakness()
    {
        Start(9, 1, 16);
        var mother = enemies[0];
        var blood = Status("Bleed");
        wielder.AddStatus(blood, null, null, 2);
        Assert.AreEqual(0, mother.CurrentStageIndex);
        wielder.AddStatus(blood, null, null, 1);
        Assert.AreEqual(1, mother.CurrentStageIndex);
        mother.SelectRandomSkills(3);
        var execute = AssetDatabase.LoadAssetAtPath<EnemySkill_SO>("Assets/Data/Enemies/Enemies/016 CrimsonBroodmother/Execute.asset");
        mother.ActivateSelectedSkillForButton(mother.SpeedButtons.Single(s => mother.GetSelectedSkillForButton(s) == execute));
        Assert.AreSame(execute, mother.SelectedSkill);
        int hp = wielder.CurrentHP;
        Invoke("ApplyEnemyTriggeredEffects", mother, wielder, 0, Trigger.OnHit, 4);
        Assert.AreEqual(hp, wielder.CurrentHP);
        Assert.AreEqual(0, wielder.GetStatusStacks("bleed"));
        Assert.AreEqual(0, wielder.GetStatusStacks("weaknessTemp"));
        NextRound(wielder);
        Assert.AreEqual(2, wielder.GetStatusStacks("weaknessTemp"));
    }

    [Test]
    public void TideCreatesVulnerabilityWithoutSpendingErosionThenProtectsAndSpreads()
    {
        Start(9);
        var target = enemies[0];
        target.AddStatus(Status("Erode"), null, null, 3);
        int hp = target.CurrentHP;
        Assert.AreEqual(0, RelicSystem.DispatchPlayerStatusBurst(wielder, target, Status("Erode"), "current", "电流", 2, true));
        TriggerDie(0, Trigger.OnSkillUse);
        Assert.AreEqual(0, partner.GetStatusStacks("shield"));
        Select(1);
        TriggerDie(0, Trigger.OnHit);
        Assert.AreEqual(hp, target.CurrentHP);
        Assert.AreEqual(3, target.GetStatusStacks("erode"));
        Assert.AreEqual(3, target.GetStatusStacks("vulnerable"));
        Select(3);
        TriggerDie(0, Trigger.OnSkillUse);
        Assert.AreEqual(2, wielder.GetStatusStacks("shield"));
        Assert.AreEqual(2, partner.GetStatusStacks("shield"));
        TriggerDie(1, Trigger.OnAllDiceHit);
        Assert.AreEqual(3, target.GetStatusStacks("erode"));
        Assert.AreEqual(1, enemies[1].GetStatusStacks("erode"));
    }

    [Test]
    public void CheckmateNeedsEverySlotOfOneEnemyAndKeepsTheCommittedOrders()
    {
        Start(11, 2, 49);
        var slots = enemies[0].SpeedButtons;
        Assert.AreEqual(2, slots.Count);
        var support = partner.SpeedButtons[0];
        Assert.IsTrue(wielder.SpeedButtons[0].TryAssignTarget(slots[0]));
        Assert.IsTrue(support.TryAssignTarget(enemies[1].SpeedButtons[1]));
        Invoke("CaptureWeaponTargets");
        TriggerDie(0, Trigger.OnSkillUse);
        Assert.AreEqual(0, Invoke("ConsumePendingAllyNextDicePowerBonus"));
        Assert.IsTrue(support.TryAssignTarget(slots[1]));
        Invoke("CaptureWeaponTargets");
        Assert.IsTrue(support.TryAssignTarget(enemies[1].SpeedButtons[1]));
        TriggerDie(0, Trigger.OnSkillUse);
        Assert.AreEqual(3, Invoke("ConsumePendingAllyNextDicePowerBonus"));
        Assert.AreEqual(0, Invoke("ConsumePendingAllyNextDicePowerBonus"));
    }

    [Test]
    public void CheckmateCountsOnlyTheSlotsThatWereActiveAtCommit()
    {
        Start(11, 1, 49);
        var slots = enemies[0].SpeedButtons;
        Assert.IsTrue(wielder.SpeedButtons[0].TryAssignTarget(slots[0]));
        Invoke("CaptureWeaponTargets");
        slots[1].SetActionDisabled(true);
        TriggerDie(0, Trigger.OnSkillUse);
        Assert.AreEqual(0, Invoke("ConsumePendingAllyNextDicePowerBonus"));
        Invoke("CaptureWeaponTargets");
        slots[1].SetActionDisabled(false);
        TriggerDie(0, Trigger.OnSkillUse);
        Assert.AreEqual(3, Invoke("ConsumePendingAllyNextDicePowerBonus"));
    }

    [Test]
    public void InvalidBurstIsAbsentFromTheTooltipAndCannotSpendErosion()
    {
        Start(206);
        var copy = Object.Instantiate(wielder.SelectedSkill);
        try
        {
            var overlay = battle.transform.root.GetComponentInChildren<BattleSkillInfoOverlay>(true);
            StringAssert.Contains("爆发", overlay.DescribeSkillRules(copy, true));
            var erosion = Status("Erode");
            var effects = copy.diceEffectSettings[1].statusBurstEffects;
            effects[0].statusData = erosion;
            effects[0].statusType = EnemySkill_SO.DiceStatusType.Electro;
            StringAssert.DoesNotContain("爆发", overlay.DescribeSkillRules(copy, true));
            wielder.GrantTemporarySkill(copy);
            Select(4);
            enemies[0].AddStatus(erosion, null, null, 3);
            int hp = enemies[0].CurrentHP;
            TriggerDie(1, Trigger.OnHit);
            Assert.AreEqual(hp, enemies[0].CurrentHP);
            Assert.AreEqual(3, enemies[0].GetStatusStacks(erosion));
        }
        finally { Object.DestroyImmediate(copy); }
    }

    [Test]
    public void OneThunderHitPreparesTheThreeStacksForGroundStrike()
    {
        Start(206);
        var target = enemies[0];
        Select(0);
        TriggerDie(0, Trigger.OnHit);
        Assert.AreEqual(3, target.GetStatusStacks("current"));
        Select(3);
        int hp = target.CurrentHP;
        TriggerDie(1, Trigger.OnHit);
        Assert.AreEqual(hp - 3, target.CurrentHP);
        Assert.AreEqual(0, target.GetStatusStacks("current"));
    }

    [Test]
    public void LightningCanStillBurstAndLeavesOtherStatusesAlone()
    {
        Start(206);
        var target = enemies[0];
        target.AddStatus(Status("Current"), null, null, 4);
        target.AddStatus(Status("Erode"), null, null, 3);
        int hp = target.CurrentHP;
        TriggerDie(1, Trigger.OnHit);
        Assert.AreEqual(hp - 4, target.CurrentHP);
        Assert.AreEqual(0, target.GetStatusStacks("current"));
        Assert.AreEqual(3, target.GetStatusStacks("erode"));
    }

    [Test]
    public void PawnEarnsTheKingsMoveOnceAndCanCoverBothSlotsAlone()
    {
        Start(108, 1, 49);
        var checkmate = weapons.GetWeaponById(11).skillPool[3];
        TriggerDie(1, Trigger.OnHit);
        TriggerDie(2, Trigger.OnMiss);
        Assert.IsFalse(wielder.IsTemporarySkill(checkmate));
        TriggerDie(2, Trigger.OnHit);
        TriggerDie(2, Trigger.OnHit);
        Assert.IsTrue(wielder.IsTemporarySkill(checkmate));
        Assert.AreEqual(5, wielder.GetAvailableSkills().Length);
        Assert.AreEqual(4, weapons.GetWeaponById(108).skillPool.Length);
        Assert.IsTrue(battle.CanSelectSkillForAllyButton(wielder, wielder.SpeedButtons[0], checkmate));
        Select(4);
        Assert.AreSame(checkmate, wielder.SelectedSkill);
        for (int i = 0; i < 2; i++)
            Assert.IsTrue(wielder.SpeedButtons[i].TryAssignTarget(enemies[0].SpeedButtons[i]));
        Invoke("CaptureWeaponTargets");
        TriggerDie(0, Trigger.OnSkillUse);
        Assert.AreEqual(3, Invoke("ConsumePendingAllyNextDicePowerBonus"));
        wielder.ClearTemporarySkills();
        CollectionAssert.DoesNotContain(wielder.GetAvailableSkills(), checkmate);
    }

    [Test]
    public void TailwindAddsOneSpeedToBothAlliesOnlyOnTheFollowingRound()
    {
        Start(106);
        Select(1);
        TriggerDie(0, Trigger.OnHit);
        foreach (var ally in new[] { wielder, partner })
        {
            Assert.AreEqual(0, ally.PendingRoundStartSpeedBonus);
            ally.ConsumeRoundEndStatusEffects();
            ally.ConsumeRoundStartStatusEffects();
            Assert.AreEqual(1, ally.PendingRoundStartSpeedBonus);
            ally.ConsumeRoundEndStatusEffects();
            ally.ConsumeRoundStartStatusEffects();
            Assert.AreEqual(0, ally.PendingRoundStartSpeedBonus);
        }
    }

    [Test]
    public void DiveNeedsTwoSeparateLinesFromThisWielder()
    {
        Start(106);
        Assert.IsTrue(wielder.SpeedButtons[0].TryAssignTarget(enemies[0].SpeedButtons[0]));
        Assert.IsTrue(wielder.SpeedButtons[1].TryAssignTarget(enemies[0].SpeedButtons[0]));
        Invoke("CaptureWeaponTargets");
        TriggerDie(0, Trigger.OnHit);
        Assert.AreEqual(0, wielder.GetStatusStacks("luck"));
        Assert.IsTrue(wielder.SpeedButtons[1].TryAssignTarget(enemies[1].SpeedButtons[0]));
        Invoke("CaptureWeaponTargets");
        TriggerDie(0, Trigger.OnHit);
        Assert.AreEqual(1, wielder.GetStatusStacks("luck"));
    }

    [TestCase(1, false, 0, 0)]
    [TestCase(2, false, 1, 0)]
    [TestCase(2, true, 1, 1)]
    public void BountyChecksTheMarkBeforeSpendingAndSharesOnlyOnKill(int marks, bool kill, int personal, int shared)
    {
        Start(107);
        var target = enemies[0];
        target.AddStatus(Status("Prism/RefractedMark"), null, null, marks);
        int dealt = target.TakeDamage(kill ? 999 : 1);
        Assert.AreEqual(kill, target.IsDead);
        Invoke("ApplyAllyHitOutcome", wielder, target, 0, dealt, true);
        Assert.AreEqual(0, wielder.GetStatusStacks("luck"));
        NextRound(wielder);
        NextRound(partner);
        Assert.AreEqual(personal, wielder.GetStatusStacks("luck"));
        Assert.AreEqual(shared, partner.GetStatusStacks("luck"));
        if (!kill) Assert.AreEqual(marks < 2 ? marks : 0, target.GetStatusStacks("refracted_mark"));
    }

    [TestCase(1, 0)]
    [TestCase(2, 1)]
    [TestCase(3, 2)]
    public void BoilerCyclesFromTargetInFormationOrder(int count, int start)
    {
        Start(205, count);
        TriggerDie(0, Trigger.OnMiss);
        Assert.AreEqual(2, wielder.GetStatusStacks("burn"));
        TriggerDie(1, Trigger.OnHit, start);
        for (int i = 0; i < count; i++)
            Assert.AreEqual(7 / count + (i < 7 % count ? 1 : 0), enemies[(start + i) % count].GetStatusStacks("burn"));
        Select(2);
        TriggerDie(0, Trigger.OnSkillUse);
        Assert.AreEqual(0, wielder.GetStatusStacks("burn"));
    }

    [Test]
    public void VentsSkipADeadTargetAndWrapAround()
    {
        Start(205, 3);
        int damage = enemies[1].TakeDamage(999);
        Invoke("ApplyAllyHitOutcome", wielder, enemies[1], 1, damage, true);
        Assert.AreEqual(4, enemies[2].GetStatusStacks("burn"));
        Assert.AreEqual(3, enemies[0].GetStatusStacks("burn"));
    }

    [Test]
    public void InkCanPunishOtherEnemiesOrStunOneButNeverBoth()
    {
        Start(308, 3);
        Select(1);
        TriggerDie(0, Trigger.OnHit);
        Assert.AreEqual(0, enemies[0].GetStatusStacks("darkness"));
        Assert.AreEqual(2, enemies[1].GetStatusStacks("darkness"));
        Select(3);
        TriggerDie(0, Trigger.OnSkillUse);
        TriggerDie(0, Trigger.OnHit);
        foreach (var enemy in enemies) NextRound(enemy);
        Assert.AreEqual(0, enemies[0].GetStatusStacks("stun"));
        Assert.AreEqual(1, enemies[1].GetStatusStacks("misfortune"));
        Select(0);
        TriggerDie(0, Trigger.OnHit);
        Assert.AreEqual(1, enemies[0].GetStatusStacks("darkness"));
        TriggerDie(1, Trigger.OnHit);
        Assert.AreEqual(3, enemies[0].GetStatusStacks("darkness"));
        Select(3);
        TriggerDie(0, Trigger.OnSkillUse);
        TriggerDie(0, Trigger.OnHit);
        foreach (var enemy in enemies) NextRound(enemy);
        Assert.AreEqual(1, enemies[0].GetStatusStacks("stun"));
        Assert.AreEqual(0, enemies[0].GetStatusStacks("darkness"));
        Assert.AreEqual(1, enemies[1].GetStatusStacks("misfortune"));
    }

    [Test]
    public void TwoWaysToSpreadSporesUseDifferentSchedules()
    {
        Start(306);
        TriggerDie(0, Trigger.OnMiss);
        foreach (var enemy in enemies) NextRound(enemy);
        foreach (var enemy in enemies) Assert.AreEqual(1, enemy.GetStatusStacks("poison"));
        TriggerDie(1, Trigger.OnAllDiceHit);
        foreach (int expected in new[] { 3, 5, 5 })
        {
            foreach (var enemy in enemies) NextRound(enemy);
            Assert.AreEqual(expected, enemies[0].GetStatusStacks("poison"));
            Assert.AreEqual(1, enemies[1].GetStatusStacks("poison"));
        }
    }

    [Test]
    public void CounterSwingOnlyOnFirstMiss()
    {
        Start(109);
        TriggerDie(0, Trigger.OnHit);
        Assert.AreEqual(0, Invoke("ConsumePendingAllyNextDicePowerBonus"));
        TriggerDie(0, Trigger.OnMiss);
        Assert.AreEqual(3, Invoke("ConsumePendingAllyNextDicePowerBonus"));
    }

    [Test]
    public void KnockoutIsDelayedUntilAllThreeAttacksHit()
    {
        Start(207);
        TriggerDie(2, Trigger.OnHit);
        NextRound(enemies[0]);
        Assert.AreEqual(0, enemies[0].GetStatusStacks("stun"));
        TriggerDie(2, Trigger.OnAllDiceHit);
        NextRound(enemies[0]);
        Assert.AreEqual(1, enemies[0].GetStatusStacks("stun"));
    }

    [TestCase(9, 3)]
    [TestCase(10, 2)]
    public void ShieldGoesToWoundedCompanion(int id, int shield)
    {
        Start(id);
        partner.TakeDamage(15);
        Select(2);
        TriggerDie(0, Trigger.OnClashWin);
        Assert.AreEqual(shield, partner.GetStatusStacks("shield"));
        Assert.AreEqual(0, enemies[0].GetStatusStacks("shield"));
    }

    [TestCase(307, 0, 5)]
    [TestCase(10, 3, 3)]
    public void FriendlyHealsNeverRestoreAnOpponent(int id, int selfHeal, int partnerHeal)
    {
        Start(id);
        wielder.TakeDamage(8);
        partner.TakeDamage(19);
        enemies[0].TakeDamage(9);
        int first = wielder.CurrentHP, second = partner.CurrentHP, foe = enemies[0].CurrentHP;
        if (id == 10) TriggerDie(0, Trigger.OnSkillUse);
        else TriggerDie(1, Trigger.OnHit, damage: 5);
        Assert.AreEqual(first + selfHeal, wielder.CurrentHP);
        Assert.AreEqual(second + partnerHeal, partner.CurrentHP);
        Assert.AreEqual(foe, enemies[0].CurrentHP);
    }
}
