/*
 * ResultBackgroundEditModeTests.cs
 *
 * 【テスト対象】
 * ResultManager.UpdateResultBackground()
 *
 * 【目的】
 * 生存時間に応じたリザルト背景の切り替え処理が
 * 正しく動作することを検証する。
 *
 * 【主なテスト内容】
 * - 60秒を境界とするゲームクリア判定
 * - 背景の排他制御
 * - 初期表示状態に依存しない背景選択
 * - 子オブジェクトの表示状態の維持
 * - 背景のTransformの維持
 * - 繰り返し実行時の安定性
 * - カスタムクリア条件への対応
 * - 背景参照の未設定および重複設定
 *
 * 【テスト方式】
 * Edit Mode / NUnit
 *
 * ※テスト用GameObjectを生成し、リフレクションを利用して
 *   背景切り替え処理を単独で検証する。
 */

using System;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

public sealed class ResultBackgroundEditModeTests
{
    private const BindingFlags FieldFlags =
        BindingFlags.Instance |
        BindingFlags.Public |
        BindingFlags.NonPublic;

    private GameObject _managerObject;
    private GameObject _backgroundParent;
    private GameObject _gameOverRoot;
    private GameObject _gameClearRoot;

    private Component _resultManager;
    private MethodInfo _updateBackgroundMethod;

    [SetUp]
    public void SetUp()
    {
        Type managerType = Type.GetType(
            "ResultManager, Assembly-CSharp");

        Assert.That(managerType, Is.Not.Null,
            "ResultManagerが見つかりません。");

        // Awakeによる既存UI処理を実行させない。
        _managerObject = new GameObject(
            "TestResultManager");

        _managerObject.SetActive(false);

        _resultManager =
            _managerObject.AddComponent(managerType);

        _backgroundParent = new GameObject(
            "ResultBackgroundRoot");

        _gameOverRoot = CreateChild(
            _backgroundParent, "GameOverBackgroundRoot");

        _gameClearRoot = CreateChild(
            _backgroundParent, "GameClearBackgroundRoot");

        SetField(
            "_gameOverBackgroundRoot",
            _gameOverRoot);

        SetField(
            "_gameClearBackgroundRoot",
            _gameClearRoot);

        SetField("_gameClearTime", 60f);

        _updateBackgroundMethod =
            managerType.GetMethod(
                "UpdateResultBackground",
                FieldFlags);

        Assert.That(_updateBackgroundMethod, Is.Not.Null,
            "UpdateResultBackgroundが見つかりません。");
    }

    [TearDown]
    public void TearDown()
    {
        if (_managerObject != null)
        {
            UnityEngine.Object.DestroyImmediate(
                _managerObject);
        }

        if (_backgroundParent != null)
        {
            UnityEngine.Object.DestroyImmediate(
                _backgroundParent);
        }
    }

    // ----------------------------------------
    // 境界値テスト
    // ----------------------------------------

    [TestCase(-1f, false)]
    [TestCase(0f, false)]
    [TestCase(1f, false)]
    [TestCase(30f, false)]
    [TestCase(59f, false)]
    [TestCase(59.99f, false)]
    [TestCase(59.999f, false)]
    [TestCase(60f, true)]
    [TestCase(60.001f, true)]
    [TestCase(60.01f, true)]
    [TestCase(90f, true)]
    [TestCase(179.99f, true)]
    [TestCase(180f, true)]
    public void SurvivalTime_SelectsCorrectBackground(
        float survivalTime,
        bool expectedGameClear)
    {
        ApplySurvivalTime(survivalTime);

        AssertBackgroundState(expectedGameClear);
    }

    // ----------------------------------------
    // 背景の排他制御
    // ----------------------------------------

    [TestCase(true, true, 30f, false)]
    [TestCase(true, true, 90f, true)]
    [TestCase(false, false, 30f, false)]
    [TestCase(false, false, 90f, true)]
    [TestCase(true, false, 90f, true)]
    [TestCase(false, true, 30f, false)]
    public void InitialBackgroundState_DoesNotAffectResult(
        bool initialGameOver,
        bool initialGameClear,
        float survivalTime,
        bool expectedGameClear)
    {
        _gameOverRoot.SetActive(initialGameOver);
        _gameClearRoot.SetActive(initialGameClear);

        ApplySurvivalTime(survivalTime);

        AssertBackgroundState(expectedGameClear);
    }

