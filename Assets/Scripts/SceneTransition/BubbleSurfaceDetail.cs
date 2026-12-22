using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 押した位置の波紋と水際の短い反射を一枚のメッシュで描く。遮蔽判定には含めない。
/// </summary>
public sealed class BubbleSurfaceDetail : Graphic
{
    private BubbleWaterFlowLayer _water;
    private Vector2 _origin;
    private float _time;
    private float _pulse;
    private float _open;
    private float _opacity;

    internal void Refresh(BubbleWaterFlowLayer water, Vector2 origin, float time, float lead, float open, float opacity)
    {
        _water = water;
        _origin = origin;
        _time = time;
        _pulse = Mathf.Clamp01(time / (lead * 1.8f));
        _open = open;
        _opacity = opacity;
        SetVerticesDirty();
    }

    private static readonly Unity.Profiling.ProfilerMarker MeshMarker =
        new Unity.Profiling.ProfilerMarker("BubbleTransition.Mesh.BubbleSurfaceDetail");

    protected override void OnPopulateMesh(VertexHelper mesh)
    {
        using var marker = MeshMarker.Auto();
        mesh.Clear();
        Rect rect = rectTransform.rect;
        if (_water == null || rect.height <= 0f || rect.width <= 0f || _open >= 1f)
        {
            return;
        }

        float unit = rect.height / 360f;
        if (_pulse < 1f)
        {
            Vector2 center = rect.min + Vector2.Scale(rect.size, _origin);
            float spread = BubbleCurtainEffect.EaseOut(_pulse);
            center.y += unit * 13f * spread;
            float radius = unit * Mathf.Lerp(6f, 49f, spread);
            Color32 tint = new Color(0.47f, 0.94f, 1f, _opacity * (1f - _pulse));
            for (int i = 0; i < 40; i++)
            {
                float angle = i * Mathf.PI / 20f;
                Vector2 offset = new Vector2(Mathf.Cos(angle), (0.30f + 0.16f * spread) * Mathf.Sin(angle));
                BubbleCurtainLayer.AddBubble(mesh, center + offset * radius, unit * 0.95f, tint);
            }
        }

        // 待機中は両端とも画面外。展開時だけ水際に沿って明暗の異なる短いドットを並べる。
        if (_pulse >= 1f && _water.HasCoveredMesh && _open <= 0f)
        {
            return;
        }
        for (int i = 0; i < 96; i++)
        {
            float x = (i + 0.5f) / 96f;
            float y = _open > 0f ? _water.Opening(x) + 0.036f : _water.Crest(x) - 0.036f;
            if (y < -0.01f || y > 1.01f)
            {
                continue;
            }
            float strength = Mathf.Clamp01(0.45f + 0.42f * Mathf.Sin(32f * x - 6f * _time)
                + 0.27f * Mathf.Sin(81f * x + 4f * _time));
            Color32 color = new Color(0.45f, 0.90f, 0.98f, strength * 0.84f * _opacity);
            float left = rect.xMin + i * rect.width / 96f;
            float right = rect.xMin + (i + 1) * rect.width / 96f;
            float bottom = rect.yMin + Mathf.Round(y * 360f) * unit;
            int v = mesh.currentVertCount;
            mesh.AddVert(new Vector3(left, bottom), color, Vector2.zero);
            mesh.AddVert(new Vector3(left, bottom + unit), color, Vector2.zero);
            mesh.AddVert(new Vector3(right, bottom + unit), color, Vector2.zero);
            mesh.AddVert(new Vector3(right, bottom), color, Vector2.zero);
            mesh.AddTriangle(v, v + 1, v + 2);
            mesh.AddTriangle(v + 2, v + 3, v);
        }
    }
}
