// 【目的】既存の入力フィクスチャと小さな既知の画像を使い、頂点変形・遮蔽・回転・余白・優先順位と解除を検証する。
using System;
using System.Collections;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

public sealed partial class TitleBubblePopControllerTests
{
#if UNITY_EDITOR
    // 実行時に作った白画像だけではインポート済みSpriteの形状変更制限を検出できない。
    [TestCase("Rock_1")]
    [TestCase("Seaweed_1")]
    public void Seaweed_StorageAnalysis_PreservesSharedMaskWithoutAllocating(string asset)
    {
        var mask = UnityEditor.AssetDatabase.LoadAssetAtPath<TitleSeaweedHitMask>(
            $"Assets/Art/TitleBackground/HitMasks/{asset}.asset");
        Assert.IsTrue(mask && mask.Valid);
        var range = mask.VerticalRange();
        var expected = mask.AnalyzeStorage();
        GC.GetAllocatedBytesForCurrentThread();
        long before = GC.GetAllocatedBytesForCurrentThread();
        var actual = mask.AnalyzeStorage();
        long bytes = GC.GetAllocatedBytesForCurrentThread() - before;
        Assert.AreEqual(0L, bytes);
        Assert.AreEqual(expected, actual);
        Assert.AreEqual(range, mask.VerticalRange());
    }

    [TestCase("Seaweed_1")]
    [TestCase("Seaweed_2")]
    [TestCase("Seaweed_3")]
    [TestCase("Seaweed_4")]
    public void Seaweed_ImportedSprite_BuildsPrivateStrip(string asset)
    {
        var mask = UnityEditor.AssetDatabase.LoadAssetAtPath<TitleSeaweedHitMask>(
            $"Assets/Art/TitleBackground/HitMasks/{asset}.asset");
        Assert.IsTrue(mask && mask.Source);
        var source = mask.Source;
        var original = source.vertices;
        var leaf = Make(asset);
        leaf.SetActive(false);
        var renderer = leaf.AddComponent<SpriteRenderer>();
        renderer.sprite = source;
        var sway = leaf.AddComponent<TitleSeaweedSway>();
        TitlePlayTestUtil.SetField(sway, "_shape", mask);
        TitlePlayTestUtil.SetField(sway, "_amplitudeDegrees", 0f);
        leaf.SetActive(true);
        var strip = renderer.sprite;
        Assert.IsTrue(strip);
        Assert.AreNotSame(source, strip);
        Assert.AreEqual(source.texture, strip.texture);
        Assert.AreEqual(source.rect, strip.rect);
        Assert.AreEqual(source.pivot, strip.pivot);
        Assert.AreEqual(source.pixelsPerUnit, strip.pixelsPerUnit);
        var before = strip.vertices;
        Assert.AreEqual(44, before.Length);
        // 全帯が描画対象で、元画像の正しい位置を参照していることを確認する。
        var triangles = strip.triangles;
        Assert.AreEqual(21 * 6, triangles.Length);
        for (int i = 0; i < 21; i++)
        {
            int v = 2 * i;
            int t = 6 * i;
            Assert.AreEqual(v, triangles[t]);
            Assert.AreEqual(v + 2, triangles[t + 1]);
            Assert.AreEqual(v + 1, triangles[t + 2]);
            Assert.AreEqual(v + 1, triangles[t + 3]);
            Assert.AreEqual(v + 2, triangles[t + 4]);
            Assert.AreEqual(v + 3, triangles[t + 5]);
        }
        var initialUv = strip.uv;
        Assert.AreEqual(before.Length, initialUv.Length);
        for (int i = 0; i < before.Length; i++)
        {
            Vector2 pixel = source.rect.position + source.pivot + before[i] * source.pixelsPerUnit;
            Vector2 expected = new(pixel.x / source.texture.width, pixel.y / source.texture.height);
            Assert.That(Vector2.Distance(initialUv[i], expected), Is.LessThan(.00001f));
        }
        sway.React(-1, .03f);
        TitlePlayTestUtil.Call(sway, "Advance", .16f);
        var after = strip.vertices;
        Assert.AreEqual(before[6], after[6]);
        Assert.Greater(after[40].x, before[40].x);
        CollectionAssert.AreEqual(initialUv, strip.uv);
        CollectionAssert.AreEqual(original, source.vertices);
        sway.enabled = false;
        Assert.AreSame(source, renderer.sprite);
        LogAssert.NoUnexpectedReceived();
    }
#endif

