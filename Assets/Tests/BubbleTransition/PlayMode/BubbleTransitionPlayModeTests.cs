/*
 * 【テスト対象】TitleManager、ResultManager、BubbleSceneTransition、通常泡の入力
 * 【目的】初回表示と復帰の重複、入力の持ち越し、遮蔽漏れ、カメラの引き継ぎ、破棄漏れを検出する。
 * Profiler用の単独記録では読み込み時刻とシーンの後始末を検証する。
 * 【テスト方式】Play Mode / UnityTest / 仮想マウス・実シーン
 * シーンを単独ロードするため、編集中のシーンを保存してから実行する。
 * 泡の見た目、音、GPU負荷、実際のクリック位置は手動確認
 */
using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Object = UnityEngine.Object;

public sealed class BubbleTransitionPlayModeTests
{
    private const BindingFlags Instance = BindingFlags.Public |
        BindingFlags.NonPublic | BindingFlags.Instance;

    private readonly InputTestFixture _input = new InputTestFixture();
    private readonly string[] _keys =
        { "V3_LastSurvivalTime", "V3_Rank1", "V3_Rank2", "V3_Rank3", "V3_Rank4", "V3_Rank5" };
    private readonly float?[] _before = new float?[6];
    private Mouse _mouse;
    private float _scale;
    private Type _type;
    private UnityEngine.Events.UnityAction<Scene, Scene> _sceneObserver;

    private UnityEngine.Events.UnityAction<Scene, LoadSceneMode> _loadObserver;

    private void DetachObserver()
    {
        SceneManager.sceneLoaded -= _loadObserver;
        _loadObserver = null;
        if (_sceneObserver != null)
        {
            SceneManager.activeSceneChanged -= _sceneObserver;
            _sceneObserver = null;
        }
    }

    private bool Running => (bool)_type.GetProperty("IsRunning").GetValue(null);

    [SetUp]
    public void SetUp()
    {
        _scale = Time.timeScale;
        Time.timeScale = 1f;
        for (int i = 0; i < _keys.Length; i++)
        {
            _before[i] = PlayerPrefs.HasKey(_keys[i]) ?
                (float?)PlayerPrefs.GetFloat(_keys[i]) : null;
        }

        _input.Setup();
        _mouse = InputSystem.AddDevice<Mouse>();
        _type = Type.GetType("BubbleSceneTransition, Assembly-CSharp", true);
        _type.GetField("_hasEnteredTitle", BindingFlags.NonPublic | BindingFlags.Static)
            .SetValue(null, false);
    }

    // ボタン以外の状態も明示したイベントを送り、仮想マウスの表示先を固定する。
    private void SetLeftButton(bool pressed)
    {
        var state = new MouseState
        {
            position = _mouse.position.ReadValue(),
            displayIndex = 0
        }.WithButton(MouseButton.Left, pressed);
        InputSystem.QueueStateEvent(_mouse, state);
        InputSystem.Update();
    }

    [UnityTearDown]
    public IEnumerator TearDown()
    {
        try
        {
            DetachObserver();
            Time.timeScale = 1f;
            if (_mouse != null && _mouse.added && _mouse.leftButton.isPressed)
            {
                SetLeftButton(false);
            }

            // 先に読み込みを完了させ、後続テストへの遅延切り替えを防ぐ。
            double deadline = Time.realtimeSinceStartupAsDouble + 20d;
            Component lastFocused = null;
            while (_type != null && Running && Time.realtimeSinceStartupAsDouble < deadline)
            {
                Component transition = FindTransition();
                if (transition != null && transition != lastFocused)
                {
                    lastFocused = transition;
                    Focus(transition);
                }

                yield return null;
            }

            // 失敗したテストの常駐Canvasで後続のクリックを遮断しない。
            bool stranded = _type != null && Running;
            if (stranded)
            {
                Component overlay = FindTransition();
                if (overlay != null)
                {
                    overlay.gameObject.SetActive(false);
                    Object.Destroy(overlay.gameObject);
                    yield return null;
                }
            }

            // TitleSceneのUIが仮想デバイスを参照できる間に購読を解除する。
            Scene titleScene = SceneManager.GetSceneByName("TitleScene");
            if (titleScene.IsValid() && titleScene.isLoaded)
            {
                if (_mouse != null && _mouse.added)
                {
                    SetLeftButton(false);
                    yield return null;
                    Debug.Log($"BubbleCleanup: before UI disable display={_mouse.displayIndex.ReadValue()}");
                }

                foreach (GameObject root in titleScene.GetRootGameObjects())
                {
                    foreach (var module in root.GetComponentsInChildren<UnityEngine.InputSystem.UI.InputSystemUIInputModule>(true))
                    {
                        module.enabled = false;
                    }
                }
                yield return null;
            }

            Scene cleanup = SceneManager.CreateScene($"BubbleCleanup_{Guid.NewGuid():N}");
            SceneManager.SetActiveScene(cleanup);
            foreach (string name in new[] { "TitleScene", "ResultScene", "MainScene" })
            {
                Scene scene = SceneManager.GetSceneByName(name);
                if (scene.IsValid() && scene.isLoaded)
                {
                    yield return SceneManager.UnloadSceneAsync(scene);
                }
            }
            yield return null;
            Assert.That(stranded, Is.False, "終了期限後も遷移が残りました。後続テストのために破棄しました。");
        }
        finally
        {
            DetachObserver();
            for (int i = 0; i < _keys.Length; i++)
            {
                if (_before[i].HasValue)
                {
                    PlayerPrefs.SetFloat(_keys[i], _before[i].Value);
                }
                else
                {
                    PlayerPrefs.DeleteKey(_keys[i]);
                }
            }

            PlayerPrefs.Save();
            Time.timeScale = _scale;
            _input.TearDown();
        }
    }

