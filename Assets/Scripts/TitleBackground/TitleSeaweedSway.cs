using Unity.Collections;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.U2D;

/// <summary>高さごとに左右の頂点を同量だけ動かし、根元を残して葉先をしならせる。</summary>
[DefaultExecutionOrder(100)]
[DisallowMultipleComponent]
public sealed class TitleSeaweedSway : MonoBehaviour
{
    [SerializeField, Min(0f)] private float _amplitudeDegrees = 3.5f;
    [SerializeField, Min(0.1f)] private float _periodSeconds = 6f;
    [SerializeField] private float _phaseOffsetDegrees = 0f;
    [SerializeField] private TitleSeaweedHitMask _shape;
    [SerializeField, Range(0, .14f)] private float _reactionHeightRatio = .10f;

#if UNITY_EDITOR || ENABLE_PROFILER
    private static readonly Unity.Profiling.ProfilerMarker StripMarker = new("Seaweed.BuildStrip");
#endif

    private const int Bands = 20;
    private const int Root = 3;
    private const float Duration = .90f;
    private readonly float[] _shift = new float[Bands + 1];
    private readonly float[] _reaction = new float[Bands + 1];
    private readonly float[] _start = new float[Bands + 1];
    private SpriteRenderer _renderer;
    private Sprite _source, _copy;
    private NativeArray<Vector3> _vertices;
    private float _elapsedTime, _reactionElapsed, _height, _aspect, _left, _right;
    private float _rootEnd = .15f, _tip = 1;
    private int _direction;

    internal bool Matches(Sprite sprite) => _copy && _renderer && _renderer.sprite == _copy && _source == sprite;

    private void OnEnable()
    {
        _elapsedTime = 0;
        _renderer = GetComponent<SpriteRenderer>();
        if (_renderer && _renderer.sprite && !_renderer.sprite.packed)
        {
#if UNITY_EDITOR || ENABLE_PROFILER
            using var scope = StripMarker.Auto();
#endif
            BuildStrip(_renderer.sprite);
        }
        ClearReaction();
    }

    private void BuildStrip(Sprite source)
    {
        // 共有元とUVは変更しない。初期化時にだけ矩形を横帯に分割する。
        _source = source;
        Vector2 size = source.rect.size;
        float ppu = source.pixelsPerUnit;
        // テクスチャを共有し、頂点データだけを株ごとに所有する。
        Vector2 pivot = new(source.pivot.x / size.x, source.pivot.y / size.y);
        _copy = Sprite.Create(source.texture, source.rect, pivot, ppu, 0,
            SpriteMeshType.FullRect, source.border, false);
        if (!_copy) return;
        _copy.name = source.name + " (Bend)";
        _copy.hideFlags = HideFlags.DontSave;
        Vector2 range = _shape && _shape.Source == source ? _shape.VerticalRange() : Vector2.up;
        _tip = range.y;
        _rootEnd = Mathf.Lerp(range.x, _tip, .15f);
        _height = size.y * (_tip - range.x) / ppu;
        _aspect = _height * ppu / size.x;
        _left = -source.pivot.x / ppu;
        _right = (size.x - source.pivot.x) / ppu;
        // 葉先より上の半透明部分もUVを切らず、最終段と一緒に動かす。
        int count = _tip < 1 ? Bands + 1 : Bands;
        var grid = new Vector2[2 * (count + 1)];
        var indices = new ushort[6 * count];
        for (int i = 0; i <= count; i++)
        {
            int v = 2 * i;
            float row = i <= Root ? _rootEnd * i / Root :
                Mathf.Lerp(_rootEnd, _tip, (float)(i - Root) / (Bands - Root));
            float y = i == count ? size.y : size.y * row;
            grid[v] = new Vector2(0, y);
            grid[v + 1] = new Vector2(size.x, y);
            if (i == count) break;
            int t = 6 * i;
            indices[t] = (ushort)v;
            indices[t + 1] = indices[t + 4] = (ushort)(v + 2);
            indices[t + 2] = indices[t + 3] = (ushort)(v + 1);
            indices[t + 5] = (ushort)(v + 3);
        }
        // OverrideGeometry に依存せず、変形前の位置とUVを別々に登録する。
        // UVはテクスチャ全体に対する値なので、部分矩形の原点も加える。
        Rect rect = source.rect;
        Vector2 texel = source.texture.texelSize;
        using var triangles = new NativeArray<ushort>(indices, Allocator.Temp);
        var uv = new NativeArray<Vector2>(grid.Length, Allocator.Temp);
        try
        {
            _vertices = new NativeArray<Vector3>(grid.Length, Allocator.Persistent);
            for (int i = 0; i < grid.Length; i++)
            {
                _vertices[i] = (grid[i] - source.pivot) / ppu;
                uv[i] = Vector2.Scale(rect.position + grid[i], texel);
            }
            _copy.SetVertexCount(grid.Length);
            if (_copy.GetVertexCount() != grid.Length)
            {
                ReleaseSprite();
                return;
            }
            _copy.SetVertexAttribute(VertexAttribute.Position, _vertices);
            _copy.SetVertexAttribute(VertexAttribute.TexCoord0, uv);
            _copy.SetIndices(triangles);
        }
        catch
        {
            ReleaseSprite();
            throw;
        }
        finally
        {
            uv.Dispose();
        }
        _renderer.sprite = _copy;
        _renderer.localBounds = new Bounds((size * .5f - source.pivot) / ppu,
            new Vector3(size.x / ppu + .6f * _height, size.y / ppu, .01f));
    }

