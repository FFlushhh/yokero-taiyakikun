using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 同じ泡素材を使う1層分の泡を、1つのuGUIメッシュにまとめて描く。
/// </summary>
public sealed class BubbleCurtainLayer : Graphic
{
    // 3枚とも上下の透明な余白は画像の 1/16。見える縁で発生・退出を判定する。
    internal const float VisibleRadius = 7f / 16f;

    private struct Bubble
    {
        public float X;
        public float Y;
        public float Size;
        public float Opacity;
        public float Speed;
        public float Sway;
        public float Frequency;
        public float Phase;
        public float Delay;
        public float StartY;
        public float Acceleration;
        public float Growth;
        public float Drift;
        public bool Exited;
    }

    private Bubble[] _bubbles;
    private BubbleCurtainLayer[] _layers;
    private float[] _candidates;
    private float[] _costs;


    private Texture2D _texture;
    private float _age;
    private float _opacity = 1f;
    private bool _returning;
    private bool _draining;
    private int _layer;
    private System.Random _random;
    private BubbleTransitionSettings _settings;
    private Vector2 _origin = new Vector2(0.5f, 0.2f);

    internal bool IsEmpty { get; private set; }

    public override Texture mainTexture => _texture != null ? _texture : base.mainTexture;

    internal void Initialize(
        BubbleTransitionSettings.BubbleDepth depth, System.Random random,
        bool returning, int layer, BubbleTransitionSettings settings, Vector2 origin,
        BubbleCurtainLayer[] layers)
    {
        _returning = returning;
        _texture = depth.Texture;
        if (returning)
        {
            _layers = layers;
            int candidates = layer == 2 ? 6 : 4;
            _candidates = new float[candidates];
            _costs = new float[candidates];
            _layer = layer;
            _settings = settings;
            _random = random;
            int capacity = layer == 0 ? 64 : layer == 1 ? 48 : 16;
            int count = Mathf.Clamp(Mathf.RoundToInt(depth.Count *
                (layer == 0 ? 0.34f : layer == 1 ? 0.46f : 0.17f) * settings.EmissionScale), 3, capacity);
            _bubbles = new Bubble[count];
            SetOrigin(origin);
            SetAllDirty();
            return;
        }

        _bubbles = new Bubble[depth.Count];
        raycastTarget = false;

        // 横方向を均等に散らし、列内と上下方向にはばらつきを持たせる。
        int columns = Mathf.CeilToInt(Mathf.Sqrt(depth.Count * 16f / 9f));
        int rows = Mathf.CeilToInt((float)depth.Count / columns);
        for (int i = 0; i < _bubbles.Length; i++)
        {
            float y = (i / columns + Sample(random)) / rows;
            float size = Mathf.Lerp(depth.Size.x, depth.Size.y, Sample(random));
            float speed = Mathf.Lerp(depth.RiseSpeed.x, depth.RiseSpeed.y, Sample(random));
            _bubbles[i] = new Bubble
            {
                X = (i % columns + Sample(random)) / columns,
                Y = y,
                Size = size,
                Opacity = Mathf.Lerp(depth.Opacity.x, depth.Opacity.y, Sample(random)),
                Speed = speed,
                Sway = depth.Sway * Mathf.Lerp(0.45f, 1f, Sample(random)),
                Frequency = Mathf.Lerp(2f, 4f, Sample(random)),
                Phase = Sample(random) * 2f * Mathf.PI
            };
        }

        SetAllDirty();
    }

    internal void SetOrigin(Vector2 origin)
    {
        // 再配置前の個体をSpawnの密集判定に含めない。
        System.Array.Clear(_bubbles, 0, _bubbles.Length);
        _origin = origin;
        float lead = _settings.LeadInSeconds;
        for (int i = 0; i < _bubbles.Length; i++)
        {
            bool pilot = _layer == 0 && i < 3;
            float delay = pilot ? lead * (i == 0 ? 0f : i == 1 ? 0.35f : 0.75f) : lead;
            Spawn(i, delay, pilot, true);
        }
    }