    [UnityTest]
    public IEnumerator Intro_BlocksInputUntilRelease_WhenPaused()
    {
        Time.timeScale = 0f;
        SetLeftButton(true);
        Assert.That(_mouse.leftButton.isPressed, Is.True);
        Assert.That(_mouse.displayIndex.ReadValue(), Is.Zero);
        yield return SceneManager.LoadSceneAsync("TitleScene");
        Component transition = FindTransition();
        Assert.That(transition, Is.Not.Null);
        Focus(transition);
        AssertOverlay(transition);
        Assert.That(Cover(transition).color.a, Is.EqualTo(1f));
        // 初期値は上で確認し、UIの最前面判定は最初の描画機会を経てから行う。
        yield return null;
        Assert.That(Cover(transition).color.a, Is.GreaterThan(0.90f),
            "最初の描画機会までに登場演出が進みすぎています。");
        AssertTopRaycastIsInputBlocker(transition);
        Component title = FindManager("TitleManager");
        title.GetType().GetMethod("StartGame").Invoke(title, null);
        Assert.That(SceneManager.GetActiveScene().name, Is.EqualTo("TitleScene"));
        Assert.That((bool)Type.GetType("DiveSceneTransition, Assembly-CSharp", true)
            .GetProperty("IsTransitioning").GetValue(null), Is.False);
        yield return new WaitForSecondsRealtime(1.35f);
        Assert.That(Running, Is.True);
        Assert.That(Cover(transition).color.a, Is.Zero);
        AssertPopBlocked(true);
        // ロード後にEditorのフォーカス通知が遅れて届く場合も、押下だけで
        // ロックが続くことを、フォーカス復帰フレームを過ぎてから確認する。
        Assert.That(_mouse.added, Is.True, "仮想マウスが切断されています。");
        _mouse.MakeCurrent();
        var focused = _type.GetField("_focused", Instance);
        if (!(bool)focused.GetValue(transition))
        {
            Debug.Log("IntroRelease: focus lost during intro; restoring fixture focus");
            Focus(transition);
        }
        yield return null;
        yield return null;
        Assert.That(Running, Is.True, "押下中にロックが解除されました。");
        Assert.That((bool)focused.GetValue(transition), Is.True, "解放前にフォーカスを失いました。");
        Assert.That(Mouse.current, Is.SameAs(_mouse));
        Assert.That(_mouse.leftButton.isPressed, Is.True, "解放前に押下状態が失われました。");
        SetLeftButton(false);
        Assert.That(_mouse.leftButton.isPressed, Is.False, "解放イベントが反映されませんでした。");
        Assert.That(_mouse.leftButton.wasReleasedThisFrame, Is.True);
        Assert.That(Running, Is.True);
        double deadline = Time.realtimeSinceStartupAsDouble + 20d;
        yield return null;
        Assert.That(Running, Is.True, "解放フレームの入力がタイトルに渡りました。");
        // 手動更新で解放フラグが残る場合だけ、次の入力更新を1回進める。
        if (_mouse.leftButton.wasReleasedThisFrame)
        {
            Debug.Log("IntroRelease: release flag persisted into next frame");
            InputSystem.Update();
        }
        while (Running)
        {
            if (Time.realtimeSinceStartupAsDouble >= deadline)
            {
                var flags = BindingFlags.NonPublic | BindingFlags.Static;
                var button = Mouse.current?.leftButton;
                string focus = transition == null ? "destroyed" :
                    $"{focused.GetValue(transition)}@{_type.GetField("_focusFrame", Instance).GetValue(transition)}";
                Assert.Fail($"解放後も入力ロックが残っています。 IntroRelease focus={focus} " +
                    $"frame={Time.frameCount} appFocus={Application.isFocused} " +
                    $"mouse={Mouse.current?.deviceId}/{_mouse.deviceId} held={button?.isPressed} " +
                    $"down={button?.wasPressedThisFrame} up={button?.wasReleasedThisFrame} " +
                    $"ui={_type.GetMethod("HasUiInput", flags).Invoke(null, null)} " +
                    $"pending={_type.GetField("_returnLoadPending", flags).GetValue(null)} " +
                    $"update={InputSystem.settings.updateMode} scale={Time.timeScale}");
            }
            yield return null;
        }
        AssertPopBlocked(false);
        yield return null;
        Assert.That(FindTransition() == null, Is.True);
    }

#if UNITY_EDITOR || DEVELOPMENT_BUILD
    // 単独実行で初回を比較し、同じPlayセッションの2回目以降も記録する。
    [UnityTest, Explicit]
    public IEnumerator Trace_A_Baseline() => CompareReturn('A');

