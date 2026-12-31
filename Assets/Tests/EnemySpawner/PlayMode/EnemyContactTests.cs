/*
 * 【テスト対象】MainSceneのプレイヤー、敵の実形状、経路Cast、Trigger、終了処理
 * 【目的】全姿勢での接触、右端の初撃、二重記録、時間切れの回帰を検出する。
 * 【方式】専用のEditor PlayModeで実シーンを読み、通常入力と自動生成を隔離する。
 */
#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Users;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using Yokero.Collision;
using Object = UnityEngine.Object;
using Random = UnityEngine.Random;

public sealed class EnemyContactTests
{
    private const string Score = "V3_LastSurvivalTime";
    private readonly Dictionary<string, float?> _backup = new Dictionary<string, float?>();
    private Random.State _random;
    private float _scale, _captureDelta;
    private SimulationMode2D _simulation;
    private readonly InputTestFixture _input = new InputTestFixture();
    private bool _inputReady;
    private int _listenersBeforeLoad;
    private Mouse _mouse;
    private Behaviour _manager, _control;
    private PolygonCollider2D _player;
    private int _loads;
    private object _reason, _pending;
    private static readonly FieldInfo Reason = StaticField("GameOverReasonContext", "_pendingReason");
    private static readonly FieldInfo Pending = StaticField("GameOverTransition", "_pendingResultEntrance");

    private static FieldInfo StaticField(string type, string name) =>
        Type.GetType(type + ", Assembly-CSharp", true).GetField(name, BindingFlags.Static | BindingFlags.NonPublic);

    [SetUp]
    public void SetUp()
    {
        _random = Random.state;
        _scale = Time.timeScale;
        _captureDelta = Time.captureDeltaTime;
        _simulation = Physics2D.simulationMode;
        _reason = Reason.GetValue(null);
        _pending = Pending.GetValue(null);
        _backup.Clear();
        foreach (string key in new[] { Score, "V3_Rank1", "V3_Rank2", "V3_Rank3", "V3_Rank4", "V3_Rank5" })
            _backup[key] = PlayerPrefs.HasKey(key) ? PlayerPrefs.GetFloat(key) : (float?)null;
        _input.Setup();
        _inputReady = true;
        _mouse = InputSystem.AddDevice<Mouse>();
        _listenersBeforeLoad = InputUser.listenForUnpairedDeviceActivity;
        _loads = 0;
        SceneManager.sceneLoaded += Loaded;
        Time.timeScale = 1f;
    }

    private void Loaded(Scene scene, LoadSceneMode mode)
    {
        if (scene.name == "ResultScene") _loads++;
    }

    [UnityTearDown]
    public IEnumerator TearDown()
    {
        SceneManager.sceneLoaded -= Loaded;
        try
        {
            // PlayerInput.OnDisable が購読を解除するまで仮想入力環境を維持する。
            // テスト本体の例外や遷移途中でも、先にシーン側の処理を終了させる。
            foreach (string name in new[] { "MainScene", "ResultScene" })
            {
                Scene scene = SceneManager.GetSceneByName(name);
                if (!scene.IsValid() || !scene.isLoaded) continue;

                StopSceneActivity(scene);
                if (SceneManager.sceneCount == 1)
                {
                    var cleanup = SceneManager.CreateScene("Cleanup_" + Guid.NewGuid().ToString("N"));
                    SceneManager.SetActiveScene(cleanup);
                }

                var unload = SceneManager.UnloadSceneAsync(scene);
                if (unload != null) yield return unload;
                Assert.That(scene.isLoaded, Is.False, name + " が残っています。");
            }

            // キャンセル済みの非同期処理を完了させ、入力の購読漏れを復元前に検出する。
            yield return null;
            if (_inputReady)
                Assert.That(InputUser.listenForUnpairedDeviceActivity, Is.EqualTo(_listenersBeforeLoad),
                    "PlayerInput の未ペアデバイス監視数が元に戻っていません。");
        }
        finally
        {
            RestoreTestState();
        }
    }

    private static void StopSceneActivity(Scene scene)
    {
        foreach (GameObject root in scene.GetRootGameObjects())
        {
            foreach (var input in root.GetComponentsInChildren<PlayerInput>(true))
                input.enabled = false;

            // シーン解放中にリザルトの遷移オブジェクトが作られるのを防ぐ。
            foreach (var script in root.GetComponentsInChildren<MonoBehaviour>(true))
            {
                if (script && script.GetType().Name == "ResultManager")
                    script.enabled = false;
            }
        }
    }

    private void RestoreTestState()
    {
        try
        {
            Physics2D.simulationMode = _simulation;
            Time.timeScale = _scale;
            Time.captureDeltaTime = _captureDelta;
            Reason.SetValue(null, _reason);
            Pending.SetValue(null, _pending);
            foreach (var pair in _backup)
            {
                if (pair.Value.HasValue) PlayerPrefs.SetFloat(pair.Key, pair.Value.Value);
                else PlayerPrefs.DeleteKey(pair.Key);
            }
            PlayerPrefs.Save();
        }
        finally
        {
            try
            {
                if (_inputReady) _input.TearDown();
            }
            finally
            {
                _inputReady = false;
                _mouse = null;
                Random.state = _random;
            }
        }
    }