    private void Spawn(int index, float delay, bool pilot, bool initial = false)
    {
        var depth = _settings.Depths[_layer];
        float scale = Sample(_random);
        float size = Mathf.Lerp(depth.Size.x, depth.Size.y, scale) *
            (_layer == 0 ? 0.26f : _layer == 1 ? 0.40f : 0.50f) * _settings.ReturnSize / 1080f;
        float k = Mathf.Lerp(9f, 18f, Sample(_random));
        float startY = pilot ? _origin.y : -size * VisibleRadius;
        float travel = 1f + size * VisibleRadius - startY;
        float speed = Mathf.Lerp(depth.RiseSpeed.x, depth.RiseSpeed.y,
            Mathf.Lerp(scale, Sample(_random), 0.4f)) *
            (_layer == 0 ? 0.91f : _layer == 1 ? 1.05f : 1.18f);
        float drain = _settings.RevealSeconds + _settings.ReturnTailSeconds;
        if (initial && !pilot)
        {
            // 遠景を終盤に急加速させず、加速中の移動損失を見込んで発生時刻を先に決める。
            float latest = _settings.CoverSeconds + drain - travel / speed - 0.42f / k;
            float end = Mathf.Clamp(latest, delay, _settings.CoverSeconds);
            // 発生の山を後半に寄せ、最後の一斉発生を避ける。
            int skip = _layer == 0 ? 3 : 0;
            float u = (index - skip + Sample(_random)) / (_bubbles.Length - skip);
            float phase = u < 0.7f ? Mathf.Sqrt(0.7f * u) : 1f - Mathf.Sqrt(0.3f * (1f - u));
            float scheduled = Mathf.Lerp(delay, end, _layer == 2 ? 0.36f + 0.64f * phase : phase);
            int leaders = Mathf.RoundToInt((_bubbles.Length - skip) * _settings.LeadBubbleRatio);
            if (index - skip < leaders)
            {
                // 先行群だけを前倒しし、最初の3個と後続の退出余韻を保つ。
                float strength = Mathf.Clamp01(_settings.LeadBubbleAdvance / 0.065f);
                float rank = (index - skip + 0.5f) / leaders;
                float earliest = delay + rank * Mathf.Min(0.06f, end - delay);
                scheduled = Mathf.Min(scheduled, Mathf.Max(earliest, scheduled - _settings.LeadBubbleAdvance));
                // 速度帯を越えずに遮蔽直前の目標高度に近づける。
                float available = Mathf.Max(0.01f, _settings.CoverSeconds - scheduled);
                float target = _layer == 0 ? 0.58f : _layer == 1 ? 0.84f : 0.91f;
                float limit = _layer == 0 ? 2.10f : _layer == 1 ? 3.18f : 4.15f;
                float required = (target - startY) / Distance(available, k);
                speed = Mathf.Lerp(speed, Mathf.Max(speed, Mathf.Min(limit, required)), strength);
            }
            delay = scheduled;
        }
        // 待機中はいつ発生が止まっても残り時間内で退出できる個体だけを発生させる。
        float budget = Mathf.Max(0f, _settings.CoverSeconds - delay) + drain;
        float minimum = travel / Distance(budget, k);
        float margin = initial ? 1.001f : 1.01f + _layer * 0.085f + Sample(_random) * 0.045f;
        float span = pilot ? index * 0.045f :
            Mathf.SmoothStep(0.12f, 1f, delay / (_settings.CoverSeconds * 0.6f));
        float velocity = Mathf.Max(speed, minimum * margin);
        float x = pilot ? _origin.x + (index == 1 ? -1f : 1f) * span * 0.45f :
            SelectPosition(index, delay, size, velocity, k, span, initial);

        _bubbles[index] = new Bubble
        {
            X = Mathf.Clamp01(x), Y = startY, StartY = startY, Delay = delay, Size = size,
            Speed = velocity,
            Acceleration = k, Growth = pilot ? 0.050f : 0f,
            Sway = depth.Sway * Mathf.Lerp(0.32f, 0.56f + 0.12f * _layer, Sample(_random)),
            Frequency = Mathf.Lerp(4f, 9f, Sample(_random)),
            Phase = Sample(_random) * 2f * Mathf.PI,
            Drift = Sample(_random) * 2f * Mathf.PI,
            Opacity = Mathf.Lerp(depth.Opacity.x, depth.Opacity.y, Sample(_random))
        };
    }

