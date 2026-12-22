using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

/// <summary>
/// タイトル画面の泡をクリックして割る。
/// 可視円内の候補を優先し、中心が最も近い泡を1個だけ割る。
/// </summary>
public sealed class TitleBubblePopController : MonoBehaviour
{
    [Header("References")]
    [SerializeField] private Camera _targetCamera;
    [SerializeField] private ParticleSystem[] _bubbleSystems;

    [Header("Click Settings")]
    [SerializeField, Min(0f), Tooltip("画面高1080pxで可視半径に加える操作余白（px）")]
    private float _hitPaddingAt1080p = 3f;

    [SerializeField, Min(0f)]
    private float _minimumHitRadiusPixels = 12f;

    [Header("Pop Sounds")]
    [SerializeField] private AudioSource _popAudioSource;

    [SerializeField]
    private WeightedSeGroup _popSoundGroup =
        new WeightedSeGroup();

    [Header("Optional Effect")]
    [SerializeField] private ParticleSystem _popEffect;

    [SerializeField, Tooltip("起動時に破裂の動きを抑え、最初の絵だけを短くフェードします。")]
    private bool _reducePopMotion;

    // 通常泡3種の可視幅と、破裂シートの最初の弧の実測幅。
    private const float BubbleVisibleFraction = 7f / 8f;
    private const float FirstFrameVisibleFraction = 22f / 32f;
    private const float FirstFrameWidthRatio = 1.05f;

    // クリックされた泡のワールド座標を通知する。
    public event Action<Vector3> BubblePopped;
    
    /// <summary>
    /// シーン遷移演出中の通常泡へのクリック入力を禁止する。
    /// </summary>
    public bool IsTransitionInputBlocked { get; set; }

    private ParticleSystem.Particle[][] _buffers;

    private PointerEventData _pointerEventData;
    private readonly List<RaycastResult> _uiHits =
        new List<RaycastResult>(8);

    private void Awake()
    {
        if (_targetCamera == null)
        {
            _targetCamera = Camera.main;
        }

        if (_targetCamera == null ||
            _bubbleSystems == null ||
            _bubbleSystems.Length == 0)
        {
            Debug.LogError(
                "TitleBubblePopController: カメラまたは泡が未設定です。",
                this);
            enabled = false;
            return;
        }

        // 最大Particle数に合わせて配列を一度だけ確保。
        _buffers = new ParticleSystem.Particle[
            _bubbleSystems.Length][];

        for (int i = 0; i < _bubbleSystems.Length; i++)
        {
            ParticleSystem system = _bubbleSystems[i];

            if (system == null)
            {
                continue;
            }

            int capacity = Mathf.Max(1, system.main.maxParticles);
            _buffers[i] = new ParticleSystem.Particle[capacity];
        }

        // 誤って通常泡を参照しても、発生源を停止したり再利用したりしない。
        if (_popEffect != null && Array.IndexOf(_bubbleSystems, _popEffect) >= 0)
        {
            Debug.LogWarning("通常泡と破裂演出には別のParticle Systemが必要です。", this);
            _popEffect = null;
        }

        if (_popEffect != null && _reducePopMotion)
        {
            var main = _popEffect.main;
            main.startLifetime = 1f / 12f;
            var sheet = _popEffect.textureSheetAnimation;
            sheet.frameOverTime = new ParticleSystem.MinMaxCurve(0f);
            // 専用VFXに設定済みの、不透明から透明へのグラデーションを使う。
            var fade = _popEffect.colorOverLifetime;
            fade.enabled = true;
        }
    }

    private void OnDisable()
    {
        // 別ルートの専用VFXに、無効化前の破裂を残さない。
        if (_buffers != null && _popEffect != null && _popEffect.gameObject.activeInHierarchy)
        {
            _popEffect.Stop(false, ParticleSystemStopBehavior.StopEmittingAndClear);
        }
    }

    private void Update()
    {
        if (IsTransitionInputBlocked)
        {
            return;
        }
        
        Mouse mouse = Mouse.current;

        if (mouse == null ||
            !mouse.leftButton.wasPressedThisFrame)
        {
            return;
        }

        Vector2 screenPoint = mouse.position.ReadValue();

        // uGUIのボタンやロゴに対するクリックを優先する。
        if (IsPointerOverUi(screenPoint))
        {
            return;
        }

        TryPopBubble(screenPoint);
    }

