// 【目的】固定した根元、各段の変位と時間差、連打の連続性、通常位相の独立性を検証する。
using System.Reflection;
using NUnit.Framework;
using UnityEngine;

public sealed class TitleSeaweedSwayTests
{
    private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
    private TitleSeaweedSway _sway;
    private float[] Rows(string name) =>
        (float[])typeof(TitleSeaweedSway).GetField(name, Private).GetValue(_sway);
    private void Advance(float delta) =>
        typeof(TitleSeaweedSway).GetMethod("Advance", Private).Invoke(_sway, new object[] { delta });

    [SetUp]
    public void SetUp()
    {
        _sway = new GameObject("Sway").AddComponent<TitleSeaweedSway>();
        _sway.ClearReaction();
    }

    [TearDown]
    public void TearDown() => Object.DestroyImmediate(_sway.gameObject);

    [TestCase(0f, 0f)]
    [TestCase(.08f, .05f)]
    [TestCase(.16f, .10f)]
    [TestCase(.42f, -.018f)]
    [TestCase(.66f, -.009f)]
    [TestCase(.90f, 0f)]
    [TestCase(10f, 0f)]
    public void Reaction_RespectsBothDirections(float time, float expected)
    {
        foreach (int side in new[] { -1, 1 })
        {
            _sway.ClearReaction();
            _sway.React(side, .03f);
            Advance(time);
            float[] reaction = Rows("_reaction");
            Assert.That(reaction[20], Is.EqualTo(side * expected).Within(.000001f));
            for (int i = 0; i <= 3; i++) Assert.Zero(Rows("_shift")[i]);
            if (time >= .9f) foreach (float value in reaction) Assert.Zero(value);
            Assert.AreEqual(Quaternion.identity, _sway.transform.localRotation);
        }
    }

    [TestCase(.16f)]
    [TestCase(.42f)]
    [TestCase(.90f)]
    public void Boundary_IsContinuous(float time)
    {
        _sway.React(1, .03f);
        Advance(time - .00001f);
        float before = Rows("_reaction")[20];
        Advance(.00002f);
        Assert.That(Rows("_reaction")[20], Is.EqualTo(before).Within(.000001f));
    }

    [Test]
    public void Middle_PeaksBeforeTip()
    {
        _sway.React(1, .03f);
        Advance(.14f);
        float[] rows = Rows("_reaction");
        float middle = rows[11], tip = rows[20];
        for (int i = 4; i <= 20; i++) Assert.Greater(rows[i], rows[i - 1]);
        Advance(.02f);
        Assert.Less(rows[11], middle);
        Assert.Greater(rows[20], tip);
    }

    [Test]
    public void RepeatedPress_PreservesShapeAndNormalPhase()
    {
        for (int i = 0; i < 100; i++)
        {
            var before = (float[])Rows("_shift").Clone();
            _sway.React(i % 3 == 0 ? -1 : 1, .03f);
            Advance(0);
            CollectionAssert.AreEqual(before, Rows("_shift"));
            Advance(.03125f);
            foreach (float x in Rows("_reaction")) Assert.LessOrEqual(Mathf.Abs(x), .100001f);
        }
        Advance(.9f);
        foreach (float x in Rows("_reaction")) Assert.Zero(x);
        float normal = -Mathf.Sin(3.5f * Mathf.Deg2Rad) * Mathf.Sin(2 * Mathf.PI * 4.025f / 6f - .55f);
        Assert.That(Rows("_shift")[20], Is.EqualTo(normal).Within(.000001f));
    }

    [Test]
    public void Center_AlternatesAndRejectsInvalidInput()
    {
        _sway.React(float.NaN, .03f);
        Advance(.16f);
        Assert.Zero(Rows("_reaction")[20]);
        _sway.React(.03f, .03f);
        Advance(float.PositiveInfinity);
        Advance(-1);
        for (int i = 0; i < 4; i++) Advance(.04f);
        Assert.That(Rows("_reaction")[20], Is.EqualTo(-.1f).Within(.000001f));
        _sway.React(0, .03f);
        Advance(.16f);
        Assert.That(Rows("_reaction")[20], Is.EqualTo(.1f).Within(.000001f));
    }
}
