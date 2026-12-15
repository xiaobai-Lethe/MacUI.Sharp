using System.Globalization;
using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Compatibility;
using MacUI.Sharp.Core;
using MacUI.Sharp.Primitives;
using MacUI.Sharp.Theme;

namespace MacUI.Sharp.Controls;

/// <summary>
/// Authentic Apple macOS continuous or discrete segmented capacity indicator (<c>NSLevelIndicator</c>),
/// automatically shifting across green, yellow/amber, and red semantic thresholds.
/// </summary>
public class MacCapacityIndicator : MacElement
{
    private double _minimum;
    private double _maximum = 100d;
    private double _value = 65d;
    private double _warningThreshold = 0.70d;
    private double _criticalThreshold = 0.90d;
    private bool _isSegmented = true;
    private int _segmentCount = 12;
    private bool _invertThresholds;

    public MacCapacityIndicator(double value = 65d, double maximum = 100d, bool isSegmented = true)
    {
        _maximum = Math.Max(0.0001d, maximum);
        _value = MathHelper.Clamp(value, _minimum, _maximum);
        _isSegmented = isSegmented;
        Height = 14f;
        IsHitTestVisible = false;
    }

    public double Minimum
    {
        get => _minimum;
        set
        {
            _minimum = value;
            if (_maximum < _minimum) _maximum = _minimum;
            _value = MathHelper.Clamp(_value, _minimum, _maximum);
            InvalidateVisual();
        }
    }

    public double Maximum
    {
        get => _maximum;
        set
        {
            _maximum = Math.Max(_minimum, value);
            _value = MathHelper.Clamp(_value, _minimum, _maximum);
            InvalidateVisual();
        }
    }

    public double Value
    {
        get => _value;
        set
        {
            double clamped = MathHelper.Clamp(value, _minimum, _maximum);
            if (MathHelper.Approximately(_value, clamped)) return;
            _value = clamped;
            InvalidateVisual();
        }
    }

    /// <summary>
    /// Normalized threshold (0..1) where the indicator transitions from healthy green to warning yellow.
    /// </summary>
    public double WarningThreshold
    {
        get => _warningThreshold;
        set
        {
            _warningThreshold = MathHelper.Clamp(value, 0d, 1d);
            InvalidateVisual();
        }
    }

    /// <summary>
    /// Normalized threshold (0..1) where the indicator transitions from warning yellow to critical red.
    /// </summary>
    public double CriticalThreshold
    {
        get => _criticalThreshold;
        set
        {
            _criticalThreshold = MathHelper.Clamp(value, 0d, 1d);
            InvalidateVisual();
        }
    }

    /// <summary>
    /// When true (battery style), low levels are red/yellow and high levels are green.
    /// When false (storage/CPU usage style), low levels are green and high levels are yellow/red.
    /// </summary>
    public bool InvertThresholds
    {
        get => _invertThresholds;
        set
        {
            if (_invertThresholds == value) return;
            _invertThresholds = value;
            InvalidateVisual();
        }
    }

    public bool IsSegmented
    {
        get => _isSegmented;
        set
        {
            if (_isSegmented == value) return;
            _isSegmented = value;
            InvalidateVisual();
        }
    }

    public int SegmentCount
    {
        get => _segmentCount;
        set
        {
            int clamped = Math.Max(3, value);
            if (_segmentCount == clamped) return;
            _segmentCount = clamped;
            InvalidateVisual();
        }
    }

    public double NormalizedValue =>
        _maximum > _minimum
            ? MathHelper.Clamp((_value - _minimum) / (_maximum - _minimum), 0d, 1d)
            : 0d;

    public MacColor ResolveStateColor(MacTheme theme)
    {
        double ratio = NormalizedValue;
        if (_invertThresholds)
        {
            if (ratio <= 1.0 - _criticalThreshold)
                return MacSystemColors.SystemRed.Resolve(theme.IsDark);
            if (ratio <= 1.0 - _warningThreshold)
                return MacSystemColors.SystemYellow.Resolve(theme.IsDark);
            return MacSystemColors.SystemGreen.Resolve(theme.IsDark);
        }

        if (ratio >= _criticalThreshold)
            return MacSystemColors.SystemRed.Resolve(theme.IsDark);
        if (ratio >= _warningThreshold)
            return MacSystemColors.SystemYellow.Resolve(theme.IsDark);
        return MacSystemColors.SystemGreen.Resolve(theme.IsDark);
    }

