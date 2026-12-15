using System.Globalization;
using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Compatibility;
using MacUI.Sharp.Core;
using MacUI.Sharp.Primitives;
using MacUI.Sharp.Theme;

namespace MacUI.Sharp.Controls;

/// <summary>
/// Dual-thumb Apple macOS range slider with a 4px recessed pill track, accent active span between thumbs,
/// two elevated shadowed circular white thumbs, non-crossing pointer drag, and keyboard adjustment.
/// </summary>
public class MacRangeSlider : MacElement
{
    private enum ActiveThumb
    {
        None = 0,
        Lower = 1,
        Upper = 2
    }

    private double _minimum;
    private double _maximum = 100d;
    private double _lowerValue = 25d;
    private double _upperValue = 75d;
    private double _minimumSeparation;
    private ControlSize _size = ControlSize.Regular;

    private ActiveThumb _draggingThumb = ActiveThumb.None;
    private ActiveThumb _focusedThumb = ActiveThumb.Lower;

    public event Action<double, double>? RangeChanged;

    public MacRangeSlider(
        double minimum = 0d,
        double maximum = 100d,
        double lowerValue = 25d,
        double upperValue = 75d)
    {
        _minimum = minimum;
        _maximum = Math.Max(minimum + 0.0001d, maximum);
        double clampedLower = MathHelper.Clamp(lowerValue, _minimum, _maximum);
        double clampedUpper = MathHelper.Clamp(upperValue, clampedLower, _maximum);
        _lowerValue = clampedLower;
        _upperValue = clampedUpper;

        IsFocusable = true;
        Cursor = MacCursorType.Hand;
    }

    public double Minimum
    {
        get => _minimum;
        set
        {
            if (MathHelper.Approximately(_minimum, value)) return;
            _minimum = value;
            if (_maximum < _minimum) _maximum = _minimum;
            EnforceInvariants(raiseIfChanged: true);
            InvalidateVisual();
        }
    }

    public double Maximum
    {
        get => _maximum;
        set
        {
            double nextMax = Math.Max(_minimum, value);
            if (MathHelper.Approximately(_maximum, nextMax)) return;
            _maximum = nextMax;
            EnforceInvariants(raiseIfChanged: true);
            InvalidateVisual();
        }
    }

    public double LowerValue
    {
        get => _lowerValue;
        set
        {
            double maxAllowed = Math.Max(_minimum, _upperValue - _minimumSeparation);
            double clamped = MathHelper.Clamp(value, _minimum, maxAllowed);
            if (MathHelper.Approximately(_lowerValue, clamped)) return;
            _lowerValue = clamped;
            InvalidateVisual();
            RangeChanged?.Invoke(_lowerValue, _upperValue);
        }
    }

    public double UpperValue
    {
        get => _upperValue;
        set
        {
            double minAllowed = Math.Min(_maximum, _lowerValue + _minimumSeparation);
            double clamped = MathHelper.Clamp(value, minAllowed, _maximum);
            if (MathHelper.Approximately(_upperValue, clamped)) return;
            _upperValue = clamped;
            InvalidateVisual();
            RangeChanged?.Invoke(_lowerValue, _upperValue);
        }
    }

    /// <summary>
    /// Optional minimum separation enforced between <see cref="LowerValue"/> and <see cref="UpperValue"/>.
    /// </summary>
    public double MinimumSeparation
    {
        get => _minimumSeparation;
        set
        {
            double clamped = Math.Max(0d, value);
            if (MathHelper.Approximately(_minimumSeparation, clamped)) return;
            _minimumSeparation = clamped;
            EnforceInvariants(raiseIfChanged: true);
            InvalidateVisual();
        }
    }

    public ControlSize Size
    {
        get => _size;
        set
        {
            if (_size == value) return;
            _size = value;
            InvalidateMeasure();
            InvalidateVisual();
        }
    }

