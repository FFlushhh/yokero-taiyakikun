/*
 * NormalBubblePopEffectTests.cs
 *
 * 【テスト対象】TitleBubblePopControllerとTitleBubbleSecretTriggerの連携
 * 【目的】可視円と余白の優先度、移動・拡縮、入力ロック、命中位置・サイズ・寿命、連続入力、上限、参照の消失、無効化と復帰を検証する。
 * 【テスト方式】Play Mode。入力判定後の処理を同期的に呼び、粒子だけを明示的に進める。
 * 実入力とUIの優先順位はTitleBubblePopControllerTests、見え方・聴感は手動で確認する。
 */

using System.Collections;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

public sealed class NormalBubblePopEffectTests
{
    private GameObject _root;
    private Camera _camera;
    private RenderTexture _viewport;
    private ParticleSystem _source;
    private ParticleSystem _effect;
    private TitleBubblePopController _controller;
    private TitleBubbleSecretTrigger _trigger;
    private TitleTestFakeSecretEffect _secret;
    private Random.State _randomState;
    private int _events;
    private Vector3 _lastPosition;

    [SetUp]
    public void SetUp()
    {
        _randomState = Random.state;
        _events = 0;
        _lastPosition = Vector3.zero;
        _root = new GameObject("NormalBubbleTest");
        _camera = Child("Camera").AddComponent<Camera>();
        _camera.enabled = false;
        _camera.orthographic = true;
        _camera.orthographicSize = 5f;
        _camera.transform.position = new Vector3(0f, 0f, -10f);
        SetViewport(1000);

        _source = MakeSystem("Source", 20f);
        _source.Play(false);
        _effect = MakeSystem("Effect", 4f / 30f);
        _effect.transform.position = new Vector3(3f, 2f, 0f);
        _secret = Child("Secret").AddComponent<TitleTestFakeSecretEffect>();

        var interaction = Child("Interaction");
        interaction.SetActive(false);
        _controller = interaction.AddComponent<TitleBubblePopController>();
        _trigger = interaction.AddComponent<TitleBubbleSecretTrigger>();
        TitlePlayTestUtil.SetField(_controller, "_targetCamera", _camera);
        TitlePlayTestUtil.SetField(_controller, "_bubbleSystems", new[] { _source });
        TitlePlayTestUtil.SetField(_controller, "_popEffect", _effect);
        TitlePlayTestUtil.SetField(_trigger, "_popController", _controller);
        TitlePlayTestUtil.SetEffectEntries(_trigger, (_secret, 1f));
        _controller.BubblePopped += position =>
        {
            _events++;
            _lastPosition = position;
        };
    }

    private void SetViewport(int height)
    {
        // 無効なカメラで座標変換だけを行う。Gameビューの寸法や丸めに依存させない。
        ReleaseViewport();
        _viewport = new RenderTexture(height, height, 0);
        _camera.targetTexture = _viewport;
        _camera.rect = new Rect(0f, 0f, 1f, 1f);
        _camera.aspect = 1f;
        Assert.AreEqual(height, _camera.pixelHeight, "カメラの描画高さ");
        Assert.AreEqual(height, _camera.pixelWidth, "カメラの描画幅");
        Vector2 center = _camera.WorldToScreenPoint(Vector3.zero);
        Vector2 right = _camera.WorldToScreenPoint(Vector3.right);
        Assert.AreEqual(height / 10f, Vector2.Distance(center, right), 0.01f,
            "1ワールド単位の投影幅");
    }

    private void ReleaseViewport()
    {
        if (_viewport == null) return;
        if (_camera != null) _camera.targetTexture = null;
        _viewport.Release();
        Object.Destroy(_viewport);
        _viewport = null;
    }

    [UnityTearDown]
    public IEnumerator TearDown()
    {
        ReleaseViewport();
        if (_root != null)
        {
            _root.SetActive(false);
            Object.Destroy(_root);
        }
        yield return null;
        Random.state = _randomState;
    }

    private GameObject Child(string name)
    {
        var child = new GameObject(name);
        child.transform.SetParent(_root.transform, false);
        return child;
    }

