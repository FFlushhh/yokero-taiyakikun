/*
 * LargeEnemyConfigurationTests.cs
 *
 * 【テスト対象】
 * EnemySpawner / Assets/Scenes/MainScene.unity
 *
 * 【目的】
 * 初期値と保存済みの設定の片方だけが旧仕様に戻ることを防ぐ。
 *
 * 【主なテスト内容】
 * - 新規コンポーネントの開始時刻
 * - 本番シーンの開始時刻、間隔、生成先と追跡対象
 *
 * 【テスト方式】
 * 保存済みシーンはプレビューとして開き、編集状態を維持する。
 */
using System;
using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

public sealed class LargeEnemyConfigurationTests
{
    [Test]
    public void NewSpawner_DefaultsTo46Seconds()
    {
        var host = new GameObject(nameof(LargeEnemyConfigurationTests));
        try
        {
            host.SetActive(false);
            var component = host.AddComponent(Type.GetType("EnemySpawner, Assembly-CSharp", true));
            using var settings = new SerializedObject(component);
            Assert.That(settings.FindProperty("largeStartTime").floatValue, Is.EqualTo(46f));
        }
        finally
        {
            UnityEngine.Object.DestroyImmediate(host);
        }
    }

    [Test]
    public void MainScene_Uses46SecondsAndLiveReferences()
    {
        var scene = EditorSceneManager.OpenPreviewScene("Assets/Scenes/MainScene.unity");
        try
        {
            var components = scene.GetRootGameObjects()
                .SelectMany(root => root.GetComponentsInChildren<MonoBehaviour>(true))
                .Where(component => component != null).ToArray();
            var spawner = components.Single(component => component.GetType().Name == "EnemySpawner");
            var manager = components.Single(component => component.GetType().Name == "GameManager");
            Assert.That(spawner.enabled && spawner.gameObject.activeInHierarchy, Is.True);
            Assert.That(manager.enabled && manager.gameObject.activeInHierarchy, Is.True);
            using var settings = new SerializedObject(spawner);
            using var game = new SerializedObject(manager);
            Assert.That(game.FindProperty("debugStartTime").floatValue, Is.Zero);
            Assert.That(settings.FindProperty("largeStartTime").floatValue, Is.EqualTo(46f));
            Assert.That(settings.FindProperty("largeSpawnInterval").floatValue, Is.EqualTo(5f));

            Assert.That(settings.FindProperty("largeBaseSpeed").floatValue, Is.EqualTo(9f));
            var normal = settings.FindProperty("enemyPrefab").objectReferenceValue as GameObject;
            Assert.That(AssetDatabase.GetAssetPath(normal), Is.EqualTo("Assets/Prefabs/Enemy.prefab"));
            Assert.That(normal.activeSelf, Is.True);
            Assert.That(normal.GetComponent("EnemyController"), Is.Not.Null);

            var bluefish = settings.FindProperty("bluefishPrefab").objectReferenceValue as GameObject;
            Assert.That(AssetDatabase.GetAssetPath(bluefish), Is.EqualTo("Assets/Prefabs/Bluefish.prefab"));
            Assert.That(settings.FindProperty("bluefishSpawnInterval").floatValue, Is.EqualTo(0.6f));

            var prefab = settings.FindProperty("largeEnemyPrefab").objectReferenceValue as GameObject;
            Assert.That(AssetDatabase.GetAssetPath(prefab),
                Is.EqualTo("Assets/Prefabs/LargeEnemyReverse.prefab"));
            Assert.That(prefab.activeSelf, Is.True);
            Assert.That(prefab.GetComponent("EnemyController"), Is.Not.Null);
            var player = settings.FindProperty("player").objectReferenceValue as Transform;
            Assert.That(player != null && player.gameObject.scene == scene, Is.True);
            Assert.That(player.GetComponent("PlayerController"), Is.Not.Null);
        }
        finally
        {
            EditorSceneManager.ClosePreviewScene(scene);
        }
    }
}
