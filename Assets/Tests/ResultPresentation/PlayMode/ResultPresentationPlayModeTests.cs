/*
 * ResultPresentationPlayModeTests.cs
 *
 * 【テスト対象】
 * ResultScene
 * ResultManager
 * ResultSceneEntrance
 * EventSystem / InputSystemUIInputModule
 *
 * 【目的】
 * リザルト画面の段階的な表示およびスキップ機能が
 * ランキング入りの有無に応じて正しく動作することを検証する。
 * また、長押しや連続クリックによる意図しないボタン操作を防止し、
 * 非同期処理および状態管理の安定性を確認する。
 *
 * 【主なテスト内容】
 * - ランクイン表示と祝福音の同時性・回数、音源欠落時の進行
 * - 生存時間・ランキング・ボタンの表示順序
 * - ランキング表示前および表示後のスキップ
 * - ランキング1～5位でのスキップ禁止
 * - ランキングとゲームクリア判定の独立性
 * - ランキングの境界値および同点時の動作
 * - 日本語見出しと数値の同時表示
 * - ランキングの桁揃え・改行・見出しの中央位置
 * - 空のランキングに対する処理
 * - 新記録ハイライト終了時の透明度の復元
 * - 長押しおよび連続クリック中の入力ロック
 * - 同一フレーム内のマウスの押下および解放
 * - 無操作時間の再計測および入力ロック解除
 * - InputBlockerによるUI入力の遮断
 * - 入力ロック解除後の新規クリック受付
 * - 公開メソッドの直接呼び出しによる遷移の抑止
 * - 表示演出の多重起動防止
 * - Time.timeScaleの変更に対する動作
 * - フォーカス変化時の入力ロック
 * - マウス切断および再接続時の動作
 * - コンポーネントの無効化および破棄
 * - シーン再読み込み時の状態初期化
 *
 * 【テスト方式】
 * Play Mode / NUnit / UnityTest
 * Input SystemのInputTestFixtureによる仮想マウス操作
 *
 * ※実際のResultSceneを読み込んで検証する。
 * ※Assembly-CSharp内のクラスおよびprivateメンバーには
 *   リフレクションを利用してアクセスする。
 * ※UI入力には実際のInputSystemUIInputModuleを使用する。
 * ※テスト終了時にPlayerPrefs、入力状態および
 *   Time.timeScaleを復元する。
 */

using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;

using Object = UnityEngine.Object;

public sealed partial class ResultPresentationPlayModeTests
{
#if UNITY_EDITOR
    private AudioClip _testRankingClip;
    private RankingDisplayProbe _displayProbe;
    private int _requestCount;
    private int _requestFrame;
    private bool _correctRequest;
    private string _audioCondition;

    // Awakeで順位を確定した後、Startで入場演出が始まる前に観測を開始する。
    private void ObserveRankingAudio(Scene scene, LoadSceneMode mode)
    {
        if (scene.name != SceneName)
            return;

        var type = Type.GetType("ResultManager, Assembly-CSharp");
        foreach (var root in scene.GetRootGameObjects())
        {
            var manager = root.GetComponentInChildren(type, true);
            if (manager == null)
                continue;

            _resultManager = manager;
            var panel = GetField<GameObject>("_rankingPanel");
            _displayProbe = panel.AddComponent<RankingDisplayProbe>();
            var text = GetField<TMP_Text>("_rankingText");
            var source = GetField<AudioSource>("_rankingEntrySource");
            var bgm = GetField<AudioSource>("_bgm");
            var clip = _testRankingClip;
            if (_audioCondition == "local")
                clip = GetField<AudioClip>("_rankingEntryClip");
            else
                type.GetField("_rankingEntryClip", MemberFlags).SetValue(manager,
                    _audioCondition == "missingClip" ? null : clip);
            if (_audioCondition == "missingSource")
                type.GetField("_rankingEntrySource", MemberFlags).SetValue(manager, null);
            if (_audioCondition == "disabled")
                source.enabled = false;

            Action<AudioSource, AudioClip> observe = (actual, sound) =>
            {
                _requestCount++;
                _requestFrame = Time.frameCount;
                _correctRequest = actual == source && actual != bgm && sound == clip &&
                    text.gameObject.activeInHierarchy && text.text.Contains("ランクイン！");
            };
            type.GetField("RankingEntryRequested", MemberFlags).SetValue(manager, observe);
            return;
        }
    }

    private IEnumerator LoadWithRankingAudio(float score, float[] ranks, string condition = "")
    {
        _requestCount = 0;
        _requestFrame = -1;
        _correctRequest = false;
        _displayProbe = null;
        _audioCondition = condition;
        if (_testRankingClip == null)
            _testRankingClip = AudioClip.Create("TestRanking", 11200, 1, 8000, false);

        SceneManager.sceneLoaded += ObserveRankingAudio;
        try
        {
            yield return LoadResultScene(score, ranks);
        }
        finally
        {
            SceneManager.sceneLoaded -= ObserveRankingAudio;
        }

        Assert.That(_displayProbe, Is.Not.Null);
        Assert.That(_displayProbe.FirstFrame, Is.EqualTo(-1));
        Assert.That(_requestCount, Is.Zero);
    }

    [UnityTest, Category("LocalAudio")]
    public IEnumerator RankingSound_LocalClip_IsLoadedOnlyForNewRank()
    {
        var expected = Resources.Load<AudioClip>("RankingEntry");
        if (expected == null)
            Assert.Ignore("実音源を配置し、公開前に再実行してください。");

        yield return LoadWithRankingAudio(0f, new float[RankingCount], "local");
        Assert.That(GetField<AudioClip>("_rankingEntryClip"), Is.Null);
        yield return WaitForReady();
        Assert.That(_requestCount, Is.Zero);

        yield return LoadWithRankingAudio(1f, new float[RankingCount], "local");
        Assert.That(GetField<AudioClip>("_rankingEntryClip"), Is.SameAs(expected));
        yield return WaitForReady();
        Assert.That(_requestCount, Is.EqualTo(1));
        Assert.That(_correctRequest, Is.True);
    }

    [UnityTest]
    public IEnumerator RankingSound_RapidClicksDuringHighlight_DoNotRepeat()
    {
        yield return LoadWithRankingAudio(1f, new float[RankingCount]);
        yield return WaitUntilCondition(() => _displayProbe.FirstFrame >= 0,
            "ランキングが表示されませんでした。");
        Assert.That(_requestCount, Is.EqualTo(1));
        for (int i = 0; i < 3; i++)
        {
            InvokeMethod("BeginResultPresentation");
            yield return Click(GetCanvasCenter());
        }
        yield return WaitForReady();
        Assert.That(_requestCount, Is.EqualTo(1));
    }

    [UnityTest]
    public IEnumerator RankingSound_WhilePaused_StopsOnDisable()
    {
        Time.timeScale = 0f;
        yield return LoadWithRankingAudio(30f, new float[RankingCount]);
        yield return WaitUntilCondition(() => _requestCount > 0, "祝福音の要求がありません。");
        var source = GetField<AudioSource>("_rankingEntrySource");
        ((Behaviour)_resultManager).enabled = false;
        yield return null;
        Assert.That(source.isPlaying, Is.False);
        Assert.That(_requestCount, Is.EqualTo(1));
        Assert.That(GetState(), Is.EqualTo(StoppedState));
    }

    // 同点は既存記録の後に挿入し、5位同点は圏外。
    private static readonly Dictionary<int, int> AudioRanks = new Dictionary<int, int>
    {
        { 12000, 0 }, { 10000, 1 }, { 8000, 2 }, { 6000, 3 }, { 5999, 3 },
        { 2001, 4 }, { 2000, -1 }, { 1999, -1 }, { 0, -1 }
    };

