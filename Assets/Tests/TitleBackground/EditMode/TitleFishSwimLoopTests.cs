// 【目的】実時間に依存せず、左右の通常位相・逃避軌道・再入力・画面外の折り返しを検証する。
using System;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;

public sealed class TitleFishSwimLoopTests
{
    private TitleFishSwimLoop _fish;
    private Action<float> _advance;
    private const BindingFlags Flags = BindingFlags.NonPublic | BindingFlags.Instance;
    private float Value(string field) => (float)typeof(TitleFishSwimLoop).GetField(field, Flags).GetValue(_fish);
    private void Set(string field, object value) => typeof(TitleFishSwimLoop).GetField(field, Flags).SetValue(_fish, value);

    [SetUp]
    public void SetUp()
    {
        _fish = new GameObject("Fish", typeof(SpriteRenderer)).AddComponent<TitleFishSwimLoop>();
        _advance = (Action<float>)Delegate.CreateDelegate(typeof(Action<float>), _fish,
            typeof(TitleFishSwimLoop).GetMethod("Advance", Flags));
        Set("_escape", new TitleFishEscapeSettings
        {
            multiplier = 3.2f, accelerate = .07f, holdEnd = .18f, speedEnd = .85f,
            height = .32f, peak = .30f, duration = 1.10f, tilt = 12, cooldown = .18f
        });
        Set("_travelSeconds", 20f);
        typeof(TitleFishSwimLoop).GetMethod("OnEnable", Flags).Invoke(_fish, null);
    }

    [TearDown]
    public void TearDown() => UnityEngine.Object.DestroyImmediate(_fish.gameObject);

    [TestCase(20f, -15f, true)]
    [TestCase(21f, -13.5f, true)]
    [TestCase(40f, 15f, false)]
    [TestCase(61f, -13.5f, true)]
    public void Loop_OnlyTurnsAtEndpoints(float seconds, float x, bool right)
    {
        _advance(seconds);
        Assert.AreEqual(x, _fish.transform.localPosition.x, .0001f);
        Assert.AreEqual(right, _fish.GetComponent<SpriteRenderer>().flipX);
    }

    [TestCase(.1f, 1)]
    [TestCase(.9f, -1)]
    public void Rightward_EscapeTiltsTowardsMotionAndRecovers(float y, int sign)
    {
        Set("_startLocalPosition", new Vector2(-15, -.6f));
        Set("_endLocalPosition", new Vector2(15, -.6f));
        typeof(TitleFishSwimLoop).GetMethod("OnEnable", Flags).Invoke(_fish, null);
        Assert.IsTrue(_fish.GetComponent<SpriteRenderer>().flipX);
        Assert.IsTrue(_fish.TryEscape(y));
        _advance(.07f);
        Assert.Greater(Value("_angle") * sign, 0);
        _advance(.23f);
        Assert.AreEqual(.32f * sign, Value("_offset"), .0001f);
        _advance(1.7f);
        Assert.IsFalse(_fish.Escaping);
        Assert.AreEqual(-15 + 3 + 1.584, _fish.transform.localPosition.x, .0001);
        Assert.AreEqual(Quaternion.identity, _fish.transform.localRotation);
        _advance(17f);
        Assert.IsFalse(_fish.GetComponent<SpriteRenderer>().flipX);
        Assert.Greater(_fish.transform.localPosition.x, 14f);
    }

    [TestCase(30)]
    [TestCase(60)]
    [TestCase(120)]
    [TestCase(1)]
    public void Escape_IntegratedDistanceAndBob(int hz)
    {
        Assert.IsTrue(_fish.TryEscape(.9f));
        for (int i = 0; i < hz * 2; i++) _advance(1f / hz);
        Vector3 p = _fish.transform.localPosition;
        Assert.AreEqual(15 - 3 - 1.584, p.x, .0001);
        Assert.AreEqual(-.6 + .06 * Math.Sin(4 * Math.PI / 9), p.y, .0001);
        Assert.IsFalse(_fish.Escaping);
        Assert.AreEqual(Quaternion.identity, _fish.transform.localRotation);
    }