    [UnityTest, Explicit]
    public IEnumerator Trace_B_EffectOnly() => CompareReturn('B');

    [UnityTest, Explicit]
    public IEnumerator Trace_C_LoadOnly() => CompareReturn('C');

    [UnityTest, Explicit]
    public IEnumerator Trace_D_FullReturn() => CompareReturn('D');

    // Profiler記録は負荷を伴うため、既存の性能試験とは別に単独で取得する。
    [UnityTest, Explicit]
    public IEnumerator Profile_C_LoadOnly() => CompareReturn('C', true);

    [UnityTest, Explicit]
    public IEnumerator Profile_D_FullReturn() => CompareReturn('D', true);

    private IEnumerator CompareReturn(char mode, bool profile = false)
    {
        const BindingFlags flags = BindingFlags.Static | BindingFlags.NonPublic;
        Type trace = Type.GetType("BubbleReturnTrace, Assembly-CSharp", true);
        MethodInfo start = trace.GetMethod(profile ? "StartProfile" : "StartTest", flags);
        var busy = (Func<bool>)Delegate.CreateDelegate(typeof(Func<bool>),
            trace.GetProperty("Busy", flags).GetGetMethod(true));
        var priority = Application.backgroundLoadingPriority;
        int failures = 0;
        int trials = profile ? 1 : 3;
        for (int trial = 1; trial <= trials; trial++)
        {
            yield return SceneManager.LoadSceneAsync("ResultScene");
            Component result = FindManager("ResultManager");
            yield return WaitForResultReady(result);
            Assert.That(SceneManager.GetSceneByName("TitleScene").isLoaded, Is.False);
            Component overlay = FindTransition();
            Assert.That(overlay, Is.Not.Null);
            double deadline = Time.realtimeSinceStartupAsDouble + 30d;
            start.Invoke(null, new object[] { mode, result });
            if (mode == 'D') Focus(overlay);
            while (busy())
            {
                if (Time.realtimeSinceStartupAsDouble > deadline)
                    Assert.Fail("診断終了の待機時間を超えました。");
                yield return null;
            }
            Assert.That(Application.backgroundLoadingPriority, Is.EqualTo(priority));
            Assert.That(SceneManager.GetActiveScene().name,
                Is.EqualTo(mode == 'D' ? "TitleScene" : "ResultScene"));
            Assert.That(SceneManager.GetSceneByName("TitleScene").isLoaded, Is.EqualTo(mode == 'D'));
            if (profile)
            {
                Assert.IsTrue((bool)trace.GetProperty("ProfileValid", flags).GetValue(null),
                    "読み込み時刻・フレーム順・記録結果を確認してください。");
            }
            else if (!(bool)trace.GetProperty("Passed", flags).GetValue(null)) failures++;
        }
        Assert.That(failures, Is.Zero, "診断の無効または性能超過。各回のBubbleTraceを確認してください。");
    }
#endif

    // 実時間を測るため、60fps対象環境で単独実行する。描画結果自体は録画と照合する。
    [UnityTest, Explicit]
    public IEnumerator Return_FrameIntervalsAt60Hz()
    {
        yield return SceneManager.LoadSceneAsync("ResultScene");
        Component result = FindManager("ResultManager");
        yield return WaitForResultReady(result);
        MethodInfo back = result.GetType().GetMethod("BackToTitle");
        var samples = new double[8192];
        var frames = new int[samples.Length];
        int count = 0;
        int first = Time.frameCount;
        double start = Time.realtimeSinceStartupAsDouble;
        double previous = start;
        // 合否には従来どおり開始区間全体を含める。内訳の出力は測定後に行う。
        back.Invoke(result, null);
        double returned = Time.realtimeSinceStartupAsDouble;
        Assert.That(Running, Is.True);
        Focus(FindTransition());
        double prepared = Time.realtimeSinceStartupAsDouble;
        do
        {
            yield return null;
            double now = Time.realtimeSinceStartupAsDouble;
            if (now - start > 20d || count == samples.Length)
            {
                Assert.Fail("測定時間または記録枠を超過しました。");
            }
            frames[count] = Time.frameCount;
            samples[count++] = (now - previous) * 1000d;
            previous = now;
        } while (Running);
        Assert.That(SceneManager.GetActiveScene().name, Is.EqualTo("TitleScene"));
        int Boundary(string name) => (int)_type.GetProperty(name,
            BindingFlags.Static | BindingFlags.NonPublic).GetValue(null);
        int covered = Boundary("CoveredFrame");
        int present = Boundary("PresentFrame");
        int drained = Boundary("DrainEndFrame");
        int worst = 0;
        int over25 = 0;
        int over50 = 0;
        for (int i = 0; i < count; i++)
        {
            if (samples[i] > samples[worst]) worst = i;
            if (samples[i] > 25d) over25++;
            if (samples[i] >= 50d) over50++;
        }
        int from = worst == 0 ? first : frames[worst - 1];
        Debug.Log($"BubbleTransition first={first} covered={covered} present={present} " +
            $"drained={drained} worst={from}..{frames[worst]} over25={over25} atLeast50={over50}");
        Assert.That(covered >= first && present >= covered && drained >= present, Is.True);
        double invokeMs = (returned - start) * 1000d;
        double fixtureMs = (prepared - returned) * 1000d;
        Debug.Log($"BubbleStart firstMs={samples[0]:F3} invokeMs={invokeMs:F3} " +
            $"fixtureMs={fixtureMs:F3} resumeMs={samples[0] - invokeMs - fixtureMs:F3}");
        Array.Sort(samples, 0, count);
        double p99 = samples[(int)Math.Ceiling(count * 0.99d) - 1];
        double max = samples[count - 1];
        Debug.Log($"BubbleTransition frames={count} p99={p99:F3}ms max={max:F3}ms");
        Assert.That(max, Is.LessThanOrEqualTo(1000d / 30d));
        Assert.That(p99, Is.LessThanOrEqualTo(25d));
    }

