using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

public sealed class InnerEnemyBattleTests
{
    private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
    private static EnemyRoster_SO Roster => AssetDatabase.LoadAssetAtPath<EnemyRoster_SO>("Assets/Data/Enemies/EnemyGroup/EnemyRoster.asset");
    private static EnemyRoster_SO.DangerPool Inner => Roster.GetDangerPool(MapDangerBand.Inner);
    private static IEnumerable<EnemyGroup_SO> Groups => Inner.standardGroups.Concat(Inner.eliteGroups);
    private AgentBattleSession session;
    private BattleButton battle;
    private BattleAllyController ally;
    private BattleEnemyController[] foes;
    private BattleEnemyController Enemy => foes[0];

    private void StartFight(int id)
    {
        // The catalogue opens a preview scene, which can unload an unreferenced group.
        var catalogue = AgentBattleSession.Catalogue();
        var group = Groups.Single(g => g.groupID == id);
        var character = Load<CharacterData_SO>(catalogue.characters.Single(item => item.name == "Chara").id);
        var weapon = Load<Weapon_SO>(catalogue.weapons.Single(item => item.name == "新手木剑").id);
        var encounter = new BattleEncounterData
        {
            enemyGroup = group,
            tileType = id < 54 ? MapTileType.Battle : MapTileType.Elite,
            partyMembers = new List<RunPartyMemberState>
            {
                new RunPartyMemberState { characterData = character, weaponData = weapon, maxHP = 500, currentHP = 500 }
            }
        };
        session = new AgentBattleSession(new AgentBattleRequest { seed = id }, encounter, null);
        var root = (GameObject)typeof(AgentBattleSession).GetField("root", Private).GetValue(session);
        battle = root.GetComponentInChildren<BattleButton>(true);
        foes = root.GetComponentsInChildren<BattleEnemyController>(true).OrderBy(e => e.FormationSlotIndex).ToArray();
        ally = root.GetComponentInChildren<BattleAllyController>(true);
        Assert.AreEqual(group.enemies.Count, foes.Length);
    }

    [TearDown]
    public void TearDown()
    {
        session?.Dispose();
        session = null;
    }

    private static T Load<T>(string guid) where T : Object => AssetDatabase.LoadAssetAtPath<T>(AssetDatabase.GUIDToAssetPath(guid));
    private object Invoke(string method, params object[] args) => typeof(BattleButton).GetMethod(method, Private).Invoke(battle, args);

    private static void Drain(IEnumerator action)
    {
        while (action.MoveNext())
            if (action.Current is IEnumerator nested) Drain(nested);
    }

    private void Next()
    {
        Drain(battle.ExecuteHeadlessRound());
        Assert.IsFalse(battle.HeadlessCompleted);
        battle.PrepareHeadlessRound();
    }

    private InnerMove Move(int slot = 0, int unit = 0) =>
        foes[unit].GetSelectedSkillForButton(foes[unit].SpeedButtons[slot]).innerMove;

    private string InnerHint()
    {
        var memory = typeof(BattleEnemyController).GetProperty("Inner", Private).GetValue(Enemy);
        return (string)memory.GetType().GetMethod("Hint", Private).Invoke(memory, null);
    }

    private void Trigger(int slot, int die, EnemySkill_SO.DiceEffectTrigger trigger, int unit = 0)
    {
        var enemy = foes[unit];
        enemy.ActivateSelectedSkillForButton(enemy.SpeedButtons[slot]);
        Invoke("ApplyEnemyTriggeredEffects", enemy, ally, die, trigger, 0);
    }

