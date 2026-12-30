// 【目的】実際の入力経路で魚影の左右反転、選択、遮蔽、追加指、連打、解除および定常時の割り当てを検証する。
using System;
using System.Collections;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.TestTools;

public sealed partial class TitleBubblePopControllerTests
{
    private TitleFishInteraction.Target MakeFish(SeaweedFixture f, int order)
    {
        var go = Make("Fish");
        var renderer = go.AddComponent<SpriteRenderer>();
        renderer.sprite = f.Mask.Source;
        renderer.sortingOrder = order;
        var swim = go.AddComponent<TitleFishSwimLoop>();
        TitlePlayTestUtil.SetField(swim, "_escape", new TitleFishEscapeSettings
        {
            multiplier = 3.2f, accelerate = .07f, holdEnd = .18f, speedEnd = .85f,
            height = .32f, peak = .30f, duration = 1.10f, tilt = 12, cooldown = .18f
        });
        // 仮想デバイスのイベント処理を待つ間も中央に固定する。
        TitlePlayTestUtil.SetField(swim, "_startLocalPosition", Vector2.zero);
        TitlePlayTestUtil.SetField(swim, "_endLocalPosition", Vector2.zero);
        TitlePlayTestUtil.SetField(swim, "_verticalAmplitude", 0f);
        go.transform.position = Vector3.zero;
        return new TitleFishInteraction.Target { renderer = renderer, swim = swim, mask = f.Mask };
    }

    private TitleFishInteraction ConnectFish(SeaweedFixture f, params TitleFishInteraction.Target[] targets)
    {
        f.Leaf.gameObject.SetActive(false);
        var manager = Make("Fish input").AddComponent<TitleFishInteraction>();
        TitlePlayTestUtil.SetField(manager, "_targets", targets);
        TitlePlayTestUtil.SetField(_input, "_fish", manager);
        return manager;
    }

    [TestCase(false, false)]
    [TestCase(true, false)]
    [TestCase(false, true)]
    [TestCase(true, true)]
    public void Fish_AsymmetricMaskFollowsFacing(bool right, bool touch)
    {
        InstallFeedback();
        using var f = new SeaweedFixture(this);
        ConnectSeaweed(f);
        var target = MakeFish(f, -80);
        var manager = ConnectFish(f, target);
        // 3×3の右中央だけを有効にし、反転前の位置で誤反応しないことも確認する。
        TitlePlayTestUtil.SetField(f.Mask, "_bits", new byte[] { 32, 0 });
        target.renderer.flipX = right;
        target.renderer.transform.rotation = Quaternion.Euler(0, 0, 10);
        Vector3 delta = target.renderer.transform.TransformVector(Vector3.right * (right ? -1f : 1f) / 6f);
        bool Press(Vector3 world) => f.Interaction.TryReact(_camera, _camera.WorldToScreenPoint(world),
            touch, manager, _ => false);
        Assert.IsFalse(Press(-delta));
        Assert.IsTrue(Press(delta));
        Assert.IsTrue(target.swim.Escaping);
    }

    [UnityTest]
    public IEnumerator Fish_ForegroundOrderCooldownAndMissingMask()
    {
        InstallFeedback();
        using var f = new SeaweedFixture(this);
        ConnectSeaweed(f);
        var back = MakeFish(f, -85);
        var front = MakeFish(f, -80);
        var manager = ConnectFish(f, back, front);
        yield return ProcessPress();
        void PressFish() => TitlePlayTestUtil.Call(_input, "TryPlay", Center, false);
        f.Rock.enabled = true;
        PressFish();
        Assert.IsFalse(front.swim.Escaping || back.swim.Escaping);
        f.Rock.enabled = false;
        f.Leaf.gameObject.SetActive(true);
        PressFish();
        Assert.IsFalse(front.swim.Escaping || back.swim.Escaping);
        f.Leaf.gameObject.SetActive(false);
        PressFish();
        PressFish();
        Assert.IsTrue(front.swim.Escaping);
        Assert.IsFalse(back.swim.Escaping);
        manager.ClearReactions();
        front.renderer.enabled = false;
        back.mask = null;
        PressFish();
        Assert.IsFalse(front.swim.Escaping || back.swim.Escaping);
        Assert.AreEqual(5, Plays);
        back.mask = f.Mask;
        PressFish();
        Assert.IsTrue(back.swim.Escaping);
        manager.enabled = false;
        Assert.IsFalse(back.swim.Escaping);
    }

