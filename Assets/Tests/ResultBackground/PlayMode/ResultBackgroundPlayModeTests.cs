/*
 * ResultBackgroundPlayModeTests.cs
 *
 * 【テスト対象】
 * ResultScene
 * ResultManager
 * ResultSceneEntrance
 *
 * 【目的】
 * 実際のResultScene読み込み時に背景が正しく選択され、
 * 表示演出改善後も既存のリザルト機能が維持されることを
 * 検証する。
 *
 * 【主なテスト内容】
 * - PlayerPrefsを利用した背景判定
 * - 60秒付近の境界値
 * - PlayerPrefs未保存時の動作
 * - 生存時間の表示
 * - ランキングの更新および保存
 * - 表示演出中の背景状態の維持
 * - 共通UIとボタンの表示
 * - 入力ロック解除後のボタン操作可能状態
 * - 連続したResultScene読み込み
 * - 前回の結果および背景状態の持ち越し防止
 *
 * 【テスト方式】
 * Play Mode / NUnit / UnityTest
 * Input SystemのInputTestFixtureによる仮想マウス操作
 *
 * ※実際のResultSceneを読み込んで検証する。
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
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;

public sealed class ResultBackgroundPlayModeTests
{
    private const string SceneName = "ResultScene";
    private const string SurvivalTimeKey =
        "V3_LastSurvivalTime";

    private const float TimeoutSeconds = 20f;

    private const BindingFlags FieldFlags =
        BindingFlags.Instance |
        BindingFlags.Public |
        BindingFlags.NonPublic;

    private readonly Dictionary<string, float> _savedValues =
        new Dictionary<string, float>();

    private readonly HashSet<string> _missingKeys =
        new HashSet<string>();
    private readonly InputTestFixture _inputFixture =
        new InputTestFixture();

    private float _originalTimeScale;
    private Component _resultManager;
    private GameObject _gameOverRoot;
    private GameObject _gameClearRoot;

    private static readonly float[] BoundaryTimes =
    {
        0f,
        30f,
        59.99f,
        59.999f,
        60f,
        60.001f,
        90f,
        180f
    };

    [SetUp]
    public void SetUp()
    {
        _savedValues.Clear();
        _missingKeys.Clear();

        _originalTimeScale = Time.timeScale;
        Time.timeScale = 1f;

        BackupKey(SurvivalTimeKey);

        for (int i = 1; i <= 5; i++)
        {
            BackupKey($"V3_Rank{i}");

            PlayerPrefs.SetFloat($"V3_Rank{i}", 0f);
        }

        PlayerPrefs.Save();

        _inputFixture.Setup();

        Mouse mouse = InputSystem.AddDevice<Mouse>();

        Assert.That(
            Mouse.current,
            Is.SameAs(mouse),
            "仮想マウスが現在の入力デバイスになっていません。");

        Assert.That(
            mouse.leftButton.isPressed,
            Is.False,
            "仮想マウスの左ボタンが押されています。");
    }

    [UnityTearDown]
    public IEnumerator TearDown()
    {
        try
        {
            // ResultSceneのコルーチンやオブジェクトを破棄する。
            Scene resultScene =
                SceneManager.GetSceneByName(SceneName);

            if (resultScene.IsValid() && resultScene.isLoaded)
            {
                Scene cleanupScene = SceneManager.CreateScene(
                    $"ResultTestCleanup_{Guid.NewGuid():N}");

                SceneManager.SetActiveScene(cleanupScene);

                AsyncOperation unload =
                    SceneManager.UnloadSceneAsync(resultScene);

                if (unload != null)
                {
                    yield return unload;
                }
            }
        }
        finally
        {
            foreach (KeyValuePair<string, float> entry
                in _savedValues)
            {
                PlayerPrefs.SetFloat(
                    entry.Key, entry.Value);
            }

            foreach (string key in _missingKeys)
            {
                PlayerPrefs.DeleteKey(key);
            }

            PlayerPrefs.Save();

            Time.timeScale = _originalTimeScale;

            _inputFixture.TearDown();
        }
    }

    // ----------------------------------------
    // 実際のSceneでの境界値テスト
    // ----------------------------------------

    [UnityTest]
    public IEnumerator ResultScene_SelectsCorrectBackground(
        [ValueSource(nameof(BoundaryTimes))]
        float survivalTime)
    {
        yield return LoadResultScene(survivalTime);

        bool expectedGameClear =
            survivalTime >= 60f;

        AssertBackgroundState(expectedGameClear);

        float actualSurvivalTime =
            (float)GetField("_lastTime");

        Assert.That(
            actualSurvivalTime,
            Is.EqualTo(survivalTime));

        yield return null;

        AssertBackgroundState(expectedGameClear);

        LogAssert.NoUnexpectedReceived();
    }

    // ----------------------------------------
    // PlayerPrefs未保存時
    // ----------------------------------------

    [UnityTest]
    public IEnumerator MissingSurvivalTime_DefaultsToGameOver()
    {
        PlayerPrefs.DeleteKey(SurvivalTimeKey);
        PlayerPrefs.Save();

        yield return OpenResultScene();

        AssertBackgroundState(false);

        Assert.That(
            (float)GetField("_lastTime"),
            Is.EqualTo(0f));

        TMP_Text survivalText =
            (TMP_Text)GetField("_survivalTimeText");

        Assert.That(
            survivalText.text,
            Is.EqualTo($"{0f:F2}秒"));
    }

    // ----------------------------------------
    // 既存UIの回帰テスト
    // ----------------------------------------

    [UnityTest]
    public IEnumerator GameOver_ShowsAllResultUI()
    {
        yield return VerifyResultUI(45f, false);
    }

    [UnityTest]
    public IEnumerator GameClear_ShowsAllResultUI()
    {
        yield return VerifyResultUI(85f, true);
    }

    // ----------------------------------------
    // ランキングの回帰テスト
    // ----------------------------------------

    [UnityTest]
    public IEnumerator NewHitbox_DoesNotReadOrOverwriteLegacyScores()
    {
        var previousVersions = new[] { "", "V2_" };
        foreach (string prefix in previousVersions)
        {
            BackupKey(prefix + "LastSurvivalTime");
            PlayerPrefs.SetFloat(prefix + "LastSurvivalTime", 180f);
            for (int i = 1; i <= 5; i++)
            {
                BackupKey($"{prefix}Rank{i}");
                PlayerPrefs.SetFloat($"{prefix}Rank{i}", 180f - i);
            }
        }

        yield return LoadResultScene(50f);

        AssertRanking(50f, 0f, 0f, 0f, 0f);
        foreach (string prefix in previousVersions)
        {
            Assert.That(PlayerPrefs.GetFloat(prefix + "LastSurvivalTime"), Is.EqualTo(180f));
            for (int i = 1; i <= 5; i++)
                Assert.That(PlayerPrefs.GetFloat($"{prefix}Rank{i}"), Is.EqualTo(180f - i));
        }
    }

    [UnityTest]
    public IEnumerator GameOver_UpdatesRankingCorrectly()
    {
        SetRanking(100f, 80f, 40f, 20f, 10f);

        yield return LoadResultScene(50f);

        AssertBackgroundState(false);

        AssertRanking(
            100f, 80f, 50f, 40f, 20f);
    }

    [UnityTest]
    public IEnumerator GameClear_UpdatesRankingCorrectly()
    {
        SetRanking(150f, 90f, 60f, 30f, 10f);

        yield return LoadResultScene(120f);

        AssertBackgroundState(true);

        AssertRanking(
            150f, 120f, 90f, 60f, 30f);
    }

    [UnityTest]
    public IEnumerator LowerScore_DoesNotReplaceRanking()
    {
        SetRanking(150f, 120f, 90f, 80f, 70f);

        yield return LoadResultScene(60f);

        AssertBackgroundState(true);

        AssertRanking(
            150f, 120f, 90f, 80f, 70f);
    }

    [UnityTest]
    public IEnumerator ExactClearTime_IsStoredCorrectly()
    {
        SetRanking(100f, 80f, 50f, 30f, 10f);

        yield return LoadResultScene(60f);

        AssertBackgroundState(true);

        AssertRanking(
            100f, 80f, 60f, 50f, 30f);
    }

    // ----------------------------------------
    // 連続プレイを想定したScene再読み込み
    // ----------------------------------------

    [UnityTest]
    public IEnumerator GameOverThenGameClear_DoesNotKeepOldState()
    {
        yield return LoadResultScene(30f);

        AssertBackgroundState(false);

        GameObject previousRoot = _gameOverRoot;

        yield return LoadResultScene(90f);

        Assert.That(
            previousRoot == null,
            Is.True,
            "前回の背景オブジェクトが残っています。");

        AssertBackgroundState(true);
    }

    [UnityTest]
    public IEnumerator GameClearThenGameOver_DoesNotKeepOldState()
    {
        yield return LoadResultScene(90f);

        AssertBackgroundState(true);

        GameObject previousRoot = _gameClearRoot;

        yield return LoadResultScene(30f);

        Assert.That(
            previousRoot == null,
            Is.True,
            "前回の背景オブジェクトが残っています。");

        AssertBackgroundState(false);
    }

    [UnityTest]
    public IEnumerator AlternatingResults_RemainStable()
    {
        float[] times =
        {
            59.99f,
            60f,
            10f,
            180f,
            0f
        };

        foreach (float survivalTime in times)
        {
            yield return LoadResultScene(survivalTime);

            AssertBackgroundState(
                survivalTime >= 60f);

            LogAssert.NoUnexpectedReceived();
        }
    }

    // ----------------------------------------
    // UI検証
    // ----------------------------------------

    private void SimulateFocusGain()
    {
        MethodInfo focusMethod = _resultManager
            .GetType()
            .GetMethod("OnApplicationFocus", FieldFlags);

        Assert.That(
            focusMethod,
            Is.Not.Null,
            "OnApplicationFocusが見つかりません。");

        focusMethod.Invoke(
            _resultManager,
            new object[] { true });
    }

    private IEnumerator VerifyResultUI(
        float survivalTime,
        bool expectedGameClear)
    {
        yield return LoadResultScene(survivalTime);

        AssertBackgroundState(expectedGameClear);

        TMP_Text survivalText =
            (TMP_Text)GetField("_survivalTimeText");

        TMP_Text rankingText =
            (TMP_Text)GetField("_rankingText");

        Button retryButton =
            (Button)GetField("_retryButton");

        Button titleButton =
            (Button)GetField("_backToTitleButton");

        Assert.That(survivalText, Is.Not.Null);
        Assert.That(rankingText, Is.Not.Null);
        Assert.That(retryButton, Is.Not.Null);
        Assert.That(titleButton, Is.Not.Null);

        double deadline =
            Time.realtimeSinceStartupAsDouble +
            TimeoutSeconds;

        // 表示完了後、入力ロックが解除されるまで待機する。
        while (!retryButton.IsInteractable() ||
            !titleButton.IsInteractable())
        {
            // UI表示の検証中に実環境のフォーカス喪失が届いた場合だけ復帰を模擬する。
            // 毎フレーム復帰を通知すると無入力時間も毎回リセットされる。
            if (!Application.isFocused && !(bool)GetField("_hasApplicationFocus"))
            {
                SimulateFocusGain();
            }

            if (Time.realtimeSinceStartupAsDouble >= deadline)
            {
                Mouse mouse = Mouse.current;

                string mouseState = mouse == null
                    ? "未接続"
                    : $"IsPressed={mouse.leftButton.isPressed}";

                double quietElapsed =
                    Time.unscaledTimeAsDouble -
                    (double)GetField("_lastInputTime");

                Image inputBlocker =
                    (Image)GetField("_inputBlocker");

                Assert.Fail(
                    "ボタンの入力ロックが解除されませんでした。\n" +
                    $"State: {GetField("_state")}\n" +
                    $"ManagerHasFocus: " +
                    $"{GetField("_hasApplicationFocus")}\n" +
                    $"ApplicationIsFocused: {Application.isFocused}\n" +
                    $"Mouse: {mouseState}\n" +
                    $"QuietElapsed: {quietElapsed:F3}s\n" +
                    $"QuietDuration: " +
                    $"{GetField("_inputQuietDuration")}s\n" +
                    $"RetryInteractable: {retryButton.interactable}\n" +
                    $"TitleInteractable: {titleButton.interactable}\n" +
                    $"InputBlockerActive: " +
                    $"{inputBlocker.gameObject.activeInHierarchy}");
            }

            AssertBackgroundState(expectedGameClear);

            yield return null;
        }

        Assert.That(
            survivalText.text,
            Is.EqualTo(
                $"{survivalTime:F2}秒"));

        Assert.That(
            rankingText.transform.parent.Find("RankingLabel").GetComponent<TMP_Text>().text,
            Is.EqualTo("ランキング"));

        Assert.That(
            rankingText.GetParsedText(),
            Does.Contain($"{survivalTime:F2}秒"));

        Assert.That(retryButton.enabled, Is.True);
        Assert.That(titleButton.enabled, Is.True);

        deadline =
            Time.realtimeSinceStartupAsDouble +
            TimeoutSeconds;

        // 表示完了と入力受付開始は異なるため、
        // ボタンの入力ロック解除を個別に待機する。
        while (!retryButton.IsInteractable() ||
            !titleButton.IsInteractable())
        {
            Assert.That(
                Time.realtimeSinceStartupAsDouble,
                Is.LessThan(deadline),
                "ボタンの入力ロックが解除されませんでした。");

            AssertBackgroundState(expectedGameClear);

            yield return null;
        }

        Assert.That(
            GetField("_state").ToString(),
            Is.EqualTo("Ready"));

        AssertBackgroundState(expectedGameClear);

        // 表示完了後に遅れて発生する例外も確認する。
        yield return null;

        LogAssert.NoUnexpectedReceived();
    }

    // ----------------------------------------
    // Scene読み込み
    // ----------------------------------------

    private IEnumerator LoadResultScene(float survivalTime)
    {
        PlayerPrefs.SetFloat(
            SurvivalTimeKey,
            survivalTime);

        PlayerPrefs.Save();

        yield return OpenResultScene();
    }

    private IEnumerator OpenResultScene()
    {
        AsyncOperation operation =
            SceneManager.LoadSceneAsync(
                SceneName,
                LoadSceneMode.Single);

        Assert.That(operation, Is.Not.Null,
            "ResultSceneを読み込めません。");

        float deadline =
            Time.realtimeSinceStartup + TimeoutSeconds;

        while (!operation.isDone)
        {
            Assert.That(
                Time.realtimeSinceStartup,
                Is.LessThan(deadline),
                "ResultSceneの読み込みがタイムアウトしました。");

            yield return null;
        }

        yield return null;

        Scene scene = SceneManager.GetActiveScene();

        Assert.That(scene.name, Is.EqualTo(SceneName));

        Type managerType = Type.GetType(
            "ResultManager, Assembly-CSharp");

        Assert.That(managerType, Is.Not.Null);

        List<Component> managers = new List<Component>();

        foreach (GameObject root
            in scene.GetRootGameObjects())
        {
            managers.AddRange(
                root.GetComponentsInChildren(
                    managerType, true));
        }

        Assert.That(
            managers.Count,
            Is.EqualTo(1));

        _resultManager = managers[0];

        SimulateFocusGain();

        _gameOverRoot =
            (GameObject)GetField("_gameOverBackgroundRoot");

        _gameClearRoot =
            (GameObject)GetField("_gameClearBackgroundRoot");

        Assert.That(_gameOverRoot, Is.Not.Null);
        Assert.That(_gameClearRoot, Is.Not.Null);
    }

    // ----------------------------------------
    // 背景状態
    // ----------------------------------------

    private void AssertBackgroundState(bool isGameClear)
    {
        Assert.That(
            _gameOverRoot.activeSelf,
            Is.EqualTo(!isGameClear));

        Assert.That(
            _gameClearRoot.activeSelf,
            Is.EqualTo(isGameClear));

        Assert.That(
            _gameOverRoot.activeInHierarchy,
            Is.EqualTo(!isGameClear));

        Assert.That(
            _gameClearRoot.activeInHierarchy,
            Is.EqualTo(isGameClear));

        Assert.That(
            _gameOverRoot.activeInHierarchy ^
            _gameClearRoot.activeInHierarchy,
            Is.True);
    }

    // ----------------------------------------
    // ランキング
    // ----------------------------------------

    private static void SetRanking(params float[] scores)
    {
        Assert.That(scores.Length, Is.EqualTo(5));

        for (int i = 0; i < scores.Length; i++)
        {
            PlayerPrefs.SetFloat(
                $"V3_Rank{i + 1}", scores[i]);
        }

        PlayerPrefs.Save();
    }

    private static void AssertRanking(
        params float[] expectedScores)
    {
        Assert.That(
            expectedScores.Length,
            Is.EqualTo(5));

        float previous = float.PositiveInfinity;

        for (int i = 0; i < expectedScores.Length; i++)
        {
            string key = $"V3_Rank{i + 1}";

            Assert.That(PlayerPrefs.HasKey(key), Is.True);

            float actualScore = PlayerPrefs.GetFloat(key);

            Assert.That(
                actualScore,
                Is.EqualTo(expectedScores[i]),
                $"V3_Rank{i + 1}が不正です。");

            Assert.That(
                actualScore,
                Is.LessThanOrEqualTo(previous),
                "ランキングが降順になっていません。");

            previous = actualScore;
        }
    }

    // ----------------------------------------
    // PlayerPrefsのバックアップ
    // ----------------------------------------

    private void BackupKey(string key)
    {
        if (PlayerPrefs.HasKey(key))
        {
            _savedValues[key] =
                PlayerPrefs.GetFloat(key);
        }
        else
        {
            _missingKeys.Add(key);
        }
    }

    private object GetField(string name)
    {
        FieldInfo field = _resultManager.GetType()
            .GetField(name, FieldFlags);

        Assert.That(field, Is.Not.Null,
            $"フィールド{name}が見つかりません。");

        return field.GetValue(_resultManager);
    }
}