    [Test]
    public void RosterAssetsAndSkillRangesAreComplete()
    {
        Assert.AreEqual(8, Inner.standardGroups.Count);
        Assert.AreEqual(4, Inner.eliteGroups.Count);
        CollectionAssert.AreEquivalent(Enumerable.Range(46, 12), Groups.Select(g => g.groupID));
        var enemies = Groups.SelectMany(g => g.enemies).Distinct().ToArray();
        Assert.AreEqual(13, enemies.Length);
        Assert.AreEqual(13, enemies.Select(e => e.enemyID).Distinct().Count());
        var moves = new HashSet<InnerMove>();
        int dice = 0;
        foreach (var enemy in enemies)
        {
            Assert.NotNull(enemy.enemySprite, enemy.name);
            Assert.AreNotEqual(InnerEnemyKind.None, enemy.innerKind);
            foreach (var stage in enemy.stageSprites) Assert.NotNull(stage.stageSprite);
            foreach (var skill in enemy.skillPool.Concat(enemy.battleStartGrantedAllySkills.Select(g => g.skill)))
            {
                Assert.IsTrue(moves.Add(skill.innerMove), skill.name);
                Assert.AreNotEqual(InnerMove.None, skill.innerMove);
                int count = skill.diceCount;
                dice += count;
                Assert.AreEqual(count, skill.dicePowerRanges.Length, skill.name);
                Assert.AreEqual(count, skill.diceSkillCategories.Length, skill.name);
                Assert.AreEqual(count, skill.diceEffectSettings.Length, skill.name);
                Assert.AreEqual(skill.innerMove == InnerMove.PaintEye ? 1 : 0, skill.energyCost);
                foreach (var entry in skill.diceEffectSettings)
                    foreach (var effect in entry.statusEffects) Assert.NotNull(effect.statusData, skill.name);
            }
        }
        Assert.AreEqual(47, moves.Count);
        Assert.AreEqual(80, dice);
    }

    [Test]
    public void EachEnemyDieHasItsOwnPoseAndOnlyTheDragonChangesWhenPainted()
    {
        var poses = new HashSet<Sprite>();
        foreach (var data in Groups.SelectMany(g => g.enemies).Distinct())
        {
            if (data.StageCount > 1)
                Assert.AreNotSame(data.GetStageSprite(0), data.GetStageSprite(1), data.name);
            foreach (var skill in data.skillPool)
            {
                Assert.AreEqual(skill.diceCount, skill.dicePresentationSettings.Length, skill.name);
                for (int i = 0; i < skill.diceCount; i++)
                {
                    var fx = skill.GetDicePresentationSettings(i);
                    var pose = fx.skillSpriteOverride;
                    Assert.NotNull(pose, skill.name);
                    Assert.IsTrue(poses.Add(pose), pose.name);
                    Assert.AreNotSame(data.enemySprite, pose);
                    Assert.AreEqual(data.enemySprite.rect.size, pose.rect.size, pose.name);
                    Assert.AreEqual(data.enemySprite.pivot, pose.pivot, pose.name);
                    Assert.AreEqual(data.enemySprite.pixelsPerUnit, pose.pixelsPerUnit, pose.name);
                    Assert.IsTrue(fx.overrideSkillSpriteDuration);
                    Assert.AreEqual(0.5f, fx.skillSpriteDuration);
                }
            }
        }
        Assert.AreEqual(79, poses.Count);

        StartFight(56);
        var paint = ally.GetAvailableSkills().Single(s => s.innerMove == InnerMove.PaintEye);
        Assert.IsNull(paint.GetDicePresentationSettings(0).skillSpriteOverride);
        var slot = ally.SpeedButtons[0];
        Assert.IsTrue(ally.SetSelectedSkillIndexForButton(slot, Array.IndexOf(ally.GetAvailableSkills(), paint)));
        Assert.IsTrue(slot.TryAssignTarget(Enemy.SpeedButtons[0]));
        ally.ActivateSelectedSkillForButton(slot);
        Assert.AreSame(Enemy.enemyData.enemySprite, Enemy.GetCurrentStageSprite());
        Invoke("OnInnerPlayerAction", ally, Enemy, slot);
        Assert.NotNull(Enemy.enemyData.innerPassiveSprite);
        Assert.AreSame(Enemy.enemyData.innerPassiveSprite, Enemy.GetCurrentStageSprite());
        Assert.AreEqual(0, Enemy.CurrentStageIndex);
        Assert.AreEqual(2, Enemy.TakeAttackDiceDamage(8, 0, 8));
    }

