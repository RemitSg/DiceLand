using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

public sealed class InnerForgeTests
{
    // Indexed by the exclusive loot ID, starting with 028. The pawn drops 040.
    private static readonly int[] WeaponIds = { 106, 205, 107, 9, 306, 206, 307, 10, 11, 207, 308, 109, 108 };
    private static EnemyRoster_SO Roster => Load<EnemyRoster_SO>("Assets/Data/Enemies/EnemyGroup/EnemyRoster.asset");
    private static BlueprintTable_SO Main => Load<BlueprintTable_SO>("Assets/Data/Scroll/MainBlueprintTable.asset");
    private static BlueprintTable_SO Treasure => Load<BlueprintTable_SO>("Assets/Resources/TreasureBlueprintTable.asset");
    private static MerchantCatalog_SO Shop => Load<MerchantCatalog_SO>("Assets/Data/Economy/MerchantCatalog.asset");
    private static WeaponCatalog_SO Weapons => Load<WeaponCatalog_SO>("Assets/Data/Weapons/WeaponCatalog.asset");
    private static T Load<T>(string path) where T : UnityEngine.Object => AssetDatabase.LoadAssetAtPath<T>(path);

    internal static RunPartyMemberState Bearer(Weapon_SO weapon)
    {
        var character = AssetDatabase.FindAssets("t:CharacterData_SO", new[] { "Assets/Data/Characters" })
            .Select(guid => Load<CharacterData_SO>(AssetDatabase.GUIDToAssetPath(guid)))
            .First(c => c.compatibleWeaponType == weapon.weaponType);
        return new RunPartyMemberState { characterData = character, maxHP = 500, currentHP = 500 };
    }

