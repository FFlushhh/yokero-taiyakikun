/*
 * MainBackgroundSceneConfigurationTests.cs
 *
 * 【テスト対象】
 * Assets/Scenes/MainScene.unity
 * SeamlessBackgroundScroller
 * BackgroundDimming
 *
 * 【目的】
 * MainSceneの多層背景を正常に表示・スクロールさせるために
 * 必要なScene設定およびコンポーネントの参照関係を検証する。
 * また、背景の配置や画面比率の変化による描画不良を防止する。
 *
 * 難易度曲線、加速距離、3層共通の倍率と参照も検証する。
 *
 * 【主なテスト内容】
 * - カメラの設定
 * - 遠景・中景・前景の3レイヤー構成
 * - 各レイヤーの3枚のQuadと親子関係
 * - MeshRendererの参照および有効状態
 * - 背景画像とQuadのアスペクト比
 * - Quadの寸法・間隔・座標・回転
 * - 各画面比率におけるカメラ描画範囲の充足
 * - マテリアルの参照および配置順序
 * - 各背景レイヤーのスクロール速度
 * - 背景レイヤーの描画順序
 * - BackgroundDimmingの参照および設定
 * - 暗転対象となる9枚のMeshRenderer
 * - タイム表示の参照・日本語ラベル・固定配置
 * - 秒数の桁数変化に対する表示幅
 * - 日本語の開始メッセージの表示範囲
 * - Missing Scriptの有無
 *
 * 【テスト方式】
 * Edit Mode / NUnit
 */

using System;
using System.Linq;
using NUnit.Framework;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

public sealed class MainBackgroundSceneConfigurationTests
{
    private const string ScenePath =
        "Assets/Scenes/MainScene.unity";

    private const float Tolerance = 0.001f;
    private const float TileWidth = 40f / 3f;
    private const float TileHeight = 10f;
    private const float InitialX = -20f / 3f;

    private static readonly string[] LayerNames =
    {
        "QuadBackground",
        "QuadMidground",
        "QuadForeground"
    };

    private static readonly string[] TileProperties =
    {
        "_firstTile",
        "_secondTile",
        "_thirdTile"
    };

    private Scene _scene;
    private bool _openedScene;
    private Camera _camera;
    private Type _scrollerType;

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

        Assert.That(_scene.isDirty, Is.False,
            "MainSceneを保存してから実行してください。");

        _scrollerType = Type.GetType(
            "SeamlessBackgroundScroller, Assembly-CSharp");

        Assert.That(_scrollerType, Is.Not.Null);

        Camera[] cameras = FindComponents<Camera>()
            .Where(camera => camera.CompareTag("MainCamera"))
            .ToArray();

        Assert.That(cameras.Length, Is.EqualTo(1));

