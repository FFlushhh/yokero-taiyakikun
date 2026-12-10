/*
 * ResultBackgroundPlayModeTests.cs
 *
 * 【テスト対象】
 * ResultScene
 * ResultManager
 * ResultSceneEntrance
 *
 * 【目的】
 * 実際のScene読み込み時に背景が正しく選択され、
 * 既存のリザルト機能が維持されることを保証する。
 *
 * 【主なテスト内容】
 * - PlayerPrefsを利用した背景判定
 * - 60秒付近の境界値
 * - 生存時間の表示
 * - ランキング更新
 * - 共通UIとボタンの表示
 * - 連続したResultScene読み込み
 * - PlayerPrefs未保存時の動作
 *
 * 【テスト方式】
 * Play Mode / Unity Test Framework
 */

using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;

public sealed class ResultBackgroundPlayModeTests
{
    private const string SceneName = "ResultScene";
    private const string SurvivalTimeKey =
        "LastSurvivalTime";

    private const float TimeoutSeconds = 20f;

    private const BindingFlags FieldFlags =
        BindingFlags.Instance |
        BindingFlags.Public |
        BindingFlags.NonPublic;

    private readonly Dictionary<string, float> _savedValues =
        new Dictionary<string, float>();

    private readonly HashSet<string> _missingKeys =
        new HashSet<string>();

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
            BackupKey($"Rank{i}");

            PlayerPrefs.SetFloat($"Rank{i}", 0f);
        }

        PlayerPrefs.Save();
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
            (float)GetField("lastTime");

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
            (float)GetField("lastTime"),
            Is.EqualTo(0f));

        TMP_Text survivalText =
            (TMP_Text)GetField("survivalTimeText");

        Assert.That(
            survivalText.text,
            Is.EqualTo($"Survival Time: {0f:F2}s"));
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

    private IEnumerator VerifyResultUI(
        float survivalTime,
        bool expectedGameClear)
    {
        yield return LoadResultScene(survivalTime);

        AssertBackgroundState(expectedGameClear);

        TMP_Text survivalText =
            (TMP_Text)GetField("survivalTimeText");

        TMP_Text rankingText =
            (TMP_Text)GetField("rankingText");

        Button retryButton =
            (Button)GetField("retryButton");

        Button titleButton =
            (Button)GetField("backToTitleButton");

        Assert.That(survivalText, Is.Not.Null);
        Assert.That(rankingText, Is.Not.Null);
        Assert.That(retryButton, Is.Not.Null);
        Assert.That(titleButton, Is.Not.Null);

        float deadline =
            Time.realtimeSinceStartup + TimeoutSeconds;

        // フェード解除・ランキング演出・ボタン表示を待つ。
        while (
            !survivalText.gameObject.activeInHierarchy ||
            !rankingText.gameObject.activeInHierarchy ||
            !retryButton.gameObject.activeInHierarchy ||
            !titleButton.gameObject.activeInHierarchy)
        {
            Assert.That(
                Time.realtimeSinceStartup,
                Is.LessThan(deadline),
                "リザルトUIの表示がタイムアウトしました。");

            // 演出途中でも背景が変化しないことを確認する。
            AssertBackgroundState(expectedGameClear);

            yield return null;
        }

        Assert.That(
            survivalText.text,
            Is.EqualTo(
                $"Survival Time: {survivalTime:F2}s"));

        Assert.That(
            rankingText.text,
            Does.Contain("Ranking"));

        Assert.That(
            rankingText.text,
            Does.Contain($"{survivalTime:F2}s"));

        Assert.That(retryButton.enabled, Is.True);
        Assert.That(titleButton.enabled, Is.True);

        Assert.That(
            retryButton.IsInteractable(),
            Is.True);

        Assert.That(
            titleButton.IsInteractable(),
            Is.True);

        Assert.That(
            (bool)GetField("_presentationStarted"),
            Is.True);

        AssertBackgroundState(expectedGameClear);

        // 演出による遅延エラーも確認する。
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
                $"Rank{i + 1}", scores[i]);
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
            string key = $"Rank{i + 1}";

            Assert.That(PlayerPrefs.HasKey(key), Is.True);

            float actualScore = PlayerPrefs.GetFloat(key);

            Assert.That(
                actualScore,
                Is.EqualTo(expectedScores[i]),
                $"Rank{i + 1}が不正です。");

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