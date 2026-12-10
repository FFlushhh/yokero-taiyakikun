/*
 * BackgroundDimmingTests.cs
 *
 * 【テスト対象】
 * BackgroundDimming
 *
 * 【目的】
 * 背景を3レイヤー・合計9枚のQuadに変更した後も、
 * ゲームの経過時間に応じた暗転処理が正常に動作することを
 * 検証する。
 * また、マテリアルの切り替えによる明るさの変化や、
 * 既存のマテリアルへの意図しない影響を防止する。
 *
 * 【主なテスト内容】
 * - 暗転対象となる9枚のMeshRendererの登録
 * - ゲーム開始前の初期輝度
 * - 暗転開始時刻および終了時刻付近の境界値
 * - 経過時間に応じた輝度の線形補間
 * - 設定された最終輝度の反映
 * - 繰り返し更新による暗転の累積防止
 * - マテリアル切り替え前後の輝度の維持
 * - RGB値の変更およびAlpha値の保持
 * - 共有マテリアルへの変更防止
 * - MaterialPropertyBlockの既存プロパティの保持
 * - ゲームオーバー時の輝度の維持
 * - コンポーネント無効化時の初期輝度への復元
 *
 * 【テスト方式】
 * Play Mode / Unity Test Framework
 */

using System;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

public sealed class BackgroundDimmingTests
{
    private const float DimmingStartTime = 30f;
    private const float DimmingEndTime = 45f;
    private const float FinalBrightness = 0.5f;

    private static readonly int ColorId =
        Shader.PropertyToID("_BaseColor");

    private static readonly int AdditionalPropertyId =
        Shader.PropertyToID("_TestAdditionalProperty");

    // RGBだけでなくAlphaの保持も検証する
    private static readonly Color OriginalColor =
        new Color(0.8f, 0.6f, 0.4f, 0.75f);

    private readonly List<MeshRenderer> _renderers =
        new List<MeshRenderer>();

    private GameObject _testRoot;
    private Component _gameManager;
    private Behaviour _dimming;

    private Material _materialA;
    private Material _materialB;

    private MaterialPropertyBlock _propertyBlock;

    [SetUp]
    public void SetUp()
    {
        _renderers.Clear();

        _materialA =
            BackgroundTestUtility.CreateMaterial(OriginalColor);

        _materialB =
            BackgroundTestUtility.CreateMaterial(OriginalColor);

        _propertyBlock = new MaterialPropertyBlock();

        _testRoot = new GameObject("Dimming Test Root");

        Transform[] backgroundRoots = new Transform[3];

        for (int layer = 0; layer < 3; layer++)
        {
            GameObject root =
                new GameObject($"Background Layer {layer}");

            root.transform.SetParent(
                _testRoot.transform, false);

            backgroundRoots[layer] = root.transform;

            for (int tile = 0; tile < 3; tile++)
            {
                Material material =
                    layer == 2 && tile == 1
                        ? _materialB
                        : _materialA;

                MeshRenderer renderer =
                    BackgroundTestUtility.CreateTile(
                        root.transform,
                        $"Tile {tile}",
                        Vector3.right *
                            tile *
                            BackgroundTestUtility.TileWidth,
                        material);

                _renderers.Add(renderer);
            }
        }

        // GameManagerの実際のゲーム開始処理や
        // 敵の出現、シーン遷移を実行させない
        GameObject managerObject =
            new GameObject("Test GameManager");

        managerObject.transform.SetParent(
            _testRoot.transform, false);

        managerObject.SetActive(false);

        Type gameManagerType =
            BackgroundTestUtility.GetComponentType(
                "GameManager");

        _gameManager =
            managerObject.AddComponent(gameManagerType);

        // 非アクティブ状態でInspector相当の参照を設定する
        GameObject dimmingObject =
            new GameObject("Test BackgroundDimming");

        dimmingObject.transform.SetParent(
            _testRoot.transform, false);

        dimmingObject.SetActive(false);

        Type dimmingType =
            BackgroundTestUtility.GetComponentType(
                "BackgroundDimming");

        _dimming =
            (Behaviour)dimmingObject.AddComponent(dimmingType);

        BackgroundTestUtility.SetField(
            _dimming, "_gameManager", _gameManager);

        BackgroundTestUtility.SetField(
            _dimming, "_backgroundRoots", backgroundRoots);

        BackgroundTestUtility.SetField(
            _dimming, "_dimmingStartTime", DimmingStartTime);

        BackgroundTestUtility.SetField(
            _dimming, "_dimmingEndTime", DimmingEndTime);

        BackgroundTestUtility.SetField(
            _dimming, "_finalBrightness", FinalBrightness);

        // Awakeだけを明示的に実行し、
        // テスト対象を初期化する
        BackgroundTestUtility.Invoke(_dimming, "Awake");

        SetGameState(false, false, 0f);
    }

    [TearDown]
    public void TearDown()
    {
        if (_testRoot != null)
        {
            UnityEngine.Object.DestroyImmediate(_testRoot);
        }

        if (_materialA != null)
        {
            UnityEngine.Object.DestroyImmediate(_materialA);
        }

        if (_materialB != null)
        {
            UnityEngine.Object.DestroyImmediate(_materialB);
        }

        _renderers.Clear();
    }

    [Test]
    public void Initialization_RegistersAllNineRenderers()
    {
        List<MeshRenderer> registered =
            BackgroundTestUtility.GetField<List<MeshRenderer>>(
                _dimming, "_renderers");

        Assert.That(registered.Count, Is.EqualTo(9));

        CollectionAssert.AreEquivalent(
            _renderers, registered);

        AssertBrightness(1f);
    }

