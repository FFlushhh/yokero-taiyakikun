using System;
using System.IO;
using UnityEditor;
using UnityEngine;

/// <summary>左上原点の設計座標を、全姿勢で検証してから一括反映する。</summary>
public static class EnemyHitboxAuthoring
{
    private const string Menu = "Tools/Yokero/Enemies/";

    private sealed class Spec
    {
        internal readonly string AssetName, Path, Guid;
        internal readonly int Width, Height;
        internal readonly float Ppu, Scale;
        internal readonly Vector2[] Points;

        internal Spec(string assetName, string prefab, string guid, int width, int height,
            float ppu, float scale, params Vector2[] points)
        {
            AssetName = assetName;
            Path = "Assets/Prefabs/" + prefab + ".prefab";
            Guid = guid;
            Width = width;
            Height = height;
            Ppu = ppu;
            Scale = scale;
            Points = points;
        }

        internal Vector2[] LocalPath() => Array.ConvertAll(Points,
            p => new Vector2(p.x - Width / 2, Height / 2 - p.y) / Ppu);
    }

    private static readonly Spec[] Specs =
    {
        new Spec("NormalEnemy_Bluefish", "Bluefish", "32ecba9da50e455a898f3d2178599674", 384, 288, 936.63717f, 3.5f,
            new Vector2(60, 161), new Vector2(80, 151), new Vector2(105, 142), new Vector2(144, 139),
            new Vector2(177, 138), new Vector2(199, 140), new Vector2(226, 145), new Vector2(246, 153),
            new Vector2(262, 166), new Vector2(275, 164), new Vector2(292, 153), new Vector2(294, 182),
            new Vector2(284, 181), new Vector2(267, 176), new Vector2(250, 178), new Vector2(228, 193),
            new Vector2(195, 198), new Vector2(146, 201), new Vector2(105, 201), new Vector2(80, 204),
            new Vector2(65, 204), new Vector2(65, 200), new Vector2(79, 188), new Vector2(72, 177),
            new Vector2(60, 170)),
        new Spec("NormalEnemy_BlacktipReefShark", "Enemy", "a9b8f0ebc949a9944bae3167fc5d5bd1", 384, 288, 936.63717f, 3.5f,
            new Vector2(60, 159), new Vector2(81, 134), new Vector2(106, 119), new Vector2(137, 114),
            new Vector2(171, 119), new Vector2(190, 100), new Vector2(195, 100), new Vector2(198, 125),
            new Vector2(211, 138), new Vector2(235, 150), new Vector2(262, 153), new Vector2(281, 145),
            new Vector2(287, 145), new Vector2(286, 165), new Vector2(279, 165), new Vector2(238, 166),
            new Vector2(198, 185), new Vector2(183, 209), new Vector2(158, 201), new Vector2(117, 203),
            new Vector2(90, 198), new Vector2(70, 179), new Vector2(60, 169)),
        new Spec("LargeEnemy_Sawshark", "LargeEnemyReverse", "be36295d96b2196469e8de5ca47ab2fa", 768, 432, 1548.8968f, 6.2f,
            new Vector2(71, 242), new Vector2(92, 239), new Vector2(160, 237), new Vector2(221, 232),
            new Vector2(240, 223), new Vector2(251, 200), new Vector2(272, 186), new Vector2(326, 159),
            new Vector2(365, 148), new Vector2(394, 150), new Vector2(421, 160), new Vector2(457, 180),
            new Vector2(495, 145), new Vector2(511, 137), new Vector2(515, 193), new Vector2(529, 214),
            new Vector2(547, 218), new Vector2(577, 184), new Vector2(584, 215), new Vector2(595, 231),
            new Vector2(611, 232), new Vector2(629, 207), new Vector2(647, 156), new Vector2(665, 123),
            new Vector2(655, 192), new Vector2(652, 215), new Vector2(640, 244), new Vector2(625, 253),
            new Vector2(601, 254), new Vector2(579, 260), new Vector2(536, 280), new Vector2(451, 307),
            new Vector2(439, 313), new Vector2(440, 332), new Vector2(405, 314), new Vector2(359, 318),
            new Vector2(298, 315), new Vector2(265, 303), new Vector2(249, 287), new Vector2(241, 270),
            new Vector2(226, 263), new Vector2(212, 261), new Vector2(149, 257), new Vector2(88, 254),
            new Vector2(71, 252))
    };

    [MenuItem(Menu + "Validate Hitboxes")]
    public static void Validate()
    {
        foreach (var spec in Specs) Check(spec, true);
        Debug.Log("アミキリ / ツマグロ / ノコギリザメ の全姿勢と保存済み判定を確認しました。");
    }

