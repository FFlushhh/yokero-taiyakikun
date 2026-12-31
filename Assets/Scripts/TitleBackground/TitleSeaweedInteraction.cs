using System;
using UnityEngine;

/// <summary>背景入力として受理された点から、描画順を考慮して海藻または魚影を1つ選ぶ。</summary>
[DisallowMultipleComponent]
public sealed class TitleSeaweedInteraction : MonoBehaviour
{
    [Serializable]
    private sealed class Surface : TitleSpriteHitSurface { }

    [SerializeField] private Surface[] _targets = Array.Empty<Surface>();
    [SerializeField] private Surface[] _rocks = Array.Empty<Surface>();
    [SerializeField] private float _mousePadding = 6f, _touchPadding = 12f;
    [SerializeField] private float _referenceHeight = 1080f, _centerRatio = .03f;
    private bool _warned;
    private Surface _hovered;

    private void Warn()
    {
        if (_warned) return;
        _warned = true;
        Debug.LogWarning("海藻または岩の判定設定を確認してください。", this);
    }

    public bool TryReact(Camera camera, Vector2 point, bool touch,
        TitleFishInteraction fish = null, Func<Vector2, bool> hitsUi = null)
    {
        var leaf = FindLeaf(camera, point, touch, out bool complete);
        if (!touch) ClearHover();
        if (complete && fish && fish.TryHit(camera, point, touch, this, leaf?.renderer, hitsUi, triggerEscape: true))
            return true;
        if (leaf == null) return false;
        if (!touch) _hovered = leaf;
        React(leaf, point);
        return true;
    }

    public void UpdateHover(Camera camera, Vector2 point, TitleFishInteraction fish, Func<Vector2, bool> hitsUi)
    {
        var leaf = FindLeaf(camera, point, false, out bool complete);
        // 手前の魚影は葉を遮るが、カーソルの移動だけでは逃がさない。
        if (leaf != null && complete && fish &&
            fish.TryHit(camera, point, false, this, leaf.renderer, hitsUi, triggerEscape: false))
            leaf = null;

        if (leaf == _hovered) return;
        _hovered = leaf;
        if (leaf != null) React(leaf, point);
    }

    public void ClearHover() => _hovered = null;

    private void React(Surface leaf, Vector2 point)
    {
        float offset = leaf.ToImage(point).x / leaf.mask.Width - .5f;
        leaf.sway.React(leaf.renderer.flipX ? -offset : offset, _centerRatio);
    }

    private Surface FindLeaf(Camera camera, Vector2 point, bool touch, out bool complete)
    {
        complete = false;
        if (!isActiveAndEnabled || !camera || !camera.isActiveAndEnabled || !camera.orthographic
            || !float.IsFinite(point.x) || !float.IsFinite(point.y) || !camera.pixelRect.Contains(point)
            || _targets == null || _targets.Length == 0) return null;

        // 岩の欠損時は、隠れた対象の誤反応を避ける。背景演出は呼び出し元で続行する。
        if (_rocks == null || _rocks.Length != 6) { Warn(); return null; }
        foreach (var rock in _rocks)
            if (rock == null || !rock.Prepare(camera)) { Warn(); return null; }

        float radius = (touch ? _touchPadding : _mousePadding) * camera.pixelRect.height / _referenceHeight;
        if (!float.IsFinite(radius) || radius < 0 || !float.IsFinite(_referenceHeight) || _referenceHeight <= 0
            || !float.IsFinite(_centerRatio) || _centerRatio < 0 || _centerRatio > .5f) return null;
        complete = true;
        Surface best = null;
        float distance = float.PositiveInfinity;
        // 全株で直接命中を調べ終えてから、必要なときだけ余白を探索する。
        for (int pass = 0; pass < 2 && best == null; pass++)
        {
            foreach (var target in _targets)
            {
                if (target == null || !target.sway) { complete = false; Warn(); continue; }
                if (!target.sway.isActiveAndEnabled) continue;
                if (pass == 0 && !target.Prepare(camera)) { complete = false; Warn(); continue; }
                if (!target.Visible) continue;
                float d = pass == 0 ? (target.Covers(point) ? 0 : float.PositiveInfinity)
                                    : target.Nearest(point, radius, this, out _);
                if (!float.IsFinite(d) || IsOccluded(point, target.renderer)) continue;
                if (best != null)
                {
                    int order = CompareOrder(target.renderer, best.renderer);
                    if (order < 0 || (order == 0 && d >= distance)) continue;
                }
                best = target;
                distance = d;
            }
        }
        return best;
    }

    internal static int CompareOrder(SpriteRenderer a, SpriteRenderer b)
    {
        int layer = SortingLayer.GetLayerValueFromID(a.sortingLayerID)
            .CompareTo(SortingLayer.GetLayerValueFromID(b.sortingLayerID));
        return layer != 0 ? layer : a.sortingOrder.CompareTo(b.sortingOrder);
    }

    internal bool BlocksFishPixel(Vector2 point, SpriteRenderer fish)
    {
        if (IsOccluded(point, fish)) return true;
        foreach (var leaf in _targets)
            if (leaf.sway.isActiveAndEnabled && leaf.Covers(point) && CompareOrder(leaf.renderer, fish) >= 0)
                return true;
        return false;
    }

    internal bool IsOccluded(Vector2 point, SpriteRenderer candidate)
    {
        foreach (var rock in _rocks)
            if (rock.Covers(point) && CompareOrder(rock.renderer, candidate) >= 0) return true;
        return false;
    }

    private void OnDisable() => ClearReactions();

    public void ClearReactions()
    {
        ClearHover();
        if (_targets == null) return;
        foreach (var target in _targets)
            if (target != null && target.sway && target.sway.isActiveAndEnabled) target.sway.ClearReaction();
    }
}
