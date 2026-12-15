using System.Globalization;
using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Animation;
using MacUI.Sharp.Compatibility;
using MacUI.Sharp.Core;
using MacUI.Sharp.Primitives;
using MacUI.Sharp.Theme;

namespace MacUI.Sharp.Controls;

/// <summary>
/// Semantic trend direction indicator rendered as a tinted Apple status pill in <see cref="MacStatistic"/>.
/// </summary>
public enum MacTrendDirection
{
    None = 0,
    Up = 1,
    Down = 2
}

/// <summary>
/// Apple Health and Activity Monitor inspired KPI metric block featuring a crisp LargeTitle numeric readout,
/// RK4 spring-animated value transitions, subtle caption header with optional SF glyph badge,
/// and semantic Apple green/red trend pill.
/// </summary>
public sealed class MacStatistic : MacElement
{
    private const float IconBadgeSize = 22f;
    private const float IconGap = 8f;
    private const float HeaderRowHeight = 22f;
    private const float HeaderValueGap = 6f;
    private const float ValueRowHeight = 34f;
    private const float TrendTopGap = 8f;
    private const float TrendPillHeight = 20f;
    private const float TrendArrowSize = 9f;

    private readonly SpringAnimation _animatedValue;
    private string _title;
    private double _value;
    private string? _prefix;
    private string? _suffix;
    private int _decimalPlaces;
    private string? _trendText;
    private MacTrendDirection _trendDirection = MacTrendDirection.None;
    private MacIconGlyph _icon = MacIconGlyph.None;
    private MacColor? _accentColor;

    public MacStatistic(
        string title = "",
        double value = 0d,
        string? prefix = null,
        string? suffix = null)
    {
        _title = title ?? string.Empty;
        _value = SanitizeNumeric(value);
        _prefix = prefix;
        _suffix = suffix;
        _animatedValue = new SpringAnimation(MacSprings.Smooth, _value);
        Padding = new MacThickness(4f);
        IsHitTestVisible = false;
    }

    /// <summary>
    /// Caption label describing the KPI metric.
    /// </summary>
    public string Title
    {
        get => _title;
        set
        {
            string next = value ?? string.Empty;
            if (string.Equals(_title, next, StringComparison.Ordinal)) return;
            _title = next;
            InvalidateMeasure();
            InvalidateVisual();
        }
    }

    /// <summary>
    /// Target numeric value of the metric. Assigning this property updates immediately;
    /// use <see cref="SetValue(double, bool)"/> to smoothly animate transitions.
    /// </summary>
    public double Value
    {
        get => _value;
        set => SetValue(value, animate: false);
    }

    /// <summary>
    /// Optional leading unit or currency symbol (e.g. "$", "+").
    /// </summary>
    public string? Prefix
    {
        get => _prefix;
        set
        {
            if (string.Equals(_prefix, value, StringComparison.Ordinal)) return;
            _prefix = value;
            InvalidateMeasure();
            InvalidateVisual();
        }
    }

    /// <summary>
    /// Optional trailing unit or suffix (e.g. "%", "ms", " GB").
    /// </summary>
    public string? Suffix
    {
        get => _suffix;
        set
        {
            if (string.Equals(_suffix, value, StringComparison.Ordinal)) return;
            _suffix = value;
            InvalidateMeasure();
            InvalidateVisual();
        }
    }

    /// <summary>
    /// Number of fractional digits formatted in the numeric readout (clamped to 0..10).
    /// </summary>
    public int DecimalPlaces
    {
        get => _decimalPlaces;
        set
        {
            int clamped = MathHelper.Clamp(value, 0, 10);
            if (_decimalPlaces == clamped) return;
            _decimalPlaces = clamped;
            InvalidateMeasure();
            InvalidateVisual();
        }
    }

    /// <summary>
    /// Optional delta/trend callout text rendered inside the semantic pill (e.g. "+12.4%").
    /// </summary>
    public string? TrendText
    {
        get => _trendText;
        set
        {
            if (string.Equals(_trendText, value, StringComparison.Ordinal)) return;
            _trendText = value;
            InvalidateMeasure();
            InvalidateVisual();
        }
    }

    /// <summary>
    /// Semantic direction controlling trend arrow geometry and Apple green/red pill tinting.
    /// </summary>
    public MacTrendDirection TrendDirection
    {
        get => _trendDirection;
        set
        {
            if (_trendDirection == value) return;
            _trendDirection = value;
            InvalidateMeasure();
            InvalidateVisual();
        }
    }

    /// <summary>
    /// Optional SF Symbols-inspired icon rendered in a tinted squircle medallion beside the title.
    /// </summary>
    public MacIconGlyph Icon
    {
        get => _icon;
        set
        {
            if (_icon == value) return;
            _icon = value;
            InvalidateMeasure();
            InvalidateVisual();
        }
    }

