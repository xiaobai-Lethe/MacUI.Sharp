using System.Windows.Input;
using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Core;
using MacUI.Sharp.Primitives;
using MacUI.Sharp.Theme;

namespace MacUI.Sharp.Controls;

/// <summary>
/// Authentic Apple macOS stateful toggle button that remains illuminated in the active macOS
/// accent or Liquid Glass tint when <see cref="IsChecked"/> is <see langword="true"/>.
/// </summary>
public class MacToggleButton : MacElement
{
    private static readonly Action<MacElement, MacWeakCommandSubscription> s_onCommandCanExecuteChanged =
        static (element, subscription) => ((MacToggleButton)element).OnCommandCanExecuteChanged(subscription);

    private string _text;
    private MacIconGlyph _icon;
    private bool _isChecked;
    private Theme.ControlSize _controlSize = Theme.ControlSize.Regular;
    private bool _pressedInside;
    private ICommand? _command;
    private object? _commandParameter;
    private MacWeakCommandSubscription? _commandSubscription;

    public event Action<bool>? CheckedChanged;

    public MacToggleButton(
        string text = "",
        MacIconGlyph icon = MacIconGlyph.None,
        bool isChecked = false,
        Theme.ControlSize controlSize = Theme.ControlSize.Regular)
    {
        _text = text ?? string.Empty;
        _icon = icon;
        _isChecked = isChecked;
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

    public bool IsChecked
    {
        get => _isChecked;
        set
        {
            if (_isChecked == value) return;
            _isChecked = value;
            InvalidateVisual();
            CheckedChanged?.Invoke(_isChecked);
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
    /// Optional <see cref="ICommand"/> invoked when the toggle button is activated.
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
    /// Flips <see cref="IsChecked"/>, raises <see cref="CheckedChanged"/>, and invokes <see cref="Command"/> when enabled.
    /// </summary>
    public void Toggle()
    {
        if (!IsEnabled)
            return;
        IsChecked = !_isChecked;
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

    public override void OnPointerCaptureLost()
    {
        base.OnPointerCaptureLost();
        if (_pressedInside)
        {
            _pressedInside = false;
            InvalidateVisual();
        }
    }

    public override void OnPointerPressed(MacPointerEventArgs e)
    {
        if (e.Button != MacPointerButton.Left || !IsEnabled)
            return;

        _pressedInside = true;
        e.Handled = true;
        InvalidateVisual();
    }

    public override void OnPointerReleased(MacPointerEventArgs e)
    {
        if (!_pressedInside)
            return;

        _pressedInside = false;
        e.Handled = true;
        InvalidateVisual();

        if (IsEnabled && Bounds.Contains(e.Position))
            Toggle();
    }

    public override void OnKeyDown(MacKeyEventArgs e)
    {
        if (!IsEnabled)
            return;

        if (e.Key == MacKey.Space || e.Key == MacKey.Enter)
        {
            e.Handled = true;
            Toggle();
        }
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
            Weight = _isChecked ? MacFontWeight.SemiBold : MacFontWeight.Medium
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
        bool pressed = IsPressed || _pressedInside;
        float radius = MacButtonChrome.GetButtonCornerRadius(Bounds, _controlSize, theme.IsLiquidGlass);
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

        MacColor foreground = _isChecked
            ? MacButtonChrome.DrawIlluminatedAccentSurface(
                canvas,
                Bounds,
                corner,
                theme,
                IsHovered,
                pressed,
                ApplyElementOpacity,
                squircle: true)
            : MacButtonChrome.DrawButtonSurface(
                canvas,
                Bounds,
                corner,
                theme,
                MacButtonVariant.Secondary,
                IsHovered,
                pressed,
                ApplyElementOpacity,
                squircle: true);

        float fontSize = ControlSizeMetrics.GetFontSize(_controlSize);
        float iconSize = ControlSizeMetrics.GetIconSize(_controlSize);
        MacColor effectiveFg = ApplyElementOpacity(foreground);

        MacTextStyle textStyle = theme.Typography.Body with
        {
            FontSize = fontSize,
            Weight = _isChecked ? MacFontWeight.SemiBold : MacFontWeight.Medium,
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
            effectiveFg,
            iconStrokeWidth: _isChecked ? 1.75f : 1.6f);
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
        return "Toggle Button";
    }

    /// <inheritdoc />
    public override string? GetAccessibilityValue() => _isChecked ? "Checked" : "Unchecked";

    /// <inheritdoc />
    public override bool? GetAccessibilityCheckedState() => _isChecked;
}