    [UnityTest]
    public IEnumerator Return_ReusesOverlayAndRejectsDuplicateRequests()
    {
        PlayerPrefs.SetFloat("V3_LastSurvivalTime", 70f);
        for (int i = 1; i <= 5; i++)
        {
            PlayerPrefs.SetFloat($"V3_Rank{i}", 0f);
        }

        yield return SceneManager.LoadSceneAsync("ResultScene");
        Component result = FindManager("ResultManager");
        yield return WaitForResultReady(result);

        Assert.That(SceneManager.GetSceneByName("TitleScene").isLoaded, Is.False);
        Assert.That(HasDisplayCamera(result.gameObject.scene), Is.True);
        Assert.That(Running, Is.False);
        Component staged = FindTransition();
        Assert.That(staged, Is.Not.Null);
        Assert.That(staged.gameObject.scene, Is.EqualTo(result.gameObject.scene));
        CanvasGroup group = staged.GetComponent<CanvasGroup>();
        Assert.That(group.alpha, Is.Zero);
        Assert.That(group.blocksRaycasts, Is.False);
        Assert.That(staged.GetComponent<GraphicRaycaster>().enabled, Is.False);
        Transform stagedLayer = staged.transform.Find("Bubbles 1");
        Array stagedStates = States(stagedLayer);
        Assert.That(MotionAge(stagedLayer), Is.Zero);
        bool observed = false;
        bool hidden = false;
        void ObserveLoad(Scene scene, LoadSceneMode mode)
        {
            if (scene.name != "TitleScene")
            {
                return;
            }
            observed = true;
            hidden = mode == LoadSceneMode.Additive && !HasDisplayCamera(scene) &&
                HasDisplayCamera(result.gameObject.scene);
            foreach (GameObject root in scene.GetRootGameObjects())
            {
                foreach (AudioSource audio in root.GetComponentsInChildren<AudioSource>(true))
                {
                    hidden &= !audio.isPlaying;
                }
                foreach (EventSystem events in root.GetComponentsInChildren<EventSystem>(true))
                {
                    hidden &= !events.isActiveAndEnabled;
                }
            }
            Component pop = GameObject.Find("TittleBubbleInteraction")?.GetComponent("TitleBubblePopController");
            hidden &= pop != null && (bool)pop.GetType().GetProperty("IsTransitionInputBlocked").GetValue(pop);
        }

        UnityEngine.ThreadPriority priorityBefore = Application.backgroundLoadingPriority;
        Scene source = result.gameObject.scene;
        MethodInfo back = result.GetType().GetMethod("BackToTitle");
        back.Invoke(result, null);
        Component transition = FindTransition();
        Assert.That(transition, Is.Not.Null);
        Focus(transition);
        AssertOverlay(transition);
        Assert.That(transition.transform.Find("ScreenCover"), Is.Null);
        Component effect = transition.GetComponent("BubbleCurtainEffect");
        PropertyInfo ready = effect.GetType().GetProperty("HasCoveredMesh", Instance);
        PropertyInfo empty = effect.GetType().GetProperty("IsEmpty", Instance);
        Transform layer = transition.transform.Find("Bubbles 1");
        Array bubbleStates = States(layer);
        Assert.That(transition, Is.SameAs(staged));
        Assert.That(bubbleStates, Is.SameAs(stagedStates));
        Assert.That(group.alpha, Is.EqualTo(1f));
        Assert.That(group.blocksRaycasts, Is.True);
        Assert.That(transition.GetComponent<GraphicRaycaster>().enabled, Is.True);
        float initialAge = MotionAge(layer);
        back.Invoke(result, null);
        result.GetType().GetMethod("Retry").Invoke(result, null);
        Assert.That(FindTransition(), Is.SameAs(transition));
        Assert.That(Object.FindObjectsByType(_type).Length,
            Is.EqualTo(1));

        bool covered = false;
        bool sameBubble = false;
        bool loadedAdditively = false;
        bool sourceServicesSuspended = false;
        bool sourceCameraActiveAtTitleLoad = false;
        bool titleCameraActiveAtTitleLoad = false;
        bool displayCameraPresentThroughout = SampleDisplayCamera();

        bool SampleDisplayCamera()
        {
            return Array.Exists(Camera.allCameras, camera =>
                camera.isActiveAndEnabled && camera.targetDisplay == 0 && camera.targetTexture == null);
        }

        void OnChanged(Scene previous, Scene scene)
        {
            if (scene.name == "TitleScene" && previous == source && transition != null)
            {
                // ネストしたIEnumeratorの失敗時には外側のfinallyが走らない場合がある。
                DetachObserver();
                if (!source.IsValid() || !source.isLoaded)
                {
                    return;
                }
                covered = (bool)ready.GetValue(effect);
                loadedAdditively = previous == source && source.isLoaded;
                sourceServicesSuspended = true;
                foreach (GameObject root in source.GetRootGameObjects())
                {
                    foreach (AudioListener listener in root.GetComponentsInChildren<AudioListener>())
                    {
                        sourceServicesSuspended &= !listener.enabled;
                    }

                    foreach (BaseInputModule module in root.GetComponentsInChildren<BaseInputModule>())
                    {
                        sourceServicesSuspended &= !module.enabled;
                    }

                    foreach (EventSystem system in root.GetComponentsInChildren<EventSystem>())
                    {
                        sourceServicesSuspended &= !system.enabled;
                    }
                }

                sourceCameraActiveAtTitleLoad = HasDisplayCamera(source);
                titleCameraActiveAtTitleLoad = HasDisplayCamera(scene);
                sameBubble = layer == transition.transform.Find("Bubbles 1") &&
                    ReferenceEquals(bubbleStates, States(layer)) && FindTransition() == transition;
            }
        }

        _sceneObserver = OnChanged;
        SceneManager.activeSceneChanged += _sceneObserver;
        _loadObserver = ObserveLoad;
        SceneManager.sceneLoaded += _loadObserver;
        try
        {
            yield return WaitFor(() =>
            {
                displayCameraPresentThroughout &= SampleDisplayCamera();
                return SceneManager.GetActiveScene().name == "TitleScene";
            }, "タイトルに復帰しません。");
            Assert.That(observed && hidden, Is.True, "追加読み込み時の表示・音声・入力保留");
            Assert.That(covered, Is.True);
            Assert.That(sameBubble, Is.True);
            Assert.That(loadedAdditively, Is.True);
            Assert.That(sourceServicesSuspended, Is.True);
            Assert.That(sourceCameraActiveAtTitleLoad, Is.True,
                "タイトルが有効化される前にリザルトのカメラが停止しました。");
            Assert.That(titleCameraActiveAtTitleLoad, Is.True);
            Assert.That(HasDisplayCamera(source), Is.False,
                "タイトル有効化後もリザルトのカメラが描画しています。");
            Assert.That(source.isLoaded, Is.True, "発生停止前にリザルトが破棄されました。");
            float ageAtActivation = MotionAge(layer);
            Assert.That(ageAtActivation, Is.GreaterThan(initialAge));
            yield return null;
            displayCameraPresentThroughout &= SampleDisplayCamera();
            Assert.That(MotionAge(layer), Is.GreaterThan(ageAtActivation));
            AssertPopBlocked(true);
            SetLeftButton(true);
            Assert.That(_mouse.leftButton.isPressed, Is.True);
            Assert.That(_mouse.displayIndex.ReadValue(), Is.Zero);
            double drainDeadline = Time.realtimeSinceStartupAsDouble + 20d;
            while (!(bool)empty.GetValue(effect))
            {
                if (Time.realtimeSinceStartupAsDouble >= drainDeadline)
                {
                    Assert.Fail($"泡の退場待ちがタイムアウト。age={MotionAge(layer):R}, " +
                        $"elapsed={effect.GetType().GetField("_elapsed", Instance).GetValue(effect)}, " +
                        $"draining={effect.GetType().GetField("_draining", Instance).GetValue(effect)}");
                }
                displayCameraPresentThroughout &= SampleDisplayCamera();
                Assert.That(Running, Is.True, "泡が残っている間に入力が解除されました。");
                AssertPopBlocked(true);
                yield return null;
            }
            AssertPopBlocked(true);
            Assert.That(Running, Is.True);
            SetLeftButton(false);
            yield return WaitFor(() =>
            {
                displayCameraPresentThroughout &= SampleDisplayCamera();
                return !Running;
            }, "復帰演出が終了しません。");
            yield return null;
            Assert.That(transition == null, Is.True);
            AssertPopBlocked(false);
            Assert.That(PlayerPrefs.GetFloat("V3_Rank1"), Is.EqualTo(70f));
            yield return WaitFor(() => !source.isLoaded, "復帰後もリザルトが残っています。");
            Assert.That(displayCameraPresentThroughout, Is.True,
                "演出中にDisplay 1へ描画可能なカメラが存在しないフレームがあります。");
            Assert.That(HasDisplayCamera(SceneManager.GetActiveScene()), Is.True);
            Assert.That(Application.backgroundLoadingPriority, Is.EqualTo(priorityBefore));
        }
        finally
        {
            DetachObserver();
        }
    }

