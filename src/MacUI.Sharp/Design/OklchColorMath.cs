using MacUI.Sharp.Compatibility;
using MacUI.Sharp.Primitives;

namespace MacUI.Sharp.Design;

/// <summary>
/// Represents a perceptually uniform color in the OKLCH color space
/// (Lightness in [0, 1], Chroma >= 0, Hue in [0, 360) degrees).
/// </summary>
public readonly record struct OklchColor(double L, double C, double H)
{
    /// <summary>
    /// Converts this OKLCH color back to an sRGB <see cref="MacColor"/>.
    /// </summary>
    public MacColor ToMacColor(byte alpha = 255) => OklchColorMath.OklchToRgb(L, C, H, alpha);
}

/// <summary>
/// Perceptually uniform OKLCH color space conversions and Apple macOS accent derivation helpers.
/// Compatible with .NET Framework 4.8 and .NET 8-11 via <see cref="MathHelper"/>.
/// </summary>
public static class OklchColorMath
{
    private const double RadiansToDegrees = 180.0 / Math.PI;
    private const double DegreesToRadians = Math.PI / 180.0;

    /// <summary>
    /// Converts an sRGB <see cref="MacColor"/> to OKLCH using the exact sRGB -> Linear -> LMS -> Oklab -> OKLCH pipeline.
    /// </summary>
    public static OklchColor RgbToOklch(MacColor color)
    {
        double r = color.R / 255.0;
        double g = color.G / 255.0;
        double b = color.B / 255.0;

        // 1. sRGB to Linear RGB
        double lr = SrgbToLinear(r);
        double lg = SrgbToLinear(g);
        double lb = SrgbToLinear(b);

        // 2. Linear RGB to LMS
        double l1 = 0.4122214708 * lr + 0.5363325363 * lg + 0.0514459929 * lb;
        double m1 = 0.2119034982 * lr + 0.6806995451 * lg + 0.1073969566 * lb;
        double s1 = 0.0883024619 * lr + 0.2817188376 * lg + 0.6299787005 * lb;

        // 3. Non-linear cube root
        double lRoot = MathHelper.Cbrt(l1);
        double mRoot = MathHelper.Cbrt(m1);
        double sRoot = MathHelper.Cbrt(s1);

        // 4. LMS to Oklab
        double lightness = 0.2104542553 * lRoot + 0.7936177850 * mRoot - 0.0040720468 * sRoot;
        double a = 1.9779984951 * lRoot - 2.4285922050 * mRoot + 0.4505937099 * sRoot;
        double bLab = 0.0259040371 * lRoot + 0.7827717662 * mRoot - 0.8086757660 * sRoot;

        // 5. Oklab to OKLCH
        double chroma = Math.Sqrt(a * a + bLab * bLab);
        double hue = 0.0;
        if (chroma >= 1e-10)
        {
            hue = Math.Atan2(bLab, a) * RadiansToDegrees;
            if (hue < 0.0)
                hue += 360.0;
        }

        return new OklchColor(MathHelper.Clamp(lightness, 0.0, 1.0), chroma, hue);
    }

