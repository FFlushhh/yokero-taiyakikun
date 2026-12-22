// 【目的】保存済みの両シーンのUIより手前かつ遷移より奥の描画順・表示欄とボタンの入力設定・初期値と、設定異常の拒否を検証する。
using System;
using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;

public sealed class UnderwaterClickConfigurationTests
{
    [TestCase("TitleScene")]
    [TestCase("ResultScene")]
    [TestCase("MainScene")]
    public void SavedScene_HasExpectedWiring(string sceneName)
    {
        var scene = EditorSceneManager.OpenPreviewScene($"Assets/Scenes/{sceneName}.unity");
        try
        {
            var parts = scene.GetRootGameObjects()
                .SelectMany(go => go.GetComponentsInChildren<MonoBehaviour>(true))
                .Where(c => c && c.GetType().Name.StartsWith("UnderwaterClick", StringComparison.Ordinal))
                .ToArray();
            if (sceneName == "MainScene")
            {
                Assert.That(parts, Is.Empty);
                return;
            }
            bool title = sceneName == "TitleScene";
            Assert.AreEqual(2, parts.Length);
            var effect = parts.Single(c => c.GetType().Name == "UnderwaterClickEffect");
            var controller = parts.Single(c => c.GetType().Name == "UnderwaterClickController");
            Assert.AreEqual(effect.gameObject, controller.gameObject);
            using var input = new SerializedObject(controller);
            using var visual = new SerializedObject(effect);
            var canvas = (Canvas)input.FindProperty("_canvas").objectReferenceValue;
            Assert.AreEqual(canvas.transform, effect.transform.parent);
            Assert.AreEqual(title ? 0 : 1, input.FindProperty("_sceneType").enumValueIndex);
            var root = (RectTransform)effect.transform;
            Assert.AreEqual(Vector2.zero, root.anchorMin);
            Assert.AreEqual(Vector2.one, root.anchorMax);
            Assert.AreEqual(Vector2.one * .5f, root.pivot);
            Assert.AreEqual(Vector2.zero, root.sizeDelta);
            Assert.AreEqual("Assets/Art/TitleBackground/Bubbles/Bubble_1.png",
                AssetDatabase.GetAssetPath(visual.FindProperty("_bubbleSprite").objectReferenceValue));
            var settings = visual.FindProperty("_settings");
            // 両シーンを同じ基準値で検証し、片側だけの調整や色の差も検出する。
            void Check(string field, float expected) =>
                Assert.AreEqual(expected, settings.FindPropertyRelative(field).floatValue, .00001f, field);
            void CheckColor(string field, Color expected)
            {
                Color actual = settings.FindPropertyRelative(field).colorValue;
                for (int i = 0; i < 4; i++)
                    Assert.AreEqual(expected[i], actual[i], .00001f, $"{field}[{i}]");
            }
            Check("ringStartDiameter", 12f);
            Check("ringEndDiameter", 72f);
            Check("ringDuration", .25f);
            CheckColor("ringColor", new Color(195f / 255, 242f / 255, 1, .7f));
            Assert.AreEqual(2, settings.FindPropertyRelative("bubbleCountMin").intValue);
            Assert.AreEqual(4, settings.FindPropertyRelative("bubbleCountMax").intValue);
            Assert.AreEqual(new Vector2(4, 10), settings.FindPropertyRelative("bubbleSizeRange").vector2Value);
            Assert.AreEqual(new Vector2(.3f, .45f), settings.FindPropertyRelative("bubbleLifetimeRange").vector2Value);
            Assert.AreEqual(new Vector2(20, 40), settings.FindPropertyRelative("bubbleRiseRange").vector2Value);
            Assert.AreEqual(new Vector2(6, 20), settings.FindPropertyRelative("bubbleSpreadRange").vector2Value);
            Check("bubbleOpacity", .8f);
            Check("highlightSize", 8f);
            Check("highlightDuration", .08f);
            CheckColor("highlightColor", new Color(225f / 255, 250f / 255, 1, .8f));

            if (title)
            {
                var display = (Canvas)input.FindProperty("_titleDisplay").objectReferenceValue;
                Assert.AreEqual(RenderMode.ScreenSpaceCamera, canvas.renderMode);
                Assert.IsNotNull(canvas.worldCamera);
                Assert.AreEqual(display.worldCamera, canvas.worldCamera);
                Assert.AreEqual(25, canvas.sortingOrder);
                Assert.AreEqual(display.sortingLayerID, canvas.sortingLayerID);
                Assert.Greater(canvas.sortingOrder, display.sortingOrder);
                foreach (string name in new[] { "TitleLogo", "StartButton", "QuitButton" })
                    Assert.AreEqual(display, display.transform.Find(name).GetComponentInParent<Canvas>(true), name);

                // 巨大泡破裂の固有演出は引き続き最優先にする。
                var burst = scene.GetRootGameObjects()
                    .SelectMany(go => go.GetComponentsInChildren<ParticleSystemRenderer>(true))
                    .Single(r => r.name == "GiantBabbleBurstVfx");
                Assert.AreEqual(burst.sortingLayerID, canvas.sortingLayerID);
                Assert.Less(canvas.sortingOrder, burst.sortingOrder);
                Assert.IsNull(canvas.GetComponent<GraphicRaycaster>());
                Assert.AreEqual(display.GetComponent<CanvasScaler>().referenceResolution,
                    canvas.GetComponent<CanvasScaler>().referenceResolution);
                Assert.IsInstanceOf<TitleBubblePopController>(input.FindProperty("_bubblePopController").objectReferenceValue);
            }
            else
            {
                // 通常UI全体と遷移・遮断用UIの間に置く。既存UI同士の順序には依存しない。
                Assert.IsNull(root.GetComponent<Canvas>());
                foreach (string name in new[] { "RetryButton", "BackToTitleButton" })
                    Assert.Less(canvas.transform.Find(name).GetSiblingIndex(), root.GetSiblingIndex(), name);
                foreach (string name in new[] { "ResultTransitionOverlay", "InputBlocker" })
                    Assert.Greater(canvas.transform.Find(name).GetSiblingIndex(), root.GetSiblingIndex(), name);
                Assert.AreEqual(RenderMode.ScreenSpaceOverlay, canvas.renderMode);
                Assert.AreEqual("ResultManager", input.FindProperty("_resultManager").objectReferenceValue.GetType().Name);
                Assert.IsTrue(canvas.GetComponent<GraphicRaycaster>().enabled);
                foreach (string panelName in new[] { "RankingPanel", "SurvivalTimePanel" })
                {
                    var panel = canvas.transform.Find(panelName);
                    Assert.IsNotNull(panel, panelName);
                    Assert.Less(panel.GetSiblingIndex(), root.GetSiblingIndex(), panelName);
                    var graphics = panel.GetComponentsInChildren<Graphic>(true);
                    Assert.GreaterOrEqual(graphics.Length, 2, panelName);
                    foreach (var graphic in graphics)
                        Assert.IsFalse(graphic.raycastTarget, graphic.name);
                }
                foreach (string name in new[] { "RetryButton", "BackToTitleButton", "InputBlocker" })
                    Assert.IsTrue(canvas.transform.Find(name).GetComponent<Graphic>().raycastTarget, name);
            }
        }
        finally { EditorSceneManager.ClosePreviewScene(scene); }
    }

    [Test]
    public void Settings_RejectInvalidNumbersCountsAndRanges()
    {
        var type = Type.GetType("UnderwaterClickSettings, Assembly-CSharp", true);
        void Reject(string field, object value)
        {
            var settings = Activator.CreateInstance(type);
            bool Valid() => (bool)type.GetMethod("IsValid").Invoke(settings, null);
            Assert.IsTrue(Valid());
            type.GetField(field).SetValue(settings, value);
            Assert.IsFalse(Valid(), field);
        }
        Reject("ringDuration", 0f);
        Reject("highlightDuration", float.NaN);
        Reject("bubbleOpacity", float.PositiveInfinity);
        Reject("ringEndDiameter", 5f);
        Reject("bubbleCountMax", 5);
        Reject("bubbleCountMin", -1);
        Reject("bubbleLifetimeRange", new Vector2(.4f, .1f));
        Reject("bubbleSizeRange", new Vector2(0, 1));
    }
}