    [Test]
    public void ExclusiveDropsAreUniqueGuaranteedAndCannotBeBoughtEvenFromSavedStock()
    {
        var catalogue = AssetDatabase.LoadAssetAtPath<MerchantCatalog_SO>("Assets/Data/Economy/MerchantCatalog.asset");
        var saved = RunSaveAssetCatalogBuilder.Build(new RunSaveAssetCatalogBuildRequest { enemyRoster = Roster });
        var ids = new HashSet<int>();
        foreach (var group in Groups)
        {
            var drops = group.lootTables.Single().Drops;
            var rolled = new Dictionary<LootItem_SO, int>();
            BattleLootDropRollService.RollTableLootDrops(group.lootTables.Single(), new System.Random(1), rolled, new List<LootItem_SO>());
            Assert.AreEqual(group.groupID == 54 ? 2 : 1, drops.Count);
            foreach (var drop in drops)
            {
                var item = drop.lootItem;
                Assert.IsTrue(ids.Add(item.lootID));
                Assert.AreEqual(1, rolled[item]);
                Assert.AreSame(item, saved.ResolveLoot(MainMenuRunSaveSystem.GetLootId(item)));
                Assert.NotNull(item.attribute);
                Assert.NotNull(item.icon);
                Assert.AreEqual(1, drop.dropChance);
                Assert.AreEqual(1, drop.minAmount);
                Assert.AreEqual(1, drop.maxAmount);
                Assert.AreEqual(item.lootID >= 36 && item.lootID <= 39 ? LootRarity.Epic : LootRarity.Rare, item.rarity);
                Assert.IsFalse(catalogue.lootEntries.Any(e => e.lootItem == item));
                var goods = new MerchantCatalog_SO.LootGoodsEntry { lootItem = item };
                Assert.IsFalse(MerchantOfferFactoryService.TryCreateLootOffer(goods, new System.Random(1), out _));
                var offer = new MerchantOfferState { itemType = MerchantItemType.Loot, lootItem = item, price = 1 };
                var tile = new BoardTileData { tileType = MapTileType.Merchant, merchantStockGenerated = true,
                    merchantOffers = new List<MerchantOfferState> { offer } };
                var state = new RunState { money = 100 };
                Assert.IsFalse(MerchantPurchaseService.TryPurchaseOffer(state, tile, offer).success);
                Assert.AreEqual(100, state.money);
                MerchantStockService.EnsureStock(tile, catalogue, state, null);
                Assert.IsEmpty(tile.merchantOffers);
            }
        }
        CollectionAssert.AreEquivalent(Enumerable.Range(28, 13), ids);
    }

    [Test]
    public void AllShopSourcesSkipExclusiveLootWhileKeepingOtherGoods()
    {
        var banned = Groups.SelectMany(g => g.lootTables.Single().Drops).Select(drop => drop.lootItem).ToList();
        var catalog = ScriptableObject.CreateInstance<MerchantCatalog_SO>();
        var dungeon = ScriptableObject.CreateInstance<SpecialDungeon_SO>();
        var blueprint = ScriptableObject.CreateInstance<CraftingBlueprint_SO>();
        try
        {
            var source = AssetDatabase.LoadAssetAtPath<MerchantCatalog_SO>("Assets/Data/Economy/MerchantCatalog.asset");
            var available = MerchantCatalogLiveData.Read(source).available.Where(a => a.category == "loot").Select(a => a.asset.path);
            Assert.IsFalse(banned.Select(AssetDatabase.GetAssetPath).Intersect(available).Any());
            var regular = source.GetValidLootEntries().Take(2).ToArray();
            catalog.minTotalGoodsCount = catalog.maxTotalGoodsCount = 1;
            catalog.weaponMinimumCount.minimumCount = 0;
            catalog.blueprintMinimumCount.minimumCount = 0;
            catalog.relicMinimumCount.minimumCount = 0;
            catalog.lootEntries.AddRange(regular);
            var fixedStock = new SpecialDungeonTileEntry { tileType = MapTileType.Merchant };
            dungeon.entries.Add(fixedStock);
            blueprint.materialRequirements = new List<CraftingMaterialRequirement>();
            foreach (var item in banned.Append(regular[0].lootItem))
            {
                if (item.excludeFromMerchants)
                    catalog.lootEntries.Add(new MerchantCatalog_SO.LootGoodsEntry { lootItem = item, weight = 10000 });
                fixedStock.merchantOffers.Add(new SpecialDungeonMerchantOfferEntry { itemType = MerchantItemType.Loot, lootItem = item });
                blueprint.materialRequirements.Add(new CraftingMaterialRequirement { lootItem = item, amount = 2 });
            }
            Assert.AreEqual(2, catalog.GetValidLootEntries().Count);
            var merchant = new BoardTileData { tileType = MapTileType.Merchant };
            var state = new RunState();
            Assert.IsTrue(MerchantStockService.TryGenerateInitialStock(merchant, catalog, state, null, new System.Random(2)));
            Assert.AreEqual(1, merchant.merchantOffers.Count);
            Assert.IsTrue(merchant.merchantOffers.All(o => !banned.Contains(o.lootItem)));
            Assert.Greater(MerchantStockService.RefreshOffers(merchant, catalog, state, null, new System.Random(3)), 0);
            Assert.IsTrue(merchant.merchantOffers.All(o => !banned.Contains(o.lootItem)));
            var scripted = SpecialDungeonBoardBuilder.Build(dungeon, 123).tiles[2].merchantOffers;
            Assert.AreSame(regular[0].lootItem, scripted.Single().lootItem);
            var tutorial = new BoardTileData { tileType = MapTileType.Merchant };
            Assert.IsTrue(MapTutorialMerchantStockService.TryApplyTutorialStock(tutorial, blueprint));
            Assert.AreEqual(3, tutorial.merchantOffers.Count);
            Assert.IsFalse(tutorial.merchantOffers.Any(o => banned.Contains(o.lootItem)));
        }
        finally
        {
            Object.DestroyImmediate(catalog);
            Object.DestroyImmediate(dungeon);
            Object.DestroyImmediate(blueprint);
        }
    }

