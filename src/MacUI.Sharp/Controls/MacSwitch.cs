using System.Windows.Input;
using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Animation;
using MacUI.Sharp.Compatibility;
using MacUI.Sharp.Core;
using MacUI.Sharp.Primitives;
using MacUI.Sharp.Theme;

namespace MacUI.Sharp.Controls;

/// <summary>
/// Authentic Apple macOS pill toggle switch with RK4 spring-animated knob travel,
/// subtle pressed thumb elongation, recessed track border, and optional trailing label.
/// </summary>
public class MacSwitch : MacElement
{
    private static readonly Action<MacElement, MacWeakCommandSubscription> s_onCommandCanExecuteChanged =
        static (element, subscription) => ((MacSwitch)element).OnCommandCanExecuteChanged(subscription);

    private readonly SpringAnimation _knobSpring;
    private readonly SpringAnimation _pressStretchSpring;
    private bool _isOn;
    private string _label;
    private ControlSize _size = ControlSize.Regular;
    private bool _pressedInside;
    private ICommand? _command;
    private object? _commandParameter;
    private MacWeakCommandSubscription? _commandSubscription;

    public event Action<bool>? Toggled;

    public MacSwitch(bool isOn = false, string label = "", ControlSize size = ControlSize.Regular)
    {
        _isOn = isOn;
        _label = label ?? string.Empty;
        _size = size;
        _knobSpring = new SpringAnimation(MacSprings.Snappy, isOn ? 1.0 : 0.0);
        _pressStretchSpring = new SpringAnimation(MacSprings.Snappy, 0.0);
        IsFocusable = true;
        Cursor = MacCursorType.Hand;
    }

    public bool IsOn
    {
        get => _isOn;
        set
        {
            if (_isOn == value) return;
            _isOn = value;
            _knobSpring.SetTarget(_isOn ? 1.0 : 0.0);
            InvalidateVisual();
            Toggled?.Invoke(_isOn);
        }
    }

    /// <summary>
    /// Current spring-animated horizontal knob position in <c>[0, 1]</c> (may slightly overshoot on bouncy springs).
    /// </summary>
    public double KnobProgress => _knobSpring.Value;

