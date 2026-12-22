// 【目的】実際のResultSceneで、スキップ・文字・余白での前面表示とボタンへの入力透過・フォーカス・Ready後のタップを検証する。
// 既存フィクスチャのランキング退避と入力解放待ちを共用する。
using System;
using System.Collections;
using NUnit.Framework;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.TestTools;

public sealed partial class ResultPresentationPlayModeTests
{
    [UnityTest]
    public IEnumerator Background_ReadyOnly_IncludesPanelsAndClearsOnFocusLoss()
    {
        yield return LoadResultScene(30f);
        var canvas = _retryButton.GetComponentInParent<Canvas>(true);
        var root = (RectTransform)canvas.transform.Find("UnderwaterClickEffectRoot");
        Assert.IsNotNull(root);
        var effect = root.GetComponent(Type.GetType("UnderwaterClickEffect, Assembly-CSharp", true));
        var controller = root.GetComponent(Type.GetType("UnderwaterClickController, Assembly-CSharp", true));
        long Plays() => (long)effect.GetType().GetField("_sequence", MemberFlags).GetValue(effect);
        bool Allowed() => (bool)_resultManager.GetType().GetProperty("CanPlayBackgroundFeedback").GetValue(_resultManager);
        Vector2 ScreenPoint(Vector2 uv) => RectTransformUtility.WorldToScreenPoint(null,
            root.TransformPoint(Rect.NormalizedToPoint(root.rect, uv)));
        Assert.IsFalse(Allowed());
        var point = ScreenPoint(new Vector2(.5f, .37f));
        yield return Click(point);
        yield return WaitForSkippedPresentation();
        yield return WaitForReady();
        Assert.AreEqual(0, Plays());
        Assert.IsTrue(Allowed());
        controller.GetType().GetMethod("OnApplicationFocus", MemberFlags).Invoke(controller, new object[] { true });
        long expected = 0;
        foreach (var name in new[] { "_rankingPanel", "_survivalTimePanel" })
        {
            var panel = (RectTransform)GetField<GameObject>(name).transform;
            Assert.IsFalse(RectTransformUtility.RectangleContainsScreenPoint(panel, point));
            foreach (var target in PanelTargets(panel))
            {
                yield return Click(target);
                Assert.AreEqual(++expected, Plays(), name);
                Assert.IsTrue(Allowed());
            }
        }
        yield return Click(point);
        Assert.AreEqual(++expected, Plays());
        InputSystem.AddDevice<Touchscreen>();
        var taps = new[] { GlyphPoint(_rankingText), GlyphPoint(_survivalTimeText), point };
        int id = 0;
        foreach (var target in taps)
        {
            _inputFixture.BeginTouch(++id, target, queueEventOnly: true);
            yield return null;
            yield return null;
            Assert.AreEqual(++expected, Plays());
            // 最後の指だけ押したままフォーカスを失わせる。
            if (id == taps.Length) break;
            _inputFixture.EndTouch(id, target, queueEventOnly: true);
            yield return null;
            yield return null;
            Assert.AreEqual(expected, Plays());
        }
        InvokeMethod("OnApplicationFocus", false);
        Assert.IsFalse(Allowed());
        yield return null;
        yield return null;
        foreach (Transform child in root) Assert.IsFalse(child.gameObject.activeSelf);
        _inputFixture.EndTouch(id, point, queueEventOnly: true);
        yield return null;
    }

    // 解像度やフォントに合わせて、表示中の文字の四角形から押下座標を求める。
    private static Vector2 GlyphPoint(TMP_Text text)
    {
        text.ForceMeshUpdate();
        for (int i = 0; i < text.textInfo.characterCount; i++)
        {
            var glyph = text.textInfo.characterInfo[i];
            if (!glyph.isVisible) continue;
            var point = RectTransformUtility.WorldToScreenPoint(null,
                text.transform.TransformPoint((glyph.bottomLeft + glyph.topRight) * .5f));
            if (ScreenContains(point)) return point;
        }
        throw new AssertionException(text.name + " に画面内の文字がありません。");
    }

    private static bool ScreenContains(Vector2 p) =>
        p.x >= 0 && p.y >= 0 && p.x < Screen.width && p.y < Screen.height;

    private static System.Collections.Generic.IEnumerable<Vector2> PanelTargets(RectTransform panel)
    {
        var texts = panel.GetComponentsInChildren<TMP_Text>();
        Assert.GreaterOrEqual(texts.Length, 2);
        foreach (var text in texts) yield return GlyphPoint(text);
        yield return RectTransformUtility.WorldToScreenPoint(null, panel.TransformPoint(panel.rect.center));

        // 旧除外矩形の内側で、文字のない端の余白も確かめる。
        foreach (float x in new[] { .01f, .99f, .1f, .9f, .5f })
        foreach (float y in new[] { .5f, .1f, .9f })
        {
            var point = RectTransformUtility.WorldToScreenPoint(null,
                panel.TransformPoint(Rect.NormalizedToPoint(panel.rect, new Vector2(x, y))));
            if (!ScreenContains(point) || Array.Exists(texts, text =>
                TMP_TextUtilities.FindIntersectingCharacter(text, point, null, true) >= 0)) continue;
            yield return point;
            yield break;
        }
        Assert.Fail(panel.name + " の余白を特定できません。");
    }

