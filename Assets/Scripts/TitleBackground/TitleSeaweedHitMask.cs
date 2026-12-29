using UnityEngine;

/// <summary>元画像の左下から行順に、1画素1ビットで不透明領域を保持する。</summary>
public sealed class TitleSeaweedHitMask : ScriptableObject
{
    public const int Threshold = 128;
    [SerializeField] private Sprite _sprite;
    [SerializeField] private int _width, _height, _threshold, _version;
    [SerializeField] private string _hash;
    [SerializeField] private byte[] _bits;

    public int Width => _width;
    public int Height => _height;
    public string SourceHash => _hash;
    public Sprite Source => _sprite;
    public bool Valid => _version == 1 && _threshold == Threshold && _width > 0 && _height > 0
        && (long)_width * _height <= int.MaxValue && _bits != null
        && _bits.Length == ((long)_width * _height + 7) / 8;

#if UNITY_EDITOR || ENABLE_PROFILER
    private static readonly Unity.Profiling.ProfilerMarker RangeMarker = new("Seaweed.VerticalRange");
#endif

    // 行端の透明な余白を除く。下端は包含、上端は非包含。
    public Vector2 VerticalRange()
    {
#if UNITY_EDITOR || ENABLE_PROFILER
        using var scope = RangeMarker.Auto();
#endif
        if (!Valid) return Vector2.up;
        int first = 0, last = _bits.Length - 1;
        while (first <= last && _bits[first] == 0) first++;
        if (first > last) return Vector2.up;
        while (_bits[last] == 0) last--;
        int lo = first * 8;
        while ((_bits[first] & (1 << (lo & 7))) == 0) lo++;
        int hi = last * 8 + 7;
        while ((_bits[last] & (1 << (hi & 7))) == 0) hi--;
        return new Vector2((lo / _width) / (float)_height, (hi / _width + 1) / (float)_height);
    }

    public bool Contains(int x, int y)
    {
        if ((uint)x >= (uint)_width || (uint)y >= (uint)_height || !Valid) return false;
        int index = y * _width + x;
        return (_bits[index >> 3] & (1 << (index & 7))) != 0;
    }

#if UNITY_EDITOR
    // Editor専用。候補形式の配列本体だけを比較し、元データには触れない。
    public (int Raw, long Cropped, long Ranges, int Runs) AnalyzeStorage()
    {
        if (!Valid) throw new System.InvalidOperationException("無効な判定データです。");
        if (_width > ushort.MaxValue)
            throw new System.NotSupportedException("区間の終端を16ビットで表現できません。");

        int left = _width, right = 0, bottom = _height, top = 0, runs = 0;
        for (int y = 0; y < _height; y++)
        {
            bool previous = false;
            for (int x = 0; x < _width; x++)
            {
                bool hit = Contains(x, y);
                if (hit)
                {
                    if (!previous) runs++;
                    left = Mathf.Min(left, x);
                    right = Mathf.Max(right, x + 1);
                    bottom = Mathf.Min(bottom, y);
                    top = y + 1;
                }
                previous = hit;
            }
        }

        // 矩形は行間のパディングなし。区間方式は各行の開始番号と番兵をint、
        // 各不透明区間の開始・終了（非包含）をushortの組で持つ想定。
        long area = runs == 0 ? 0 : (long)(right - left) * (top - bottom);
        return (_bits.Length, (area + 7) / 8, 4L * (_height + 1L + runs), runs);
    }

    public void Bake(Sprite sprite, Color32[] pixels, int width, int height, string hash)
    {
        if (!sprite || width <= 0 || height <= 0 || pixels == null || (long)width * height != pixels.Length)
            throw new System.ArgumentException("海藻判定用の画像が不正です。");
        var bits = new byte[(pixels.Length + 7) / 8];
        for (int i = 0; i < pixels.Length; i++)
            if (pixels[i].a >= Threshold) bits[i >> 3] |= (byte)(1 << (i & 7));
        _sprite = sprite;
        _width = width;
        _height = height;
        _hash = hash;
        _threshold = Threshold;
        _version = 1;
        _bits = bits;
    }
#endif
}
