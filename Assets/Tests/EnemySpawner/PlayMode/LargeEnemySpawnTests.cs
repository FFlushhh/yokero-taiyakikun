/*
 * LargeEnemySpawnTests.cs
 *
 * 【テスト対象】
 * EnemySpawner.Update
 *
 * 【目的】
 * 46秒への変更に伴う早期生成、生成漏れ、連続生成を検出する。
 *
 * 【主なテスト内容】
 * - 開始時刻の直前、到達、通過と通常敵の独立性
 * - 生成後の待機時間、旧境界、開始前と終了後
 *
 * 【テスト方式】
 * 非アクティブなテスト環境で実際のUpdateを同期実行する。
 * 種類ごとに識別できる代替オブジェクトを使い、乱数の結果に依存しない。
 */
using System;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using Object = UnityEngine.Object;
using Random = UnityEngine.Random;

public sealed class LargeEnemySpawnTests
{
    private const BindingFlags PrivateInstance = BindingFlags.Instance | BindingFlags.NonPublic;
    private GameObject _host;
    private Component _spawner;
    private Component _manager;
    private string _prefix;
    private Random.State _random;

    [SetUp]
    public void SetUp()
    {
        _random = Random.state;
        _prefix = Guid.NewGuid().ToString("N");
        _host = new GameObject(_prefix);
        _host.SetActive(false);
        _manager = _host.AddComponent(Type.GetType("GameManager, Assembly-CSharp", true));
        _spawner = _host.AddComponent(Type.GetType("EnemySpawner, Assembly-CSharp", true));
        Set(_manager, "_gameStarted", true);
        Set(_spawner, "_gameManager", _manager);
        Set(_spawner, "_mainCamera", _host.AddComponent<Camera>());
        Set(_spawner, "player", _host.transform);
        Set(_spawner, "enemyPrefab", Template("Normal"));
        Set(_spawner, "largeEnemyPrefab", Template("Large"));
        // 保存値・初期値の検証はEditModeに分離する。
        Set(_spawner, "largeStartTime", 46f);
        Set(_spawner, "largeSpawnInterval", 5f);
    }

    [TearDown]
    public void TearDown()
    {
        try
        {
            foreach (var root in _host.scene.GetRootGameObjects())
            {
                if (root.name.StartsWith(_prefix, StringComparison.Ordinal))
                    Object.DestroyImmediate(root);
            }
        }
        finally
        {
            Random.state = _random;
        }
    }

    [TestCase(45.999f, false)]
    [TestCase(46f, true)]
    [TestCase(46.001f, true)]
    public void StartBoundary_DoesNotBlockNormalSpawns(float elapsed, bool expected)
    {
        Set(_spawner, "_spawnTimer", 2f);
        Tick(elapsed, elapsed);
        Assert.That(Count("Normal"), Is.InRange(1, 2));
        Assert.That(Count("Large"), Is.InRange(expected ? 1 : 0, expected ? 2 : 0));
        Assert.That(Read("_largeEnemyTimer"), Is.EqualTo(expected ? 0f : elapsed));
    }

    [Test]
    public void FirstWave_ResetsCooldown_AndSkipsOldBoundary()
    {
        Tick(46f, 46f);
        int first = Count("Large");
        Assert.That(first, Is.InRange(1, 2));
        Assert.That(Read("_largeEnemyTimer"), Is.Zero);
        Tick(50f, 4f);
        Assert.That(Count("Large"), Is.EqualTo(first));
        Tick(50.999f, 4.999f);
        Assert.That(Count("Large"), Is.EqualTo(first));
        Tick(51f, 5f);
        Assert.That(Count("Large") - first, Is.InRange(1, 2));
        Assert.That(Read("_largeEnemyTimer"), Is.Zero);
    }

    [Test]
    public void ConfiguredStart_IsRespectedEvenWhenCooldownIsReady()
    {
        // 46秒を直接埋め込むと、Inspectorの設定が無視される。
        Set(_spawner, "largeStartTime", 48f);
        Tick(46f, 46f);
        Assert.That(Count("Large"), Is.Zero);
        Tick(48f, 48f);
        Assert.That(Count("Large"), Is.InRange(1, 2));
    }