    [MenuItem(Menu + "Apply Validated Hitboxes")]
    public static void Apply()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode)
            throw new InvalidOperationException("再生を停止してください。");

        foreach (var spec in Specs) Check(spec, false);
        foreach (var spec in Specs)
        {
            GameObject root = PrefabUtility.LoadPrefabContents(spec.Path);
            try
            {
                var polygon = root.GetComponent<PolygonCollider2D>();
                Vector2[] points = spec.LocalPath();
                if (Matches(polygon.points, points)) continue;
                polygon.SetPath(0, points);
                PrefabUtility.SaveAsPrefabAsset(root, spec.Path, out bool saved);
                if (!saved) throw new IOException(spec.Path);
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }
        }
        Validate();
    }

    private static bool Matches(Vector2[] actual, Vector2[] expected)
    {
        if (actual.Length != expected.Length) return false;
        for (int i = 0; i < actual.Length; i++)
            if (!((actual[i] - expected[i]).sqrMagnitude <= 1e-10f)) return false;
        return true;
    }

    private static void Check(Spec s, bool compare)
    {
        string sheet = $"Assets/Art/Characters/Enemies/{s.AssetName}/{s.AssetName}_Swim_SpriteSheet.png";
        var root = AssetDatabase.LoadAssetAtPath<GameObject>(s.Path);
        if (!root || AssetDatabase.AssetPathToGUID(s.Path) != s.Guid ||
            root.transform.localScale != new Vector3(s.Scale, s.Scale, 1))
            throw new InvalidDataException(s.Path);

        var polygon = root.GetComponent<PolygonCollider2D>();
        var sprite = root.GetComponent<SpriteRenderer>().sprite;
        if (!polygon || !polygon.enabled || polygon.isTrigger || polygon.autoTiling ||
            polygon.offset != Vector2.zero || polygon.pathCount != 1 ||
            !sprite || AssetDatabase.GetAssetPath(sprite) != sheet ||
            sprite.name != $"{s.AssetName}_Swim_00" || sprite.rect != new Rect(0, s.Height, s.Width, s.Height) ||
            sprite.pivot != sprite.rect.size / 2f || Mathf.Abs(sprite.pixelsPerUnit - s.Ppu) > 0.001f ||
            (compare && !Matches(polygon.points, s.LocalPath())))
            throw new InvalidDataException(s.AssetName + " のSprite、倍率または判定を確認してください。");

        var texture = new Texture2D(2, 2, TextureFormat.RGBA32, false);
        try
        {
            if (!texture.LoadImage(File.ReadAllBytes(sheet)) ||
                texture.width != s.Width * 4 || texture.height != s.Height * 2)
                throw new InvalidDataException(sheet);

            Color32[] pixels = texture.GetPixels32();
            var common = new bool[s.Width * s.Height];
            for (int y = 0; y < s.Height; y++)
            for (int x = 0; x < s.Width; x++)
            {
                bool inside = true;
                for (int frame = 0; frame < 8; frame++)
                {
                    int row = texture.height - 1 - y - frame / 4 * s.Height;
                    int index = row * texture.width + x + frame % 4 * s.Width;
                    inside &= pixels[index].a >= 128;
                }
                common[y * s.Width + x] = inside;
            }
            CheckGeometry(s, common);
        }
        finally
        {
            UnityEngine.Object.DestroyImmediate(texture);
        }
    }

    private static float Cross(Vector2 a, Vector2 b) => a.x * b.y - a.y * b.x;

    private static void CheckGeometry(Spec s, bool[] common)
    {
        Vector2[] path = s.Points;
        int count = path.Length;
        float area = 0;
        for (int i = 0; i < count; i++)
        {
            Vector2 a = path[i], b = path[(i + 1) % count];
            area += Cross(a, b);
            for (int j = i + 2; j < count; j++)
            {
                if (i == 0 && j == count - 1) continue;
                Vector2 c = path[j], d = path[(j + 1) % count];
                if (Vector2.Max(Vector2.Min(a, b), Vector2.Min(c, d)).x >
                    Vector2.Min(Vector2.Max(a, b), Vector2.Max(c, d)).x ||
                    Mathf.Max(Mathf.Min(a.y, b.y), Mathf.Min(c.y, d.y)) >
                    Mathf.Min(Mathf.Max(a.y, b.y), Mathf.Max(c.y, d.y))) continue;
                if (Cross(b - a, c - a) * Cross(b - a, d - a) <= 0 &&
                    Cross(d - c, a - c) * Cross(d - c, b - c) <= 0)
                    throw new InvalidDataException($"{s.AssetName} 辺 {i} と {j} が交差");
            }
            int steps = Mathf.CeilToInt(Vector2.Distance(a, b) * 4);
            if (steps == 0) throw new InvalidDataException(s.AssetName);
            for (int k = 0; k <= steps; k++)
                CheckPixel(s, common, Vector2.Lerp(a, b, (float)k / steps));
        }
        if (area <= 0) throw new InvalidDataException(s.AssetName);

        for (int y = 0; y < s.Height; y++)
        for (int x = 0; x < s.Width; x++)
        {
            Vector2 p = new Vector2(x + 0.5f, y + 0.5f);
            bool inside = false;
            for (int i = 0; i < count; i++)
            {
                Vector2 a = path[i], b = path[(i + 1) % count];
                if ((a.y > p.y) != (b.y > p.y) &&
                    p.x < a.x + (b.x - a.x) * (p.y - a.y) / (b.y - a.y))
                    inside = !inside;
            }
            if (inside) CheckPixel(s, common, p);
        }
    }

    // 透明画素の矩形への距離で測る。辺上の点は画素中心へ丸めない。
    private static void CheckPixel(Spec s, bool[] common, Vector2 p)
    {
        for (int y = (int)p.y - 2; y <= (int)p.y + 2; y++)
        for (int x = (int)p.x - 2; x <= (int)p.x + 2; x++)
        {
            if (x >= 0 && y >= 0 && x < s.Width && y < s.Height && common[y * s.Width + x])
                continue;
            Vector2 nearest = new Vector2(Mathf.Clamp(p.x, x, x + 1), Mathf.Clamp(p.y, y, y + 1));
            if ((nearest - p).sqrMagnitude < 4f)
                throw new InvalidDataException($"{s.AssetName} {p} の余白が2px未満");
        }
    }
}
