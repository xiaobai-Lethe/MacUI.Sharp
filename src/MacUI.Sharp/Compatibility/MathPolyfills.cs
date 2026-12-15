namespace MacUI.Sharp.Compatibility;

/// <summary>
/// Cross-TFM math helpers providing consistent behavior across .NET Framework 4.8 and .NET 8-11.
/// </summary>
[System.ComponentModel.EditorBrowsable(System.ComponentModel.EditorBrowsableState.Never)]
public static class MathHelper
{
    /// <summary>
    /// Clamps a 32-bit signed integer <paramref name="value"/> to the inclusive range [<paramref name="min"/>, <paramref name="max"/>].
    /// If <paramref name="min"/> is greater than <paramref name="max"/>, returns <paramref name="min"/>.
    /// </summary>
    /// <param name="value">Value to clamp.</param>
    /// <param name="min">Inclusive lower bound.</param>
    /// <param name="max">Inclusive upper bound.</param>
    /// <returns>The clamped value within [<paramref name="min"/>, <paramref name="max"/>], or <paramref name="min"/> when <paramref name="min"/> &gt; <paramref name="max"/>.</returns>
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

    /// <summary>
    /// Clamps a single-precision floating-point <paramref name="value"/> to the inclusive range [<paramref name="min"/>, <paramref name="max"/>].
    /// If <paramref name="min"/> is greater than <paramref name="max"/>, returns <paramref name="min"/>.
    /// </summary>
    /// <param name="value">Value to clamp.</param>
    /// <param name="min">Inclusive lower bound.</param>
    /// <param name="max">Inclusive upper bound.</param>
    /// <returns>The clamped value within [<paramref name="min"/>, <paramref name="max"/>], or <paramref name="min"/> when <paramref name="min"/> &gt; <paramref name="max"/>.</returns>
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

    /// <summary>
    /// Clamps a double-precision floating-point <paramref name="value"/> to the inclusive range [<paramref name="min"/>, <paramref name="max"/>].
    /// If <paramref name="min"/> is greater than <paramref name="max"/>, returns <paramref name="min"/>.
    /// </summary>
    /// <param name="value">Value to clamp.</param>
    /// <param name="min">Inclusive lower bound.</param>
    /// <param name="max">Inclusive upper bound.</param>
    /// <returns>The clamped value within [<paramref name="min"/>, <paramref name="max"/>], or <paramref name="min"/> when <paramref name="min"/> &gt; <paramref name="max"/>.</returns>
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

    /// <summary>
    /// Returns the real cube root of <paramref name="value"/>, preserving the sign for negative inputs.
    /// </summary>
    /// <param name="value">Input value whose cube root is computed.</param>
    /// <returns>The cube root of <paramref name="value"/>.</returns>
    public static double Cbrt(double value)
    {
#if NET5_0_OR_GREATER
        return Math.Cbrt(value);
#else
        if (value == 0d) return 0d;
        return value > 0d ? Math.Pow(value, 1.0 / 3.0) : -Math.Pow(-value, 1.0 / 3.0);
#endif
    }

    /// <summary>
    /// Linearly interpolates between <paramref name="a"/> and <paramref name="b"/> by factor <paramref name="t"/>,
    /// clamping <paramref name="t"/> to <c>[0..1]</c>.
    /// </summary>
    /// <param name="a">Start value returned when <paramref name="t"/> &lt;= 0.</param>
    /// <param name="b">End value returned when <paramref name="t"/> &gt;= 1.</param>
    /// <param name="t">Interpolation factor clamped to <c>[0..1]</c>.</param>
    /// <returns>The interpolated single-precision value between <paramref name="a"/> and <paramref name="b"/>.</returns>
    public static float Lerp(float a, float b, float t) => a + (b - a) * Clamp(t, 0f, 1f);

    /// <summary>
    /// Linearly interpolates between <paramref name="a"/> and <paramref name="b"/> by factor <paramref name="t"/>,
    /// clamping <paramref name="t"/> to <c>[0..1]</c>.
    /// </summary>
    /// <param name="a">Start value returned when <paramref name="t"/> &lt;= 0.</param>
    /// <param name="b">End value returned when <paramref name="t"/> &gt;= 1.</param>
    /// <param name="t">Interpolation factor clamped to <c>[0..1]</c>.</param>
    /// <returns>The interpolated double-precision value between <paramref name="a"/> and <paramref name="b"/>.</returns>
    public static double Lerp(double a, double b, double t) => a + (b - a) * Clamp(t, 0d, 1d);

    /// <summary>
    /// Determines whether two single-precision values are within <paramref name="epsilon"/> of each other.
    /// </summary>
    /// <param name="a">First value to compare.</param>
    /// <param name="b">Second value to compare.</param>
    /// <param name="epsilon">Maximum inclusive absolute difference considered equal (default <c>0.0001f</c>).</param>
    /// <returns><see langword="true"/> if <c>|a - b| &lt;= epsilon</c>; otherwise <see langword="false"/>.</returns>
    public static bool Approximately(float a, float b, float epsilon = 0.0001f) => Math.Abs(a - b) <= epsilon;

    /// <summary>
    /// Determines whether two double-precision values are within <paramref name="epsilon"/> of each other.
    /// </summary>
    /// <param name="a">First value to compare.</param>
    /// <param name="b">Second value to compare.</param>
    /// <param name="epsilon">Maximum inclusive absolute difference considered equal (default <c>0.00001d</c>).</param>
    /// <returns><see langword="true"/> if <c>|a - b| &lt;= epsilon</c>; otherwise <see langword="false"/>.</returns>
    public static bool Approximately(double a, double b, double epsilon = 0.00001d) => Math.Abs(a - b) <= epsilon;
}
