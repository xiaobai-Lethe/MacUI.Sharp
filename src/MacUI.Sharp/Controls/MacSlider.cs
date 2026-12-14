using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Compatibility;
using MacUI.Sharp.Core;
using MacUI.Sharp.Primitives;
using MacUI.Sharp.Theme;

namespace MacUI.Sharp.Controls;

/// <summary>
/// Authentic Apple macOS horizontal slider with 4px recessed track, accent active fill,
/// elevated 18px shadowed circular white thumb, optional tick marks, pointer drag, and keyboard nudging.
/// </summary>
public class MacSlider : MacElement
{
    private double _minimum;
    private double _maximum = 100d;
    private double _value = 50d;
    private bool _showTicks;
    private int _tickCount = 5;
    private ControlSize _size = ControlSize.Regular;
    private bool _isDragging;

    public event Action<double>? ValueChanged;

    public MacSlider(double minimum = 0d, double maximum = 100d, double value = 50d)
    {
        _minimum = minimum;
        _maximum = Math.Max(minimum + 0.0001d, maximum);
        _value = MathHelper.Clamp(value, _minimum, _maximum);
        IsFocusable = true;
        Cursor = MacCursorType.Hand;
    }

    public double Minimum
    {
        get => _minimum;
        set
        {
            _minimum = value;
            if (_maximum < _minimum) _maximum = _minimum;
            Value = MathHelper.Clamp(_value, _minimum, _maximum);
            InvalidateVisual();
        }
    }

    public double Maximum
    {
        get => _maximum;
        set
        {
            _maximum = Math.Max(_minimum, value);
            Value = MathHelper.Clamp(_value, _minimum, _maximum);
            InvalidateVisual();
        }
    }

    public double Value
    {
        get => _value;
        set
        {
            double clamped = MathHelper.Clamp(value, _minimum, _maximum);
            if (MathHelper.Approximately(_value, clamped))
                return;
            _value = clamped;
            InvalidateVisual();
            ValueChanged?.Invoke(_value);
        }
    }

    public bool ShowTicks
    {
        get => _showTicks;
        set
        {
            if (_showTicks == value) return;
            _showTicks = value;
            InvalidateMeasure();
            InvalidateVisual();
        }
    }