    // 画像の中央だけが不透明な3×3マスク。1画素は基準解像度で18px。
    private sealed class SeaweedFixture : IDisposable
    {
        public readonly TitleSeaweedInteraction Interaction;
        public readonly TitleSeaweedSway Leaf, Other;
        public readonly SpriteRenderer Rock;
        private readonly Sprite _sprite;
        private readonly TitleSeaweedHitMask _mask;
        private readonly Camera _view;
        private readonly Type _surface = typeof(TitleSeaweedInteraction).GetNestedType("Surface", BindingFlags.NonPublic);

        public SeaweedFixture(TitleBubblePopControllerTests owner)
        {
            _view = owner._camera;
            Interaction = owner.Make("Seaweed input").AddComponent<TitleSeaweedInteraction>();
            _sprite = Sprite.Create(Texture2D.whiteTexture, new Rect(0, 0, 1, 1), Vector2.one * .5f, 2);
            _mask = ScriptableObject.CreateInstance<TitleSeaweedHitMask>();
            TitlePlayTestUtil.SetField(_mask, "_sprite", _sprite);
            TitlePlayTestUtil.SetField(_mask, "_width", 3);
            TitlePlayTestUtil.SetField(_mask, "_height", 3);
            TitlePlayTestUtil.SetField(_mask, "_threshold", 128);
            TitlePlayTestUtil.SetField(_mask, "_version", 1);
            TitlePlayTestUtil.SetField(_mask, "_bits", new byte[] { 16, 0 });
            Leaf = owner.Make("Leaf").AddComponent<TitleSeaweedSway>();
            Other = owner.Make("Other").AddComponent<TitleSeaweedSway>();
            var leaves = Array.CreateInstance(_surface, 2);
            leaves.SetValue(Entry(Leaf.gameObject.AddComponent<SpriteRenderer>(), Leaf), 0);
            leaves.SetValue(Entry(Other.gameObject.AddComponent<SpriteRenderer>(), Other), 1);
            Other.gameObject.SetActive(false);
            var rocks = Array.CreateInstance(_surface, 6);
            for (int i = 0; i < 6; i++)
            {
                var r = owner.Make("Rock").AddComponent<SpriteRenderer>();
                r.enabled = false;
                rocks.SetValue(Entry(r, null), i);
                if (i == 0) Rock = r;
            }
            TitlePlayTestUtil.SetField(Interaction, "_targets", leaves);
            TitlePlayTestUtil.SetField(Interaction, "_rocks", rocks);
        }

        private object Entry(SpriteRenderer r, TitleSeaweedSway sway)
        {
            if (sway) sway.enabled = false;
            r.sprite = _sprite;
            if (sway) sway.enabled = true;
            object entry = Activator.CreateInstance(_surface, true);
            _surface.GetField("renderer").SetValue(entry, r);
            _surface.GetField("mask").SetValue(entry, _mask);
            _surface.GetField("sway").SetValue(entry, sway);
            return entry;
        }

        public void UseVisibleRange()
        {
            Leaf.enabled = false;
            TitlePlayTestUtil.SetField(Leaf, "_shape", _mask);
            TitlePlayTestUtil.SetField(Leaf, "_amplitudeDegrees", 0f);
            Leaf.enabled = true;
        }

        public TitleSeaweedHitMask Mask => _mask;
        public int Direction => (int)TitlePlayTestUtil.GetField(Leaf, "_direction");
        public Vector2 Point(float x, float y = 0) =>
            (Vector2)_view.WorldToScreenPoint(Vector3.zero) + new Vector2(x, y) * (_view.pixelHeight / 1080f);
        public bool Press(float x, bool touch = false) => Interaction.TryReact(_view, Point(x), touch);

        public void Dispose()
        {
            Object.Destroy(_sprite);
            Object.Destroy(_mask);
        }
    }

