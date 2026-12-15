using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Core;
using MacUI.Sharp.Primitives;
using MacUI.Sharp.Theme;

namespace MacUI.Sharp.Controls;

/// <summary>
/// Apple macOS press-and-hold repeat button that fires <see cref="Clicked"/> immediately on press
/// and then continuously at <see cref="RepeatIntervalMs"/> intervals after <see cref="InitialDelayMs"/>
/// via <see cref="OnAnimationTick(double)"/> while held down.
/// </summary>
public class MacRepeatButton : MacElement
{
    private const int MaxRepeatsPerTick = 64;
    private const double TimingEpsilonMs = 0.0001;

    private string _text;
    private MacIconGlyph _icon;
    private int _initialDelayMs = 400;
    private int _repeatIntervalMs = 75;
    private Theme.ControlSize _controlSize = Theme.ControlSize.Regular;
    private MacButtonVariant _variant = MacButtonVariant.Secondary;

    private bool _isHolding;
    private bool _pointerInsideWhileHeld;
    private bool _initialDelayElapsed;
    private double _elapsedHoldMs;

    public event Action? Clicked;

    public MacRepeatButton(
        string text = "",
        MacIconGlyph icon = MacIconGlyph.None,
        int initialDelayMs = 400,
        int repeatIntervalMs = 75,
        Theme.ControlSize controlSize = Theme.ControlSize.Regular)
    {
        _text = text ?? string.Empty;
        _icon = icon;
        _initialDelayMs = Math.Max(10, initialDelayMs);
        _repeatIntervalMs = Math.Max(10, repeatIntervalMs);
        _controlSize = controlSize;
        IsFocusable = true;
        Cursor = MacCursorType.Hand;
    }

    public string Text
    {
        get => _text;
        set
        {
            string next = value ?? string.Empty;
            if (string.Equals(_text, next, StringComparison.Ordinal)) return;
            _text = next;
            InvalidateMeasure();
            InvalidateVisual();
        }
    }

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
    /// Delay in milliseconds before continuous repetition starts while the button is held down.
    /// Defaults to 400ms.
    /// </summary>
    public int InitialDelayMs
    {
        get => _initialDelayMs;
        set => _initialDelayMs = Math.Max(10, value);
    }

