using System;
using UnityEngine;

/// <summary>
/// 横方向に並んだ3枚のQuadを使用して、
/// 背景を継ぎ目なく無限スクロールさせる。
/// 2種類のマテリアルを交互に配置することで、
/// ループ前後の画像の連続性を維持する。
/// </summary>
[DisallowMultipleComponent]
public sealed class SeamlessBackgroundScroller : MonoBehaviour
{
    private const float PositionTolerance = 0.001f;

    [Header("Scroll Settings")]
    [SerializeField] private GameManager _gameManager;
    private double _gain;
    private double _initialArea;
    private double _extraTime;
    private double _lastElapsed;
    private double _lastBoost;
    [Tooltip("1秒あたりのスクロール距離（ワールド単位）")]
    [SerializeField, Min(0f)]
    private float _scrollSpeed = 0.5f;

    [Header("Tile Renderers")]
    [SerializeField] private MeshRenderer _firstTile;
    [SerializeField] private MeshRenderer _secondTile;
    [SerializeField] private MeshRenderer _thirdTile;

    private float _tileWidth;
    private Vector3 _initialPosition;
    private double _startTime;

    private Material _materialA;
    private Material _materialB;

    private bool _isMaterialOrderSwapped;
    private bool _stoppedByGameOver;

    private void Start()
    {
        if (!TryInitialize())
        {
            enabled = false;
        }
    }

    private void Update()
    {
        // 終了演出中に管理元が破棄されても、最後に描画した位置と並びを保つ。
        if (_stoppedByGameOver || _scrollSpeed <= 0f)
        {
            return;
        }

        if (_gameManager && _gameManager.GameOver)
        {
            _stoppedByGameOver = true;
            return;
        }

        double elapsedTime = Time.timeAsDouble - _startTime;
        // 等速分と加速分を分け、開始前に流れた背景の位置を維持する。
        if (_gain > 0d)
        {
            if (_gameManager && _gameManager.GameStarted)
            {
                float seconds = _gameManager.ElapsedGameTime;
                _extraTime = _gain * (GameDifficulty.Integral(seconds) - _initialArea);
                _lastBoost = _gain * GameDifficulty.Evaluate(seconds);
            }
            else
            {
                // プレイ中に参照を失った場合は、直前の速さで流し続ける。
                _extraTime += (elapsedTime - _lastElapsed) * _lastBoost;
            }
            _lastElapsed = elapsedTime;
        }
        double totalDistance = (elapsedTime + _extraTime) * _scrollSpeed;

        // 1タイル分の移動距離を周期として座標を更新する
        double loopIndex = Math.Floor(totalDistance / _tileWidth);
        float offset = (float)(totalDistance % _tileWidth);

        transform.position =
            _initialPosition + Vector3.left * offset;

        // ループ回数の偶奇によって画像の並び順を決定する
        bool shouldSwap = loopIndex % 2d != 0d;

        if (shouldSwap != _isMaterialOrderSwapped)
        {
            ApplyMaterialOrder(shouldSwap);
        }
    }

    /// <summary>
    /// タイルの参照・配置を検証し、
    /// スクロールに必要な初期状態を取得する。
    /// </summary>
    private bool TryInitialize()
    {
        if (!ValidateTileReferences())
        {
            return false;
        }

        _materialA = _firstTile.sharedMaterial;
        _materialB = _secondTile.sharedMaterial;

        if (_materialA == null ||
            _materialB == null ||
            _thirdTile.sharedMaterial != _materialA)
        {
            Debug.LogError(
                "背景マテリアルをA・B・Aの順番で設定してください。",
                this);

            return false;
        }

        Bounds firstBounds = _firstTile.bounds;
        Bounds secondBounds = _secondTile.bounds;
        Bounds thirdBounds = _thirdTile.bounds;

        // TransformのScaleではなく、実際のワールド幅を使用する
        _tileWidth = firstBounds.size.x;

        if (_tileWidth <= PositionTolerance)
        {
            Debug.LogError(
                "背景タイルの幅が不正です。",
                this);

            return false;
        }

        if (!ValidateTileLayout(
                firstBounds,
                secondBounds,
                thirdBounds))
        {
            return false;
        }

        if (!ValidateCameraCoverage(firstBounds, thirdBounds))
        {
            return false;
        }

        _initialPosition = transform.position;
        _stoppedByGameOver = false;
        _startTime = Time.timeAsDouble;
        _extraTime = _lastBoost = _lastElapsed = 0d;
        float multiplier = _gameManager ? _gameManager.MaxBackgroundSpeedMultiplier : 1f;
        _gain = multiplier > 1f && !float.IsInfinity(multiplier) ? multiplier - 1d : 0d;
        // デバッグ開始や途中からの初期化では、それ以前の加速距離を除外する。
        _initialArea = _gameManager
            ? GameDifficulty.Integral(_gameManager.GameStarted
                ? _gameManager.ElapsedGameTime : _gameManager.debugStartTime)
            : 0d;

        ApplyMaterialOrder(false);

        return true;
    }