    private ParticleSystem MakeSystem(string name, float lifetime)
    {
        var system = Child(name).AddComponent<ParticleSystem>();
        system.Stop(false, ParticleSystemStopBehavior.StopEmittingAndClear);
        var main = system.main;
        main.playOnAwake = false;
        main.loop = true;
        main.startLifetime = lifetime;
        main.startSpeed = 0f;
        main.maxParticles = 16;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.cullingMode = ParticleSystemCullingMode.AlwaysSimulate;
        var emission = system.emission;
        emission.enabled = false;
        var shape = system.shape;
        shape.enabled = false;
        return system;
    }

    private void Activate()
    {
        _controller.gameObject.SetActive(true);
        Assert.IsTrue(_controller.isActiveAndEnabled);
    }

    private void Emit(Vector3 position, float diameter = 0.4f)
    {
        _source.Emit(new ParticleSystem.EmitParams
        {
            position = position,
            startSize = diameter,
            velocity = Vector3.zero,
            applyShapeToPosition = false
        }, 1);
    }

    private void Click(Vector3 world, float offsetPixels = 0f)
    {
        Vector2 point = _camera.WorldToScreenPoint(world);
        TitlePlayTestUtil.Call(_controller, "TryPopBubble", point + Vector2.right * offsetPixels);
    }

    private ParticleSystem.Particle OnlyEffect()
    {
        var particles = new ParticleSystem.Particle[2];
        Assert.AreEqual(1, _effect.GetParticles(particles));
        return particles[0];
    }

    private void PopAtOrigin()
    {
        Emit(Vector3.zero);
        Click(Vector3.zero);
        // 削除だけを確定する。短い演出の時間や実際のフレームレートには依存しない。
        _source.Simulate(0.001f, false, false, false);
        Assert.AreEqual(0, _source.particleCount);
        _source.Play(false);
    }

    [Test]
    public void OffsetClick_EmitsOneStationaryEffectAtBubbleCenter_BeforeNotification()
    {
        Activate();
        Vector3 center = new Vector3(1.2f, -0.8f, 0f);
        int countAtNotification = -1;
        _controller.BubblePopped += _ => countAtNotification = _effect.particleCount;
        Emit(center);
        Click(center, 8f);
        Assert.AreEqual(1, _events);
        Assert.AreEqual(1, countAtNotification);
        Assert.AreEqual(1, _trigger.PopCount);
        Assert.Less(Vector3.Distance(center, _lastPosition), 0.0001f);
        var particle = OnlyEffect();
        Assert.Less(Vector3.Distance(center, particle.position), 0.0001f);
        Assert.AreEqual(Vector3.zero, particle.velocity);
        Assert.AreEqual(4f / 30f, particle.startLifetime, 0.00001f);
    }

    [TestCase(0.15f, 540)]
    [TestCase(0.15f, 720)]
    [TestCase(0.30f, 1080)]
    [TestCase(0.50f, 1440)]
    public void EffectWidth_TracksCurrentDiameterWithoutPixelFloor(float size, int height)
    {
        SetViewport(height);
        // 命中補助を意図的に大きくしても、絵の大きさは変化しない。
        TitlePlayTestUtil.SetField(_controller, "_minimumHitRadiusPixels", 80f);
        Activate();
        Emit(Vector3.zero, size);
        Click(Vector3.zero);
        float bubble = size * 0.875f * height / 10f;
        float sheet = OnlyEffect().startSize * height / 10f;
        Assert.AreEqual(1.05f, sheet * 22f / 32f / bubble, 0.001f);
        Assert.AreEqual(1.3841f, sheet * 29f / 32f / bubble, 0.001f);
    }

    [TestCase(ParticleSystemSimulationSpace.Local)]
    [TestCase(ParticleSystemSimulationSpace.Custom)]
    public void TransformedSource_EmitsAtWorldCenter_WithScaledSize(ParticleSystemSimulationSpace space)
    {
        _source.Stop(false, ParticleSystemStopBehavior.StopEmittingAndClear);
        _source.transform.localScale = Vector3.one * 2f;
        _source.transform.position = Vector3.right;
        var custom = Child("Custom").transform;
        custom.position = Vector3.down;
        var main = _source.main;
        main.scalingMode = ParticleSystemScalingMode.Local;
        main.customSimulationSpace = custom;
        main.simulationSpace = space;
        _source.Play(false);
        Activate();
        var local = new Vector3(0.5f, 0.25f, 0f);
        var parent = space == ParticleSystemSimulationSpace.Local ? _source.transform : custom;
        var world = parent.TransformPoint(local);
        Emit(local, 0.2f);
        Click(world);
        var particle = OnlyEffect();
        Assert.Less(Vector3.Distance(world, particle.position), 0.0001f);
        Assert.AreEqual(0.3675f, particle.startSize * 22f / 32f, 0.001f);
    }