    public int TickCount
    {
        get => _tickCount;
        set
        {
            int clamped = Math.Max(2, value);
            if (_tickCount == clamped) return;
            _tickCount = clamped;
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

    public float NormalizedValue =>
        _maximum > _minimum
            ? (float)MathHelper.Clamp((_value - _minimum) / (_maximum - _minimum), 0d, 1d)
            : 0f;

    public override void OnPointerPressed(MacPointerEventArgs e)
    {
        if (e.Button != MacPointerButton.Left || !IsEnabled)
            return;

        _isDragging = true;
        UpdateValueFromPointer(e.Position.X);
        e.Handled = true;
        InvalidateVisual();
    }

    public override void OnPointerMoved(MacPointerEventArgs e)
    {
        if (!_isDragging || !IsEnabled)
            return;

        UpdateValueFromPointer(e.Position.X);
        e.Handled = true;
    }

    public override void OnPointerReleased(MacPointerEventArgs e)
    {
        if (_isDragging)
        {
            _isDragging = false;
            e.Handled = true;
            InvalidateVisual();
        }
    }

    public override void OnPointerCaptureLost()
    {
        base.OnPointerCaptureLost();
        if (_isDragging)
        {
            _isDragging = false;
            InvalidateVisual();
        }
    }

    public override void OnKeyDown(MacKeyEventArgs e)
    {
        if (!IsEnabled) return;
        double range = _maximum - _minimum;
        double step = _showTicks && _tickCount > 1 ? range / (_tickCount - 1) : range * 0.05d;

        switch (e.Key)
        {
            case MacKey.Left:
            case MacKey.Down:
                Value -= step;
                e.Handled = true;
                break;
            case MacKey.Right:
            case MacKey.Up:
                Value += step;
                e.Handled = true;
                break;
            case MacKey.Home:
                Value = _minimum;
                e.Handled = true;
                break;
            case MacKey.End:
                Value = _maximum;
                e.Handled = true;
                break;
        }
    }

    private void UpdateValueFromPointer(float pointerX)
    {
        float thumbD = ControlSizeMetrics.GetSliderThumbDiameter(_size);
        float halfThumb = thumbD * 0.5f;
        float trackStart = Bounds.X + Padding.Left + halfThumb;
        float trackWidth = Math.Max(1f, Bounds.Width - Padding.Horizontal - thumbD);

        double ratio = MathHelper.Clamp((pointerX - trackStart) / trackWidth, 0d, 1d);
        Value = _minimum + ratio * (_maximum - _minimum);
    }

    protected override MacSize MeasureOverride(MacSize availableSize)
    {
        float thumbD = ControlSizeMetrics.GetSliderThumbDiameter(_size);
        float h = thumbD + (_showTicks ? 12f : 6f) + Padding.Vertical;
        float w = float.IsInfinity(availableSize.Width) ? 200f : availableSize.Width;
        return new MacSize(w, h);
    }

    protected override void OnRender(IMacCanvas canvas)
    {
        MacTheme theme = EffectiveTheme;
        MacRect inner = Bounds.Deflate(Padding);

        float thumbD = ControlSizeMetrics.GetSliderThumbDiameter(_size);
        float trackH = ControlSizeMetrics.GetSliderTrackHeight(_size);
        float halfThumb = thumbD * 0.5f;

        float trackX = inner.X + halfThumb;
        float trackW = Math.Max(1f, inner.Width - thumbD);
        float trackCenterY = _showTicks
            ? inner.Y + halfThumb + 2f
            : inner.CenterY;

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

        // Active accent fill segment
        float norm = NormalizedValue;
        float activeW = trackW * norm;
        if (activeW > 0.5f)
        {
            MacRect activeRect = new(trackRect.X, trackRect.Y, activeW, trackRect.Height);
            canvas.DrawRoundRect(
                activeRect,
                trackRadius,
                MacLinearGradientBrush.Vertical(
                    ApplyElementOpacity(theme.AccentLight),
                    ApplyElementOpacity(theme.AccentColor)),
                squircle: false);
        }

        // Optional macOS tick marks below track
        if (_showTicks && _tickCount >= 2)
        {
            MacColor tickColor = ApplyElementOpacity(theme.TertiaryLabelColor);
            float tickTop = trackCenterY + halfThumb + 1f;
            float tickBottom = tickTop + 5f;
            for (int i = 0; i < _tickCount; i++)
            {
                float t = i / (float)(_tickCount - 1);
                float tx = trackX + trackW * t;
                canvas.DrawLine(new MacPoint(tx, tickTop), new MacPoint(tx, tickBottom), tickColor, 1f, roundCap: true);
            }
        }

        // Elevated circular white thumb
        float thumbCenterX = trackX + activeW;
        MacRect thumbRect = new(thumbCenterX - halfThumb, trackCenterY - halfThumb, thumbD, thumbD);
        MacCornerRadius thumbRadius = new(halfThumb);

        if (IsFocused && IsEnabled && ShowFocusRing)
        {
            canvas.DrawEllipse(
                thumbRect.Inflate(2.5f, 2.5f),
                fill: null,
                stroke: ApplyElementOpacity(theme.FocusRingColor),
                strokeWidth: 3f);
        }

        // Soft Apple thumb shadow
        MacBoxShadow thumbShadow = new(
            0f,
            1.5f,
            4f,
            0f,
            MacColor.FromRgba(0, 0, 0, theme.IsDark ? 0.45 : 0.22));
        canvas.DrawShadow(thumbRect, thumbRadius, thumbShadow, squircle: false);

        MacColor thumbTop = (_isDragging || IsPressed) ? MacColor.FromHex("#F0F0F2") : MacColor.White;
        MacColor thumbBottom = (_isDragging || IsPressed) ? MacColor.FromHex("#E2E2E6") : MacColor.FromHex("#F7F7F9");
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

    public override string? GetAccessibilityValue() =>
        _value.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture);
}