    [TestCase(46)]
    [TestCase(50)]
    [TestCase(54)]
    public void PositionalMovesStartOnTheLeftWithoutTakingUnusedAnchors(int group)
    {
        var enemies = Groups.Single(g => g.groupID == group).GetEnemies();
        var anchors = new List<Transform>();
        try
        {
            // SampleScene orders the first three enemy anchors right, left, centre.
            foreach (float x in new[] { 7.84f, 4.50f, 5.88f, 2f })
            {
                var anchor = new GameObject("Enemy anchor").transform;
                anchor.position = Vector3.right * x;
                anchors.Add(anchor);
            }
            var expected = anchors.Take(enemies.Count).OrderBy(t => t.position.x)
                .Concat(anchors.Skip(enemies.Count)).ToList();
            typeof(BattleSceneEncounterBootstrap)
                .GetMethod("OrderInnerFormationAnchors", BindingFlags.Static | BindingFlags.NonPublic)
                .Invoke(null, new object[] { enemies, anchors });
            CollectionAssert.AreEqual(expected, anchors);
        }
        finally
        {
            foreach (var anchor in anchors) Object.DestroyImmediate(anchor.gameObject);
        }
    }

    [Test]
    public void FrontSlotLeavesEqualScreenSpaceForBothPawnsWithoutMovingTheRow()
    {
        var camera = new GameObject("Formation camera").AddComponent<Camera>();
        try
        {
            camera.transform.position = new Vector3(0f, 4f, -16f);
            var left = new Vector3(4.5f, 0f, 3.35f);
            var front = new Vector3(5.88f, 0f, -3.48f);
            var right = new Vector3(7.84f, 0f, 0f);
            var center = typeof(BattleSceneEncounterBootstrap)
                .GetMethod("CenterInnerFormationSlot", BindingFlags.Static | BindingFlags.NonPublic);
            var slot = (Vector3)center.Invoke(null, new object[] { camera, left, front, right });
            Assert.AreEqual(front.y, slot.y);
            Assert.AreEqual(front.z, slot.z);
            float midpoint = (camera.WorldToViewportPoint(left).x + camera.WorldToViewportPoint(right).x) / 2;
            Assert.AreEqual(midpoint, camera.WorldToViewportPoint(slot).x, 0.0001f);
            Assert.AreEqual(front, center.Invoke(null, new object[] { null, left, front, right }));
        }
        finally
        {
            Object.DestroyImmediate(camera.gameObject);
        }
    }

    [Test]
    public void BothGlidersDiveAfterTheirOwnAttackHitsAndMustThenReset()
    {
        StartFight(46);
        Assert.AreEqual(InnerMove.Forage, Move());
        Assert.AreEqual(InnerMove.Cover, Move(0, 1));
        Next();
        Assert.AreEqual(InnerMove.Dive, Move());
        Assert.AreEqual(InnerMove.Dive, Move(0, 1));
        Assert.IsTrue(foes.All(e => e.GetCurrentStageSprite() == e.enemyData.innerPassiveSprite));
        Next();
        Assert.IsTrue(foes.All(e => e.GetCurrentStageSprite() == e.enemyData.enemySprite));
        Assert.AreEqual(InnerMove.Forage, Move());
        Assert.AreEqual(InnerMove.Cover, Move(0, 1));
    }

