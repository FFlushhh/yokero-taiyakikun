/*
 * 【テスト対象】泡トランジションの共通設定、タイトル・リザルトのシーン参照
 * 【目的】既存泡素材の参照、前景と遠景の差、演出時間とシーン配線を検証する。
 * 復帰診断の時刻順と欠測判定も検証する。
 * 【テスト方式】Edit Mode / NUnit / 保存済みアセット・シーン
 */
using System;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using Object = UnityEngine.Object;

public sealed class BubbleTransitionConfigurationTests
{
    [TestCase(0d, 0d, 0d, true)]
    [TestCase(1d, 2d, 30d, true)]
    [TestCase(-1d, 2d, 30d, false)]
    [TestCase(2d, 1d, 30d, false)]
    [TestCase(1d, 3d, 2d, false)]
    [TestCase(1d, double.NaN, 3d, false)]
    [TestCase(1d, 2d, double.PositiveInfinity, false)]
    public void Profile_LoadTimestamps_RejectMissingOrReversed(double start, double end, double loaded, bool expected)
    {
        var trace = Type.GetType("BubbleReturnTrace, Assembly-CSharp", true);
        var method = trace.GetMethod("Ordered", BindingFlags.Static | BindingFlags.NonPublic);
        Assert.NotNull(method);
        Assert.AreEqual(expected, method.Invoke(null, new object[] { start, end, loaded }));
    }

    private const string SettingsPath = "Assets/Prefabs/Transitions/BubbleTransitionSettings.asset";
    private const string BubblesPath = "Assets/Art/TitleBackground/Bubbles/";

    private Object _settings;
    private SerializedObject _serialized;

    [SetUp]
    public void SetUp()
    {
        _settings = AssetDatabase.LoadMainAssetAtPath(SettingsPath);
        Assert.That(_settings, Is.Not.Null);
        _serialized = new SerializedObject(_settings);
    }

    [Test]
    public void Defaults_MatchTiming()
    {
        float cover = Seconds("_coverSeconds");
        float reveal = Seconds("_revealSeconds");
        float tail = Seconds("_returnTailSeconds");
        Assert.That(cover, Is.EqualTo(0.45f));
        Assert.That(reveal, Is.EqualTo(0.35f));
        Assert.That(tail, Is.EqualTo(0.10f));
        Assert.That(cover + reveal + tail, Is.EqualTo(0.90f).Within(0.0001f));
        Assert.That(Seconds("_introSeconds"), Is.EqualTo(1.20f));
        Assert.That(Seconds("_introTailSeconds"), Is.InRange(0.01f, 1.19f));
    }

    [Test]
    public void Depths_ReuseTitleTexturesAndKeepDistinctRanges()
    {
        SerializedProperty depths = _serialized.FindProperty("_depths");
        Assert.That(depths.arraySize, Is.EqualTo(3));

        float previousMaxSize = 0f;
        float previousMaxSpeed = 0f;
        for (int i = 0; i < depths.arraySize; i++)
        {
            SerializedProperty depth = depths.GetArrayElementAtIndex(i);
            var texture = (Texture2D)depth.FindPropertyRelative("_texture").objectReferenceValue;
            Assert.That(texture, Is.Not.Null);
            Assert.That(AssetDatabase.GetAssetPath(texture), Is.EqualTo($"{BubblesPath}Bubble_{i + 1}.png"));
            Assert.That(texture.filterMode, Is.EqualTo(FilterMode.Point));
            Assert.That(depth.FindPropertyRelative("_count").intValue, Is.GreaterThan(0));
            Vector2 size = depth.FindPropertyRelative("_size").vector2Value;
            Vector2 speed = depth.FindPropertyRelative("_riseSpeed").vector2Value;
            Vector2 opacity = depth.FindPropertyRelative("_opacity").vector2Value;
            Assert.That(size.x, Is.GreaterThan(previousMaxSize));
            Assert.That(speed.x, Is.GreaterThan(previousMaxSpeed));
            Assert.That(opacity.x, Is.InRange(0f, opacity.y));
            Assert.That(opacity.y, Is.LessThan(1f));
            previousMaxSize = size.y;
            previousMaxSpeed = speed.y;
        }
    }

