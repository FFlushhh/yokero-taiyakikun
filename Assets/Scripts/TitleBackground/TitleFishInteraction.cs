using System;
using UnityEngine;

/// <summary>岩や海藻に隠れていない魚影を最大1体選択する。</summary>
[DisallowMultipleComponent]
public sealed class TitleFishInteraction : MonoBehaviour
{
    [Serializable]
    public sealed class Target : TitleSpriteHitSurface
    {
        public TitleFishSwimLoop swim;
    }

    [SerializeField] private Target[] _targets = Array.Empty<Target>();
    [SerializeField] private float _mousePadding = 6, _touchPadding = 12, _referenceHeight = 1080;
    private static readonly Unity.Profiling.ProfilerMarker Hit = new("TitleFish.HitTest");

    internal bool TryHit(Camera camera, Vector2 point, bool touch, TitleSeaweedInteraction foreground,
        SpriteRenderer leaf, Func<Vector2, bool> hitsUi, bool triggerEscape)
    {
        using var sample = Hit.Auto();
        if (!isActiveAndEnabled || !camera || !camera.isActiveAndEnabled || !camera.orthographic ||
            !camera.pixelRect.Contains(point) || !foreground || !foreground.isActiveAndEnabled ||
            _targets == null || hitsUi == null ||
            !float.IsFinite(_referenceHeight) || _referenceHeight <= 0) return false;
        float radius = (touch ? _touchPadding : _mousePadding) * camera.pixelRect.height / _referenceHeight;
        if (!float.IsFinite(radius) || radius < 0) return false;

        Target best = null;
        float bestDistance = float.PositiveInfinity, y = 0;
        for (int pass = 0; pass < 2 && best == null; pass++)
        {
            foreach (var fish in _targets)
            {
                if (fish == null || !fish.swim || !fish.swim.isActiveAndEnabled ||
                    !fish.renderer || fish.renderer.transform != fish.swim.transform ||
                    fish.sway || (leaf && TitleSeaweedInteraction.CompareOrder(leaf, fish.renderer) >= 0) ||
                    !fish.Prepare(camera) || !fish.Visible || foreground.IsOccluded(point, fish.renderer)) continue;
                Vector2 pixel = point;
                float distance = 0;
                if (pass == 0)
                {
                    if (!fish.Covers(point)) continue;
                }
                else
                {
                    distance = fish.Nearest(point, radius, foreground, out pixel, camera);
                    if (!float.IsFinite(distance) || hitsUi(pixel)) continue;
                }
                if (best != null)
                {
                    int order = TitleSeaweedInteraction.CompareOrder(fish.renderer, best.renderer);
                    if (order < 0 || (order == 0 && distance >= bestDistance)) continue;
                }
                best = fish;
                bestDistance = distance;
                y = fish.ToImage(pixel).y / fish.mask.Height;
            }
        }
        // 受付待ちでも奥の個体には伝播させない。
        if (best == null) return false;
        if (triggerEscape) best.swim.TryEscape(y);
        return true;
    }

    private void OnDisable() => ClearReactions();

    public void ClearReactions()
    {
        if (_targets == null) return;
        foreach (var target in _targets)
            if (target != null && target.swim && target.swim.isActiveAndEnabled)
                target.swim.ClearEscape();
    }
}
