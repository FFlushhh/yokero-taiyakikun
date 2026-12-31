// 【目的】既存の通常泡フィクスチャで、空振り・入力競合・複数指・解除待ち・海藻への入力伝達を検証する。
using System;
using System.Collections;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.TestTools;
using UnityEngine.UI;

public sealed partial class TitleBubblePopControllerTests
{
    private Component _feedback, _input;
    private Sprite _testSprite;
    private long Plays => (long)TitlePlayTestUtil.GetField(_feedback, "_sequence");
    private Vector2 Center => _camera.WorldToScreenPoint(Vector3.zero);

    private void InstallFeedback()
    {
        if (!EventSystem.current) EventSystem.current = Make("Events").AddComponent<EventSystem>();
        var display = Make("Display").AddComponent<Canvas>();
        display.renderMode = RenderMode.ScreenSpaceOverlay;
        var canvas = Make("Effects").AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        var go = new GameObject("Feedback", typeof(RectTransform));
        go.SetActive(false);
        var rect = (RectTransform)go.transform;
        rect.SetParent(canvas.transform, false);
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = rect.offsetMax = Vector2.zero;
        _feedback = go.AddComponent(Type.GetType("UnderwaterClickEffect, Assembly-CSharp", true));
        _testSprite = Sprite.Create(Texture2D.whiteTexture, new Rect(0, 0, 1, 1), Vector2.one * .5f);
        TitlePlayTestUtil.SetField(_feedback, "_bubbleSprite", _testSprite);
        _input = go.AddComponent(Type.GetType("UnderwaterClickController, Assembly-CSharp", true));
        TitlePlayTestUtil.SetField(_input, "_canvas", canvas);
        TitlePlayTestUtil.SetField(_input, "_titleDisplay", display);
        TitlePlayTestUtil.SetField(_input, "_bubblePopController", _controller);
        go.SetActive(true);
        TitlePlayTestUtil.Call(_input, "OnApplicationFocus", true);
        Canvas.ForceUpdateCanvases();
    }

    private void ConnectSeaweed(SeaweedFixture f)
    {
        var canvas = (Canvas)TitlePlayTestUtil.GetField(_input, "_canvas");
        canvas.renderMode = RenderMode.ScreenSpaceCamera;
        canvas.worldCamera = _camera;
        canvas.planeDistance = 1;
        TitlePlayTestUtil.SetField(_input, "_seaweed", f.Interaction);
        Canvas.ForceUpdateCanvases();
    }

    private IEnumerator MoveCursor(Vector2 point)
    {
        _inputFixture.Move(_testMouse.position, point, queueEventOnly: true);
        yield return ProcessPress();
    }

    [UnityTest]
    public IEnumerator Seaweed_Hover_ReactsOncePerEntryAndStillAcceptsClicks()
    {
        InstallFeedback();
        using var f = new SeaweedFixture(this);
        ConnectSeaweed(f);
        yield return ProcessPress();
        yield return MoveCursor(f.Point(-5));
        Assert.AreEqual(-1, f.Direction);
        yield return MoveCursor(f.Point(5));
        Assert.AreEqual(-1, f.Direction, "同じ株の上では揺れをやり直さない");
        yield return MoveCursor(f.Point(30));
        yield return MoveCursor(f.Point(5));
        Assert.AreEqual(1, f.Direction);
        Assert.Zero(Plays);

        yield return MoveCursor(f.Point(-5));
        _inputFixture.Press(_testMouse.leftButton, queueEventOnly: true);
        yield return ProcessPress();
        Assert.AreEqual(-1, f.Direction);
        Assert.AreEqual(1, Plays);
    }