    private static IEnumerable<int> AudioScores => AudioRanks.Keys;

    [UnityTest]
    public IEnumerator RankingSound_MatchesFirstDisplay(
        [ValueSource(nameof(AudioScores))] int score)
    {
        int index = AudioRanks[score];
        yield return LoadWithRankingAudio(score / 100f, new[] { 100f, 80f, 60f, 40f, 20f });
        Assert.That(GetField<int>("_newRankIndex"), Is.EqualTo(index));
        var bgm = GetField<AudioSource>("_bgm");
        var music = bgm.clip;
        float volume = bgm.volume;
        InvokeMethod("BeginResultPresentation");
        // 5位同点ではスキップせず、通常進行でも無音であることを確認する。
        if (score != 2000)
            yield return Click(GetCanvasCenter());
        yield return WaitForReady();
        Assert.That(_displayProbe.FirstFrame, Is.GreaterThanOrEqualTo(0));
        Assert.That(_requestCount, Is.EqualTo(index < 0 ? 0 : 1));
        if (index >= 0)
        {
            Assert.That(_correctRequest, Is.True);
            Assert.That(_requestFrame, Is.EqualTo(_displayProbe.FirstFrame));
        }

        Assert.That(bgm.clip, Is.SameAs(music));
        Assert.That(bgm.volume, Is.EqualTo(volume));
        Assert.That(bgm.loop, Is.True);
        AssertInputUnlocked();
    }

    private static readonly string[] MissingAudio = { "missingClip", "missingSource", "disabled" };

    [UnityTest]
    public IEnumerator RankingSound_Unavailable_PreservesPresentation(
        [ValueSource(nameof(MissingAudio))] string condition)
    {
        yield return LoadWithRankingAudio(10f, new float[RankingCount], condition);
        yield return WaitForReady();
        Assert.That(_requestCount, Is.Zero);
        Assert.That(_rankingText.text, Does.Contain("ランクイン！"));
        Assert.That(_rankingText.alpha, Is.EqualTo(1f));
        AssertInputUnlocked();
    }

    [UnityTest]
    public IEnumerator RankingSound_ReloadAndFocus_DoNotReplay()
    {
        foreach (float score in new[] { 10f, 60f, 80f, 90f })
        {
            float[] ranks = score == 60f ? new[] { 90f, 80f, 70f, 60f, 60f } : new float[RankingCount];
            yield return LoadWithRankingAudio(score, ranks);
            yield return WaitForReady();
            InvokeMethod("OnApplicationFocus", false);
            InvokeMethod("OnApplicationFocus", true);
            yield return WaitForReady();
            Assert.That(_requestCount, Is.EqualTo(score == 60f ? 0 : 1));
        }
    }

    [UnityTest]
    public IEnumerator RankingSound_DisabledBeforeDisplay_DoesNotPlay()
    {
        yield return LoadWithRankingAudio(10f, new float[RankingCount]);
        ((Behaviour)_resultManager).enabled = false;
        yield return null;
        Assert.That(GetState(), Is.EqualTo(StoppedState));
        Assert.That(_requestCount, Is.Zero);
        Assert.That(_displayProbe.FirstFrame, Is.EqualTo(-1));
    }
#endif

    private const string SceneName = "ResultScene";
    private const string SurvivalTimeKey = "V4_LastSurvivalTime";

    private const string PresentingState = "Presenting";
    private const string WaitingState = "WaitingForInputRelease";
    private const string ReadyState = "Ready";
    private const string StoppedState = "Stopped";

    private const int RankingCount = 5;
    private const int NoRankIndex = -1;

    private const float TimeoutSeconds = 20f;
    private const float SkipTimeoutSeconds = 0.75f;

    private const BindingFlags MemberFlags =
        BindingFlags.Instance |
        BindingFlags.Public |
        BindingFlags.NonPublic;

    private static readonly float[] DefaultRanking =
    {
        150f,
        120f,
        90f,
        60f,
        40f
    };

    private static readonly float[] RankedTimes =
    {
        160f,
        130f,
        100f,
        70f,
        50f
    };

    private static readonly float[] TimeScales =
    {
        0f,
        0.5f,
        2f
    };

    private readonly InputTestFixture _inputFixture =
        new InputTestFixture();

    private readonly Dictionary<string, int> _savedValues =
        new Dictionary<string, int>();

    private readonly HashSet<string> _missingKeys =
        new HashSet<string>();

    private Component _resultManager;

    private TMP_Text _survivalTimeText;
    private TMP_Text _rankingText;

    private Button _retryButton;
    private Button _backToTitleButton;
    private Image _inputBlocker;

    private Mouse _mouse;

    private float _originalTimeScale;
    private bool _isInputFixtureInitialized;

    // ----------------------------------------
    // テスト環境の初期化・復元
    // ----------------------------------------

    [SetUp]
    public void SetUp()
    {
        _savedValues.Clear();
        _missingKeys.Clear();

        _originalTimeScale = Time.timeScale;
        Time.timeScale = 1f;

        BackupKey(SurvivalTimeKey);

        for (int i = 1; i <= RankingCount; i++)
        {
            BackupKey($"V4_Rank{i}");
        }

        // 実際の入力デバイスから分離された入力環境を構成する。
        _inputFixture.Setup();
        _isInputFixtureInitialized = true;

        _mouse = InputSystem.AddDevice<Mouse>();

        Assert.That(_mouse, Is.Not.Null);

        Assert.That(
            Mouse.current,
            Is.SameAs(_mouse),
            "仮想マウスが現在の入力デバイスになっていません。");

        Assert.That(
            _mouse.leftButton.isPressed,
            Is.False);
    }

    [UnityTearDown]
    public IEnumerator TearDown()
    {
        try
        {
            // 非同期処理を終了させてから入力環境を復元する。
            Scene resultScene =
                SceneManager.GetSceneByName(SceneName);

            if (resultScene.IsValid() &&
                resultScene.isLoaded)
            {
                if (SceneManager.sceneCount == 1)
                {
                    Scene cleanupScene = SceneManager.CreateScene(
                        $"ResultPresentationCleanup_{Guid.NewGuid():N}");

                    SceneManager.SetActiveScene(cleanupScene);
                }

                // 解放開始後に ShowResultButtons が遷移オブジェクトを作らないよう、
                // ResultManager.OnDisable で先に表示処理をキャンセルする。
                if (_resultManager != null && _resultManager.gameObject.scene == resultScene)
                    ((Behaviour)_resultManager).enabled = false;

                AsyncOperation operation =
                    SceneManager.UnloadSceneAsync(resultScene);

                if (operation != null)
                {
                    yield return operation;
                }
            }

            // キャンセルされた非同期処理の終了機会を確保する。
            yield return null;
        }
        finally
        {
#if UNITY_EDITOR
            SceneManager.sceneLoaded -= ObserveRankingAudio;
            if (_testRankingClip != null)
                Object.Destroy(_testRankingClip);
#endif
            RestorePlayerPrefs();

            Time.timeScale = _originalTimeScale;

            if (_isInputFixtureInitialized)
            {
                _inputFixture.TearDown();
                _isInputFixtureInitialized = false;
            }

            _mouse = null;
        }
    }

    // ----------------------------------------
    // 基本的な表示順序
    // ----------------------------------------

