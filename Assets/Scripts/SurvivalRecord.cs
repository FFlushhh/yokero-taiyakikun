using UnityEngine;

internal static class SurvivalRecord
{
    // float のまま100倍すると、0.53秒のような境界で1つ下の値になることがある。
    // 最寄りの境界を秒に戻して比較し、実際に届いていない場合だけ切り下げる。
    internal static int ToCentiseconds(float seconds)
    {
        seconds = Mathf.Clamp(seconds, 0f, 180f);
        int nearest = Mathf.RoundToInt(seconds * 100f);
        float boundary = (float)(nearest / 100d);
        return seconds < boundary ? nearest - 1 : nearest;
    }

    internal static string Format(int centiseconds) =>
        $"{centiseconds / 100}.{centiseconds % 100:D2}";
}