        _camera = cameras[0];
    }

    [TearDown]
    public void TearDown()
    {
        if (_openedScene &&
            _scene.IsValid() &&
            _scene.isLoaded)
        {
            EditorSceneManager.CloseScene(_scene, true);
        }
    }

    [Test]
    public void Camera_HasExpectedConfiguration()
    {
        Assert.That(_camera.isActiveAndEnabled, Is.True);
        Assert.That(_camera.orthographic, Is.True);

        Assert.That(
            _camera.orthographicSize,
            Is.EqualTo(5f).Within(Tolerance));

        Assert.That(
            _camera.transform.position.x,
            Is.EqualTo(0f).Within(Tolerance));

        Assert.That(
            _camera.transform.position.y,
            Is.EqualTo(0f).Within(Tolerance));

        Assert.That(
            Quaternion.Angle(
                _camera.transform.rotation,
                Quaternion.identity),
            Is.LessThan(Tolerance));
    }

    [Test]
    public void Scene_HasExactlyThreeBackgroundScrollers()
    {
        Component[] scrollers = _scene
            .GetRootGameObjects()
            .SelectMany(root =>
                root.GetComponentsInChildren(
                    _scrollerType, true))
            .ToArray();

        Assert.That(scrollers.Length, Is.EqualTo(3));

        CollectionAssert.AreEquivalent(
            LayerNames,
            scrollers.Select(item => item.name).ToArray());
    }

    [TestCase("QuadBackground")]
    [TestCase("QuadMidground")]
    [TestCase("QuadForeground")]
    public void Background_HasCorrectRendererReferences(
        string layerName)
    {
        GameObject root = FindLayer(layerName);
        MeshRenderer[] tiles = GetTiles(root);

        Assert.That(root.activeInHierarchy, Is.True);

        Assert.That(
            root.GetComponentsInChildren<MeshRenderer>(true)
                .Length,
            Is.EqualTo(3));

        Assert.That(tiles.Distinct().Count(), Is.EqualTo(3));

        Assert.That(
            tiles[0].gameObject,
            Is.SameAs(root));

        Assert.That(
            ((Behaviour)root.GetComponent(_scrollerType))
                .enabled,
            Is.True);

        foreach (MeshRenderer tile in tiles)
        {
            Assert.That(tile.isVisible || tile.enabled,
                Is.True);

            Assert.That(tile.gameObject.activeInHierarchy,
                Is.True);

            Assert.That(
                tile.transform == root.transform ||
                tile.transform.IsChildOf(root.transform),
                Is.True);

            Assert.That(
                tile.GetComponent<MeshFilter>(),
                Is.Not.Null);

            Assert.That(
                tile.GetComponent<MeshFilter>().sharedMesh,
                Is.Not.Null);
        }
    }

    [TestCase("QuadBackground")]
    [TestCase("QuadMidground")]
    [TestCase("QuadForeground")]
    public void Background_PreservesOriginalAspectRatio(
        string layerName)
    {
        foreach (MeshRenderer tile in GetTiles(FindLayer(layerName)))
        {
            Bounds bounds = tile.bounds;

            Assert.That(
                bounds.size.x,
                Is.EqualTo(TileWidth).Within(Tolerance));

            Assert.That(
                bounds.size.y,
                Is.EqualTo(TileHeight).Within(Tolerance));

            Assert.That(
                bounds.size.x / bounds.size.y,
                Is.EqualTo(4f / 3f).Within(Tolerance));

            Assert.That(
                Quaternion.Angle(
                    tile.transform.rotation,
                    Quaternion.identity),
                Is.LessThan(Tolerance));

            Material material = tile.sharedMaterial;

            Assert.That(material, Is.Not.Null);
            Assert.That(material.mainTexture, Is.Not.Null);

            Texture texture = material.mainTexture;

            Assert.That(texture.width, Is.EqualTo(256));
            Assert.That(texture.height, Is.EqualTo(192));

            Assert.That(
                AssetDatabase.GetAssetPath(texture),
                Does.Contain("/underwater-artwork/"));

            Assert.That(
                material.mainTextureScale,
                Is.EqualTo(Vector2.one));

            Assert.That(
                material.mainTextureOffset,
                Is.EqualTo(Vector2.zero));
        }
    }

    [TestCase("QuadBackground")]
    [TestCase("QuadMidground")]
    [TestCase("QuadForeground")]
    public void Background_TilesAreCorrectlyAligned(
        string layerName)
    {
        GameObject root = FindLayer(layerName);
        MeshRenderer[] tiles = GetTiles(root);

        Assert.That(
            root.transform.position.x,
            Is.EqualTo(InitialX).Within(Tolerance));

        for (int i = 0; i < tiles.Length; i++)
        {
            Bounds bounds = tiles[i].bounds;

            Assert.That(
                bounds.center.y,
                Is.EqualTo(_camera.transform.position.y)
                    .Within(Tolerance));

            Assert.That(
                bounds.center.z,
                Is.EqualTo(tiles[0].bounds.center.z)
                    .Within(Tolerance));

            if (i == 0)
            {
                continue;
            }

            Assert.That(
                bounds.min.x,
                Is.EqualTo(tiles[i - 1].bounds.max.x)
                    .Within(Tolerance),
                $"{layerName}: タイル間隔が不正です。");
        }
    }

    [TestCase(422, 237)]
    [TestCase(1409, 793)]
    [TestCase(640, 360)]
    [TestCase(1280, 720)]
    [TestCase(1920, 1080)]
    [TestCase(2560, 1440)]
    [TestCase(3840, 2160)]
    [TestCase(800, 600)]
    [TestCase(1920, 1200)]
    [TestCase(2560, 1080)]
    public void Background_CoversCameraThroughoutLoop(
        int width,
        int height)
    {
        float aspect = (float)width / height;

        float cameraHalfWidth =
            _camera.orthographicSize * aspect;

        float cameraLeft =
            _camera.transform.position.x - cameraHalfWidth;

        float cameraRight =
            _camera.transform.position.x + cameraHalfWidth;

        float cameraBottom =
            _camera.transform.position.y -
            _camera.orthographicSize;

        float cameraTop =
            _camera.transform.position.y +
            _camera.orthographicSize;

        foreach (string layerName in LayerNames)
        {
            MeshRenderer[] tiles =
                GetTiles(FindLayer(layerName));

            Bounds first = tiles[0].bounds;
            Bounds third = tiles[2].bounds;

            // 左端はスクロール開始時が最も厳しい。
            Assert.That(
                first.min.x,
                Is.LessThanOrEqualTo(cameraLeft + Tolerance),
                $"{layerName}: {width}x{height} 左端不足");

            // 右端は1ループ完了直前が最も厳しい。
            Assert.That(
                third.max.x - first.size.x,
                Is.GreaterThanOrEqualTo(
                    cameraRight - Tolerance),
                $"{layerName}: {width}x{height} 右端不足");

            foreach (MeshRenderer tile in tiles)
            {
                Assert.That(
                    tile.bounds.min.y,
                    Is.LessThanOrEqualTo(
                        cameraBottom + Tolerance));

                Assert.That(
                    tile.bounds.max.y,
                    Is.GreaterThanOrEqualTo(
                        cameraTop - Tolerance));
            }
        }
    }

    [TestCase("QuadBackground", false)]
    [TestCase("QuadMidground", false)]
    [TestCase("QuadForeground", true)]
    public void Background_HasCorrectMaterialOrder(
        string layerName,
        bool usesAlternatingMaterials)
    {
        MeshRenderer[] tiles = GetTiles(FindLayer(layerName));

        Material materialA = tiles[0].sharedMaterial;
        Material materialB = tiles[1].sharedMaterial;

        Assert.That(materialA, Is.Not.Null);
        Assert.That(materialB, Is.Not.Null);

        Assert.That(
            tiles[2].sharedMaterial,
            Is.SameAs(materialA));

        if (usesAlternatingMaterials)
        {
            Assert.That(materialB, Is.Not.SameAs(materialA));
        }
        else
        {
            Assert.That(materialB, Is.SameAs(materialA));
        }

        // 暗転処理が初期マテリアル色を保持するため、
        // AとBでベースカラーが一致することも保証する。
        int colorId = Shader.PropertyToID("_BaseColor");

        Assert.That(materialA.HasProperty(colorId), Is.True);
        Assert.That(materialB.HasProperty(colorId), Is.True);

        Assert.That(
            materialA.GetColor(colorId),
            Is.EqualTo(materialB.GetColor(colorId)));
    }

    [TestCase("QuadBackground", 0.5f)]
    [TestCase("QuadMidground", 0.5f)]
    [TestCase("QuadForeground", 1f)]
    public void Background_HasExpectedScrollSpeed(
        string layerName,
        float expectedSpeed)
    {
        SerializedObject serialized = new SerializedObject(
            FindLayer(layerName).GetComponent(_scrollerType));

        SerializedProperty property =
            serialized.FindProperty("_scrollSpeed");

        Assert.That(property, Is.Not.Null);

        Assert.That(
            property.floatValue,
            Is.EqualTo(expectedSpeed).Within(Tolerance));
    }

    [Test]
    public void Backgrounds_ShareMainGameManagerAndValidSpeedMultiplier()
    {
        Type type = Type.GetType("GameManager, Assembly-CSharp");
        Component manager = FindComponents<Component>()
            .Single(item => item != null && item.GetType() == type);
        foreach (string layer in new[] { "QuadBackground", "QuadMidground", "QuadForeground" })
        {
            var serialized = new SerializedObject(FindLayer(layer).GetComponent(_scrollerType));
            Assert.That(serialized.FindProperty("_gameManager").objectReferenceValue,
                Is.SameAs(manager), layer);
        }

        var settings = new SerializedObject(manager);
        // 調整値は固定せず、Inspectorの制約と実行時の読み出し値を検証する。
        SerializedProperty property = settings.FindProperty("_maxBackgroundSpeedMultiplier");
        Assert.That(property, Is.Not.Null);
        Assert.That(property.propertyType, Is.EqualTo(SerializedPropertyType.Float));
        float multiplier = property.floatValue;
        Assert.That(float.IsNaN(multiplier), Is.False);
        Assert.That(float.IsInfinity(multiplier), Is.False);
        Assert.That(multiplier, Is.GreaterThanOrEqualTo(1f));

        var getter = type.GetProperty("MaxBackgroundSpeedMultiplier",
            System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
        Assert.That(getter, Is.Not.Null);
        Assert.That(getter.GetValue(manager), Is.EqualTo(multiplier));
    }

    [TestCase(0, 0, 0)]
    [TestCase(15, 0.15, 1.125)]
    [TestCase(30, 0.3, 4.5)]
    [TestCase(45, 0.65, 11.625)]
    [TestCase(46, 0.673333333, 12.286666667)]
    [TestCase(60, 1, 24)]
    [TestCase(180, 1, 144)]
    public void Difficulty_HasExpectedValueAndArea(double time, double value, double area)
    {
        Type curve = _scrollerType.Assembly.GetType("GameDifficulty", true);
        const System.Reflection.BindingFlags flags =
            System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic;
        var evaluate = (Func<float, float>)curve.GetMethod("Evaluate", flags)
            .CreateDelegate(typeof(Func<float, float>));
        var integral = (Func<double, double>)curve.GetMethod("Integral", flags)
            .CreateDelegate(typeof(Func<double, double>));

        Assert.That(evaluate((float)time), Is.EqualTo(value).Within(0.000001));
        Assert.That(integral(time), Is.EqualTo(area).Within(0.000001));
        // 分岐の左右でも距離が連続し、傾きが難易度に一致すること。
        if (time <= 0d) return;
        const double h = 0.001d;
        Assert.That((integral(time) - integral(time - h)) / h,
            Is.EqualTo(value).Within(0.00002));
        Assert.That((integral(time + h) - integral(time)) / h,
            Is.EqualTo(value).Within(0.00002));
    }

    [Test]
    public void BackgroundLayers_HaveCorrectDepthOrder()
    {
        float backgroundZ =
            FindLayer("QuadBackground").transform.position.z;

        float midgroundZ =
            FindLayer("QuadMidground").transform.position.z;

        float foregroundZ =
            FindLayer("QuadForeground").transform.position.z;

        Assert.That(backgroundZ, Is.GreaterThan(midgroundZ));
        Assert.That(midgroundZ, Is.GreaterThan(foregroundZ));

        foreach (string layerName in LayerNames)
        {
            foreach (MeshRenderer tile in GetTiles(FindLayer(layerName)))
            {
                float depth = Vector3.Dot(
                    tile.transform.position -
                    _camera.transform.position,
                    _camera.transform.forward);

                Assert.That(
                    depth,
                    Is.GreaterThan(_camera.nearClipPlane));

                Assert.That(
                    depth,
                    Is.LessThan(_camera.farClipPlane));

                int layerMask = 1 << tile.gameObject.layer;

                Assert.That(
                    _camera.cullingMask & layerMask,
                    Is.Not.EqualTo(0));
            }
        }
    }

    [Test]
    public void Dimming_ReferencesAllNineTiles()
    {
        Type dimmingType = Type.GetType(
            "BackgroundDimming, Assembly-CSharp");

        Assert.That(dimmingType, Is.Not.Null);

        Component[] components = _scene.GetRootGameObjects()
            .SelectMany(root =>
                root.GetComponentsInChildren(dimmingType, true))
            .ToArray();

        Assert.That(components.Length, Is.EqualTo(1));

        Assert.That(
            ((Behaviour)components[0]).isActiveAndEnabled,
            Is.True);

        SerializedObject serialized =
            new SerializedObject(components[0]);

        SerializedProperty roots =
            serialized.FindProperty("_backgroundRoots");

        Assert.That(roots, Is.Not.Null);
        Assert.That(roots.arraySize, Is.EqualTo(3));

        Transform[] actualRoots = Enumerable
            .Range(0, roots.arraySize)
            .Select(index => roots.GetArrayElementAtIndex(index)
                .objectReferenceValue as Transform)
            .ToArray();

        CollectionAssert.AreEquivalent(
            LayerNames.Select(name => FindLayer(name).transform),
            actualRoots);

        int rendererCount = actualRoots.Sum(root =>
            root.GetComponentsInChildren<MeshRenderer>(true)
                .Length);

        Assert.That(rendererCount, Is.EqualTo(9));

        Assert.That(
            serialized.FindProperty("_dimmingStartTime")
                .floatValue,
            Is.EqualTo(30f));

        Assert.That(
            serialized.FindProperty("_dimmingEndTime")
                .floatValue,
            Is.EqualTo(45f));

        Assert.That(
            serialized.FindProperty("_finalBrightness")
                .floatValue,
            Is.InRange(0f, 1f));
    }

    [Test]
    public void Backgrounds_HaveNoMissingScripts()
    {
        foreach (string layerName in LayerNames)
        {
            foreach (Transform item in FindLayer(layerName)
                .GetComponentsInChildren<Transform>(true))
            {
                Assert.That(
                    GameObjectUtility
                        .GetMonoBehavioursWithMissingScriptCount(
                            item.gameObject),
                    Is.Zero,
                    $"{item.name}にMissing Scriptがあります。");
            }
        }
    }

    [Test]
    public void Timer_HasSeparateLabelValueAndUnit()
    {
        TMP_Text label = FindUniqueText("SurvivalTimeLabel");
        TMP_Text value = FindUniqueText("ServivalTimeText");
        TMP_Text unit = FindUniqueText("SurvivalTimeUnit");

        Assert.That(label.text, Is.EqualTo("タイム"));
        Assert.That(unit.text, Is.EqualTo("秒"));
        Assert.That(value.transform.parent, Is.SameAs(label.transform.parent));
        Assert.That(unit.transform.parent, Is.SameAs(value.transform.parent));

        Type managerType = Type.GetType("GameManager, Assembly-CSharp");
        Assert.That(managerType, Is.Not.Null);

        Component[] managers = FindComponents<Component>()
            .Where(component => component != null &&
                component.GetType() == managerType)
            .ToArray();

        Assert.That(managers.Length, Is.EqualTo(1));

        SerializedObject manager = new SerializedObject(managers[0]);
        Assert.That(
            manager.FindProperty("survivalTimeText").objectReferenceValue,
            Is.SameAs(value));
    }

    [Test]
    public void Timer_LabelAndValueShareLeftEdge()
    {
        TMP_Text label = FindUniqueText("SurvivalTimeLabel");
        TMP_Text value = FindUniqueText("ServivalTimeText");
        RectTransform labelRect = label.rectTransform;
        RectTransform valueRect = value.rectTransform;

        Assert.That(label.horizontalAlignment,
            Is.EqualTo(HorizontalAlignmentOptions.Left));
        Assert.That(value.horizontalAlignment,
            Is.EqualTo(HorizontalAlignmentOptions.Left));
        Assert.That(labelRect.anchorMin, Is.EqualTo(valueRect.anchorMin));
        Assert.That(labelRect.anchorMax, Is.EqualTo(valueRect.anchorMax));
        Assert.That(labelRect.pivot, Is.EqualTo(valueRect.pivot));
        Assert.That(labelRect.anchoredPosition.x,
            Is.EqualTo(valueRect.anchoredPosition.x).Within(Tolerance));
        Assert.That(label.margin.x,
            Is.EqualTo(value.margin.x).Within(Tolerance));
    }

    [TestCase("0.00")]
    [TestCase("9.99")]
    [TestCase("10.00")]
    [TestCase("59.99")]
    [TestCase("60.00")]
    [TestCase("179.99")]
    [TestCase("180.00")]
    public void Timer_ValueFitsBeforeFixedUnit(string time)
    {
        TMP_Text value = FindUniqueText("ServivalTimeText");
        TMP_Text unit = FindUniqueText("SurvivalTimeUnit");
        RectTransform valueRect = value.rectTransform;
        RectTransform unitRect = unit.rectTransform;

        Assert.That(unitRect.anchorMin, Is.EqualTo(valueRect.anchorMin));
        Assert.That(unitRect.anchorMax, Is.EqualTo(valueRect.anchorMax));
        Assert.That(unitRect.pivot, Is.EqualTo(valueRect.pivot));
        Assert.That(unitRect.anchoredPosition.y,
            Is.EqualTo(valueRect.anchoredPosition.y).Within(Tolerance));

        float availableWidth = unitRect.anchoredPosition.x -
            valueRect.anchoredPosition.x;

        float preferredWidth = value.GetPreferredValues(
            $"<mspace=0.72em>{time}</mspace>").x;

        Assert.That(preferredWidth,
            Is.LessThanOrEqualTo(availableWidth + Tolerance),
            $"{time}の数値が単位表示の領域に侵入します。");
    }

    [TestCase("よ〜い")]
    [TestCase("スタート！")]
    public void StartCue_FitsWithinCanvasAtReferenceResolution(
        string message)
    {
        TMP_Text text = FindUniqueText("ReadyText");
        RectTransform rect = text.rectTransform;
        Canvas canvas = text.GetComponentInParent<Canvas>(true);

        Assert.That(canvas, Is.Not.Null);
        Assert.That(rect.parent, Is.SameAs(canvas.transform));

        CanvasScaler scaler = canvas.GetComponent<CanvasScaler>();
        Assert.That(scaler, Is.Not.Null);
        Assert.That(scaler.uiScaleMode,
            Is.EqualTo(CanvasScaler.ScaleMode.ScaleWithScreenSize));

        Assert.That(rect.anchorMin, Is.EqualTo(Vector2.one * 0.5f));
        Assert.That(rect.anchorMax, Is.EqualTo(rect.anchorMin));
        Assert.That(rect.pivot, Is.EqualTo(Vector2.one * 0.5f));
        Assert.That(rect.localRotation, Is.EqualTo(Quaternion.identity));
        Assert.That(text.margin, Is.EqualTo(Vector4.zero));
        Assert.That(text.enableAutoSizing, Is.False);

        // 折り返しなしで必要となる文字列の寸法
        Vector2 preferredSize = text.GetPreferredValues(
            message, float.PositiveInfinity, float.PositiveInfinity);

        Assert.That(preferredSize.x,
            Is.LessThanOrEqualTo(rect.sizeDelta.x + Tolerance),
            $"「{message}」の表示幅が不足しています。");
        Assert.That(preferredSize.y,
            Is.LessThanOrEqualTo(rect.sizeDelta.y + Tolerance),
            $"「{message}」の表示高さが不足しています。");

        // 基準解像度における拡大後の表示領域
        Vector2 halfSize = new Vector2(
            rect.sizeDelta.x * Mathf.Abs(rect.localScale.x),
            rect.sizeDelta.y * Mathf.Abs(rect.localScale.y)) * 0.5f;

        Vector2 canvasHalfSize = scaler.referenceResolution * 0.5f;

        Assert.That(Mathf.Abs(rect.anchoredPosition.x) + halfSize.x,
            Is.LessThanOrEqualTo(canvasHalfSize.x + Tolerance),
            $"「{message}」の表示領域が画面の左右からはみ出します。");
        Assert.That(Mathf.Abs(rect.anchoredPosition.y) + halfSize.y,
            Is.LessThanOrEqualTo(canvasHalfSize.y + Tolerance),
            $"「{message}」の表示領域が画面の上下からはみ出します。");
    }

    private TMP_Text FindUniqueText(string objectName)
    {
        TMP_Text[] matches = FindComponents<TMP_Text>()
            .Where(item => item.name == objectName)
            .ToArray();

        Assert.That(matches.Length, Is.EqualTo(1),
            $"{objectName}が存在しないか重複しています。");

        return matches[0];
    }

    private T[] FindComponents<T>() where T : Component
    {
        return _scene.GetRootGameObjects()
            .SelectMany(root =>
                root.GetComponentsInChildren<T>(true))
            .ToArray();
    }

    private GameObject FindLayer(string layerName)
    {
        Transform[] matches = FindComponents<Transform>()
            .Where(item => item.name == layerName)
            .ToArray();

        Assert.That(matches.Length, Is.EqualTo(1),
            $"{layerName}が存在しないか重複しています。");

        return matches[0].gameObject;
    }

    private MeshRenderer[] GetTiles(GameObject root)
    {
        Component scroller = root.GetComponent(_scrollerType);

        Assert.That(scroller, Is.Not.Null);

        SerializedObject serialized =
            new SerializedObject(scroller);

        MeshRenderer[] tiles = new MeshRenderer[3];

        for (int i = 0; i < tiles.Length; i++)
        {
            SerializedProperty property =
                serialized.FindProperty(TileProperties[i]);

            Assert.That(property, Is.Not.Null,
                $"{TileProperties[i]}が見つかりません。");

            tiles[i] =
                property.objectReferenceValue as MeshRenderer;

            Assert.That(tiles[i], Is.Not.Null,
                $"{root.name}: {TileProperties[i]}が未設定です。");
        }

        return tiles;
    }
}
