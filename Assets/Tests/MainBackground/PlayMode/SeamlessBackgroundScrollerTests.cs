/*
 * SeamlessBackgroundScrollerTests.cs
 *
 * 【テスト対象】
 * SeamlessBackgroundScroller
 *
 * 【目的】
 * 3枚のQuadによる無限スクロールが、画面比率や経過時間に
 * 依存せず、正常に動作することを検証する。
 * また、不正な設定による初期化失敗が適切に処理されることを
 * 保証し、背景の欠落やループ処理の不具合を防止する。
 *
 * 【主なテスト内容】
 * - 各画面比率における初期化
 * - カメラ描画範囲不足の検出
 * - 旧背景配置における不具合の再現
 * - スクロール方向および移動速度
 * - スクロール速度が0の場合の動作
 * - ループ境界付近の位置計算
 * - 奇数・偶数ループにおけるマテリアルの切り替え
 * - 複数ループを飛び越えた場合の動作
 * - 長時間スクロール時の位置計算精度
 * - 同一マテリアルを使用した場合の動作
 * - スクロール中のカメラのアスペクト比変更
 * - 不正なRenderer・Material・Quad設定の検出
 * - Unityの実際のフレーム更新によるスクロール
 * - Time.timeScaleによる一時停止および再開
 *
 * 【テスト方式】
 * Play Mode / Unity Test Framework
 */

using System;
using System.Collections;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

public sealed class SeamlessBackgroundScrollerTests
{
    private const float Tolerance =
        BackgroundTestUtility.Tolerance;

    private const float TileWidth =
        BackgroundTestUtility.TileWidth;

    private readonly List<Camera> _disabledCameras =
        new List<Camera>();

    private GameObject _cameraObject;
    private Camera _camera;

    private GameObject _root;
    private Behaviour _scroller;
    private MeshRenderer[] _tiles;

    private Material _materialA;
    private Material _materialB;

    private Vector3 _initialPosition;
    private float _originalTimeScale;

    [SetUp]
    public void SetUp()
    {
        _originalTimeScale = Time.timeScale;
        Time.timeScale = 1f;

        // 既存のMain Cameraが初期化判定に影響しないようにする。
        _disabledCameras.Clear();

        foreach (Camera camera in
            UnityEngine.Object.FindObjectsByType<Camera>())
        {
            if (camera.isActiveAndEnabled &&
                camera.CompareTag("MainCamera"))
            {
                camera.enabled = false;
                _disabledCameras.Add(camera);
            }
        }

        _cameraObject = new GameObject("Test Main Camera");
        _cameraObject.tag = "MainCamera";

        _camera = _cameraObject.AddComponent<Camera>();
        _camera.orthographic = true;
        _camera.orthographicSize = 5f;
        _camera.aspect = 16f / 9f;

        _camera.transform.position =
            new Vector3(0f, 0f, -10f);

        _materialA = BackgroundTestUtility.CreateMaterial(
            Color.white);

        _materialB = BackgroundTestUtility.CreateMaterial(
            Color.white);

        _root = new GameObject("Test Background");

        _initialPosition =
            new Vector3(-TileWidth / 2f, 0f, -1f);

        _root.transform.position = _initialPosition;

        _tiles = new MeshRenderer[3];

        for (int i = 0; i < _tiles.Length; i++)
        {
            _tiles[i] = BackgroundTestUtility.CreateTile(
                _root.transform,
                $"Tile {i + 1}",
                new Vector3(TileWidth * i, 0f, 0f),
                i == 1 ? _materialB : _materialA);

            _tiles[i].transform.localScale =
                new Vector3(
                    TileWidth,
                    BackgroundTestUtility.TileHeight,
                    1f);
        }

        Type scrollerType =
            BackgroundTestUtility.GetComponentType(
                "SeamlessBackgroundScroller");

        _scroller =
            (Behaviour)_root.AddComponent(scrollerType);

        // 通常のStart/Updateが自動実行されないようにする。
        _scroller.enabled = false;

        BackgroundTestUtility.SetField(
            _scroller, "_firstTile", _tiles[0]);

        BackgroundTestUtility.SetField(
            _scroller, "_secondTile", _tiles[1]);

        BackgroundTestUtility.SetField(
            _scroller, "_thirdTile", _tiles[2]);

        SetScrollSpeed(1f);
    }