    [Test]
    public void RepeatedSwitching_RemainsExclusive()
    {
        for (int i = 0; i < 100; i++)
        {
            ApplySurvivalTime(59.99f);

            AssertBackgroundState(false);

            ApplySurvivalTime(60f);

            AssertBackgroundState(true);
        }
    }

    [TestCase(30f, false)]
    [TestCase(90f, true)]
    public void SameResultAppliedRepeatedly_RemainsStable(
        float survivalTime,
        bool expectedGameClear)
    {
        for (int i = 0; i < 10; i++)
        {
            ApplySurvivalTime(survivalTime);

            AssertBackgroundState(expectedGameClear);
        }
    }

    // ----------------------------------------
    // 子オブジェクトの制御
    // ----------------------------------------

    [Test]
    public void SwitchingBackgrounds_SwitchesAllActiveChildren()
    {
        GameObject overDecoration = CreateChild(
            _gameOverRoot, "GameOverDecoration");

        GameObject clearDecoration = CreateChild(
            _gameClearRoot, "GameClearDecoration");

        GameObject clearNestedDecoration = CreateChild(
            clearDecoration, "NestedDecoration");

        ApplySurvivalTime(30f);

        Assert.That(
            overDecoration.activeInHierarchy, Is.True);

        Assert.That(
            clearDecoration.activeInHierarchy, Is.False);

        Assert.That(
            clearNestedDecoration.activeInHierarchy,
            Is.False);

        ApplySurvivalTime(90f);

        Assert.That(
            overDecoration.activeInHierarchy, Is.False);

        Assert.That(
            clearDecoration.activeInHierarchy, Is.True);

        Assert.That(
            clearNestedDecoration.activeInHierarchy,
            Is.True);
    }

    [Test]
    public void SwitchingBackgrounds_PreservesDisabledChildren()
    {
        GameObject disabledDecoration = CreateChild(
            _gameClearRoot, "DisabledDecoration");

        disabledDecoration.SetActive(false);

        ApplySurvivalTime(30f);
        ApplySurvivalTime(90f);

        Assert.That(
            disabledDecoration.activeSelf, Is.False);

        Assert.That(
            disabledDecoration.activeInHierarchy, Is.False);
    }

    [Test]
    public void SwitchingBackgrounds_PreservesLocalTransforms()
    {
        GameObject overDecoration = CreateChild(
            _gameOverRoot, "OverDecoration");

        GameObject clearDecoration = CreateChild(
            _gameClearRoot, "ClearDecoration");

        GameObject[] targets =
        {
            _backgroundParent,
            _gameOverRoot,
            _gameClearRoot,
            overDecoration,
            clearDecoration
        };

        // 素材ごとに異なる配置を設定する。
        overDecoration.transform.localPosition =
            new Vector3(-4f, -2f, 0f);

        clearDecoration.transform.localPosition =
            new Vector3(3f, 1f, 0f);

        clearDecoration.transform.localRotation =
            Quaternion.Euler(0f, 0f, 25f);

        clearDecoration.transform.localScale =
            new Vector3(1.5f, 0.8f, 1f);

        Vector3[] positions = new Vector3[targets.Length];
        Quaternion[] rotations =
            new Quaternion[targets.Length];
        Vector3[] scales = new Vector3[targets.Length];

        for (int i = 0; i < targets.Length; i++)
        {
            Transform target = targets[i].transform;

            positions[i] = target.localPosition;
            rotations[i] = target.localRotation;
            scales[i] = target.localScale;
        }

        ApplySurvivalTime(30f);
        ApplySurvivalTime(90f);
        ApplySurvivalTime(30f);

        for (int i = 0; i < targets.Length; i++)
        {
            Transform target = targets[i].transform;

            Assert.That(
                target.localPosition,
                Is.EqualTo(positions[i]),
                $"{target.name}のPositionが変更されました。");

            Assert.That(
                Quaternion.Angle(
                    target.localRotation, rotations[i]),
                Is.LessThan(0.01f),
                $"{target.name}のRotationが変更されました。");

            Assert.That(
                target.localScale,
                Is.EqualTo(scales[i]),
                $"{target.name}のScaleが変更されました。");
        }
    }

    // ----------------------------------------
    // クリア判定時間の変更
    // ----------------------------------------

    [TestCase(30f, 29.99f, false)]
    [TestCase(30f, 30f, true)]
    [TestCase(120f, 119.99f, false)]
    [TestCase(120f, 120f, true)]
    public void CustomClearTime_IsRespected(
        float clearTime,
        float survivalTime,
        bool expectedGameClear)
    {
        SetField("_gameClearTime", clearTime);

        ApplySurvivalTime(survivalTime);

        AssertBackgroundState(expectedGameClear);
    }

