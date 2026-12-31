// MainScene の開始合図、入力・計時・音・背景・敵生成の同期と中断時の挙動を検証する。
#if UNITY_EDITOR
using System;
using System.Collections;
using System.Linq;
using NUnit.Framework;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

public sealed class GameStartSequenceTests : MainSceneInputFixture
{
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
        var layers = scripts.Where(x => x.GetType().Name == "SeamlessBackgroundScroller").ToArray();
        Assert.That(layers.Length, Is.EqualTo(3));
        float gain = SwimTest.Read<float>(_manager, "_maxBackgroundSpeedMultiplier") - 1f;
        Assert.That(gain, Is.GreaterThan(0f));
        var background = layers[0];
        var ready = SwimTest.Read<TMP_Text>(_manager, "readyText");
        var clock = SwimTest.Read<TMP_Text>(_manager, "survivalTimeText");
        var sound = SwimTest.Read<AudioSource>(_manager, "_startSE");
        var view = Camera.main;
        Vector2 target = view.ViewportToScreenPoint(new Vector3(0.5f, 0.72f));
        bool sawReady = false;
        bool receivedInput = false;
        float previousX = 0f;
        float deadline = Time.time + 10f;
        float timeout = Time.realtimeSinceStartup + 30f;
        while (!SwimTest.Read<bool>(_manager, "_gameStarted"))
        {
            Assert.That(Time.time, Is.LessThan(deadline));
            Assert.That(Time.realtimeSinceStartup, Is.LessThan(timeout));
            CheckLayers(layers, gain, 0f);
            Assert.That(ready.text, Is.Not.EqualTo("スタート！"));
            if (ready.text == "よ〜い")
            {
                sawReady = true;
                Assert.IsFalse(SwimTest.Read<bool>(_control, "_movementEnabled"));
                Assert.That(_control.transform.position.y, Is.EqualTo(0f).Within(0.001f));
                Assert.That(SwimTest.Read<float>(spawner, "_timer"), Is.Zero);
                Assert.IsFalse(sound.isPlaying);
                receivedInput |= Vector2.Distance(_mouse.position.ReadValue(), target) < 0.5f;
                Assert.That(SwimTest.Read<float>(spawner, "_spawnTimer"), Is.Zero);
                Assert.That(SwimTest.Read<float>(spawner, "_bluefishTimer"), Is.Zero);
                _input.Move(_mouse.position, target, queueEventOnly: true);
            }
            previousX = background.transform.position.x;
            yield return null;
        }

        Assert.IsTrue(sawReady);
        Assert.IsTrue(receivedInput, "よ〜いの間に仮想入力が届きませんでした。");
        Assert.IsTrue(ready.gameObject.activeInHierarchy);
        CheckLayers(layers, gain, 0f);
        Assert.That(ready.text, Is.EqualTo("スタート！"));
        Assert.That(ready.color.a, Is.EqualTo(1f));
        Assert.That(clock.text, Does.Contain(0f.ToString("F2")));
        Assert.IsTrue(SwimTest.Read<bool>(_control, "_movementEnabled"));
        Assert.That(_control.transform.position.y, Is.GreaterThan(0f));
        Assert.That(SwimTest.Read<float>(spawner, "_timer"), Is.EqualTo(Time.deltaTime));
        Assert.That(SwimTest.Read<float>(spawner, "_spawnTimer"), Is.EqualTo(Time.deltaTime));
        Assert.That(SwimTest.Read<float>(spawner, "_bluefishTimer"), Is.EqualTo(Time.deltaTime));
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
            Assert.That(Time.realtimeSinceStartup, Is.LessThan(timeout));
            float elapsed = Time.time - start;
            CheckLayers(layers, gain, elapsed);
            if (elapsed < 0.5f - 0.0001f)
            {
                Assert.IsTrue(ready.gameObject.activeInHierarchy);
                Assert.That(ready.text, Is.EqualTo("スタート！"));
                // テストと表示コルーチンの再開順による差は、前フレームの値まで許容する。
                float current = Mathf.Clamp01((0.5f - elapsed) / 0.2f);
                float previous = Mathf.Clamp01((0.5f - elapsed + Time.deltaTime) / 0.2f);
                Assert.That(ready.color.a, Is.InRange(current - 0.001f, previous + 0.001f));
            }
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

    private static void CheckLayers(MonoBehaviour[] layers, float gain, float seconds)
    {
        // 開始から30秒までの難易度は秒数×0.01。積分した加速分を各層で照合する。
        double expected = gain * 0.005 * seconds * seconds;
        foreach (var layer in layers)
            Assert.That(SwimTest.Read<double>(layer, "_extraTime"),
                Is.EqualTo(expected).Within(0.00001d), layer.name);
    }

    private void Set(string field, object value) =>
        _manager.GetType().GetField(field, SwimTest.Members).SetValue(_manager, value);

    private IEnumerator LoadUntilStart(Action configure = null)
    {
        yield return SceneManager.LoadSceneAsync("MainScene", LoadSceneMode.Single);
        var scripts = Object.FindObjectsByType<MonoBehaviour>();
        _manager = scripts.Single(x => x.GetType().Name == "GameManager");
        _control = scripts.Single(x => x.GetType().Name == "PlayerController");
        // デバッグ開始時に巨大敵が生成されてもテスト結果に影響させない。
        scripts.Single(x => x.GetType().Name == "EnemySpawner").enabled = false;
        Assert.IsFalse(SwimTest.Read<bool>(_manager, "_gameStarted"));
        configure?.Invoke();
        float timeout = Time.realtimeSinceStartup + 30f;
        while (!SwimTest.Read<bool>(_manager, "_gameStarted"))
        {
            Assert.That(Time.realtimeSinceStartup, Is.LessThan(timeout));
            yield return null;
        }
        Assert.IsTrue(_control.isActiveAndEnabled);
        Assert.IsTrue(SwimTest.Read<bool>(_control, "_movementEnabled"));
    }