    [Test]
    public void BeforeGameStart_BrightnessRemainsNormal()
    {
        SetGameState(false, false, 60f);

        UpdateDimming();

        AssertBrightness(1f);
    }

    [TestCase(0f, 1f)]
    [TestCase(29.99f, 1f)]
    [TestCase(30f, 1f)]
    [TestCase(30.01f, 0.9996667f)]
    [TestCase(33.75f, 0.875f)]
    [TestCase(37.5f, 0.75f)]
    [TestCase(41.25f, 0.625f)]
    [TestCase(44.99f, 0.5003333f)]
    [TestCase(45f, 0.5f)]
    [TestCase(45.01f, 0.5f)]
    [TestCase(60f, 0.5f)]
    [TestCase(180f, 0.5f)]
    public void Dimming_ProducesExpectedBrightness(
        float elapsed,
        float expectedBrightness)
    {
        SetGameState(true, false, elapsed);

        UpdateDimming();

        AssertBrightness(expectedBrightness);

        LogAssert.NoUnexpectedReceived();
    }

    [Test]
    public void Dimming_UsesConfiguredFinalBrightness()
    {
        BackgroundTestUtility.SetField(
            _dimming, "_finalBrightness", 1f / 3f);

        SetGameState(true, false, 45f);

        UpdateDimming();

        AssertBrightness(1f / 3f);
    }

    [Test]
    public void Dimming_RepeatedUpdatesDoNotAccumulateDarkness()
    {
        SetGameState(true, false, 37.5f);

        for (int i = 0; i < 100; i++)
        {
            UpdateDimming();

            AssertBrightness(0.75f);
        }
    }

    [Test]
    public void Dimming_MaterialSwappingPreservesBrightness()
    {
        SetGameState(true, false, 37.5f);

        UpdateDimming();
        AssertBrightness(0.75f);

        // 前景のA・B・AをB・A・Bへ切り替える
        _renderers[6].sharedMaterial = _materialB;
        _renderers[7].sharedMaterial = _materialA;
        _renderers[8].sharedMaterial = _materialB;

        // 切り替え直後もPropertyBlockが維持される
        AssertBrightness(0.75f);

        UpdateDimming();

        AssertBrightness(0.75f);

        // 偶数回ループ後を再現する
        _renderers[6].sharedMaterial = _materialA;
        _renderers[7].sharedMaterial = _materialB;
        _renderers[8].sharedMaterial = _materialA;

        UpdateDimming();

        AssertBrightness(0.75f);
    }

    [Test]
    public void Dimming_DoesNotModifySharedMaterials()
    {
        SetGameState(true, false, 45f);

        UpdateDimming();

        BackgroundTestUtility.AssertColor(
            _materialA.GetColor(ColorId),
            OriginalColor);

        BackgroundTestUtility.AssertColor(
            _materialB.GetColor(ColorId),
            OriginalColor);
    }

    [Test]
    public void Dimming_PreservesOtherPropertyBlockValues()
    {
        MeshRenderer renderer = _renderers[0];

        renderer.GetPropertyBlock(_propertyBlock);

        _propertyBlock.SetFloat(
            AdditionalPropertyId, 0.42f);

        renderer.SetPropertyBlock(_propertyBlock);

        SetGameState(true, false, 45f);

        UpdateDimming();

        renderer.GetPropertyBlock(_propertyBlock);

        Assert.That(
            _propertyBlock.GetFloat(AdditionalPropertyId),
            Is.EqualTo(0.42f)
                .Within(BackgroundTestUtility.Tolerance));
    }

    [Test]
    public void Dimming_GameOverPreservesCurrentBrightness()
    {
        SetGameState(true, false, 37.5f);

        UpdateDimming();
        AssertBrightness(0.75f);

        SetGameState(true, true, 60f);

        UpdateDimming();

        AssertBrightness(0.75f);
    }

    [Test]
    public void Dimming_OnDisableRestoresOriginalColor()
    {
        SetGameState(true, false, 45f);

        UpdateDimming();
        AssertBrightness(0.5f);

        BackgroundTestUtility.Invoke(
            _dimming, "OnDisable");

        AssertBrightness(1f);
    }

    private void SetGameState(
        bool gameStarted,
        bool gameOver,
        float elapsed)
    {
        BackgroundTestUtility.SetField(
            _gameManager, "_gameStarted", gameStarted);

        BackgroundTestUtility.SetField(
            _gameManager, "_gameOver", gameOver);

        BackgroundTestUtility.SetField(
            _gameManager, "_startTime",
            Time.time - elapsed);
    }

    private void UpdateDimming()
    {
        BackgroundTestUtility.Invoke(
            _dimming, "Update");
    }

    private void AssertBrightness(float brightness)
    {
        Color expectedColor = OriginalColor;

        expectedColor.r *= brightness;
        expectedColor.g *= brightness;
        expectedColor.b *= brightness;

        // Alphaは変更しない

        foreach (MeshRenderer renderer in _renderers)
        {
            renderer.GetPropertyBlock(_propertyBlock);

            Assert.That(
                _propertyBlock.isEmpty,
                Is.False,
                $"{renderer.name}のPropertyBlockが未設定です。");

            Color actualColor =
                _propertyBlock.GetColor(ColorId);

            BackgroundTestUtility.AssertColor(
                actualColor, expectedColor);
        }
    }
}