    protected override MacSize MeasureOverride(MacSize availableSize)
    {
        float w = float.IsInfinity(availableSize.Width) ? 200f : availableSize.Width;
        return new MacSize(w, Height ?? 14f);
    }

    protected override void OnRender(IMacCanvas canvas)
    {
        MacTheme theme = EffectiveTheme;
        float barH = Math.Min(Bounds.Height, Height ?? 14f);
        float y = Bounds.Y + (Bounds.Height - barH) * 0.5f;

        MacColor emptyFill = theme.IsDark
            ? MacColor.FromRgba(255, 255, 255, 0.10)
            : MacColor.FromRgba(0, 0, 0, 0.08);
        MacColor emptyStroke = theme.BorderLow;
        MacColor activeColor = ResolveStateColor(theme);

        if (_isSegmented)
        {
            int count = _segmentCount;
            float gap = 3f;
            float segW = Math.Max(3f, (Bounds.Width - gap * (count - 1)) / count);
            int filledCount = (int)Math.Round(NormalizedValue * count);
            MacCornerRadius segCorner = new(Math.Min(3.5f, barH * 0.3f));

            for (int i = 0; i < count; i++)
            {
                float sx = Bounds.X + i * (segW + gap);
                MacRect segRect = new(sx, y, segW, barH);
                bool filled = i < filledCount;

                if (filled)
                {
                    // Per-segment macOS coloring for discrete usage meters
                    MacColor segColor = ResolveSegmentColor(i, count, theme, activeColor);
                    canvas.DrawRoundRect(
                        segRect,
                        segCorner,
                        MacLinearGradientBrush.Vertical(
                            ApplyElementOpacity(segColor.Lighten(10)),
                            ApplyElementOpacity(segColor)),
                        stroke: ApplyElementOpacity(segColor.Darken(18).WithOpacity(0.45)),
                        strokeWidth: 0.75f,
                        squircle: true);
                }
                else
                {
                    canvas.DrawRoundRect(
                        segRect,
                        segCorner,
                        new MacSolidBrush(ApplyElementOpacity(emptyFill)),
                        stroke: ApplyElementOpacity(emptyStroke),
                        strokeWidth: 0.75f,
                        squircle: true);
                }
            }
        }
        else
        {
            MacRect trackRect = new(Bounds.X, y, Bounds.Width, barH);
            MacCornerRadius corner = new(barH * 0.5f);

            canvas.DrawRoundRect(
                trackRect,
                corner,
                new MacSolidBrush(ApplyElementOpacity(emptyFill)),
                stroke: ApplyElementOpacity(emptyStroke),
                strokeWidth: 0.75f,
                squircle: false);

            canvas.DrawShadow(trackRect, corner, theme.ControlRecessedShadow, squircle: false);

            float fillW = (float)(trackRect.Width * NormalizedValue);
            if (fillW > 0.5f)
            {
                MacRect fillRect = new(trackRect.X, trackRect.Y, Math.Max(barH, Math.Min(trackRect.Width, fillW)), barH);
                canvas.DrawRoundRect(
                    fillRect,
                    corner,
                    MacLinearGradientBrush.Vertical(
                        ApplyElementOpacity(activeColor.Lighten(10)),
                        ApplyElementOpacity(activeColor)),
                    squircle: false);
            }
        }
    }

    private MacColor ResolveSegmentColor(int index, int count, MacTheme theme, MacColor overallStateColor)
    {
        if (_invertThresholds)
            return overallStateColor;

        double segPos = (index + 1) / (double)count;
        if (segPos > _criticalThreshold)
            return MacSystemColors.SystemRed.Resolve(theme.IsDark);
        if (segPos > _warningThreshold)
            return MacSystemColors.SystemYellow.Resolve(theme.IsDark);
        return MacSystemColors.SystemGreen.Resolve(theme.IsDark);
    }

    public override MacAccessibilityRole GetAccessibilityRole() => MacAccessibilityRole.ProgressBar;

    public override string GetAccessibilityName()
    {
        if (!string.IsNullOrWhiteSpace(AccessibilityName))
            return AccessibilityName!;
        if (!string.IsNullOrWhiteSpace(Name))
            return Name!;
        return "Capacity";
    }

    public override string? GetAccessibilityValue()
    {
        int percent = (int)Math.Round(NormalizedValue * 100d);
        return string.Format(
            CultureInfo.InvariantCulture,
            "{0:0.##}/{1:0.##} ({2}%)",
            _value,
            _maximum,
            percent);
    }
}