    /// <summary>
    /// Optional category accent color (Apple Health style). Defaults to <see cref="MacTheme.AccentColor"/>.
    /// </summary>
    public MacColor? AccentColor
    {
        get => _accentColor;
        set
        {
            if (_accentColor == value) return;
            _accentColor = value;
            InvalidateVisual();
        }
    }

    /// <summary>
    /// Underlying RK4 spring animation driving smooth numeric readout transitions.
    /// </summary>
    public SpringAnimation AnimatedValue => _animatedValue;

    /// <summary>
    /// Current formatted readout string including <see cref="Prefix"/> and <see cref="Suffix"/>.
    /// </summary>
    public string FormattedValue => FormatNumber(_animatedValue.Value);

    /// <summary>
    /// Updates the KPI value, optionally transitioning smoothly with Apple spring physics.
    /// </summary>
    public void SetValue(double newValue, bool animate = true)
    {
        double clean = SanitizeNumeric(newValue);
        _value = clean;

        if (animate)
        {
            _animatedValue.SetTarget(clean);
        }
        else
        {
            _animatedValue.SnapTo(clean);
        }

        InvalidateMeasure();
        InvalidateVisual();
    }

    public override bool HasActiveAnimation => !_animatedValue.IsSettled || base.HasActiveAnimation;

    public override void OnAnimationTick(double deltaTime)
    {
        if (!_animatedValue.IsSettled)
        {
            _animatedValue.Step(deltaTime);
            InvalidateVisual();
        }
    }

    protected override MacSize MeasureOverride(MacSize availableSize)
    {
        MacTheme theme = EffectiveTheme;
        bool hasHeader = !string.IsNullOrWhiteSpace(_title) || _icon != MacIconGlyph.None;
        bool hasTrend = HasTrendPill();

        float headerW = 0f;
        if (hasHeader)
        {
            if (_icon != MacIconGlyph.None)
            {
                headerW += IconBadgeSize + IconGap;
            }
            else if (_accentColor.HasValue)
            {
                headerW += 9f;
            }

            if (!string.IsNullOrWhiteSpace(_title))
            {
                headerW += MacTextMetrics.MeasureSingleLineWidth(_title, CreateTitleStyle(theme));
            }
        }

        // Measure target formatted value so layout never jitters during spring roll-up
        string targetDisplay = FormatNumber(_value);
        float valueW = MacTextMetrics.MeasureSingleLineWidth(targetDisplay, CreateValueStyle(theme));

        float trendW = hasTrend ? MeasureTrendPillWidth(theme) : 0f;
        float contentW = Math.Max(Math.Max(headerW, valueW), trendW);

        float contentH = ValueRowHeight;
        if (hasHeader)
        {
            contentH += HeaderRowHeight + HeaderValueGap;
        }
        if (hasTrend)
        {
            contentH += TrendTopGap + TrendPillHeight;
        }

        float desiredW = contentW + Padding.Horizontal;
        if (!float.IsInfinity(availableSize.Width) && availableSize.Width > desiredW)
        {
            desiredW = availableSize.Width;
        }

        return new MacSize((float)Math.Ceiling(desiredW), (float)Math.Ceiling(contentH + Padding.Vertical));
    }

