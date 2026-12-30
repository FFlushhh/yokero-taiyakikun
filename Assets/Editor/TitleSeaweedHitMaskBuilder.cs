using System;
using System.IO;
using System.Security.Cryptography;
using UnityEditor;
using UnityEngine;

/// <summary>インポート設定を変更せず、元のPNGから判定データを更新する。</summary>
public static class TitleSeaweedHitMaskBuilder
{
    private const string Root = "Assets/Art/TitleBackground/";

    [MenuItem("Tools/Yokero/Title Background/Analyze Seaweed Hit Masks")]
    private static void Analyze()
    {
        var report = new System.Text.StringBuilder("判定データの配列容量（B、ヘッダー・座標情報を除く）");
        long raw = 0, cropped = 0, ranges = 0;
        for (int i = 1; i <= 7; i++)
        {
            string name = i <= 4 ? "Seaweed_" + i : "Rock_" + (i - 4);
            string path = Root + "HitMasks/" + name + ".asset";
            var mask = AssetDatabase.LoadAssetAtPath<TitleSeaweedHitMask>(path);
            if (!mask || !mask.Valid || !mask.Source || mask.Width > ushort.MaxValue)
            {
                Debug.LogError($"判定データを分析できません。{path}");
                return;
            }

            var size = mask.AnalyzeStorage();
            raw += size.Raw;
            cropped += size.Cropped;
            ranges += size.Ranges;
            report.AppendLine().Append($"{name} 現行={size.Raw} 矩形={size.Cropped} 行区間={size.Ranges} 区間数={size.Runs}");
        }
        Debug.Log(report.AppendLine().Append($"合計 現行={raw} 矩形={cropped} 行区間={ranges}").ToString());
    }

    [MenuItem("Tools/Yokero/Title Background/Rebuild Seaweed Hit Masks")]
    private static void Rebuild()
    {
        if (!AssetDatabase.IsValidFolder(Root + "HitMasks"))
            AssetDatabase.CreateFolder(Root.TrimEnd('/'), "HitMasks");
        for (int i = 1; i <= 4; i++) Build("Seaweed", "Seaweed_" + i);
        for (int i = 1; i <= 3; i++) Build("Rocks", "Rock_" + i);
    }

    [MenuItem("Tools/Yokero/Title Background/Rebuild Fish Hit Masks")]
    private static void RebuildFish()
    {
        Build("Fish", "Fish_Ominous");
        Build("Fish", "Fish_Silhouette_Small");
    }

    private static void Build(string folder, string name)
    {
        string path = Root + folder + "/" + name + ".png";
        string output = Root + "HitMasks/" + name + ".asset";
        var sprite = AssetDatabase.LoadAssetAtPath<Sprite>(path);
        byte[] bytes = File.ReadAllBytes(path);
        var texture = new Texture2D(2, 2, TextureFormat.RGBA32, false);
        try
        {
            if (!sprite || !texture.LoadImage(bytes)) throw new InvalidDataException(path);
            using var sha = SHA256.Create();
            string hash = BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-", "").ToLowerInvariant();
            var mask = AssetDatabase.LoadAssetAtPath<TitleSeaweedHitMask>(output);
            bool create = !mask;
            if (create) mask = ScriptableObject.CreateInstance<TitleSeaweedHitMask>();
            mask.Bake(sprite, texture.GetPixels32(), texture.width, texture.height, hash);
            if (create) AssetDatabase.CreateAsset(mask, output);
            EditorUtility.SetDirty(mask);
            AssetDatabase.SaveAssetIfDirty(mask);
        }
        finally
        {
            UnityEngine.Object.DestroyImmediate(texture);
        }
    }
}
