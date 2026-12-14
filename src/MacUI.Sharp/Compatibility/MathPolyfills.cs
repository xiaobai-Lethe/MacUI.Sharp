namespace MacUI.Sharp.Compatibility;

/// <summary>
/// Cross-TFM math helpers providing consistent behavior across .NET Framework 4.8 and .NET 8-11.
/// </summary>
public static class MathHelper
{
    public static int Clamp(int value, int min, int max)
    {
        if (min > max)
            return min;
#if NET5_0_OR_GREATER
        return Math.Clamp(value, min, max);
#else
        if (value < min) return min;
        if (value > max) return max;
        return value;
#endif
    }

    public static float Clamp(float value, float min, float max)
    {
        if (min > max)
            return min;
#if NET5_0_OR_GREATER
        return Math.Clamp(value, min, max);
#else
        if (value < min) return min;
        if (value > max) return max;
        return value;
#endif
    }

    public static double Clamp(double value, double min, double max)
    {
        if (min > max)
            return min;
#if NET5_0_OR_GREATER
        return Math.Clamp(value, min, max);
#else
        if (value < min) return min;
        if (value > max) return max;
        return value;
#endif
    }

    public static double Cbrt(double value)
    {
#if NET5_0_OR_GREATER
        return Math.Cbrt(value);
#else
        if (value == 0d) return 0d;
        return value > 0d ? Math.Pow(value, 1.0 / 3.0) : -Math.Pow(-value, 1.0 / 3.0);
#endif
    }

    public static float Lerp(float a, float b, float t) => a + (b - a) * Clamp(t, 0f, 1f);

    public static double Lerp(double a, double b, double t) => a + (b - a) * Clamp(t, 0d, 1d);

    public static bool Approximately(float a, float b, float epsilon = 0.0001f) => Math.Abs(a - b) <= epsilon;

    public static bool Approximately(double a, double b, double epsilon = 0.00001d) => Math.Abs(a - b) <= epsilon;
}