    protected override void OnRender(IMacCanvas canvas)
    {
        if (Bounds.IsEmpty)
            return;

        MacTheme theme = EffectiveTheme;
        MacRect inner = Bounds.Deflate(Padding);
        if (inner.IsEmpty)
            return;

        MacColor resolvedAccent = _accentColor ?? theme.AccentColor;
        float y = inner.Y;

        bool hasTitle = !string.IsNullOrWhiteSpace(_title);
        bool hasIcon = _icon != MacIconGlyph.None;

        // 1. Header row (Icon medallion / category pill + subtle caption title)
        if (hasTitle || hasIcon)
        {
            float textX = inner.X;
            if (hasIcon)
            {
                MacRect badgeRect = new(inner.X, y, IconBadgeSize, IconBadgeSize);
                MacCornerRadius badgeCorner = new(theme.IsLiquidGlass ? 7f : 6f);
                MacColor badgeFill = resolvedAccent.WithOpacity(theme.IsDark ? 0.22 : 0.13);
                MacColor badgeStroke = resolvedAccent.WithOpacity(theme.IsDark ? 0.34 : 0.22);

                canvas.DrawRoundRect(
                    badgeRect,
                    badgeCorner,
                    new MacSolidBrush(ApplyElementOpacity(badgeFill)),
                    stroke: ApplyElementOpacity(badgeStroke),
                    strokeWidth: 0.75f,
                    squircle: true);

                MacGlyphPaths.DrawGlyph(
                    canvas,
                    _icon,
                    badgeRect.Deflate(4.5f),
                    ApplyElementOpacity(resolvedAccent),
                    strokeWidth: 1.6f);

                textX = badgeRect.Right + IconGap;
            }
            else if (_accentColor.HasValue)
            {
                // Apple Health category vertical accent bar when no icon glyph is chosen
                MacRect barRect = new(inner.X, y + (HeaderRowHeight - 12f) * 0.5f, 3f, 12f);
                canvas.DrawRoundRect(
                    barRect,
                    new MacCornerRadius(1.5f),
                    new MacSolidBrush(ApplyElementOpacity(resolvedAccent)),
                    squircle: false);
                textX = barRect.Right + 6f;
            }

            if (hasTitle)
            {
                MacTextStyle titleStyle = CreateTitleStyle(theme);
                MacRect titleRect = new(textX, y, Math.Max(0f, inner.Right - textX), HeaderRowHeight);
                canvas.DrawText(_title, titleRect, titleStyle);
            }

            y += HeaderRowHeight + HeaderValueGap;
        }

        // 2. LargeTitle KPI numeric readout
        string displayValue = FormattedValue;
        MacTextStyle valueStyle = CreateValueStyle(theme);
        MacRect valueRect = new(inner.X, y, inner.Width, ValueRowHeight);
        canvas.DrawText(displayValue, valueRect, valueStyle);
        y += ValueRowHeight;

        // 3. Semantic Apple green/red/neutral trend pill
        if (HasTrendPill())
        {
            y += TrendTopGap;
            DrawTrendPill(canvas, theme, new MacPoint(inner.X, y), inner.Width);
        }
    }

    private void DrawTrendPill(IMacCanvas canvas, MacTheme theme, MacPoint origin, float maxWidth)
    {
        float pillW = Math.Min(maxWidth, MeasureTrendPillWidth(theme));
        if (pillW <= 8f)
            return;

        MacRect pillRect = new(origin.X, origin.Y, pillW, TrendPillHeight);
        MacCornerRadius pillCorner = new(TrendPillHeight * 0.5f);

        (MacColor pillBg, MacColor pillBorder, MacColor fgColor) = ResolveTrendColors(theme);

        canvas.DrawRoundRect(
            pillRect,
            pillCorner,
            new MacSolidBrush(ApplyElementOpacity(pillBg)),
            stroke: ApplyElementOpacity(pillBorder),
            strokeWidth: 0.75f,
            squircle: false);

        float cursorX = pillRect.X + 7f;
        if (_trendDirection != MacTrendDirection.None)
        {
            MacRect arrowRect = new(
                cursorX,
                pillRect.CenterY - TrendArrowSize * 0.5f,
                TrendArrowSize,
                TrendArrowSize);
            DrawTrendArrow(canvas, arrowRect, _trendDirection == MacTrendDirection.Up, ApplyElementOpacity(fgColor));
            cursorX = arrowRect.Right + 4f;
        }

        if (!string.IsNullOrWhiteSpace(_trendText))
        {
            MacTextStyle trendStyle = CreateTrendTextStyle(theme, ApplyElementOpacity(fgColor));
            float textW = Math.Max(0f, pillRect.Right - 7f - cursorX);
            canvas.DrawText(_trendText!, new MacRect(cursorX, pillRect.Y, textW, pillRect.Height), trendStyle);
        }
    }

    private static void DrawTrendArrow(IMacCanvas canvas, MacRect rect, bool isUp, MacColor color)
    {
        var path = new MacVectorPath();
        float l = rect.Left + 1.2f;
        float r = rect.Right - 1.2f;
        float t = rect.Top + 1.4f;
        float b = rect.Bottom - 1.4f;

        if (isUp)
        {
            // Diagonal up-right Apple Stocks / Health trend arrow
            path.MoveTo(l, b);
            path.LineTo(r, t);
            path.MoveTo(r - 4.2f, t);
            path.LineTo(r, t);
            path.LineTo(r, t + 4.2f);
        }
        else
        {
            // Diagonal down-right trend arrow
            path.MoveTo(l, t);
            path.LineTo(r, b);
            path.MoveTo(r - 4.2f, b);
            path.LineTo(r, b);
            path.LineTo(r, b - 4.2f);
        }

        canvas.DrawPath(path, fill: null, stroke: color, strokeWidth: 1.55f, roundCap: true);
    }