    [Test]
    public void WinningIdentityCheckMarksOnlyForTheFollowingRound()
    {
        StartFight(48);
        Enemy.ActivateSelectedSkillForButton(Enemy.SpeedButtons[1]);
        Invoke("ResolveClashImpactPlan", new BattleClashImpactPlan { ApplyAllyClashWinEffects = true },
            ally, Enemy, 0, null, null);
        Assert.AreEqual(0, ally.GetStatusStacks("targetTemp"));
        Next();
        Assert.AreEqual(1, ally.GetStatusStacks("targetTemp"));
        Assert.AreSame(Enemy.enemyData.innerPassiveSprite, Enemy.GetCurrentStageSprite());
        int before = ally.CurrentHP;
        Trigger(1, 1, EnemySkill_SO.DiceEffectTrigger.OnHit);
        Assert.AreEqual(before - 2, ally.CurrentHP);
        Next();
        Assert.AreEqual(0, ally.GetStatusStacks("targetTemp"));
        Assert.AreSame(Enemy.enemyData.enemySprite, Enemy.GetCurrentStageSprite());
    }

    [TestCase(48)]
    [TestCase(53)]
    public void RecordedTargetExpiresBeforeTheNextPreparation(int group)
    {
        StartFight(group);
        if (group == 48)
        {
            Enemy.ActivateSelectedSkillForButton(Enemy.SpeedButtons[1]);
            Invoke("ResolveClashImpactPlan", new BattleClashImpactPlan { ApplyAllyClashWinEffects = true },
                ally, Enemy, 0, null, null);
        }
        else
            ally.TakeDamage(10);

        Next();
        StringAssert.Contains(ally.GetSettlementDisplayName(), InnerHint());
        Drain(battle.ExecuteHeadlessRound());
        StringAssert.DoesNotContain(ally.GetSettlementDisplayName(), InnerHint());
        Assert.AreSame(Enemy.enemyData.enemySprite, Enemy.GetCurrentStageSprite());
    }

    [Test]
    public void BoxerOnlyAwardsTheLeadingSideAndResetsTheBout()
    {
        StartFight(55);
        string emptyScore = InnerHint();
        Enemy.ActivateSelectedSkillForButton(Enemy.SpeedButtons[1]);
        Invoke("ResolveClashImpactPlan", new BattleClashImpactPlan { ApplyEnemyClashWinEffects = true },
            ally, Enemy, 0, null, null);
        Next();
        Assert.AreEqual(0, Enemy.GetStatusStacks("strength"));
        Next();
        Assert.AreEqual(1, Enemy.GetStatusStacks("strength"));
        Assert.AreEqual(0, ally.GetStatusStacks("strength"));
        Assert.AreNotEqual(emptyScore, InnerHint());
        Drain(battle.ExecuteHeadlessRound());
        Assert.AreEqual(emptyScore, InnerHint());
        battle.PrepareHeadlessRound();
        Assert.AreEqual(0, Enemy.GetStatusStacks("strength"));
        Next();
        Next();
        Assert.AreEqual(0, Enemy.GetStatusStacks("strength"));
    }

    [Test]
    public void StormChargesOnlyExecutedPaidSlotsAndBurstClearsAllStacks()
    {
        StartFight(51);
        Assert.AreEqual(InnerMove.Rumble, Move(2));
        var skill = ScriptableObject.CreateInstance<EnemySkill_SO>();
        try
        {
            skill.energyCost = 3;
            ally.GrantTemporarySkill(skill);
            var slot = ally.SpeedButtons[0];
            Assert.IsTrue(ally.SetSelectedSkillIndexForButton(slot, Array.IndexOf(ally.GetAvailableSkills(), skill)));
            Assert.IsTrue(slot.TryAssignTarget(Enemy.SpeedButtons[0]));
            slot.DisconnectLine();
            Assert.AreEqual(0, ally.GetStatusStacks("current"));
            Assert.IsTrue(slot.TryAssignTarget(Enemy.SpeedButtons[0]));
            Invoke("CommitReservedSharedEnergy");
            Assert.AreEqual(0, ally.GetStatusStacks("current"));
            Invoke("OnInnerPlayerAction", ally, Enemy, slot);
            Assert.AreEqual(2, ally.GetStatusStacks("current"));
            Assert.AreEqual(InnerMove.Rumble, Move(2));
            Invoke("OnInnerPlayerAction", ally, Enemy, slot);
            Assert.AreEqual(2, ally.GetStatusStacks("current"));
            slot.DisconnectLine();
            Next();
            Assert.AreEqual(InnerMove.Lightning, Move(2));
            var current = Enemy.enemyData.innerPassiveStatus;
            ally.AddStatus(current, current.StatusId, current.DisplayName, 8);
            int hp = ally.CurrentHP;
            Trigger(2, 0, EnemySkill_SO.DiceEffectTrigger.OnHit);
            Assert.AreEqual(hp - 4, ally.CurrentHP);
            Assert.AreEqual(0, ally.GetStatusStacks(current));
        }
        finally
        {
            Object.DestroyImmediate(skill);
        }
    }

