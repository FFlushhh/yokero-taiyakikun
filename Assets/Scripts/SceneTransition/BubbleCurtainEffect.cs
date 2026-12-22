using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 復帰時は水流と泡を別々に進め、初回の登場には既存の遮蔽面を使う。
/// </summary>
public sealed class BubbleCurtainEffect : MonoBehaviour
{
    private BubbleTransitionSettings _settings;
    private BubbleCurtainLayer[] _layers;
    private Image _cover;
    private Image _rays;
    private BubbleWaterFlowLayer _coverage;
    private bool _draining;
    private float _motionAge;
    private float _elapsed;
    private BubbleSurfaceDetail _detail;
    private static int _sequence = System.Environment.TickCount;

    // Unityのゲーム用乱数列には触れない。再現テストでは初期化前に指定できる。
    internal int? Seed { get; set; }

    internal Vector2 Origin { get; set; } = new Vector2(0.5f, 0.2f);

    internal void Initialize(BubbleTransitionSettings settings, bool returning)
    {
        _settings = settings;
        if (returning)
        {
            _coverage = CreateFullScreenGraphic<BubbleWaterFlowLayer>("WaterFlow");
        }
        else
        {
            _cover = CreateFullScreenGraphic<Image>("ScreenCover");
        }

        if (settings.LightRays != null)
        {
            _rays = CreateFullScreenGraphic<Image>("LightRays");
            _rays.sprite = settings.LightRays;
            _rays.rectTransform.offsetMin = new Vector2(-32f, -32f);
            _rays.rectTransform.offsetMax = new Vector2(32f, 32f);
        }

        if (returning)
        {
            _detail = CreateFullScreenGraphic<BubbleSurfaceDetail>("SurfaceDetail");
        }
        Seed ??= returning ? unchecked(++_sequence) : 173;
        var random = new System.Random(Seed.Value);
        _layers = new BubbleCurtainLayer[settings.Depths.Length];
        for (int i = 0; i < _layers.Length; i++)
        {
            BubbleCurtainLayer layer = CreateFullScreenGraphic<BubbleCurtainLayer>($"Bubbles {i + 1}");
            // 初期配置で同じ層の確定済みの泡を参照するため先に登録する。
            _layers[i] = layer;
            layer.Initialize(settings.Depths[i], random, returning, i, settings, Origin, _layers);
        }

        Advance(0f, returning ? 0f : 1f, 0f);
    }

    // 表示前だけ呼ぶ。始点が変わった場合にも確保済みの配列を利用する。
    internal void UpdateReturnOrigin(Vector2 origin)
    {
        if (Origin.Equals(origin))
        {
            return;
        }

        Origin = origin;
        foreach (BubbleCurtainLayer layer in _layers)
        {
            layer.SetOrigin(origin);
        }
        Advance(0f, 0f, 0f);
    }

    internal bool HasCoveredMesh => _coverage != null && _coverage.HasCoveredMesh;

    internal bool IsEmpty
    {
        get
        {
            if (!_draining || _elapsed < _settings.RevealSeconds + _settings.ReturnTailSeconds)
            {
                return false;
            }

            foreach (BubbleCurtainLayer layer in _layers)
            {
                if (!layer.IsEmpty)
                {
                    return false;
                }
            }
            return true;
        }
    }

    internal void StopEmission()
    {
        if (_draining)
        {
            return;
        }

        _draining = true;

        foreach (BubbleCurtainLayer layer in _layers)
        {
            layer.StopEmission();
        }
    }

    internal void Advance(float deltaTime, float cover, float revealSeconds)
    {
        _motionAge += deltaTime;
        if (_coverage != null)
        {
            _elapsed = revealSeconds;
            float open = Mathf.Clamp01(revealSeconds / _settings.RevealSeconds);
            _coverage.SetFlow(_settings, _motionAge, cover, open, Origin.x);
            _detail.Refresh(_coverage, Origin, _motionAge, _settings.LeadInSeconds, open, _settings.SurfaceDetailOpacity);
            if (_rays != null)
            {
                float alpha = Mathf.SmoothStep(0f, 1f, (cover - 0.4f) / 0.6f) *
                    (1f - Mathf.SmoothStep(0f, 1f, open));
                _rays.color = new Color(0.72f, 0.92f, 1f, alpha * _settings.ReturnRayOpacity);
                _rays.rectTransform.anchoredPosition = new Vector2(18f * Mathf.Sin(_motionAge * 2f), Mathf.SmoothStep(-22f, 24f, open));
            }
            foreach (BubbleCurtainLayer layer in _layers)
            {
                layer.Advance(deltaTime, 1f, 1f);
            }
            return;
        }

        float revealDuration = _settings.IntroSeconds - _settings.IntroTailSeconds;
        float tailDuration = _settings.IntroTailSeconds;

        float reveal = Mathf.Clamp01(revealSeconds / revealDuration);
        float tail = Mathf.InverseLerp(revealDuration, revealDuration + tailDuration, revealSeconds);
        float coverAlpha = Mathf.SmoothStep(0f, 1f, cover) * (1f - EaseOut(reveal));
        Color water = cover < 1f
            ? Color.Lerp(_settings.DeepColor, _settings.MiddleColor, Mathf.SmoothStep(0f, 1f, cover))
            : Color.Lerp(_settings.MiddleColor, _settings.SurfaceColor, Mathf.SmoothStep(0f, 1f, reveal));
        water.a = coverAlpha;
        _cover.color = water;

        if (_rays != null)
        {
            float light = Mathf.SmoothStep(0.3f, 1f, cover) * (0.65f + 0.35f * reveal);
            _rays.color = new Color(0.72f, 0.92f, 1f, light * coverAlpha * _settings.LightOpacity);
            _rays.rectTransform.anchoredPosition =
                new Vector2(Mathf.Sin(_motionAge * 1.15f) * 12f, Mathf.Sin(_motionAge * 0.8f) * 15f);
        }

        float opacity = 1f - Mathf.SmoothStep(0f, 1f, tail);

        foreach (BubbleCurtainLayer layer in _layers)
        {
            layer.Advance(deltaTime, _settings.IntroSpeedMultiplier, opacity);
        }
    }

    internal static float EaseOut(float progress) => 1f - (1f - progress) * (1f - progress);

    private T CreateFullScreenGraphic<T>(string objectName) where T : Graphic
    {
        var child = new GameObject(objectName, typeof(RectTransform), typeof(CanvasRenderer));
        var rect = (RectTransform)child.transform;
        rect.SetParent(transform, false);
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = rect.offsetMax = Vector2.zero;
        T graphic = child.AddComponent<T>();
        graphic.raycastTarget = false;
        return graphic;
    }
}
