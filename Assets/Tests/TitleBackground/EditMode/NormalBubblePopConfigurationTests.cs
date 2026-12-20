/*
 * NormalBubblePopConfigurationTests.cs
 *
 * 【テスト対象】TitleSceneの通常泡、破裂用Particle System、マテリアルと4コマ画像
 * 【目的】判定の初期値、素材の可視幅、参照の混入、描画順・時間設定のずれ、画像の欠落、SE設定の回帰を検出する。
 * 【テスト方式】Edit Mode。保存済みシーンをプレビューとして開き、編集シーンを変更しない。
 */

using System.IO;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

public sealed class NormalBubblePopConfigurationTests
{
    private const string SheetPath = "Assets/Art/TitleBackground/Bubbles/NormalBubblePop.png";
    private Scene _scene;
    private SerializedObject _controller;
    private ParticleSystem _effect;

    [SetUp]
    public void SetUp()
    {
        _scene = EditorSceneManager.OpenPreviewScene("Assets/Scenes/TitleScene.unity");
        _controller = new SerializedObject(Find<TitleBubblePopController>());
        _effect = _controller.FindProperty("_popEffect").objectReferenceValue as ParticleSystem;
        Assert.IsNotNull(_effect, "通常泡の破裂用Particle Systemが未設定です。");
    }

    [TearDown]
    public void TearDown()
    {
        _controller?.Dispose();
        _controller = null;
        if (_scene.IsValid())
        {
            EditorSceneManager.ClosePreviewScene(_scene);
        }
    }

    private T Find<T>() where T : Component
    {
        foreach (GameObject root in _scene.GetRootGameObjects())
        {
            T item = root.GetComponentInChildren<T>(true);
            if (item != null) return item;
        }

        Assert.Fail(typeof(T).Name + "が見つかりません。");
        return null;
    }

    [Test]
    public void HitSettings_UseReferencePaddingAndMinimumRadius()
    {
        Assert.AreEqual(3f, _controller.FindProperty("_hitPaddingAt1080p").floatValue);
        Assert.AreEqual(12f, _controller.FindProperty("_minimumHitRadiusPixels").floatValue);
        var camera = _controller.FindProperty("_targetCamera").objectReferenceValue as Camera;
        Assert.IsNotNull(camera);
        Assert.IsTrue(camera.orthographic);
        var systems = _controller.FindProperty("_bubbleSystems");
        for (int i = 0; i < systems.arraySize; i++)
        {
            var source = (ParticleSystem)systems.GetArrayElementAtIndex(i).objectReferenceValue;
            var renderer = source.GetComponent<ParticleSystemRenderer>();
            Assert.AreEqual(ParticleSystemRenderMode.Billboard, renderer.renderMode);
            Assert.AreEqual(Vector3.zero, renderer.pivot);
            Assert.IsFalse(source.main.startSize3D);
            Assert.AreEqual(0, renderer.sortingOrder);
        }
    }