    [Test]
    public void MinimumHitRadius_RejectsOutside_AcceptsBoundary()
    {
        Activate();
        Emit(Vector3.zero, 0.15f);
        Click(Vector3.zero, 12.25f);
        Assert.AreEqual(0, _events);
        Assert.AreEqual(0, _effect.particleCount);
        Click(Vector3.zero, 12f);
        Assert.AreEqual(1, _events);
        Assert.AreEqual(1, _effect.particleCount);
    }

    [Test]
    public void Overlap_UsesWinningBubbleSize_AndLeavesOtherBubbleAvailable()
    {
        Activate();
        // 両方の可視円内。半径で正規化すると大泡が勝つ配置で、小泡を選ぶ。
        Emit(new Vector3(0.08f, 0f, 0f), 0.5f);
        Emit(new Vector3(0.06f, 0f, 0f), 0.15f);
        Click(Vector3.zero);
        Assert.AreEqual(0.1378125f, OnlyEffect().startSize * 22f / 32f, 0.001f);
        Assert.AreEqual(0.06f, _lastPosition.x, 0.001f);
        _source.Simulate(0.001f, false, false, false);
        Assert.AreEqual(1, _source.particleCount);
        Click(Vector3.zero);
        Assert.AreEqual(2, _events);
        Assert.AreEqual(2, _effect.particleCount);
    }

    [TestCase(540, 13.3125f)]
    [TestCase(720, 17.75f)]
    [TestCase(1080, 26.625f)]
    [TestCase(1440, 35.5f)]
    public void Padding_ScalesWithViewportHeight(int height, float limit)
    {
        SetViewport(height);
        Activate();
        Emit(Vector3.zero, 0.5f);
        Click(Vector3.zero, limit + 0.2f);
        Assert.AreEqual(0, _events);
        Click(Vector3.zero, limit - 0.2f);
        Assert.AreEqual(1, _events,
            $"内側で不成立 height={_camera.pixelHeight}, offset={limit - 0.2f}, " +
            $"source={_source.particleCount}, focus={Application.isFocused}");
        Assert.AreEqual(1, _effect.particleCount);
    }

    [TestCase(0f)]
    [TestCase(45f)]
    [TestCase(90f)]
    [TestCase(180f)]
    [TestCase(270f)]
    public void Outline_AcceptsCardinalAndDiagonalClicks(float angle)
    {
        Activate();
        Emit(Vector3.zero, 0.5f);
        Vector2 center = _camera.WorldToScreenPoint(Vector3.zero);
        Vector2 direction = Quaternion.Euler(0f, 0f, angle) * Vector3.right;
        // 半径21.875pxの可視円より外側。旧判定の22.5pxも超える。
        TitlePlayTestUtil.Call(_controller, "TryPopBubble", center + direction * 23f);
        Assert.AreEqual(1, _events);
        Assert.AreEqual(1, _trigger.PopCount);
    }

    [TestCase(true)]
    [TestCase(false)]
    public void Overlap_VisibleBeatsCloserPaddingAcrossSystems(bool smallFirst)
    {
        var other = MakeSystem("Other", 20f);
        other.Play(false);
        TitlePlayTestUtil.SetField(_controller, "_bubbleSystems",
            smallFirst ? new[] { _source, other } : new[] { other, _source });
        Activate();
        Emit(Vector3.right * 0.09f, 0.15f);
        other.Emit(new ParticleSystem.EmitParams
        {
            position = Vector3.left * 0.15f,
            startSize = 0.5f,
            velocity = Vector3.zero
        }, 1);
        Click(Vector3.zero);
        Assert.AreEqual(-0.15f, OnlyEffect().position.x, 0.001f);
        Assert.AreEqual(1, _source.particleCount);
        Assert.AreEqual(1, _events);
    }

