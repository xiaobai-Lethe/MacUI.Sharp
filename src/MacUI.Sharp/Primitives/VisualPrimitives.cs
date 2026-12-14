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
    ResizeNeSw = 6,
    Crosshair = 7,
    Wait = 8,
    NotAllowed = 9,
    Grab = 10,
    Grabbing = 11,
    Move = 12,
    Help = 13,
    ZoomIn = 14,
    ZoomOut = 15
}

public enum MacPathFillRule
{
    NonZero = 0,
    EvenOdd = 1
}

public enum MacStrokeCap
{
    Butt = 0,
    Round = 1,
    Square = 2
}

public enum MacStrokeJoin
{
    Miter = 0,
    Round = 1,
    Bevel = 2
}

public enum MacBlendMode
{
    SrcOver = 0,
    Multiply = 1,
    Screen = 2,
    Overlay = 3,
    Darken = 4,
    Lighten = 5,
    Plus = 6,
    SrcIn = 7,
    DstIn = 8,
    SrcOut = 9,
    DstOut = 10,
    Clear = 11
}

/// <summary>
/// Full 2D affine transformation matrix following standard SVG/CSS convention:
/// <c>x' = M11*x + M21*y + OffsetX</c>, <c>y' = M12*x + M22*y + OffsetY</c>
/// (corresponding to SVG <c>matrix(a=M11, b=M12, c=M21, d=M22, e=OffsetX, f=OffsetY)</c>).
/// </summary>
public readonly record struct MacMatrix2D(
    float M11,
    float M12,
    float M21,
    float M22,
    float OffsetX,
    float OffsetY)
{
    public static MacMatrix2D Identity => new(1f, 0f, 0f, 1f, 0f, 0f);

    public bool IsIdentity =>
        Math.Abs(M11 - 1f) < 0.0001f &&
        Math.Abs(M12) < 0.0001f &&
        Math.Abs(M21) < 0.0001f &&
        Math.Abs(M22 - 1f) < 0.0001f &&
        Math.Abs(OffsetX) < 0.0001f &&
        Math.Abs(OffsetY) < 0.0001f;

    public static MacMatrix2D CreateTranslation(float dx, float dy) =>
        new(1f, 0f, 0f, 1f, dx, dy);

    public static MacMatrix2D CreateScale(float sx, float sy) =>
        new(sx, 0f, 0f, sy, 0f, 0f);

    public static MacMatrix2D CreateRotation(float degrees)
    {
        double rad = degrees * (Math.PI / 180.0);
        float cos = (float)Math.Cos(rad);
        float sin = (float)Math.Sin(rad);
        return new MacMatrix2D(cos, sin, -sin, cos, 0f, 0f);
    }

    public static MacMatrix2D CreateSkewX(float degrees) =>
        new(1f, 0f, (float)Math.Tan(degrees * (Math.PI / 180.0)), 1f, 0f, 0f);

    public static MacMatrix2D CreateSkewY(float degrees) =>
        new(1f, (float)Math.Tan(degrees * (Math.PI / 180.0)), 0f, 1f, 0f, 0f);

    public MacPoint TransformPoint(MacPoint point) =>
        new(M11 * point.X + M21 * point.Y + OffsetX, M12 * point.X + M22 * point.Y + OffsetY);

    public static MacMatrix2D Multiply(MacMatrix2D left, MacMatrix2D right) =>
        new(
            left.M11 * right.M11 + left.M21 * right.M12,
            left.M12 * right.M11 + left.M22 * right.M12,
            left.M11 * right.M21 + left.M21 * right.M22,
            left.M12 * right.M21 + left.M22 * right.M22,
            left.M11 * right.OffsetX + left.M21 * right.OffsetY + left.OffsetX,
            left.M12 * right.OffsetX + left.M22 * right.OffsetY + left.OffsetY);
}

/// <summary>
/// Full vector stroke styling supporting line cap, join, miter limit, dash patterns, and solid/gradient stroke brushes.
/// </summary>
public sealed record MacStrokeStyle(
    float Width = 1f,
    MacStrokeCap Cap = MacStrokeCap.Round,
    MacStrokeJoin Join = MacStrokeJoin.Round,
    float MiterLimit = 4f,
    float[]? DashPattern = null,
    float DashPhase = 0f,
    MacBrush? Brush = null);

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
/// Backend-agnostic 2D vector path builder for icons, checkmarks, SVG paths, and custom shapes.
/// </summary>
public sealed class MacVectorPath
{
    private readonly List<MacPathCommand> _commands = new();
    private MacPathFillRule _fillRule = MacPathFillRule.NonZero;

    public IReadOnlyList<MacPathCommand> Commands => _commands;

    /// <summary>
    /// Fill winding rule (<see cref="MacPathFillRule.NonZero"/> or <see cref="MacPathFillRule.EvenOdd"/>).
    /// </summary>
    public MacPathFillRule FillRule
    {
        get => _fillRule;
        set
        {
            if (_fillRule == value) return;
            _fillRule = value;
            Version++;
        }
    }

    /// <summary>
    /// Monotonically incremented whenever geometry commands or <see cref="FillRule"/> change,
    /// enabling backends such as <c>SkiaMacCanvas</c> to cache compiled native paths with zero per-frame allocations.
    /// </summary>
    public int Version { get; private set; }

    public MacVectorPath MoveTo(float x, float y)
    {
        _commands.Add(new MacPathCommand(MacPathVerb.MoveTo, x, y));
        Version++;
        return this;
    }

    public MacVectorPath LineTo(float x, float y)
    {
        _commands.Add(new MacPathCommand(MacPathVerb.LineTo, x, y));
        Version++;
        return this;
    }

    public MacVectorPath QuadTo(float cx, float cy, float x, float y)
    {
        _commands.Add(new MacPathCommand(MacPathVerb.QuadTo, cx, cy, x, y));
        Version++;
        return this;
    }

    public MacVectorPath CubicTo(float cx1, float cy1, float cx2, float cy2, float x, float y)
    {
        _commands.Add(new MacPathCommand(MacPathVerb.CubicTo, cx1, cy1, cx2, cy2, x, y));
        Version++;
        return this;
    }

    public MacVectorPath Close()
    {
        _commands.Add(new MacPathCommand(MacPathVerb.Close));
        Version++;
        return this;
    }

    public MacVectorPath Clear()
    {
        if (_commands.Count > 0)
        {
            _commands.Clear();
            Version++;
        }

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