    [Test]
    public void EveryInnerDropHasOneRecipeWithBuyableExtrasAndAUsableWeapon()
    {
        var inner = Roster.GetDangerPool(MapDangerBand.Inner);
        var shop = Shop;
        var saved = RunSaveAssetCatalogBuilder.Build(new RunSaveAssetCatalogBuildRequest
        {
            enemyRoster = Roster, merchantCatalog = shop
        });
        var skills = new HashSet<EnemySkill_SO>();
        var icons = new HashSet<Sprite>();
        var seen = new HashSet<int>();
        foreach (var group in inner.standardGroups.Concat(inner.eliteGroups))
        {
            var rolled = new Dictionary<LootItem_SO, int>();
            BattleLootDropRollService.RollTableLootDrops(group.lootTables.Single(), new System.Random(1), rolled, new List<LootItem_SO>());
            foreach (var pair in rolled)
            {
                var core = pair.Key;
                int id = WeaponIds[core.lootID - 28];
                Assert.IsTrue(seen.Add(id));
                Assert.AreEqual(1, pair.Value);
                var recipe = Main.Blueprints.Single(b => b.blueprintID == id);
                Assert.AreSame(recipe, Main.Blueprints.Single(b => b.materialRequirements.Any(m => m.lootItem == core)));
                Assert.AreSame(recipe, Treasure.Blueprints.Single(b => b.blueprintID == id));
                var offer = shop.GetValidBlueprintEntries().Single(e => e.blueprintData.blueprintID == id);
                Assert.AreSame(recipe, offer.blueprintData);
                Assert.AreEqual(core.rarity, recipe.rarity);
                Assert.IsTrue(recipe.requiresInnerRing);
                Assert.IsFalse(shop.GetValidLootEntries().Any(e => e.lootItem == core));
                var weapon = recipe.targetWeapon;
                Assert.AreSame(Weapons.GetWeaponById(id), weapon);
                Assert.IsFalse(Weapons.Weapons.Single(e => e.weapon == weapon).starterAvailable);
                Assert.IsFalse(shop.GetValidWeaponEntries().Any(e => e.weaponData == weapon));
                Assert.AreSame(recipe, saved.ResolveBlueprint(MainMenuRunSaveSystem.GetBlueprintId(recipe)));
                Assert.AreSame(weapon, saved.ResolveWeapon(MainMenuRunSaveSystem.GetWeaponId(weapon)));
                Assert.NotNull(recipe.icon);
                Assert.NotNull(weapon.icon);
                Assert.IsTrue(icons.Add(recipe.icon) && icons.Add(weapon.icon));
                Assert.AreSame(weapon.icon, weapon.weaponPrefab.GetComponentInChildren<SpriteRenderer>(true).sprite);
                Assert.NotNull(weapon.weaponPrefab.transform.Find("HoldPoint"));
                Assert.AreEqual(4, weapon.skillPool.Length);
                Assert.AreEqual(0, weapon.GetDefaultSkill().energyCost);
                foreach (var skill in weapon.skillPool)
                {
                    Assert.IsTrue(skills.Add(skill), skill.name);
                    Assert.AreEqual(skill.diceCount, skill.dicePowerRanges.Length, skill.name);
                    foreach (var die in skill.diceEffectSettings)
                        foreach (var effect in die.statusEffects) Assert.NotNull(effect.statusData, skill.name);
                }

                var state = new RunState { boardSize = 9 };
                var requirements = RunCraftingService.GetRequirements(recipe);
                Assert.AreEqual(3, requirements.Count);
                Assert.AreEqual(1, requirements.Single(m => m.lootItem == core).amount);
                foreach (var extra in requirements.Where(m => m.lootItem != core))
                {
                    Assert.IsTrue(shop.GetValidLootEntries().Any(e => e.lootItem == extra.lootItem), extra.lootItem.name);
                    state.AddLoot(extra.lootItem, extra.amount);
                }
                Assert.AreEqual(RunCraftingService.Availability.Unavailable,
                    RunCraftingService.CheckAvailability(state, recipe, out _));
                Assert.IsTrue(MerchantOfferFactoryService.TryCreateBlueprintOffer(offer, new System.Random(id), out var sale));
                Assert.That(sale.price, Is.InRange(offer.minPrice, offer.maxPrice));
                var tile = new BoardTileData
                {
                    tileType = MapTileType.Merchant, merchantStockGenerated = true,
                    merchantOffers = new List<MerchantOfferState> { sale }
                };
                state.money = sale.price;
                Assert.IsTrue(MerchantPurchaseService.TryPurchaseOffer(state, tile, sale).success, recipe.name);
                Assert.IsTrue(sale.isSoldOut);
                Assert.AreEqual(0, state.money);
                Assert.AreEqual(1, state.GetBlueprintAmount(recipe));
                Assert.AreEqual(RunCraftingService.Availability.InsufficientMaterials,
                    RunCraftingService.CheckAvailability(state, recipe, out _));
                Assert.IsFalse(RunCraftingService.TryCraft(state, recipe, out _));
                state.AddLoot(core, pair.Value);
                Assert.IsTrue(RunCraftingService.TryCraft(state, recipe, out var error), error);
                foreach (var part in requirements) Assert.AreEqual(0, state.GetLootAmount(part.lootItem));
                Assert.AreEqual(1, state.GetWeaponAmount(weapon));
                Assert.AreEqual(1, state.GetBlueprintAmount(recipe));
                Assert.IsFalse(RunCraftingService.TryCraft(state, recipe, out _));
                state.partyMembers.Add(Bearer(weapon));
                Assert.IsTrue(state.TryEquipWeapon(weapon, out var member, out error), error);
                Assert.AreSame(weapon, member.weaponData);
                foreach (var part in requirements) state.AddLoot(part.lootItem, part.amount);
                Assert.IsTrue(RunCraftingService.TryCraft(state, recipe, out error), error);
                Assert.AreEqual(2, state.GetWeaponAmount(weapon));
                Assert.AreEqual(1, state.GetBlueprintAmount(recipe));
                Assert.AreEqual(2, state.settlementStats.craftedWeaponCount);
            }
        }
        CollectionAssert.AreEquivalent(WeaponIds, seen);
    }