    public float NormalizedLower =>
        _maximum > _minimum
            ? (float)MathHelper.Clamp((_lowerValue - _minimum) / (_maximum - _minimum), 0d, 1d)
            : 0f;

    public float NormalizedUpper =>
        _maximum > _minimum
            ? (float)MathHelper.Clamp((_upperValue - _minimum) / (_maximum - _minimum), 0d, 1d)
            : 1f;

    /// <summary>
    /// Updates both range endpoints atomically, clamping to valid bounds without crossing and raising <see cref="RangeChanged"/> once.
    /// </summary>
    public void SetRange(double lower, double upper)
    {
        double clampedLower = MathHelper.Clamp(Math.Min(lower, upper), _minimum, _maximum);
        double clampedUpper = MathHelper.Clamp(Math.Max(lower, upper), clampedLower, _maximum);

        if (clampedUpper - clampedLower < _minimumSeparation)
        {
            clampedUpper = Math.Min(_maximum, clampedLower + _minimumSeparation);
            clampedLower = Math.Max(_minimum, clampedUpper - _minimumSeparation);
        }

        bool changed = !MathHelper.Approximately(_lowerValue, clampedLower) ||
                       !MathHelper.Approximately(_upperValue, clampedUpper);
        if (!changed)
            return;

        _lowerValue = clampedLower;
        _upperValue = clampedUpper;
        InvalidateVisual();
        RangeChanged?.Invoke(_lowerValue, _upperValue);
    }

    private void EnforceInvariants(bool raiseIfChanged)
    {
        double prevLower = _lowerValue;
        double prevUpper = _upperValue;

        _lowerValue = MathHelper.Clamp(_lowerValue, _minimum, _maximum);
        _upperValue = MathHelper.Clamp(_upperValue, _lowerValue, _maximum);

        if (_upperValue - _lowerValue < _minimumSeparation)
        {
            _upperValue = Math.Min(_maximum, _lowerValue + _minimumSeparation);
            _lowerValue = Math.Max(_minimum, _upperValue - _minimumSeparation);
        }

        if (raiseIfChanged &&
            (!MathHelper.Approximately(prevLower, _lowerValue) || !MathHelper.Approximately(prevUpper, _upperValue)))
        {
            RangeChanged?.Invoke(_lowerValue, _upperValue);
        }
    }

    public override void OnPointerPressed(MacPointerEventArgs e)
    {
        if (e.Button != MacPointerButton.Left || !IsEnabled)
            return;

        GetTrackGeometry(out float trackStart, out float trackWidth, out _, out _);
        float lowerX = trackStart + trackWidth * NormalizedLower;
        float upperX = trackStart + trackWidth * NormalizedUpper;

        float distLower = Math.Abs(e.Position.X - lowerX);
        float distUpper = Math.Abs(e.Position.X - upperX);

        if (Math.Abs(distLower - distUpper) < 0.5f)
        {
            // Tie-breaker when both thumbs coincide: push toward pointer side so thumbs never get stuck
            _draggingThumb = e.Position.X >= upperX ? ActiveThumb.Upper : ActiveThumb.Lower;
        }
        else
        {
            _draggingThumb = distLower < distUpper ? ActiveThumb.Lower : ActiveThumb.Upper;
        }

        _focusedThumb = _draggingThumb;
        UpdateActiveThumbFromPointer(e.Position.X);
        e.Handled = true;
        InvalidateVisual();
    }

    public override void OnPointerMoved(MacPointerEventArgs e)
    {
        if (_draggingThumb == ActiveThumb.None || !IsEnabled)
            return;

        UpdateActiveThumbFromPointer(e.Position.X);
        e.Handled = true;
    }

    public override void OnPointerReleased(MacPointerEventArgs e)
    {
        if (_draggingThumb == ActiveThumb.None)
            return;

        _draggingThumb = ActiveThumb.None;
        e.Handled = true;
        InvalidateVisual();
    }