    [UnityTest]
    public IEnumerator Return_DestroyedOverlay_CompletesSceneSwapAndRestoresPriority()
    {
        PlayerPrefs.SetFloat("V3_LastSurvivalTime", 70f);
        for (int i = 1; i <= 5; i++)
        {
            PlayerPrefs.SetFloat($"V3_Rank{i}", 0f);
        }

        yield return SceneManager.LoadSceneAsync("ResultScene");
        Component result = FindManager("ResultManager");
        yield return WaitForResultReady(result);

        Scene source = result.gameObject.scene;
        UnityEngine.ThreadPriority priorityBefore = Application.backgroundLoadingPriority;
        result.GetType().GetMethod("BackToTitle").Invoke(result, null);
        Component transition = FindTransition();
        Assert.That(transition, Is.Not.Null);
        Object.Destroy(transition.gameObject);

        yield return WaitFor(() => !Running, "幕の破棄後にシーン遷移が完了しません。");
        Assert.That(SceneManager.GetActiveScene().name, Is.EqualTo("TitleScene"));
        yield return WaitFor(() => !source.isLoaded, "幕の破棄後もリザルトが残っています。");
        Assert.That(Application.backgroundLoadingPriority, Is.EqualTo(priorityBefore));
        AssertPopBlocked(false);
    }

