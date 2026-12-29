using System;
using UnityEngine;

/// <summary>背景入力として受理された点から、岩に隠れていない海藻を最大1株選ぶ。</summary>
[DisallowMultipleComponent]
public sealed class TitleSeaweedInteraction : MonoBehaviour
{
    [Serializable]
    private sealed class Surface
    {
        public SpriteRenderer renderer;
        public TitleSeaweedHitMask mask;
        public TitleSeaweedSway sway;

        // 正射影では画像から画面への写像はアフィン変換。押下ごとに基底を更新し、
        // 余白内の各画素でカメラやTransformを再参照しない。
        private Vector2 _origin, _x, _y, _inverseX, _inverseY;
        private bool _visible;
        public bool Valid => renderer && mask && mask.Valid && mask.Source &&
            (sway ? sway.Matches(mask.Source) : renderer.sprite == mask.Source);

        private float Shift(float y) => sway ? sway.OffsetAt(y / mask.Height) * mask.Width : 0;
        public bool Visible => _visible;
        public Vector2 ToImage(Vector2 point)
        {
            Vector2 d = point - _origin;
            float y = Vector2.Dot(d, _inverseY);
            return new Vector2(Vector2.Dot(d, _inverseX) - Shift(y), y);
        }

        public bool Prepare(Camera camera)
        {
            _visible = false;
            if (!Valid) return false;
            if (!renderer.enabled || !renderer.gameObject.activeInHierarchy || renderer.color.a <= 0
                || renderer.forceRenderingOff || (camera.cullingMask & (1 << renderer.gameObject.layer)) == 0)
                return true;
            var sprite = renderer.sprite;
            var tr = renderer.transform;
            var pivot = sprite.pivot;
            var size = sprite.rect.size;
            float sx = (renderer.flipX ? -1 : 1) / sprite.pixelsPerUnit;
            float sy = (renderer.flipY ? -1 : 1) / sprite.pixelsPerUnit;
            Vector3 corner = new(-pivot.x * sx, -pivot.y * sy, 0);
            Vector3 screen = camera.WorldToScreenPoint(tr.TransformPoint(corner));
            if (screen.z < camera.nearClipPlane || screen.z > camera.farClipPlane) return true;
            _origin = screen;
            _x = (Vector2)(camera.WorldToScreenPoint(tr.TransformPoint(corner + Vector3.right * (size.x * sx))) - screen) / mask.Width;
            _y = (Vector2)(camera.WorldToScreenPoint(tr.TransformPoint(corner + Vector3.up * (size.y * sy))) - screen) / mask.Height;
            float det = _x.x * _y.y - _x.y * _y.x;
            if (!float.IsFinite(det) || Mathf.Abs(det) < 1e-8f) return true;
            _inverseX = new Vector2(_y.y, -_y.x) / det;
            _inverseY = new Vector2(-_x.y, _x.x) / det;
            _visible = true;
            return true;
        }

        public bool Covers(Vector2 point)
        {
            if (!_visible) return false;
            Vector2 uv = ToImage(point);
            return mask.Contains(Mathf.FloorToInt(uv.x), Mathf.FloorToInt(uv.y));
        }

        public float Nearest(Vector2 point, float radius, TitleSeaweedInteraction owner)
        {
            Vector2 d = point - _origin;
            float px = Vector2.Dot(d, _inverseX), py = Vector2.Dot(d, _inverseY);
            float dx = radius * _inverseX.magnitude, dy = radius * _inverseY.magnitude;
            int bottom = Mathf.Max(0, Mathf.FloorToInt(py - dy));
            int top = Mathf.Min(mask.Height - 1, Mathf.FloorToInt(py + dy));
            float best = float.PositiveInfinity;
            // 余白円内でも行ごとに横ずれが異なる。遮蔽は変形後の画素中心で調べる。
            for (int y = bottom; y <= top; y++)
            {
                float shift = Shift(y + .5f);
                int left = Mathf.Max(0, Mathf.FloorToInt(px - shift - dx));
                int right = Mathf.Min(mask.Width - 1, Mathf.FloorToInt(px - shift + dx));
                for (int x = left; x <= right; x++)
                {
                    if (!mask.Contains(x, y)) continue;
                    Vector2 pixel = _origin + _x * (x + .5f + shift) + _y * (y + .5f);
                    float distance = (pixel - point).sqrMagnitude;
                    if (distance <= radius * radius && distance < best && !owner.IsOccluded(pixel))
                        best = distance;
                }
            }
            return best;
        }
    }