    [UnityTest]
    public IEnumerator UnrankedResult_ShowsUIInOrder()
    {
        yield return LoadResultScene(30f);

        Assert.That(
            GetField<int>("_newRankIndex"),
            Is.EqualTo(NoRankIndex));

        Assert.That(
            _survivalTimeText.gameObject.activeInHierarchy,
            Is.True);

        Assert.That(
            _survivalTimeText.text,
            Is.EqualTo($"{30f:F2}秒"));

        Assert.That(
            _rankingText.gameObject.activeInHierarchy,
            Is.False);

        Assert.That(GetPresentationLabel(_survivalTimeText, "SurvivalTimeLabel")
            .gameObject.activeInHierarchy, Is.True);
        Assert.That(GetPresentationLabel(_rankingText, "RankingLabel")
            .gameObject.activeInHierarchy, Is.False);

        AssertButtonsHidden();
        AssertInputLocked();

        yield return WaitUntilCondition(
            () => _rankingText.gameObject.activeInHierarchy,
            "ランキングが表示されませんでした。");

        Assert.That(
            _survivalTimeText.gameObject.activeInHierarchy,
            Is.True);

        TMP_Text rankingLabel = GetPresentationLabel(_rankingText, "RankingLabel");
        Assert.That(rankingLabel.text, Is.EqualTo("ランキング"));
        Assert.That(rankingLabel.gameObject.activeInHierarchy, Is.True);

        AssertButtonsHidden();
        AssertInputLocked();

        yield return WaitUntilCondition(
            AreButtonsVisible,
            "ボタンが表示されませんでした。");

        AssertInputLocked();

        yield return WaitForReady();

        AssertInputUnlocked();
    }

    [UnityTest]
    public IEnumerator CompletedPresentation_PreservesUI()
    {
        yield return LoadResultScene(30f);
        yield return Click(GetCanvasCenter());
        yield return WaitForReady();

        string survivalText = _survivalTimeText.text;
        string rankingText = _rankingText.text;

        yield return WaitForRealtime(0.5f);

        Assert.That(
            _survivalTimeText.text,
            Is.EqualTo(survivalText));

        Assert.That(
            _rankingText.text,
            Is.EqualTo(rankingText));

        Assert.That(
            _rankingText.alpha,
            Is.EqualTo(1f).Within(0.001f));

        AssertInputUnlocked();
    }

    // ----------------------------------------
    // スキップ機能
    // ----------------------------------------

    [UnityTest]
    public IEnumerator ClickBeforeRanking_SkipsRemainingDelays()
    {
        yield return LoadResultScene(30f);

        Assert.That(
            _rankingText.gameObject.activeInHierarchy,
            Is.False);

        AssertButtonsHidden();

        yield return Click(GetCanvasCenter());

        yield return WaitForSkippedPresentation();

        Assert.That(
            _rankingText.gameObject.activeInHierarchy,
            Is.True);

        Assert.That(
            GetField<bool>("_isSkipRequested"),
            Is.True);

        yield return WaitForReady();

        AssertInputUnlocked();
    }

    [UnityTest]
    public IEnumerator ClickAfterRanking_SkipsButtonDelay()
    {
        yield return LoadResultScene(30f);

        yield return WaitUntilCondition(
            () => _rankingText.gameObject.activeInHierarchy,
            "ランキングが表示されませんでした。");

        AssertButtonsHidden();

        yield return Click(GetCanvasCenter());

        yield return WaitForSkippedPresentation();

        Assert.That(
            GetField<bool>("_isSkipRequested"),
            Is.True);

        yield return WaitForReady();

        AssertInputUnlocked();
    }

    [UnityTest]
    public IEnumerator ClearWithoutRanking_CanBeSkipped()
    {
        float[] ranking =
        {
            180f,
            150f,
            120f,
            100f,
            80f
        };

        yield return LoadResultScene(65f, ranking);

        Assert.That(
            GetField<int>("_newRankIndex"),
            Is.EqualTo(NoRankIndex));

        GameObject clearBackground =
            GetField<GameObject>(
                "_gameClearBackgroundRoot");

        Assert.That(
            clearBackground.activeInHierarchy,
            Is.True);

        yield return Click(GetCanvasCenter());

        yield return WaitForSkippedPresentation();
        yield return WaitForReady();

        AssertInputUnlocked();
    }

    [UnityTest]
    public IEnumerator EqualToFifthPlace_CanBeSkipped()
    {
        yield return LoadResultScene(40f);

        Assert.That(
            GetField<int>("_newRankIndex"),
            Is.EqualTo(NoRankIndex));

        AssertRanking(DefaultRanking);

        yield return Click(GetCanvasCenter());

        yield return WaitForSkippedPresentation();
        yield return WaitForReady();

        AssertInputUnlocked();
    }

    // ----------------------------------------
    // ランキング入り時の表示演出
    // ----------------------------------------

    [UnityTest]
    public IEnumerator RankedResult_CannotBeSkipped(
        [ValueSource(nameof(RankedTimes))]
        float survivalTime)
    {
        yield return LoadResultScene(survivalTime);

        int expectedIndex =
            Array.IndexOf(RankedTimes, survivalTime);

        Assert.That(
            GetField<int>("_newRankIndex"),
            Is.EqualTo(expectedIndex));

        yield return Click(GetCanvasCenter());

        Assert.That(
            GetField<bool>("_isSkipRequested"),
            Is.False);

        AssertButtonsHidden();

        yield return WaitUntilCondition(
            () => _rankingText.gameObject.activeInHierarchy,
            "ランキングが表示されませんでした。");

        // 表示直後は文字メッシュが未生成の場合があるため、先に更新する。
        AssertRankingLayout(expectedIndex);

        Assert.That(
            _rankingText.GetParsedText(),
            Does.Contain($"{survivalTime:F2}秒 ランクイン！"));

        yield return Click(GetCanvasCenter());

        Assert.That(
            GetField<bool>("_isSkipRequested"),
            Is.False);

        AssertButtonsHidden();

        yield return WaitForReady();

        Assert.That(
            _rankingText.alpha,
            Is.EqualTo(1f).Within(0.001f));

        AssertInputUnlocked();
    }

    [UnityTest]
    public IEnumerator EqualToHigherRank_InsertsBelowAndCannotBeSkipped()
    {
        yield return LoadResultScene(120f);

        Assert.That(
            GetField<int>("_newRankIndex"),
            Is.EqualTo(2));

        float[] expectedRanking =
        {
            150f,
            120f,
            120f,
            90f,
            60f
        };

        AssertRanking(expectedRanking);

        yield return Click(GetCanvasCenter());

        Assert.That(
            GetField<bool>("_isSkipRequested"),
            Is.False);

        AssertButtonsHidden();

        yield return WaitForReady();

        AssertInputUnlocked();
    }

    [UnityTest]
    public IEnumerator EmptyRanking_PositiveScoreCannotBeSkipped()
    {
        float[] emptyRanking =
            new float[RankingCount];

        yield return LoadResultScene(
            1f,
            emptyRanking);

        Assert.That(
            GetField<int>("_newRankIndex"),
            Is.EqualTo(0));

        yield return Click(GetCanvasCenter());

        Assert.That(
            GetField<bool>("_isSkipRequested"),
            Is.False);

        AssertButtonsHidden();

        yield return WaitForReady();

        AssertInputUnlocked();
    }

    [UnityTest]
    public IEnumerator EmptyRanking_ZeroScoreCanBeSkipped()
    {
        float[] emptyRanking =
            new float[RankingCount];

        yield return LoadResultScene(
            0f,
            emptyRanking);

        Assert.That(
            GetField<int>("_newRankIndex"),
            Is.EqualTo(NoRankIndex));

        AssertRanking(emptyRanking);

        yield return Click(GetCanvasCenter());

        yield return WaitForSkippedPresentation();
        yield return WaitForReady();
        string[] rows = _rankingText.GetParsedText().TrimEnd().Split('\n');
        Assert.That(rows.Length, Is.EqualTo(RankingCount));
        for (int i = 0; i < rows.Length; i++)
            Assert.That(rows[i].Split(':')[1].Trim(), Is.EqualTo("ー"));

        AssertInputUnlocked();
    }