    private bool IsPointerOverUi(Vector2 screenPoint)
    {
        EventSystem eventSystem = EventSystem.current;

        if (eventSystem == null)
        {
            return false;
        }

        if (_pointerEventData == null)
        {
            _pointerEventData = new PointerEventData(eventSystem);
        }

        _pointerEventData.Reset();
        _pointerEventData.position = screenPoint;

        _uiHits.Clear();
        eventSystem.RaycastAll(_pointerEventData, _uiHits);

        // GraphicRaycasterによるUIヒットを優先する。
        for (int i = 0; i < _uiHits.Count; i++)
        {
            if (_uiHits[i].module is GraphicRaycaster)
            {
                return true;
            }
        }

        return false;
    }

    public event Action<Vector2> BackgroundPressed;
    public int LastPopFrame { get; private set; } = -1;
    public Vector2 LastPopPoint { get; private set; }

    private struct BubbleSelection
    {
        public int SystemIndex, ParticleIndex, Count;
        public Vector3 Position;
        public float Radius;
    }

    public bool CanQueryBubbles => isActiveAndEnabled && !IsTransitionInputBlocked &&
        _targetCamera != null && _buffers != null;

    // タッチの除外判定では粒子を削除せず、音や隠し演出も発生させない。
    public bool IsBubbleAt(Vector2 screenPoint) => TrySelectBubble(screenPoint, out _);

    private void TryPopBubble(Vector2 screenPoint)
    {
        if (!TrySelectBubble(screenPoint, out BubbleSelection hit))
        {
            if (CanQueryBubbles && IsFinite(screenPoint.x) && IsFinite(screenPoint.y) &&
                _targetCamera.pixelRect.Contains(screenPoint))
                BackgroundPressed?.Invoke(screenPoint);
            return;
        }

        LastPopFrame = Time.frameCount;
        LastPopPoint = screenPoint;
        // 選択されたParticleのみを削除。
        ParticleSystem targetSystem =
            _bubbleSystems[hit.SystemIndex];

        ParticleSystem.Particle[] targetBuffer =
            _buffers[hit.SystemIndex];

        targetBuffer[hit.ParticleIndex].remainingLifetime = -1f;

        targetSystem.SetParticles(
            targetBuffer, hit.Count);

        _popSoundGroup?.TryPlay(_popAudioSource);

        EmitPopEffect(hit.Position, hit.Radius);

        BubblePopped?.Invoke(hit.Position);
    }