    [SerializeField] private Surface[] _targets = Array.Empty<Surface>();
    [SerializeField] private Surface[] _rocks = Array.Empty<Surface>();
    [SerializeField] private float _mousePadding = 6f, _touchPadding = 12f;
    [SerializeField] private float _referenceHeight = 1080f, _centerRatio = .03f;
    private bool _warned;

    private void Warn()
    {
        if (_warned) return;
        _warned = true;
        Debug.LogWarning("海藻または岩の判定設定を確認してください。", this);
    }

    public bool TryReact(Camera camera, Vector2 point, bool touch)
    {
        if (!isActiveAndEnabled || !camera || !camera.isActiveAndEnabled || !camera.orthographic
            || !float.IsFinite(point.x) || !float.IsFinite(point.y) || !camera.pixelRect.Contains(point)
            || _targets == null || _targets.Length == 0) return false;

        // 岩の欠損時は、見えない海藻の誤反応を避ける。背景演出は呼び出し元で続行する。
        if (_rocks == null || _rocks.Length != 6) { Warn(); return false; }
        foreach (var rock in _rocks)
            if (rock == null || !rock.Prepare(camera)) { Warn(); return false; }
        if (IsOccluded(point)) return false;

        float radius = (touch ? _touchPadding : _mousePadding) * camera.pixelRect.height / _referenceHeight;
        if (!float.IsFinite(radius) || radius < 0 || !float.IsFinite(_referenceHeight) || _referenceHeight <= 0
            || !float.IsFinite(_centerRatio) || _centerRatio < 0 || _centerRatio > .5f) return false;
        Surface best = null;
        float distance = float.PositiveInfinity;
        // 全株で直接命中を調べ終えてから、必要なときだけ余白を探索する。
        for (int pass = 0; pass < 2 && best == null; pass++)
        {
            foreach (var target in _targets)
            {
                if (target == null || !target.sway) { Warn(); continue; }
                if (!target.sway.isActiveAndEnabled) continue;
                if (pass == 0 && !target.Prepare(camera)) { Warn(); continue; }
                if (!target.Visible) continue;
                float d = pass == 0 ? (target.Covers(point) ? 0 : float.PositiveInfinity)
                                    : target.Nearest(point, radius, this);
                if (!float.IsFinite(d)) continue;
                if (best != null)
                {
                    int order = CompareOrder(target.renderer, best.renderer);
                    if (order < 0 || (order == 0 && d >= distance)) continue;
                }
                best = target;
                distance = d;
            }
        }
        if (best == null) return false;
        float offset = best.ToImage(point).x / best.mask.Width - .5f;
        best.sway.React(best.renderer.flipX ? -offset : offset, _centerRatio);
        return true;
    }

    private static int CompareOrder(SpriteRenderer a, SpriteRenderer b)
    {
        int layer = SortingLayer.GetLayerValueFromID(a.sortingLayerID)
            .CompareTo(SortingLayer.GetLayerValueFromID(b.sortingLayerID));
        return layer != 0 ? layer : a.sortingOrder.CompareTo(b.sortingOrder);
    }

    private bool IsOccluded(Vector2 point)
    {
        foreach (var rock in _rocks)
            if (rock.Covers(point)) return true;
        return false;
    }

    private void OnDisable() => ClearReactions();

    public void ClearReactions()
    {
        if (_targets == null) return;
        foreach (var target in _targets)
            if (target != null && target.sway && target.sway.isActiveAndEnabled) target.sway.ClearReaction();
    }
}