    [TearDown]
    public void TearDown()
    {
        if (_root != null)
        {
            UnityEngine.Object.DestroyImmediate(_root);
        }

        if (_cameraObject != null)
        {
            UnityEngine.Object.DestroyImmediate(_cameraObject);
        }

        if (_materialA != null)
        {
            UnityEngine.Object.DestroyImmediate(_materialA);
        }

        if (_materialB != null)
        {
            UnityEngine.Object.DestroyImmediate(_materialB);
        }

        foreach (Camera camera in _disabledCameras)
        {
            if (camera != null)
            {
                camera.enabled = true;
            }
        }

        _disabledCameras.Clear();

        Time.timeScale = _originalTimeScale;
    }

    // ----------------------------------------
    // カメラの描画範囲
    // ----------------------------------------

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
    public void Initialization_SucceedsAtSupportedAspect(
        int width,
        int height)
    {
        _camera.aspect = (float)width / height;

        InitializeSuccessfully();

        // スクロール開始時。
        AdvanceToDistance(0.0);
        AssertCameraCoverage();

        // 1ループ直前。
        AdvanceToDistance(TileWidth - 0.01);
        AssertCameraCoverage();

        // 1ループ直後。
        AdvanceToDistance(TileWidth + 0.01);
        AssertCameraCoverage();

        LogAssert.NoUnexpectedReceived();
    }

    [Test]
    public void Initialization_RejectsOldPositionAt422x237()
    {
        _camera.aspect = 422f / 237f;

        _root.transform.position =
            new Vector3(-20f / 9f, 0f, -1f);

        AssertInitializationFails("描画範囲");
    }

    [Test]
    public void Initialization_RejectsExcessiveCameraWidth()
    {
        _camera.aspect = 3f;

        AssertInitializationFails("描画範囲");
    }

    [Test]
    public void Initialization_RejectsExcessiveCameraHeight()
    {
        _camera.orthographicSize = 5.1f;

        AssertInitializationFails("描画範囲");
    }

    // ----------------------------------------
    // スクロール速度
    // ----------------------------------------

    [TestCase(0.5f)]
    [TestCase(1f)]
    [TestCase(2f)]
    public void Scroll_MovesAtConfiguredSpeed(float speed)
    {
        SetScrollSpeed(speed);
        InitializeSuccessfully();

        const double elapsed = 2.0;

        AdvanceToElapsed(elapsed);

        Assert.That(
            _root.transform.position.x,
            Is.EqualTo(
                _initialPosition.x - elapsed * speed)
                .Within(Tolerance));

        AssertUnchangedVerticalPosition();
        AssertCameraCoverage();
    }

    [Test]
    public void ZeroSpeed_DoesNotMoveBackground()
    {
        SetScrollSpeed(0f);
        InitializeSuccessfully();

        AdvanceToElapsed(10000.0);

        Assert.That(
            _root.transform.position,
            Is.EqualTo(_initialPosition));

        AssertMaterialOrder(false);
    }

    // ----------------------------------------
    // ループの境界値
    // ----------------------------------------

    [TestCase(0, 0.0)]
    [TestCase(0, 0.0001)]
    [TestCase(0, 0.5)]
    [TestCase(0, 0.9999)]
    [TestCase(1, 0.0)]
    [TestCase(1, 0.0001)]
    [TestCase(1, 0.9999)]
    [TestCase(2, 0.0)]
    [TestCase(2, 0.5)]
    [TestCase(3, 0.25)]
    [TestCase(10, 0.75)]
    [TestCase(11, 0.25)]
    [TestCase(1000, 0.5)]
    [TestCase(1001, 0.5)]
    [TestCase(1000000, 0.25)]
    [TestCase(1000001, 0.25)]
    public void Scroll_LoopPositionAndMaterialOrderAreCorrect(
        int loopCount,
        double fraction)
    {
        InitializeSuccessfully();

        double width = GetActualTileWidth();

        // 境界値ちょうどでは時刻の丸め誤差を避けるため、
        // ループ開始直後の極小距離を使用する。
        double offset = fraction == 0.0 && loopCount > 0
            ? 0.00001
            : width * fraction;

        double distance = width * loopCount + offset;

        AdvanceToDistance(distance);

        Assert.That(
            _root.transform.position.x,
            Is.EqualTo(_initialPosition.x - offset)
                .Within(Tolerance));

        AssertMaterialOrder(loopCount % 2 != 0);
        AssertUnchangedVerticalPosition();
        AssertCameraCoverage();
    }