    // ----------------------------------------
    // 異常系
    // ----------------------------------------

    [TestCase(true, false)]
    [TestCase(false, true)]
    [TestCase(true, true)]
    public void MissingBackgroundReference_LogsError(
        bool removeGameOver,
        bool removeGameClear)
    {
        if (removeGameOver)
        {
            SetField("_gameOverBackgroundRoot", null);
        }

        if (removeGameClear)
        {
            SetField("_gameClearBackgroundRoot", null);
        }

        LogAssert.Expect(
            LogType.Error,
            "ResultManager: 背景オブジェクトが未設定です。");

        Assert.DoesNotThrow(
            () => ApplySurvivalTime(60f));
    }

    [Test]
    public void SameBackgroundReference_LogsError()
    {
        SetField(
            "_gameClearBackgroundRoot",
            _gameOverRoot);

        LogAssert.Expect(
            LogType.Error,
            "ResultManager: 同一の背景オブジェクトが設定されています。");

        Assert.DoesNotThrow(
            () => ApplySurvivalTime(60f));
    }

    // ----------------------------------------
    // テスト用補助メソッド
    // ----------------------------------------

    private static readonly Type Record = Type.GetType("SurvivalRecord, Assembly-CSharp", true);

    private static int ToCentiseconds(float seconds) =>
        (int)Record.GetMethod("ToCentiseconds", BindingFlags.Static | BindingFlags.NonPublic)
            .Invoke(null, new object[] { seconds });

    [TestCase(-1f, 0, "0.00")]
    [TestCase(0.53f, 53, "0.53")]
    [TestCase(59.99f, 5999, "59.99")]
    [TestCase(59.996f, 5999, "59.99")]
    [TestCase(59.999f, 5999, "59.99")]
    [TestCase(60f, 6000, "60.00")]
    [TestCase(179.99f, 17999, "179.99")]
    [TestCase(180f, 18000, "180.00")]
    [TestCase(181f, 18000, "180.00")]
    public void Record_TruncatesAndCapsBeforeFormatting(float seconds, int expected, string text)
    {
        int score = ToCentiseconds(seconds);
        Assert.That(score, Is.EqualTo(expected));
        Assert.That(Record.GetMethod("Format", BindingFlags.Static | BindingFlags.NonPublic)
            .Invoke(null, new object[] { score }), Is.EqualTo(text));
    }

    [Test]
    public void Record_PreservesEveryCentisecondBoundary()
    {
        for (int i = 0; i <= 18000; i++)
        {
            float boundary = (float)(i / 100d);
            Assert.That(ToCentiseconds(boundary), Is.EqualTo(i));
            if (i > 0)
                Assert.That(ToCentiseconds(boundary - 0.0001f), Is.EqualTo(i - 1));
        }
    }

    private void ApplySurvivalTime(float survivalTime)
    {
        SetField("_lastTime", ToCentiseconds(survivalTime));

        _updateBackgroundMethod.Invoke(
            _resultManager, null);
    }

    private void AssertBackgroundState(bool isGameClear)
    {
        Assert.That(
            _gameOverRoot.activeSelf,
            Is.EqualTo(!isGameClear),
            "ゲームオーバー背景の表示状態が不正です。");

        Assert.That(
            _gameClearRoot.activeSelf,
            Is.EqualTo(isGameClear),
            "ゲームクリア背景の表示状態が不正です。");

        Assert.That(
            _gameOverRoot.activeInHierarchy,
            Is.EqualTo(!isGameClear));

        Assert.That(
            _gameClearRoot.activeInHierarchy,
            Is.EqualTo(isGameClear));

        Assert.That(
            _gameOverRoot.activeSelf ^
            _gameClearRoot.activeSelf,
            Is.True,
            "必ず片方の背景だけが有効になる必要があります。");
    }

    private void SetField(string name, object value)
    {
        FieldInfo field =
            _resultManager.GetType().GetField(
                name, FieldFlags);

        Assert.That(field, Is.Not.Null,
            $"フィールド{name}が見つかりません。");

        field.SetValue(_resultManager, value);
    }

    private static GameObject CreateChild(
        GameObject parent,
        string name)
    {
        GameObject child = new GameObject(name);

        child.transform.SetParent(
            parent.transform, false);

        return child;
    }
}