    [UnityTest]
    public IEnumerator Intro_DisabledOverlay_StopsAndReleasesInput()
    {
        yield return SceneManager.LoadSceneAsync("TitleScene");
        Component transition = FindTransition();
        Assert.That(transition, Is.Not.Null);
        ((Behaviour)transition).enabled = false;
        Assert.That(Running, Is.False);
        Assert.That(transition.GetComponent<GraphicRaycaster>().enabled, Is.False);
        AssertPopBlocked(false);
        yield return null;
        yield return null;
        Assert.That(transition == null, Is.True);
    }

    [UnityTest]
    public IEnumerator Intro_DestroyedOverlay_ReleasesInput()
    {
        yield return SceneManager.LoadSceneAsync("TitleScene");
        Component transition = FindTransition();
        Assert.That(transition, Is.Not.Null);
        Object.Destroy(transition.gameObject);
        yield return null;
        yield return null;
        Assert.That(Running, Is.False);
        AssertPopBlocked(false);
    }

    [UnityTest]
    public IEnumerator Intro_PlaysOnlyOnFirstTitleEntry()
    {
        yield return SceneManager.LoadSceneAsync("TitleScene");
        Component transition = FindTransition();
        Assert.That(transition, Is.Not.Null);
        Focus(transition);
        yield return WaitFor(() => !Running, "初回演出が終了しません。");

        yield return SceneManager.LoadSceneAsync("TitleScene");
        Assert.That(Running, Is.False);
        Assert.That(FindTransition() == null, Is.True);
        AssertPopBlocked(false);
    }

    [UnityTest]
    public IEnumerator Return_NullOwner_DoesNotStartLoad()
    {
        yield return SceneManager.LoadSceneAsync("TitleScene");
        Focus(FindTransition());
        yield return WaitFor(() => !Running, "初回演出が終了しません。");
        object started = _type.GetMethod("TryReturnToTitle").Invoke(null,
            new object[] { null, null, null, null });
        Assert.That(started, Is.False);
        Assert.That(Running, Is.False);
    }

    [UnityTest]
    public IEnumerator StartGame_PlaysDiveOnlyOnAcceptedInput()
    {
        yield return SceneManager.LoadSceneAsync("TitleScene");
        Focus(FindTransition());
        Component title = FindManager("TitleManager");
        title.GetType().GetMethod("StartGame").Invoke(title, null);
        Assert.That(DiveSound(title).isPlaying, Is.False, "登場演出中に潜水音が鳴りました。");
        yield return WaitFor(() => !Running, "初回演出が終了しません。");
        yield return CheckDivePlayback(title, "StartGame");
    }

    private static AudioSource DiveSound(Component manager)
    {
        var dive = (Component)manager.GetType().GetField("_diveTransition", Instance).GetValue(manager);
        return (AudioSource)dive.GetType().GetField("_diveSE", Instance).GetValue(dive);
    }

    private static IEnumerator CheckDivePlayback(Component manager, string method)
    {
        AudioSource source = DiveSound(manager);
        MethodInfo start = manager.GetType().GetMethod(method);
        start.Invoke(manager, null);
        bool started = source.isPlaying;

        // 再生をいったん止め、拒否された連打で再開しないことを確認する。
        source.Stop();
        start.Invoke(manager, null);
        start.Invoke(manager, null);
        bool restarted = source.isPlaying;

        yield return WaitFor(() => SceneManager.GetActiveScene().name == "MainScene",
            $"{method} からの遷移に失敗しました。");
        yield return WaitFor(() => !(bool)Type.GetType("DiveSceneTransition, Assembly-CSharp", true)
            .GetProperty("IsTransitioning").GetValue(null), "ダイブ演出が完了しません。");
        Assert.That(started, Is.True, "潜水音が再生されませんでした。");
        Assert.That(restarted, Is.False, "連打で潜水音が再生されました。");
    }

