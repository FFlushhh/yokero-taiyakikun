// MainScene の接触・開始テストで、シーン解放と入力・成績・時間の復元を共通化する。
#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Users;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using Random = UnityEngine.Random;

public abstract class MainSceneInputFixture
{
    protected const string Score = "V3_LastSurvivalTime";
    private readonly Dictionary<string, float?> _backup = new Dictionary<string, float?>();
    private Random.State _random;
    private float _scale, _captureDelta;
    protected SimulationMode2D _simulation;
    protected readonly InputTestFixture _input = new InputTestFixture();
    private bool _inputReady;
    private int _listenersBeforeLoad;
    protected Mouse _mouse;
    protected Behaviour _manager, _control;
    protected int _loads;
    private object _reason, _pending;
    protected static readonly FieldInfo Reason = StaticField("GameOverReasonContext", "_pendingReason");
    private static readonly FieldInfo Pending = StaticField("GameOverTransition", "_pendingResultEntrance");

    private static FieldInfo StaticField(string type, string name) =>
        Type.GetType(type + ", Assembly-CSharp", true).GetField(name, BindingFlags.Static | BindingFlags.NonPublic);

    [SetUp]
    public void SetUp()
    {
        _random = Random.state;
        _scale = Time.timeScale;
        _captureDelta = Time.captureDeltaTime;
        _simulation = Physics2D.simulationMode;
        _reason = Reason.GetValue(null);
        _pending = Pending.GetValue(null);
        _backup.Clear();
        foreach (string key in new[] { Score, "V3_Rank1", "V3_Rank2", "V3_Rank3", "V3_Rank4", "V3_Rank5" })
            _backup[key] = PlayerPrefs.HasKey(key) ? PlayerPrefs.GetFloat(key) : (float?)null;
        _input.Setup();
        _inputReady = true;
        _mouse = InputSystem.AddDevice<Mouse>();
        _listenersBeforeLoad = InputUser.listenForUnpairedDeviceActivity;
        _loads = 0;
        SceneManager.sceneLoaded += Loaded;
        Time.timeScale = 1f;
    }

    private void Loaded(Scene scene, LoadSceneMode mode)
    {
        if (scene.name == "ResultScene") _loads++;
    }

    [UnityTearDown]
    public IEnumerator TearDown()
    {
        SceneManager.sceneLoaded -= Loaded;
        try
        {
            // PlayerInput.OnDisable が購読を解除するまで仮想入力環境を維持する。
            // テスト本体の例外や遷移途中でも、先にシーン側の処理を終了させる。
            foreach (string name in new[] { "MainScene", "ResultScene" })
            {
                Scene scene = SceneManager.GetSceneByName(name);
                if (!scene.IsValid() || !scene.isLoaded) continue;

                StopSceneActivity(scene);
                if (SceneManager.sceneCount == 1)
                {
                    var cleanup = SceneManager.CreateScene("Cleanup_" + Guid.NewGuid().ToString("N"));
                    SceneManager.SetActiveScene(cleanup);
                }

                var unload = SceneManager.UnloadSceneAsync(scene);
                if (unload != null) yield return unload;
                Assert.That(scene.isLoaded, Is.False, name + " が残っています。");
            }

            // キャンセル済みの非同期処理を完了させ、入力の購読漏れを復元前に検出する。
            yield return null;
            if (_inputReady)
                Assert.That(InputUser.listenForUnpairedDeviceActivity, Is.EqualTo(_listenersBeforeLoad),
                    "PlayerInput の未ペアデバイス監視数が元に戻っていません。");
        }
        finally
        {
            RestoreTestState();
        }
    }

    private static void StopSceneActivity(Scene scene)
    {
        foreach (GameObject root in scene.GetRootGameObjects())
        {
            foreach (var input in root.GetComponentsInChildren<PlayerInput>(true))
                input.enabled = false;

            // シーン解放中にリザルトの遷移オブジェクトが作られるのを防ぐ。
            foreach (var script in root.GetComponentsInChildren<MonoBehaviour>(true))
            {
                if (script && script.GetType().Name == "ResultManager")
                    script.enabled = false;
            }
        }
    }

    private void RestoreTestState()
    {
        try
        {
            Physics2D.simulationMode = _simulation;
            Time.timeScale = _scale;
            Time.captureDeltaTime = _captureDelta;
            Reason.SetValue(null, _reason);
            Pending.SetValue(null, _pending);
            foreach (var pair in _backup)
            {
                if (pair.Value.HasValue) PlayerPrefs.SetFloat(pair.Key, pair.Value.Value);
                else PlayerPrefs.DeleteKey(pair.Key);
            }
            PlayerPrefs.Save();
        }
        finally
        {
            try
            {
                if (_inputReady) _input.TearDown();
            }
            finally
            {
                _inputReady = false;
                _mouse = null;
                Random.state = _random;
            }
        }
    }
}
#endif