    /// <inheritdoc />
    public override void OnPointerCaptureLost()
    {
        base.OnPointerCaptureLost();
        if (_draggingThumb != ActiveThumb.None)
        {
            _draggingThumb = ActiveThumb.None;
            InvalidateVisual();
        }
    }

    public override void OnKeyDown(MacKeyEventArgs e)
    {
        if (!IsEnabled)
            return;

        double step = (_maximum - _minimum) * 0.05d;
        if (step <= 0d)
            return;

        ActiveThumb target = (e.Modifiers & MacKeyModifiers.Shift) != 0
            ? (_focusedThumb == ActiveThumb.Lower ? ActiveThumb.Upper : ActiveThumb.Lower)
            : _focusedThumb;

        switch (e.Key)
        {
            case MacKey.Left:
            case MacKey.Down:
                if (target == ActiveThumb.Lower) LowerValue -= step;
                else UpperValue -= step;
                e.Handled = true;
                break;

            case MacKey.Right:
            case MacKey.Up:
                if (target == ActiveThumb.Lower) LowerValue += step;
                else UpperValue += step;
                e.Handled = true;
                break;

            case MacKey.Home:
                if (target == ActiveThumb.Lower) LowerValue = _minimum;
                else UpperValue = _lowerValue + _minimumSeparation;
                e.Handled = true;
                break;

            case MacKey.End:
                if (target == ActiveThumb.Lower) LowerValue = _upperValue - _minimumSeparation;
                else UpperValue = _maximum;
                e.Handled = true;
                break;
        }
    }

    private void UpdateActiveThumbFromPointer(float pointerX)
    {
        GetTrackGeometry(out float trackStart, out float trackWidth, out _, out _);
        double ratio = MathHelper.Clamp((pointerX - trackStart) / trackWidth, 0d, 1d);
        double value = _minimum + ratio * (_maximum - _minimum);

        if (_draggingThumb == ActiveThumb.Lower)
            LowerValue = value;
        else if (_draggingThumb == ActiveThumb.Upper)
            UpperValue = value;
    }

    private void GetTrackGeometry(out float trackStart, out float trackWidth, out float thumbD, out float trackCenterY)
    {
        MacRect inner = Bounds.Deflate(Padding);
        thumbD = ControlSizeMetrics.GetSliderThumbDiameter(_size);
        float halfThumb = thumbD * 0.5f;
        trackStart = inner.X + halfThumb;
        trackWidth = Math.Max(1f, inner.Width - thumbD);
        trackCenterY = inner.CenterY;
    }

    protected override MacSize MeasureOverride(MacSize availableSize)
    {
        float thumbD = ControlSizeMetrics.GetSliderThumbDiameter(_size);
        float h = thumbD + 6f + Padding.Vertical;
        float w = float.IsInfinity(availableSize.Width) ? 220f : availableSize.Width;
        return new MacSize(w, h);
    }