    [UnityTest]
    public IEnumerator StartSignal_TimeLimitClearsTextBeforeSceneSwitch()
    {
        yield return LoadUntilStart();
        var ready = SwimTest.Read<TMP_Text>(_manager, "readyText");
        Assert.That(ready.text, Is.EqualTo("スタート！"));
        Assert.IsTrue(ready.gameObject.activeInHierarchy);

        Set("forcedEndTime", 0f);
        SwimTest.Call(_manager, "Update");
        Assert.That(ready.text, Is.Empty);
        Assert.IsFalse(ready.gameObject.activeSelf);

        float timeout = Time.realtimeSinceStartup + 30f;
        while (_loads == 0)
        {
            Assert.That(Time.realtimeSinceStartup, Is.LessThan(timeout));
            yield return null;
        }
        Assert.That(_loads, Is.EqualTo(1));
    }

    [UnityTest]
    public IEnumerator StartSignal_AlphaUpdatesDoNotAllocateAfterWarmup()
    {
        yield return LoadUntilStart();
        var ready = SwimTest.Read<TMP_Text>(_manager, "readyText");
        var setAlpha = (Action<TMP_Text, float>)_manager.GetType()
            .GetMethod("SetTextAlpha", SwimTest.Members)
            .CreateDelegate(typeof(Action<TMP_Text, float>), _manager);
        for (int i = 0; i < 32; i++)
            setAlpha(ready, i / 32f);

        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 1024; i++)
            setAlpha(ready, 1f - (i % 32) / 32f);
        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;

        Assert.That(allocated, Is.Zero);
        Assert.That(ready.color.a, Is.EqualTo(1f / 32f).Within(0.001f));
    }

    [UnityTest]
    public IEnumerator StartSignal_HitClearsTextImmediately()
    {
        Time.captureDeltaTime = 0.1f;
        yield return LoadUntilStart();
        var ready = SwimTest.Read<TMP_Text>(_manager, "readyText");
        Assert.That(ready.text, Is.EqualTo("スタート！"));
        float start = SwimTest.Read<float>(_manager, "_startTime");
        SwimTest.Call(_manager, "PlayerHit");
        Assert.That(ready.text, Is.Empty);
        Assert.IsFalse(ready.gameObject.activeSelf);
        Assert.IsFalse(SwimTest.Read<bool>(_control, "_movementEnabled"));
        SwimTest.Call(_manager, "PlayerHit");
        float timeout = Time.realtimeSinceStartup + 30f;
        while (Time.time - start < 0.55f)
        {
            Assert.That(Time.realtimeSinceStartup, Is.LessThan(timeout));
            yield return null;
            Assert.IsFalse(ready.gameObject.activeSelf);
            Assert.IsFalse(SwimTest.Read<bool>(_control, "_movementEnabled"));
            Assert.That(SwimTest.Read<float>(_manager, "_startTime"), Is.EqualTo(start));
        }
    }

    [UnityTest]
    public IEnumerator StartSignal_StartsWithoutReadyText()
    {
        yield return LoadUntilStart(() => Set("readyText", null));
    }

    [UnityTest]
    public IEnumerator StartSignal_MissingAudioKeepsSignal()
    {
        yield return LoadUntilStart(() => Set("_startSE", null));
        Assert.That(SwimTest.Read<TMP_Text>(_manager, "readyText").text, Is.EqualTo("スタート！"));
    }

    [UnityTest]
    public IEnumerator StartSignal_ZeroDurationSkipsOnlyText()
    {
        yield return LoadUntilStart(() => Set("startFlashDuration", 0f));
        Assert.IsFalse(SwimTest.Read<TMP_Text>(_manager, "readyText").gameObject.activeSelf);
    }

    [UnityTest]
    public IEnumerator StartSignal_DebugOffsetAndRepeatedStartPreserveClock()
    {
        Time.captureDeltaTime = 1f / 60f;
        yield return LoadUntilStart(() => Set("debugStartTime", 45f));
        var ready = SwimTest.Read<TMP_Text>(_manager, "readyText");
        var sound = SwimTest.Read<AudioSource>(_manager, "_startSE");
        float start = SwimTest.Read<float>(_manager, "_startTime");
        float shown = Time.time;
        Assert.That(shown - start, Is.EqualTo(45f).Within(0.02f));
        Assert.That(ready.text, Is.EqualTo("スタート！"));
        sound.Stop();
        float timeout = Time.realtimeSinceStartup + 30f;
        bool retried = false;
        while (ready.gameObject.activeSelf)
        {
            Assert.That(Time.realtimeSinceStartup, Is.LessThan(timeout));
            Assert.That(Time.time - shown, Is.LessThan(0.55f));
            if (!retried && Time.time - shown >= 0.2f)
            {
                SwimTest.Call(_manager, "BeginGameplay");
                retried = true;
            }
            yield return null;
            Assert.That(SwimTest.Read<float>(_manager, "_startTime"), Is.EqualTo(start));
            Assert.IsFalse(sound.isPlaying);
        }
        Assert.IsTrue(retried);
        Assert.That(Time.time - shown, Is.EqualTo(0.5f).Within(0.04f));
    }
}
#endif