    /// <summary>
    /// Converts OKLCH coordinates back to an sRGB <see cref="MacColor"/> with gamut clamping.
    /// </summary>
    public static MacColor OklchToRgb(double l, double c, double h, byte alpha = 255)
    {
        double clampedL = MathHelper.Clamp(l, 0.0, 1.0);
        double clampedC = Math.Max(0.0, c);
        double normalizedH = NormalizeHue(h);

        // 1. OKLCH to Oklab
        double hRad = normalizedH * DegreesToRadians;
        double a = clampedC * Math.Cos(hRad);
        double bLab = clampedC * Math.Sin(hRad);

        // 2. Oklab to LMS (cube-root domain)
        double lRoot = clampedL + 0.3963377774 * a + 0.2158037573 * bLab;
        double mRoot = clampedL - 0.1055613458 * a - 0.0638541728 * bLab;
        double sRoot = clampedL - 0.0894841775 * a - 1.2914855480 * bLab;

        // 3. Cube back to linear LMS
        double l1 = lRoot * lRoot * lRoot;
        double m1 = mRoot * mRoot * mRoot;
        double s1 = sRoot * sRoot * sRoot;

        // 4. LMS to Linear RGB
        double lr = +4.0767416621 * l1 - 3.3077115913 * m1 + 0.2309699292 * s1;
        double lg = -1.2684380046 * l1 + 2.6097574011 * m1 - 0.3413193965 * s1;
        double lb = -0.0041960863 * l1 - 0.7034186147 * m1 + 1.7076147010 * s1;

        // 5. Linear RGB to sRGB with [0, 1] gamut clamping
        double r = MathHelper.Clamp(LinearToSrgb(lr), 0.0, 1.0);
        double g = MathHelper.Clamp(LinearToSrgb(lg), 0.0, 1.0);
        double b = MathHelper.Clamp(LinearToSrgb(lb), 0.0, 1.0);

        return new MacColor(
            alpha,
            (byte)Math.Round(r * 255.0),
            (byte)Math.Round(g * 255.0),
            (byte)Math.Round(b * 255.0));
    }

    /// <summary>
    /// Adjusts an sRGB color in OKLCH space by lightness, chroma, and hue deltas with an optional chroma ceiling.
    /// </summary>
    public static MacColor Adjust(
        MacColor color,
        double lightnessDelta = 0d,
        double chromaDelta = 0d,
        double hueDelta = 0d,
        double chromaCap = double.PositiveInfinity)
    {
        OklchColor oklch = RgbToOklch(color);

        double l = MathHelper.Clamp(oklch.L + lightnessDelta, 0.0, 1.0);
        double c = Math.Max(0.0, Math.Min(oklch.C + chromaDelta, chromaCap));
        double h = NormalizeHue(oklch.H + hueDelta);

        return OklchToRgb(l, c, h, color.A);
    }

    /// <summary>
    /// Derives the native macOS menu/dropdown selection highlight color from the active accent color.
    /// Light: lightness +0.020, chroma cap 0.175. Dark: lightness -0.110, chroma cap 0.180.
    /// </summary>
    public static MacColor DeriveSelectionHighlight(MacColor accent, bool isDark) =>
        isDark
            ? Adjust(accent, lightnessDelta: -0.110, chromaCap: 0.180)
            : Adjust(accent, lightnessDelta: 0.020, chromaCap: 0.175);

    /// <summary>
    /// Derives the native macOS keyboard focus ring halo color from the active accent color.
    /// Light: lightness -0.03, chroma +0.04, hue +7, opacity 0.35.
    /// Dark: lightness +0.15, hue +3, opacity 0.42.
    /// </summary>
    public static MacColor DeriveFocusRing(MacColor accent, bool isDark) =>
        isDark
            ? Adjust(accent, lightnessDelta: 0.15, chromaDelta: 0.0, hueDelta: 3.0).WithOpacity(0.42)
            : Adjust(accent, lightnessDelta: -0.03, chromaDelta: 0.04, hueDelta: 7.0).WithOpacity(0.35);

    /// <summary>
    /// Derives perceptually balanced Light1, Dark1, and Dark2 accent shades for macOS raised/recessed gradients and pressed states.
    /// </summary>
    public static (MacColor Light1, MacColor Dark1, MacColor Dark2) DeriveAccentShades(MacColor accent)
    {
        MacColor light1 = Adjust(accent, lightnessDelta: 0.08);
        MacColor dark1 = Adjust(accent, lightnessDelta: -0.08);
        MacColor dark2 = Adjust(accent, lightnessDelta: -0.16);
        return (light1, dark1, dark2);
    }

    private static double SrgbToLinear(double c) =>
        c >= 0.04045
            ? Math.Pow((c + 0.055) / 1.055, 2.4)
            : c / 12.92;

    private static double LinearToSrgb(double c) =>
        c >= 0.0031308
            ? 1.055 * Math.Pow(c, 1.0 / 2.4) - 0.055
            : 12.92 * c;

    private static double NormalizeHue(double hue)
    {
        double h = hue % 360.0;
        if (h < 0.0)
            h += 360.0;
        return h;
    }
}