    [TestCase("ResultScene", "ResultManager")]
    [TestCase("TitleScene", "TitleManager")]
    public void Scenes_UseSharedSettings(string sceneName, string managerName)
    {
        string path = $"Assets/Scenes/{sceneName}.unity";
        Assert.That(SceneUtility.GetBuildIndexByScenePath(path), Is.GreaterThanOrEqualTo(0));
        Scene scene = EditorSceneManager.OpenPreviewScene(path);
        try
        {
            MonoBehaviour manager = scene.GetRootGameObjects()
                .SelectMany(root => root.GetComponentsInChildren<MonoBehaviour>(true))
                .Single(component => component != null && component.GetType().Name == managerName);
            var serialized = new SerializedObject(manager);
            Assert.That(serialized.FindProperty("_bubbleTransitionSettings").objectReferenceValue,
                Is.EqualTo(_settings));

            AssertSingleDiveSound(scene, serialized);

            if (sceneName == "TitleScene")
            {
                var source = (AudioSource)serialized.FindProperty("_bgm").objectReferenceValue;
                Assert.That(source, Is.Not.Null);
                Assert.That(source.playOnAwake, Is.False);
                Assert.That(source.clip, Is.Not.Null);
                string clipPath = AssetDatabase.GetAssetPath(source.clip);
                Assert.That(AssetDatabase.AssetPathToGUID(clipPath), Is.EqualTo("3d81b2e6c00b0434eae8293b3e87556b"));
                var importer = (AudioImporter)AssetImporter.GetAtPath(clipPath);
                Assert.That(importer.loadInBackground, Is.True);
                Assert.That(importer.defaultSampleSettings.preloadAudioData, Is.True);
                Component pop = (Component)serialized.FindProperty("_bubblePop").objectReferenceValue;
                Assert.That(pop, Is.Not.Null);
                Assert.That(pop.gameObject.scene, Is.EqualTo(scene));
                foreach (string field in new[] { "_displayCamera", "_displayCanvas", "_events" })
                {
                    Assert.That(serialized.FindProperty(field).objectReferenceValue, Is.Not.Null, field);
                }
            }
        }
        finally
        {
            EditorSceneManager.ClosePreviewScene(scene);
        }
    }

    private static void AssertSingleDiveSound(Scene scene, SerializedObject manager)
    {
        Assert.That(manager.FindProperty("_startSound"), Is.Null);
        var dive = (Component)manager.FindProperty("_diveTransition").objectReferenceValue;
        Assert.That(dive, Is.Not.Null);
        Assert.That(dive.gameObject.scene, Is.EqualTo(scene));
        using var transition = new SerializedObject(dive);
        var source = (AudioSource)transition.FindProperty("_diveSE").objectReferenceValue;
        Assert.That(source, Is.Not.Null);
        Assert.That(source.clip, Is.Not.Null);
        Assert.That(AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(source.clip)),
            Is.EqualTo("7502278d7e106864d8e6d45330751bdb"));
        Assert.That(source.playOnAwake, Is.False);
        Assert.That(source.loop, Is.False);