    [Test]
    public void ExclusiveDropsLeadToPricedScrollsInNewShopsAndOnPaidRefresh()
    {
        var catalog = Shop;
        var difficulty = Load<DifficultyConfig_SO>("Assets/Data/Game/NormalConfig.asset");
        foreach (int id in WeaponIds)
        {
            var entry = catalog.GetValidBlueprintEntries().Single(x => x.blueprintData.blueprintID == id);
            var plan = entry.blueprintData;
            var parts = RunCraftingService.GetRequirements(plan);
            var drop = parts.Single(p => p.lootItem.excludeFromMerchants);
            var state = new RunState { boardSize = 9, money = 500 };
            state.AddLoot(drop.lootItem, drop.amount);

            var fresh = new BoardTileData { tileType = MapTileType.Merchant, encounterSeed = 1000 + id };
            MerchantStockService.EnsureStock(fresh, catalog, state, difficulty);
            var scroll = fresh.merchantOffers.Single(o => o.blueprintData == plan);
            Assert.That(scroll.price, Is.InRange(entry.minPrice, entry.maxPrice));
            Assert.IsFalse(fresh.merchantOffers.Any(o => o.lootItem != null && o.lootItem.excludeFromMerchants));

            var oldPlan = Main.Blueprints.First(p => !p.requiresInnerRing);
            var visited = new BoardTileData { tileType = MapTileType.Merchant, merchantStockGenerated = true };
            visited.merchantOffers.Add(new MerchantOfferState { itemType = MerchantItemType.Blueprint, blueprintData = oldPlan });
            MerchantStockService.EnsureStock(visited, catalog, state, difficulty);
            Assert.AreSame(oldPlan, visited.merchantOffers.Single().blueprintData);
            int cost = MerchantStockService.RefreshCost(state, visited, difficulty);
            Assert.IsTrue(MerchantStockService.TryRefreshStock(state, visited, catalog, difficulty, out var error), error);
            Assert.AreEqual(500 - cost, state.money);
            var sale = visited.merchantOffers.Single();
            Assert.AreSame(plan, sale.blueprintData);
            Assert.That(sale.price, Is.InRange(entry.minPrice, entry.maxPrice));
            int price = sale.price;
            Assert.IsTrue(MerchantPurchaseService.TryPurchaseOffer(state, visited, sale).success);
            Assert.AreEqual(500 - cost - price, state.money);
            Assert.IsFalse(RunCraftingService.TryCraft(state, plan, out _));
            Assert.AreEqual(drop.amount, state.GetLootAmount(drop.lootItem));
            foreach (var part in parts.Where(p => !p.lootItem.excludeFromMerchants))
                state.AddLoot(part.lootItem, part.amount);
            Assert.IsTrue(RunCraftingService.TryCraft(state, plan, out error), error);
            Assert.AreEqual(0, state.GetLootAmount(drop.lootItem));
            Assert.AreEqual(1, state.GetWeaponAmount(plan.targetWeapon));
        }
    }

    [Test]
    public void CompleteRecipeComesFirstWithoutBypassingBoardOwnershipOrOldStockExclusions()
    {
        var ready = Main.Blueprints.Single(b => b.blueprintID == 11);
        var partial = Main.Blueprints.Single(b => b.blueprintID == 108);
        var state = new RunState { boardSize = 9 };
        foreach (var part in ready.materialRequirements) state.AddLoot(part.lootItem, part.amount);
        state.AddLoot(partial.materialRequirements.Single(p => p.lootItem.excludeFromMerchants).lootItem, 1);
        var catalog = ScriptableObject.CreateInstance<MerchantCatalog_SO>();
        try
        {
            catalog.blueprintEntries = Shop.GetValidBlueprintEntries().ToList();
            catalog.lootMinimumCount.minimumCount = 0;
            catalog.weaponMinimumCount.minimumCount = 0;
            catalog.blueprintMinimumCount.minimumCount = 1;
            catalog.minTotalGoodsCount = catalog.maxTotalGoodsCount = 1;
            var tile = new BoardTileData { tileType = MapTileType.Merchant };
            void Generate(int seed)
            {
                Assert.IsTrue(MerchantStockService.TryGenerateInitialStock(tile, catalog, state, null, new System.Random(seed)));
                Assert.AreEqual(1, tile.merchantOffers.Count);
            }
            for (int i = 0; i < 12; i++)
            {
                Generate(i);
                Assert.AreSame(ready, tile.merchantOffers.Single().blueprintData);
            }
            Assert.AreEqual(1, MerchantStockService.RefreshOffers(tile, catalog, state, null, new System.Random(16)));
            Assert.AreSame(partial, tile.merchantOffers.Single().blueprintData);
            state.AddBlueprint(ready);
            Generate(17);
            Assert.AreSame(partial, tile.merchantOffers.Single().blueprintData);
            state.AddWeapon(partial.targetWeapon);
            Generate(18);
            Assert.IsFalse(tile.merchantOffers.Any(o => o.blueprintData == ready || o.blueprintData == partial));
            state.boardSize = 7;
            state.blueprintInventory.Clear();
            state.weaponInventory.Clear();
            Generate(19);
            Assert.IsFalse(tile.merchantOffers.Single().blueprintData.requiresInnerRing);
        }
        finally { UnityEngine.Object.DestroyImmediate(catalog); }
    }