    // ----------------------------------------
    // 長押し・連続クリック
    // ----------------------------------------

    [UnityTest]
    public IEnumerator HeldMouseButton_KeepsInputLocked()
    {
        yield return LoadResultScene(30f);

        yield return PressMouse(GetCanvasCenter());

        yield return WaitForSkippedPresentation();

        float quietDuration =
            GetField<float>("_inputQuietDuration");

        yield return WaitForRealtime(
            quietDuration + 0.1f);

        AssertInputLocked();

        yield return ReleaseMouse();

        yield return WaitForReady();

        AssertInputUnlocked();
    }

    [UnityTest]
    public IEnumerator RapidClicks_KeepButtonsLocked()
    {
        yield return VerifyRapidClicks(
            useTitleButton: false,
            waitForRanking: false);
    }

    [UnityTest]
    public IEnumerator RapidClicksOnTitleButton_KeepButtonsLocked()
    {
        yield return VerifyRapidClicks(
            useTitleButton: true,
            waitForRanking: false);
    }

    [UnityTest]
    public IEnumerator RapidClicksAfterRanking_KeepInputLocked()
    {
        yield return VerifyRapidClicks(
            useTitleButton: true,
            waitForRanking: true);
    }

    [UnityTest]
    public IEnumerator RankedResult_HeldInputPreventsUnlock()
    {
        yield return LoadResultScene(160f);

        yield return PressMouse(GetCanvasCenter());

        yield return WaitUntilCondition(
            AreButtonsVisible,
            "ランキング入り時にボタンが表示されませんでした。");

        Assert.That(
            GetField<bool>("_isSkipRequested"),
            Is.False);

        float quietDuration =
            GetField<float>("_inputQuietDuration");

        yield return WaitForRealtime(
            quietDuration + 0.1f);

        AssertInputLocked();

        yield return ReleaseMouse();
        yield return WaitForReady();

        AssertInputUnlocked();
    }

    [UnityTest]
    public IEnumerator NewInput_RestartsQuietPeriod()
    {
        yield return LoadResultScene(30f);

        yield return PressMouse(GetCanvasCenter());

        yield return WaitForSkippedPresentation();

        yield return ReleaseMouse();

        float quietDuration =
            GetField<float>("_inputQuietDuration");

        Assert.That(
            quietDuration,
            Is.GreaterThan(0f));

        yield return WaitForRealtime(
            quietDuration * 0.25f);

        AssertInputLocked();

        double previousInputTime =
            GetField<double>("_lastInputTime");

        yield return Click(GetCanvasCenter());

        double latestInputTime =
            GetField<double>("_lastInputTime");

        Assert.That(
            latestInputTime,
            Is.GreaterThan(previousInputTime),
            "新しい入力によって無操作時間が再計測されていません。");

        AssertInputLocked();

        yield return WaitForReady();

        double elapsedSinceInput =
            Time.unscaledTimeAsDouble -
            latestInputTime;

        Assert.That(
            elapsedSinceInput,
            Is.GreaterThanOrEqualTo(quietDuration));

        AssertInputUnlocked();
    }

    [UnityTest]
    public IEnumerator PressAndReleaseInSameFrame_SkipsWithoutUnlocking()
    {
        yield return LoadResultScene(30f);

        // 入力変化を追跡する前提条件を確認する。
        Assert.That(
            _mouse.leftButton.wasPressedThisFrame,
            Is.False);

        Assert.That(
            _mouse.leftButton.wasReleasedThisFrame,
            Is.False);

        _inputFixture.Move(
            _mouse.position,
            GetCanvasCenter(),
            queueEventOnly: true);

        // 押下と解放を同じ入力更新で処理させる。
        _inputFixture.Press(
            _mouse.leftButton,
            queueEventOnly: true);

        _inputFixture.Release(
            _mouse.leftButton,
            queueEventOnly: true);

        yield return null;
        yield return null;

        yield return WaitForSkippedPresentation();

        Assert.That(
            _mouse.leftButton.isPressed,
            Is.False);

        Assert.That(
            GetField<bool>("_isSkipRequested"),
            Is.True);

        AssertInputLocked();

        yield return WaitForReady();

        AssertInputUnlocked();
    }

    // ----------------------------------------
    // 実際のUI入力
    // ----------------------------------------

    [UnityTest]
    public IEnumerator InputBlocker_InterceptsButtonRaycasts()
    {
        yield return LoadResultScene(30f);

        yield return PressMouse(GetCanvasCenter());

        yield return WaitForSkippedPresentation();

        Canvas.ForceUpdateCanvases();

        Vector2 retryPoint =
            GetButtonScreenPoint(_retryButton);

        Vector2 titlePoint =
            GetButtonScreenPoint(_backToTitleButton);

        AssertTopRaycastTarget(
            retryPoint,
            _inputBlocker.gameObject);

        AssertTopRaycastTarget(
            titlePoint,
            _inputBlocker.gameObject);

        yield return ReleaseMouse();
        yield return WaitForReady();

        Canvas.ForceUpdateCanvases();

        AssertTopRaycastTarget(
            GetButtonScreenPoint(_retryButton),
            _retryButton.gameObject);

        AssertTopRaycastTarget(
            GetButtonScreenPoint(_backToTitleButton),
            _backToTitleButton.gameObject);
    }

    [UnityTest]
    public IEnumerator LockedButtons_DoNotReceiveClicks()
    {
        yield return LoadResultScene(30f);

        yield return PressMouse(GetCanvasCenter());

        yield return WaitForSkippedPresentation();

        int retryClickCount = 0;
        int titleClickCount = 0;

        _retryButton.onClick.AddListener(
            () => retryClickCount++);

        _backToTitleButton.onClick.AddListener(
            () => titleClickCount++);

        // スキップに使用した押下を維持したまま、
        // ポインターをリトライボタン上へ移動する。
        _inputFixture.Move(
            _mouse.position,
            GetButtonScreenPoint(_retryButton),
            queueEventOnly: true);

        yield return null;

        yield return ReleaseMouse();

        Assert.That(retryClickCount, Is.Zero);

        yield return Click(
            GetButtonScreenPoint(_retryButton));

        yield return Click(
            GetButtonScreenPoint(_backToTitleButton));

        Assert.That(retryClickCount, Is.Zero);
        Assert.That(titleClickCount, Is.Zero);

        AssertInputLocked();
        AssertResultSceneIsActive();

        yield return WaitForReady();

        AssertInputUnlocked();
    }

    [UnityTest]
    public IEnumerator UnlockedButton_ReceivesFreshClick()
    {
        yield return LoadResultScene(30f);

        yield return Click(GetCanvasCenter());
        yield return WaitForReady();

        // シーン遷移を除外し、UIイベントの到達だけを検証する。
        _retryButton.onClick =
            new Button.ButtonClickedEvent();

        int clickCount = 0;

        _retryButton.onClick.AddListener(
            () => clickCount++);

        Vector2 point =
            GetButtonScreenPoint(_retryButton);

        AssertTopRaycastTarget(
            point,
            _retryButton.gameObject);

        yield return Click(point);

        Assert.That(
            clickCount,
            Is.EqualTo(1));

        AssertResultSceneIsActive();
    }

