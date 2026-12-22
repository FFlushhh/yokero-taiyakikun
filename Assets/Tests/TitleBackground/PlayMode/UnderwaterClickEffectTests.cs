// 【目的】描画時刻を直接指定し、フレームレートによらず寿命・軌道・再利用・解放を検証する。
using System;
using System.Collections;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Object = UnityEngine.Object;

public sealed class UnderwaterClickEffectTests
{
    private GameObject _root;
    private Sprite _source;
    private MonoBehaviour _effect;
    private Action<Vector2> _play;
    private Action<float> _advance;
    private const BindingFlags Methods = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;

    [SetUp]
    public void SetUp()
    {
        _root = new GameObject("Test Effect", typeof(RectTransform));
        _root.SetActive(false);
        var type = Type.GetType("UnderwaterClickEffect, Assembly-CSharp", true);
        _effect = (MonoBehaviour)_root.AddComponent(type);
        _source = Sprite.Create(Texture2D.whiteTexture, new Rect(0, 0, 1, 1), Vector2.one * .5f);
        type.GetField("_bubbleSprite", Methods).SetValue(_effect, _source);
        _play = (Action<Vector2>)type.GetMethod("Play").CreateDelegate(typeof(Action<Vector2>), _effect);
        _advance = (Action<float>)type.GetMethod("Advance", Methods).CreateDelegate(typeof(Action<float>), _effect);
        _root.SetActive(true);
    }

    [TearDown]
    public void TearDown()
    {
        Object.Destroy(_root);
        Object.Destroy(_source);
    }

    [Test]
    public void Draw_UsesIndependentLifetimesAndDoesNotChangeGameRandom()
    {
        var slot = (RectTransform)_root.transform.GetChild(0);
        Assert.IsFalse(slot.gameObject.activeSelf);
        _play(new Vector2(float.NaN, 0));
        Assert.IsFalse(slot.gameObject.activeSelf);
        var state = UnityEngine.Random.state;
        _play(new Vector2(20, -10));
        Assert.AreEqual(state, UnityEngine.Random.state);
        Assert.AreEqual(new Vector2(20, -10), slot.anchoredPosition);
        var ring = slot.Find("Ring").GetComponent<Image>();
        var flash = slot.Find("Highlight").GetComponent<Image>();
        Assert.AreEqual(12f, ring.rectTransform.sizeDelta.x);
        Assert.IsTrue(flash.enabled);
        int count = 0;
        foreach (var image in slot.GetComponentsInChildren<Image>(true))
        {
            Assert.IsFalse(image.raycastTarget);
            if (image.sprite != _source || !image.enabled) continue;
            count++;
            Assert.That(image.rectTransform.sizeDelta.x, Is.InRange(4f, 10f));
        }
        Assert.That(count, Is.InRange(2, 4));
        _advance(.1f);
        Assert.AreEqual(59.04f, ring.rectTransform.sizeDelta.x, .01f);
        Assert.AreEqual(.42f, ring.color.a, .001f);
        Assert.IsFalse(flash.enabled);
        _advance(.15f);
        Assert.IsFalse(ring.enabled);
        var bubble = slot.Find("Bubble").GetComponent<Image>();
        Assert.IsTrue(bubble.enabled);
        Assert.Greater(bubble.rectTransform.anchoredPosition.y, 0f);
        _advance(.21f);
        Assert.IsFalse(slot.gameObject.activeSelf);
    }

    [Test]
    public void FullPool_ReusesOldestWithoutGrowingAndRecoversAfterDisable()
    {
        for (int i = 0; i < 16; i++) _play(new Vector2(i, 0));
        var first = (RectTransform)_root.transform.GetChild(0);
        var second = (RectTransform)_root.transform.GetChild(1);
        _play(Vector2.up);
        Assert.AreEqual(Vector2.up, first.anchoredPosition);
        Assert.AreEqual(Vector2.right, second.anchoredPosition);
        for (int i = 0; i < 256; i++) _play(Vector2.one);
        Assert.AreEqual(16, _root.transform.childCount);
        Assert.AreEqual(96, _root.GetComponentsInChildren<Image>(true).Length);
        _effect.enabled = false;
        foreach (Transform child in _root.transform) Assert.IsFalse(child.gameObject.activeSelf);
        _effect.enabled = true;
        _play(Vector2.zero);
        Assert.IsTrue(first.gameObject.activeSelf);
    }

    [Test]
    public void WarmAnimationLoop_DoesNotAllocateManagedMemory()
    {
        _play(Vector2.zero);
        for (int i = 0; i < 20; i++) _advance(.001f);
        // 委譲・JITの準備やNUnitのアサーションを測定区間に含めない。
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 30; i++) _advance(.001f);
        long bytes = GC.GetAllocatedBytesForCurrentThread() - before;
        Assert.AreEqual(0L, bytes);
    }

    [UnityTest]
    public IEnumerator Destroy_ReleasesGeneratedSpritesOnly()
    {
        _play(Vector2.zero);
        var first = _root.transform.GetChild(0);
        var ring = first.Find("Ring").GetComponent<Image>().sprite;
        var flash = first.Find("Highlight").GetComponent<Image>().sprite;
        var texture = ring.texture;
        Object.Destroy(_effect);
        yield return null;
        yield return null;
        Assert.IsTrue(!ring && !texture && !flash);
        Assert.IsTrue(_source != null);
        Assert.AreEqual(0, _root.transform.childCount);
    }

    [UnityTest]
    public IEnumerator PausedGame_StillAdvancesAndClears()
    {
        float original = Time.timeScale;
        try
        {
            Time.timeScale = 0;
            _play(Vector2.zero);
            var slot = _root.transform.GetChild(0);
            double deadline = Time.realtimeSinceStartupAsDouble + 3;
            while (slot.gameObject.activeSelf && Time.realtimeSinceStartupAsDouble < deadline)
                yield return null;
            Assert.IsFalse(slot.gameObject.activeSelf);
        }
        finally { Time.timeScale = original; }
    }

    [Test]
    public void MissingSprite_DisablesOnlyEffect()
    {
        var invalid = new GameObject("Missing sprite", typeof(RectTransform));
        try
        {
            LogAssert.Expect(LogType.Warning, "水中演出の設定または参照が不正です。演出を停止します。");
            var component = (MonoBehaviour)invalid.AddComponent(_effect.GetType());
            Assert.IsFalse(component.enabled);
            Assert.AreEqual(0, invalid.transform.childCount);
            Assert.IsTrue(_effect.enabled);
        }
        finally { Object.Destroy(invalid); }
    }
}