    [UnityTest]
    public IEnumerator Seaweed_Hover_SwitchesPlantsAndRespectsInputLock()
    {
        InstallFeedback();
        using var f = new SeaweedFixture(this);
        ConnectSeaweed(f);
        f.Other.transform.position = Vector3.right * .5f;
        f.Other.gameObject.SetActive(true);
        yield return ProcessPress();
        yield return MoveCursor(f.Point(-5));
        yield return MoveCursor(f.Point(59));
        Assert.AreEqual(-1, f.Direction);
        Assert.AreEqual(1, TitlePlayTestUtil.GetField(f.Other, "_direction"));

        _controller.IsTransitionInputBlocked = true;
        yield return MoveCursor(f.Point(-5));
        _controller.IsTransitionInputBlocked = false;
        yield return ProcessPress();
        Assert.Zero(f.Direction, "操作再開時に静止中のカーソルでは発火しない");
        yield return MoveCursor(f.Point(5));
        Assert.AreEqual(1, f.Direction);
        Assert.Zero(Plays);
    }

    [UnityTest]
    public IEnumerator Seaweed_Hover_RespectsBubbleRockAndFishWithoutTriggeringThem()
    {
        InstallFeedback();
        using var f = new SeaweedFixture(this);
        ConnectSeaweed(f);
        var fish = MakeFish(f, -80);
        ConnectFish(f, fish);
        f.Leaf.gameObject.SetActive(true);
        yield return ProcessPress();

        Emit(Vector3.zero);
        yield return MoveCursor(Center);
        Assert.Zero(f.Direction);
        Assert.Zero(_eventCount);
        Assert.AreEqual(1, _particles.particleCount);
        _particles.Clear();
        f.Rock.enabled = true;
        yield return MoveCursor(f.Point(-5));
        Assert.Zero(f.Direction);
        f.Rock.enabled = false;
        f.Leaf.GetComponent<SpriteRenderer>().sortingOrder = -91;
        yield return MoveCursor(f.Point(5));
        Assert.Zero(f.Direction);
        Assert.IsFalse(fish.swim.Escaping);
        yield return MoveCursor(f.Point(30));
        f.Leaf.GetComponent<SpriteRenderer>().sortingOrder = -50;
        yield return MoveCursor(f.Point(-5));
        Assert.AreEqual(-1, f.Direction);
        Assert.Zero(Plays);
    }

    [UnityTest]
    public IEnumerator Seaweed_MousePress_OnceAndClearOnFocusLoss()
    {
        InstallFeedback();
        using var f = new SeaweedFixture(this);
        ConnectSeaweed(f);
        yield return ProcessPress();
        _inputFixture.Move(_testMouse.position, Center, queueEventOnly: true);
        _inputFixture.Press(_testMouse.leftButton, queueEventOnly: true);
        yield return ProcessPress();
        Assert.AreEqual(-1, f.Direction);
        Assert.AreEqual(1, Plays);
        TitlePlayTestUtil.Call(_input, "OnApplicationFocus", false);
        Assert.Zero(f.Direction);
    }

    [UnityTest]
    public IEnumerator Seaweed_MissingMask_StillPlaysBackground()
    {
        InstallFeedback();
        using var f = new SeaweedFixture(this);
        ConnectSeaweed(f);
        f.Leaf.GetComponent<SpriteRenderer>().sprite = null;
        yield return ProcessPress();
        LogAssert.Expect(LogType.Warning, "海藻または岩の判定設定を確認してください。");
        Click(Vector3.zero);
        TitlePlayTestUtil.Call(_input, "LateUpdate");
        Assert.Zero(f.Direction);
        Assert.AreEqual(1, Plays);
    }

    [UnityTest]
    public IEnumerator QueryAndMiss_DoNotPopOrNotifyInvalidInput()
    {
        yield return null;
        int misses = 0;
        _controller.BackgroundPressed += _ => misses++;
        Emit(Vector3.zero);
        Assert.IsTrue(_controller.IsBubbleAt(Center));
        Assert.AreEqual(1, _particles.particleCount);
        Assert.AreEqual(0, _eventCount);
        Assert.AreEqual(0, _effect.particleCount);
        foreach (var point in new[] { new Vector2(float.NaN, 0), Vector2.left, Vector2.positiveInfinity })
            TitlePlayTestUtil.Call(_controller, "TryPopBubble", point);
        Assert.AreEqual(0, misses);
        _particles.Clear();
        for (int i = 0; i < 10; i++) Click(Vector3.zero);
        Assert.AreEqual(10, misses);
        Assert.AreEqual(0, _eventCount);
    }