    [UnityTest]
    public IEnumerator UnlockedTitleButton_ReceivesFreshClick()
    {
        yield return LoadResultScene(30f);

        yield return Click(GetCanvasCenter());
        yield return WaitForReady();

        // シーン遷移を除外し、UIイベントの到達だけを検証する。
        _backToTitleButton.onClick =
            new Button.ButtonClickedEvent();

        int clickCount = 0;

        _backToTitleButton.onClick.AddListener(
            () => clickCount++);

        Vector2 point =
            GetButtonScreenPoint(_backToTitleButton);

        AssertTopRaycastTarget(
            point,
            _backToTitleButton.gameObject);

        yield return Click(point);

        Assert.That(
            clickCount,
            Is.EqualTo(1));

        AssertResultSceneIsActive();
    }

    // ----------------------------------------
    // 状態管理
    // ----------------------------------------

    [UnityTest]
    public IEnumerator DirectButtonMethods_AreBlockedDuringPresentation()
    {
        yield return LoadResultScene(30f);

        Assert.That(
            GetState(),
            Is.EqualTo(PresentingState));

        InvokeMethod("Retry");
        InvokeMethod("BackToTitle");

        yield return null;
        yield return null;

        AssertResultSceneIsActive();

        Assert.That(
            GetState(),
            Is.EqualTo(PresentingState));

        AssertInputLocked();
    }

    [UnityTest]
    public IEnumerator DirectButtonMethods_AreBlockedDuringInputLock()
    {
        yield return LoadResultScene(30f);

        yield return PressMouse(GetCanvasCenter());

        yield return WaitForSkippedPresentation();

        Assert.That(
            GetState(),
            Is.EqualTo(WaitingState));

        InvokeMethod("Retry");
        InvokeMethod("BackToTitle");

        yield return null;
        yield return null;

        AssertResultSceneIsActive();

        Assert.That(
            GetState(),
            Is.EqualTo(WaitingState));

        AssertInputLocked();

        yield return ReleaseMouse();
        yield return WaitForReady();

        AssertInputUnlocked();
    }

    [UnityTest]
    public IEnumerator RepeatedBegin_DoesNotRestartPresentation()
    {
        yield return LoadResultScene(30f);

        object originalCancellationSource =
            GetField<object>("_presentationCts");

        int originalStartFrame =
            GetField<int>("_presentationStartFrame");

        for (int i = 0; i < 10; i++)
        {
            InvokeMethod("BeginResultPresentation");
        }

        Assert.That(
            GetField<object>("_presentationCts"),
            Is.SameAs(originalCancellationSource));

        Assert.That(
            GetField<int>("_presentationStartFrame"),
            Is.EqualTo(originalStartFrame));

        yield return Click(GetCanvasCenter());
        yield return WaitForReady();

        InvokeMethod("BeginResultPresentation");

        Assert.That(
            GetState(),
            Is.EqualTo(ReadyState));

        AssertInputUnlocked();
    }

    // ----------------------------------------
    // 非スケール時間
    // ----------------------------------------

    [UnityTest]
    public IEnumerator Presentation_CompletesRegardlessOfTimeScale(
        [ValueSource(nameof(TimeScales))]
        float timeScale)
    {
        Time.timeScale = timeScale;

        yield return LoadResultScene(30f);

        float rankingDelay =
            GetField<float>("_showRankingDelay");

        float buttonDelay =
            GetField<float>("_showButtonsDelay");

        float quietDuration =
            GetField<float>("_inputQuietDuration");

        float timeout =
            rankingDelay +
            buttonDelay +
            quietDuration +
            2f;

        // 通常の Ready 待機と同じフォーカス条件で、従来の時間上限を検査する。
        yield return WaitForReady(timeout, $"Time.timeScale={timeScale}で表示が完了しません。");

        AssertInputUnlocked();
    }

    [UnityTest]
    public IEnumerator Skip_WorksWhenTimeScaleIsZero()
    {
        Time.timeScale = 0f;

        yield return LoadResultScene(30f);

        yield return Click(GetCanvasCenter());

        yield return WaitForSkippedPresentation();
        yield return WaitForReady();

        AssertInputUnlocked();
    }

    // ----------------------------------------
    // フォーカスおよび入力デバイス
    // ----------------------------------------

    [UnityTest]
    public IEnumerator FocusLoss_RelocksReadyButtons()
    {
        yield return LoadResultScene(30f);

        yield return Click(GetCanvasCenter());
        yield return WaitForReady();

        // OSのウィンドウ操作に依存せず、
        // フォーカス通知に対する処理を検証する。
        InvokeMethod("OnApplicationFocus", false);

        AssertInputLocked();

        float quietDuration =
            GetField<float>("_inputQuietDuration");

        yield return WaitForRealtime(
            quietDuration + 0.1f);

        AssertInputLocked();

        InvokeMethod("OnApplicationFocus", true);

        yield return WaitForReady();

        AssertInputUnlocked();
    }

    [UnityTest]
    public IEnumerator FocusRecovery_WithHeldButtonRemainsLocked()
    {
        yield return LoadResultScene(30f);

        yield return Click(GetCanvasCenter());
        yield return WaitForReady();

        InvokeMethod("OnApplicationFocus", false);

        yield return PressMouse(GetCanvasCenter());

        InvokeMethod("OnApplicationFocus", true);

        float quietDuration =
            GetField<float>("_inputQuietDuration");

        yield return WaitForRealtime(
            quietDuration + 0.1f);

        AssertInputLocked();

        yield return ReleaseMouse();
        yield return WaitForReady();

        AssertInputUnlocked();
    }

    [UnityTest]
    public IEnumerator MouseDisconnected_KeepsInputLocked()
    {
        yield return LoadResultScene(30f);

        yield return PressMouse(GetCanvasCenter());

        yield return WaitForSkippedPresentation();

        InputSystem.RemoveDevice(_mouse);
        _mouse = null;

        Assert.That(
            Mouse.current,
            Is.Null);

        float quietDuration =
            GetField<float>("_inputQuietDuration");

        yield return WaitForRealtime(
            quietDuration + 0.1f);

        AssertInputLocked();

        _mouse = InputSystem.AddDevice<Mouse>();

        Assert.That(
            Mouse.current,
            Is.SameAs(_mouse));

        yield return WaitForReady();

        AssertInputUnlocked();
    }

    // ----------------------------------------
    // ライフサイクル
    // ----------------------------------------

    [UnityTest]
    public IEnumerator DisableDuringPresentation_CancelsSequence()
    {
        yield return LoadResultScene(30f);

        Behaviour manager =
            (Behaviour)_resultManager;

        manager.enabled = false;

        Assert.That(
            GetState(),
            Is.EqualTo(StoppedState));

        float waitDuration =
            GetField<float>("_showRankingDelay") +
            GetField<float>("_highlightDuration") +
            GetField<float>("_showButtonsDelay");

        yield return WaitForRealtime(
            waitDuration + 0.1f);

        AssertButtonsHidden();

        Assert.That(
            GetField<object>("_presentationCts"),
            Is.Null);

        AssertInputLocked();

        LogAssert.NoUnexpectedReceived();
    }

    [UnityTest]
    public IEnumerator DisableDuringInputLock_DoesNotUnlockButtons()
    {
        yield return LoadResultScene(30f);

        yield return PressMouse(GetCanvasCenter());

        yield return WaitForSkippedPresentation();

        ((Behaviour)_resultManager).enabled = false;

        yield return ReleaseMouse();

        float quietDuration =
            GetField<float>("_inputQuietDuration");

        yield return WaitForRealtime(
            quietDuration + 0.1f);

        Assert.That(
            GetState(),
            Is.EqualTo(StoppedState));

        AssertInputLocked();

        LogAssert.NoUnexpectedReceived();
    }

