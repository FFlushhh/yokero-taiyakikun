/*
 * 【テスト対象】生成直後の判定、画面端、画面外破棄
 * 【目的】初撃が見えない問題と進入後に判定が消える回帰を検出する。
 */
#if UNITY_EDITOR
using System.Collections;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using Yokero.Collision;
using Object = UnityEngine.Object;

public sealed class EnemyEntryTests
{
    private Camera _view;
    private float _scale;

    [SetUp]
    public void SetUp()
    {
        _scale = Time.timeScale;
        Time.timeScale = 1f;
        _view = new GameObject("Entry camera").AddComponent<Camera>();
        _view.enabled = !Application.isBatchMode;
        _view.orthographic = true;
        _view.aspect = 16f / 9f;
        _view.orthographicSize = 5f;
        _view.transform.position = Vector3.back * 10;
    }

    [TearDown]
    public void TearDown()
    {
        Time.timeScale = _scale;
        Object.DestroyImmediate(_view.gameObject);
    }

    [UnityTest]
    public IEnumerator NormalEntry_BlocksCastUntilRendered() => CheckEntry(false);

    [UnityTest]
    public IEnumerator LargeEntry_BlocksCastUntilRendered() => CheckEntry(true);

    private IEnumerator CheckEntry(bool large)
    {
        const float right = 80f / 9;
        Vector3 nose = large ? new Vector3(-313, -31.5f) / 1548.8968f :
            new Vector3(-132, -20) / 936.63717f;
        var probe = new GameObject("Probe").AddComponent<CircleCollider2D>();
        probe.radius = 0.01f;
        var results = new List<RaycastHit2D>();
        try
        {
            foreach (float y in new[] { -4.5f, 0f, 4.5f })
            for (int phase = 0; phase < 8; phase++)
            {
                var fish = Object.Instantiate(SwimTest.Prefab(large),
                    new Vector3(right + (large ? 1.55f : 0.5f), y), Quaternion.identity);
                try
                {
                    var motion = fish.GetComponent("EnemyController");
                    SwimTest.Call(motion, "InitializeSettings", 0f, 0f, 0f, 0f, null, null);
                    var polygon = fish.GetComponent<PolygonCollider2D>();
                    SwimTest.Call(motion, "BeginEntry", _view, large, phase);
                    Assert.That(polygon.enabled, Is.False);
                    Vector3 offset = fish.transform.TransformVector(nose);
                    probe.transform.position = new Vector3(right - 0.5f, y);
                    foreach (float inset in new[] { 1.99f, 2.01f, -10f })
                    {
                        fish.transform.position = new Vector3(right - inset / 108f, y) - offset;
                        SwimTest.Call(motion, "TryEnableHitbox");
                        if (inset == 2.01f)
                        {
                            Assert.IsFalse(polygon.enabled);
                            Assert.IsFalse(PlayerPathCollision2D.HitsEnemy(probe, Vector2.right * 2, results));
                            yield return null;
                            yield return null;
                        }
                        bool expected = inset != 1.99f;
                        Assert.That(polygon.enabled, Is.EqualTo(expected));
                        Assert.That(PlayerPathCollision2D.HitsEnemy(probe, Vector2.right * 2, results),
                            Is.EqualTo(expected));
                    }
                }
                finally { Object.DestroyImmediate(fish); }
            }
        }
        finally { Object.DestroyImmediate(probe.gameObject); }
    }

    [UnityTest]
    public IEnumerator LargeEnemy_KeepsLaunchHeadingAfterPlayerMoves()
    {
        var fish = Object.Instantiate(SwimTest.Prefab(true), new Vector3(10.45f, 4), Quaternion.identity);
        var target = new GameObject("Moving target");
        try
        {
            var motion = fish.GetComponent("EnemyController");
            Vector3 start = fish.transform.position;
            Vector3 aim = -start.normalized;
            fish.transform.rotation = Quaternion.FromToRotation(Vector3.left, aim);
            SwimTest.Call(motion, "InitializeSettings", 9f, 0f, 0f, 0f, target.transform, aim);
            SwimTest.Call(motion, "BeginEntry", _view, true, 2);
            target.transform.position = Vector3.up * 5;
            float deadline = Time.realtimeSinceStartup + 5f;
            while (fish && !fish.GetComponent<PolygonCollider2D>().enabled)
            {
                Assert.That(Time.realtimeSinceStartup, Is.LessThan(deadline));
                yield return null;
            }
            Assert.That(fish != null, Is.True);
            Assert.That(Vector3.Distance((fish.transform.position - start).normalized, aim), Is.LessThan(0.001f));
            Assert.That(Vector3.Distance(-fish.transform.right, aim), Is.LessThan(0.001f));
        }
        finally
        {
            if (fish) Object.DestroyImmediate(fish);
            Object.DestroyImmediate(target);
        }
    }

    [UnityTest]
    public IEnumerator FullRect_ExitsBeforeDestruction()
    {
        foreach (bool large in new[] { false, true })
        {
            var fish = Object.Instantiate(SwimTest.Prefab(large));
            try
            {
                var motion = fish.GetComponent("EnemyController");
                SwimTest.Call(motion, "InitializeSettings", 0f, 0f, 0f, 0f, null, null);
                SwimTest.Call(motion, "BeginEntry", _view, large, 0);
                float limit = -80f / 9 - fish.GetComponent<SpriteRenderer>().bounds.extents.x;
                fish.transform.position = Vector3.right * (limit + 0.01f);
                yield return null;
                Assert.That(fish != null, Is.True);
                fish.transform.position = Vector3.right * (limit - 0.01f);
                SwimTest.Call(motion, "Update");
                yield return null;
                Assert.That(fish == null, Is.True);
            }
            finally { if (fish) Object.DestroyImmediate(fish); }
        }
    }
}
#endif