    [TestCase(false, false)]
    [TestCase(true, true)]
    public void OutsideGameplay_FreezesTimersAndSpawning(bool started, bool over)
    {
        Set(_spawner, "bluefishPrefab", Template("Bluefish"));
        Set(_spawner, "_bluefishTimer", 1f);
        Set(_manager, "_gameStarted", started);
        Set(_manager, "_gameOver", over);
        Set(_spawner, "_timer", 46f);
        Set(_spawner, "_largeEnemyTimer", 5f);
        Set(_spawner, "_spawnTimer", 2f);
        UpdateOnce();
        Assert.That(Count("Large") + Count("Normal") + Count("Bluefish"), Is.Zero);
        Assert.That(Read("_bluefishTimer"), Is.EqualTo(1f));
        Assert.That(Read("_timer"), Is.EqualTo(46f));
        Assert.That(Read("_largeEnemyTimer"), Is.EqualTo(5f));
        Assert.That(Read("_spawnTimer"), Is.EqualTo(2f));
    }

    [TestCase(0f, 0)]
    [TestCase(0.3f, 1)]
    [TestCase(0.6f, 0)]
    public void Bluefish_UsesIndependentInterval(float interval, int expected)
    {
        Set(_spawner, "bluefishPrefab", Template("Bluefish"));
        Set(_spawner, "bluefishSpawnInterval", interval);
        Set(_spawner, "_bluefishTimer", 0.4f - Time.deltaTime);
        Set(_spawner, "_spawnTimer", -Time.deltaTime);
        Tick(2f, 2f);
        Assert.That(Count("Bluefish"), Is.EqualTo(expected));
        Assert.That(Count("Normal") + Count("Large"), Is.Zero);
        if (expected > 0) Assert.That(Read("_bluefishTimer"), Is.EqualTo(0.1f).Within(0.0001f));
    }

#if UNITY_EDITOR
    [Test]
    public void Bluefish_UsesStraightMotionAndSwimsWithoutChangingSharkRandom()
    {
        var camera = _host.GetComponent<Camera>();
        camera.orthographic = true;
        camera.orthographicSize = 5f;
        camera.aspect = 16f / 9f;
        var prefab = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Bluefish.prefab");
        Set(_spawner, "bluefishPrefab", prefab);
        Set(_spawner, "_bluefishTimer", 0.61f - Time.deltaTime);
        Set(_spawner, "_spawnTimer", -Time.deltaTime);
        var roots = _host.scene.GetRootGameObjects();
        var saved = Random.state;
        float next = Random.value;
        Random.state = saved;
        Tick(2f, 2f);
        var fish = _host.scene.GetRootGameObjects().Except(roots).Single();
        try
        {
            Assert.That(Random.value, Is.EqualTo(next));
            var motion = fish.GetComponent("EnemyController");
            Assert.That(SwimTest.Read<Vector3>(motion, "FixedDirection"), Is.EqualTo(Vector3.left));
            Assert.That(SwimTest.Read<Transform>(motion, "Player"), Is.EqualTo(_host.transform));
            var start = fish.transform.position;
            _host.transform.position = start + Vector3.up + Vector3.left;
            SwimTest.Call(motion, "Update");
            Assert.That(fish.transform.position.y, Is.EqualTo(start.y).Within(0.00001f));
            Assert.That(fish.transform.position.x, Is.LessThan(start.x));
            var sprite = fish.GetComponent<SpriteRenderer>();
            var animator = fish.GetComponent<Animator>();
            var frames = new System.Collections.Generic.HashSet<Sprite>();
            var visual = fish.GetComponent("EnemySwimVisual");
            SwimTest.Call(visual, "SetSpeed", 2.5f);
            SwimTest.Call(visual, "Begin", 0);
            animator.Update(0.0375f);
            for (int i = 0; i < 8; i++)
            {
                Assert.That(sprite.sprite.name, Does.StartWith("NormalEnemy_Bluefish_Swim_"));
                frames.Add(sprite.sprite);
                animator.Update(0.075f);
            }
            Assert.That(frames.Count, Is.EqualTo(8));
        }
        finally
        {
            Object.DestroyImmediate(fish);
        }
    }