    private (MacColor Bg, MacColor Border, MacColor Foreground) ResolveTrendColors(MacTheme theme)
    {
        switch (_trendDirection)
        {
            case MacTrendDirection.Up:
            {
                MacColor green = MacSystemColors.SystemGreen.Resolve(theme.IsDark);
                MacColor fg = theme.IsDark ? green.Lighten(10) : green.Darken(28);
                return (
                    green.WithOpacity(theme.IsDark ? 0.20 : 0.14),
                    green.WithOpacity(theme.IsDark ? 0.34 : 0.25),
                    fg);
            }

            case MacTrendDirection.Down:
            {
                MacColor red = MacSystemColors.SystemRed.Resolve(theme.IsDark);
                MacColor fg = theme.IsDark ? red.Lighten(12) : red.Darken(18);
                return (
                    red.WithOpacity(theme.IsDark ? 0.20 : 0.13),
                    red.WithOpacity(theme.IsDark ? 0.34 : 0.24),
                    fg);
            }

            default:
            {
                MacColor bg = theme.IsDark
                    ? MacColor.FromRgba(255, 255, 255, 0.10)
                    : MacColor.FromRgba(0, 0, 0, 0.06);
                return (bg, theme.BorderLow, theme.SecondaryLabelColor);
            }
        }
    }

    private bool HasTrendPill() =>
        !string.IsNullOrWhiteSpace(_trendText) || _trendDirection != MacTrendDirection.None;

    private float MeasureTrendPillWidth(MacTheme theme)
    {
        float w = 14f; // horizontal capsule padding (7px each side)
        bool hasArrow = _trendDirection != MacTrendDirection.None;
        bool hasText = !string.IsNullOrWhiteSpace(_trendText);

        if (hasArrow)
            w += TrendArrowSize;
        if (hasArrow && hasText)
            w += 4f;
        if (hasText)
        {
            MacTextStyle style = CreateTrendTextStyle(theme, theme.LabelColor);
            w += (float)Math.Ceiling(MacTextMetrics.MeasureSingleLineWidth(_trendText!, style));
        }

        return Math.Max(24f, w);
    }

    private string FormatNumber(double value)
    {
        double clean = SanitizeNumeric(value);
        double rounded = Math.Round(clean, _decimalPlaces, MidpointRounding.AwayFromZero);
        if (Math.Abs(rounded) < Math.Pow(10.0, -(_decimalPlaces + 1)))
        {
            rounded = 0d;
        }

        string format = "N" + _decimalPlaces.ToString(CultureInfo.InvariantCulture);
        string numStr = rounded.ToString(format, CultureInfo.InvariantCulture);
        return string.Concat(_prefix ?? string.Empty, numStr, _suffix ?? string.Empty);
    }

    private static double SanitizeNumeric(double value) =>
        double.IsNaN(value) || double.IsInfinity(value) ? 0d : value;

    private MacTextStyle CreateTitleStyle(MacTheme theme) =>
        theme.Typography.Subheadline with
        {
            FontSize = 11.5f,
            Weight = MacFontWeight.SemiBold,
            LetterSpacing = 0.22f,
            Color = ApplyElementOpacity(theme.SecondaryLabelColor),
            Alignment = MacTextAlignment.Start,
            VerticalAlignment = MacVerticalAlignment.Center
        };

    private MacTextStyle CreateValueStyle(MacTheme theme) =>
        theme.Typography.LargeTitle with
        {
            FontFamily = "SF Pro Display",
            FontSize = 28f,
            Weight = MacFontWeight.Bold,
            LetterSpacing = -0.45f,
            LineHeight = 34f,
            Color = ApplyElementOpacity(theme.LabelColor),
            Alignment = MacTextAlignment.Start,
            VerticalAlignment = MacVerticalAlignment.Center,
            Trimming = MacTextTrimming.CharacterEllipsis
        };

    private static MacTextStyle CreateTrendTextStyle(MacTheme theme, MacColor color) =>
        theme.Typography.Caption2 with
        {
            FontSize = 11f,
            Weight = MacFontWeight.SemiBold,
            LetterSpacing = 0.02f,
            Color = color,
            Alignment = MacTextAlignment.Start,
            VerticalAlignment = MacVerticalAlignment.Center,
            Trimming = MacTextTrimming.None
        };

    public override MacAccessibilityRole GetAccessibilityRole() => MacAccessibilityRole.Text;

    public override string GetAccessibilityName()
    {
        if (!string.IsNullOrWhiteSpace(AccessibilityName))
            return AccessibilityName!;
        if (!string.IsNullOrWhiteSpace(_title))
            return _title;
        if (!string.IsNullOrWhiteSpace(Name))
            return Name!;
        return "Statistic";
    }

    public override string? GetAccessibilityValue() => FormattedValue;
}