    [TestCase(46), TestCase(47), TestCase(48), TestCase(49), TestCase(50), TestCase(51)]
    [TestCase(52), TestCase(53), TestCase(54), TestCase(55), TestCase(56), TestCase(57)]
    public void FourRoundsUseLegalDistinctSkillsAndResolveEverySlot(int id)
    {
        StartFight(id);
        for (int r = 1; r <= 4; r++)
        {
            foreach (var enemy in foes)
            {
                Assert.AreEqual(enemy.BaseSpeedButtonCount, enemy.SpeedButtons.Count);
                var skills = enemy.SpeedButtons.Select(enemy.GetSelectedSkillForButton).ToArray();
                Assert.IsFalse(skills.Contains(null));
                Assert.AreEqual(skills.Length, skills.Distinct().Count());
                foreach (var s in skills)
                    Assert.IsTrue(s.allowedEnemyStages.Count == 0 || s.allowedEnemyStages.Contains(enemy.CurrentStageIndex + 1));
            }
            if (id == 54)
            {
                Assert.AreEqual(r >= 3 ? InnerMove.Diagonal : InnerMove.Advance, Move(0, 0));
                Assert.AreEqual(r >= 4 ? InnerMove.Diagonal : InnerMove.Advance, Move(0, 2));
            }
            if (id == 55) Assert.AreEqual(r == 3 ? InnerMove.Heavy : InnerMove.Jab, Move());
            if (id == 57) Assert.AreEqual(r % 2 == 0 ? InnerMove.Fall : InnerMove.Pull, Move(2));
            Next();
        }
    }

    [Test]
    public void BoilerCountsBlockedHitsButCanOnlyShutDownOnce()
    {
        StartFight(47);
        for (int i = 0; i < 4; i++) Enemy.TakeAttackDiceDamage(0, 0, 1);
        Assert.AreEqual(3, Enemy.SpeedButtons.Count);
        Next();
        Assert.AreEqual(1, Enemy.Speed);
        Assert.AreEqual(1, Enemy.SpeedButtons.Count);
        Assert.AreEqual(InnerMove.Vent, Move());
        Assert.AreSame(Enemy.enemyData.GetStageSprite(1), Enemy.GetCurrentStageSprite());
        int hp = Enemy.CurrentHP;
        Next();
        Assert.AreEqual(hp - 3, Enemy.CurrentHP);
        Assert.AreEqual(InnerMove.Furnace, Move(2));
        Assert.AreSame(Enemy.enemyData.innerPassiveSprite, Enemy.GetCurrentStageSprite());
        for (int i = 0; i < 4; i++) Enemy.TakeAttackDiceDamage(1, 0, 1);
        Next();
        Assert.AreEqual(3, Enemy.SpeedButtons.Count);
    }

    [Test]
    public void LampIgnoresSeparateDamageAndChecksLastRound()
    {
        StartFight(49);
        Assert.AreEqual(InnerMove.Ebb, Move(1));
        Assert.AreEqual(3, Enemy.TakeDamage(3));
        Assert.AreSame(Enemy.enemyData.enemySprite, Enemy.GetCurrentStageSprite());
        Assert.AreEqual(0, Enemy.TakeAttackDiceDamage(2, 0, 2));
        Assert.AreSame(Enemy.enemyData.innerPassiveSprite, Enemy.GetCurrentStageSprite());
        Assert.AreEqual(4, Enemy.TakeAttackDiceDamage(4, 0, 4));
        Next();
        Assert.AreEqual(InnerMove.Ebb, Move(1));
        Assert.AreSame(Enemy.enemyData.enemySprite, Enemy.GetCurrentStageSprite());
        Next();
        Assert.AreEqual(InnerMove.Surge, Move(1));
    }

