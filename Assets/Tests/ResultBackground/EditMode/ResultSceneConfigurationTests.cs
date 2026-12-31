/*
 * ResultSceneConfigurationTests.cs
 *
 * 【テスト対象】
 * Assets/Scenes/ResultScene.unity
 * ResultManager
 * ResultSceneEntrance
 * EventSystem / InputSystemUIInputModule
 *
 * 【目的】
 * 背景切り替えおよびリザルト表示演出に必要なScene設定が
 * 正しく構成されていることを検証する。
 * Inspector参照の欠落や入力遮断用UIの設定不備による
 * 実行時エラーおよび誤操作を防止する。
 *
 * 【主なテスト内容】
 * - ResultManagerと背景オブジェクトの参照
 * - ゲームクリア条件
 * - 背景の親子関係およびTransform設定
 * - SpriteRendererとSpriteの設定
 * - 背景の初期表示状態
 * - 背景と共通UIの分離
 * - Missing Scriptの有無
 * - 旧背景の無効化
 * - ResultSceneEntranceの参照設定
 * - リザルト表示演出の待機時間
 * - InputBlockerの設定および画面全体の入力遮断
 * - InputSystemUIInputModuleの設定
 * - 日本語見出しと表示パネルの参照・配置
 * - ランキング見出しの中央揃え
 * - ボタンのUnityEvent設定
 *
 * 【テスト方式】
 * Edit Mode / NUnit
 *
 * ※実際のResultSceneを読み込み、Inspectorの設定および
 *   オブジェクト間の参照関係を検証する。
 */

using System;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using TMPro;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

public sealed class ResultSceneConfigurationTests
{
    private const string ScenePath =
        "Assets/Scenes/ResultScene.unity";

    private const BindingFlags FieldFlags =
        BindingFlags.Instance |
        BindingFlags.Public |
        BindingFlags.NonPublic;

    private Scene _scene;
    private bool _openedScene;

    private Component _resultManager;

    private GameObject _backgroundParent;
    private GameObject _gameOverRoot;
    private GameObject _gameClearRoot;

    [SetUp]
    public void SetUp()
    {
        _openedScene = false;

        _scene = SceneManager.GetSceneByPath(ScenePath);

        if (!_scene.IsValid() || !_scene.isLoaded)
        {
            _scene = EditorSceneManager.OpenScene(
                ScenePath,
                OpenSceneMode.Additive);

            _openedScene = true;
        }

        Assert.That(_scene.IsValid(), Is.True);
        Assert.That(_scene.isLoaded, Is.True);

        Assert.That(_scene.isDirty, Is.False,
            "ResultSceneを保存してからテストを実行してください。");

        Type managerType = Type.GetType(
            "ResultManager, Assembly-CSharp");

        Assert.That(managerType, Is.Not.Null);

        Component[] managers = _scene
            .GetRootGameObjects()
            .SelectMany(root =>
                root.GetComponentsInChildren(
                    managerType, true))
            .ToArray();

        Assert.That(managers.Length, Is.EqualTo(1),
            "ResultManagerは1つだけ存在する必要があります。");

        _resultManager = managers[0];

        _backgroundParent = FindUniqueObject(
            "ResultBackgroundRoot");

        _gameOverRoot = FindUniqueObject(
            "GameOverBackgroundRoot");

        _gameClearRoot = FindUniqueObject(
            "GameClearBackgroundRoot");
    }

    [TearDown]
    public void TearDown()
    {
        // テストが開いたSceneだけを閉じる。
        if (_openedScene &&
            _scene.IsValid() &&
            _scene.isLoaded)
        {
            EditorSceneManager.CloseScene(
                _scene, true);
        }

        _openedScene = false;
    }

    // ----------------------------------------
    // Inspector参照
    // ----------------------------------------

    [Test]
    public void ResultManager_ReferencesCorrectBackgrounds()
    {
        Assert.That(
            GetField("_gameOverBackgroundRoot"),
            Is.SameAs(_gameOverRoot));

        Assert.That(
            GetField("_gameClearBackgroundRoot"),
            Is.SameAs(_gameClearRoot));

        Assert.That(
            _gameOverRoot,
            Is.Not.SameAs(_gameClearRoot));
    }

    [Test]
    public void ClearTime_IsExactlySixtySeconds()
    {
        float clearTime =
            (float)GetField("_gameClearTime");

        Assert.That(clearTime, Is.EqualTo(60f));

        Assert.That(float.IsNaN(clearTime), Is.False);
        Assert.That(float.IsInfinity(clearTime), Is.False);
    }