    [Test]
    public void MissingPlayer_DoesNotLeaveAnUninitializedLargeEnemy()
    {
        Set(_spawner, "player", null);
        UnityEngine.TestTools.LogAssert.Expect(LogType.Warning, "SpawnLargeEnemy: Player が見つかりません。");
        SwimTest.Call(_spawner, "SpawnLargeEnemy");
        Assert.That(Count("Large"), Is.Zero);
    }

    [TestCase(false)]
    [TestCase(true)]
    public void ProductionSpawn_PreservesGameplayRandomAndAim(bool large)
    {
        var camera = _host.GetComponent<Camera>();
        camera.orthographic = true;
        camera.orthographicSize = 5f;
        camera.aspect = 16f / 9f;
        var prefab = SwimTest.Prefab(large);
        Set(_spawner, large ? "largeEnemyPrefab" : "enemyPrefab", prefab);
        var phases = new System.Random(1701);
        Random.InitState(621);
        for (int i = 0; i < 8; i++)
        {
            var saved = Random.state;
            float y = Random.Range(-4.5f, 4.5f);
            float speed = large ? 9f : 2.5f * Random.Range(0.9f, 1.1f);
            float next = Random.value;
            Random.state = saved;
            var existing = _host.scene.GetRootGameObjects();
            if (large) SwimTest.Call(_spawner, "SpawnLargeEnemy");
            else SwimTest.Call(_spawner, "SpawnEnemy", 0.5f);
            var fish = _host.scene.GetRootGameObjects().Except(existing)
                .Single(go => go.GetComponent("EnemyController") != null);
            try
            {
                Assert.That(Random.value, Is.EqualTo(next));
                Assert.That(fish.transform.position.x,
                    Is.EqualTo(5f * camera.aspect + (large ? 1.55f : 0.5f)).Within(0.0001f));
                Assert.That(fish.transform.position.y, Is.EqualTo(y).Within(0.0001f));
                var motion = fish.GetComponent("EnemyController");
                Assert.That(SwimTest.Read<float>(motion, "baseSpeed"), Is.EqualTo(speed).Within(0.0001f));
                Assert.That(SwimTest.Read<float>(motion, "speedGrowth"), Is.EqualTo(large ? 0f : 0.15f));
                Assert.That(fish.GetComponent<SpriteRenderer>().sprite.name,
                    Does.EndWith("_0" + phases.Next(8)));
                Assert.That(fish.GetComponent<PolygonCollider2D>().enabled, Is.False);
                if (!large) continue;
                Vector3 start = fish.transform.position;
                Vector3 aim = -start.normalized;
                Assert.That(Vector3.Distance(-fish.transform.right, aim), Is.LessThan(0.0001f));
                _host.transform.position = Vector3.up;
                SwimTest.Call(motion, "Update");
                Assert.That(fish.transform.position, Is.EqualTo(start));
                Assert.That(SwimTest.Read<Vector3>(motion, "FixedDirection"), Is.EqualTo(aim));
            }
            finally
            {
                _host.transform.position = Vector3.zero;
                Object.DestroyImmediate(fish);
            }
        }
    }
#endif

    private void Tick(float elapsed, float cooldown)
    {
        // Update内の加算後に判定したい時刻を指定する。
        Set(_spawner, "_timer", elapsed - Time.deltaTime);
        Set(_spawner, "_largeEnemyTimer", cooldown - Time.deltaTime);
        UpdateOnce();
    }

    private void UpdateOnce()
    {
        _spawner.GetType().GetMethod("Update", PrivateInstance).Invoke(_spawner, null);
    }

    private GameObject Template(string kind)
    {
        var template = new GameObject(_prefix + kind);
        template.transform.SetParent(_host.transform);
        return template;
    }

    private int Count(string kind) => _host.scene.GetRootGameObjects()
        .Count(root => root.name == _prefix + kind + "(Clone)");

    private static void Set(Component target, string name, object value)
    {
        target.GetType().GetField(name, PrivateInstance).SetValue(target, value);
    }

    private float Read(string name) =>
        (float)_spawner.GetType().GetField(name, PrivateInstance).GetValue(_spawner);
}
