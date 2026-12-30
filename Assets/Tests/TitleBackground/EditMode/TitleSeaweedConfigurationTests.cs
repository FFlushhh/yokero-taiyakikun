// 【目的】保存済みシーンの全対象、遮蔽、既存の揺れ設定とリザルトからの独立性を検証する。
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

public sealed class TitleSeaweedConfigurationTests
{
    [TestCase("TitleScene")]
    [TestCase("ResultScene")]
    public void SavedScene_HasExpectedTargets(string name)
    {
        var scene = EditorSceneManager.OpenPreviewScene("Assets/Scenes/" + name + ".unity");
        try
        {
            var all = scene.GetRootGameObjects().SelectMany(g => g.GetComponentsInChildren<MonoBehaviour>(true))
                .Where(c => c).ToArray();
            var input = all.Single(c => c.GetType().Name == "UnderwaterClickController");
            using var controller = new SerializedObject(input);
            var reaction = all.OfType<TitleSeaweedInteraction>().SingleOrDefault();
            Assert.AreEqual(reaction, controller.FindProperty("_seaweed").objectReferenceValue);
            if (name == "ResultScene")
            {
                Assert.IsNull(reaction);
                return;
            }
            Assert.AreEqual(input.gameObject, reaction.gameObject);
            var original = new Dictionary<string, Vector3>
            {
                ["Seaweed_CoralGreen_A"] = new(3.5f, 6.2f, 0),
                ["Seaweed_CoralGreen_A (1)"] = new(3.5f, 8, 0),
                ["Seaweed_CoralGreen_A (3)"] = new(3.5f, 7.3f, 0),
                ["Seaweed_CoralGreen_B"] = new(3, 7.3f, 110),
                ["Seaweed_Distant_C"] = new(2, 9.3f, 230),
                ["Seaweed_Distant_C (1)"] = new(2, 8.8f, 230)
            };
            CollectionAssert.AreEquivalent(original.Keys, all.OfType<TitleSeaweedSway>().Select(s => s.name));
            using var so = new SerializedObject(reaction);
            Assert.AreEqual(6, so.FindProperty("_mousePadding").floatValue);
            Assert.AreEqual(12, so.FindProperty("_touchPadding").floatValue);
            Assert.AreEqual(1080, so.FindProperty("_referenceHeight").floatValue);
            Assert.AreEqual(.03f, so.FindProperty("_centerRatio").floatValue);
            var seen = new HashSet<SpriteRenderer>();
            foreach (string field in new[] { "_targets", "_rocks" })
            {
                var array = so.FindProperty(field);
                Assert.AreEqual(6, array.arraySize);
                for (int i = 0; i < array.arraySize; i++)
                {
                    var entry = array.GetArrayElementAtIndex(i);
                    var r = (SpriteRenderer)entry.FindPropertyRelative("renderer").objectReferenceValue;
                    var mask = (TitleSeaweedHitMask)entry.FindPropertyRelative("mask").objectReferenceValue;
                    Assert.IsTrue(r && seen.Add(r) && mask && mask.Valid);
                    Assert.AreEqual(r.sprite, mask.Source);
                    Assert.AreEqual(0, r.sortingLayerID);
                    if (field == "_rocks")
                    {
                        StringAssert.StartsWith("Rock_", r.name);
                        if (r.name == "Rock_1 (2)" || r.name == "Rock_3 (1)")
                            Assert.AreEqual(-90, r.sortingOrder, r.name);
                        else
                            Assert.Greater(r.sortingOrder, -50, r.name);
                        continue;
                    }
                    if (r.name.Contains("Distant")) Assert.AreEqual(-91, r.sortingOrder, r.name);
                    else Assert.That(r.sortingOrder, Is.InRange(-51, -50), r.name);
                    Assert.AreEqual(SpriteDrawMode.Simple, r.drawMode);
                    Assert.IsFalse(r.sprite.packed);
                    var sway = (TitleSeaweedSway)entry.FindPropertyRelative("sway").objectReferenceValue;
                    Assert.AreEqual(r.gameObject, sway.gameObject);
                    using var settings = new SerializedObject(sway);
                    Assert.AreEqual(mask, settings.FindProperty("_shape").objectReferenceValue);
                    var v = original[r.name];
                    Assert.AreEqual(v.x, settings.FindProperty("_amplitudeDegrees").floatValue);
                    Assert.AreEqual(v.y, settings.FindProperty("_periodSeconds").floatValue);
                    Assert.AreEqual(v.z, settings.FindProperty("_phaseOffsetDegrees").floatValue);
                    Assert.AreEqual(r.name.Contains("Distant") ? .05f : .10f,
                        settings.FindProperty("_reactionHeightRatio").floatValue);
                }
            }
        }
        finally { EditorSceneManager.ClosePreviewScene(scene); }
    }
}