    [Test]
    public void ResultManager_IsEnabled()
    {
        Assert.That(
            _resultManager.gameObject.activeInHierarchy,
            Is.True);

        Behaviour behaviour = _resultManager as Behaviour;

        Assert.That(behaviour, Is.Not.Null);
        Assert.That(behaviour.enabled, Is.True);
    }

    // ----------------------------------------
    // Hierarchy
    // ----------------------------------------

    [Test]
    public void BackgroundRoots_AreSiblings()
    {
        Assert.That(
            _gameOverRoot.transform.parent,
            Is.SameAs(_backgroundParent.transform));

        Assert.That(
            _gameClearRoot.transform.parent,
            Is.SameAs(_backgroundParent.transform));

        Assert.That(
            _gameOverRoot.transform.IsChildOf(
                _gameClearRoot.transform),
            Is.False);

        Assert.That(
            _gameClearRoot.transform.IsChildOf(
                _gameOverRoot.transform),
            Is.False);
    }

    [Test]
    public void BackgroundParent_IsActive()
    {
        Assert.That(
            _backgroundParent.activeInHierarchy,
            Is.True);
    }

    [Test]
    public void BackgroundRoots_HaveExpectedInitialState()
    {
        Assert.That(
            _gameOverRoot.activeSelf,
            Is.True);

        Assert.That(
            _gameClearRoot.activeSelf,
            Is.False);
    }

    [Test]
    public void ResultManager_IsOutsideBothBackgroundRoots()
    {
        Assert.That(
            IsInsideBackground(
                _resultManager.transform),
            Is.False);
    }

    // ----------------------------------------
    // Transform
    // ----------------------------------------

    [Test]
    public void BackgroundParent_HasIdentityTransform()
    {
        AssertIdentityTransform(
            _backgroundParent.transform);

        Assert.That(
            _backgroundParent.transform.position,
            Is.EqualTo(Vector3.zero),
            "背景全体のワールド座標がずれています。");
    }

    [Test]
    public void GameOverRoot_HasIdentityTransform()
    {
        AssertIdentityTransform(
            _gameOverRoot.transform);
    }

    [Test]
    public void GameClearRoot_HasIdentityTransform()
    {
        AssertIdentityTransform(
            _gameClearRoot.transform);
    }

    // ----------------------------------------
    // 背景画像と素材
    // ----------------------------------------

    [Test]
    public void BaseBackgrounds_HaveValidDistinctSprites()
    {
        SpriteRenderer overRenderer =
            GetBaseRenderer(
                _gameOverRoot,
                "BG_Base_GameOver");

        SpriteRenderer clearRenderer =
            GetBaseRenderer(
                _gameClearRoot,
                "BG_Base_GameClear");

        Assert.That(
            overRenderer.sprite,
            Is.Not.SameAs(clearRenderer.sprite),
            "両方に同じ背景Spriteが設定されています。");
    }

    [Test]
    public void BackgroundRoots_HaveAtLeastOneSpriteRenderer()
    {
        Assert.That(
            _gameOverRoot
                .GetComponentsInChildren<SpriteRenderer>(true)
                .Length,
            Is.GreaterThan(0));

        Assert.That(
            _gameClearRoot
                .GetComponentsInChildren<SpriteRenderer>(true)
                .Length,
            Is.GreaterThan(0));
    }

    [Test]
    public void BaseBackgrounds_AreCentered()
    {
        SpriteRenderer overRenderer =
            GetBaseRenderer(
                _gameOverRoot,
                "BG_Base_GameOver");

        SpriteRenderer clearRenderer =
            GetBaseRenderer(
                _gameClearRoot,
                "BG_Base_GameClear");

        AssertCentered(overRenderer);
        AssertCentered(clearRenderer);
    }

    [Test]
    public void Backgrounds_HaveNoMissingScripts()
    {
        AssertNoMissingScripts(_backgroundParent);
    }

    [Test]
    public void LegacyBackgrounds_AreNotVisible()
    {
        string[] legacyNames =
        {
            "BG_Base_old",
            "orig_big_0"
        };

        foreach (Transform item in GetAllTransforms())
        {
            if (!legacyNames.Contains(item.name))
            {
                continue;
            }

            Assert.That(
                item.gameObject.activeSelf,
                Is.False,
                $"{item.name}が有効になっています。");
        }
    }

    // ----------------------------------------
    // 共通UIとの分離
    // ----------------------------------------

