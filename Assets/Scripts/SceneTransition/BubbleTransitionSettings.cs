using System;
using UnityEngine;

/// <summary>
/// タイトル初回とリザルト復帰で共通の演出設定。
/// </summary>
[CreateAssetMenu(menuName = "Yokero/Bubble Transition Settings")]
public sealed class BubbleTransitionSettings : ScriptableObject
{
    [Serializable]
    public sealed class BubbleDepth
    {
        [SerializeField] private Texture2D _texture;
        [SerializeField, Range(1, 100)] private int _count;
        [SerializeField] private Vector2 _size;
        [SerializeField] private Vector2 _opacity;
        [SerializeField] private Vector2 _riseSpeed;
        [SerializeField, Min(0f)] private float _sway;

        public Texture2D Texture => _texture;
        public int Count => _count;
        public Vector2 Size => _size;
        public Vector2 Opacity => _opacity;
        public Vector2 RiseSpeed => _riseSpeed;
        public float Sway => _sway;

        internal bool IsValid =>
            _texture != null && _count > 0 &&
            _size.x > 0f && _size.y >= _size.x &&
            _opacity.x >= 0f && _opacity.y >= _opacity.x && _opacity.y <= 1f &&
            _riseSpeed.x > 0f && _riseSpeed.y >= _riseSpeed.x;
    }

    [Header("Timing (seconds, excluding scene loading)")]
    [SerializeField, Min(0.1f)] private float _coverSeconds = 0.45f;
    [SerializeField, Min(0.1f)] private float _revealSeconds = 0.35f;
    [SerializeField, Min(0.01f)] private float _returnTailSeconds = 0.10f;
    [SerializeField, Min(0.1f)] private float _introSeconds = 1.20f;
    [SerializeField, Min(0.01f)] private float _introTailSeconds = 0.24f;
    [SerializeField, Min(0.05f)] private float _introSpeedMultiplier = 0.48f;

    [Header("Return curtain")]
    [Tooltip("Time before the dense wave starts, in seconds.")]
    [SerializeField, Range(0.05f, 0.16f)] private float _leadInSeconds = 0.10f;
    [SerializeField, Range(0.01f, 0.055f)] private float _waveHeight = 0.032f;
    [SerializeField, Range(0.5f, 1.5f)] private float _emissionScale = 1f;
    [SerializeField, Range(0f, 1f)] private float _surfaceDetailOpacity = 0.8f;
    [SerializeField, Range(0f, 1.5f)] private float _outwardDrift = 1f;
    [Header("Return flow")]
    [SerializeField, Range(0f, 0.15f)] private float _surgeHeight = 0.13f;
    [SerializeField, Range(0f, 0.12f)] private float _openingLead = 0.08f;
    [SerializeField, Range(0f, 0.15f)] private float _returnRayOpacity = 0.10f;
    [SerializeField, Range(0.75f, 1.2f)] private float _returnSize = 1f;
    [SerializeField, Range(0f, 0.3f)] private float _leadBubbleRatio = 0.15f;
    [SerializeField, Range(0f, 0.10f)] private float _leadBubbleAdvance = 0.065f;
    [SerializeField, Range(0.5f, 1.5f)] private float _bubbleSeparation = 1f;
    [SerializeField, Range(1f, 1.8f)] private float _foregroundSeparation = 1.3f;
    [SerializeField, Range(0f, 1.5f)] private float _flowInfluence = 1f;
    [SerializeField, Range(0f, 1.5f)] private float _waterDetailStrength = 1f;
    public float LeadBubbleRatio => _leadBubbleRatio;
    public float LeadBubbleAdvance => _leadBubbleAdvance;
    public float BubbleSeparation => _bubbleSeparation;
    public float ForegroundSeparation => _foregroundSeparation;
    public float FlowInfluence => _flowInfluence;
    public float WaterDetailStrength => _waterDetailStrength;
    public float SurgeHeight => _surgeHeight;
    public float OpeningLead => _openingLead;
    public float ReturnRayOpacity => _returnRayOpacity;
    public float ReturnSize => _returnSize;
    public float SurfaceDetailOpacity => _surfaceDetailOpacity;
    public float OutwardDrift => _outwardDrift;
    public float WaveHeight => _waveHeight;
    public float EmissionScale => _emissionScale;

#if UNITY_EDITOR
    [Tooltip("Extra loading wait for visual checks in Play Mode only.")]
    [SerializeField, Range(0f, 10f)] private float _editorHoldSeconds;
    public float EditorHoldSeconds => _editorHoldSeconds;
#endif

    [Header("Intro water and light")]
    [SerializeField] private Color _deepColor = new Color32(6, 28, 54, 255);
    [SerializeField] private Color _middleColor = new Color32(18, 87, 121, 255);
    [SerializeField] private Color _surfaceColor = new Color32(17, 122, 175, 255);
    [SerializeField] private Sprite _lightRays;
    [SerializeField, Range(0f, 0.5f)] private float _lightOpacity = 0.24f;

    [Header("Bubble Depth (back to front)")]
    [Tooltip("Size and Sway use 1080p UI units. Rise Speed uses screen heights per second.")]
    [SerializeField] private BubbleDepth[] _depths;

    public float LeadInSeconds => _leadInSeconds;
    public float CoverSeconds => _coverSeconds;
    public float RevealSeconds => _revealSeconds;
    public float ReturnTailSeconds => _returnTailSeconds;
    public float IntroSeconds => _introSeconds;
    public float IntroTailSeconds => _introTailSeconds;
    public float IntroSpeedMultiplier => _introSpeedMultiplier;
    public Color DeepColor => _deepColor;
    public Color MiddleColor => _middleColor;
    public Color SurfaceColor => _surfaceColor;
    public Sprite LightRays => _lightRays;
    public float LightOpacity => _lightOpacity;
    public BubbleDepth[] Depths => _depths;

    internal bool IsValid()
    {
        if (_depths == null || _depths.Length != 3)
        {
            return false;
        }

        foreach (BubbleDepth depth in _depths)
        {
            if (depth == null || !depth.IsValid)
            {
                return false;
            }
        }

        return _leadBubbleRatio >= 0f && _leadBubbleRatio <= 0.3f &&
            _leadBubbleAdvance >= 0f && _leadBubbleAdvance <= 0.10f &&
            _bubbleSeparation >= 0.5f && _bubbleSeparation <= 1.5f &&
            _foregroundSeparation >= 1f && _foregroundSeparation <= 1.8f &&
            _flowInfluence >= 0f && _flowInfluence <= 1.5f &&
            _waterDetailStrength >= 0f && _waterDetailStrength <= 1.5f &&
            _surgeHeight >= 0f && _surgeHeight <= 0.15f &&
            _openingLead >= 0f && _openingLead <= 0.12f &&
            _returnRayOpacity >= 0f && _returnRayOpacity <= 0.15f &&
            _returnSize >= 0.75f && _returnSize <= 1.2f &&
            _leadInSeconds >= 0.05f && _leadInSeconds <= 0.16f &&
            _waveHeight >= 0.01f && _waveHeight <= 0.055f && _emissionScale >= 0.5f && _emissionScale <= 1.5f &&
            _coverSeconds >= _leadInSeconds + 0.1f && _revealSeconds > 0f && _returnTailSeconds > 0f &&
            _introSeconds > _introTailSeconds && _introTailSeconds > 0f &&
            _introSpeedMultiplier > 0f;
    }
}
