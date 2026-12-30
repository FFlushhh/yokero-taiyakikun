/*
 * 【テスト対象】ツマグロ・ノコギリザメの原画、インポート設定、Animator
 * 【目的】正式名・参照IDの変更、再スライス、別版混入、固定部の揺れ、意図しない移動キーを検出する。
 */
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;

public sealed class EnemySwimAssetTests
{
    internal const string NormalAssetName = "NormalEnemy_BlacktipReefShark";
    internal const string LargeAssetName = "LargeEnemy_Sawshark";

    [TestCase(NormalAssetName, "18a8389eec43544381847e8e2a8d6d23", "f1b102c2ad485b3192703b5cd5189a11")]
    [TestCase(LargeAssetName, "33dd5db9e8a05b8c8cbe09086b6ef80f", "ca870efc2b54553bbd79f2eb77f43391")]
    public void SwimFolders_PreserveOriginalGuids(string name, string animationGuid, string artGuid)
    {
        Assert.That(AssetDatabase.GUIDToAssetPath(animationGuid), Is.EqualTo($"Assets/Animations/Enemies/{name}"));
        Assert.That(AssetDatabase.GUIDToAssetPath(artGuid), Is.EqualTo($"Assets/Art/Characters/Enemies/{name}"));
    }

    // 同名の別アセットへの置換や再スライスを、改名前の参照情報から検出する。
    [TestCase(NormalAssetName, "599b395969f95439bfbb755fafa47c9c", 6100000000000000000L,
        "0a6bb34da4b05d0e8ab8985cfd111b52", "64b93af63da75090b9413b099a38e463")]
    [TestCase(LargeAssetName, "5db2a769cfa35f2ea46037fadf649beb", 6100000000000000100L,
        "89e63e365c75573a88055f21cbc86191", "36ae80271b5c5a62b0b0a00e7ad0f0b0")]
    public void SwimAssets_PreserveOriginalReferences(string name, string sheetGuid, long firstId,
        string controllerGuid, string clipGuid)
    {
        string path = $"Assets/Animations/Enemies/{name}/{name}";
        var controller = AssetDatabase.LoadAssetAtPath<AnimatorController>(path + ".controller");
        Assert.That(controller, Is.Not.Null);
        Assert.That(controller.name, Is.EqualTo(name));
        Assert.That(AssetDatabase.AssetPathToGUID(path + ".controller"), Is.EqualTo(controllerGuid));
        var clip = controller.layers.Single().stateMachine.defaultState.motion as AnimationClip;
        Assert.That(clip, Is.Not.Null);
        Assert.That(clip.name, Is.EqualTo(name + "_Swim"));
        Assert.That(AssetDatabase.GetAssetPath(clip), Is.EqualTo(path + "_Swim.anim"));
        Assert.That(AssetDatabase.AssetPathToGUID(path + "_Swim.anim"), Is.EqualTo(clipGuid));

        var binding = AnimationUtility.GetObjectReferenceCurveBindings(clip).Single();
        var keys = AnimationUtility.GetObjectReferenceCurve(clip, binding);
        Assert.That(keys.Length, Is.EqualTo(8));
        for (int i = 0; i < keys.Length; i++)
        {
            var sprite = keys[i].value as Sprite;
            Assert.That(sprite, Is.Not.Null, $"{name} frame {i}");
            Assert.That(AssetDatabase.TryGetGUIDAndLocalFileIdentifier(sprite, out string guid, out long fileId), Is.True);
            Assert.That(guid, Is.EqualTo(sheetGuid), sprite.name);
            Assert.That(fileId, Is.EqualTo(firstId + i), sprite.name);
        }
    }

    [Test]
    public void V8_DoesNotRunLegacyColorCorrection()
    {
        Assert.That(TypeCache.GetTypesDerivedFrom<AssetPostprocessor>()
            .Any(type => type.Name == "EnemySwimTextureImport"), Is.False);
    }

