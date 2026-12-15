using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Compatibility;
using MacUI.Sharp.Core;
using MacUI.Sharp.Primitives;
using MacUI.Sharp.Theme;

namespace MacUI.Sharp.Controls;

/// <summary>
/// Authentic Apple macOS vertical stepper (<c>NSStepper</c>) capsule (<c>13x22</c> Small /
/// <c>16x26</c> Regular) featuring independent top-increment and bottom-decrement hover and pressed
/// bevels, hairline midpoint divider, continuous press-and-hold repeat via <see cref="OnAnimationTick(double)"/>,
/// wrap-around support, scroll-wheel stepping, and keyboard navigation.
/// </summary>
public class MacStepper : MacElement
{
    private const double RepeatInitialDelayMs = 400.0;
    private const double RepeatIntervalMs = 80.0;
    private const int MaxRepeatsPerTick = 32;
    private const double TimingEpsilonMs = 0.0001;
    private const double LimitEpsilon = 1e-9;

    private enum StepperHalf
    {
        None = 0,
        Top = 1,
        Bottom = 2
    }

    private double _value;
    private double _minimum;
    private double _maximum = 100.0;
    private double _step = 1.0;
    private bool _wrapAround;
    private Theme.ControlSize _controlSize = Theme.ControlSize.Regular;

    private StepperHalf _hoveredHalf = StepperHalf.None;
    private StepperHalf _pressedHalf = StepperHalf.None;
    private bool _pointerInsideHalfWhileHeld;
    private bool _initialDelayElapsed;
    private double _elapsedHoldMs;

    public event Action<double>? ValueChanged;