    // 発生時にだけ候補を評価する。既に見えている泡は移動させない。
    private float SelectPosition(int index, float delay, float size, float speed, float k, float span, bool initial)
    {
        Rect rect = rectTransform.rect;
        float aspect = rect.height > 0f && rect.width > 0f ? rect.width / rect.height : 16f / 9f;
        int count = _candidates.Length;
        for (int i = 0; i < count; i++)
        {
            float sample = Sample(_random);
            float lane = ((index * 5 + i * 3) % 8 + sample) / 8f;
            if (_layer == 2)
            {
                // 左右に各3候補。端とロゴ中央の両方に余白を残す。
                int band = (index + i / 2) % 3;
                float edge = 0.07f + 0.22f * ((band + sample) / 3f);
                _candidates[i] = ((index + i) & 1) == 0 ? edge : 1f - edge;
            }
            else
            {
                _candidates[i] = Mathf.Lerp(_origin.x, lane, span);
            }
            _costs[i] = 0f;
        }

        // 初回は奥から順に確定する。起点変更前の未更新の層は参照しない。
        int last = initial ? _layer : _layers.Length - 1;
        for (int step = 1; step <= 3; step++)
        {
            float age = step * 0.08f;
            float y = speed * Distance(age, k) - size * VisibleRadius;
            for (int depth = 0; depth <= last; depth++)
            {
                Bubble[] peers = _layers[depth]._bubbles;
                float spacing = _settings.BubbleSeparation;
                if (depth == 2 && _layer == 2)
                {
                    spacing *= _settings.ForegroundSeparation;
                }
                else if (depth < 2 && _layer < 2)
                {
                    spacing *= depth == 0 && _layer == 0 ? 0.75f : 0.9f;
                }

                for (int j = 0; j < peers.Length; j++)
                {
                    ref Bubble peer = ref peers[j];
                    float otherAge = delay + age - peer.Delay;
                    if ((depth == _layer && j == index) || peer.Size <= 0f || peer.Exited || otherAge < 0f)
                    {
                        continue;
                    }
                    float otherY = peer.StartY + peer.Speed * Distance(otherAge, peer.Acceleration);
                    // 旋回と横揺れの誤差を見込み、中心軌道の周囲にも小さな余裕を取る。
                    float reach = (size + peer.Size) * VisibleRadius * spacing + 0.022f;
                    float dy = otherY - y;
                    if (Mathf.Abs(dy) >= reach)
                    {
                        continue;
                    }
                    for (int i = 0; i < count; i++)
                    {
                        float dx = (_candidates[i] - peer.X) * aspect;
                        float cost = Mathf.Max(0f, 1f - (dx * dx + dy * dy) / (reach * reach));
                        _costs[i] += cost * cost * (depth == 2 && _layer == 2 ? 6f : 1f);
                    }
                }
            }
        }

        int best = 0;
        for (int i = 1; i < count; i++)
        {
            if (_costs[i] < _costs[best])
            {
                best = i;
            }
        }
        return _candidates[best];
    }

    private static float Distance(float age, float k) =>
        age - 0.42f * (1f - Mathf.Exp(-k * age)) / k;

    internal void StopEmission()
    {
        _draining = true;
        for (int i = 0; i < _bubbles.Length; i++)
        {
            if (_bubbles[i].Delay >= _age)
            {
                _bubbles[i].Exited = true;
            }
        }
    }

    internal void Advance(float deltaTime, float flow, float opacity)
    {
        _age += deltaTime;
        _opacity = opacity;
        IsEmpty = true;
        for (int i = 0; i < _bubbles.Length; i++)
        {
            ref Bubble bubble = ref _bubbles[i];
            if (!_returning)
            {
                bubble.Y += bubble.Speed * flow * deltaTime;
                continue;
            }
            if (bubble.Exited || _age <= bubble.Delay)
            {
                continue;
            }

            bubble.Y = bubble.StartY + bubble.Speed * Distance(_age - bubble.Delay, bubble.Acceleration);
            // 上昇流の速い位置で先行させる。画面両端では補正が消え、退出時刻を変えない。
            float h = Mathf.Clamp01(bubble.Y);
            bubble.Y += 0.045f * _settings.FlowInfluence * h * (1f - h) * BubbleWaterFlowLayer.Current(bubble.X, h, _age);
            if (bubble.Y - bubble.Size * VisibleRadius >= 1f)
            {
                if (_draining)
                {
                    bubble.Exited = true;
                }
                else
                {
                    Spawn(i, Mathf.Max(_age, _settings.CoverSeconds) + Sample(_random) * 0.22f, false);
                }
                continue;
            }
            IsEmpty = false;
        }
        SetVerticesDirty();
    }

