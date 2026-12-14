using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Compatibility;
using MacUI.Sharp.Core;
using MacUI.Sharp.Facades;
using MacUI.Sharp.Primitives;
using MacUI.Sharp.Theme;

namespace MacUI.Sharp.Controls;

/// <summary>
/// Sleek 6px Apple macOS capsule progress indicator supporting determinate progress and
/// fluid animated indeterminate sweep.
/// </summary>
public class MacProgressBar : MacElement
{
    private double _minimum;
    private double _maximum = 100d;
    private double _value = 40d;
    private bool _isIndeterminate;
    private double _indeterminatePhase;
    private double _frameAccumulator;

    public MacProgressBar(double value = 0d, double maximum = 100d)
    {
        _maximum = Math.Max(0.0001d, maximum);
        _value = MathHelper.Clamp(value, _minimum, _maximum);
        Height = 6f;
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

    public bool IsIndeterminate
    {
        get => _isIndeterminate;
        set
        {
            if (_isIndeterminate == value) return;
            _isIndeterminate = value;
            _frameAccumulator = 0.0;
            InvalidateVisual();
        }
    }

    public float Progress =>
        _maximum > _minimum
            ? (float)MathHelper.Clamp((_value - _minimum) / (_maximum - _minimum), 0d, 1d)
            : 0f;

    public override bool HasActiveAnimation => (_isIndeterminate && IsVisible) || base.HasActiveAnimation;

    public override double? GetNextAnimationWakeDelaySeconds()
    {
        if (!_isIndeterminate || !IsVisible)
            return null;

        double interval = MacPerformancePolicy.GetLowFrequencyAnimationIntervalSeconds(MacConfig.PerformanceMode);
        return ComputePeriodicWakeDelay(_frameAccumulator, interval, minDelaySeconds: 0.008);
    }

    public override void OnAnimationTick(double deltaTime)
    {
        if (!_isIndeterminate || !IsVisible || double.IsNaN(deltaTime) || double.IsInfinity(deltaTime) || deltaTime <= 0.0)
            return;

        _indeterminatePhase = (_indeterminatePhase + deltaTime * 0.85) % 1.0;

        double interval = MacPerformancePolicy.GetLowFrequencyAnimationIntervalSeconds(MacConfig.PerformanceMode);
        _frameAccumulator += deltaTime;
        if (_frameAccumulator >= interval)
        {
            _frameAccumulator %= interval;
            InvalidateVisual();
        }
    }

    protected override MacSize MeasureOverride(MacSize availableSize)
    {
        float w = float.IsInfinity(availableSize.Width) ? 200f : availableSize.Width;
        return new MacSize(w, Height ?? 6f);
    }

    protected override void OnRender(IMacCanvas canvas)
    {
        MacTheme theme = EffectiveTheme;
        float barH = Math.Min(Bounds.Height, Height ?? 6f);
        MacRect trackRect = new(Bounds.X, Bounds.Y + (Bounds.Height - barH) * 0.5f, Bounds.Width, barH);
        MacCornerRadius radius = new(barH * 0.5f);

        // Recessed capsule track
        MacColor trackBg = theme.IsDark
            ? MacColor.FromRgba(255, 255, 255, 0.14)
            : MacColor.FromRgba(0, 0, 0, 0.10);

        canvas.DrawRoundRect(trackRect, radius, new MacSolidBrush(ApplyElementOpacity(trackBg)), squircle: false);
        canvas.DrawShadow(trackRect, radius, theme.ControlRecessedShadow, squircle: false);

        MacBrush fillBrush = MacLinearGradientBrush.Vertical(
            ApplyElementOpacity(theme.AccentLight),
            ApplyElementOpacity(theme.AccentColor));

        if (_isIndeterminate)
        {
            canvas.Save();
            canvas.ClipRoundRect(trackRect, radius, squircle: false);

            float pulseW = Math.Max(barH * 3f, trackRect.Width * 0.34f);
            float travel = trackRect.Width + pulseW;
            // Smooth ease-in-out sweep
            double p = _indeterminatePhase;
            double eased = p < 0.5 ? 2.0 * p * p : 1.0 - Math.Pow(-2.0 * p + 2.0, 2.0) * 0.5;
            float x = trackRect.X - pulseW + (float)(travel * eased);

            MacRect sweepRect = new(x, trackRect.Y, pulseW, barH);
            canvas.DrawRoundRect(sweepRect, radius, fillBrush, squircle: false);

            canvas.Restore();
        }
        else
        {
            float fillW = trackRect.Width * Progress;
            if (fillW > 0.5f)
            {
                float clampedW = Math.Min(trackRect.Width, Math.Max(barH, fillW));
                MacRect fillRect = new(trackRect.X, trackRect.Y, clampedW, barH);
                canvas.DrawRoundRect(fillRect, radius, fillBrush, squircle: false);
            }
        }
    }

    public override MacAccessibilityRole GetAccessibilityRole() => MacAccessibilityRole.ProgressBar;

    public override string? GetAccessibilityValue() =>
        _isIndeterminate
            ? "Indeterminate"
            : ((int)Math.Round(Progress * 100f)).ToString(System.Globalization.CultureInfo.InvariantCulture) + "%";
}
