using System;
using UnityEngine;

[Serializable]
public class TitleSpriteHitSurface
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

    public float Nearest(Vector2 point, float radius, TitleSeaweedInteraction owner, out Vector2 nearest, Camera view = null)
    {
        Vector2 d = point - _origin;
        float px = Vector2.Dot(d, _inverseX), py = Vector2.Dot(d, _inverseY);
        float dx = radius * _inverseX.magnitude, dy = radius * _inverseY.magnitude;
        int bottom = Mathf.Max(0, Mathf.FloorToInt(py - dy));
        int top = Mathf.Min(mask.Height - 1, Mathf.FloorToInt(py + dy));
        bool fish = view != null;
        Rect viewport = fish ? view.pixelRect : default;
        nearest = point;
        if (fish && (px + dx < 0 || px - dx >= mask.Width)) return float.PositiveInfinity;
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
                if (distance > radius * radius || distance >= best) continue;
                if (fish ? !viewport.Contains(pixel) || owner.BlocksFishPixel(pixel, renderer)
                         : owner.IsOccluded(pixel, renderer)) continue;
                nearest = pixel;
                best = distance;
            }
        }
        return best;
    }
}