    [TestCase("_survivalTimeText")]
    [TestCase("_rankingText")]
    [TestCase("_retryButton")]
    [TestCase("_backToTitleButton")]
    [TestCase("_inputBlocker")]
    public void SharedUI_IsAssignedAndOutsideBackgrounds(
        string fieldName)
    {
        Component ui = GetField(fieldName) as Component;

        Assert.That(ui, Is.Not.Null,
            $"{fieldName}が設定されていません。");

        Assert.That(
            IsInsideBackground(ui.transform),
            Is.False,
            $"{fieldName}が背景切り替えの影響を受けます。");

        Canvas canvas =
            ui.GetComponentInParent<Canvas>(true);

        Assert.That(canvas, Is.Not.Null,
            $"{fieldName}がCanvasの配下にありません。");
    }

    [Test]
    public void ResultSceneEntrance_IsCorrectlyConfigured()
    {
        Type entranceType = Type.GetType(
            "ResultSceneEntrance, Assembly-CSharp");

        Assert.That(entranceType, Is.Not.Null);

        Component[] entrances = _scene
            .GetRootGameObjects()
            .SelectMany(root =>
                root.GetComponentsInChildren(
                    entranceType, true))
            .ToArray();

        Assert.That(entrances.Length, Is.EqualTo(1));

        Component entrance = entrances[0];

        Assert.That(
            entrance.gameObject.activeInHierarchy,
            Is.True);

        Assert.That(
            ((Behaviour)entrance).enabled,
            Is.True);

        Assert.That(
            ReadField(entrance, "_resultManager"),
            Is.SameAs(_resultManager));

        Component overlay =
            ReadField(entrance, "_transitionOverlay")
                as Component;

        Assert.That(overlay, Is.Not.Null);

        Assert.That(
            IsInsideBackground(overlay.transform),
            Is.False,
            "フェード用Overlayが背景の子になっています。");

        Assert.That(
            IsInsideBackground(entrance.transform),
            Is.False);
    }

    // ----------------------------------------
    // リザルト表示演出
    // ----------------------------------------

    [TestCase("_showRankingDelay")]
    [TestCase("_showButtonsDelay")]
    [TestCase("_highlightDuration")]
    public void PresentationDelay_IsFiniteAndNonNegative(
        string fieldName)
    {
        float duration = (float)GetField(fieldName);

        Assert.That(float.IsNaN(duration), Is.False);
        Assert.That(float.IsInfinity(duration), Is.False);

        Assert.That(
            duration,
            Is.GreaterThanOrEqualTo(0f),
            $"{fieldName}に負の値が設定されています。");
    }
    [TestCase("_survivalTimePanel", "_survivalTimeText",
        "SurvivalTimeLabel", "今回のきろく")]
    [TestCase("_rankingPanel", "_rankingText",
        "RankingLabel", "ランキング")]
    public void PresentationPanel_ContainsLabelAndValue(
        string panelField, string textField, string labelName,
        string expectedLabel)
    {
        GameObject panel = GetField(panelField) as GameObject;
        TMP_Text value = GetField(textField) as TMP_Text;

        Assert.That(panel, Is.Not.Null);
        Assert.That(value, Is.Not.Null);
        Assert.That(value.transform.parent, Is.SameAs(panel.transform));
        Assert.That(IsInsideBackground(panel.transform), Is.False);

        Transform labelTransform = panel.transform.Find(labelName);
        Assert.That(labelTransform, Is.Not.Null);

        TMP_Text label = labelTransform.GetComponent<TMP_Text>();
        Assert.That(label, Is.Not.Null);
        Assert.That(label.text, Is.EqualTo(expectedLabel));
        Assert.That(label.gameObject.activeSelf, Is.True);
        Assert.That(value.gameObject.activeSelf, Is.True);
        Assert.That(label.raycastTarget, Is.False);
        Assert.That(value.raycastTarget, Is.False);
        Assert.That(label.font, Is.Not.Null);
        Assert.That(value.font, Is.SameAs(label.font));
    }