    [UnityTest]
    public IEnumerator Retry_WithoutTitleLoad_UnloadsResult()
    {
        yield return SceneManager.LoadSceneAsync("ResultScene");
        Component result = FindManager("ResultManager");
        result.GetType().GetMethod("Retry").Invoke(result, null);
        Assert.That(DiveSound(result).isPlaying, Is.False, "リトライの受付前に潜水音が鳴りました。");
        yield return WaitForResultReady(result);
        Assert.That(SceneManager.GetSceneByName("TitleScene").isLoaded, Is.False);
        Component staged = FindTransition();
        Assert.That(staged, Is.Not.Null);
        yield return CheckDivePlayback(result, "Retry");
        Assert.That(SceneManager.GetSceneByName("TitleScene").isLoaded, Is.False);
        Assert.That(SceneManager.GetSceneByName("ResultScene").isLoaded, Is.False);
        Assert.That(Running, Is.False);
        Assert.That(staged == null, Is.True, "未使用の幕がリトライ後も残っています。");
    }

    [UnityTest]
    public IEnumerator PreparedReturn_UsesButtonPositionAtClick()
    {
        yield return SceneManager.LoadSceneAsync("ResultScene");
        Component result = FindManager("ResultManager");
        yield return WaitForResultReady(result);
        Component staged = FindTransition();
        Transform layer = staged.transform.Find("Bubbles 1");
        Array states = States(layer);
        var button = (Button)result.GetType().GetField("_backToTitleButton", Instance).GetValue(result);
        var rect = (RectTransform)button.transform;
        var origin = result.GetType().GetProperty("ReturnOrigin", Instance);
        Vector2 previous = (Vector2)origin.GetValue(result);
        rect.anchoredPosition += new Vector2(previous.x > 0.5f ? -80f : 80f, 0f);
        Vector2 expected = (Vector2)origin.GetValue(result);
        Assert.That(expected, Is.Not.EqualTo(previous));
        result.GetType().GetMethod("BackToTitle").Invoke(result, null);
        Focus(staged);
        Assert.That(States(layer), Is.SameAs(states));
        object first = states.GetValue(0);
        Assert.That((float)first.GetType().GetField("X", Instance).GetValue(first),
            Is.EqualTo(expected.x).Within(0.0001f));
        yield return WaitFor(() => !Running, "ボタン移動後の復帰が完了しません。");
    }

    [UnityTest]
    public IEnumerator PreparedReturn_DisablingOwnerDiscardsOverlay()
    {
        yield return SceneManager.LoadSceneAsync("ResultScene");
        Component result = FindManager("ResultManager");
        yield return WaitForResultReady(result);
        Component staged = FindTransition();
        Assert.That(staged, Is.Not.Null);
        ((Behaviour)result).enabled = false;
        yield return null;
        Assert.That(staged == null, Is.True);
        Assert.That(Running, Is.False);
        Assert.That(SceneManager.GetSceneByName("TitleScene").isLoaded, Is.False);
    }

    [UnityTest]
    public IEnumerator PreparedReturn_DestroyedBeforeClickCreatesReplacement()
    {
        yield return SceneManager.LoadSceneAsync("ResultScene");
        Component result = FindManager("ResultManager");
        yield return WaitForResultReady(result);
        Component staged = FindTransition();
        Assert.That(staged, Is.Not.Null);
        Object.Destroy(staged.gameObject);
        yield return null;
        Assert.That(staged == null, Is.True);
        result.GetType().GetMethod("BackToTitle").Invoke(result, null);
        Assert.That(Running, Is.True);
        Component replacement = FindTransition();
        AssertOverlay(replacement);
        Focus(replacement);
        yield return WaitFor(() => !Running, "再作成後の復帰が完了しません。");
        Assert.That(SceneManager.GetActiveScene().name, Is.EqualTo("TitleScene"));
    }

    private Component FindTransition() =>
        (Component)Object.FindFirstObjectByType(_type);

    private static Component FindManager(string name) =>
        (Component)Object.FindFirstObjectByType(Type.GetType(name + ", Assembly-CSharp", true));

    private static void Focus(Component component) =>
        component.GetType().GetMethod("OnApplicationFocus", Instance)
            .Invoke(component, new object[] { true });

    private static Image Cover(Component transition) =>
        transition.transform.Find("ScreenCover").GetComponent<Image>();

    private static void AssertPopBlocked(bool expected)
    {
        Component pop = GameObject.Find("TittleBubbleInteraction")
            .GetComponent("TitleBubblePopController");
        Assert.That(pop.GetType().GetProperty("IsTransitionInputBlocked").GetValue(pop),
            Is.EqualTo(expected));
    }