    [UnityTest]
    public IEnumerator DestroyDuringPresentation_StopsSequence()
    {
        yield return LoadResultScene(30f);

        float waitDuration =
            GetField<float>("_showRankingDelay") +
            GetField<float>("_showButtonsDelay");

        Object.Destroy(_resultManager);

        yield return null;

        Assert.That(
            _resultManager == null,
            Is.True);

        yield return WaitForRealtime(
            waitDuration + 0.1f);

        AssertButtonsHidden();
        AssertInputLocked();

        LogAssert.NoUnexpectedReceived();
    }

    [UnityTest]
    public IEnumerator ReloadScene_DoesNotRetainPresentationState()
    {
        yield return LoadResultScene(30f);

        yield return Click(GetCanvasCenter());
        yield return WaitForReady();

        Component previousManager = _resultManager;

        yield return LoadResultScene(160f);

        Assert.That(
            previousManager == null,
            Is.True);

        AssertRankedPresentationInitialState();

        yield return Click(GetCanvasCenter());

        Assert.That(
            GetField<bool>("_isSkipRequested"),
            Is.False);

        yield return WaitForReady();

        AssertInputUnlocked();

        LogAssert.NoUnexpectedReceived();
    }

    [UnityTest]
    public IEnumerator ReloadDuringInputLock_DoesNotAffectNewScene()
    {
        yield return LoadResultScene(30f);

        yield return PressMouse(GetCanvasCenter());

        yield return WaitForSkippedPresentation();

        AssertInputLocked();

        Component previousManager = _resultManager;

        yield return LoadResultScene(160f);

        Assert.That(
            previousManager == null,
            Is.True);

        AssertRankedPresentationInitialState();

        // 前回のシーンから持ち越された長押しを解放する。
        yield return ReleaseMouse();

        yield return WaitForReady();

        AssertInputUnlocked();

        LogAssert.NoUnexpectedReceived();
    }

    // ----------------------------------------
    // 日本語UIの描画配置
    // ----------------------------------------

    [UnityTest]
    public IEnumerator MixedDigitRanking_AlignsColumnsAndHeading()
    {
        yield return LoadResultScene(
            0f, new[] { 180f, 99.99f, 10f, 9.99f, 0f });

        yield return Click(GetCanvasCenter());
        yield return WaitForReady();

        AssertRankingLayout(NoRankIndex);
        string lastRow = _rankingText.GetParsedText().TrimEnd().Split('\n')[RankingCount - 1];
        Assert.That(lastRow.Split(':')[1].Trim(), Is.EqualTo("ー"));
        Assert.That(_survivalTimeText.text, Is.EqualTo("0.00秒"));
    }

    private static TMP_Text GetPresentationLabel(
        TMP_Text value, string labelName)
    {
        Transform labelTransform = value.transform.parent.Find(labelName);
        Assert.That(labelTransform, Is.Not.Null);

        TMP_Text label = labelTransform.GetComponent<TMP_Text>();
        Assert.That(label, Is.Not.Null);

        return label;
    }

    private void AssertRankingLayout(int highlightedIndex)
    {
        TMP_Text label = GetPresentationLabel(_rankingText, "RankingLabel");

        Canvas.ForceUpdateCanvases();
        _rankingText.ForceMeshUpdate();
        label.ForceMeshUpdate();

        TMP_TextInfo info = _rankingText.textInfo;
        Assert.That(info.lineCount, Is.EqualTo(RankingCount),
            "ランキングが途中で改行されています。");

        float referenceColon = 0f;
        float referenceDecimal = 0f;
        float referenceUnit = 0f;
        const float columnTolerance = 0.5f;
        int highlightedRows = 0;

        for (int row = 0; row < RankingCount; row++)
        {
            TMP_LineInfo line = info.lineInfo[row];
            TMP_CharacterInfo first = info.characterInfo[line.firstCharacterIndex];
            Assert.That(first.character, Is.EqualTo((char)('1' + row)));

            int colonIndex = -1;
            int decimalIndex = -1;
            int unitIndex = -1;

            for (int j = line.firstCharacterIndex;
                 j <= line.lastCharacterIndex; j++)
            {
                switch (info.characterInfo[j].character)
                {
                    case ':': colonIndex = j; break;
                    case '.': decimalIndex = j; break;
                    case '秒': unitIndex = j; break;
                }
            }

            Assert.That(colonIndex, Is.GreaterThanOrEqualTo(0));
            if (info.characterInfo[line.lastVisibleCharacterIndex].character == 'ー')
            {
                Assert.That(decimalIndex, Is.EqualTo(-1));
                Assert.That(unitIndex, Is.EqualTo(-1));
                Assert.That(info.characterInfo[colonIndex].origin,
                    Is.EqualTo(referenceColon).Within(columnTolerance));
                continue;
            }
            Assert.That(decimalIndex, Is.GreaterThan(colonIndex));
            Assert.That(unitIndex, Is.GreaterThan(decimalIndex));

            TMP_CharacterInfo colon = info.characterInfo[colonIndex];
            TMP_CharacterInfo point = info.characterInfo[decimalIndex];
            TMP_CharacterInfo unit = info.characterInfo[unitIndex];

            if (row == 0)
            {
                referenceColon = colon.origin;
                referenceDecimal = point.origin;
                referenceUnit = unit.origin;

                // 見出しの中心は順位から秒までの領域を基準とする。
                float scoreCenter = (first.origin + unit.xAdvance) * 0.5f;
                Transform parent = _rankingText.transform.parent;
                float expectedCenter = parent.InverseTransformPoint(
                    _rankingText.transform.TransformPoint(
                        new Vector3(scoreCenter, 0f, 0f))).x;
                float actualCenter = parent.InverseTransformPoint(
                    label.transform.TransformPoint(label.textBounds.center)).x;

                Assert.That(actualCenter,
                    Is.EqualTo(expectedCenter).Within(20f),
                    "ランキング見出しが順位と記録の中央からずれています。");
            }

            Assert.That(colon.origin,
                Is.EqualTo(referenceColon).Within(columnTolerance));
            Assert.That(point.origin,
                Is.EqualTo(referenceDecimal).Within(columnTolerance));
            Assert.That(unit.origin,
                Is.EqualTo(referenceUnit).Within(columnTolerance));

            bool hasBadge = unitIndex < line.lastVisibleCharacterIndex;
            Assert.That(hasBadge, Is.EqualTo(row == highlightedIndex));

            if (hasBadge)
            {
                highlightedRows++;
                Assert.That(first.color.r, Is.EqualTo(255));
                Assert.That(first.color.g, Is.EqualTo(215));
                Assert.That(first.color.b, Is.EqualTo(0));
            }
            else
            {
                Assert.That(first.color.r, Is.EqualTo(255));
                Assert.That(first.color.g, Is.EqualTo(255));
                Assert.That(first.color.b, Is.EqualTo(255));
            }

            Assert.That(
                info.characterInfo[line.lastVisibleCharacterIndex].topRight.x,
                Is.LessThanOrEqualTo(_rankingText.rectTransform.rect.xMax + 1f),
                "ランキングが表示領域の右端を超えています。");
        }

        Assert.That(highlightedRows,
            Is.EqualTo(highlightedIndex == NoRankIndex ? 0 : 1));
    }

    // ----------------------------------------
    // シーン読み込み
    // ----------------------------------------