    [Test]
    public void Seaweed_TransparentMargins_DoNotIncreaseTipDisplacement()
    {
        using var f = new SeaweedFixture(this);
        f.UseVisibleRange();
        var sprite = f.Leaf.GetComponent<SpriteRenderer>().sprite;
        var before = sprite.vertices;
        f.Leaf.React(-1, .03f);
        TitlePlayTestUtil.Call(f.Leaf, "Advance", .16f);
        var after = sprite.vertices;
        Assert.AreEqual(44, after.Length);
        Assert.AreEqual(before[6], after[6]);
        Assert.That(after[6].y, Is.EqualTo((1.15f / 3 - .5f) * .5f).Within(.00001f));
        Assert.That(after[40].x - before[40].x, Is.EqualTo(.1f / 6).Within(.00001f));
        Assert.AreEqual(after[40].x, after[42].x);
    }

    [TestCase(false)]
    [TestCase(true)]
    public void Seaweed_DeformedPixels_DirectPaddingAndRock(bool flip)
    {
        using var f = new SeaweedFixture(this);
        var renderer = f.Leaf.GetComponent<SpriteRenderer>();
        renderer.flipX = flip;
        TitlePlayTestUtil.SetField(f.Leaf, "_amplitudeDegrees", 0f);
        f.Leaf.React(-1f, .03f);
        TitlePlayTestUtil.Call(f.Leaf, "Advance", .16f);
        Vector2[] vertices = renderer.sprite.vertices;
        Assert.AreEqual(42, vertices.Length);
        // 3×3中央画素の中心は高さ50%。実頂点から画面上の移動量を求める。
        float dx = (vertices[20].x + .25f) * 108f * (flip ? -1 : 1);
        Assert.Greater(dx, 1f);
        Assert.IsTrue(f.Press(dx + 8.8f));
        Assert.AreEqual(1, f.Direction);
        Assert.IsFalse(f.Press(-8.8f));
        Assert.IsTrue(f.Press(dx + 11.8f, true));
        Assert.IsFalse(f.Press(dx + 12.2f, true));
        f.Rock.enabled = true;
        f.Rock.transform.position = Vector3.right * ((dx + 8.5f) / 108f);
        Assert.IsFalse(f.Press(dx + 8.8f));
        // 押下点を岩の外に置き、移動後の画素中心だけを岩で隠す。
        f.Rock.transform.position = Vector3.right * ((dx - 8.5f) / 108f);
        Assert.IsFalse(f.Press(dx + 11.8f, true));
    }

    [UnityTest]
    public IEnumerator Seaweed_StripIsPrivateAndReleasedOnDisable()
    {
        using var f = new SeaweedFixture(this);
        var renderer = f.Leaf.GetComponent<SpriteRenderer>();
        var original = f.Rock.sprite;
        var copy = renderer.sprite;
        Assert.AreNotSame(original, copy);
        var before = copy.vertices;
        var uv = copy.uv;
        f.Leaf.React(-1, .03f);
        TitlePlayTestUtil.Call(f.Leaf, "Advance", .16f);
        var after = copy.vertices;
        for (int i = 0; i < 8; i++) Assert.AreEqual(before[i], after[i]);
        Assert.Greater(after[40].x, before[40].x);
        CollectionAssert.AreEqual(uv, copy.uv);
        Assert.AreSame(original, f.Rock.sprite);
        f.Leaf.enabled = false;
        Assert.AreSame(original, renderer.sprite);
        yield return null;
        Assert.IsTrue(copy == null);
        f.Leaf.enabled = true;
        Assert.AreNotSame(original, renderer.sprite);
        Assert.IsTrue(f.Press(0));
    }