    [TestCase(7, false)]
    [TestCase(9, true)]
    [TestCase(11, true)]
    [TestCase(13, true)]
    public void OnlyMapsWithAnInnerRingCanRollTheseRecipes(int size, bool eligible)
    {
        var state = new RunState { boardSize = size };
        var shopExcluded = MerchantOfferExclusionService.BuildUnavailableBlueprintSet(state, Shop.GetValidBlueprintEntries());
        var ordinary = Main.Blueprints.Where(b => !b.requiresInnerRing).ToArray();
        Assert.IsNotEmpty(ordinary);
        var roll = BlueprintRewardRollService.DrawRandomBlueprint(Main, null, new System.Random(5), ordinary, state);
        Assert.AreEqual(eligible, roll != null);
        foreach (int id in WeaponIds)
        {
            var recipe = Main.Blueprints.Single(b => b.blueprintID == id);
            Assert.AreEqual(eligible, Main.GetValidBlueprints(state).Contains(recipe));
            Assert.AreEqual(eligible, Treasure.GetValidBlueprints(state).Contains(recipe));
            Assert.AreEqual(!eligible, shopExcluded.Contains(recipe));
        }
        // Saved blueprints remain usable even on a board without the original source.
        var held = Main.Blueprints.Single(b => b.blueprintID == WeaponIds[0]);
        state.AddBlueprint(held);
        foreach (var part in held.materialRequirements) state.AddLoot(part.lootItem, part.amount);
        Assert.IsTrue(RunCraftingService.TryCraft(state, held, out var error), error);
    }

    [TestCase(7, false)]
    [TestCase(9, true)]
    public void TreasureShopRefreshAndEventRollsRespectTheBoard(int size, bool eligible)
    {
        var state = new RunState { boardSize = size };
        var pool = ScriptableObject.CreateInstance<BlueprintTable_SO>();
        var reward = ScriptableObject.CreateInstance<TreasureRewardTable_SO>();
        var shop = ScriptableObject.CreateInstance<MerchantCatalog_SO>();
        try
        {
            var recipes = Main.Blueprints.Where(b => b.requiresInnerRing).ToList();
            typeof(BlueprintTable_SO).GetField("blueprints", BindingFlags.Instance | BindingFlags.NonPublic)
                .SetValue(pool, recipes);
            reward.ConfigureRuntimeDefaults(pool, null, null, null);
            var knowledge = TreasureRewardService.BuildChoices(reward, 19, state)
                .Single(c => c.rewardType == TreasureRewardType.Knowledge);
            Assert.AreEqual(eligible, knowledge.blueprint != null);

            shop.blueprintEntries = Shop.GetValidBlueprintEntries().Where(e => recipes.Contains(e.blueprintData)).ToList();
            shop.blueprintMinimumCount.minimumCount = 1;
            var tile = new BoardTileData { tileType = MapTileType.Merchant };
            var rng = new System.Random(21);
            Assert.IsTrue(MerchantStockService.TryGenerateInitialStock(tile, shop, state, null, rng));
            Assert.AreEqual(eligible, tile.merchantOffers.Count > 0);
            var old = Main.Blueprints.First(b => !b.requiresInnerRing);
            tile.merchantOffers = new List<MerchantOfferState>
            {
                new MerchantOfferState { itemType = MerchantItemType.Blueprint, blueprintData = old, price = 1 }
            };
            Assert.AreEqual(eligible ? 1 : 0, MerchantStockService.RefreshOffers(tile, shop, state, null, rng));
            Assert.AreEqual(eligible, recipes.Contains(tile.merchantOffers.Single().blueprintData));

            var effect = new MapEventBuiltInEffectData
            {
                effectType = MapEventOptionBuiltInEffectType.GainBlueprints,
                blueprintTable = pool, blueprintPickCountMin = 1, blueprintPickCountMax = 1
            };
            var battle = new BattleEncounterData();
            Assert.AreEqual(eligible, MapEventRewardService.TryQueueEncounterVictoryReward(battle, effect, out _, state));
            Assert.AreEqual(eligible, MapEventRewardService.TryExecuteBlueprintReward(state, effect, out _));
            Assert.AreEqual(eligible ? 1 : 0, battle.pendingVictoryBlueprintRewards.Count);
            Assert.AreEqual(eligible ? 1 : 0, state.blueprintInventory.Count);
        }
        finally
        {
            UnityEngine.Object.DestroyImmediate(shop);
            UnityEngine.Object.DestroyImmediate(reward);
            UnityEngine.Object.DestroyImmediate(pool);
        }
    }