        var sources = scene.GetRootGameObjects()
            .SelectMany(root => root.GetComponentsInChildren<AudioSource>(true))
            .Where(audio => audio.clip == source.clip);
        Assert.That(sources, Is.EqualTo(new[] { source }), "潜水音はダイブ演出にだけ設定します。");
    }

    [Test]
    public void CurtainTexture_HasOpaqueCoreAndTransparentMargin()
    {
        var texture = new Texture2D(2, 2);
        try
        {
            // 元のImporterのRead/Write設定を変更せず、元画像のアルファを確認する。
            Assert.That(texture.LoadImage(System.IO.File.ReadAllBytes(BubblesPath + "Bubble_3.png")), Is.True);
            Assert.That(texture.width, Is.EqualTo(128));
            Assert.That(texture.height, Is.EqualTo(128));
            Color32[] pixels = texture.GetPixels32();
            for (int y = 0; y < 128; y++)
            {
                for (int x = 0; x < 128; x++)
                {
                    float dx = Mathf.Max(0f, Mathf.Abs(x - 63.5f) - 0.5f);
                    float dy = Mathf.Max(0f, Mathf.Abs(y - 63.5f) - 0.5f);
                    if (dx * dx + dy * dy <= Mathf.Pow(128f * 0.38f, 2))
                    {
                        Assert.That(pixels[y * 128 + x].a, Is.EqualTo(255));
                    }
                    if (y < 8 || y >= 120)
                    {
                        Assert.That(pixels[y * 128 + x].a, Is.Zero);
                    }
                }
            }
        }
        finally
        {
            Object.DestroyImmediate(texture);
        }
    }

    [Test]
    public void Return_VariesSeedWithoutConsumingGameplayRandom()
    {
        var root = new GameObject("Seeds", typeof(RectTransform));
        var state = UnityEngine.Random.state;
        try
        {
            Type type = Type.GetType("BubbleCurtainEffect, Assembly-CSharp", true);
            const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
            int Create()
            {
                Component effect = root.AddComponent(type);
                type.GetMethod("Initialize", flags).Invoke(effect, new object[] { _settings, true });
                return (int)type.GetProperty("Seed", flags).GetValue(effect);
            }
            int first = Create();
            Assert.That(Create(), Is.Not.EqualTo(first));
            Assert.That(UnityEngine.Random.state, Is.EqualTo(state));
        }
        finally
        {
            UnityEngine.Random.state = state;
            Object.DestroyImmediate(root);
        }
    }

    [TestCase(1920, 1080)]
    [TestCase(1440, 1080)]
    [TestCase(2520, 1080)]
    public void Return_WaterCoversAndBubblesKeepRising(int width, int height)
    {
        var root = new GameObject("Bubble Curtain Test", typeof(RectTransform));
        try
        {
            ((RectTransform)root.transform).sizeDelta = new Vector2(width, height);
            Type type = Type.GetType("BubbleCurtainEffect, Assembly-CSharp", true);
            Component effect = root.AddComponent(type);
            const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
            // 待機中に追跡する個体の位相を固定し、実行順の影響を排除する。
            type.GetProperty("Seed", flags).SetValue(effect, (int?)173);
            type.GetMethod("Initialize", flags).Invoke(effect, new object[] { _settings, true });
            MethodInfo advance = type.GetMethod("Advance", flags);
            float elapsed = 0f;
            float drain = -1f;
            void Step(float delta)
            {
                elapsed += delta;
                if (drain >= 0f)
                {
                    drain += delta;
                }
                advance.Invoke(effect, new object[] { delta, Mathf.Clamp01(elapsed / 0.45f), Mathf.Max(0f, drain) });
            }

            Assert.That(root.transform.Find("ScreenCover"), Is.Null);
            Graphic curtain = root.transform.Find("WaterFlow").GetComponent<Graphic>();
            Graphic[] layers = root.GetComponentsInChildren<Graphic>()
                .Where(g => g.name.StartsWith("Bubbles ")).ToArray();
            using var mesh = new VertexHelper();
            int Count(Graphic layer)
            {
                layer.GetType().GetMethod("OnPopulateMesh", flags, null, new[] { typeof(VertexHelper) }, null)
                    .Invoke(layer, new object[] { mesh });
                return mesh.currentVertCount / 4;
            }

            // 初期発生群の速度帯が重ならず、同じ層の泡も一斉に動かないこと。
            float previousMax = 0f;
            foreach (Graphic depth in layers)
            {
                var data = (Array)depth.GetType().GetField("_bubbles", flags).GetValue(depth);
                FieldInfo speed = data.GetType().GetElementType().GetField("Speed");
                float[] speeds = data.Cast<object>().Select(item => (float)speed.GetValue(item)).ToArray();
                Assert.That(speeds.Min(), Is.GreaterThan(previousMax));
                Assert.That(speeds.Max() - speeds.Min(), Is.GreaterThan(0.05f));
                previousMax = speeds.Max();
            }

            Graphic detail = root.transform.Find("SurfaceDetail").GetComponent<Graphic>();
            Assert.That(detail.raycastTarget, Is.False);
            Assert.That(Count(detail), Is.GreaterThanOrEqualTo(40));
            Assert.That(layers.Sum(Count), Is.EqualTo(1), "入力フレームの先行泡");
            PropertyInfo ready = type.GetProperty("HasCoveredMesh", flags);
            Count(curtain);
            Assert.That(ready.GetValue(effect), Is.False);
            Step(0.02f);
            Assert.That(layers.Sum(Count), Is.EqualTo(1));
            Step(0.045f);
            Assert.That(layers.Sum(Count), Is.EqualTo(2));
            Step(0.30f);
            Assert.That(layers.Sum(Count), Is.InRange(10, 55));
            Step(0.0851f);

            // 様々な循環位相で、水流の不透明な領域が全幅を覆うことを確認。
            for (int i = 0; i <= 150; i++)
            {
                if (i % 15 == 0)
                {
                    Assert.That(Count(curtain), Is.Positive);
                    AssertCovered(mesh, curtain.rectTransform.rect);
                    Assert.That(ready.GetValue(effect), Is.True);
                }
                Step(0.01f);
            }

            Graphic layer = root.transform.Find("Bubbles 1").GetComponent<Graphic>();
            FieldInfo field = layer.GetType().GetField("_bubbles", flags);
            var states = (Array)field.GetValue(layer);
            Type bubble = states.GetType().GetElementType();
            FieldInfo yField = bubble.GetField("Y");
            float Y(int index) => (float)yField.GetValue(states.GetValue(index));
            int visible = Enumerable.Range(0, states.Length).First(i => Y(i) > 0.1f && Y(i) < 0.6f);
            float y = Y(visible);

            object opacity = bubble.GetField("Opacity").GetValue(states.GetValue(visible));
            Step(0.01f);
            Assert.That(Y(visible), Is.GreaterThan(y));
            y = Y(visible);
            int previous = layers.Sum(Count);
            drain = 0f;
            type.GetMethod("StopEmission", flags).Invoke(effect, null);
            Assert.That(layers.Sum(Count), Is.EqualTo(previous));
            Step(0.01f);
            Assert.That(field.GetValue(layer), Is.SameAs(states));
            Assert.That(Y(visible), Is.GreaterThan(y));
            Assert.That(bubble.GetField("Opacity").GetValue(states.GetValue(visible)), Is.EqualTo(opacity));

            for (int i = 0; i < 60; i++)
            {
                int count = layers.Sum(Count);
                Assert.That(count, Is.LessThanOrEqualTo(previous));
                Assert.That(type.GetProperty("IsEmpty", flags).GetValue(effect), Is.EqualTo(count == 0 && drain >= 0.45f));
                previous = count;
                Step(0.01f);
            }
            Assert.That(previous, Is.Zero);
            Assert.That(Count(curtain), Is.Zero);
            Assert.That(Count(detail), Is.Zero);
            Assert.That(ready.GetValue(effect), Is.False);
        }
        finally
        {
            Object.DestroyImmediate(root);
        }
    }

    private static void AssertCovered(VertexHelper mesh, Rect rect)
    {
        UIVertex v = default;
        Assert.That(mesh.currentVertCount, Is.EqualTo(49 * 15));
        for (int col = 0; col <= 48; col++)
        {
            for (int row = 1; row <= 13; row++)
            {
                mesh.PopulateUIVertex(ref v, col * 15 + row);
                Assert.That(v.color.a, Is.EqualTo(255));
                Assert.That(v.position.x, Is.EqualTo(rect.xMin + rect.width * (col / 48f)).Within(0.001f));
                if (row == 1)
                {
                    Assert.That(v.position.y, Is.LessThanOrEqualTo(rect.yMin));
                }
                if (row == 13)
                {
                    Assert.That(v.position.y, Is.GreaterThanOrEqualTo(rect.yMax));
                }
            }
        }
    }

    private float Seconds(string field) => _serialized.FindProperty(field).floatValue;

    [TestCase(0.2f)]
    [TestCase(0.8f)]
    public void Return_WaveStartsAtButtonAndOpensCenterFirst(float origin)
    {
        var root = new GameObject("Water", typeof(RectTransform), typeof(CanvasRenderer));
        try
        {
            const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
            Type type = Type.GetType("BubbleWaterFlowLayer, Assembly-CSharp", true);
            Component water = root.AddComponent(type);
            void Set(float time, float cover, float open) =>
                type.GetMethod("SetFlow", flags).Invoke(water, new object[] { _settings, time, cover, open, origin });
            float Edge(string method, float x) =>
                (float)type.GetMethod(method, flags).Invoke(water, new object[] { x });

            Set(0.2f, 0.2f / 0.45f, 0f);
            Assert.That(Edge("Crest", origin), Is.GreaterThan(Edge("Crest", 1f - origin) + 0.05f));
            Set(0.625f, 1f, 0.5f);
            Assert.That(Edge("Opening", 0.5f), Is.GreaterThan(Mathf.Max(Edge("Opening", 0f), Edge("Opening", 1f))));
            Set(0.8f, 1f, 1f);
            for (int i = 0; i <= 48; i++)
            {
                Assert.That(Edge("Opening", i / 48f), Is.GreaterThan(1f));
            }
        }
        finally
        {
            Object.DestroyImmediate(root);
        }
    }

    [TestCase(0, 30)]
    [TestCase(1, 60)]
    [TestCase(3, 120)]
    [TestCase(10, 60)]
    public void Return_HoldsCoverageAndDrainsOnTime(int hold, int fps)
    {
        var root = new GameObject("Return", typeof(RectTransform));
        try
        {
            ((RectTransform)root.transform).sizeDelta = new Vector2(1920f, 1080f);
            const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
            Type type = Type.GetType("BubbleCurtainEffect, Assembly-CSharp", true);
            Component effect = root.AddComponent(type);
            type.GetProperty("Seed", flags).SetValue(effect, (int?)173);
            type.GetMethod("Initialize", flags).Invoke(effect, new object[] { _settings, true });
            Graphic water = root.transform.Find("WaterFlow").GetComponent<Graphic>();
            MethodInfo draw = water.GetType().GetMethod("OnPopulateMesh", flags, null, new[] { typeof(VertexHelper) }, null);
            using var mesh = new VertexHelper();
            MethodInfo advance = type.GetMethod("Advance", flags);
            float dt = 1f / fps;
            int coverFrames = Mathf.CeilToInt(0.45f * fps);
            for (int i = 1; i <= coverFrames + hold * fps; i++)
            {
                advance.Invoke(effect, new object[] { dt, Mathf.Clamp01(i * dt / 0.45f), 0f });
                if (i >= coverFrames)
                {
                    draw.Invoke(water, new object[] { mesh });
                    AssertCovered(mesh, water.rectTransform.rect);
                }
            }
            type.GetMethod("StopEmission", flags).Invoke(effect, null);
            for (int i = 1; i <= coverFrames; i++)
            {
                advance.Invoke(effect, new object[] { dt, 1f, i * dt });
            }
            Assert.That(type.GetProperty("IsEmpty", flags).GetValue(effect), Is.True);
        }
        finally
        {
            Object.DestroyImmediate(root);
        }
    }

    [TestCase(173, 0.82f)]
    [TestCase(211, 0.18f)]
    [TestCase(517, 0.50f)]
    public void Return_LeadersRiseBeforeCoverWithoutLosingTail(int seed, float origin)
    {
        // 調整済みの録画条件を再現し、元の設定アセットには書き込まない。
        Object settings = Object.Instantiate(_settings);
        var root = new GameObject("Return timing", typeof(RectTransform));
        try
        {
            var copy = new SerializedObject(settings);
            copy.FindProperty("_returnSize").floatValue = 1.2f;
            copy.FindProperty("_emissionScale").floatValue = 1.15f;
            copy.FindProperty("_leadBubbleRatio").floatValue = 0.15f;
            copy.FindProperty("_leadBubbleAdvance").floatValue = 0.065f;
            copy.ApplyModifiedPropertiesWithoutUndo();
            ((RectTransform)root.transform).sizeDelta = new Vector2(1920f, 1080f);
            const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
            Type type = Type.GetType("BubbleCurtainEffect, Assembly-CSharp", true);
            Component effect = root.AddComponent(type);
            type.GetProperty("Seed", flags).SetValue(effect, (int?)seed);
            type.GetMethod("Initialize", flags).Invoke(effect, new object[] { settings, true });
            type.GetMethod("UpdateReturnOrigin", flags).Invoke(effect, new object[] { new Vector2(origin, 0.2f) });
            var advance = type.GetMethod("Advance", flags);
            for (int i = 1; i <= 25; i++)
            {
                advance.Invoke(effect, new object[] { 1f / 60f, i / 27f, 0f });
            }

            int upper = 0;
            int tail = 0;
            for (int layer = 1; layer <= 3; layer++)
            {
                Graphic graphic = root.transform.Find($"Bubbles {layer}").GetComponent<Graphic>();
                var data = (Array)graphic.GetType().GetField("_bubbles", flags).GetValue(graphic);
                Assert.That(data.Length, Is.EqualTo(layer == 3 ? 7 : 25));
                foreach (object state in data)
                {
                    float Read(string name) => (float)state.GetType().GetField(name).GetValue(state);
                    float delay = Read("Delay");
                    if (layer == 1 && delay < 0.10f)
                    {
                        continue;
                    }
                    if (Read("Y") >= 0.65f && Read("Y") <= 1f)
                    {
                        upper++;
                    }
                    if (delay >= 0.34f && delay <= 0.45f)
                    {
                        tail++;
                    }
                    if (layer == 3)
                    {
                        Assert.That(Mathf.Abs(Read("X") - 0.5f), Is.GreaterThanOrEqualTo(0.209f));
                    }
                }
            }
            Assert.That(upper, Is.GreaterThanOrEqualTo(3), "先行泡が水流から離れています。");
            Assert.That(tail, Is.Positive, "後続の泡がありません。");
        }
        finally
        {
            Object.DestroyImmediate(root);
            Object.DestroyImmediate(settings);
        }
    }
}