    // 入力をキューに積み、UpdateとLateUpdateの両方が終わってから累積回数を調べる。
    private static IEnumerator ProcessPress()
    {
        yield return null;
        yield return null;
    }

    [UnityTest]
    public IEnumerator Background_MouseHoldLockAndReenable()
    {
        InstallFeedback();
        yield return ProcessPress();
        _inputFixture.Move(_testMouse.position, Center, queueEventOnly: true);
        _inputFixture.Press(_testMouse.rightButton, queueEventOnly: true);
        yield return ProcessPress();
        Assert.AreEqual(0, Plays);
        _inputFixture.Release(_testMouse.rightButton, queueEventOnly: true);
        _inputFixture.Press(_testMouse.leftButton, queueEventOnly: true);
        yield return ProcessPress();
        Assert.AreEqual(1, Plays);
        _inputFixture.Move(_testMouse.position, Center + Vector2.right, queueEventOnly: true);
        yield return ProcessPress();
        Assert.AreEqual(1, Plays);
        _inputFixture.Release(_testMouse.leftButton, queueEventOnly: true);
        yield return ProcessPress();
        _controller.IsTransitionInputBlocked = true;
        _inputFixture.Press(_testMouse.leftButton, queueEventOnly: true);
        yield return ProcessPress();
        _controller.IsTransitionInputBlocked = false;
        yield return ProcessPress();
        Assert.AreEqual(1, Plays);
        _inputFixture.Release(_testMouse.leftButton, queueEventOnly: true);
        yield return ProcessPress();
        _input.gameObject.SetActive(false);
        _input.gameObject.SetActive(true);
        TitlePlayTestUtil.Call(_input, "OnApplicationFocus", true);
        _inputFixture.Press(_testMouse.leftButton, queueEventOnly: true);
        yield return ProcessPress();
        Assert.AreEqual(2, Plays);
    }

    [UnityTest]
    public IEnumerator Background_FirstContactOnly_UntilAllFingersReleased()
    {
        InstallFeedback();
        using var f = new SeaweedFixture(this);
        ConnectSeaweed(f);
        InputSystem.AddDevice<Touchscreen>();
        yield return ProcessPress();
        _inputFixture.BeginTouch(1, Center, queueEventOnly: true);
        _inputFixture.BeginTouch(2, Center + Vector2.right * 10, queueEventOnly: true);
        yield return ProcessPress();
        Assert.AreEqual(-1, f.Direction);
        Assert.AreEqual(1, Plays);
        _inputFixture.EndTouch(1, Center, queueEventOnly: true);
        yield return ProcessPress();
        _inputFixture.BeginTouch(3, Center, queueEventOnly: true);
        yield return ProcessPress();
        Assert.AreEqual(-1, f.Direction);
        Assert.AreEqual(1, Plays);
        _inputFixture.EndTouch(2, Center, queueEventOnly: true);
        _inputFixture.EndTouch(3, Center, queueEventOnly: true);
        yield return ProcessPress();
        _inputFixture.BeginTouch(4, Center, queueEventOnly: true);
        yield return ProcessPress();
        Assert.AreEqual(1, f.Direction);
        Assert.AreEqual(2, Plays);
    }

    [UnityTest]
    public IEnumerator Background_TouchOnBubble_ExcludesWithoutPopping()
    {
        InstallFeedback();
        using var f = new SeaweedFixture(this);
        ConnectSeaweed(f);
        InputSystem.AddDevice<Touchscreen>();
        yield return ProcessPress();
        Emit(Vector3.zero);
        _inputFixture.BeginTouch(1, Center, queueEventOnly: true);
        yield return ProcessPress();
        Assert.Zero(f.Direction);
        Assert.AreEqual(0, Plays);
        Assert.AreEqual(0, _eventCount);
        Assert.AreEqual(1, _particles.particleCount);
    }