    [TestCase(7, 0)]
    [TestCase(9, 3)]
    public void CrownLegacyCannotRollUnobtainableRecipesWhenTheOrdinaryPoolRunsOut(int size, int expected)
    {
        var state = new RunState { boardSize = size };
        foreach (var recipe in Main.Blueprints.Where(b => !b.requiresInnerRing)) state.AddBlueprint(recipe);
        state.AddRelic(Load<Relic_SO>("Assets/Data/Relics/151 王储之遗/王储之遗.asset"), 1);
        Assert.AreEqual(expected, state.blueprintInventory.Count(entry => entry.blueprintData.requiresInnerRing));
    }

    private static void Act(AgentBattleSession session, string op, int index = 0)
    {
        var state = session.Observe();
        var action = state.legalActions.First(a => a.op == op && a.buttonIndex == 0 && a.skillIndex == index);
        session.Act(new AgentBattleRequest
        {
            op = op, sessionId = state.sessionId, requestId = op, revision = state.revision,
            actorId = action.actorId, buttonIndex = action.buttonIndex, skillIndex = action.skillIndex,
            targetId = action.targetId, targetButtonIndex = action.targetButtonIndex
        });
    }

    [TestCaseSource(nameof(WeaponIds))]
    public void AllFourSkillsCanBeSelectedAndUsedInBattle(int id)
    {
        var weapon = Weapons.GetWeaponById(id);
        var member = Bearer(weapon);
        member.weaponData = weapon;
        for (int i = 0; i < 4; i++)
        {
            var skill = weapon.skillPool[i];
            var encounter = new BattleEncounterData
            {
                enemyGroup = Roster.GetDangerPool(MapDangerBand.Inner).standardGroups.Single(g => g.groupID == 46),
                tileType = MapTileType.Battle,
                partyMembers = new List<RunPartyMemberState> { member.Clone() }
            };
            using (var session = new AgentBattleSession(new AgentBattleRequest { seed = id }, encounter, null))
            {
                var root = (GameObject)typeof(AgentBattleSession).GetField("root",
                    BindingFlags.Instance | BindingFlags.NonPublic).GetValue(session);
                var ally = root.GetComponentInChildren<BattleAllyController>(true);
                var battle = root.GetComponentInChildren<BattleButton>(true);
                battle.AddTemporarySharedEnergy(skill.energyCost);
                Assert.AreSame(skill, ally.GetAvailableSkills()[i]);
                Assert.AreEqual((id == 10 || id == 108) && i == 3, skill.RequiresSelfStatusToUse);
                if (skill.RequiresSelfStatusToUse)
                {
                    Assert.AreEqual(2, skill.requiredSelfStatusStacks);
                    Assert.IsFalse(battle.CanSelectSkillForAllyButton(ally, ally.SpeedButtons[0], skill));
                    ally.AddStatus(skill.requiredSelfStatusData, null, null, 2);
                }
                Assert.IsTrue(battle.CanSelectSkillForAllyButton(ally, ally.SpeedButtons[0], skill), skill.name);
                Act(session, "set_skill", i);
                Act(session, "target");
                Act(session, "commit");
                CollectionAssert.Contains(ally.LastRoundUsedSkills, skill, skill.name);
                if (skill.RequiresSelfStatusToUse) Assert.AreEqual(0, ally.GetStatusStacks(skill.requiredSelfStatusData));
            }
        }
    }
}