    private IEnumerator LoadResultScene(
        float survivalTime,
        float[] ranking = null)
    {
        ranking ??= DefaultRanking;

        Assert.That(
            ranking.Length,
            Is.EqualTo(RankingCount));

        PlayerPrefs.SetInt(
            SurvivalTimeKey,
            Mathf.RoundToInt(survivalTime * 100));

        for (int i = 0; i < RankingCount; i++)
        {
            PlayerPrefs.SetInt(
                $"V4_Rank{i + 1}",
                Mathf.RoundToInt(ranking[i] * 100));
        }

        PlayerPrefs.Save();

        AsyncOperation operation =
            SceneManager.LoadSceneAsync(
                SceneName,
                LoadSceneMode.Single);

        Assert.That(
            operation,
            Is.Not.Null,
            "ResultSceneを読み込めません。");

        yield return WaitUntilCondition(
            () => operation.isDone,
            "ResultSceneの読み込みがタイムアウトしました。");

        yield return null;

        Scene scene =
            SceneManager.GetActiveScene();

        Assert.That(
            scene.name,
            Is.EqualTo(SceneName));

        Type managerType = Type.GetType(
            "ResultManager, Assembly-CSharp");

        Assert.That(
            managerType,
            Is.Not.Null,
            "ResultManagerが見つかりません。");

        List<Component> managers =
            new List<Component>();

        foreach (GameObject root in
                 scene.GetRootGameObjects())
        {
            managers.AddRange(
                root.GetComponentsInChildren(
                    managerType,
                    true));
        }

        Assert.That(
            managers.Count,
            Is.EqualTo(1),
            "ResultManagerが存在しないか、重複しています。");

        _resultManager = managers[0];

        _survivalTimeText =
            GetField<TMP_Text>("_survivalTimeText");

        _rankingText =
            GetField<TMP_Text>("_rankingText");

        _retryButton =
            GetField<Button>("_retryButton");

        _backToTitleButton =
            GetField<Button>("_backToTitleButton");

        _inputBlocker =
            GetField<Image>("_inputBlocker");

        Assert.That(_survivalTimeText, Is.Not.Null);
        Assert.That(_rankingText, Is.Not.Null);
        Assert.That(_retryButton, Is.Not.Null);
        Assert.That(_backToTitleButton, Is.Not.Null);
        Assert.That(_inputBlocker, Is.Not.Null);

        // Gameビューのフォーカス状態に依存しない
        // テスト条件を構成する。
        InvokeMethod("OnApplicationFocus", true);

        yield return WaitUntilCondition(
            () => GetState() == PresentingState,
            "リザルト表示演出が開始されませんでした。");

        Canvas.ForceUpdateCanvases();

        // 表示開始と同じフレームの入力は
        // スキップ対象外であるため、次のフレームを待つ。
        yield return null;
    }

    // ----------------------------------------
    // 入力操作
    // ----------------------------------------

    private IEnumerator PressMouse(Vector2 position)
    {
        Assert.That(_mouse, Is.Not.Null);

        _inputFixture.Move(
            _mouse.position,
            position,
            queueEventOnly: true);

        _inputFixture.Press(
            _mouse.leftButton,
            queueEventOnly: true);

        // Input SystemとuGUIに入力を処理させる。
        yield return null;
        yield return null;

        Assert.That(
            _mouse.leftButton.isPressed,
            Is.True);
    }

    private IEnumerator ReleaseMouse()
    {
        Assert.That(_mouse, Is.Not.Null);

        _inputFixture.Release(
            _mouse.leftButton,
            queueEventOnly: true);

        yield return null;
        yield return null;

        Assert.That(
            _mouse.leftButton.isPressed,
            Is.False);
    }

    private IEnumerator Click(Vector2 position)
    {
        yield return PressMouse(position);
        yield return ReleaseMouse();
    }

    private IEnumerator VerifyRapidClicks(
        bool useTitleButton,
        bool waitForRanking)
    {
        yield return LoadResultScene(30f);

        if (waitForRanking)
        {
            yield return WaitUntilCondition(
                () => _rankingText.gameObject.activeInHierarchy,
                "ランキングが表示されませんでした。");
        }

        AssertButtonsHidden();

        yield return PressMouse(GetCanvasCenter());

        yield return WaitForSkippedPresentation();

        Button targetButton = useTitleButton
            ? _backToTitleButton
            : _retryButton;

        Vector2 point =
            GetButtonScreenPoint(targetButton);

        int clickCount = 0;

        targetButton.onClick.AddListener(
            () => clickCount++);

        _inputFixture.Move(
            _mouse.position,
            point,
            queueEventOnly: true);

        yield return ReleaseMouse();

        float quietDuration =
            GetField<float>("_inputQuietDuration");

        Assert.That(
            quietDuration,
            Is.GreaterThan(0f));

        double endTime =
            Time.realtimeSinceStartupAsDouble +
            quietDuration * 2f;

        // 無操作時間より長い期間にわたって連打し、
        // 固定時間だけの入力ロックではないことを検証する。
        do
        {
            yield return Click(point);

            Assert.That(clickCount, Is.Zero);

            AssertInputLocked();
            AssertResultSceneIsActive();
        }
        while (Time.realtimeSinceStartupAsDouble < endTime);

        yield return WaitForReady();

        AssertInputUnlocked();
    }

    // ----------------------------------------
    // UI状態
    // ----------------------------------------

    private bool AreButtonsVisible()
    {
        return _retryButton.gameObject.activeInHierarchy &&
               _backToTitleButton.gameObject.activeInHierarchy;
    }

    private void AssertButtonsHidden()
    {
        Assert.That(
            _retryButton.gameObject.activeInHierarchy,
            Is.False,
            "リトライボタンが表示されています。");

        Assert.That(
            _backToTitleButton.gameObject.activeInHierarchy,
            Is.False,
            "タイトルへ戻るボタンが表示されています。");
    }

    private void AssertInputLocked()
    {
        Assert.That(
            _retryButton.interactable,
            Is.False);

        Assert.That(
            _backToTitleButton.interactable,
            Is.False);

        Assert.That(
            _inputBlocker.gameObject.activeInHierarchy,
            Is.True);

        Assert.That(
            _inputBlocker.raycastTarget,
            Is.True);
    }

    private void AssertInputUnlocked()
    {
        Assert.That(
            AreButtonsVisible(),
            Is.True);

        Assert.That(
            _retryButton.IsInteractable(),
            Is.True);

        Assert.That(
            _backToTitleButton.IsInteractable(),
            Is.True);

        Assert.That(
            _inputBlocker.gameObject.activeInHierarchy,
            Is.False);

        Assert.That(
            GetState(),
            Is.EqualTo(ReadyState));
    }

    private void AssertResultSceneIsActive()
    {
        Assert.That(
            SceneManager.GetActiveScene().name,
            Is.EqualTo(SceneName),
            "意図しないシーン遷移が発生しました。");
    }

    private void AssertRankedPresentationInitialState()
    {
        Assert.That(
            GetState(),
            Is.EqualTo(PresentingState));

        Assert.That(
            GetField<bool>("_isSkipRequested"),
            Is.False);

        Assert.That(
            GetField<int>("_newRankIndex"),
            Is.EqualTo(0));

        AssertButtonsHidden();
        AssertInputLocked();
    }

    // ----------------------------------------
    // スクリーン座標・Raycast
    // ----------------------------------------

    private Vector2 GetCanvasCenter()
    {
        Canvas canvas =
            _inputBlocker.GetComponentInParent<Canvas>(true);

        Assert.That(canvas, Is.Not.Null);

        Rect pixelRect =
            canvas.rootCanvas.pixelRect;

        Assert.That(
            pixelRect.width,
            Is.GreaterThan(0f));

        Assert.That(
            pixelRect.height,
            Is.GreaterThan(0f));

        return pixelRect.center;
    }

