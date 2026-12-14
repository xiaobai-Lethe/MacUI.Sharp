using MacUI.Sharp.Compatibility;

namespace MacUI.Sharp.Primitives;

/// <summary>
/// Represents an immutable 32-bit ARGB color.
/// </summary>
public readonly record struct MacColor(byte A, byte R, byte G, byte B)
{
    public static MacColor Transparent => new(0, 0, 0, 0);
    public static MacColor Black => new(255, 0, 0, 0);
    public static MacColor White => new(255, 255, 255, 255);

    public static MacColor FromArgb(byte a, byte r, byte g, byte b) => new(a, r, g, b);

    public static MacColor FromRgb(byte r, byte g, byte b) => new(255, r, g, b);

    public static MacColor FromRgba(byte r, byte g, byte b, double opacity)
    {
        byte alpha = (byte)Math.Round(MathHelper.Clamp(opacity, 0d, 1d) * 255d);
        return new MacColor(alpha, r, g, b);
    }

    public static MacColor FromUInt32(uint argb) =>
        new(
            (byte)((argb >> 24) & 0xFF),
            (byte)((argb >> 16) & 0xFF),
            (byte)((argb >> 8) & 0xFF),
            (byte)(argb & 0xFF));

    public static MacColor FromHex(string hex)
    {
        if (string.IsNullOrWhiteSpace(hex))
            throw new ArgumentException("Hex color cannot be null or empty.", nameof(hex));

        string clean = hex.Trim();
        if (clean.StartsWith("#", StringComparison.Ordinal))
            clean = clean.Substring(1);

        if (clean.Length == 6)
        {
            uint rgb = Convert.ToUInt32(clean, 16);
            return FromUInt32(0xFF000000u | rgb);
        }

        if (clean.Length == 8)
        {
            uint argb = Convert.ToUInt32(clean, 16);
            return FromUInt32(argb);
        }

        throw new FormatException($"Invalid hex color format '{hex}'. Expected #RRGGBB or #AARRGGBB.");
    }

    public uint ToUInt32() => ((uint)A << 24) | ((uint)R << 16) | ((uint)G << 8) | B;

    public float Opacity => A / 255f;

    public MacColor WithAlpha(byte alpha) => new(alpha, R, G, B);

    public MacColor WithOpacity(double opacity) =>
        new((byte)Math.Round(MathHelper.Clamp(opacity, 0d, 1d) * 255d), R, G, B);

    public MacColor MultiplyOpacity(double factor) =>
        new((byte)Math.Round(MathHelper.Clamp(Opacity * factor, 0d, 1d) * 255d), R, G, B);

    public static MacColor Lerp(MacColor a, MacColor b, double t)
    {
        double clamped = MathHelper.Clamp(t, 0d, 1d);
        return new MacColor(
            (byte)Math.Round(a.A + (b.A - a.A) * clamped),
            (byte)Math.Round(a.R + (b.R - a.R) * clamped),
            (byte)Math.Round(a.G + (b.G - a.G) * clamped),
            (byte)Math.Round(a.B + (b.B - a.B) * clamped));
    }

    /// <summary>
    /// Porter-Duff SRC-over-DST alpha compositing.
    /// </summary>
    public static MacColor AlphaBlend(MacColor foreground, MacColor background)
    {
        double fa = foreground.A / 255d;
        double ba = background.A / 255d;
        double outA = fa + ba * (1d - fa);
        if (outA <= 0.00001d)
            return Transparent;

        double r = (foreground.R * fa + background.R * ba * (1d - fa)) / outA;
        double g = (foreground.G * fa + background.G * ba * (1d - fa)) / outA;
        double b = (foreground.B * fa + background.B * ba * (1d - fa)) / outA;

        return new MacColor(
            (byte)Math.Round(MathHelper.Clamp(outA, 0d, 1d) * 255d),
            (byte)Math.Round(MathHelper.Clamp(r, 0d, 255d)),
            (byte)Math.Round(MathHelper.Clamp(g, 0d, 255d)),
            (byte)Math.Round(MathHelper.Clamp(b, 0d, 255d)));
    }

    public MacColor Darken(double percent)
    {
        double f = 1d - MathHelper.Clamp(percent, 0d, 100d) / 100d;
        return new MacColor(
            A,
            (byte)Math.Round(R * f),
            (byte)Math.Round(G * f),
            (byte)Math.Round(B * f));
    }

    public MacColor Lighten(double percent)
    {
        double p = MathHelper.Clamp(percent, 0d, 100d) / 100d;
        return new MacColor(
            A,
            (byte)Math.Round(R + (255d - R) * p),
            (byte)Math.Round(G + (255d - G) * p),
            (byte)Math.Round(B + (255d - B) * p));
    }

    public string ToHex(bool includeAlpha = true) =>
        includeAlpha ? $"#{A:X2}{R:X2}{G:X2}{B:X2}" : $"#{R:X2}{G:X2}{B:X2}";
}