    private IEnumerator Load()
    {
        yield return SceneManager.LoadSceneAsync("MainScene", LoadSceneMode.Single);
        var scripts = Object.FindObjectsByType<MonoBehaviour>();
        _manager = scripts.Single(x => x.GetType().Name == "GameManager");
        scripts.Single(x => x.GetType().Name == "EnemySpawner").enabled = false;
        _control = scripts.Single(x => x.GetType().Name == "PlayerController");
        _player = _control.GetComponent<PolygonCollider2D>();
        // Start より先に無効にすると Visual の初期化が行われない。
        // 登場演出中の操作抑止は本番の GameManager に任せる。
        float deadline = Time.realtimeSinceStartup + 30;
        while (!SwimTest.Read<bool>(_manager, "_gameStarted"))
        {
            Assert.That(Time.realtimeSinceStartup, Is.LessThan(deadline), "開始演出が終了しません");
            yield return null;
        }
        Assert.That(_control.isActiveAndEnabled, Is.True);
        Assert.That(SwimTest.Read<Transform>(_control, "_visualTransform") != null, Is.True,
            "PlayerController.Start の初期化が完了していません。");
        _control.enabled = false;
        _player.transform.position = Vector3.zero;
        Physics2D.SyncTransforms();
    }

    private static readonly int[] StartFrameRates = { 30, 60, 120 };

    [UnityTest]
    public IEnumerator StartSignal_SynchronizesFirstFrameAndKeepsSpawnIntervals(
        [ValueSource(nameof(StartFrameRates))] int fps)
    {
        Time.captureDeltaTime = 1f / fps;
        yield return SceneManager.LoadSceneAsync("MainScene", LoadSceneMode.Single);
        // Scene に保存されたプレビュー文字列は GameManager.Start が最初の描画前に消す。
        yield return null;
        var scripts = Object.FindObjectsByType<MonoBehaviour>();
        _manager = scripts.Single(x => x.GetType().Name == "GameManager");
        _control = scripts.Single(x => x.GetType().Name == "PlayerController");
        var spawner = scripts.Single(x => x.GetType().Name == "EnemySpawner");
        var background = scripts.First(x => x.GetType().Name == "SeamlessBackgroundScroller");
        var ready = SwimTest.Read<TMP_Text>(_manager, "readyText");
        var clock = SwimTest.Read<TMP_Text>(_manager, "survivalTimeText");
        var sound = SwimTest.Read<AudioSource>(_manager, "_startSE");
        var view = Camera.main;
        Vector2 target = view.ViewportToScreenPoint(new Vector3(0.5f, 0.72f));
        bool sawReady = false;
        float previousX = 0f;
        float deadline = Time.time + 10f;
        while (!SwimTest.Read<bool>(_manager, "_gameStarted"))
        {
            Assert.That(Time.time, Is.LessThan(deadline));
            Assert.That(ready.text, Is.Not.EqualTo("スタート！"));
            if (ready.text == "よ〜い")
            {
                sawReady = true;
                Assert.IsFalse(SwimTest.Read<bool>(_control, "_movementEnabled"));
                Assert.That(_control.transform.position.y, Is.EqualTo(0f).Within(0.001f));
                Assert.That(SwimTest.Read<float>(spawner, "_timer"), Is.Zero);
                Assert.IsFalse(sound.isPlaying);
                _input.Move(_mouse.position, target, queueEventOnly: true);
            }
            previousX = background.transform.position.x;
            yield return null;
        }

        Assert.IsTrue(sawReady);
        Assert.That(ready.text, Is.EqualTo("スタート！"));
        Assert.That(ready.color.a, Is.EqualTo(1f));
        Assert.That(clock.text, Does.Contain("0.00"));
        Assert.IsTrue(SwimTest.Read<bool>(_control, "_movementEnabled"));
        Assert.That(_control.transform.position.y, Is.GreaterThan(0f));
        Assert.That(SwimTest.Read<float>(spawner, "_timer"), Is.EqualTo(Time.deltaTime));
        Assert.That(background.transform.position.x, Is.LessThan(previousX));
        Assert.That(sound.clip, Is.Not.Null);
        Assert.IsFalse(sound.loop);
        // 音声出力が無効なバッチ環境でも、再生できる環境と同じ流れで検証する。
        if (SwimTest.Read<AudioSource>(_manager, "_bgm").isPlaying)
            Assert.IsTrue(sound.isPlaying);
        sound.Stop();

        float start = Time.time;
        float bluefish = -1f, shark = -1f;
        bool sawFade = false;
        while (Time.time - start < 1.1f)
        {
            yield return null;
            float elapsed = Time.time - start;
            if (elapsed < 0.29f)
                Assert.That(ready.color.a, Is.EqualTo(1f));
            if (elapsed > 0.36f && elapsed < 0.46f)
            {
                sawFade = true;
                Assert.That(ready.color.a, Is.InRange(0.01f, 0.99f));
            }
            if (elapsed > 0.5f + Time.deltaTime)
                Assert.IsFalse(ready.gameObject.activeSelf);

            Assert.IsFalse(sound.isPlaying, "開始音が再生し直されました。");
            Assert.That(SwimTest.Read<float>(_manager, "_startTime"), Is.EqualTo(start));
            if (bluefish < 0f && GameObject.Find("Bluefish(Clone)")) bluefish = elapsed;
            if (shark < 0f && GameObject.Find("Enemy(Clone)")) shark = elapsed;
        }
        Assert.IsTrue(sawFade);
        Assert.That(bluefish, Is.EqualTo(0.60f).Within(1f / fps + 0.001f));
        Assert.That(shark, Is.EqualTo(0.99f).Within(1f / fps + 0.005f));
    }