    public string Label
    {
        get => _label;
        set
        {
            string next = value ?? string.Empty;
            if (string.Equals(_label, next, StringComparison.Ordinal)) return;
            _label = next;
            InvalidateMeasure();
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

    /// <summary>
    /// Optional <see cref="ICommand"/> invoked when the switch is toggled via pointer or keyboard.
    /// Automatically synchronizes <see cref="MacElement.IsEnabled"/> with <see cref="ICommand.CanExecute"/>
    /// via a leak-free weak <see cref="ICommand.CanExecuteChanged"/> listener and detaches immediately when
    /// removed from the visual tree.
    /// </summary>
    public ICommand? Command
    {
        get => _command;
        set
        {
            if (ReferenceEquals(_command, value))
                return;

            DetachCommandSubscription();
            _command = value;
            if (_command != null)
            {
                AttachCommandSubscription();
                SyncCommandCanExecute();
            }
        }
    }

    /// <summary>
    /// Optional parameter passed to <see cref="Command"/> during <see cref="ICommand.CanExecute"/> and <see cref="ICommand.Execute"/>.
    /// </summary>
    public object? CommandParameter
    {
        get => _commandParameter;
        set
        {
            if (Equals(_commandParameter, value))
                return;

            _commandParameter = value;
            SyncCommandCanExecute();
        }
    }

    /// <summary>
    /// Toggles <see cref="IsOn"/>, raises <see cref="Toggled"/>, and invokes <see cref="Command"/> when enabled.
    /// </summary>
    public void Toggle()
    {
        if (!IsEnabled) return;
        IsOn = !_isOn;
        ExecuteCommand();
    }

    protected override void OnAttachedToVisualTree()
    {
        base.OnAttachedToVisualTree();
        if (_command != null)
        {
            AttachCommandSubscription();
            SyncCommandCanExecute();
        }
    }

    protected override void OnDetachedFromVisualTree()
    {
        DetachCommandSubscription();
        base.OnDetachedFromVisualTree();
    }

    private void AttachCommandSubscription()
    {
        if (_command == null || _commandSubscription != null)
            return;

        _commandSubscription = new MacWeakCommandSubscription(this, _command, s_onCommandCanExecuteChanged);
    }

    private void DetachCommandSubscription()
    {
        MacWeakCommandSubscription? subscription = _commandSubscription;
        if (subscription == null)
            return;

        _commandSubscription = null;
        subscription.Detach();
    }

    private void OnCommandCanExecuteChanged(MacWeakCommandSubscription subscription)
    {
        if (!ReferenceEquals(_commandSubscription, subscription))
            return;

        SyncCommandCanExecute();
    }

    private void SyncCommandCanExecute()
    {
        ICommand? command = _command;
        if (command != null)
            IsEnabled = command.CanExecute(_commandParameter);
    }

    private void ExecuteCommand()
    {
        ICommand? command = _command;
        if (command == null)
            return;

        object? parameter = _commandParameter;
        if (command.CanExecute(parameter))
            command.Execute(parameter);
    }

    /// <summary>
    /// Immediately snaps the animated thumb to match <see cref="IsOn"/> without spring interpolation.
    /// </summary>
    public void SnapAnimation()
    {
        _knobSpring.SnapTo(_isOn ? 1.0 : 0.0);
        _pressStretchSpring.SnapTo(0.0);
        InvalidateVisual();
    }

    public override void OnPointerCaptureLost()
    {
        base.OnPointerCaptureLost();
        if (_pressedInside)
        {
            _pressedInside = false;
            _pressStretchSpring.SetTarget(0.0);
            InvalidateVisual();
        }
    }

    public override void OnPointerPressed(MacPointerEventArgs e)
    {
        if (e.Button != MacPointerButton.Left || !IsEnabled)
            return;

        _pressedInside = true;
        _pressStretchSpring.SetTarget(1.0);
        e.Handled = true;
        InvalidateVisual();
    }

    public override void OnPointerReleased(MacPointerEventArgs e)
    {
        if (!_pressedInside)
            return;

        _pressedInside = false;
        _pressStretchSpring.SetTarget(0.0);
        e.Handled = true;
        InvalidateVisual();

        if (IsEnabled && Bounds.Contains(e.Position))
            Toggle();
    }

    public override void OnKeyDown(MacKeyEventArgs e)
    {
        if (!IsEnabled) return;
        if (e.Key == MacKey.Space || e.Key == MacKey.Enter)
        {
            e.Handled = true;
            Toggle();
        }
    }

    public override bool HasActiveAnimation => !_knobSpring.IsSettled || !_pressStretchSpring.IsSettled || base.HasActiveAnimation;

    public override void OnAnimationTick(double deltaTime)
    {
        bool changed = false;
        if (!_knobSpring.IsSettled)
        {
            _knobSpring.Step(deltaTime);
            changed = true;
        }
        if (!_pressStretchSpring.IsSettled)
        {
            _pressStretchSpring.Step(deltaTime);
            changed = true;
        }

        if (changed)
            InvalidateVisual();
    }

    private (float Width, float Height) GetTrackSize() =>
        _size switch
        {
            ControlSize.Mini => (28f, 16f),
            ControlSize.Small => (34f, 19f),
            ControlSize.Regular => (40f, 22f),
            ControlSize.Large => (48f, 26f),
            _ => (40f, 22f)
        };

    protected override MacSize MeasureOverride(MacSize availableSize)
    {
        (float trackW, float trackH) = GetTrackSize();
        float fontSize = ControlSizeMetrics.GetFontSize(_size);
        MacTextStyle style = EffectiveTheme.Typography.Body with { FontSize = fontSize };

        float labelW = string.IsNullOrEmpty(_label)
            ? 0f
            : MacTextMetrics.MeasureSingleLineWidth(_label, style) + 10f;

        float h = Math.Max(trackH + 4f, fontSize * 1.45f);
        return new MacSize(trackW + labelW + Padding.Horizontal, h + Padding.Vertical);
    }

    protected override void OnRender(IMacCanvas canvas)
    {
        MacTheme theme = EffectiveTheme;
        MacRect inner = Bounds.Deflate(Padding);
        (float trackW, float trackH) = GetTrackSize();

        float trackY = inner.Y + (inner.Height - trackH) * 0.5f;
        MacRect trackRect = new(inner.X, trackY, trackW, trackH);
        MacCornerRadius trackRadius = new(trackH * 0.5f);

        // Focus ring halo
        if (IsFocused && IsEnabled && ShowFocusRing)
        {
            canvas.DrawRoundRect(
                trackRect.Inflate(2.5f, 2.5f),
                new MacCornerRadius(trackH * 0.5f + 2.5f),
                fill: null,
                stroke: ApplyElementOpacity(theme.FocusRingColor),
                strokeWidth: 3f,
                squircle: false);
        }

        double t = MathHelper.Clamp(_knobSpring.Value, 0.0, 1.0);
        MacColor offTrack = theme.IsDark
            ? MacColor.FromRgba(255, 255, 255, 0.16)
            : MacColor.FromRgba(0, 0, 0, 0.12);
        MacColor onTrack = theme.AccentColor;
        MacColor trackFill = MacColor.Lerp(offTrack, onTrack, t);

        MacColor offBorder = theme.BorderLow;
        MacColor onBorder = theme.AccentDark.WithOpacity(0.55);
        MacColor trackBorder = MacColor.Lerp(offBorder, onBorder, t);

        canvas.DrawRoundRect(
            trackRect,
            trackRadius,
            new MacSolidBrush(ApplyElementOpacity(trackFill)),
            stroke: ApplyElementOpacity(trackBorder),
            strokeWidth: 0.85f,
            squircle: false);

        canvas.DrawShadow(trackRect, trackRadius, theme.ControlRecessedShadow, squircle: false);

        // Circular white thumb that gently elongates horizontally while pressed (authentic NSSwitch / UISwitch)
        float inset = 2f;
        float knobD = trackH - inset * 2f;
        float stretch = (float)MathHelper.Clamp(_pressStretchSpring.Value, 0.0, 1.0) * (knobD * 0.22f);
        float knobW = knobD + stretch;

        float minX = trackRect.Left + inset;
        float maxX = trackRect.Right - inset - knobW;
        float knobX = minX + (maxX - minX) * (float)MathHelper.Clamp(_knobSpring.Value, -0.05, 1.05);
        float knobY = trackRect.Top + inset;

        MacRect knobRect = new(knobX, knobY, knobW, knobD);
        MacCornerRadius knobRadius = new(knobD * 0.5f);

        MacBoxShadow knobShadow = new(
            0f,
            1.5f,
            3.5f,
            0f,
            MacColor.FromRgba(0, 0, 0, theme.IsDark ? 0.42 : 0.24));
        canvas.DrawShadow(knobRect, knobRadius, knobShadow, squircle: false);

        canvas.DrawRoundRect(
            knobRect,
            knobRadius,
            MacLinearGradientBrush.Vertical(
                ApplyElementOpacity(MacColor.White),
                ApplyElementOpacity(MacColor.FromHex("#F6F6F8"))),
            stroke: ApplyElementOpacity(MacColor.FromRgba(0, 0, 0, 0.08)),
            strokeWidth: 0.5f,
            squircle: false);

        if (!string.IsNullOrEmpty(_label))
        {
            float fontSize = ControlSizeMetrics.GetFontSize(_size);
            MacTextStyle textStyle = theme.Typography.GetStyle(
                MacTypographyRole.Body,
                ApplyElementOpacity(theme.LabelColor),
                MacTextAlignment.Start) with
            {
                FontSize = fontSize,
                VerticalAlignment = MacVerticalAlignment.Center
            };

            MacRect labelRect = new(
                trackRect.Right + 10f,
                inner.Y,
                Math.Max(0f, inner.Right - (trackRect.Right + 10f)),
                inner.Height);
            canvas.DrawText(_label, labelRect, textStyle);
        }
    }

    public override MacAccessibilityRole GetAccessibilityRole() => MacAccessibilityRole.ToggleSwitch;

    public override string GetAccessibilityName()
    {
        if (!string.IsNullOrEmpty(AccessibilityName))
            return AccessibilityName!;
        if (!string.IsNullOrEmpty(_label))
            return _label;
        return Name ?? string.Empty;
    }

    public override string? GetAccessibilityValue() => _isOn ? "On" : "Off";

    public override bool? GetAccessibilityCheckedState() => _isOn;
}
