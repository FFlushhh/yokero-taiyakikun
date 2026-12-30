// 【目的】逃避演出の追加前後で、保存された魚影の配置・通常遊泳・描画順を維持する。
using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

public sealed class TitleFishConfigurationTests
{
    [Test]
    public void TitleScene_PreservesThreeSwimRoutes()
    {
        var scene = EditorSceneManager.OpenPreviewScene("Assets/Scenes/TitleScene.unity");
        try
        {
            var fish = scene.GetRootGameObjects()
                .SelectMany(root => root.GetComponentsInChildren<TitleFishSwimLoop>(true)).ToArray();
            Assert.AreEqual(3, fish.Length);
            var sprites = scene.GetRootGameObjects()
                .SelectMany(root => root.GetComponentsInChildren<SpriteRenderer>(true)).ToArray();
            foreach (var (name, order) in new[] { ("BG_Base", -100), ("Coral_4", -91),
                ("Coral_1", -52), ("Coral_2", -30), ("Coral_3", -60) })
            {
                var sprite = sprites.Single(r => r.name == name);
                Assert.AreEqual(0, sprite.sortingLayerID, name);
                Assert.AreEqual(order, sprite.sortingOrder, name);
            }
            var manager = scene.GetRootGameObjects()
                .SelectMany(root => root.GetComponentsInChildren<TitleFishInteraction>(true)).Single();
            using var input = new SerializedObject(manager.GetComponents<MonoBehaviour>()
                .Single(c => c && c.GetType().Name == "UnderwaterClickController"));
            Assert.AreEqual(manager, input.FindProperty("_fish").objectReferenceValue);
            using var config = new SerializedObject(manager);
            Assert.AreEqual(6, config.FindProperty("_mousePadding").floatValue);
            Assert.AreEqual(12, config.FindProperty("_touchPadding").floatValue);
            Assert.AreEqual(1080, config.FindProperty("_referenceHeight").floatValue);
            var targets = config.FindProperty("_targets");
            Assert.AreEqual(3, targets.arraySize);
            string[] names = { "Fish_Silhouette_Small_1", "Fish_Silhouette_Small_2", "Fish_Ominous" };
            for (int i = 0; i < names.Length; i++)
            {
                var t = targets.GetArrayElementAtIndex(i);
                var loop = fish.Single(f => f.name == names[i]);
                var sprite = loop.GetComponent<SpriteRenderer>();
                Assert.AreEqual(loop, t.FindPropertyRelative("swim").objectReferenceValue);
                Assert.AreEqual(sprite, t.FindPropertyRelative("renderer").objectReferenceValue);
                var mask = (TitleSeaweedHitMask)t.FindPropertyRelative("mask").objectReferenceValue;
                Assert.AreEqual(sprite.sprite, mask.Source);
                Assert.AreEqual(i == 2 ? 28361 : 7280, mask.AnalyzeStorage().Raw);
                using var saved = new SerializedObject(loop);
                var settings = saved.FindProperty("_escape");
                string[] keys = "multiplier accelerate holdEnd speedEnd height peak duration tilt cooldown".Split(' ');
                float[] values = i == 2 ? new[] { 2.6f,.1f,.24f,1.05f,.42f,.38f,1.3f,9,.22f }
                    : new[] { 3.2f,.07f,.18f,.85f,.32f,.30f,1.1f,12,.18f };
                for (int k = 0; k < keys.Length; k++)
                    Assert.AreEqual(values[k], settings.FindPropertyRelative(keys[k]).floatValue, keys[k]);
            }
            Check(fish.Single(f => f.name == "Fish_Ominous"), 1f, 40f, 0f, -85);
            Check(fish.Single(f => f.name == "Fish_Silhouette_Small_1"), -.8f, 20f, 0f, -80, true);
            Check(fish.Single(f => f.name == "Fish_Silhouette_Small_2"), 2f, 30f, .4f, -80);
        }
        finally
        {
            EditorSceneManager.ClosePreviewScene(scene);
        }
    }

    private static void Check(TitleFishSwimLoop fish, float y, float seconds, float progress, int order, bool right = false)
    {
        using var data = new SerializedObject(fish);
        Assert.AreEqual(new Vector2(right ? -15 : 15, y), data.FindProperty("_startLocalPosition").vector2Value);
        Assert.AreEqual(new Vector2(right ? 15 : -15, y), data.FindProperty("_endLocalPosition").vector2Value);
        Assert.AreEqual(seconds, data.FindProperty("_travelSeconds").floatValue);
        Assert.AreEqual(progress, data.FindProperty("_initialProgress").floatValue);
        Assert.AreEqual(.06f, data.FindProperty("_verticalAmplitude").floatValue);
        Assert.AreEqual(9f, data.FindProperty("_bobPeriodSeconds").floatValue);
        Assert.AreEqual(new Vector3(.2f, .2f, 1), fish.transform.localScale);
        var renderer = fish.GetComponent<SpriteRenderer>();
        Assert.IsTrue(renderer && renderer.sprite && renderer.enabled);
        Assert.AreEqual(right, renderer.flipX);
        Assert.AreEqual(0, renderer.sortingLayerID);
        Assert.AreEqual(order, renderer.sortingOrder);
    }
}