    [Test]
    public void ResultColumns_AlignTimeAndRankingWithButtons()
    {
        var record = (TMP_Text)GetField("_survivalTimeText");
        var ranking = (TMP_Text)GetField("_rankingText");
        var retry = (Button)GetField("_retryButton");
        var title = (Button)GetField("_backToTitleButton");
        var canvas = (RectTransform)record.GetComponentInParent<Canvas>().transform;

        Vector2 Center(RectTransform rect) =>
            (Vector2)canvas.InverseTransformPoint(rect.TransformPoint(rect.rect.center))
            - canvas.rect.center;

        Vector2 left = Center(record.rectTransform);
        var rankingLabel = FindUniqueObject("RankingLabel").GetComponent<TMP_Text>();
        Vector2 right = Center(rankingLabel.rectTransform);
        Vector2 retryCenter = Center((RectTransform)retry.transform);
        Vector2 titleCenter = Center((RectTransform)title.transform);

        Assert.That(left.x, Is.EqualTo(-right.x).Within(0.01f));
        Assert.That(record.horizontalAlignment, Is.EqualTo(HorizontalAlignmentOptions.Center));
        Assert.That(retryCenter.x, Is.EqualTo(left.x).Within(0.01f));
        Assert.That(titleCenter.x, Is.EqualTo(right.x).Within(0.01f));
        Assert.That(retryCenter.y, Is.EqualTo(titleCenter.y).Within(0.01f));

        Assert.That(ranking.horizontalAlignment, Is.EqualTo(HorizontalAlignmentOptions.Center));
        Assert.That(rankingLabel.horizontalAlignment,
            Is.EqualTo(HorizontalAlignmentOptions.Center));
        Assert.That(Center(ranking.rectTransform).x, Is.EqualTo(titleCenter.x).Within(0.01f));
        Assert.That(record.verticalAlignment, Is.EqualTo(VerticalAlignmentOptions.Middle));
        Assert.That(ranking.verticalAlignment, Is.EqualTo(VerticalAlignmentOptions.Middle));
    }

    [Test]
    public void ResultLayout_CentersRecordGroupBesideRankingWithEqualColumnGaps()
    {
        var canvas = FindUniqueObject("Canvas").GetComponent<RectTransform>();
        Rect Bounds(string name)
        {
            var rect = FindUniqueObject(name).GetComponent<RectTransform>();
            Vector2 min = canvas.InverseTransformPoint(rect.TransformPoint(rect.rect.min));
            Vector2 max = canvas.InverseTransformPoint(rect.TransformPoint(rect.rect.max));
            return Rect.MinMaxRect(min.x, min.y, max.x, max.y);
        }

        // ボタンの幅を除いた残りを左端・列間・右端に三等分する。
        Rect retry = Bounds("RetryButton");
        Rect title = Bounds("BackToTitleButton");
        float gap = title.xMin - retry.xMax;
        Assert.That(retry.xMin - canvas.rect.xMin, Is.EqualTo(gap).Within(0.01f));
        Assert.That(canvas.rect.xMax - title.xMax, Is.EqualTo(gap).Within(0.01f));

        // 左は小見出しと秒数、右は見出しと5行の一覧を一組として中央を揃える。
        Rect recordLabel = Bounds("SurvivalTimeLabel");
        Rect record = Bounds("SurvivalTimeText");
        Rect rankingLabel = Bounds("RankingLabel");
        Rect scores = Bounds("RankingText");
        float recordGap = recordLabel.yMin - record.yMax;
        float rankingGap = rankingLabel.yMin - scores.yMax;
        Assert.That(recordGap, Is.GreaterThan(0f).And.LessThan(rankingGap));
        Assert.That(rankingGap, Is.LessThan(scores.yMin - title.yMax));
        float recordCenter = (recordLabel.yMax + record.yMin) * 0.5f;
        float rankingCenter = (rankingLabel.yMax + scores.yMin) * 0.5f;
        Assert.That(recordCenter, Is.EqualTo(rankingCenter).Within(0.01f));
    }

    [TestCase("_retryButton")]
    [TestCase("_backToTitleButton")]
    public void ResultButtons_KeepHeightAndSize(string fieldName)
    {
        var button = (Button)GetField(fieldName);
        var rect = (RectTransform)button.transform;
        Assert.That(rect.anchoredPosition.y, Is.EqualTo(-300f));
        Assert.That(rect.sizeDelta, Is.EqualTo(new Vector2(160f, 30f)));
        Assert.That(rect.localScale, Is.EqualTo(new Vector3(3f, 3f, 1f)));
        Assert.That(button.image.preserveAspect, Is.False);
    }