    [UnityTest]
    public IEnumerator Fish_DistantSceneryDoesNotInterceptFishOrReceiveCooldownPress()
    {
        InstallFeedback();
        using var f = new SeaweedFixture(this);
        ConnectSeaweed(f);
        var target = MakeFish(f, -80);
        ConnectFish(f, target);
        yield return ProcessPress();
        var leaf = f.Leaf.GetComponent<SpriteRenderer>();
        leaf.sortingOrder = -91;
        f.Leaf.gameObject.SetActive(true);
        f.Rock.sortingOrder = -90;
        f.Rock.enabled = true;
        void Press() => TitlePlayTestUtil.Call(_input, "TryPlay", Center, false);
        Press();
        Assert.IsTrue(target.swim.Escaping);
        f.Rock.enabled = false;
        Press();
        Assert.Zero(f.Direction);
        target.renderer.enabled = false;
        f.Rock.enabled = true;
        Press();
        Assert.Zero(f.Direction);
        leaf.sortingOrder = -50;
        Press();
        Assert.AreNotEqual(0, f.Direction);
        Assert.AreEqual(4, Plays);
    }

    [Test]
    public void Fish_TouchPaddingRespectsDepthAtNearestPixel()
    {
        InstallFeedback();
        using var f = new SeaweedFixture(this);
        ConnectSeaweed(f);
        var target = MakeFish(f, -85);
        var manager = ConnectFish(f, target);
        f.Rock.enabled = true;
        bool Hit() => f.Interaction.TryReact(_camera, f.Point(11), true, manager, _ => false);
        f.Rock.sortingOrder = -31;
        Assert.IsFalse(Hit());
        f.Rock.sortingOrder = -90;
        Assert.IsTrue(Hit());
        Assert.IsTrue(target.swim.Escaping);
    }

    [Test]
    public void Fish_PaddingRotationUiAndAllocation()
    {
        InstallFeedback();
        using var f = new SeaweedFixture(this);
        ConnectSeaweed(f);
        var target = MakeFish(f, -80);
        var manager = ConnectFish(f, target);
        target.renderer.transform.rotation = Quaternion.Euler(0, 0, 90);
        Vector2 point = f.Point(11);
        Func<Vector2, bool> open = _ => false;
        bool HitFish(bool touch, Func<Vector2, bool> blocked) =>
            f.Interaction.TryReact(_camera, point, touch, manager, blocked);
        Assert.IsFalse(HitFish(false, open));
        Assert.IsFalse(HitFish(true, _ => true));
        Assert.IsTrue(HitFish(true, open));
        manager.ClearReactions();
        point = Center;
        for (int i = 0; i < 8; i++) { HitFish(false, open); manager.ClearReactions(); }
        long before = GC.GetAllocatedBytesForCurrentThread();
        int hits = 0;
        for (int i = 0; i < 64; i++)
        {
            if (HitFish(false, open)) hits++;
            manager.ClearReactions();
        }
        long bytes = GC.GetAllocatedBytesForCurrentThread() - before;
        Assert.AreEqual(64, hits);
        Assert.AreEqual(0, bytes);
    }

    [UnityTest]
    public IEnumerator Fish_MouseAndFocus()
    {
        InstallFeedback();
        using var f = new SeaweedFixture(this);
        ConnectSeaweed(f);
        var target = MakeFish(f, -80);
        ConnectFish(f, target);
        yield return ProcessPress();
        _inputFixture.Move(_testMouse.position, Center, queueEventOnly: true);
        _inputFixture.Press(_testMouse.leftButton, queueEventOnly: true);
        yield return ProcessPress();
        Assert.IsTrue(target.swim.Escaping);
        Assert.AreEqual(1, Plays);
        TitlePlayTestUtil.Call(_input, "OnApplicationFocus", false);
        Assert.IsFalse(target.swim.Escaping);
    }

    [UnityTest]
    public IEnumerator Fish_TouchOnlyOnce()
    {
        InstallFeedback();
        using var f = new SeaweedFixture(this);
        ConnectSeaweed(f);
        var target = MakeFish(f, -80);
        ConnectFish(f, target);
        InputSystem.AddDevice<Touchscreen>();
        yield return ProcessPress();
        _inputFixture.BeginTouch(1, Center, queueEventOnly: true);
        _inputFixture.BeginTouch(2, Center + Vector2.right, queueEventOnly: true);
        yield return ProcessPress();
        Assert.IsTrue(target.swim.Escaping);
        Assert.AreEqual(1, Plays);
        _inputFixture.EndTouch(1, Center, queueEventOnly: true);
        _inputFixture.EndTouch(2, Center + Vector2.right, queueEventOnly: true);
        yield return ProcessPress();
        Assert.AreEqual(1, Plays);
    }
}