    [UnityTest]
    public IEnumerator StartSignal_HitClearsTextImmediately()
    {
        Time.captureDeltaTime = 0.1f;
        yield return Load();
        var ready = SwimTest.Read<TMP_Text>(_manager, "readyText");
        Assert.That(ready.text, Is.EqualTo("スタート！"));
        SwimTest.Call(_manager, "PlayerHit");
        Assert.That(ready.text, Is.Empty);
        Assert.IsFalse(ready.gameObject.activeSelf);
        Assert.IsFalse(SwimTest.Read<bool>(_control, "_movementEnabled"));
    }

    [UnityTest]
    public IEnumerator StartSignal_StartsWithoutReadyText()
    {
        yield return SceneManager.LoadSceneAsync("MainScene", LoadSceneMode.Single);
        var scripts = Object.FindObjectsByType<MonoBehaviour>();
        _manager = scripts.Single(x => x.GetType().Name == "GameManager");
        _manager.GetType().GetField("readyText", SwimTest.Members).SetValue(_manager, null);
        float deadline = Time.time + 10f;
        while (!SwimTest.Read<bool>(_manager, "_gameStarted"))
        {
            Assert.That(Time.time, Is.LessThan(deadline));
            yield return null;
        }
        _control = scripts.Single(x => x.GetType().Name == "PlayerController");
        Assert.IsTrue(SwimTest.Read<bool>(_control, "_movementEnabled"));
    }

    [UnityTest]
    public IEnumerator HighSpeedSweep_StopsAtSurfaceFromAllDirections()
    {
        yield return Load();
        var results = new List<RaycastHit2D>();
        foreach (bool large in new[] { false, true })
        {
            var fish = Object.Instantiate(SwimTest.Prefab(large), Vector3.zero, Quaternion.identity);
            try
            {
                var poly = fish.GetComponent<PolygonCollider2D>();
                foreach (int angle in new[] { 0, 15, -15, 45, -45, 75, -75 })
                {
                    fish.transform.rotation = Quaternion.Euler(0, 0, angle);
                    for (int bearing = 0; bearing < 360; bearing += 5)
                    {
                        Vector3 axis = Quaternion.Euler(0, 0, bearing) * Vector3.right;
                        _player.transform.position = -axis * 4;
                        Assert.IsTrue(PlayerPathCollision2D.TryGetContactMovement(
                            _player, axis * 8, results, "Enemy", out var travel));
                        _player.transform.position += (Vector3)travel;
                        Physics2D.SyncTransforms();
                        Assert.That(_player.Distance(poly).distance, Is.InRange(-0.00001f, 0.001f),
                            $"large={large}, angle={angle}, bearing={bearing}");
                    }
                }
            }
            finally { Object.DestroyImmediate(fish); }
        }
    }

    [UnityTest]
    public IEnumerator FastTurningSweep_StopsAtFirstOfTwoEnemies()
    {
        yield return Load();
        var far = Object.Instantiate(SwimTest.Prefab(true), Vector3.right * 2, Quaternion.identity);
        var near = Object.Instantiate(SwimTest.Prefab(false), Vector3.left, Quaternion.identity);
        var sweep = new PlayerPathCollision2D.MotionSweep();
        var start = Vector3.left * 6;
        var movement = Vector3.right * 12;
        _player.transform.SetPositionAndRotation(start, Quaternion.Euler(0, 0, -75));
        Assert.IsTrue(sweep.TryGetContact(_player, movement, 75f, "Enemy", out float t));
        _player.transform.SetPositionAndRotation(start + movement * t, Quaternion.Euler(0, 0, -75 + 150 * t));
        Physics2D.SyncTransforms();
        Assert.That(_player.Distance(near.GetComponent<PolygonCollider2D>()).distance,
            Is.InRange(-0.00001f, 0.0003f));
        Assert.That(_player.Distance(far.GetComponent<PolygonCollider2D>()).distance, Is.Positive);
        Object.DestroyImmediate(near);
        Object.DestroyImmediate(far);
    }