    [Test]
    public void Seaweed_VertexUpdates_NoSteadyStateAllocation()
    {
        using var f = new SeaweedFixture(this);
        var method = typeof(TitleSeaweedSway).GetMethod("Advance", BindingFlags.Instance | BindingFlags.NonPublic);
        var advance = (Action<float>)Delegate.CreateDelegate(typeof(Action<float>), f.Leaf, method);
        for (int i = 0; i < 16; i++) advance(.016f);
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 100; i++)
        {
            if (i % 10 == 0) f.Leaf.React(1, .03f);
            advance(.016f);
        }
        long bytes = GC.GetAllocatedBytesForCurrentThread() - before;
        Assert.Zero(bytes);
    }

    [Test]
    public void Seaweed_PaddingAndRotatedNonUniformScale()
    {
        using var f = new SeaweedFixture(this);
        Assert.IsTrue(f.Press(-5));
        Assert.AreEqual(-1, f.Direction);
        Assert.IsTrue(f.Press(5));
        Assert.AreEqual(1, f.Direction);
        // 縮小して直接命中域を余白より小さくする。
        f.Leaf.transform.localScale = new Vector3(.25f, .25f, 1);
        Assert.IsTrue(f.Press(5.9f));
        Assert.IsFalse(f.Press(6.1f));
        f.Leaf.transform.localScale = Vector3.one;
        Assert.IsFalse(f.Press(11));
        Assert.IsTrue(f.Press(11, true));
        Assert.IsFalse(f.Press(13, true));
        f.Leaf.transform.localScale = new Vector3(3, .5f, 1);
        f.Leaf.transform.rotation = Quaternion.Euler(0, 0, 90);
        Assert.IsTrue(f.Interaction.TryReact(_camera, f.Point(0, 20), false));
        Assert.AreEqual(1, f.Direction);
        Assert.IsFalse(f.Press(20));
        f.Leaf.transform.localScale = Vector3.zero;
        Assert.IsFalse(f.Press(0));
        Assert.IsFalse(f.Interaction.TryReact(_camera, Vector2.positiveInfinity, false));
    }

    [Test]
    public void Seaweed_RockBlocksDirectAndHiddenPaddingSamples()
    {
        using var f = new SeaweedFixture(this);
        f.Rock.enabled = true;
        Assert.IsFalse(f.Press(0));
        Assert.IsFalse(f.Press(11, true));
        f.Rock.transform.position = Vector3.right / 6;
        Assert.IsTrue(f.Press(0));
        f.Rock.transform.position = Vector3.right * .1f;
        Assert.IsFalse(f.Press(11, true));
    }

    [Test]
    public void Seaweed_DirectBeforePadding_ThenOrderAndStableTie()
    {
        using var f = new SeaweedFixture(this);
        f.Other.gameObject.SetActive(true);
        Assert.IsTrue(f.Press(0));
        Assert.AreEqual(-1, f.Direction);
        f.Other.GetComponent<SpriteRenderer>().sortingOrder = 1;
        Assert.IsTrue(f.Press(0));
        Assert.AreEqual(-1, (int)TitlePlayTestUtil.GetField(f.Other, "_direction"));
        f.Other.transform.position = Vector3.right * .1f;
        Assert.IsTrue(f.Press(0, true));
        Assert.AreEqual(1, f.Direction);
        f.Interaction.enabled = false;
        Assert.Zero(f.Direction);
        Assert.IsFalse(f.Press(0));
    }

    [UnityTest]
    public IEnumerator Seaweed_DisableDestroyAndMissingRock_DoNotLeakState()
    {
        using var f = new SeaweedFixture(this);
        Assert.IsTrue(f.Press(0));
        f.Leaf.gameObject.SetActive(false);
        Assert.Zero(f.Direction);
        Assert.IsFalse(f.Press(0));
        f.Leaf.gameObject.SetActive(true);
        Assert.Zero(f.Direction);
        Object.Destroy(f.Leaf.gameObject);
        yield return null;
        LogAssert.Expect(LogType.Warning, "海藻または岩の判定設定を確認してください。");
        Assert.IsFalse(f.Press(0));
        Object.Destroy(f.Rock.gameObject);
        yield return null;
        f.Other.gameObject.SetActive(true);
        Assert.IsFalse(f.Press(0));
        Assert.IsFalse(f.Press(0));
    }

    [UnityTest]
    public IEnumerator Seaweed_UnscaledMotion_AndNoSteadyStateAllocation()
    {
        using var f = new SeaweedFixture(this);
        float previous = Time.timeScale;
        try
        {
            Time.timeScale = 0;
            Assert.IsTrue(f.Press(0));
            yield return null;
            Assert.Greater((float)TitlePlayTestUtil.GetField(f.Leaf, "_reactionElapsed"), 0f);
            f.Leaf.transform.rotation = Quaternion.identity;
            for (int i = 0; i < 16; i++) f.Press(i % 2 == 0 ? 0 : 11, true);
            long before = GC.GetAllocatedBytesForCurrentThread();
            bool hit = true;
            for (int i = 0; i < 100; i++) hit &= f.Press(i % 2 == 0 ? 0 : 11, true);
            long bytes = GC.GetAllocatedBytesForCurrentThread() - before;
            Assert.IsTrue(hit);
            Assert.Zero(bytes);
        }
        finally { Time.timeScale = previous; }
    }
}