    [TestCase("Bubble_1.png")]
    [TestCase("Bubble_2.png")]
    [TestCase("Bubble_3.png")]
    public void SourceImage_VisibleBoundsStayCentered(string fileName)
    {
        var copy = new Texture2D(2, 2, TextureFormat.RGBA32, false);
        try
        {
            string path = Path.Combine(Application.dataPath, "Art/TitleBackground/Bubbles", fileName);
            Assert.IsTrue(ImageConversion.LoadImage(copy, File.ReadAllBytes(path)));
            int size = copy.width;
            Assert.AreEqual(size, copy.height);
            Color32[] pixels = copy.GetPixels32();
            int left = size, bottom = size, right = -1, top = -1;
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                if (pixels[y * size + x].a == 0) continue;
                left = Mathf.Min(left, x);
                right = Mathf.Max(right, x);
                bottom = Mathf.Min(bottom, y);
                top = Mathf.Max(top, y);
            }

            int margin = size / 16;
            Assert.AreEqual(margin, left);
            Assert.AreEqual(margin, bottom);
            Assert.AreEqual(size - margin - 1, right);
            Assert.AreEqual(size - margin - 1, top);
        }
        finally
        {
            Object.DestroyImmediate(copy);
        }
    }

    [Test]
    public void PopEffect_IsSeparateFromTargetsAndGiantBurst_AndBehindUi()
    {
        Assert.IsTrue(_effect.gameObject.activeSelf);
        Assert.AreEqual(_scene, _effect.gameObject.scene);
        Assert.AreEqual(Vector3.one, _effect.transform.lossyScale);
        var renderer = _effect.GetComponent<ParticleSystemRenderer>();
        Assert.IsNotNull(renderer);
        Assert.IsTrue(renderer.enabled);
        Assert.AreEqual(ParticleSystemRenderMode.Billboard, renderer.renderMode);
        Assert.AreEqual(5, renderer.sortingOrder);

        var systems = _controller.FindProperty("_bubbleSystems");
        Assert.AreEqual(3, systems.arraySize);
        for (int i = 0; i < systems.arraySize; i++)
        {
            var source = systems.GetArrayElementAtIndex(i).objectReferenceValue as ParticleSystem;
            Assert.IsNotNull(source);
            Assert.AreNotEqual(_effect, source);
            var background = source.GetComponent<ParticleSystemRenderer>();
            Assert.AreEqual(background.sortingLayerID, renderer.sortingLayerID);
            Assert.Less(background.sortingOrder, renderer.sortingOrder);
        }

        using var giant = new SerializedObject(Find<TitleGiantBubbleSecret>());
        Assert.AreNotEqual(_effect, giant.FindProperty("_burstParticles").objectReferenceValue);
        var area = giant.FindProperty("_movementArea").objectReferenceValue as RectTransform;
        Assert.IsNotNull(area);
        var canvas = area.GetComponent<Canvas>();
        Assert.IsNotNull(canvas);
        Assert.AreEqual(canvas.sortingLayerID, renderer.sortingLayerID);
        Assert.Less(renderer.sortingOrder, canvas.sortingOrder);
    }

    [Test]
    public void PopEffect_OnlyEmitsOnDemand_AndExpiresOffscreen()
    {
        var main = _effect.main;
        Assert.IsFalse(main.playOnAwake);
        Assert.IsTrue(main.loop);
        Assert.IsFalse(main.prewarm);
        Assert.AreEqual(16, main.maxParticles);
        Assert.AreEqual(ParticleSystemCullingMode.AlwaysSimulate, main.cullingMode);
        Assert.AreEqual(ParticleSystemSimulationSpace.World, main.simulationSpace);
        Assert.AreEqual(ParticleSystemStopAction.None, main.stopAction);
        Assert.AreEqual(1f, main.simulationSpeed);
        Assert.AreEqual(0f, main.startDelay.constant);
        Assert.AreEqual(ParticleSystemCurveMode.Constant, main.startLifetime.mode);
        Assert.AreEqual(4f / 30f, main.startLifetime.constant, 0.00001f);
        Assert.AreEqual(0f, main.startSpeed.constant);
        Assert.AreEqual(0f, main.gravityModifier.constant);
        Assert.IsFalse(_effect.emission.enabled);
        Assert.IsFalse(_effect.shape.enabled);
        Assert.IsFalse(_effect.noise.enabled);
        Assert.IsFalse(_effect.forceOverLifetime.enabled);
        Assert.IsFalse(_effect.velocityOverLifetime.enabled);
        Assert.IsFalse(_effect.sizeOverLifetime.enabled);
    }

    [Test]
    public void TextureSheet_VisitsAllFourFramesInOrder_Once()
    {
        var sheet = _effect.textureSheetAnimation;
        Assert.IsTrue(sheet.enabled);
        Assert.AreEqual(ParticleSystemAnimationMode.Grid, sheet.mode);
        Assert.AreEqual(ParticleSystemAnimationTimeMode.Lifetime, sheet.timeMode);
        Assert.AreEqual(ParticleSystemAnimationType.WholeSheet, sheet.animation);
        Assert.AreEqual(4, sheet.numTilesX);
        Assert.AreEqual(1, sheet.numTilesY);
        Assert.AreEqual(1, sheet.cycleCount);
        Assert.AreEqual(ParticleSystemCurveMode.Constant, sheet.startFrame.mode);
        Assert.AreEqual(0f, sheet.startFrame.constant);
        Assert.AreEqual(ParticleSystemCurveMode.Curve, sheet.frameOverTime.mode);
        for (int frame = 0; frame < 4; frame++)
        {
            float t = (frame + 0.5f) / 4f;
            Assert.AreEqual(frame, Mathf.FloorToInt(sheet.frameOverTime.Evaluate(t) * 4f));
        }
    }

    [Test]
    public void Material_UsesUncompressedPointFilteredSheet()
    {
        var material = _effect.GetComponent<ParticleSystemRenderer>().sharedMaterial;
        Assert.IsNotNull(material);
        // 頂点カラーのアルファ（減動時のフェード）を扱えるShaderを維持する。
        Assert.AreEqual("Universal Render Pipeline/Particles/Unlit", material.shader.name);
        Assert.AreEqual(0f, material.GetFloat("_FlipbookBlending"));
        var texture = AssetDatabase.LoadAssetAtPath<Texture2D>(SheetPath);
        Assert.IsNotNull(texture);
        Assert.AreEqual(texture, material.GetTexture("_BaseMap"));
        Assert.AreEqual(128, texture.width);
        Assert.AreEqual(32, texture.height);
        Assert.AreEqual(FilterMode.Point, texture.filterMode);
        Assert.AreEqual(1, texture.mipmapCount);
        var importer = (TextureImporter)AssetImporter.GetAtPath(SheetPath);
        Assert.AreEqual(TextureImporterCompression.Uncompressed, importer.textureCompression);
        Assert.IsFalse(importer.isReadable);
    }

    [Test]
    public void Sheet_HasOpenCenter_AndFadingFragments()
    {
        // 元画像は読み取り専用のまま、テスト用の一時テクスチャだけで画素を検査する。
        var copy = new Texture2D(2, 2, TextureFormat.RGBA32, false);
        try
        {
            string file = Path.Combine(Application.dataPath, SheetPath.Substring("Assets/".Length));
            Assert.IsTrue(ImageConversion.LoadImage(copy, File.ReadAllBytes(file)));
            Assert.AreEqual(128, copy.width);
            Assert.AreEqual(32, copy.height);
            Color32[] pixels = copy.GetPixels32();
            int previous = int.MaxValue;
            for (int frame = 0; frame < 4; frame++)
            {
                int visible = 0;
                int left = 32, right = -1;
                for (int y = 0; y < 32; y++)
                for (int x = 0; x < 32; x++)
                {
                    if (pixels[y * 128 + frame * 32 + x].a == 0) continue;
                    visible++;
                    left = Mathf.Min(left, x);
                    right = Mathf.Max(right, x);
                    Assert.IsTrue(x > 0 && x < 31 && y > 0 && y < 31, "隣のコマとの余白");
                    Assert.IsFalse(x >= 12 && x < 20 && y >= 12 && y < 20, "破裂中心");
                    if (frame == 3) Assert.IsTrue(x < 16 && y >= 16, "最後の光は左上");
                }
                if (frame == 0) Assert.AreEqual(22, right - left + 1);
                if (frame == 1) Assert.AreEqual(29, right - left + 1);
                Assert.Greater(visible, 0, "空のコマ " + frame);
                Assert.Less(visible, previous, "破片の面積 " + frame);
                previous = visible;
            }
        }
        finally
        {
            Object.DestroyImmediate(copy);
        }
    }

    [Test]
    public void ReducedMotion_IsOptIn_WithFadePrepared()
    {
        Assert.IsFalse(_controller.FindProperty("_reducePopMotion").boolValue);
        var fade = _effect.colorOverLifetime;
        Assert.IsFalse(fade.enabled);
        Assert.AreEqual(1f, fade.color.Evaluate(0f).a, 0.01f);
        Assert.AreEqual(0f, fade.color.Evaluate(1f).a, 0.01f);
    }

    [Test]
    public void PopSounds_KeepSevenEqualWeightsAndOriginalVolume()
    {
        var group = _controller.FindProperty("_popSoundGroup");
        Assert.AreEqual(0.7f, group.FindPropertyRelative("_volume").floatValue, 0.0001f);
        var entries = group.FindPropertyRelative("_entries");
        Assert.AreEqual(7, entries.arraySize);
        for (int i = 0; i < entries.arraySize; i++)
        {
            var entry = entries.GetArrayElementAtIndex(i);
            Assert.AreEqual(1f, entry.FindPropertyRelative("_weight").floatValue);
            var clip = entry.FindPropertyRelative("_clip").objectReferenceValue;
            Assert.IsNotNull(clip);
            Assert.AreEqual($"BabblePop_{i + 1:00}", clip.name);
        }
    }
}