    private void OnDisable()
    {
        if (_renderer && _copy && _renderer.sprite == _copy) _renderer.sprite = _source;
        if (_renderer && _copy) _renderer.ResetLocalBounds();
        ReleaseSprite();
        ClearReaction();
    }

    private void ReleaseSprite()
    {
        if (_vertices.IsCreated) _vertices.Dispose();
        if (_copy)
        {
            if (Application.isPlaying) Destroy(_copy);
            else DestroyImmediate(_copy);
        }
        _copy = _source = null;
    }

    // 正の方向は右側を押して左へしなる。中央は初回右、以降は交互。
    public void React(float offset, float deadZone)
    {
        if (!enabled || !gameObject.activeInHierarchy || !float.IsFinite(offset) || !float.IsFinite(deadZone)
            || deadZone < 0 || !float.IsFinite(_reactionHeightRatio) || _reactionHeightRatio <= 0) return;
        _direction = Mathf.Abs(offset) <= deadZone ? (_direction < 0 ? 1 : -1) : (offset > 0 ? 1 : -1);
        System.Array.Copy(_reaction, _start, _start.Length);
        _reactionElapsed = 0;
    }

    public void ClearReaction()
    {
        _direction = 0;
        _reactionElapsed = Duration;
        Advance(0);
    }

    // 入力判定は直前に描画した形状を参照し、描画前に次の姿勢を反映する。
    private void LateUpdate() => Advance(Time.unscaledDeltaTime);

    private void Advance(float delta)
    {
        if (!float.IsFinite(delta) || delta < 0) return;
        float period = float.IsFinite(_periodSeconds) ? Mathf.Max(.1f, _periodSeconds) : 6f;
        _elapsedTime = Mathf.Repeat(_elapsedTime + delta, period);
        _reactionElapsed = Mathf.Min(Duration, _reactionElapsed + delta);
        float phase = 2f * Mathf.PI * _elapsedTime / period + _phaseOffsetDegrees * Mathf.Deg2Rad;
        float normal = Mathf.Sin(Mathf.Clamp(_amplitudeDegrees, 0, 8) * Mathf.Deg2Rad);
        float peak = _direction * Mathf.Clamp(_reactionHeightRatio, 0, .14f);
        bool draw = _copy && _renderer && _renderer.sprite == _copy;
        float sign = draw && _renderer.flipX ? -1 : 1;
        for (int i = Root + 1; i <= Bands; i++)
        {
            float u = (float)(i - Root) / (Bands - Root);
            float weight = u * u * (2 - u);
            float idle = normal * Mathf.Sin(phase - .55f * u) * weight;
            _reaction[i] = _reactionElapsed >= Duration || !float.IsFinite(peak) ? 0 :
                EvaluateReaction(_reactionElapsed, _start[i], peak * weight, .04f * u);
            _shift[i] = -sign * ((float.IsFinite(idle) ? idle : 0) + _reaction[i]);
            if (!draw) continue;
            int v = 2 * i;
            float x = _height * _shift[i];
            float y = _vertices[v].y;
            _vertices[v] = new Vector3(_left + x, y);
            _vertices[v + 1] = new Vector3(_right + x, y);
        }
        if (!draw) return;
        if (_tip < 1)
        {
            int v = 2 * (Bands + 1);
            _vertices[v] = new Vector3(_vertices[v - 2].x, _vertices[v].y);
            _vertices[v + 1] = new Vector3(_vertices[v - 1].x, _vertices[v + 1].y);
        }
        _copy.SetVertexAttribute(VertexAttribute.Position, _vertices);
    }

    // 頂点間も描画と同じ線形補間で、画像幅を単位とした横ずれを返す。
    internal float OffsetAt(float height)
    {
        if (!float.IsFinite(height) || height <= _rootEnd) return 0;
        float row = Root + Mathf.InverseLerp(_rootEnd, _tip, height) * (Bands - Root);
        int i = Mathf.Min((int)row, Bands - 1);
        return Mathf.Lerp(_shift[i], _shift[i + 1], row - i) * _aspect;
    }

    private static float EvaluateReaction(float time, float start, float target, float lag)
    {
        // 全段がすぐに動き始め、ピークと揺り戻しだけが葉先ほど遅れる。
        float peak = .12f + lag;
        float rebound = .38f + lag;
        if (time < peak) return Mathf.SmoothStep(start, target, time / peak);
        if (time < rebound) return Mathf.SmoothStep(target, -.18f * target, (time - peak) / .26f);
        return Mathf.SmoothStep(-.18f * target, 0, (time - rebound) / .48f);
    }
}