    private static Vector2 GetButtonScreenPoint(
        Button button)
    {
        Canvas.ForceUpdateCanvases();

        RectTransform rect =
            (RectTransform)button.transform;

        Canvas canvas =
            button.GetComponentInParent<Canvas>(true);

        Assert.That(canvas, Is.Not.Null);

        Canvas rootCanvas = canvas.rootCanvas;

        Camera camera =
            rootCanvas.renderMode ==
            RenderMode.ScreenSpaceOverlay
                ? null
                : rootCanvas.worldCamera;

        Vector2 point =
            RectTransformUtility.WorldToScreenPoint(
                camera,
                rect.TransformPoint(rect.rect.center));

        Assert.That(
            rootCanvas.pixelRect.Contains(point),
            Is.True,
            $"ボタン{button.name}が画面外にあります。");

        return point;
    }

    private static void AssertTopRaycastTarget(
        Vector2 position,
        GameObject expectedTarget)
    {
        EventSystem eventSystem =
            EventSystem.current;

        Assert.That(
            eventSystem,
            Is.Not.Null,
            "有効なEventSystemが見つかりません。");

        PointerEventData eventData =
            new PointerEventData(eventSystem)
            {
                position = position
            };

        List<RaycastResult> results =
            new List<RaycastResult>();

        eventSystem.RaycastAll(
            eventData,
            results);

        Assert.That(
            results.Count,
            Is.GreaterThan(0),
            $"座標{position}でUIが検出されませんでした。");

        GameObject actualTarget =
            results[0].gameObject;

        // ボタンの子オブジェクトへのヒットも許容する。
        bool isExpectedTarget =
            actualTarget == expectedTarget ||
            actualTarget.transform.IsChildOf(
                expectedTarget.transform);

        Assert.That(
            isExpectedTarget,
            Is.True,
            $"期待した対象: {expectedTarget.name}, " +
            $"実際の対象: {actualTarget.name}");
    }

    // ----------------------------------------
    // 待機処理
    // ----------------------------------------

    private IEnumerator WaitForSkippedPresentation()
    {
        yield return WaitUntilCondition(
            AreButtonsVisible,
            "スキップ後にボタンが表示されませんでした。",
            SkipTimeoutSeconds);

        Assert.That(
            GetField<bool>("_isSkipRequested"),
            Is.True,
            "スキップ要求が受け付けられていません。");

        Assert.That(
            _rankingText.gameObject.activeInHierarchy,
            Is.True);
    }

    private IEnumerator WaitForReady(
        float timeoutSeconds = TimeoutSeconds,
        string errorMessage = "リザルト画面が操作可能状態になりませんでした。")
    {
        double deadline = Time.realtimeSinceStartupAsDouble + timeoutSeconds;

        bool restoredFocus = false;
        while (GetState() != ReadyState)
        {
            // 非アクティブなEditorから遅れて届く通知に一度だけ対応する。
            // フォーカス喪失中の検証は各テストの明示的な復帰操作より前に行う。
            if (!restoredFocus && GetState() == WaitingState &&
                !Application.isFocused && !GetField<bool>("_hasApplicationFocus"))
            {
                restoredFocus = true;
                InvokeMethod("OnApplicationFocus", true);
            }

            if (Time.realtimeSinceStartupAsDouble >= deadline)
            {
                Assert.Fail(
                    errorMessage + "\n" +
                    BuildInputDiagnostics());
            }

            yield return null;
        }
    }

    private static IEnumerator WaitUntilCondition(
        Func<bool> condition,
        string errorMessage,
        float timeoutSeconds = TimeoutSeconds)
    {
        double deadline =
            Time.realtimeSinceStartupAsDouble +
            timeoutSeconds;

        while (!condition())
        {
            Assert.That(
                Time.realtimeSinceStartupAsDouble,
                Is.LessThan(deadline),
                errorMessage);

            yield return null;
        }
    }

    private static IEnumerator WaitForRealtime(
        float duration)
    {
        double deadline =
            Time.realtimeSinceStartupAsDouble +
            duration;

        while (Time.realtimeSinceStartupAsDouble < deadline)
        {
            yield return null;
        }
    }

    private string BuildInputDiagnostics()
    {
        Mouse mouse = Mouse.current;

        string mouseState = mouse == null
            ? "未接続"
            : $"IsPressed={mouse.leftButton.isPressed}, " +
              $"WasPressedThisFrame=" +
              $"{mouse.leftButton.wasPressedThisFrame}, " +
              $"WasReleasedThisFrame=" +
              $"{mouse.leftButton.wasReleasedThisFrame}";

        double quietElapsed =
            Time.unscaledTimeAsDouble -
            GetField<double>("_lastInputTime");

        return
            $"State: {GetState()}\n" +
            $"ManagerHasFocus: " +
            $"{GetField<bool>("_hasApplicationFocus")}\n" +
            $"ApplicationIsFocused: {Application.isFocused}\n" +
            $"Mouse: {mouseState}\n" +
            $"QuietElapsed: {quietElapsed:F3}s\n" +
            $"QuietDuration: " +
            $"{GetField<float>("_inputQuietDuration")}s\n" +
            $"RetryInteractable: {_retryButton.interactable}\n" +
            $"TitleInteractable: " +
            $"{_backToTitleButton.interactable}\n" +
            $"InputBlockerActive: " +
            $"{_inputBlocker.gameObject.activeInHierarchy}";
    }

    // ----------------------------------------
    // ランキング
    // ----------------------------------------

    private static void AssertRanking(
        IReadOnlyList<float> expectedRanking)
    {
        Assert.That(
            expectedRanking.Count,
            Is.EqualTo(RankingCount));

        for (int i = 0; i < RankingCount; i++)
        {
            string key = $"V4_Rank{i + 1}";

            Assert.That(
                PlayerPrefs.HasKey(key),
                Is.True);

            Assert.That(
                PlayerPrefs.GetInt(key),
                Is.EqualTo(Mathf.RoundToInt(expectedRanking[i] * 100)),
                $"{i + 1}位の記録が不正です。");
        }
    }

    // ----------------------------------------
    // リフレクション
    // ----------------------------------------

    private string GetState()
    {
        return GetField<object>("_state").ToString();
    }

    private T GetField<T>(string name)
    {
        FieldInfo field = _resultManager
            .GetType()
            .GetField(name, MemberFlags);

        Assert.That(
            field,
            Is.Not.Null,
            $"フィールド{name}が見つかりません。");

        return (T)field.GetValue(_resultManager);
    }

    private void InvokeMethod(
        string name,
        params object[] arguments)
    {
        MethodInfo method = _resultManager
            .GetType()
            .GetMethod(name, MemberFlags);

        Assert.That(
            method,
            Is.Not.Null,
            $"メソッド{name}が見つかりません。");

        method.Invoke(
            _resultManager,
            arguments);
    }

    // ----------------------------------------
    // PlayerPrefsのバックアップ・復元
    // ----------------------------------------

    private void BackupKey(string key)
    {
        if (PlayerPrefs.HasKey(key))
        {
            _savedValues[key] =
                PlayerPrefs.GetInt(key);
        }
        else
        {
            _missingKeys.Add(key);
        }
    }

    private void RestorePlayerPrefs()
    {
        foreach (KeyValuePair<string, int> entry
                 in _savedValues)
        {
            PlayerPrefs.SetInt(
                entry.Key,
                entry.Value);
        }

        foreach (string key in _missingKeys)
        {
            PlayerPrefs.DeleteKey(key);
        }

        PlayerPrefs.Save();
    }
}
#if UNITY_EDITOR
// パネル自身の初回表示を、再生要求とは独立に記録する。
public sealed class RankingDisplayProbe : MonoBehaviour
{
    public int FirstFrame { get; private set; } = -1;

    private void OnEnable()
    {
        if (FirstFrame < 0)
            FirstFrame = Time.frameCount;
    }
}
#endif
