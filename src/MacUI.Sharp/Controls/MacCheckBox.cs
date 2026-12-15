using System.Windows.Input;
using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Core;
using MacUI.Sharp.Primitives;
using MacUI.Sharp.Theme;

namespace MacUI.Sharp.Controls;

/// <summary>
/// Authentic Apple macOS checkbox with 16x16 Squircle box, recessed unchecked inset shadow,
/// vertical accent gradient when checked, crisp white checkmark or indeterminate dash, and optional label.
/// </summary>
public class MacCheckBox : MacElement
{
    private static readonly Action<MacElement, MacWeakCommandSubscription> s_onCommandCanExecuteChanged =
        static (element, subscription) => ((MacCheckBox)element).OnCommandCanExecuteChanged(subscription);

    private bool _isChecked;
    private bool _isIndeterminate;
    private string _label;
    private ControlSize _size = ControlSize.Regular;
    private bool _pressedInside;
    private ICommand? _command;
    private object? _commandParameter;
    private MacWeakCommandSubscription? _commandSubscription;

    public event Action<bool>? CheckedChanged;

    public MacCheckBox(string label = "", bool isChecked = false)
    {
        _label = label ?? string.Empty;
        _isChecked = isChecked;
        IsFocusable = true;
        Cursor = MacCursorType.Hand;
    }

    public bool IsChecked
    {
        get => _isChecked;
        set
        {
            if (_isChecked == value && !_isIndeterminate) return;
            _isChecked = value;
            _isIndeterminate = false;
            InvalidateVisual();
            CheckedChanged?.Invoke(_isChecked);
        }
    }

    public bool IsIndeterminate
    {
        get => _isIndeterminate;
        set
        {
            if (_isIndeterminate == value) return;
            _isIndeterminate = value;
            InvalidateVisual();
        }
    }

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
    /// Optional <see cref="ICommand"/> invoked when the checkbox is toggled via pointer or keyboard.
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
    /// Toggles <see cref="IsChecked"/> (clearing <see cref="IsIndeterminate"/> when active), raises
    /// <see cref="CheckedChanged"/>, and invokes <see cref="Command"/> when enabled.
    /// </summary>
    public void Toggle()
    {
        if (!IsEnabled) return;
        if (_isIndeterminate)
        {
            _isIndeterminate = false;
            _isChecked = true;
            InvalidateVisual();
            CheckedChanged?.Invoke(_isChecked);
            ExecuteCommand();
            return;
        }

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
        if (!_pressedInside) return;
        _pressedInside = false;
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

    protected override MacSize MeasureOverride(MacSize availableSize)
    {
        MacTheme theme = EffectiveTheme;
        float boxSize = ControlSizeMetrics.GetCheckboxSize(_size);
        float fontSize = ControlSizeMetrics.GetFontSize(_size);
        MacTextStyle style = theme.Typography.Body with { FontSize = fontSize };

        float textW = string.IsNullOrEmpty(_label) ? 0f : MacTextMetrics.MeasureSingleLineWidth(_label, style) + 8f;
        float h = Math.Max(boxSize + 6f, fontSize * 1.45f);
        return new MacSize(boxSize + textW + Padding.Horizontal, h + Padding.Vertical);
    }

    protected override void OnRender(IMacCanvas canvas)
    {
        MacTheme theme = EffectiveTheme;
        MacRect inner = Bounds.Deflate(Padding);
        float boxSize = ControlSizeMetrics.GetCheckboxSize(_size);
        float boxY = inner.Y + (inner.Height - boxSize) * 0.5f;
        MacRect boxRect = new(inner.X, boxY, boxSize, boxSize);

        float radius = boxSize * (4.5f / 16f);
        MacCornerRadius corner = new(radius);
        bool active = _isChecked || _isIndeterminate;
        bool pressed = IsPressed || _pressedInside;

        // Focus halo around checkbox box
        DrawFocusRing(canvas, boxRect, radius);

        if (active)
        {
            MacColor top = pressed ? theme.AccentDark : theme.AccentLight;
            MacColor bottom = pressed ? theme.AccentDark2 : theme.AccentColor;

            canvas.DrawRoundRect(
                boxRect,
                corner,
                MacLinearGradientBrush.Vertical(ApplyElementOpacity(top), ApplyElementOpacity(bottom)),
                stroke: ApplyElementOpacity(theme.AccentDark2.WithOpacity(0.50)),
                strokeWidth: 0.75f,
                squircle: true);

            // Inner specular top highlight
            canvas.DrawRoundRect(
                boxRect.Deflate(0.75f),
                new MacCornerRadius(Math.Max(1f, radius - 0.75f)),
                fill: null,
                stroke: ApplyElementOpacity(MacColor.FromRgba(255, 255, 255, 0.24)),
                strokeWidth: 0.75f,
                squircle: true);

            MacColor glyphColor = ApplyElementOpacity(MacColor.White);
            if (_isIndeterminate)
            {
                float cy = boxRect.CenterY;
                float inset = boxSize * 0.24f;
                canvas.DrawLine(
                    new MacPoint(boxRect.Left + inset, cy),
                    new MacPoint(boxRect.Right - inset, cy),
                    glyphColor,
                    Math.Max(1.6f, boxSize * 0.125f),
                    roundCap: true);
            }
            else
            {
                var check = new MacVectorPath()
                    .MoveTo(boxRect.X + boxSize * 0.22f, boxRect.Y + boxSize * 0.53f)
                    .LineTo(boxRect.X + boxSize * 0.42f, boxRect.Y + boxSize * 0.74f)
                    .LineTo(boxRect.X + boxSize * 0.79f, boxRect.Y + boxSize * 0.28f);

                canvas.DrawPath(check, fill: null, stroke: glyphColor, strokeWidth: Math.Max(1.75f, boxSize * 0.13f), roundCap: true);
            }
        }
        else
        {
            MacColor fill = pressed
                ? theme.ControlPressedBackground
                : IsHovered
                    ? theme.ControlHoverBackground
                    : theme.InputBackground;

            canvas.DrawRoundRect(
                boxRect,
                corner,
                new MacSolidBrush(ApplyElementOpacity(fill)),
                stroke: ApplyElementOpacity(theme.BorderHigh),
                strokeWidth: 1f,
                squircle: true);

            // Recessed inset shadow inside unchecked box
            canvas.DrawShadow(boxRect, corner, theme.ControlRecessedShadow, squircle: true);
        }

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

            MacRect textRect = new(boxRect.Right + 8f, inner.Y, Math.Max(0f, inner.Right - (boxRect.Right + 8f)), inner.Height);
            canvas.DrawText(_label, textRect, textStyle);
        }
    }

    public override MacAccessibilityRole GetAccessibilityRole() => MacAccessibilityRole.CheckBox;

    public override string GetAccessibilityName()
    {
        if (!string.IsNullOrEmpty(AccessibilityName))
            return AccessibilityName!;
        if (!string.IsNullOrEmpty(_label))
            return _label;
        return Name ?? string.Empty;
    }

    public override string? GetAccessibilityValue() =>
        _isIndeterminate ? "Indeterminate" : (_isChecked ? "Checked" : "Unchecked");

    public override bool? GetAccessibilityCheckedState() =>
        _isIndeterminate ? (bool?)null : _isChecked;
}