public enum MacFontWeight
{
    UltraLight = 100,
    Thin = 200,
    Light = 300,
    Regular = 400,
    Medium = 500,
    SemiBold = 600,
    Bold = 700,
    Heavy = 800,
    Black = 900
}

public enum MacTextAlignment
{
    Start = 0,
    Center = 1,
    End = 2
}

public enum MacVerticalAlignment
{
    Top = 0,
    Center = 1,
    Bottom = 2
}

public enum MacTextTrimming
{
    None = 0,
    CharacterEllipsis = 1,
    WordEllipsis = 2
}

/// <summary>
/// Font posture / slant for text rendering and shaping.
/// </summary>
public enum MacFontSlant
{
    Upright = 0,
    Italic = 1,
    Oblique = 2
}

/// <summary>
/// Composable text decoration flags rendered alongside text runs.
/// </summary>
[Flags]
public enum MacTextDecorations
{
    None = 0,
    Underline = 1,
    Strikethrough = 2,
    Overline = 4
}

/// <summary>
/// Base writing direction for Unicode Bidirectional (UAX #9) text layout.
/// </summary>
public enum MacFlowDirection
{
    Auto = 0,
    LeftToRight = 1,
    RightToLeft = 2
}

/// <summary>
/// Immutable typography styling descriptor for text rendering and measurement.
/// </summary>
public sealed record MacTextStyle(
    string FontFamily,
    float FontSize,
    MacFontWeight Weight = MacFontWeight.Regular,
    float LetterSpacing = 0f,
    float LineHeight = 0f,
    MacColor? Color = null,
    MacTextAlignment Alignment = MacTextAlignment.Start,
    MacVerticalAlignment VerticalAlignment = MacVerticalAlignment.Center,
    MacTextTrimming Trimming = MacTextTrimming.CharacterEllipsis,
    bool WordWrap = false)
{
    /// <summary>
    /// Font slant posture (Upright, Italic, or Oblique).
    /// </summary>
    public MacFontSlant Slant { get; init; } = MacFontSlant.Upright;

    /// <summary>
    /// Text decorations (Underline, Strikethrough, Overline).
    /// </summary>
    public MacTextDecorations Decorations { get; init; } = MacTextDecorations.None;

    /// <summary>
    /// Base Unicode BiDi flow direction (Auto detects from first strong character).
    /// </summary>
    public MacFlowDirection FlowDirection { get; init; } = MacFlowDirection.Auto;

    /// <summary>
    /// Optional comma-separated OpenType feature tags (for example <c>"tnum,liga,zero"</c> or <c>"-liga,+smcp"</c>).
    /// </summary>
    public string? OpenTypeFeatures { get; init; }

    /// <summary>
    /// Optional override color for <see cref="Decorations"/> lines (defaults to text color when <see langword="null"/>).
    /// </summary>
    public MacColor? DecorationColor { get; init; }
}

/// <summary>
/// Represents an outer drop shadow or inner recessed shadow.
/// </summary>
public readonly record struct MacBoxShadow(
    float OffsetX,
    float OffsetY,
    float BlurRadius,
    float Spread,
    MacColor Color,
    bool IsInset = false);

public readonly record struct MacGradientStop(float Offset, MacColor Color);

/// <summary>
/// Base class for fill brushes.
/// </summary>
public abstract record MacBrush;

public sealed record MacSolidBrush(MacColor Color) : MacBrush;