    [Test]
    public void Scroll_CrossesMultipleLoopsInSequence()
    {
        InitializeSuccessfully();

        double width = GetActualTileWidth();

        for (int loop = 0; loop < 100; loop++)
        {
            AdvanceToDistance(width * loop + 0.01);
            AssertMaterialOrder(loop % 2 != 0);
            AssertCameraCoverage();

            AdvanceToDistance(width * (loop + 1) - 0.01);
            AssertMaterialOrder(loop % 2 != 0);
            AssertCameraCoverage();
        }
    }

    [Test]
    public void Scroll_SkippedLoopsUseFinalParity()
    {
        InitializeSuccessfully();

        double width = GetActualTileWidth();

        AdvanceToDistance(width * 2.5);
        AssertMaterialOrder(false);

        AdvanceToDistance(width * 7.5);
        AssertMaterialOrder(true);

        AdvanceToDistance(width * 12.5);
        AssertMaterialOrder(false);
    }

    [Test]
    public void Scroll_SameMaterialWorksForAllTiles()
    {
        _tiles[1].sharedMaterial = _materialA;

        InitializeSuccessfully();

        for (int loop = 0; loop < 5; loop++)
        {
            AdvanceToDistance(
                GetActualTileWidth() * loop + 0.1);

            foreach (MeshRenderer tile in _tiles)
            {
                Assert.That(
                    tile.sharedMaterial,
                    Is.SameAs(_materialA));
            }

            AssertCameraCoverage();
        }
    }

    [Test]
    public void Scroll_CameraAspectCanChangeDuringMovement()
    {
        InitializeSuccessfully();

        float[] aspects =
        {
            422f / 237f,
            1409f / 793f,
            16f / 9f,
            4f / 3f,
            2560f / 1080f
        };

        double width = GetActualTileWidth();

        foreach (float aspect in aspects)
        {
            _camera.aspect = aspect;

            AdvanceToDistance(0.0);
            AssertCameraCoverage();

            AdvanceToDistance(width * 0.5);
            AssertCameraCoverage();

            AdvanceToDistance(width - 0.01);
            AssertCameraCoverage();
        }
    }

    // ----------------------------------------
    // 異常系
    // ----------------------------------------

    [TestCase("_firstTile")]
    [TestCase("_secondTile")]
    [TestCase("_thirdTile")]
    public void Initialization_RejectsMissingRenderer(
        string fieldName)
    {
        BackgroundTestUtility.SetField(
            _scroller, fieldName, null);

        AssertInitializationFails(".+");
    }

    [Test]
    public void Initialization_RejectsDuplicateRenderer()
    {
        BackgroundTestUtility.SetField(
            _scroller, "_thirdTile", _tiles[1]);

        AssertInitializationFails(".+");
    }

    [Test]
    public void Initialization_RejectsRendererOutsideRoot()
    {
        _tiles[2].transform.SetParent(null, true);

        try
        {
            AssertInitializationFails(".+");
        }
        finally
        {
            _tiles[2].transform.SetParent(
                _root.transform, true);
        }
    }

    [TestCase(0)]
    [TestCase(1)]
    [TestCase(2)]
    public void Initialization_RejectsMissingMaterial(
        int index)
    {
        _tiles[index].sharedMaterial = null;

        AssertInitializationFails("マテリアル");
    }

    [Test]
    public void Initialization_RejectsInvalidMaterialOrder()
    {
        _tiles[2].sharedMaterial = _materialB;

        AssertInitializationFails("A・B・A");
    }

    [Test]
    public void Initialization_RejectsDifferentTileWidth()
    {
        Vector3 scale = _tiles[1].transform.localScale;
        scale.x *= 0.9f;

        _tiles[1].transform.localScale = scale;

        AssertInitializationFails(".+");
    }

    [Test]
    public void Initialization_RejectsDifferentTileHeight()
    {
        Vector3 scale = _tiles[1].transform.localScale;
        scale.y *= 0.9f;

        _tiles[1].transform.localScale = scale;

        AssertInitializationFails(".+");
    }

    [TestCase(0.1f)]
    [TestCase(-0.1f)]
    public void Initialization_RejectsGapOrOverlap(
        float displacement)
    {
        _tiles[1].transform.localPosition +=
            Vector3.right * displacement;

        AssertInitializationFails(".+");
    }

    [Test]
    public void Initialization_RejectsVerticalMisalignment()
    {
        _tiles[1].transform.localPosition +=
            Vector3.up * 0.1f;

        AssertInitializationFails(".+");
    }

    // ----------------------------------------
    // Unityの実際のフレーム更新
    // ----------------------------------------

