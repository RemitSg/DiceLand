#if UNITY_EDITOR
using System;
using System.Collections;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

public sealed class InnerEnemyPosePlayModeTests
{
    private const BindingFlags Members = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;
    private static Type Runtime(string name) => Type.GetType(name + ", Assembly-CSharp", true);
    private static object Call(object target, string name, params object[] args) =>
        target.GetType().GetMethod(name, Members).Invoke(target, args);

    private static Component Spawn(GameObject host, UnityEngine.Object data, out SpriteRenderer body)
    {
        var actor = new GameObject(data.name);
        actor.transform.SetParent(host.transform, false);
        actor.SetActive(false);
        actor.AddComponent<PolygonCollider2D>();
        body = new GameObject("Body").AddComponent<SpriteRenderer>();
        body.transform.SetParent(actor.transform, false);
        body.flipX = true;
        var enemy = actor.AddComponent(Runtime("BattleEnemyController"));
        enemy.GetType().GetField("enemyData", Members).SetValue(enemy, data);
        actor.SetActive(true);
        return enemy;
    }

    [UnityTest]
    public IEnumerator PaintingDuringInkKeepsTheDiePoseThenChangesTheNextRoundSkills()
    {
        const string folder = "Assets/Data/Enemies/Enemies/056 InkDragon/";
        var data = UnityEditor.AssetDatabase.LoadAssetAtPath(folder + "InkDragon.asset", Runtime("EnemyData_SO"));
        var host = new GameObject("Paint during Ink");
        try
        {
            var presentation = host.AddComponent(Runtime("BattlePresentationSystem"));
            var enemy = Spawn(host, data, out var body);
            var inner = enemy.GetType().GetProperty("Inner", Members).GetValue(enemy);
            Call(inner, "PlanRound", 1, null, null);
            var ink = Call(inner, "SkillForSlot", 0);
            Assert.AreSame(UnityEditor.AssetDatabase.LoadAssetAtPath(folder + "Ink.asset", Runtime("EnemySkill_SO")), ink);
            var fx = Call(ink, "GetDicePresentationSettings", 0);
            Call(presentation, "TriggerSkillSpriteSwap", enemy.transform, fx, 0.1f);
            Call(inner, "Paint");
            var painted = data.GetType().GetField("innerPassiveSprite").GetValue(data);
            Assert.AreSame(fx.GetType().GetField("skillSpriteOverride").GetValue(fx), body.sprite);
            Assert.AreSame(painted, Call(enemy, "GetCurrentStageSprite"));
            Assert.AreSame(ink, Call(inner, "SkillForSlot", 0));
            yield return new WaitForSeconds(0.6f);
            Assert.AreSame(painted, body.sprite);

            Call(inner, "PlanRound", 2, null, null);
            Assert.AreSame(Call(data, "GetStageSprite", 1), body.sprite);
            Assert.AreSame(UnityEditor.AssetDatabase.LoadAssetAtPath(folder + "Ascend.asset", Runtime("EnemySkill_SO")), Call(inner, "SkillForSlot", 0));
            Assert.AreSame(UnityEditor.AssetDatabase.LoadAssetAtPath(folder + "Thunder.asset", Runtime("EnemySkill_SO")), Call(inner, "SkillForSlot", 1));
            Assert.IsNull(Call(inner, "SkillForSlot", 2));
        }
        finally
        {
            Object.Destroy(host);
        }
    }

    [UnityTest]
    public IEnumerator ConsecutiveDiceAndInterruptedGuardRestoreTheCorrectStage()
    {
        const string folder = "Assets/Data/Enemies/Enemies/047 BoilerSeven/";
        var data = UnityEditor.AssetDatabase.LoadAssetAtPath(folder + "BoilerSeven.asset", Runtime("EnemyData_SO"));
        var furnace = UnityEditor.AssetDatabase.LoadAssetAtPath(folder + "Furnace.asset", Runtime("EnemySkill_SO"));
        var stoke = UnityEditor.AssetDatabase.LoadAssetAtPath(folder + "Stoke.asset", Runtime("EnemySkill_SO"));
        var host = new GameObject("Pose playback");
        try
        {
            var presentation = host.AddComponent(Runtime("BattlePresentationSystem"));
            var enemy = Spawn(host, data, out var body);

            var origin = body.transform.localPosition;
            var idle = body.sprite;
            Assert.AreSame(Call(data, "GetStageSprite", 0), idle);
            for (int i = 0; i < 2; i++)
            {
                var fx = Call(furnace, "GetDicePresentationSettings", i);
                Call(presentation, "TriggerSkillSpriteSwap", enemy.transform, fx, 0.1f);
                Assert.AreSame(fx.GetType().GetField("skillSpriteOverride").GetValue(fx), body.sprite);
                Assert.IsTrue(body.flipX);
            }
            yield return new WaitForSeconds(0.6f);
            Assert.AreSame(idle, body.sprite);
            var guard = (IEnumerator)Call(presentation, "PlayDefensePose", enemy.transform, Call(stoke, "GetDicePresentationSettings", 0));
            Assert.IsTrue(guard.MoveNext());
            Assert.AreNotSame(idle, body.sprite);
            Call(enemy, "TryTransitionToStage", 1, false);
            var shutdown = Call(data, "GetStageSprite", 1);
            Assert.AreSame(shutdown, body.sprite);
            yield return new WaitForSeconds(0.6f);
            Assert.AreSame(shutdown, body.sprite);
            Assert.AreEqual(origin, body.transform.localPosition);
            Assert.IsTrue(body.flipX);
        }
        finally
        {
            Object.Destroy(host);
        }
    }
}
#endif
