using UnityEngine;

[System.Serializable]
public struct TitleFishEscapeSettings
{
    public float multiplier, accelerate, holdEnd, speedEnd;
    public float height, peak, duration, tilt, cooldown;

    public bool Valid => multiplier >= 1 && float.IsFinite(multiplier)
        && accelerate > 0 && accelerate <= holdEnd && holdEnd < speedEnd
        && speedEnd <= duration && float.IsFinite(duration)
        && height > 0 && float.IsFinite(height) && peak > 0 && peak < duration
        && tilt >= 0 && tilt <= 90 && cooldown > 0 && cooldown <= duration;

    // SmoothStepの原始関数。区間をまたぐフレームでも追加距離を取りこぼさない。
    private static double Integral(double t, double width)
    {
        double u = t / width;
        return width * u * u * u * (1 - .5 * u);
    }

    public double Extra(double time, float start)
    {
        double a = System.Math.Min(time, accelerate);
        double total = (start - 1) * a + (multiplier - start) * Integral(a, accelerate);
        if (time <= accelerate) return total;
        double t = System.Math.Min(time, speedEnd);
        total += (multiplier - 1) * (t - accelerate);
        if (t > holdEnd)
            total -= (multiplier - 1) * Integral(t - holdEnd, (double)speedEnd - holdEnd);
        return total;
    }
}
