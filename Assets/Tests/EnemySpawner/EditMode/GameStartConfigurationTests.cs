/*
 * 【対象】MainScene の GameManager と開始合図の参照
 * 【目的】実シーンの表示時間の意図しない変更や、開始音の自動再生・ループを検出する。
 */
using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

public sealed class GameStartConfigurationTests
{
    [Test]
    public void MainScene_StartSignalUsesDedicatedOneShotAndHalfSecondDisplay()
    {
        var scene = EditorSceneManager.OpenPreviewScene("Assets/Scenes/MainScene.unity");
        try
        {
            var manager = scene.GetRootGameObjects()
                .SelectMany(root => root.GetComponentsInChildren<MonoBehaviour>(true))
                .Single(x => x && x.GetType().Name == "GameManager");
            using var game = new SerializedObject(manager);
            Assert.That(game.FindProperty("readyDuration").floatValue, Is.EqualTo(1f));
            Assert.That(game.FindProperty("startFlashDuration").floatValue, Is.EqualTo(0.5f));
            var text = game.FindProperty("readyText").objectReferenceValue as Component;
            Assert.That(text != null, Is.True);
            Assert.That(text.gameObject.name, Is.EqualTo("ReadyText"));
            var source = game.FindProperty("_startSE").objectReferenceValue as AudioSource;
            Assert.That(source != null && source.enabled && source.gameObject.activeInHierarchy, Is.True);
            Assert.That(source, Is.Not.EqualTo(game.FindProperty("_bgm").objectReferenceValue));
            Assert.That(source.playOnAwake, Is.False);
            Assert.That(source.loop, Is.False);
            Assert.That(source.mute, Is.False);
            Assert.That(source.volume, Is.GreaterThan(0f));
            Assert.That(AssetDatabase.GetAssetPath(source.clip), Is.EqualTo("Assets/AudioSources/8bit_Start.mp3"));
        }
        finally
        {
            EditorSceneManager.ClosePreviewScene(scene);
        }
    }
}