    [Test]
    public void RecordLabel_IsLeftAlignedAndSmallerThanRankingHeadingAndTime()
    {
        TMP_Text record = FindUniqueObject("SurvivalTimeLabel")
            .GetComponent<TMP_Text>();
        TMP_Text ranking = FindUniqueObject("RankingLabel")
            .GetComponent<TMP_Text>();

        Assert.That(record, Is.Not.Null);
        Assert.That(ranking, Is.Not.Null);
        var time = (TMP_Text)GetField("_survivalTimeText");
        Assert.That(GetField("_survivalTimeLabel"), Is.SameAs(record));
        Assert.That(record.horizontalAlignment, Is.EqualTo(HorizontalAlignmentOptions.Left));
        Assert.That(record.rectTransform.pivot.x, Is.Zero);
        Assert.That(record.fontSize, Is.LessThan(ranking.fontSize));
        Assert.That(record.fontSize, Is.LessThan(time.fontSize));
        Assert.That(record.color, Is.EqualTo(ranking.color));
    }

    // ----------------------------------------
    // 補助メソッド
    // ----------------------------------------

    private Transform[] GetAllTransforms()
    {
        return _scene.GetRootGameObjects()
            .SelectMany(root =>
                root.GetComponentsInChildren<Transform>(true))
            .ToArray();
    }

    private GameObject FindUniqueObject(string name)
    {
        Transform[] matches = GetAllTransforms()
            .Where(item => item.name == name)
            .ToArray();

        Assert.That(matches.Length, Is.EqualTo(1),
            $"{name}が存在しないか、重複しています。");

        return matches[0].gameObject;
    }

    private object GetField(string name)
    {
        return ReadField(_resultManager, name);
    }

    private static object ReadField(
        Component target,
        string name)
    {
        FieldInfo field = target.GetType()
            .GetField(name, FieldFlags);

        Assert.That(field, Is.Not.Null,
            $"フィールド{name}が見つかりません。");

        return field.GetValue(target);
    }

    private bool IsInsideBackground(Transform target)
    {
        return target == _gameOverRoot.transform ||
               target == _gameClearRoot.transform ||
               target.IsChildOf(_gameOverRoot.transform) ||
               target.IsChildOf(_gameClearRoot.transform);
    }

    private static void AssertIdentityTransform(
        Transform target)
    {
        Assert.That(
            target.localPosition,
            Is.EqualTo(Vector3.zero),
            $"{target.name}のPositionがずれています。");

        Assert.That(
            Quaternion.Angle(
                target.localRotation,
                Quaternion.identity),
            Is.LessThan(0.01f),
            $"{target.name}のRotationがずれています。");

        Assert.That(
            target.localScale,
            Is.EqualTo(Vector3.one),
            $"{target.name}のScaleが不正です。");
    }

    private static SpriteRenderer GetBaseRenderer(
        GameObject root,
        string name)
    {
        Transform[] matches = root
            .GetComponentsInChildren<Transform>(true)
            .Where(item => item.name == name)
            .ToArray();

        Assert.That(matches.Length, Is.EqualTo(1),
            $"{name}が存在しないか、重複しています。");

        SpriteRenderer renderer =
            matches[0].GetComponent<SpriteRenderer>();

        Assert.That(renderer, Is.Not.Null);
        Assert.That(renderer.sprite, Is.Not.Null);
        Assert.That(renderer.enabled, Is.True);

        Assert.That(
            renderer.color.a,
            Is.GreaterThan(0f));

        // 背景ルート以外の中間階層で、
        // 意図せず無効化されていないことを確認する。
        Transform current = renderer.transform;

        while (current != root.transform)
        {
            Assert.That(
                current.gameObject.activeSelf,
                Is.True,
                $"{current.name}が無効になっています。");

            current = current.parent;
        }

        return renderer;
    }

    private static void AssertCentered(
        SpriteRenderer renderer)
    {
        Assert.That(
            renderer.transform.localPosition.x,
            Is.EqualTo(0f).Within(0.001f));

        Assert.That(
            renderer.transform.localPosition.y,
            Is.EqualTo(0f).Within(0.001f));

        Assert.That(
            renderer.bounds.center.x,
            Is.EqualTo(0f).Within(0.01f));

        Assert.That(
            renderer.bounds.center.y,
            Is.EqualTo(0f).Within(0.01f));
    }

    private static void AssertNoMissingScripts(
        GameObject root)
    {
        foreach (Transform item in
            root.GetComponentsInChildren<Transform>(true))
        {
            Component[] components =
                item.GetComponents<Component>();

            foreach (Component component in components)
            {
                Assert.That(
                    component == null,
                    Is.False,
                    $"{item.name}にMissing Scriptがあります。");
            }
        }
    }
}