    /// <summary>
    /// Interval in milliseconds between repeated <see cref="Clicked"/> invocations while held down.
    /// Defaults to 75ms.
    /// </summary>
    public int RepeatIntervalMs
    {
        get => _repeatIntervalMs;
        set => _repeatIntervalMs = Math.Max(10, value);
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

    public MacButtonVariant Variant
    {
        get => _variant;
        set
        {
            if (_variant == value) return;
            _variant = value;
            InvalidateVisual();
        }
    }

    /// <summary>
    /// Indicates whether the repeat button is currently being held down.
    /// </summary>
    public bool IsRepeating => _isHolding && IsEnabled;

    /// <summary>
    /// Programmatically activates the repeat button once and raises <see cref="Clicked"/> when enabled.
    /// </summary>
    public void Click()
    {
        if (!IsEnabled)
            return;
        Clicked?.Invoke();
    }

    public override void OnPointerPressed(MacPointerEventArgs e)
    {
        if (e.Button != MacPointerButton.Left || !IsEnabled)
            return;

        _isHolding = true;
        _pointerInsideWhileHeld = true;
        _initialDelayElapsed = false;
        _elapsedHoldMs = 0.0;
        e.Handled = true;
        InvalidateVisual();
        Click();
    }

    public override void OnPointerMoved(MacPointerEventArgs e)
    {
        if (!_isHolding || Bounds.IsEmpty)
            return;

        bool inside = Bounds.Contains(e.Position);
        if (_pointerInsideWhileHeld != inside)
        {
            _pointerInsideWhileHeld = inside;
            InvalidateVisual();
        }
    }

    public override void OnPointerReleased(MacPointerEventArgs e)
    {
        if (!_isHolding)
            return;

        _isHolding = false;
        _pointerInsideWhileHeld = false;
        _initialDelayElapsed = false;
        _elapsedHoldMs = 0.0;
        e.Handled = true;
        InvalidateVisual();
    }

    public override void OnKeyDown(MacKeyEventArgs e)
    {
        if (!IsEnabled)
            return;

        if (e.Key == MacKey.Space || e.Key == MacKey.Enter)
        {
            e.Handled = true;
            Click();
        }
    }

    public override bool HasActiveAnimation => (_isHolding && IsEnabled && _pointerInsideWhileHeld) || base.HasActiveAnimation;

    public override void OnAnimationTick(double deltaTime)
    {
        if (!_isHolding)
            return;

        if (!IsEnabled)
        {
            _isHolding = false;
            _pointerInsideWhileHeld = false;
            _elapsedHoldMs = 0.0;
            _initialDelayElapsed = false;
            InvalidateVisual();
            return;
        }

        if (!_pointerInsideWhileHeld || double.IsNaN(deltaTime) || double.IsInfinity(deltaTime) || deltaTime <= 0.0)
            return;

        _elapsedHoldMs += deltaTime * 1000.0;
        int fired = 0;

        if (!_initialDelayElapsed)
        {
            if (_elapsedHoldMs + TimingEpsilonMs < _initialDelayMs)
                return;

            _elapsedHoldMs = Math.Max(0.0, _elapsedHoldMs - _initialDelayMs);
            _initialDelayElapsed = true;
            Click();
            fired++;
        }

        while (_isHolding && IsEnabled && _elapsedHoldMs + TimingEpsilonMs >= _repeatIntervalMs && fired < MaxRepeatsPerTick)
        {
            _elapsedHoldMs = Math.Max(0.0, _elapsedHoldMs - _repeatIntervalMs);
            Click();
            fired++;
        }

        if (fired > 0)
            InvalidateVisual();
    }

    protected override MacSize MeasureOverride(MacSize availableSize)
    {
        MacTheme theme = EffectiveTheme;
        float height = MacButtonChrome.GetButtonHeight(_controlSize);
        MacThickness pad = ControlSizeMetrics.GetPadding(_controlSize);
        float fontSize = ControlSizeMetrics.GetFontSize(_controlSize);
        float iconSize = ControlSizeMetrics.GetIconSize(_controlSize);

        MacTextStyle style = theme.Typography.Body with
        {
            FontSize = fontSize,
            Weight = _variant == MacButtonVariant.Primary || _variant == MacButtonVariant.Destructive
                ? MacFontWeight.SemiBold
                : MacFontWeight.Medium
        };

        bool hasIcon = _icon != MacIconGlyph.None;
        bool hasText = !string.IsNullOrEmpty(_text);

        float contentW = 0f;
        if (hasIcon) contentW += iconSize;
        if (hasText) contentW += MacTextMetrics.MeasureSingleLineWidth(_text, style);
        if (hasIcon && hasText) contentW += 6f;

        float totalW = hasText
            ? Math.Max(height + 16f, contentW + pad.Horizontal + 6f)
            : Math.Max(height, contentW + 12f);

        return new MacSize(totalW + Padding.Horizontal, height + Padding.Vertical);
    }

    protected override void OnRender(IMacCanvas canvas)
    {
        if (Bounds.IsEmpty)
            return;

        MacTheme theme = EffectiveTheme;
        bool pressed = (IsPressed || (_isHolding && _pointerInsideWhileHeld)) && IsEnabled;
        float radius = MacButtonChrome.GetButtonCornerRadius(
            Bounds,
            _controlSize,
            _variant == MacButtonVariant.Glass || theme.IsLiquidGlass);
        MacCornerRadius corner = new(radius);

        if (IsFocused && IsEnabled)
        {
            MacButtonChrome.DrawFocusRing(
                canvas,
                Bounds,
                radius,
                ApplyElementOpacity(theme.FocusRingColor),
                squircle: true);
        }

        MacColor foreground = MacButtonChrome.DrawButtonSurface(
            canvas,
            Bounds,
            corner,
            theme,
            _variant,
            IsHovered,
            pressed,
            ApplyElementOpacity,
            squircle: true);

        // Subtle inset tactile ring while actively repeating
        if (pressed && _initialDelayElapsed)
        {
            MacButtonChrome.DrawInnerSpecularRim(
                canvas,
                Bounds,
                corner,
                ApplyElementOpacity(theme.AccentColor.WithOpacity(0.40)),
                strokeWidth: 1.1f,
                squircle: true,
                insetAmount: 1f);
        }

        float fontSize = ControlSizeMetrics.GetFontSize(_controlSize);
        float iconSize = ControlSizeMetrics.GetIconSize(_controlSize);
        MacColor effectiveFg = ApplyElementOpacity(foreground);

        MacTextStyle textStyle = theme.Typography.Body with
        {
            FontSize = fontSize,
            Weight = _variant == MacButtonVariant.Primary || _variant == MacButtonVariant.Destructive
                ? MacFontWeight.SemiBold
                : MacFontWeight.Medium,
            Color = effectiveFg,
            Alignment = MacTextAlignment.Center,
            VerticalAlignment = MacVerticalAlignment.Center
        };

        MacButtonChrome.DrawCenteredIconAndText(
            canvas,
            Bounds,
            _icon,
            _text,
            iconSize,
            gap: 6f,
            textStyle,
            effectiveFg);
    }

    /// <inheritdoc />
    public override MacAccessibilityRole GetAccessibilityRole() => MacAccessibilityRole.Button;

    /// <inheritdoc />
    public override string GetAccessibilityName()
    {
        if (!string.IsNullOrWhiteSpace(AccessibilityName))
            return AccessibilityName!;
        if (!string.IsNullOrWhiteSpace(_text))
            return _text;
        if (!string.IsNullOrWhiteSpace(Tooltip))
            return Tooltip!;
        if (!string.IsNullOrWhiteSpace(Name))
            return Name!;
        return "Repeat Button";
    }
}