    [UnityTest]
    public IEnumerator ForegroundFeedback_OverlappingButton_PreservesEventTarget()
    {
        yield return LoadResultScene(30f);
        yield return WaitForReady();
        var canvas = _retryButton.GetComponentInParent<Canvas>();
        var root = (RectTransform)canvas.transform.Find("UnderwaterClickEffectRoot");
        var effect = root.GetComponent(Type.GetType("UnderwaterClickEffect, Assembly-CSharp", true));
        var events = EventSystem.current;
        Assert.IsNotNull(events);
        var hits = new System.Collections.Generic.List<RaycastResult>();

        // ボタンの中心に演出を直接重ね、最も重なる初期フレームで判定する。
        // 実入力ではボタン上に新しい背景演出を発生させない。
        foreach (var button in new[] { _retryButton, _backToTitleButton })
        {
            var point = GetButtonScreenPoint(button);
            Assert.IsTrue(RectTransformUtility.ScreenPointToLocalPointInRectangle(
                root, point, null, out var local));
            effect.GetType().GetMethod("Play").Invoke(effect, new object[] { local });
            Canvas.ForceUpdateCanvases();
            Assert.Greater(root.GetSiblingIndex(), button.transform.GetSiblingIndex());
            Assert.Less(root.GetSiblingIndex(), canvas.transform.Find("ResultTransitionOverlay").GetSiblingIndex());
            bool overlap = false;
            foreach (var graphic in root.GetComponentsInChildren<UnityEngine.UI.Image>())
            {
                if (!graphic.isActiveAndEnabled) continue;
                Assert.IsFalse(graphic.raycastTarget);
                overlap |= RectTransformUtility.RectangleContainsScreenPoint(graphic.rectTransform, point, null);
            }
            Assert.IsTrue(overlap, button.name);
            events.RaycastAll(new PointerEventData(events) { position = point }, hits);
            Assert.IsNotEmpty(hits);
            Assert.AreEqual(button.gameObject,
                ExecuteEvents.GetEventHandler<IPointerClickHandler>(hits[0].gameObject), button.name);
        }
    }

    [UnityTest]
    public IEnumerator Background_ReadyButtons_BlockPressAndDragOff()
    {
        yield return LoadResultScene(30f);
        yield return WaitForReady();
        var root = _retryButton.GetComponentInParent<Canvas>().transform.Find("UnderwaterClickEffectRoot");
        var effect = root.GetComponent(Type.GetType("UnderwaterClickEffect, Assembly-CSharp", true));
        var controller = root.GetComponent(Type.GetType("UnderwaterClickController, Assembly-CSharp", true));
        controller.GetType().GetMethod("OnApplicationFocus", MemberFlags).Invoke(controller, new object[] { true });
        var sequence = effect.GetType().GetField("_sequence", MemberFlags);
        // 先に有効な押下を確認し、入力全体が停止していても通る偽陽性を防ぐ。
        yield return Click(GlyphPoint(_survivalTimeText));
        Assert.AreEqual(1L, sequence.GetValue(effect));
        foreach (var button in new[] { _retryButton, _backToTitleButton })
        {
            yield return PressMouse(GetButtonScreenPoint(button));
            Assert.AreEqual(1L, sequence.GetValue(effect), button.name);
            // 実際のシーン遷移を発火させず、押下後に領域外で離す。
            _inputFixture.Move(_mouse.position, GetCanvasCenter(), queueEventOnly: true);
            yield return null;
            yield return ReleaseMouse();
            Assert.AreEqual(1L, sequence.GetValue(effect));
            AssertInputUnlocked();
        }
    }

    [UnityTest]
    public IEnumerator Background_RankedPresentation_RejectsInputAndKeepsSkipLocked()
    {
        yield return LoadResultScene(120f);
        var root = _retryButton.GetComponentInParent<Canvas>(true).transform.Find("UnderwaterClickEffectRoot");
        var effect = root.GetComponent(Type.GetType("UnderwaterClickEffect, Assembly-CSharp", true));
        Assert.That(GetField<int>("_newRankIndex"), Is.GreaterThanOrEqualTo(0));
        yield return Click(GetCanvasCenter());
        Assert.IsFalse(GetField<bool>("_isSkipRequested"));
        Assert.AreEqual(0L, effect.GetType().GetField("_sequence", MemberFlags).GetValue(effect));
        yield return WaitForReady();
        AssertInputUnlocked();
    }
}