    [UnityTest]
    public IEnumerator PlayerTurn_WithTranslation_FindsContactBetweenClearEndpoints()
    {
        yield return Load();
        var fish = Object.Instantiate(SwimTest.Prefab(false), Vector3.zero, Quaternion.identity);
        var poly = fish.GetComponent<PolygonCollider2D>();
        var sweep = new PlayerPathCollision2D.MotionSweep();
        Vector3 start = new Vector3(-1.04f, -0.07f);
        Vector3 movement = Vector3.right * 0.16f;
        void Pose(float t)
        {
            _player.transform.SetPositionAndRotation(start + movement * t, Quaternion.Euler(0, 0, -60 + 120 * t));
            Physics2D.SyncTransforms();
        }
        Pose(1);
        Assert.IsFalse(poly.Distance(_player).isOverlapped);
        Pose(0);
        Assert.IsFalse(poly.Distance(_player).isOverlapped);
        Assert.IsTrue(sweep.TryGetContact(_player, movement, 60f, "Enemy", out float fraction));
        Assert.That(fraction, Is.InRange(0.01f, 0.5f));
        Pose(fraction);
        Assert.That(poly.Distance(_player).distance, Is.InRange(-0.00001f, 0.0003f));
        start.y = 0.7f;
        Pose(0);
        Assert.IsFalse(sweep.TryGetContact(_player, movement, 60f, "Enemy", out _));
        Object.DestroyImmediate(fish);
    }

    [UnityTest]
    public IEnumerator SlowApproach_StopsAtSameContactAsFastSweep_AndKeepsPose()
    {
        yield return Load();
        var fish = Object.Instantiate(SwimTest.Prefab(false), Vector3.zero, Quaternion.identity);
        var poly = fish.GetComponent<PolygonCollider2D>();
        _player.transform.SetPositionAndRotation(new Vector3(-1.1f, -0.075f), Quaternion.identity);
        foreach (string field in new[] { "_currentAngle", "_targetAngle", "_angularVelocity" })
            _control.GetType().GetField(field, SwimTest.Members).SetValue(_control, 0f);
        Assert.IsTrue(PlayerPathCollision2D.TryGetContactMovement(_player, Vector2.right * 3f,
            new List<RaycastHit2D>(), "Enemy", out var travel));
        var expected = _player.transform.position + (Vector3)travel;
        for (int i = 0; i < 150 && !SwimTest.Read<bool>(_manager, "_hitPending"); i++)
            SwimTest.Call(_control, "MoveAndRotate", Vector2.right * 0.002f, 1f / 60f);
        Assert.IsTrue(SwimTest.Read<bool>(_manager, "_hitPending"));
        Physics2D.SyncTransforms();
        Assert.That(poly.Distance(_player).distance, Is.InRange(-0.00001f, 0.0003f));
        var pose = _player.transform.position;
        Assert.That(Vector3.Distance(expected, pose), Is.LessThan(0.0005f));
        Assert.That(pose.x, Is.InRange(-1.02f, -0.96f));
        yield return null;
        Assert.That(_player.transform.position, Is.EqualTo(pose));
        Assert.That(_player.transform.rotation, Is.EqualTo(Quaternion.identity));
        Assert.That(_player.GetComponentInChildren<Animator>().speed, Is.Zero);
    }