    [Test]
    public void SporesChainAndTheLastMushroomKeepsItsPlanUntilNextRound()
    {
        StartFight(50);
        Assert.AreEqual(InnerMove.Hold, Move());
        foes[1].TakeDamage(foes[1].CurrentHP - 3);
        int hp = foes[2].CurrentHP;
        Enemy.KillInstantly();
        Assert.IsTrue(foes[1].IsDead);
        Assert.AreEqual(hp - 6, foes[2].CurrentHP);
        Assert.AreEqual(InnerMove.Spores, Move(0, 2));
        Next();
        Assert.AreEqual(InnerMove.Sneeze, Move(0, 2));
    }

    [Test]
    public void HeartUsesCurrentHealthParityWithoutTransformingMidRound()
    {
        StartFight(52);
        Assert.AreEqual(InnerMove.Leap, Move());
        Enemy.TakeDamage(1);
        Assert.AreEqual(InnerMove.Leap, Move());
        Next();
        Assert.AreEqual(InnerMove.Reflow, Move());
        Assert.AreSame(Enemy.enemyData.GetStageSprite(1), Enemy.GetCurrentStageSprite());
        Assert.LessOrEqual(Enemy.Speed, 3);
    }

    [Test]
    public void AngelRescueUsesActualHealingToEnhanceRetest()
    {
        StartFight(53);
        ally.TakeDamage(10);
        int before = ally.CurrentHP;
        Trigger(1, 0, EnemySkill_SO.DiceEffectTrigger.OnSkillUse);
        Assert.AreEqual(before + 4, ally.CurrentHP);
        Next();
        Assert.AreEqual(InnerMove.Retest, Move(1));
        before = ally.CurrentHP;
        Trigger(1, 1, EnemySkill_SO.DiceEffectTrigger.OnHit);
        Assert.AreEqual(before - 2, ally.CurrentHP);
    }

    [TestCase(0), TestCase(1), TestCase(3)]
    public void KillingKingEndsBothPiecesIrrespectiveOfPromotionOrPriorDeath(int route)
    {
        StartFight(54);
        if (route == 1) foes[0].KillInstantly();
        if (route == 3) { Next(); Next(); Next(); }
        foes[1].KillInstantly();
        Assert.IsTrue(foes.All(e => e.IsDead));
    }

    [Test]
    public void PaintEyeIsTemporaryAndChangesTheDamageLimitOnlyOnNextTurn()
    {
        StartFight(56);
        var skill = ally.GetAvailableSkills().Single(s => s.innerMove == InnerMove.PaintEye);
        Assert.IsTrue(ally.IsTemporarySkill(skill));
        Assert.AreEqual(2, Enemy.TakeAttackDiceDamage(10, 0, 10));
        Assert.AreEqual(5, Enemy.TakeDamage(5));
        var source = ally.SpeedButtons[0];
        Assert.IsTrue(ally.SetSelectedSkillIndexForButton(source, Array.IndexOf(ally.GetAvailableSkills(), skill)));
        Assert.IsTrue(source.TryAssignTarget(Enemy.SpeedButtons[0]));
        source.DisconnectLine();
        Assert.IsTrue(ally.IsTemporarySkill(skill));
        Assert.IsTrue(source.TryAssignTarget(Enemy.SpeedButtons[0]));
        Next();
        Assert.IsFalse(ally.IsTemporarySkill(skill));
        Assert.AreEqual(1, Enemy.CurrentStageIndex);
        Assert.AreSame(Enemy.enemyData.GetStageSprite(1), Enemy.GetCurrentStageSprite());
        Assert.AreEqual(2, Enemy.SpeedButtons.Count);
        Assert.AreEqual(10, Enemy.TakeAttackDiceDamage(10, 0, 10));
    }

    [Test]
    public void MoonReversesEachSlotAndPreservesOwnerSpeeds()
    {
        StartFight(57);
        Next();
        ally.SetRoundSpeed(7);
        Enemy.SpeedButtons[0].Speed = 1;
        Enemy.SpeedButtons[1].Speed = 4;
        Enemy.SpeedButtons[2].Speed = 5;
        Invoke("ReverseMoonSpeeds", new[] { ally }, foes);
        Assert.AreEqual(1, ally.Speed);
        Assert.AreEqual(7, Enemy.Speed);
        CollectionAssert.AreEqual(new[] { 7, 4, 3 }, Enemy.SpeedButtons.Select(b => b.Speed));
    }
}