    [TestCase(.44f, 1)]
    [TestCase(.45f, 1)]
    [TestCase(.55f, 1)]
    [TestCase(.56f, -1)]
    public void Escape_PeakAndDirection(float y, int sign)
    {
        Assert.IsTrue(_fish.TryEscape(y));
        _advance(.07f);
        Assert.AreEqual(3.2f, Value("_speed"), .0001);
        Assert.Less(Value("_angle") * sign, 0);
        Assert.IsFalse(_fish.TryEscape(.5f));
        _advance(.23f);
        Assert.AreEqual(.32f * sign, Value("_offset"), .0001);
        _advance(.81f);
        Assert.IsTrue(_fish.TryEscape(.5f));
        _advance(.30f);
        Assert.AreEqual(-.32f * sign, Value("_offset"), .0001);
    }

    [Test]
    public void RepeatedPresses_PreservePositionAndBounds()
    {
        for (int i = 0; i < 15; i++)
        {
            var p = _fish.transform.localPosition;
            Assert.IsTrue(_fish.TryEscape(i % 2));
            Assert.AreEqual(p, _fish.transform.localPosition);
            Assert.IsFalse(_fish.TryEscape(.5f));
            _advance(.18f);
            Assert.LessOrEqual(Math.Abs(Value("_offset")), .32001f);
            Assert.LessOrEqual(Math.Abs(Value("_angle")), 12);
            Assert.That(Value("_speed"), Is.InRange(1f, 3.2f));
        }
    }

    [Test]
    public void Loop_InvalidInputAndOvershoot()
    {
        Assert.IsFalse(_fish.TryEscape(float.NaN));
        Set("_escape", default(TitleFishEscapeSettings));
        Assert.IsFalse(_fish.TryEscape(.5f));
        _advance(float.PositiveInfinity);
        _advance(42.25f);
        Assert.AreEqual(15 - 2.25 * 1.5, _fish.transform.localPosition.x, .0001);
        Assert.AreEqual(-.54f, _fish.transform.localPosition.y, .0001);
    }

    [Test]
    public void Escape_CrossingMatchesSubstepsAndClearsState()
    {
        _advance(19.8f);
        _fish.TryEscape(.2f);
        _advance(1);
        var end = _fish.transform.localPosition;
        Assert.IsTrue(_fish.GetComponent<SpriteRenderer>().flipX);
        Assert.Less(end.x, -13f);
        Assert.IsFalse(_fish.Escaping);
        typeof(TitleFishSwimLoop).GetMethod("OnEnable", Flags).Invoke(_fish, null);
        _advance(19.8f);
        _fish.TryEscape(.2f);
        for (int i = 0; i < 100; i++) _advance(.01f);
        Assert.Less(Vector3.Distance(end, _fish.transform.localPosition), .0001f);
    }

    [Test]
    public void LargeFish_DistanceCooldownAndRecovery()
    {
        Set("_travelSeconds", 40f);
        Set("_escape", new TitleFishEscapeSettings
        {
            multiplier = 2.6f, accelerate = .1f, holdEnd = .24f, speedEnd = 1.05f,
            height = .42f, peak = .38f, duration = 1.30f, tilt = 9, cooldown = .22f
        });
        Assert.IsTrue(_fish.TryEscape(.1f));
        _advance(.21f);
        Assert.IsFalse(_fish.TryEscape(.9f));
        _advance(.17f);
        Assert.AreEqual(.42f, Value("_offset"), .0001);
        Assert.LessOrEqual(Math.Abs(Value("_angle")), 9);
        _advance(1.62f);
        Assert.IsFalse(_fish.Escaping);
        Assert.AreEqual(15 - 1.5 - .714, _fish.transform.localPosition.x, .0001);
    }

    [Test]
    public void Motion_WarmUpdateAndEscapeDoNotAllocate()
    {
        _fish.TryEscape(.1f);
        _advance(.01f);
        _fish.ClearEscape();
        GC.GetAllocatedBytesForCurrentThread();
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 120; i++) _advance(.01f);
        bool accepted = _fish.TryEscape(.9f);
        for (int i = 0; i < 120; i++) _advance(.01f);
        long bytes = GC.GetAllocatedBytesForCurrentThread() - before;
        Assert.IsTrue(accepted);
        Assert.AreEqual(0, bytes);
    }
}
