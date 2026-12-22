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
        Set(_manager, "_gameStarted", started);
        Set(_manager, "_gameOver", over);
        Set(_spawner, "_timer", 46f);
        Set(_spawner, "_largeEnemyTimer", 5f);
        Set(_spawner, "_spawnTimer", 2f);
        UpdateOnce();
        Assert.That(Count("Large") + Count("Normal"), Is.Zero);
        Assert.That(Read("_timer"), Is.EqualTo(46f));
        Assert.That(Read("_largeEnemyTimer"), Is.EqualTo(5f));
        Assert.That(Read("_spawnTimer"), Is.EqualTo(2f));
    }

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
