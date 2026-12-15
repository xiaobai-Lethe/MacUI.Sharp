using System.Windows.Input;
using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Core;
using MacUI.Sharp.Primitives;
using MacUI.Sharp.Theme;

namespace MacUI.Sharp.Controls;

/// <summary>
/// Authentic Apple macOS circular radio button with recessed border when unselected,
/// accent gradient and crisp white center dot when selected, and automatic sibling group exclusivity.
/// </summary>
public class MacRadioButton : MacElement
{
    private static readonly Action<MacElement, MacWeakCommandSubscription> s_onCommandCanExecuteChanged =
        static (element, subscription) => ((MacRadioButton)element).OnCommandCanExecuteChanged(subscription);

    private bool _isSelected;
    private string _label;
    private string _groupName = string.Empty;
    private ControlSize _size = ControlSize.Regular;
    private bool _pressedInside;
    private ICommand? _command;
    private object? _commandParameter;
    private MacWeakCommandSubscription? _commandSubscription;

    public event Action<bool>? SelectedChanged;

    public MacRadioButton(string label = "", string groupName = "", bool isSelected = false)
    {
        _label = label ?? string.Empty;
        _groupName = groupName ?? string.Empty;
        _isSelected = isSelected;
        IsFocusable = true;
        Cursor = MacCursorType.Hand;
    }

    public bool IsSelected
    {
        get => _isSelected;
        set
        {
            if (_isSelected == value) return;
            _isSelected = value;
            if (_isSelected)
                UnselectGroupSiblings();
            InvalidateVisual();
            SelectedChanged?.Invoke(_isSelected);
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

    public string GroupName
    {
        get => _groupName;
        set => _groupName = value ?? string.Empty;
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
    /// Optional <see cref="ICommand"/> invoked when the radio button is selected via pointer or keyboard.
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
    /// Selects this radio button, unselects sibling radio buttons in the same group, and invokes
    /// <see cref="Command"/> when enabled.
    /// </summary>
    public void Select()
    {
        if (!IsEnabled) return;
        IsSelected = true;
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

    private void UnselectGroupSiblings()
    {
        if (Parent == null)
            return;

        // If GroupName is specified, search the nearest container root or parent siblings matching GroupName
        if (!string.IsNullOrEmpty(_groupName))
        {
            MacElement searchRoot = Parent;
            while (searchRoot.Parent != null)
                searchRoot = searchRoot.Parent;

            foreach (MacElement element in searchRoot.WalkVisualTree())
            {
                if (element is MacRadioButton sibling &&
                    !ReferenceEquals(sibling, this) &&
                    string.Equals(sibling._groupName, _groupName, StringComparison.Ordinal) &&
                    sibling._isSelected)
                {
                    sibling._isSelected = false;
                    sibling.InvalidateVisual();
                    sibling.SelectedChanged?.Invoke(false);
                }
            }
            return;
        }

        // Default: unselect direct siblings under the same parent with empty GroupName
        for (int i = 0; i < Parent.Children.Count; i++)
        {
            if (Parent.Children[i] is MacRadioButton sibling &&
                !ReferenceEquals(sibling, this) &&
                string.IsNullOrEmpty(sibling._groupName) &&
                sibling._isSelected)
            {
                sibling._isSelected = false;
                sibling.InvalidateVisual();
                sibling.SelectedChanged?.Invoke(false);
            }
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
            Select();
    }

    public override void OnKeyDown(MacKeyEventArgs e)
    {
        if (!IsEnabled) return;
        if (e.Key == MacKey.Space || e.Key == MacKey.Enter)
        {
            e.Handled = true;
            Select();
        }
    }

    protected override MacSize MeasureOverride(MacSize availableSize)
    {
        MacTheme theme = EffectiveTheme;
        float diameter = ControlSizeMetrics.GetCheckboxSize(_size);
        float fontSize = ControlSizeMetrics.GetFontSize(_size);
        MacTextStyle style = theme.Typography.Body with { FontSize = fontSize };

        float textW = string.IsNullOrEmpty(_label) ? 0f : MacTextMetrics.MeasureSingleLineWidth(_label, style) + 8f;
        float h = Math.Max(diameter + 6f, fontSize * 1.45f);
        return new MacSize(diameter + textW + Padding.Horizontal, h + Padding.Vertical);
    }

    protected override void OnRender(IMacCanvas canvas)
    {
        MacTheme theme = EffectiveTheme;
        MacRect inner = Bounds.Deflate(Padding);
        float diameter = ControlSizeMetrics.GetCheckboxSize(_size);
        float circleY = inner.Y + (inner.Height - diameter) * 0.5f;
        MacRect circle = new(inner.X, circleY, diameter, diameter);
        bool pressed = IsPressed || _pressedInside;

        // Focus ring halo
        if (IsFocused && IsEnabled && ShowFocusRing)
        {
            canvas.DrawEllipse(
                circle.Inflate(2.5f, 2.5f),
                fill: null,
                stroke: ApplyElementOpacity(theme.FocusRingColor),
                strokeWidth: 3f);
        }

        if (_isSelected)
        {
            MacColor top = pressed ? theme.AccentDark : theme.AccentLight;
            MacColor bottom = pressed ? theme.AccentDark2 : theme.AccentColor;

            canvas.DrawEllipse(
                circle,
                MacLinearGradientBrush.Vertical(ApplyElementOpacity(top), ApplyElementOpacity(bottom)),
                stroke: ApplyElementOpacity(theme.AccentDark2.WithOpacity(0.50)),
                strokeWidth: 0.75f);

            // Crisp white macOS center pip
            float dotSize = Math.Max(5f, diameter * 0.375f);
            MacRect dotRect = new(
                circle.CenterX - dotSize * 0.5f,
                circle.CenterY - dotSize * 0.5f,
                dotSize,
                dotSize);

            canvas.DrawShadow(
                dotRect,
                new MacCornerRadius(dotSize * 0.5f),
                new MacBoxShadow(0f, 0.75f, 1.5f, 0f, MacColor.FromRgba(0, 0, 0, 0.25)),
                squircle: false);

            canvas.DrawEllipse(dotRect, new MacSolidBrush(ApplyElementOpacity(MacColor.White)));
        }
        else
        {
            MacColor fill = pressed
                ? theme.ControlPressedBackground
                : IsHovered
                    ? theme.ControlHoverBackground
                    : theme.InputBackground;

            canvas.DrawEllipse(
                circle,
                new MacSolidBrush(ApplyElementOpacity(fill)),
                stroke: ApplyElementOpacity(theme.BorderHigh),
                strokeWidth: 1f);

            canvas.DrawShadow(
                circle,
                new MacCornerRadius(diameter * 0.5f),
                theme.ControlRecessedShadow,
                squircle: false);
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

            MacRect textRect = new(circle.Right + 8f, inner.Y, Math.Max(0f, inner.Right - (circle.Right + 8f)), inner.Height);
            canvas.DrawText(_label, textRect, textStyle);
        }
    }

    public override MacAccessibilityRole GetAccessibilityRole() => MacAccessibilityRole.RadioButton;

    public override string GetAccessibilityName()
    {
        if (!string.IsNullOrEmpty(AccessibilityName))
            return AccessibilityName!;
        if (!string.IsNullOrEmpty(_label))
            return _label;
        return Name ?? string.Empty;
    }

    public override string? GetAccessibilityValue() => _isSelected ? "Selected" : "Unselected";

    public override bool? GetAccessibilityCheckedState() => _isSelected;
}