    protected override void OnRender(IMacCanvas canvas)
    {
        MacTheme theme = EffectiveTheme;
        GetTrackGeometry(out float trackX, out float trackW, out float thumbD, out float trackCenterY);
        float halfThumb = thumbD * 0.5f;
        float trackH = ControlSizeMetrics.GetSliderTrackHeight(_size);

        MacRect trackRect = new(trackX, trackCenterY - trackH * 0.5f, trackW, trackH);
        MacCornerRadius trackRadius = new(trackH * 0.5f);

        // Recessed background track
        MacColor trackBg = theme.IsDark
            ? MacColor.FromRgba(255, 255, 255, 0.14)
            : MacColor.FromRgba(0, 0, 0, 0.11);

        canvas.DrawRoundRect(
            trackRect,
            trackRadius,
            new MacSolidBrush(ApplyElementOpacity(trackBg)),
            squircle: false);

        canvas.DrawShadow(trackRect, trackRadius, theme.ControlRecessedShadow, squircle: false);

        // Active accent range span strictly between lower and upper thumbs
        float lowerCenterX = trackX + trackW * NormalizedLower;
        float upperCenterX = trackX + trackW * NormalizedUpper;
        float spanW = upperCenterX - lowerCenterX;

        if (spanW > 0.5f)
        {
            MacRect activeRect = new(lowerCenterX, trackRect.Y, spanW, trackRect.Height);
            canvas.DrawRoundRect(
                activeRect,
                trackRadius,
                MacLinearGradientBrush.Vertical(
                    ApplyElementOpacity(theme.AccentLight),
                    ApplyElementOpacity(theme.AccentColor)),
                squircle: false);
        }

        // Draw inactive thumb first, then active/focused thumb on top so overlapping thumbs layer naturally
        if (_draggingThumb == ActiveThumb.Lower || (_draggingThumb == ActiveThumb.None && _focusedThumb == ActiveThumb.Lower))
        {
            DrawThumb(canvas, theme, upperCenterX, trackCenterY, thumbD, isActive: false, isFocused: false);
            DrawThumb(canvas, theme, lowerCenterX, trackCenterY, thumbD, isActive: _draggingThumb == ActiveThumb.Lower, isFocused: IsFocused && IsEnabled);
        }
        else
        {
            DrawThumb(canvas, theme, lowerCenterX, trackCenterY, thumbD, isActive: false, isFocused: false);
            DrawThumb(canvas, theme, upperCenterX, trackCenterY, thumbD, isActive: _draggingThumb == ActiveThumb.Upper, isFocused: IsFocused && IsEnabled);
        }
    }

    private void DrawThumb(
        IMacCanvas canvas,
        MacTheme theme,
        float centerX,
        float centerY,
        float thumbD,
        bool isActive,
        bool isFocused)
    {
        float half = thumbD * 0.5f;
        MacRect thumbRect = new(centerX - half, centerY - half, thumbD, thumbD);
        MacCornerRadius thumbRadius = new(half);

        if (isFocused)
        {
            canvas.DrawEllipse(
                thumbRect.Inflate(2.5f, 2.5f),
                fill: null,
                stroke: ApplyElementOpacity(theme.FocusRingColor),
                strokeWidth: 3f);
        }

        MacBoxShadow thumbShadow = new(
            0f,
            1.5f,
            4f,
            0f,
            MacColor.FromRgba(0, 0, 0, theme.IsDark ? 0.45 : 0.22));
        canvas.DrawShadow(thumbRect, thumbRadius, thumbShadow, squircle: false);

        MacColor thumbTop = isActive ? MacColor.FromHex("#F0F0F2") : MacColor.White;
        MacColor thumbBottom = isActive ? MacColor.FromHex("#E2E2E6") : MacColor.FromHex("#F7F7F9");
        MacColor thumbBorder = theme.IsDark
            ? MacColor.FromRgba(0, 0, 0, 0.35)
            : MacColor.FromRgba(0, 0, 0, 0.16);

        canvas.DrawEllipse(
            thumbRect,
            MacLinearGradientBrush.Vertical(ApplyElementOpacity(thumbTop), ApplyElementOpacity(thumbBottom)),
            stroke: ApplyElementOpacity(thumbBorder),
            strokeWidth: 0.75f);
    }

    public override MacAccessibilityRole GetAccessibilityRole() => MacAccessibilityRole.Slider;

    public override string GetAccessibilityName()
    {
        if (!string.IsNullOrWhiteSpace(AccessibilityName))
            return AccessibilityName!;
        if (!string.IsNullOrWhiteSpace(Name))
            return Name!;
        return "Range Slider";
    }

    public override string? GetAccessibilityValue() =>
        string.Format(
            CultureInfo.InvariantCulture,
            "{0:0.##}\u2013{1:0.##}",
            _lowerValue,
            _upperValue);
}