    [UnityTest]
    public IEnumerator Scroll_UpdatesInActualGameFrames()
    {
        SetScrollSpeed(1f);

        _scroller.enabled = true;

        yield return null;

        Assert.That(_scroller.enabled, Is.True);

        Vector3 before = _root.transform.position;

        yield return new WaitForSeconds(0.1f);

        Assert.That(
            _root.transform.position.x,
            Is.LessThan(before.x));

        AssertUnchangedVerticalPosition();
        AssertCameraCoverage();

        LogAssert.NoUnexpectedReceived();
    }

    [UnityTest]
    public IEnumerator Scroll_PausesAndResumesWithTimeScale()
    {
        _scroller.enabled = true;

        yield return null;

        Time.timeScale = 0f;

        yield return null;

        Vector3 pausedPosition = _root.transform.position;

        yield return new WaitForSecondsRealtime(0.1f);

        Assert.That(
            Vector3.Distance(
                pausedPosition,
                _root.transform.position),
            Is.LessThan(Tolerance));

        Time.timeScale = 1f;

        yield return new WaitForSeconds(0.1f);

        Assert.That(
            _root.transform.position.x,
            Is.LessThan(pausedPosition.x));

        AssertCameraCoverage();
    }

    // ----------------------------------------
    // 補助メソッド
    // ----------------------------------------

    private void InitializeSuccessfully()
    {
        bool result = (bool)BackgroundTestUtility.Invoke(
            _scroller, "TryInitialize");

        Assert.That(result, Is.True,
            "背景スクロールの初期化に失敗しました。");

        Assert.That(
            GetActualTileWidth(),
            Is.EqualTo(TileWidth).Within(Tolerance));
    }

    private void AssertInitializationFails(
        string expectedMessagePattern)
    {
        LogAssert.Expect(
            LogType.Error,
            new Regex(expectedMessagePattern));

        _scroller.enabled = true;

        BackgroundTestUtility.Invoke(_scroller, "Start");

        Assert.That(
            _scroller.enabled,
            Is.False,
            "初期化失敗後も有効な状態です。");

        LogAssert.NoUnexpectedReceived();
    }

    private void SetScrollSpeed(float speed)
    {
        BackgroundTestUtility.SetField(
            _scroller, "_scrollSpeed", speed);
    }

    private double GetActualTileWidth()
    {
        return BackgroundTestUtility.GetField<float>(
            _scroller, "_tileWidth");
    }

    private void AdvanceToDistance(double distance)
    {
        float speed =
            BackgroundTestUtility.GetField<float>(
                _scroller, "_scrollSpeed");

        Assert.That(speed, Is.GreaterThan(0f));

        AdvanceToElapsed(distance / speed);
    }

    private void AdvanceToElapsed(double elapsed)
    {
        BackgroundTestUtility.SetField(
            _scroller,
            "_startTime",
            Time.timeAsDouble - elapsed);

        BackgroundTestUtility.Invoke(
            _scroller, "Update");
    }

    private void AssertMaterialOrder(bool swapped)
    {
        Assert.That(
            _tiles[0].sharedMaterial,
            Is.SameAs(swapped ? _materialB : _materialA));

        Assert.That(
            _tiles[1].sharedMaterial,
            Is.SameAs(swapped ? _materialA : _materialB));

        Assert.That(
            _tiles[2].sharedMaterial,
            Is.SameAs(swapped ? _materialB : _materialA));
    }

    private void AssertUnchangedVerticalPosition()
    {
        Assert.That(
            _root.transform.position.y,
            Is.EqualTo(_initialPosition.y).Within(Tolerance));

        Assert.That(
            _root.transform.position.z,
            Is.EqualTo(_initialPosition.z).Within(Tolerance));
    }

    private void AssertCameraCoverage()
    {
        float halfWidth =
            _camera.orthographicSize * _camera.aspect;

        float cameraLeft =
            _camera.transform.position.x - halfWidth;

        float cameraRight =
            _camera.transform.position.x + halfWidth;

        Assert.That(
            _tiles[0].bounds.min.x,
            Is.LessThanOrEqualTo(cameraLeft + Tolerance));

        Assert.That(
            _tiles[2].bounds.max.x,
            Is.GreaterThanOrEqualTo(cameraRight - Tolerance));

        for (int i = 0; i < _tiles.Length - 1; i++)
        {
            Assert.That(
                _tiles[i].bounds.max.x,
                Is.EqualTo(_tiles[i + 1].bounds.min.x)
                    .Within(Tolerance));
        }
    }
}