    [UnityTest]
    public IEnumerator Background_ConcurrentMouseAndTouch_ProduceOnlyOneReaction()
    {
        InstallFeedback();
        using var f = new SeaweedFixture(this);
        ConnectSeaweed(f);
        InputSystem.AddDevice<Touchscreen>();
        yield return ProcessPress();
        for (int i = 1; i <= 2; i++)
        {
            if (i == 2) Emit(Vector3.zero);
            _inputFixture.Move(_testMouse.position, Center, queueEventOnly: true);
            _inputFixture.Press(_testMouse.leftButton, queueEventOnly: true);
            _inputFixture.BeginTouch(i, Center, queueEventOnly: true);
            yield return ProcessPress();
            Assert.AreEqual(-1, f.Direction);
            Assert.AreEqual(1, Plays);
            Assert.AreEqual(i - 1, _eventCount);
            _inputFixture.EndTouch(i, Center, queueEventOnly: true);
            _inputFixture.Release(_testMouse.leftButton, queueEventOnly: true);
            yield return ProcessPress();
        }
    }

    [UnityTest]
    public IEnumerator Background_TouchBlockedByUiAndFocusLoss_DoesNotCarryOver()
    {
        InstallFeedback();
        using var f = new SeaweedFixture(this);
        ConnectSeaweed(f);
        InputSystem.AddDevice<Touchscreen>();
        var blocker = Make("Blocker").AddComponent<Canvas>();
        blocker.renderMode = RenderMode.ScreenSpaceOverlay;
        blocker.gameObject.AddComponent<GraphicRaycaster>();
        var rect = (RectTransform)new GameObject("Block", typeof(RectTransform), typeof(Image)).transform;
        rect.SetParent(blocker.transform, false);
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = rect.offsetMax = Vector2.zero;
        Canvas.ForceUpdateCanvases();
        yield return ProcessPress();
        _inputFixture.BeginTouch(1, Center, queueEventOnly: true);
        yield return ProcessPress();
        Assert.Zero(f.Direction);
        Assert.AreEqual(0, Plays);
        blocker.gameObject.SetActive(false);
        TitlePlayTestUtil.Call(_input, "OnApplicationFocus", false);
        yield return ProcessPress();
        TitlePlayTestUtil.Call(_input, "OnApplicationFocus", true);
        yield return ProcessPress();
        Assert.Zero(f.Direction);
        Assert.AreEqual(0, Plays);
        _inputFixture.EndTouch(1, Center, queueEventOnly: true);
        yield return ProcessPress();
        _inputFixture.BeginTouch(2, Center, queueEventOnly: true);
        yield return ProcessPress();
        Assert.AreEqual(-1, f.Direction);
        Assert.AreEqual(1, Plays);
    }

    [UnityTest]
    public IEnumerator Background_ScreenEdgesAndDuplicateWindow()
    {
        InstallFeedback();
        yield return ProcessPress();
        void Send(Vector2 p) => TitlePlayTestUtil.Call(_input, "TryPlay", p, false);
        Send(new Vector2(Screen.width, 0));
        Send(new Vector2(0, Screen.height));
        Send(Vector2.negativeInfinity);
        Send(Vector2.left);
        Assert.AreEqual(0, Plays);

        // 固定時間を待たず、互換入力窓の内側・外側を直接作る。
        TitlePlayTestUtil.SetField(_input, "_touchPoint", Center);
        TitlePlayTestUtil.SetField(_input, "_releasedAt", Time.unscaledTimeAsDouble);
        TitlePlayTestUtil.Call(_input, "QueueMouse", Center);
        TitlePlayTestUtil.Call(_input, "LateUpdate");
        Assert.AreEqual(0, Plays);
        TitlePlayTestUtil.SetField(_input, "_releasedAt", Time.unscaledTimeAsDouble - .11);
        TitlePlayTestUtil.Call(_input, "QueueMouse", Center);
        TitlePlayTestUtil.Call(_input, "LateUpdate");
        Assert.AreEqual(1, Plays);
    }
}