    [TestCase(NormalAssetName, 384, 288, 2048, "c894a9d3e4a1d4c149c2fbd877ac7446b7709f70cdc52a4d0de5449c12f32cc5")]
    [TestCase(LargeAssetName, 768, 432, 4096, "fcb142561ee5956fe4b5823f20cfad27493a6ad29db1ac9b1f378e0ea3eaa095")]
    public void Sheet_PreservesApprovedPixels(string name, int w, int h, int max, string digest)
    {
        string path = $"Assets/Art/Characters/Enemies/{name}/{name}_Swim_SpriteSheet.png";
        var importer = (TextureImporter)AssetImporter.GetAtPath(path);
        var settings = new TextureImporterSettings();
        importer.ReadTextureSettings(settings);
        Assert.That(settings.spriteMeshType, Is.EqualTo(SpriteMeshType.FullRect));
        Assert.That(settings.spriteGenerateFallbackPhysicsShape, Is.False);
        Assert.That(importer.textureType, Is.EqualTo(TextureImporterType.Sprite));
        Assert.That(importer.spriteImportMode, Is.EqualTo(SpriteImportMode.Multiple));
        Assert.That(importer.maxTextureSize, Is.EqualTo(max));
        Assert.That(importer.filterMode, Is.EqualTo(FilterMode.Point));
        Assert.That(importer.wrapMode, Is.EqualTo(TextureWrapMode.Clamp));
        Assert.That(importer.npotScale, Is.EqualTo(TextureImporterNPOTScale.None));
        Assert.That(importer.mipmapEnabled || importer.isReadable, Is.False);
        Assert.That(importer.alphaIsTransparency && importer.sRGBTexture, Is.True);
        Assert.That(importer.alphaSource, Is.EqualTo(TextureImporterAlphaSource.FromInput));
        Assert.That(importer.textureCompression, Is.EqualTo(TextureImporterCompression.Uncompressed));
        var imported = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        Assert.That(imported.width, Is.EqualTo(4 * w));
        Assert.That(imported.height, Is.EqualTo(2 * h));
        Assert.That(imported.format, Is.EqualTo(TextureFormat.RGBA32));

        var raw = new Texture2D(2, 2, TextureFormat.RGBA32, false);
        try
        {
            Assert.That(raw.LoadImage(File.ReadAllBytes(path)), Is.True);
            Color32[] pixels = raw.GetPixels32();
            var hashes = new HashSet<string>();
            var first = new Color32[w * h];
            using var sha = SHA256.Create();
            for (int frame = 0; frame < 8; frame++)
            {
                var bytes = new byte[w * h * 4];
                var mask = new bool[w * h];
                int count = 0;
                for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    int index = (h - 1 - y) * w + x;
                    Color32 c = pixels[((2 - frame / 4) * h - 1 - y) * w * 4 + frame % 4 * w + x];
                    if (frame == 0) first[index] = c;
                    bool fixedPart = name == NormalAssetName ? x < 159 : x < 368 && !(x >= 145 && x <= 208 && y >= 272);
                    if (fixedPart && !first[index].Equals(c)) Assert.Fail($"固定部 {frame} {x},{y}");
                    if (c.a > 0)
                    {
                        if (x == 0 || y == 0 || x == w - 1 || y == h - 1) Assert.Fail("外周が欠けています");
                        float dx = Mathf.Abs(x + 0.5f - w / 2) + 0.5f;
                        float dy = Mathf.Abs(y + 0.5f - h / 2) + 0.5f;
                        if (name == LargeAssetName && Mathf.Sqrt(dx * dx + dy * dy) * 6.2f / 1548.8968f > 1.53f)
                            Assert.Fail($"出現余白不足 {frame}");
                    }
                    if (c.a >= 128) { mask[index] = true; count++; }
                    bytes[index * 4] = c.r;
                    bytes[index * 4 + 1] = c.g;
                    bytes[index * 4 + 2] = c.b;
                    bytes[index * 4 + 3] = c.a;
                }
                string hash = BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-", "").ToLowerInvariant();
                if (frame == 0) Assert.That(hash, Is.EqualTo(digest));
                Assert.That(hashes.Add(hash), Is.True, $"重複姿勢 {frame}");
                Assert.That(count, Is.Positive);
                // 外周が透明なことを確認済み。斜め隣接を含めて探索する。
                var queue = new Queue<int>();
                int start = Array.IndexOf(mask, true);
                queue.Enqueue(start);
                mask[start] = false;
                while (queue.Count > 0)
                {
                    int current = queue.Dequeue();
                    count--;
                    for (int dy = -1; dy <= 1; dy++)
                    for (int dx = -1; dx <= 1; dx++)
                    {
                        int next = current + dy * w + dx;
                        if (!mask[next]) continue;
                        mask[next] = false;
                        queue.Enqueue(next);
                    }
                }
                Assert.That(count, Is.Zero, $"分離画素 {frame}");
            }
        }
        finally { UnityEngine.Object.DestroyImmediate(raw); }
    }

    [TestCase(NormalAssetName, 384, 288, 5f / 3f)]
    [TestCase(LargeAssetName, 768, 432, 1.25f)]
    public void Loop_OnlyChangesSprite(string name, int w, int h, float speed)
    {
        var controller = AssetDatabase.LoadAssetAtPath<AnimatorController>(
            $"Assets/Animations/Enemies/{name}/{name}.controller");
        Assert.That(controller.parameters, Is.Empty);
        var machine = controller.layers.Single().stateMachine;
        var state = machine.states.Single().state;
        Assert.That(machine.defaultState, Is.EqualTo(state));
        Assert.That(state.name, Is.EqualTo("Swim"));
        Assert.That(state.transitions, Is.Empty);
        Assert.That(state.speed, Is.EqualTo(speed).Within(1e-6f));
        var clip = (AnimationClip)state.motion;
        Assert.That(clip.length, Is.EqualTo(1f).Within(1e-5f));
        Assert.That(clip.frameRate, Is.EqualTo(8f));
        Assert.That(clip.isLooping, Is.True);
        Assert.That(clip.events, Is.Empty);
        Assert.That(AnimationUtility.GetCurveBindings(clip), Is.Empty);
        var binding = AnimationUtility.GetObjectReferenceCurveBindings(clip).Single();
        Assert.That(binding.type, Is.EqualTo(typeof(SpriteRenderer)));
        Assert.That(binding.propertyName, Is.EqualTo("m_Sprite"));
        Assert.That(binding.path, Is.Empty);
        var keys = AnimationUtility.GetObjectReferenceCurve(clip, binding);
        Assert.That(keys.Length, Is.EqualTo(8));
        string sheet = $"Assets/Art/Characters/Enemies/{name}/{name}_Swim_SpriteSheet.png";
        Assert.That(AssetDatabase.LoadAllAssetsAtPath(sheet).OfType<Sprite>().Count(), Is.EqualTo(8));
        for (int i = 0; i < 8; i++)
        {
            var sprite = (Sprite)keys[i].value;
            Assert.That(AssetDatabase.GetAssetPath(sprite), Is.EqualTo(sheet));
            Assert.That(keys[i].time, Is.EqualTo(i / 8f));
            Assert.That(sprite.name, Is.EqualTo($"{name}_Swim_{i:D2}"));
            Assert.That(sprite.rect, Is.EqualTo(new Rect(i % 4 * w, (1 - i / 4) * h, w, h)));
            Assert.That(sprite.pivot, Is.EqualTo(new Vector2(w / 2, h / 2)));
        }
    }
}