public sealed record MacLinearGradientBrush(
    MacPoint StartPoint,
    MacPoint EndPoint,
    IReadOnlyList<MacGradientStop> Stops) : MacBrush
{
    public static MacLinearGradientBrush Vertical(MacColor top, MacColor bottom) =>
        new(
            new MacPoint(0f, 0f),
            new MacPoint(0f, 1f),
            new[] { new MacGradientStop(0f, top), new MacGradientStop(1f, bottom) });

    public static MacLinearGradientBrush Horizontal(MacColor left, MacColor right) =>
        new(
            new MacPoint(0f, 0f),
            new MacPoint(1f, 0f),
            new[] { new MacGradientStop(0f, left), new MacGradientStop(1f, right) });
}

/// <summary>
/// Normalized radial gradient brush (Center and Radius are in <c>[0..1]</c> relative to target bounds).
/// </summary>
public sealed record MacRadialGradientBrush(
    MacPoint Center,
    float Radius,
    IReadOnlyList<MacGradientStop> Stops) : MacBrush;

/// <summary>
/// Describes a macOS frosted vibrancy or Liquid Glass backdrop material.
/// </summary>
public sealed record MacBackdropBlurStyle(
    float BlurRadius,
    MacColor TintColor,
    MacColor SpecularBorderColor,
    float BorderThickness = 1f,
    float NoiseOpacity = 0.025f,
    MacColor? TopSpecularHighlight = null);

public enum MacCursorType
{
    Arrow = 0,
    Hand = 1,
    IBeam = 2,
    ResizeHorizontal = 3,
    ResizeVertical = 4,
    ResizeNwSe = 5,
    ResizeNeSw = 6
}

public enum MacPathVerb
{
    MoveTo,
    LineTo,
    QuadTo,
    CubicTo,
    Close
}

public readonly record struct MacPathCommand(
    MacPathVerb Verb,
    float X1 = 0f,
    float Y1 = 0f,
    float X2 = 0f,
    float Y2 = 0f,
    float X3 = 0f,
    float Y3 = 0f);

/// <summary>
/// Backend-agnostic 2D vector path builder for icons, checkmarks, and custom shapes.
/// </summary>
public sealed class MacVectorPath
{
    private readonly List<MacPathCommand> _commands = new();

    public IReadOnlyList<MacPathCommand> Commands => _commands;

    public MacVectorPath MoveTo(float x, float y)
    {
        _commands.Add(new MacPathCommand(MacPathVerb.MoveTo, x, y));
        return this;
    }

    public MacVectorPath LineTo(float x, float y)
    {
        _commands.Add(new MacPathCommand(MacPathVerb.LineTo, x, y));
        return this;
    }

    public MacVectorPath QuadTo(float cx, float cy, float x, float y)
    {
        _commands.Add(new MacPathCommand(MacPathVerb.QuadTo, cx, cy, x, y));
        return this;
    }

    public MacVectorPath CubicTo(float cx1, float cy1, float cx2, float cy2, float x, float y)
    {
        _commands.Add(new MacPathCommand(MacPathVerb.CubicTo, cx1, cy1, cx2, cy2, x, y));
        return this;
    }

    public MacVectorPath Close()
    {
        _commands.Add(new MacPathCommand(MacPathVerb.Close));
        return this;
    }
}

/// <summary>
/// Controls Skia text anti-aliasing and grid-fitting behavior for HiDPI / ClearType sharpness.
/// </summary>
public enum MacTextRenderingMode
{
    /// <summary>
    /// Recommended default: ClearType LCD subpixel anti-aliasing with normal hinting and physical pixel snapping.
    /// </summary>
    Auto = 0,

    /// <summary>
    /// Crisp Windows ClearType subpixel rendering with full grid-fitting (similar to AntdUI ClearTypeGridFit).
    /// </summary>
    ClearTypeGridFit = 1,

    /// <summary>
    /// Grayscale anti-aliasing with normal grid-fitting (avoids LCD color fringing on translucent surfaces).
    /// </summary>
    AntiAliasGridFit = 2,

    /// <summary>
    /// Smooth grayscale anti-aliasing with slight hinting for soft Apple-style glyph outlines.
    /// </summary>
    SmoothAntiAlias = 3
}