    public MacStepper(
        double value = 0.0,
        double minimum = 0.0,
        double maximum = 100.0,
        double step = 1.0,
        Theme.ControlSize controlSize = Theme.ControlSize.Regular)
    {
        _minimum = minimum;
        _maximum = Math.Max(minimum, maximum);
        _step = Math.Max(0.000001, step);
        _value = MathHelper.Clamp(value, _minimum, _maximum);
        _controlSize = controlSize;
        IsFocusable = true;
        Cursor = MacCursorType.Hand;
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

    public double Minimum
    {
        get => _minimum;
        set
        {
            if (MathHelper.Approximately(_minimum, value))
                return;

            _minimum = value;
            if (_maximum < _minimum)
                _maximum = _minimum;

            double clamped = MathHelper.Clamp(_value, _minimum, _maximum);
            if (!MathHelper.Approximately(_value, clamped))
            {
                _value = clamped;
                ValueChanged?.Invoke(_value);
            }

            InvalidateVisual();
        }
    }

    public double Maximum
    {
        get => _maximum;
        set
        {
            if (MathHelper.Approximately(_maximum, value))
                return;

            _maximum = value;
            if (_minimum > _maximum)
                _minimum = _maximum;

            double clamped = MathHelper.Clamp(_value, _minimum, _maximum);
            if (!MathHelper.Approximately(_value, clamped))
            {
                _value = clamped;
                ValueChanged?.Invoke(_value);
            }

            InvalidateVisual();
        }
    }

    public double Step
    {
        get => _step;
        set => _step = Math.Max(0.000001, value);
    }

    public bool WrapAround
    {
        get => _wrapAround;
        set
        {
            if (_wrapAround == value) return;
            _wrapAround = value;
            InvalidateVisual();
        }
    }

    public Theme.ControlSize ControlSize
    {
        get => _controlSize;
        set
        {
            if (_controlSize == value) return;
            _controlSize = value;
            InvalidateMeasure();
            InvalidateVisual();
        }
    }

    /// <summary>
    /// Increments <see cref="Value"/> by <see cref="Step"/>, clamping to <see cref="Maximum"/>
    /// or wrapping to <see cref="Minimum"/> when <see cref="WrapAround"/> is enabled.
    /// </summary>
    public void Increment()
    {
        if (!IsEnabled)
            return;

        if (_value >= _maximum - LimitEpsilon)
        {
            if (_wrapAround)
                Value = _minimum;
            return;
        }

        double next = _value + _step;
        if (next > _maximum + LimitEpsilon)
            next = _wrapAround ? _minimum : _maximum;
        else if (next > _maximum)
            next = _maximum;

        Value = next;
    }

    /// <summary>
    /// Decrements <see cref="Value"/> by <see cref="Step"/>, clamping to <see cref="Minimum"/>
    /// or wrapping to <see cref="Maximum"/> when <see cref="WrapAround"/> is enabled.
    /// </summary>
    public void Decrement()
    {
        if (!IsEnabled)
            return;

        if (_value <= _minimum + LimitEpsilon)
        {
            if (_wrapAround)
                Value = _maximum;
            return;
        }

        double next = _value - _step;
        if (next < _minimum - LimitEpsilon)
            next = _wrapAround ? _maximum : _minimum;
        else if (next < _minimum)
            next = _minimum;

        Value = next;
    }

    private StepperHalf HitTestHalf(MacPoint point)
    {
        if (!Bounds.Contains(point))
            return StepperHalf.None;

        return point.Y < Bounds.CenterY ? StepperHalf.Top : StepperHalf.Bottom;
    }

    public override void OnPointerMoved(MacPointerEventArgs e)
    {
        StepperHalf half = HitTestHalf(e.Position);
        if (_hoveredHalf != half)
        {
            _hoveredHalf = half;
            InvalidateVisual();
        }

        if (_pressedHalf != StepperHalf.None && !Bounds.IsEmpty)
        {
            bool inside = half == _pressedHalf;
            if (_pointerInsideHalfWhileHeld != inside)
            {
                _pointerInsideHalfWhileHeld = inside;
                InvalidateVisual();
            }
        }
    }

    public override void OnPointerExited(MacPointerEventArgs e)
    {
        if (_hoveredHalf != StepperHalf.None)
        {
            _hoveredHalf = StepperHalf.None;
            InvalidateVisual();
        }
    }

    public override void OnPointerPressed(MacPointerEventArgs e)
    {
        if (e.Button != MacPointerButton.Left || !IsEnabled)
            return;

        StepperHalf half = HitTestHalf(e.Position);
        if (half == StepperHalf.None)
            return;

        _pressedHalf = half;
        _pointerInsideHalfWhileHeld = true;
        _initialDelayElapsed = false;
        _elapsedHoldMs = 0.0;
        e.Handled = true;
        InvalidateVisual();

        if (half == StepperHalf.Top)
            Increment();
        else
            Decrement();
    }

    public override void OnPointerReleased(MacPointerEventArgs e)
    {
        if (_pressedHalf == StepperHalf.None)
            return;

        _pressedHalf = StepperHalf.None;
        _pointerInsideHalfWhileHeld = false;
        _initialDelayElapsed = false;
        _elapsedHoldMs = 0.0;
        e.Handled = true;
        InvalidateVisual();
    }

    public override void OnScrollWheel(MacScrollEventArgs e)
    {
        if (!IsEnabled || Math.Abs(e.DeltaY) < 0.001f)
            return;

        if (e.DeltaY > 0f)
            Increment();
        else
            Decrement();

        e.Handled = true;
    }

    public override void OnKeyDown(MacKeyEventArgs e)
    {
        if (!IsEnabled)
            return;

        switch (e.Key)
        {
            case MacKey.Up:
            case MacKey.Right:
                e.Handled = true;
                Increment();
                break;

            case MacKey.Down:
            case MacKey.Left:
                e.Handled = true;
                Decrement();
                break;

            case MacKey.Home:
                e.Handled = true;
                Value = _minimum;
                break;

            case MacKey.End:
                e.Handled = true;
                Value = _maximum;
                break;
        }
    }

    public override bool HasActiveAnimation => (_pressedHalf != StepperHalf.None && IsEnabled && _pointerInsideHalfWhileHeld) || base.HasActiveAnimation;

    public override void OnAnimationTick(double deltaTime)
    {
        if (_pressedHalf == StepperHalf.None)
            return;

        if (!IsEnabled)
        {
            _pressedHalf = StepperHalf.None;
            _pointerInsideHalfWhileHeld = false;
            _initialDelayElapsed = false;
            _elapsedHoldMs = 0.0;
            InvalidateVisual();
            return;
        }

        if (!_pointerInsideHalfWhileHeld || double.IsNaN(deltaTime) || double.IsInfinity(deltaTime) || deltaTime <= 0.0)
            return;

        _elapsedHoldMs += deltaTime * 1000.0;
        int steps = 0;

        if (!_initialDelayElapsed)
        {
            if (_elapsedHoldMs + TimingEpsilonMs < RepeatInitialDelayMs)
                return;

            _elapsedHoldMs = Math.Max(0.0, _elapsedHoldMs - RepeatInitialDelayMs);
            _initialDelayElapsed = true;
            StepForHalf(_pressedHalf);
            steps++;
        }

        while (_pressedHalf != StepperHalf.None && IsEnabled && _elapsedHoldMs + TimingEpsilonMs >= RepeatIntervalMs && steps < MaxRepeatsPerTick)
        {
            _elapsedHoldMs = Math.Max(0.0, _elapsedHoldMs - RepeatIntervalMs);
            StepForHalf(_pressedHalf);
            steps++;
        }
    }

    private void StepForHalf(StepperHalf half)
    {
        if (half == StepperHalf.Top)
            Increment();
        else if (half == StepperHalf.Bottom)
            Decrement();
    }

    private (float Width, float Height) GetCapsuleSize() =>
        _controlSize switch
        {
            Theme.ControlSize.Mini => (12f, 18f),
            Theme.ControlSize.Small => (13f, 22f),
            Theme.ControlSize.Regular => (16f, 26f),
            Theme.ControlSize.Large => (19f, 32f),
            _ => (16f, 26f)
        };

    protected override MacSize MeasureOverride(MacSize availableSize)
    {
        (float w, float h) = GetCapsuleSize();
        return new MacSize(w + Padding.Horizontal, h + Padding.Vertical);
    }

    protected override void OnRender(IMacCanvas canvas)
    {
        if (Bounds.IsEmpty)
            return;

        MacTheme theme = EffectiveTheme;
        float radius = theme.IsLiquidGlass
            ? Math.Min(Bounds.Width * 0.5f, Bounds.Height * 0.25f)
            : Math.Min(Bounds.Width * 0.42f, ControlSizeMetrics.GetCornerRadius(_controlSize, isLiquidGlass: false));
        MacCornerRadius outerCorner = new(radius);
        bool useSquircle = !theme.IsLiquidGlass;

        bool canIncrement = IsEnabled && (_wrapAround || _value < _maximum - LimitEpsilon);
        bool canDecrement = IsEnabled && (_wrapAround || _value > _minimum + LimitEpsilon);

        bool topHovered = _hoveredHalf == StepperHalf.Top && canIncrement;
        bool bottomHovered = _hoveredHalf == StepperHalf.Bottom && canDecrement;
        bool topPressed = _pressedHalf == StepperHalf.Top && _pointerInsideHalfWhileHeld && canIncrement;
        bool bottomPressed = _pressedHalf == StepperHalf.Bottom && _pointerInsideHalfWhileHeld && canDecrement;

        // 1. Focus ring halo
        if (IsFocused && IsEnabled)
        {
            MacButtonChrome.DrawFocusRing(
                canvas,
                Bounds,
                radius,
                ApplyElementOpacity(theme.FocusRingColor),
                squircle: useSquircle);
        }

        // 2. Soft button elevation drop shadow
        if (!topPressed && !bottomPressed)
        {
            canvas.DrawShadow(Bounds, outerCorner, theme.ButtonShadow, squircle: useSquircle);
        }

        // 3. Base Liquid Glass backdrop when active
        if (theme.IsLiquidGlass)
        {
            MacBackdropBlurStyle glass = new(
                BlurRadius: 16f,
                TintColor: ApplyElementOpacity(theme.ControlBackground),
                SpecularBorderColor: ApplyElementOpacity(theme.IsDark
                    ? MacColor.FromRgba(255, 255, 255, 0.24)
                    : MacColor.FromRgba(255, 255, 255, 0.88)),
                BorderThickness: 1f,
                NoiseOpacity: 0.014f,
                TopSpecularHighlight: ApplyElementOpacity(MacColor.FromRgba(255, 255, 255, theme.IsDark ? 0.30 : 0.94)));

            canvas.DrawBackdropBlur(Bounds, outerCorner, glass, squircle: false);
        }

        float midY = Bounds.CenterY;
        MacRect topRect = new(Bounds.X, Bounds.Y, Bounds.Width, Math.Max(0f, midY - Bounds.Y));
        MacRect bottomRect = new(Bounds.X, midY, Bounds.Width, Math.Max(0f, Bounds.Bottom - midY));

        MacCornerRadius topCorner = new(radius, radius, 0f, 0f);
        MacCornerRadius bottomCorner = new(0f, 0f, radius, radius);

        // 4. Independent top & bottom half bevels
        DrawHalfSurface(canvas, topRect, topCorner, theme, isTop: true, topHovered, topPressed, useSquircle);
        DrawHalfSurface(canvas, bottomRect, bottomCorner, theme, isTop: false, bottomHovered, bottomPressed, useSquircle);

        // 5. Crisp horizontal midpoint hairline divider
        MacColor dividerColor = topPressed || bottomPressed
            ? theme.AccentDark.WithOpacity(0.45)
            : theme.SeparatorColor;
        canvas.DrawLine(
            new MacPoint(Bounds.Left + 1f, midY),
            new MacPoint(Bounds.Right - 1f, midY),
            ApplyElementOpacity(dividerColor),
            strokeWidth: 0.85f,
            roundCap: false);

        // 6. Outer hairline bezel border & subtle Dark-mode top rim glint
        canvas.DrawRoundRect(
            Bounds,
            outerCorner,
            fill: null,
            stroke: ApplyElementOpacity(theme.BorderMid),
            strokeWidth: 0.85f,
            squircle: useSquircle);

        if (theme.IsDark && !theme.IsLiquidGlass && !topPressed)
        {
            MacButtonChrome.DrawInnerSpecularRim(
                canvas,
                Bounds,
                outerCorner,
                ApplyElementOpacity(MacColor.FromRgba(255, 255, 255, 0.12)),
                strokeWidth: 0.7f,
                squircle: useSquircle,
                insetAmount: 0.75f);
        }

        // 7. Crisp upper and lower SF-style chevrons
        float chevronBox = Math.Max(6f, Math.Min(Bounds.Width * 0.62f, topRect.Height * 0.72f));
        float chevronStroke = _controlSize == Theme.ControlSize.Mini ? 1.25f : 1.5f;

        MacColor topGlyphColor = topPressed
            ? theme.AccentForegroundColor
            : canIncrement
                ? (topHovered ? theme.LabelColor : theme.LabelColor.MultiplyOpacity(0.84))
                : theme.TertiaryLabelColor;

        MacColor bottomGlyphColor = bottomPressed
            ? theme.AccentForegroundColor
            : canDecrement
                ? (bottomHovered ? theme.LabelColor : theme.LabelColor.MultiplyOpacity(0.84))
                : theme.TertiaryLabelColor;

        MacRect topChevronRect = new(
            topRect.X + (topRect.Width - chevronBox) * 0.5f,
            topRect.Y + (topRect.Height - chevronBox) * 0.5f + 0.35f,
            chevronBox,
            chevronBox);
        MacRect bottomChevronRect = new(
            bottomRect.X + (bottomRect.Width - chevronBox) * 0.5f,
            bottomRect.Y + (bottomRect.Height - chevronBox) * 0.5f - 0.35f,
            chevronBox,
            chevronBox);

        MacButtonChrome.DrawChevron(canvas, topChevronRect, MacChevronDirection.Up, ApplyElementOpacity(topGlyphColor), chevronStroke);
        MacButtonChrome.DrawChevron(canvas, bottomChevronRect, MacChevronDirection.Down, ApplyElementOpacity(bottomGlyphColor), chevronStroke);
    }

    private void DrawHalfSurface(
        IMacCanvas canvas,
        MacRect halfRect,
        MacCornerRadius halfCorner,
        MacTheme theme,
        bool isTop,
        bool isHovered,
        bool isPressed,
        bool useSquircle)
    {
        if (halfRect.IsEmpty)
            return;

        if (isPressed)
        {
            // Authentic macOS NSStepper active half illuminates smoothly with macOS Accent gradient
            MacColor top = theme.AccentLight;
            MacColor bottom = theme.AccentColor;
            canvas.DrawRoundRect(
                halfRect,
                halfCorner,
                MacLinearGradientBrush.Vertical(ApplyElementOpacity(top), ApplyElementOpacity(bottom)),
                squircle: useSquircle);
            return;
        }

        if (theme.IsLiquidGlass)
        {
            if (isHovered)
            {
                canvas.DrawRoundRect(
                    halfRect,
                    halfCorner,
                    new MacSolidBrush(ApplyElementOpacity(theme.ControlHoverBackground)),
                    squircle: false);
            }
            return;
        }

        MacColor baseFill = isHovered ? theme.ControlHoverBackground : theme.ControlBackground;
        MacColor gradTop = isTop
            ? (theme.IsDark ? baseFill.Lighten(7) : baseFill)
            : (theme.IsDark ? baseFill.Lighten(2) : baseFill.Darken(1));
        MacColor gradBottom = isTop
            ? (theme.IsDark ? baseFill.Lighten(1) : baseFill.Darken(1.5))
            : (theme.IsDark ? baseFill : baseFill.Darken(3));

        canvas.DrawRoundRect(
            halfRect,
            halfCorner,
            MacLinearGradientBrush.Vertical(ApplyElementOpacity(gradTop), ApplyElementOpacity(gradBottom)),
            squircle: useSquircle);
    }

    /// <inheritdoc />
    public override MacAccessibilityRole GetAccessibilityRole() => MacAccessibilityRole.Spinner;

    /// <inheritdoc />
    public override string GetAccessibilityName()
    {
        if (!string.IsNullOrWhiteSpace(AccessibilityName))
            return AccessibilityName!;
        if (!string.IsNullOrWhiteSpace(Tooltip))
            return Tooltip!;
        if (!string.IsNullOrWhiteSpace(Name))
            return Name!;
        return "Stepper";
    }

    /// <inheritdoc />
    public override string? GetAccessibilityValue() =>
        _value.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture);
}