    [Test]
    public void EqualDistance_UsesFirstSystem()
    {
        var other = MakeSystem("Other", 20f);
        other.Play(false);
        TitlePlayTestUtil.SetField(_controller, "_bubbleSystems", new[] { _source, other });
        Activate();
        Emit(Vector3.zero, 0.3f);
        other.Emit(new ParticleSystem.EmitParams { position = Vector3.zero, startSize = 0.5f }, 1);
        Click(Vector3.zero);
        Assert.AreEqual(0.275625f, OnlyEffect().startSize * 22f / 32f, 0.001f);
        Assert.AreEqual(1, other.particleCount);
    }

    [TestCase(30)]
    [TestCase(60)]
    [TestCase(120)]
    public void MovingAndGrowing_UsesCurrentPositionAndSize(int stepsPerSecond)
    {
        Activate();
        var growth = _source.sizeOverLifetime;
        growth.enabled = true;
        growth.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 0.25f, 1f, 1f));
        _source.Emit(new ParticleSystem.EmitParams
        {
            position = Vector3.zero,
            velocity = Vector3.right,
            startSize = 0.8f,
            startLifetime = 2f
        }, 1);
        // 同じ1秒間を異なる刻みで進め、実際の描画fpsには依存させない。
        for (int i = 0; i < stepsPerSecond; i++)
        {
            _source.Simulate(1f / stepsPerSecond, false, false, false);
        }

        var buffer = new ParticleSystem.Particle[1];
        Assert.AreEqual(1, _source.GetParticles(buffer));
        var current = buffer[0];
        float size = current.GetCurrentSize(_source);
        Assert.AreEqual(0.5f, size, 0.01f);
        Assert.AreEqual(1f, current.position.x, 0.01f);
        Click(Vector3.zero);
        Click(current.position, 30f);
        Assert.AreEqual(0, _events);
        Click(current.position, 21f);
        var pop = OnlyEffect();
        Assert.Less(Vector3.Distance(current.position, pop.position), 0.0001f);
        Assert.AreEqual(size * 0.875f * 1.05f, pop.startSize * 22f / 32f, 0.001f);
    }

    [Test]
    public void BlockedOrDisabled_IgnoresClick_ThenConsumesOnce()
    {
        Activate();
        Emit(Vector3.zero);
        _controller.IsTransitionInputBlocked = true;
        Click(Vector3.zero);
        _controller.enabled = false;
        _controller.IsTransitionInputBlocked = false;
        Click(Vector3.zero);
        Assert.AreEqual(0, _events);
        Assert.AreEqual(0, _trigger.PopCount);
        Assert.AreEqual(0, _effect.particleCount);
        Assert.AreEqual(1, _source.particleCount);
        _controller.enabled = true;
        Click(Vector3.zero);
        Click(Vector3.zero);
        Assert.AreEqual(1, _events);
        Assert.AreEqual(1, _trigger.PopCount);
        Assert.AreEqual(1, _effect.particleCount);
    }

    [Test]
    public void InvalidClickAndInactiveSource_DoNotConsumeBubble()
    {
        Activate();
        Emit(Vector3.zero);
        Click(Vector3.zero, float.NaN);
        _source.gameObject.SetActive(false);
        Click(Vector3.zero);
        Assert.AreEqual(0, _events);
        Assert.AreEqual(0, _effect.particleCount);
    }

    [UnityTest]
    public IEnumerator DestroyedSource_OtherSystemRemainsClickable()
    {
        var removed = MakeSystem("Removed", 20f);
        TitlePlayTestUtil.SetField(_controller, "_bubbleSystems", new[] { removed, _source });
        Activate();
        Object.Destroy(removed.gameObject);
        yield return null;
        Assert.IsTrue(removed == null);
        PopAtOrigin();
        Assert.AreEqual(1, _events);
        Assert.AreEqual(1, _effect.particleCount);
    }

    [Test]
    public void Afterimage_IsNotClickable_AndExpiresWithoutFurtherInput()
    {
        Activate();
        PopAtOrigin();
        Click(Vector3.zero);
        Assert.AreEqual(1, _events);
        Assert.AreEqual(1, _effect.particleCount);
        _effect.Simulate(0.07f, false, false, false);
        Assert.AreEqual(1, _effect.particleCount);
        _effect.Simulate(0.09f, false, false, false);
        Assert.AreEqual(0, _effect.particleCount);
        PopAtOrigin();
        Assert.AreEqual(1, _effect.particleCount);
        Assert.AreEqual(2, _events);
    }

    [Test]
    public void FullEffectPool_PreservesNotifications_SecretLockAndRecovery()
    {
        Activate();
        for (int i = 0; i < 9; i++) PopAtOrigin();
        Assert.AreEqual(9, _trigger.PopCount);
        Assert.AreEqual(0, _secret.StartCount);
        PopAtOrigin();
        Assert.AreEqual(1, _secret.StartCount);
        Assert.AreEqual(10, _effect.particleCount);
        Assert.IsTrue(_trigger.IsEffectRunning);
        for (int i = 0; i < 7; i++) PopAtOrigin();
        Assert.AreEqual(16, _effect.particleCount);
        Assert.AreEqual(17, _events);
        Assert.AreEqual(0, _trigger.PopCount);
        _secret.Complete();
        PopAtOrigin();
        Assert.AreEqual(1, _trigger.PopCount);
        Assert.AreEqual(18, _events);
        Assert.AreEqual(16, _effect.particleCount);
        _effect.Simulate(0.2f, false, false, false);
        PopAtOrigin();
        Assert.AreEqual(1, _effect.particleCount);
        Assert.AreEqual(19, _events);
    }

    [Test]
    public void Disable_ClearsEffect_ReenableRestartsWithoutDuplicateNotification()
    {
        Activate();
        PopAtOrigin();
        _controller.enabled = false;
        Assert.AreEqual(0, _effect.particleCount);
        _controller.enabled = true;
        PopAtOrigin();
        Assert.AreEqual(1, _effect.particleCount);
        Assert.AreEqual(2, _events);
    }

    [Test]
    public void MissingEffect_DoesNotBlockPop()
    {
        TitlePlayTestUtil.SetField(_controller, "_popEffect", null);
        Activate();
        PopAtOrigin();
        Assert.AreEqual(1, _events);
        Assert.AreEqual(1, _trigger.PopCount);
    }

    [Test]
    public void InactiveEffect_IsSkipped_AndRecoversWhenActive()
    {
        _effect.gameObject.SetActive(false);
        Activate();
        PopAtOrigin();
        _effect.gameObject.SetActive(true);
        Assert.AreEqual(0, _effect.particleCount);
        PopAtOrigin();
        Assert.AreEqual(1, _effect.particleCount);
        Assert.AreEqual(2, _events);
    }

    [Test]
    public void MiswiredEffect_DoesNotEmitIntoOrStopSource()
    {
        TitlePlayTestUtil.SetField(_controller, "_popEffect", _source);
        LogAssert.Expect(LogType.Warning, "通常泡と破裂演出には別のParticle Systemが必要です。");
        Activate();
        PopAtOrigin();
        Emit(Vector3.right);
        _controller.enabled = false;
        Assert.AreEqual(1, _source.particleCount);
        Assert.AreEqual(1, _events);
    }

    [Test]
    public void ReducedMotion_StaysOnFirstFrame_WithShorterLifetimeAndFade()
    {
        TitlePlayTestUtil.SetField(_controller, "_reducePopMotion", true);
        var sheet = _effect.textureSheetAnimation;
        sheet.enabled = true;
        sheet.numTilesX = 4;
        sheet.frameOverTime = new ParticleSystem.MinMaxCurve(1f);
        Activate();
        PopAtOrigin();
        Assert.AreEqual(1f / 12f, OnlyEffect().startLifetime, 0.00001f);
        Assert.AreEqual(0f, sheet.frameOverTime.Evaluate(0.9f));
        Assert.IsTrue(_effect.colorOverLifetime.enabled);
    }

    [UnityTest]
    public IEnumerator DestroyedEffect_DoesNotBlockNextPop()
    {
        Activate();
        PopAtOrigin();
        Object.Destroy(_effect.gameObject);
        yield return null;
        Assert.IsTrue(_effect == null);
        PopAtOrigin();
        Assert.AreEqual(2, _events);
        Assert.AreEqual(2, _trigger.PopCount);
    }

    [UnityTest]
    public IEnumerator DestroyedCamera_IgnoresClickWithoutConsumingSource()
    {
        Activate();
        Object.Destroy(_camera.gameObject);
        yield return null;
        Emit(Vector3.zero);
        TitlePlayTestUtil.Call(_controller, "TryPopBubble", Vector2.zero);
        Assert.AreEqual(0, _events);
        Assert.AreEqual(0, _effect.particleCount);
        Assert.AreEqual(1, _source.particleCount);
    }
}