    private bool TrySelectBubble(Vector2 screenPoint, out BubbleSelection hit)
    {
        hit = default;
        if (!CanQueryBubbles || !IsFinite(screenPoint.x) || !IsFinite(screenPoint.y))
            return false;

        int selectedSystem = -1;
        int selectedParticle = -1;
        int selectedAliveCount = 0;

        float padding = _hitPaddingAt1080p * _targetCamera.pixelHeight / 1080f;
        float selectedVisibleRadius = 0f;
        float bestDistanceSquared = float.PositiveInfinity;
        bool bestInside = false;
        Vector3 selectedWorldPosition = Vector3.zero;

        for (int s = 0; s < _bubbleSystems.Length; s++)
        {
            ParticleSystem system = _bubbleSystems[s];

            if (system == null ||
                !system.gameObject.activeInHierarchy)
            {
                continue;
            }

            ParticleSystem.Particle[] buffer = _buffers[s];

            if (buffer == null)
            {
                continue;
            }

            int aliveCount = system.GetParticles(buffer);
            ParticleSystem.MainModule main = system.main;
            float sizeScale = GetSizeScale(system, main);

            for (int i = 0; i < aliveCount; i++)
            {
                ParticleSystem.Particle particle = buffer[i];
                if (particle.remainingLifetime <= 0f)
                {
                    continue;
                }

                Vector3 worldPosition =
                    GetWorldPosition(system, main, particle.position);

                Vector3 screenPosition =
                    _targetCamera.WorldToScreenPoint(worldPosition);

                // カメラの背後は判定しない。
                if (screenPosition.z <= 0f)
                {
                    continue;
                }

                // クリック時点のサイズを一度だけ取得し、判定と破裂で共有する。
                float visibleRadius = particle.GetCurrentSize(system) *
                    sizeScale * 0.5f * BubbleVisibleFraction;
                if (visibleRadius <= 0f || !IsFinite(visibleRadius))
                {
                    continue;
                }

                Vector3 edgePosition = worldPosition +
                    _targetCamera.transform.right * visibleRadius;

                Vector3 screenEdge =
                    _targetCamera.WorldToScreenPoint(edgePosition);

                float visibleRadiusPixels = Vector2.Distance(screenPosition, screenEdge);
                float hitRadius = Mathf.Max(_minimumHitRadiusPixels, visibleRadiusPixels + padding);
                float distanceSquared = (screenPoint - (Vector2)screenPosition).sqrMagnitude;
                if (visibleRadiusPixels <= 0f || !IsFinite(visibleRadiusPixels) ||
                    distanceSquared > hitRadius * hitRadius)
                {
                    continue;
                }

                // 余白だけに触れた泡より可視円内を優先。同距離では先に見つけた粒子を残す。
                bool inside = distanceSquared <= visibleRadiusPixels * visibleRadiusPixels;
                if (selectedSystem < 0 || (inside && !bestInside) ||
                    (inside == bestInside && distanceSquared < bestDistanceSquared))
                {
                    bestInside = inside;
                    bestDistanceSquared = distanceSquared;
                    selectedSystem = s;
                    selectedParticle = i;
                    selectedAliveCount = aliveCount;
                    selectedWorldPosition = worldPosition;
                    selectedVisibleRadius = visibleRadius;
                }
            }
        }

        hit = new BubbleSelection
        {
            SystemIndex = selectedSystem,
            ParticleIndex = selectedParticle,
            Count = selectedAliveCount,
            Position = selectedWorldPosition,
            Radius = selectedVisibleRadius
        };
        return selectedSystem >= 0;
    }

    private static bool IsFinite(float value)
    {
        return !float.IsNaN(value) && !float.IsInfinity(value);
    }

    private static Vector3 GetWorldPosition(
        ParticleSystem system,
        ParticleSystem.MainModule main,
        Vector3 particlePosition)
    {
        switch (main.simulationSpace)
        {
            case ParticleSystemSimulationSpace.World:
                return particlePosition;

            case ParticleSystemSimulationSpace.Custom:
                Transform custom = main.customSimulationSpace;
                return custom != null
                    ? custom.TransformPoint(particlePosition)
                    : system.transform.TransformPoint(particlePosition);

            default:
                return system.transform.TransformPoint(particlePosition);
        }
    }

    private static float GetSizeScale(
        ParticleSystem system,
        ParticleSystem.MainModule main)
    {
        Vector3 scale;

        switch (main.scalingMode)
        {
            case ParticleSystemScalingMode.Hierarchy:
                scale = system.transform.lossyScale;
                break;

            case ParticleSystemScalingMode.Local:
                scale = system.transform.localScale;
                break;

            default:
                // ShapeモードではParticleサイズにScaleを適用しない。
                return 1f;
        }

        return Mathf.Max(
            Mathf.Abs(scale.x),
            Mathf.Abs(scale.y));
    }

    private void EmitPopEffect(Vector3 worldPosition, float visibleRadius)
    {
        // 演出が利用できない場合も、呼び出し元は通常どおり破壊を通知する。
        if (_popEffect == null || !_popEffect.gameObject.activeInHierarchy)
        {
            return;
        }

        var main = _popEffect.main;
        if (_popEffect.particleCount >= main.maxParticles)
        {
            return;
        }

        // 等倍の専用VFXに、元の可視直径の105%で最初の弧を描く。操作余白は含めない。
        float size = 2f * visibleRadius * FirstFrameWidthRatio / FirstFrameVisibleFraction;
        if (!IsFinite(size) || size <= 0f)
        {
            return;
        }

        if (!_popEffect.isPlaying)
        {
            _popEffect.Play(false);
        }

        // 4コマを1粒で再生。連打時も前の粒を消さず、子システムには伝播させない。
        _popEffect.Emit(new ParticleSystem.EmitParams
        {
            position = worldPosition,
            startSize = size,
            velocity = Vector3.zero,
            applyShapeToPosition = false
        }, 1);
    }
}
