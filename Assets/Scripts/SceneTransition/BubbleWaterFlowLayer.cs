using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 波の上下端だけを透過させる。内部の色と位置は遮蔽待機中も更新する。
/// </summary>
public sealed class BubbleWaterFlowLayer : Graphic
{
    private const int Columns = 48;
    private const int Rows = 14;
    private BubbleTransitionSettings _settings;
    private float _cover;
    private float _open;
    private float _time;
    private float _origin;

    // 水流と縁の反射で同じ曲線を参照し、ボタン側から波を立ち上げる。
    internal float Crest(float x)
    {
        // 押した側から波が広がり、遮蔽時には伝播の遅れを全列で解消する。
        float distance = Mathf.Abs(x - _origin);
        float start = _settings.LeadInSeconds * 0.55f / _settings.CoverSeconds;
        float rise = Mathf.InverseLerp(start, 1f, _cover);
        float pulse = 4f * rise * (1f - rise);
        float local = rise - 0.095f * distance * pulse;
        float head = Mathf.Lerp(-0.10f, 1.19f, local * local * (2.35f - 1.35f * local));
        float width = 0.12f + 0.52f * rise;
        float surge = _settings.SurgeHeight * pulse / (1f + distance * distance / (width * width));
        return head + surge + _settings.WaveHeight * (Mathf.Sin(9f * x + _time * 4f) +
            0.32f * Mathf.Sin(24f * x - _time * 6f));
    }

    internal float Opening(float x)
    {
        // 中央を先行させ、ロゴを通過する中盤に最大速度を置く。
        float center = 4f * x * (1f - x);
        float progress = _open + _settings.OpeningLead * center * 4f * _open * (1f - _open);
        return Mathf.SmoothStep(-0.19f, 1.15f, progress) +
            _settings.WaveHeight * (Mathf.Sin(8f * x - _time * 3f) +
            0.3f * Mathf.Sin(27f * x + _time * 5f));
    }

    // 遮蔽中も水の濃淡と泡が同じ方向へ流れるように位相を共有する。
    internal static float Current(float x, float y, float time) =>
        Mathf.Sin(y * 13f - time * 7f + x * 4f);

    internal bool HasCoveredMesh { get; private set; }

    internal void SetFlow(BubbleTransitionSettings settings, float time, float cover, float open, float origin)
    {
        _settings = settings;
        _time = time;
        _origin = origin;
        _cover = cover;
        _open = open;
        SetVerticesDirty();
    }

    private static readonly Unity.Profiling.ProfilerMarker MeshMarker =
        new Unity.Profiling.ProfilerMarker("BubbleTransition.Mesh.BubbleWaterFlowLayer");

    protected override void OnPopulateMesh(VertexHelper mesh)
    {
        using var marker = MeshMarker.Auto();
        mesh.Clear();
        HasCoveredMesh = false;
        Rect rect = rectTransform.rect;
        if (_settings == null || rect.width <= 0f || rect.height <= 0f || _open >= 1f)
        {
            return;
        }


        float tint = Mathf.SmoothStep(0f, 1f, _cover * 0.76f + _open * 0.5f);
        Color low = Color.Lerp(_settings.DeepColor, _settings.MiddleColor, tint);
        Color high = Color.Lerp(_settings.MiddleColor, _settings.SurfaceColor, tint);
        bool full = true;
        for (int i = 0; i <= Columns; i++)
        {
            float x = (float)i / Columns;
            // 列ごとの反射を使い回し、頂点数を増やさずに濃淡を付ける。
            float detail = _settings.WaterDetailStrength;
            float reflection = 0.5f + 0.5f * Mathf.Sin(14f * x - 4f * _time);
            float top = Crest(x);
            float bottom = Opening(x);
            // 両端の1行分を除いた不透明な帯が全列で上下端を越えたか。
            float step = Mathf.Max(0f, top - bottom) / Rows;
            full &= top - step >= 1f && bottom + step <= 0f;
            for (int j = 0; j <= Rows; j++)
            {
                float y = bottom + step * j;
                // 光は斜めに差し込み、波紋は水と一緒に上昇する。遮蔽率とは独立に色だけを変える。
                float current = Current(x, y, _time);
                float ray = Mathf.Max(0f, Mathf.Cos(16f * x - y * 3f + _time * 1.6f + current * 0.25f));
                float ripple = Mathf.Max(0f, Mathf.Sin(21f * y - _time * 8f + 2f * current + x * 8f));
                float light = ray * ray * (0.35f + 0.65f * Mathf.Clamp01(y));
                float glint = light + ripple * ripple * 0.58f * detail;
                Color c = Color.Lerp(low, high, 0.13f + 0.81f * y + current * 0.20f * detail);
                float rim = j == Rows - 1 || j == 1 ? 0.27f + 0.10f * reflection * detail : 0f;
                c = Color.Lerp(c, new Color(0.26f, 0.72f, 0.85f),
                    rim + 0.03f + _settings.LightOpacity * glint);
                c.a = j == 0 || j == Rows ? 0f : 1f;
                int v = mesh.currentVertCount;
                mesh.AddVert(new Vector3(rect.xMin + x * rect.width, rect.yMin + y * rect.height), c, Vector2.zero);
                if (i > 0 && j > 0)
                {
                    mesh.AddTriangle(v - Rows - 2, v - Rows - 1, v);
                    mesh.AddTriangle(v, v - 1, v - Rows - 2);
                }
            }
        }
        HasCoveredMesh = full && _cover >= 1f;
    }
}
