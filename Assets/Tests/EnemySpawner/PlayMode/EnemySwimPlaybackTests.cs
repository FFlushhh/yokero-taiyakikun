/*
 * 【テスト対象】本番Prefabの遊泳・停止・再開
 * 【目的】実時間を待たずAnimatorを一定刻みで進め、位相と当たり判定を検証する。
 */
#if UNITY_EDITOR
using System;
using System.Reflection;
using System.Runtime.ExceptionServices;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

internal static class SwimTest
{
    internal const BindingFlags Members = BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Instance;

    internal static GameObject Prefab(bool large) => AssetDatabase.LoadAssetAtPath<GameObject>(
        large ? "Assets/Prefabs/LargeEnemyReverse.prefab" : "Assets/Prefabs/Enemy.prefab");

    internal static object Call(Component target, string name, params object[] args)
    {
        if (!target) throw new InvalidOperationException(name + " の呼び出し先がありません。");
        var type = target.GetType();
        var method = type.GetMethod(name, Members) ?? throw new MissingMethodException(type.FullName, name);
        try
        {
            return method.Invoke(target, args);
        }
        catch (TargetInvocationException ex) when (ex.InnerException != null)
        {
            // Unity Test Runner に実際の例外と発生箇所を渡す。
            ExceptionDispatchInfo.Capture(ex.InnerException).Throw();
            throw;
        }
    }

    internal static T Read<T>(Component target, string name) =>
        (T)target.GetType().GetField(name, Members).GetValue(target);
}

public sealed class EnemySwimPlaybackTests
{
    [Test]
    public void Overlap_KeepsRelativeOrderDuringPlaybackRemovalAndReentry()
    {
        var fish = new GameObject[4];
        var sprites = new SpriteRenderer[4];
        try
        {
            for (int i = 0; i < fish.Length; i++)
            {
                fish[i] = Object.Instantiate(SwimTest.Prefab(i == 0 || i == 3));
                fish[i].transform.position = Vector3.zero;
                sprites[i] = fish[i].GetComponent<SpriteRenderer>();
                SwimTest.Call(fish[i].GetComponent("EnemySwimVisual"), "Begin", i);
            }
            for (int frame = 0; frame < 16; frame++)
            {
                foreach (var enemy in fish) enemy.GetComponent<Animator>().Update(0.125f);
                Assert.That(sprites[1].sortingOrder, Is.GreaterThan(1));
                Assert.That(sprites[2].sortingOrder, Is.GreaterThan(sprites[1].sortingOrder));
                Assert.That(sprites[0].sortingOrder, Is.GreaterThan(sprites[2].sortingOrder));
                Assert.That(sprites[3].sortingOrder, Is.GreaterThan(sprites[0].sortingOrder));
                Assert.That(sprites[3].sortingOrder, Is.LessThan(32767));
            }
            fish[1].SetActive(false);
            Assert.That(sprites[2].sortingOrder, Is.LessThan(sprites[0].sortingOrder));
            fish[1].SetActive(true);
            Assert.That(sprites[1].sortingOrder, Is.GreaterThan(sprites[2].sortingOrder));
            Assert.That(sprites[1].sortingOrder, Is.LessThan(sprites[0].sortingOrder));
            Object.DestroyImmediate(fish[0]);
            Assert.That(sprites[3].sortingOrder, Is.GreaterThan(sprites[1].sortingOrder));
        }
        finally
        {
            foreach (var enemy in fish)
                if (enemy) Object.DestroyImmediate(enemy);
        }
    }

    [TestCase(false, 1.35f, 0.75f)]
    [TestCase(false, 1.5f, 0.75f)]
    [TestCase(false, 2f, 0.68f)]
    [TestCase(false, 2.25f, 0.64f)]
    [TestCase(false, 2.5f, 0.60f)]
    [TestCase(false, 3f, 0.55f)]
    [TestCase(false, 3.5f, 0.50f)]
    [TestCase(false, 4.5f, 0.50f)]
    [TestCase(true, 9f, 0.80f)]
    public void EachPhase_ProgressesForThreeLoops(bool large, float speed, float period)
    {
        for (int phase = 0; phase < 8; phase++)
        {
            var fish = Object.Instantiate(SwimTest.Prefab(large));
            try
            {
                var motion = (Behaviour)fish.GetComponent("EnemyController");
                var animator = fish.GetComponent<Animator>();
                var renderer = fish.GetComponent<SpriteRenderer>();
                var polygon = fish.GetComponent<PolygonCollider2D>();
                var path = polygon.points;
                var origin = fish.transform.position;
                SwimTest.Call(motion, "InitializeSettings", speed, 0f, 0f, 0f, null, null);
                SwimTest.Call(fish.GetComponent("EnemySwimVisual"), "Begin", phase);
                string prefix = large ? "LargeEnemy_Sawshark_Swim_" : "NormalEnemy_BlacktipReefShark_Swim_";
                Assert.That(renderer.sprite, Is.Not.Null);
                Assert.That(renderer.sprite.name, Is.EqualTo(prefix + phase.ToString("D2")));
                // キー境界の浮動小数点誤差を避け、各コマ中央で測る。
                animator.Update(period / 16f);
                for (int step = 0; step <= 24; step++)
                {
                    if (step != 0) animator.Update(period / 8f);
                    Assert.That(renderer.sprite.name, Is.EqualTo(prefix + ((phase + step) % 8).ToString("D2")));
                    float time = animator.GetCurrentAnimatorStateInfo(0).normalizedTime;
                    Assert.That(time, Is.EqualTo((phase + step + 0.5f) / 8f).Within(0.001f));
                    Assert.That(fish.transform.position, Is.EqualTo(origin));
                    CollectionAssert.AreEqual(path, polygon.points);
                }

                var sprite = renderer.sprite;
                float rate = animator.speed;
                motion.enabled = false;
                animator.Update(period * 0.5f);
                Assert.That(renderer.sprite, Is.EqualTo(sprite));
                Assert.That(animator.speed, Is.Zero);
                motion.enabled = true;
                Assert.That(animator.speed, Is.EqualTo(rate));
                animator.Update(period / 8f);
                Assert.That(renderer.sprite, Is.Not.EqualTo(sprite));
                Assert.That(renderer.sprite.name, Is.EqualTo(prefix + ((phase + 1) % 8).ToString("D2")));
            }
            finally { Object.DestroyImmediate(fish); }
        }
    }

    [Test]
    public void SpeedChanges_AfterWarmup_DoNotAllocate()
    {
        var fish = Object.Instantiate(SwimTest.Prefab(false));
        try
        {
            var visual = fish.GetComponent("EnemySwimVisual");
            var update = (Action<float>)Delegate.CreateDelegate(typeof(Action<float>), visual,
                visual.GetType().GetMethod("SetSpeed", SwimTest.Members));
            for (int i = 0; i < 128; i++) update(1.5f + i % 5 * 0.5f);
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 1024; i++) update(1.5f + i % 5 * 0.5f);
            long bytes = GC.GetAllocatedBytesForCurrentThread() - before;
            Assert.That(bytes, Is.Zero);
        }
        finally { Object.DestroyImmediate(fish); }
    }
}
#endif
