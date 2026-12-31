using System;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

public sealed class GameOverTransitionAudioTests
{
    private const string ScenePath = "Assets/Scenes/MainScene.unity";
    private const BindingFlags Members = BindingFlags.Instance | BindingFlags.NonPublic;

    [Test]
    public void MainScene_SelectsClearSoundFromSixtySeconds()
    {
        Scene scene = SceneManager.GetSceneByPath(ScenePath);
        bool opened = !scene.isLoaded;
        if (opened)
            scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Additive);

        try
        {
            Type managerType = Type.GetType("GameManager, Assembly-CSharp", true);
            Component manager = scene.GetRootGameObjects()
                .SelectMany(root => root.GetComponentsInChildren(managerType, true))
                .Single();
            var transition = (Component)managerType.GetField("_gameOverTransition", Members)
                .GetValue(manager);
            Type type = transition.GetType();
            var source = (AudioSource)type.GetField("_gameOverSE", Members).GetValue(transition);
            var clear = (AudioClip)type.GetField("_gameClearClip", Members).GetValue(transition);
            var duration = (float)type.GetField("_transitionDuration", Members).GetValue(transition);
            MethodInfo select = type.GetMethod("SelectClip", Members);
            AudioClip Select(int centiseconds) =>
                (AudioClip)select.Invoke(transition, new object[] { centiseconds });

            Assert.That(source.clip, Is.Not.Null);
            Assert.That(clear, Is.Not.Null.And.Not.SameAs(source.clip));
            Assert.That(clear.length, Is.GreaterThan(0f).And.LessThanOrEqualTo(duration));
            Assert.That(Select(5999), Is.SameAs(source.clip));
            Assert.That(Select(6000), Is.SameAs(clear));
            Assert.That(Select(6001), Is.SameAs(clear));
        }
        finally
        {
            if (opened)
                EditorSceneManager.CloseScene(scene, true);
        }
    }
}