    [UnityTest]
    public IEnumerator Turn_StopsAtFirstIntermediateContact_ButAllowsNearMiss()
    {
        yield return Load();
        var fish = Object.Instantiate(SwimTest.Prefab(false), Vector3.zero, Quaternion.Euler(0, 0, -45));
        try
        {
            var poly = fish.GetComponent<PolygonCollider2D>();
            var sweep = new PlayerPathCollision2D.MotionSweep();
            _player.transform.position = new Vector3(-0.96f, -0.07f);
            Physics2D.SyncTransforms();
            Assert.IsFalse(poly.Distance(_player).isOverlapped);
            Assert.IsTrue(sweep.TryGetContact(poly, Vector2.zero, 45f, "Player", out float t));
            float angle = -45f + 90f * t;
            Assert.That(Mathf.DeltaAngle(0, angle), Is.InRange(-45f, 0f));
            fish.transform.rotation = Quaternion.Euler(0, 0, angle);
            Physics2D.SyncTransforms();
            Assert.That(poly.Distance(_player).distance, Is.InRange(-0.00001f, 0.0003f));
            fish.transform.rotation = Quaternion.Euler(0, 0, 45f);
            Physics2D.SyncTransforms();
            Assert.IsFalse(poly.Distance(_player).isOverlapped);
            _player.transform.position = new Vector3(-1.03f, -0.07f);
            Physics2D.SyncTransforms();
            Assert.IsFalse(sweep.TryGetContact(poly, Vector2.zero, -45f, "Player", out _));

            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 1024; i++)
                sweep.TryGetContact(poly, Vector2.zero, -45f, "Player", out _);
            long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
            Assert.That(allocated, Is.Zero);
        }
        finally { Object.DestroyImmediate(fish); }
    }

    [UnityTest]
    public IEnumerator EightDirections_FinPassIsSafe_BodyCrossingStopsAtNearestEnemy()
    {
        yield return Load();
        var results = new List<RaycastHit2D>();
        foreach (bool large in new[] { false, true })
        {
            var far = Object.Instantiate(SwimTest.Prefab(large));
            var near = Object.Instantiate(SwimTest.Prefab(large));
            try
            {
                var poly = near.GetComponent<PolygonCollider2D>();
                for (int angle = 0; angle < 360; angle += 45)
                {
                    Quaternion turn = Quaternion.Euler(0, 0, angle);
                    Vector3 axis = turn * Vector3.right;
                    _player.transform.rotation = turn;
                    near.transform.SetPositionAndRotation(-axis * 1.6f, turn);
                    far.transform.SetPositionAndRotation(axis * 1.6f, turn);
                    // 背びれには重なるが、胴体とは約3px離れる高さ。
                    _player.transform.position = -axis * 4 + turn * Vector3.up * (large ? 0.57f : 0.41f);
                    Assert.IsFalse(PlayerPathCollision2D.HitsEnemy(_player, axis * 8, results));
                    _player.transform.position = -axis * 4;
                    Assert.IsTrue(PlayerPathCollision2D.TryGetContactMovement(
                        _player, axis * 8, results, "Enemy", out var travel));
                    _player.transform.position += (Vector3)travel;
                    Physics2D.SyncTransforms();
                    Assert.That(_player.Distance(poly).distance, Is.InRange(-0.00001f, 0.001f));
                }
            }
            finally
            {
                Object.DestroyImmediate(near);
                Object.DestroyImmediate(far);
            }
        }
    }

    [UnityTest]
    public IEnumerator OpposingSweeps_KeepSameResultAcrossFrameRates()
    {
        yield return Load();
        var results = new List<RaycastHit2D>(4);
        foreach (bool large in new[] { false, true })
        {
            var fish = Object.Instantiate(SwimTest.Prefab(large), Vector3.zero, Quaternion.identity);
            try
            {
                var poly = fish.GetComponent<PolygonCollider2D>();
                // 先端の直前で止めたとき、Castの探索余白だけで被弾させない。
                _player.transform.position = Vector3.left * 4f;
                Assert.IsTrue(PlayerPathCollision2D.TryGetContactMovement(
                    _player, Vector2.right * 8f, results, "Enemy", out var full));
                Assert.IsFalse(PlayerPathCollision2D.HitsEnemy(
                    _player, full - Vector2.right * 0.001f, results));
                Assert.IsTrue(PlayerPathCollision2D.TryGetContactMovement(
                    _player, full + Vector2.right * 0.001f, results, "Enemy", out var shortStep));
                Assert.That(shortStep.x, Is.EqualTo(full.x).Within(0.0003f));

                foreach (int fps in new[] { 10, 30, 60, 120 })
                foreach (bool beside in new[] { false, true })
                {
                    // 同じ1秒間の軌跡を分割。自機→敵の順で双方の移動をCastする。
                    float height = beside ? (large ? 0.57f : 0.41f) : 0f;
                    _player.transform.position = new Vector3(-3, height);
                    fish.transform.position = Vector3.right * 3;
                    bool hit = false;
                    for (int frame = 0; frame < fps; frame++)
                    {
                        hit = PlayerPathCollision2D.TryGetContactMovement(
                            _player, Vector2.right * (6f / fps), results, "Enemy", out var playerStep);
                        _player.transform.position += (Vector3)playerStep;
                        if (hit) break;
                        hit = PlayerPathCollision2D.TryGetContactMovement(
                            poly, Vector2.left * ((large ? 9f : 3f) / fps), results, "Player", out var enemyStep);
                        fish.transform.position += (Vector3)enemyStep;
                        if (hit) break;
                    }
                    Assert.That(hit, Is.EqualTo(!beside), $"large={large}, fps={fps}, beside={beside}");
                    Physics2D.SyncTransforms();
                    if (hit) Assert.That(_player.Distance(poly).distance, Is.InRange(-0.00001f, 0.001f));
                    else Assert.That(_player.transform.position.x, Is.GreaterThan(fish.transform.position.x));
                }
            }
            finally { Object.DestroyImmediate(fish); }
        }
    }

    [UnityTest]
    public IEnumerator Shapes_AllAnglesAndFrames()
    {
        yield return Load();
        var results = new List<RaycastHit2D>();
        foreach (bool large in new[] { false, true })
        {
            var fish = Object.Instantiate(SwimTest.Prefab(large), Vector3.zero, Quaternion.identity);
            try
            {
                var poly = fish.GetComponent<PolygonCollider2D>();
                var animator = fish.GetComponent<Animator>();
                _player.transform.position = Vector3.zero;
                var playerPath = WorldPath(_player);
                for (int phase = 0; phase < 8; phase++)
                {
                    animator.Play("Base Layer.Swim", 0, phase / 8f);
                    animator.Update(0);
                    foreach (int angle in new[] { 0, 15, -15, 45, -45, 75, -75 })
                    {
                        fish.transform.rotation = Quaternion.Euler(0, 0, angle);
                        Physics2D.SyncTransforms();
                        Assert.That(poly.shapeCount, Is.Positive);
                        Assert.That((int)poly.errorState, Is.Zero);
                        CheckProbes(poly, large);
                        var enemyPath = WorldPath(poly);
                        foreach (Vector2 axis in new[] { Vector2.left, Vector2.up, Vector2.down })
                        {
                            Vector2 direction = fish.transform.TransformDirection(axis);
                            float boundary = Boundary(enemyPath, playerPath, direction);
                            foreach (float delta in new[] { 4f, -4f })
                            {
                                Vector2 offset = direction * (boundary + delta / 108f);
                                Assert.That(Intersects(enemyPath, playerPath, offset), Is.EqualTo(delta < 0));
                                _player.transform.position = offset;
                                Physics2D.SyncTransforms();
                                Assert.That(_player.Distance(poly).isOverlapped, Is.EqualTo(delta < 0),
                                    $"large={large}, frame={phase}, angle={angle}, axis={axis}, delta={delta}");
                            }
                        }
                        foreach (Vector2 axis in new[] { Vector2.left, Vector2.right, new Vector2(1, 1).normalized })
                        {
                            _player.transform.position = -axis * 3;
                            Assert.That(PlayerPathCollision2D.HitsEnemy(_player, axis * 6, results), Is.True);
                            Assert.That(results.Any(hit => hit.collider == poly), Is.True);
                        }
                    }
                }
            }
            finally { Object.DestroyImmediate(fish); }
        }
    }

    private static void CheckProbes(PolygonCollider2D poly, bool large)
    {
        Vector2[] points = large
            ? new[] { new Vector2(120,247), new Vector2(330,240), new Vector2(600,242),
                // 吻の上縁、背中、尾の付け根は判定に残す。
                new Vector2(155,240), new Vector2(360,155), new Vector2(615,239),
                // 尾びれの先寄り、背びれ、胸びれ、吻の歯は避けられる。
                new Vector2(646,185), new Vector2(500,165), new Vector2(435,320), new Vector2(155,232),
                new Vector2(170,285), new Vector2(125,232), new Vector2(530,145) }
            : new[] { new Vector2(80,163), new Vector2(135,150), new Vector2(258,159),
                new Vector2(192,110), new Vector2(183,202), new Vector2(284,150),
                new Vector2(205,80), new Vector2(310,100), new Vector2(190,220) };
        Vector2 pivot = large ? new Vector2(384,216) : new Vector2(192,144);
        for (int i = 0; i < points.Length; i++)
        {
            Vector2 p = Vector2.Scale(points[i] - pivot, new Vector2(1,-1));
            Vector2 world = poly.transform.TransformPoint(p / (large ? 1548.8968f : 936.63717f));
            foreach (Vector2 d in new[] { Vector2.zero, Vector2.up, Vector2.down, Vector2.left, Vector2.right })
                Assert.That(poly.OverlapPoint(world + d * (0.25f / 108f)), Is.EqualTo(i < (large ? 6 : 3)), points[i].ToString());
        }
    }

    private static Vector2[] WorldPath(PolygonCollider2D c) =>
        c.points.Select(p => (Vector2)c.transform.TransformPoint(p + c.offset)).ToArray();

    // 物理エンジンの問い合わせと独立した、投影範囲の絞り込みと辺交差・包含判定。
    private static float Boundary(Vector2[] a, Vector2[] b, Vector2 axis)
    {
        float start = a.Max(p => Vector2.Dot(p, axis)) - b.Min(p => Vector2.Dot(p, axis));
        for (int i = 0; i < 800; i++)
        {
            float d = start - i * (0.5f / 108f);
            if (Intersects(a, b, axis * d)) return d;
        }
        throw new AssertionException("接触境界なし");
    }

    private static float Cross(Vector2 a, Vector2 b) => a.x * b.y - a.y * b.x;

    private static bool Contains(Vector2[] path, Vector2 point)
    {
        bool result = false;
        for (int i = 0; i < path.Length; i++)
        {
            Vector2 a = path[i], b = path[(i + 1) % path.Length];
            if ((a.y > point.y) != (b.y > point.y) &&
                point.x < a.x + (b.x - a.x) * (point.y - a.y) / (b.y - a.y))
                result = !result;
        }
        return result;
    }

    private static bool Intersects(Vector2[] a, Vector2[] b, Vector2 shift)
    {
        for (int i = 0; i < a.Length; i++)
        {
            Vector2 p = a[i], u = a[(i + 1) % a.Length] - p;
            for (int j = 0; j < b.Length; j++)
            {
                Vector2 q = b[j] + shift, v = b[(j + 1) % b.Length] - b[j];
                float det = Cross(u, v);
                if (Mathf.Abs(det) < 1e-9f) continue;
                float t = Cross(q - p, v) / det, r = Cross(q - p, u) / det;
                if (t >= 0 && t <= 1 && r >= 0 && r <= 1) return true;
            }
        }
        return Contains(a, b[0] + shift) || Contains(b, a[0] - shift);
    }

    [UnityTest]
    public IEnumerator FastEntry_FirstFrameStopsAtEdge_ThenSweepsToPlayer() => CheckFastEntry(false);

    [UnityTest]
    public IEnumerator FastEntry_AtTenFps_StillSweepsToPlayer() => CheckFastEntry(true);

    private IEnumerator CheckFastEntry(bool lowFrameRate)
    {
        yield return Load();
        if (lowFrameRate)
        {
            Time.captureDeltaTime = 0.1f;
            yield return null;
            Assert.That(Time.deltaTime, Is.EqualTo(0.1f).Within(0.001f));
        }
        var view = Camera.main;
        float right = view.ViewportToWorldPoint(new Vector3(1f, 0.5f, 10f)).x;
        var fish = Object.Instantiate(SwimTest.Prefab(false),
            new Vector3(right + 0.5f, 0f), Quaternion.identity);
        var motion = fish.GetComponent("EnemyController");
        var poly = fish.GetComponent<PolygonCollider2D>();
        SwimTest.Call(motion, "BeginEntry", view, false, 0);

        // 1フレームで画面中央を通り越す速度を与える。
        SwimTest.Call(motion, "InitializeSettings", 2f * right / Time.deltaTime,
            0f, 0f, 0f, _player.transform, Vector3.left);
        SwimTest.Call(motion, "Update");
        Assert.IsFalse(poly.enabled);
        Assert.That(fish.transform.position.x, Is.GreaterThan(right));
        Assert.IsFalse(SwimTest.Read<bool>(_manager, "_hitPending"));

        float deadline = Time.realtimeSinceStartup + 3f;
        while (motion && ((Behaviour)motion).enabled)
        {
            Assert.That(Time.realtimeSinceStartup, Is.LessThan(deadline));
            yield return null;
        }
        Assert.IsTrue(fish != null);
        Physics2D.SyncTransforms();
        Assert.That(_player.Distance(poly).distance, Is.InRange(-0.00001f, 0.001f));
        Assert.IsTrue(SwimTest.Read<bool>(_manager, "_hitPending") ||
            SwimTest.Read<bool>(_manager, "_gameOver"));
    }

    [UnityTest]
    public IEnumerator StationaryPlayer_FirstEnabledStepEndsGameOnce()
    {
        yield return Load();
        var view = Camera.main;
        float right = view.ViewportToWorldPoint(new Vector3(1f, 0.5f, 10f)).x;
        var fish = Object.Instantiate(SwimTest.Prefab(true), new Vector3(right + 1.55f, 0), Quaternion.identity);
        var motion = (Behaviour)fish.GetComponent("EnemyController");
        var poly = fish.GetComponent<PolygonCollider2D>();
        Physics2D.simulationMode = SimulationMode2D.Script;
        SwimTest.Call(motion, "BeginEntry", view, true, 3);
        Vector3 offset = fish.transform.TransformVector(new Vector3(-313, -31.5f) / 1548.8968f);
        // 実際のマウス移動限界に自機を置き、画面外の敵に触れないことを確認。
        var edge = (Vector2)SwimTest.Call(_control, "GetClampedScreenPosition",
            new Vector2(view.pixelRect.xMax, view.pixelRect.center.y));
        Vector3 player = view.ScreenToWorldPoint(new Vector3(edge.x, edge.y, 10f));
        SwimTest.Call(motion, "InitializeSettings", 0f, 0f, 0f, 0f, null, null);
        player.z = 0;
        _player.transform.position = player;
        fish.transform.position = new Vector3(right + 0.01f, player.y) - offset;
        SwimTest.Call(motion, "TryEnableHitbox");
        Physics2D.SyncTransforms();
        Physics2D.Simulate(Time.fixedDeltaTime);
        Assert.That(poly.enabled, Is.False);
        Assert.That(SwimTest.Read<bool>(_manager, "_gameOver"), Is.False);
        fish.transform.position = new Vector3(right - 0.04f, player.y) - offset;
        SwimTest.Call(motion, "TryEnableHitbox");
        Assert.IsFalse(poly.enabled);
        yield return null;
        yield return null;
        Physics2D.SyncTransforms();
        Assert.IsTrue(poly.enabled);
        Assert.That(_player.Distance(poly).distance, Is.GreaterThan(0f));
        Assert.IsFalse(SwimTest.Read<bool>(_manager, "_hitPending"));
        fish.transform.position = player - offset - Vector3.right * 0.1f;
        SwimTest.Call(motion, "TryEnableHitbox");
        Physics2D.SyncTransforms();
        Assert.That(poly.enabled, Is.True);
        Physics2D.Simulate(Time.fixedDeltaTime);
        Assert.That(SwimTest.Read<bool>(_manager, "_hitPending"), Is.True);
        Physics2D.simulationMode = _simulation;
        yield return VerifyEnd(fish);
    }

    [UnityTest]
    public IEnumerator MouseSweep_StopsBeforeCrossingAndIgnoresSecondHit()
    {
        yield return Load();
        var view = SwimTest.Read<Camera>(_control, "_mainCamera");
        Assert.That(view != null, Is.True);
        Vector3 start = new Vector3(-2, -1);
        Vector2 target = view.WorldToScreenPoint(-start);
        _player.transform.position = start;

        // 入力の反映を待ってから敵を追加し、移動前に物理接触する余地をなくす。
        _input.Move(_mouse.position, target, queueEventOnly: true);
        yield return null;
        float deadline = Time.realtimeSinceStartup + 5f;
        while (Mouse.current != _mouse || Vector2.Distance(_mouse.position.ReadValue(), target) > 0.5f)
        {
            Assert.That(Time.realtimeSinceStartup, Is.LessThan(deadline),
                $"仮想マウスが目標に届きません。目標={target} 現在={_mouse.position.ReadValue()}");
            yield return null;
        }

        var fish = Object.Instantiate(SwimTest.Prefab(false), Vector3.zero, Quaternion.identity);
        Physics2D.SyncTransforms();
        Assert.That(_player.Distance(fish.GetComponent<PolygonCollider2D>()).isOverlapped, Is.False);
        Assert.That(SwimTest.Read<bool>(_manager, "_gameOver"), Is.False);
        // 同期呼び出しにより、同じフレーム内での重複通知も検査する。
        SwimTest.Call(_control, "Update");
        Physics2D.SyncTransforms();
        Assert.That(_player.transform.position, Is.Not.EqualTo(start));
        Assert.That(_player.Distance(fish.GetComponent<PolygonCollider2D>()).distance,
            Is.EqualTo(0f).Within(0.03f));
        Assert.That(SwimTest.Read<bool>(_manager, "_hitPending"), Is.True);
        // 同一描画フレームでTriggerからも通知された場合を再現する。
        SwimTest.Call(_player.GetComponent("PlayerCollision"), "OnTriggerEnter2D",
            fish.GetComponent<PolygonCollider2D>());
        yield return VerifyEnd(fish);
    }

    private IEnumerator VerifyEnd(GameObject fish)
    {
        Assert.That(SwimTest.Read<bool>(_manager, "_gameOver"), Is.False);
        SwimTest.Call(_manager, "EndGameForced");
        yield return null;
        yield return null;
        Assert.That(SwimTest.Read<bool>(_manager, "_gameOver"), Is.True);
        Assert.That(Reason.GetValue(null).ToString(), Is.EqualTo("EnemyCollision"));
        var sprite = fish.GetComponent<SpriteRenderer>().sprite;
        Vector3 start = fish.transform.position;
        Assert.That(((Behaviour)fish.GetComponent("EnemyController")).enabled, Is.False);
        Assert.That(fish.GetComponent<Animator>().speed, Is.Zero);
        float score = PlayerPrefs.GetFloat(Score, -1);
        Assert.That(score, Is.GreaterThanOrEqualTo(0f));
        // 二度目の処理が通ると保存時間と理由が置き換わる。
        _manager.GetType().GetField("_startTime", SwimTest.Members).SetValue(_manager, Time.time - 90f);
        SwimTest.Call(_manager, "PlayerHit");
        SwimTest.Call(_manager, "EndGameForced");
        Assert.That(PlayerPrefs.GetFloat(Score), Is.EqualTo(score));
        Assert.That(Reason.GetValue(null).ToString(), Is.EqualTo("EnemyCollision"));
        float deadline = Time.realtimeSinceStartup + 20;
        while (_loads == 0)
        {
            Assert.That(Time.realtimeSinceStartup, Is.LessThan(deadline));
            Assert.That(fish.transform.position, Is.EqualTo(start));
            Assert.That(fish.GetComponent<SpriteRenderer>().sprite, Is.EqualTo(sprite));
            yield return null;
        }
        Assert.That(_loads, Is.EqualTo(1));
    }

    [UnityTest]
    public IEnumerator TimeLimit_CannotBeReplacedByContact()
    {
        yield return Load();
        _manager.GetType().GetField("_startTime", SwimTest.Members).SetValue(_manager, Time.time - 180.1f);
        SwimTest.Call(_manager, "Update");
        SwimTest.Call(_manager, "PlayerHit");
        Assert.That(Reason.GetValue(null).ToString(), Is.EqualTo("TimeLimit"));
        Assert.That(PlayerPrefs.GetFloat(Score), Is.EqualTo(180f));
        float deadline = Time.realtimeSinceStartup + 20;
        while (_loads == 0)
        {
            Assert.That(Time.realtimeSinceStartup, Is.LessThan(deadline));
            yield return null;
        }
        Assert.That(_loads, Is.EqualTo(1));
    }
}
#endif
