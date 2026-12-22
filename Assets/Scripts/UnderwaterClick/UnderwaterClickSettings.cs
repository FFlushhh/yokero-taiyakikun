using System;
using UnityEngine;

/// <summary>Canvasの基準解像度で指定する、シーンごとの演出設定。</summary>
[Serializable]
public sealed class UnderwaterClickSettings
{
    [Header("水の輪")]
    public float ringStartDiameter = 12;
    public float ringEndDiameter = 72;
    public float ringDuration = .25f;
    public Color ringColor = new(195f / 255, 242f / 255, 1, .7f);

    [Header("微細な泡")]
    public int bubbleCountMin = 2;
    public int bubbleCountMax = 4;
    public Vector2 bubbleSizeRange = new(4, 10);
    public Vector2 bubbleLifetimeRange = new(.3f, .45f);
    public Vector2 bubbleRiseRange = new(20, 40);
    public Vector2 bubbleSpreadRange = new(6, 20);
    [Range(0, 1)] public float bubbleOpacity = .8f;

    [Header("ハイライト")]
    public float highlightSize = 8;
    public float highlightDuration = .08f;
    public Color highlightColor = new(225f / 255, 250f / 255, 1, .8f);

    private static bool Positive(float value) => float.IsFinite(value) && value > 0;
    private static bool Unit(float value) => value >= 0 && value <= 1;
    private static bool Valid(Color c) => Unit(c.r) && Unit(c.g) && Unit(c.b) && Unit(c.a);
    private static bool Ordered(Vector2 v) => v.x >= 0 && v.x <= v.y && float.IsFinite(v.y);

    public bool IsValid() =>
        Positive(ringStartDiameter) && Positive(ringEndDiameter) && ringEndDiameter >= ringStartDiameter &&
        Positive(ringDuration) && Valid(ringColor) && bubbleCountMin >= 0 &&
        bubbleCountMax >= bubbleCountMin && bubbleCountMax <= 4 &&
        Ordered(bubbleSizeRange) && bubbleSizeRange.x > 0 &&
        Ordered(bubbleLifetimeRange) && bubbleLifetimeRange.x > 0 &&
        Ordered(bubbleRiseRange) && Ordered(bubbleSpreadRange) && Unit(bubbleOpacity) &&
        Positive(highlightSize) && Positive(highlightDuration) && Valid(highlightColor);
}