    private static void AssertOverlay(Component transition)
    {
        Canvas canvas = transition.GetComponent<Canvas>();
        Assert.That(canvas.renderMode, Is.EqualTo(RenderMode.ScreenSpaceOverlay));
        Assert.That(canvas.sortingOrder, Is.GreaterThan(1000));
        Assert.That(transition.transform.Find("InputBlocker").GetComponent<Image>()
            .raycastTarget, Is.True);
        Transform curtain = transition.transform.Find("WaterFlow");
        Graphic cover = curtain != null ? curtain.GetComponent<Graphic>() : Cover(transition);
        Assert.That(cover.raycastTarget, Is.False);

        for (int i = 1; i <= 3; i++)
        {
            Transform layer = transition.transform.Find($"Bubbles {i}");
            Graphic graphic = layer.GetComponent<Graphic>();
            Assert.That(graphic.mainTexture.filterMode, Is.EqualTo(FilterMode.Point));
            Assert.That(graphic.raycastTarget, Is.False);
        }
    }

    private static void AssertTopRaycastIsInputBlocker(Component transition)
    {
        Canvas.ForceUpdateCanvases();
        var pointer = new PointerEventData(EventSystem.current)
        {
            position = new Vector2(Screen.width * 0.5f, Screen.height * 0.5f)
        };
        var hits = new List<RaycastResult>();
        EventSystem.current.RaycastAll(pointer, hits);
        Assert.That(hits, Is.Not.Empty);
        Assert.That(hits[0].gameObject, Is.EqualTo(transition.transform.Find("InputBlocker").gameObject));
    }

    private static Array States(Transform layer)
    {
        Graphic graphic = layer.GetComponent<Graphic>();
        return (Array)graphic.GetType().GetField("_bubbles", Instance).GetValue(graphic);
    }

    private static float MotionAge(Transform layer)
    {
        Graphic graphic = layer.GetComponent<Graphic>();
        return (float)graphic.GetType().GetField("_age", Instance).GetValue(graphic);
    }

    private static bool HasDisplayCamera(Scene scene)
    {
        if (!scene.isLoaded)
        {
            return false;
        }

        foreach (GameObject root in scene.GetRootGameObjects())
        {
            if (Array.Exists(root.GetComponentsInChildren<Camera>(), camera =>
                camera.isActiveAndEnabled && camera.targetDisplay == 0 && camera.targetTexture == null))
            {
                return true;
            }
        }

        return false;
    }

    private IEnumerator WaitForResultReady(Component result)
    {
        double deadline = Time.realtimeSinceStartupAsDouble + 20d;
        Assert.That(result, Is.Not.Null);
        Type type = result.GetType();
        FieldInfo state = type.GetField("_state", Instance);
        FieldInfo focus = type.GetField("_hasApplicationFocus", Instance);
        FieldInfo last = type.GetField("_lastInputTime", Instance);
        FieldInfo quiet = type.GetField("_inputQuietDuration", Instance);

        // ロード直後の初期化を1フレーム待ち、テスト用入力の前提を一度だけ設定する。
        yield return null;
        Assert.That(_mouse != null && _mouse.added, Is.True, "仮想マウスが未接続です。");
        _mouse.MakeCurrent();
        Focus(result);

        bool restoredFocus = false;
        string history = "";
        string previous = null;
        while (true)
        {
            if (result == null)
            {
                Assert.Fail($"Ready待機中にResultManagerが破棄されました。history={history}");
            }
            string current = state.GetValue(result).ToString();
            // 外部のフォーカス喪失時のみ復帰通知を一度送り、通常の静止時間を待つ。
            if (!restoredFocus && current == "WaitingForInputRelease" &&
                !Application.isFocused && !(bool)focus.GetValue(result))
            {
                restoredFocus = true;
                Debug.Log("BubbleReady: restoring fixture focus once");
                Focus(result);
            }
            if (previous != current)
            {
                history += $" {current}@{Time.frameCount}";
                previous = current;
            }
            if (current == "Ready")
            {
                yield break;
            }
            if (Time.realtimeSinceStartupAsDouble >= deadline)
            {
                Mouse mouse = Mouse.current;
                var button = mouse?.leftButton;
                Assert.Fail($"ResultReady timeout history={history} scene={result.gameObject.scene.name} " +
                    $"active={((Behaviour)result).isActiveAndEnabled} focus={focus.GetValue(result)} " +
                    $"appFocus={Application.isFocused} mouse={mouse?.deviceId} expected={_mouse.deviceId} " +
                    $"added={_mouse.added} held={button?.isPressed} down={button?.wasPressedThisFrame} " +
                    $"up={button?.wasReleasedThisFrame} quiet={Time.unscaledTimeAsDouble - (double)last.GetValue(result):F3} " +
                    $"required={quiet.GetValue(result)} scale={Time.timeScale} running={Running}");
            }
            yield return null;
        }
    }

    private static IEnumerator WaitFor(Func<bool> condition, string message)
    {
        double deadline = Time.realtimeSinceStartupAsDouble + 20d;
        while (!condition())
        {
            Assert.That(Time.realtimeSinceStartupAsDouble, Is.LessThan(deadline), message);
            yield return null;
        }
    }
}
