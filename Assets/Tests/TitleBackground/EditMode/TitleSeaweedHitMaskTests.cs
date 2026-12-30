// 【目的】ビット境界と透明度の閾値を確認し、保存データ全画素を元PNGと独立に照合する。
using System;
using System.IO;
using System.Security.Cryptography;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

public sealed class TitleSeaweedHitMaskTests
{
    [Test]
    public void AnalyzeStorage_HandlesEmptyRowsGapsAndRowBoundaries()
    {
        var mask = ScriptableObject.CreateInstance<TitleSeaweedHitMask>();
        var sprite = Sprite.Create(Texture2D.whiteTexture, new Rect(0, 0, 1, 1), Vector2.zero);
        try
        {
            Assert.Throws<InvalidOperationException>(() => mask.AnalyzeStorage());
            var pixels = new Color32[15];
            mask.Bake(sprite, pixels, 5, 3, "empty");
            Assert.AreEqual((2, 0L, 16L, 0), mask.AnalyzeStorage());
            // 末尾と次行先頭を別区間として扱い、同一行内の穴も保持する。
            pixels[5].a = pixels[8].a = pixels[9].a = pixels[10].a = 128;
            mask.Bake(sprite, pixels, 5, 3, "split");
            Assert.AreEqual((2, 2L, 28L, 3), mask.AnalyzeStorage());
            Array.Clear(pixels, 0, pixels.Length);
            pixels[7].a = 255;
            mask.Bake(sprite, pixels, 5, 3, "single");
            Assert.AreEqual((2, 1L, 20L, 1), mask.AnalyzeStorage());
        }
        finally
        {
            Object.DestroyImmediate(sprite);
            Object.DestroyImmediate(mask);
        }
    }

    [Test]
    public void PartialByte_AndInvalidCoordinates()
    {
        var mask = ScriptableObject.CreateInstance<TitleSeaweedHitMask>();
        var sprite = Sprite.Create(Texture2D.whiteTexture, new Rect(0, 0, 1, 1), Vector2.zero);
        try
        {
            Assert.IsFalse(mask.Contains(0, 0));
            var pixels = new Color32[10];
            pixels[0].a = pixels[7].a = 128;
            pixels[8].a = 127;
            pixels[9].a = 255;
            mask.Bake(sprite, pixels, 5, 2, "test");
            Assert.IsTrue(mask.Contains(0, 0));
            Assert.IsTrue(mask.Contains(2, 1));
            Assert.IsFalse(mask.Contains(3, 1));
            Assert.IsTrue(mask.Contains(4, 1));
            Assert.IsFalse(mask.Contains(-1, 1));
            Assert.IsFalse(mask.Contains(5, 0));
            Assert.IsFalse(mask.Contains(0, 2));
            Assert.IsFalse(mask.Contains(1, -1));
            Array.Clear(pixels, 0, pixels.Length);
            mask.Bake(sprite, pixels, 2, 5, "empty");
            Assert.AreEqual(Vector2.up, mask.VerticalRange());
            pixels[3].a = pixels[6].a = 128;
            mask.Bake(sprite, pixels, 2, 5, "middle");
            Assert.AreEqual(new Vector2(.2f, .8f), mask.VerticalRange());
        }
        finally
        {
            Object.DestroyImmediate(mask);
            Object.DestroyImmediate(sprite);
        }
    }

    [TestCase("Seaweed_1")]
    [TestCase("Seaweed_2")]
    [TestCase("Seaweed_3")]
    [TestCase("Seaweed_4")]
    [TestCase("Rock_1")]
    [TestCase("Rock_2")]
    [TestCase("Rock_3")]
    [TestCase("Fish_Ominous")]
    [TestCase("Fish_Silhouette_Small")]
    public void SavedMask_MatchesSource(string name)
    {
        const string root = "Assets/Art/TitleBackground/";
        string path = root + (name.StartsWith("Fish") ? "Fish/" : name.StartsWith("Rock") ? "Rocks/" : "Seaweed/") + name + ".png";
        var mask = AssetDatabase.LoadAssetAtPath<TitleSeaweedHitMask>(root + "HitMasks/" + name + ".asset");
        Assert.IsTrue(mask && mask.Valid);
        Assert.AreEqual(AssetDatabase.LoadAssetAtPath<Sprite>(path), mask.Source);
        Assert.IsFalse(((TextureImporter)AssetImporter.GetAtPath(path)).isReadable);
        byte[] bytes = File.ReadAllBytes(path);
        using var sha = SHA256.Create();
        Assert.AreEqual(BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-", "").ToLowerInvariant(), mask.SourceHash);
        var source = new Texture2D(2, 2);
        try
        {
            Assert.IsTrue(source.LoadImage(bytes));
            Assert.AreEqual(source.width, mask.Width);
            Assert.AreEqual(source.height, mask.Height);
            var pixels = source.GetPixels32();
            // 元PNGから行ごとの区間終端を独立に数え、診断側の開始判定と照合する。
            int ends = 0;
            int minX = source.width, maxX = -1;
            for (int i = 0; i < pixels.Length; i++)
            {
                if (pixels[i].a < 128) continue;
                int x = i % source.width;
                if (x == source.width - 1 || pixels[i + 1].a < 128) ends++;
                minX = Math.Min(minX, x);
                maxX = Math.Max(maxX, x);
            }
            int first = Array.FindIndex(pixels, c => c.a >= 128);
            int last = Array.FindLastIndex(pixels, c => c.a >= 128);
            Assert.GreaterOrEqual(first, 0);
            long rows = last / source.width - first / source.width + 1L;
            var size = mask.AnalyzeStorage();
            Assert.AreEqual((pixels.Length + 7) / 8, size.Raw);
            Assert.AreEqual(((maxX - minX + 1) * rows + 7) / 8, size.Cropped);
            Assert.AreEqual(ends, size.Runs);
            Assert.AreEqual(4L * (source.height + 1L + ends), size.Ranges);
            Assert.AreEqual(new Vector2((first / source.width) / (float)source.height,
                (last / source.width + 1) / (float)source.height), mask.VerticalRange());
            for (int i = 0; i < pixels.Length; i++)
                if (mask.Contains(i % source.width, i / source.width) != (pixels[i].a >= 128))
                    Assert.Fail($"{name} の画素 {i} が不一致");
        }
        finally { Object.DestroyImmediate(source); }
    }
}