    private static readonly Unity.Profiling.ProfilerMarker MeshMarker =
        new Unity.Profiling.ProfilerMarker("BubbleTransition.Mesh.BubbleCurtainLayer");

    protected override void OnPopulateMesh(VertexHelper vertices)
    {
        using var marker = MeshMarker.Auto();
        vertices.Clear();
        if (_bubbles == null || _opacity <= 0f)
        {
            return;
        }

        Rect rect = rectTransform.rect;
        foreach (Bubble bubble in _bubbles)
        {
            if (bubble.Exited || (_returning && _age < bubble.Delay))
            {
                continue;
            }

            float local = _age - bubble.Delay;
            float angle = local * bubble.Frequency;
            float sway = Mathf.Sin(bubble.Phase + angle) * bubble.Sway;
            if (_returning)
            {
                sway += Mathf.Sin(bubble.Drift + angle * 0.63f) * bubble.Sway * 0.35f;
                // 同じ水流に乗せつつ、個体の位相と発生点からの距離で軌道を分ける。
                float current = BubbleWaterFlowLayer.Current(bubble.X, bubble.Y, _age);
                // 泡が上がるにつれて流れを左右へ分け、ロゴ中央に視線を戻す。
                float height = Mathf.SmoothStep(0f, 1f, (bubble.Y - 0.12f) / 0.70f);
                float side = Mathf.Clamp((bubble.X - 0.5f) * 6f, -1f, 1f);
                float room = Mathf.Clamp01(5f * Mathf.Min(bubble.X, 1f - bubble.X));
                sway += height * side * (18f + 42f * _layer) * _settings.OutwardDrift;
                float spread = Mathf.Clamp((bubble.X - _origin.x) * 4f, -1f, 1f);
                sway += (current * 0.14f * _settings.FlowInfluence + spread * 0.6f) * bubble.Sway * 0.8f;
                // 端の泡が横揺れだけで画面外へ消えて戻らないよう、端に近いほど振幅を抑える。
                sway *= rect.height / 1080f * Mathf.SmoothStep(0f, 1f, local * 8f) * room;
            }
            Vector2 center = new Vector2(rect.xMin + rect.width * bubble.X + sway,
                rect.yMin + rect.height * bubble.Y);
            float growth = bubble.Growth > 0f ? Mathf.SmoothStep(0.38f, 1f, local / bubble.Growth) : 1f;
            float radius = bubble.Size * 0.5f * (_returning ? rect.height * growth : 1f);
            if (center.y + radius < rect.yMin || center.y - radius > rect.yMax)
            {
                continue;
            }

            float alpha = bubble.Opacity * _opacity;
            if (_returning && bubble.Growth > 0f)
            {
                alpha *= Mathf.SmoothStep(bubble.Delay == 0f ? 0.45f : 0f, 1f, local / bubble.Growth);
            }
            Color32 tint = new Color(1f, 1f, 1f, alpha);
            AddBubble(vertices, center, radius, tint);
        }
    }

    internal static void AddBubble(VertexHelper vertices, Vector2 center, float radius, Color32 tint)
    {
        int start = vertices.currentVertCount;
        vertices.AddVert(new Vector3(center.x - radius, center.y - radius), tint, Vector2.zero);
        vertices.AddVert(new Vector3(center.x - radius, center.y + radius), tint, Vector2.up);
        vertices.AddVert(new Vector3(center.x + radius, center.y + radius), tint, Vector2.one);
        vertices.AddVert(new Vector3(center.x + radius, center.y - radius), tint, Vector2.right);
        vertices.AddTriangle(start, start + 1, start + 2);
        vertices.AddTriangle(start + 2, start + 3, start);
    }

    private static float Sample(System.Random random) => (float)random.NextDouble();
}