    /// <summary>
    /// 3枚の異なるタイルが同じルートに属しているか検証する
    /// </summary>
    private bool ValidateTileReferences()
    {
        if (_firstTile == null ||
            _secondTile == null ||
            _thirdTile == null ||
            _firstTile == _secondTile ||
            _firstTile == _thirdTile ||
            _secondTile == _thirdTile)
        {
            Debug.LogError(
                "3つの異なるMeshRendererを設定してください。",
                this);

            return false;
        }

        if (!BelongsToScroller(_firstTile) ||
            !BelongsToScroller(_secondTile) ||
            !BelongsToScroller(_thirdTile))
        {
            Debug.LogError(
                "すべての背景タイルを同じスクロールルートに配置してください。",
                this);

            return false;
        }

        return true;
    }

    private bool BelongsToScroller(MeshRenderer tile)
    {
        Transform tileTransform = tile.transform;

        return tileTransform == transform ||
               tileTransform.IsChildOf(transform);
    }

    /// <summary>
    /// タイルのサイズと配置が連続しているか検証する
    /// </summary>
    private bool ValidateTileLayout(
        Bounds first,
        Bounds second,
        Bounds third)
    {
        bool hasEqualSize =
            IsApproximatelyEqual(first.size.x, second.size.x) &&
            IsApproximatelyEqual(first.size.x, third.size.x) &&
            IsApproximatelyEqual(first.size.y, second.size.y) &&
            IsApproximatelyEqual(first.size.y, third.size.y);

        bool hasEqualHeight =
            IsApproximatelyEqual(first.center.y, second.center.y) &&
            IsApproximatelyEqual(first.center.y, third.center.y);

        // 隣接するタイルの端が一致していることを確認する
        bool isAdjacent =
            IsApproximatelyEqual(first.max.x, second.min.x) &&
            IsApproximatelyEqual(second.max.x, third.min.x);

        if (!hasEqualSize || !hasEqualHeight || !isAdjacent)
        {
            Debug.LogError(
                "背景タイルのサイズ、Y座標、または横方向の配置が不正です。",
                this);

            return false;
        }

        return true;
    }

    /// <summary>
    /// スクロール中もカメラの描画範囲を
    /// 背景タイルで覆えるか検証する。
    /// </summary>
    private bool ValidateCameraCoverage(Bounds first, Bounds third)
    {
        Camera mainCamera = Camera.main;

        if (mainCamera == null || !mainCamera.orthographic)
        {
            Debug.LogError(
                "OrthographicのMain Cameraが必要です。",
                this);

            return false;
        }

        float cameraHalfHeight = mainCamera.orthographicSize;
        float cameraHalfWidth = cameraHalfHeight * mainCamera.aspect;

        Vector3 cameraPosition = mainCamera.transform.position;

        float cameraLeft = cameraPosition.x - cameraHalfWidth;
        float cameraRight = cameraPosition.x + cameraHalfWidth;
        float cameraBottom = cameraPosition.y - cameraHalfHeight;
        float cameraTop = cameraPosition.y + cameraHalfHeight;

        // 左端は初期位置、右端はループ直前が最も厳しい条件となる
        bool coversHorizontally =
            first.min.x <= cameraLeft + PositionTolerance &&
            third.max.x - _tileWidth >=
                cameraRight - PositionTolerance;

        bool coversVertically =
            first.min.y <= cameraBottom + PositionTolerance &&
            first.max.y >= cameraTop - PositionTolerance;

        if (!coversHorizontally || !coversVertically)
        {
            Debug.LogError(
                "背景タイルがカメラの描画範囲を覆っていません。",
                this);

            return false;
        }

        return true;
    }

    /// <summary>
    /// ループ回数に応じてA・B・AまたはB・A・Bを配置する。
    /// マテリアルの複製やアセット自体の変更は行わない。
    /// </summary>
    private void ApplyMaterialOrder(bool isSwapped)
    {
        Material outerMaterial =
            isSwapped ? _materialB : _materialA;

        Material innerMaterial =
            isSwapped ? _materialA : _materialB;

        _firstTile.sharedMaterial = outerMaterial;
        _secondTile.sharedMaterial = innerMaterial;
        _thirdTile.sharedMaterial = outerMaterial;

        _isMaterialOrderSwapped = isSwapped;
    }

    private static bool IsApproximatelyEqual(float a, float b)
    {
        return Mathf.Abs(a - b) <= PositionTolerance;
    }
}