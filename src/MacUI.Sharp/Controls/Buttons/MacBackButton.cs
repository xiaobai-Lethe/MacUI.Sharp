using System.Windows.Input;
using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Core;
using MacUI.Sharp.Primitives;
using MacUI.Sharp.Theme;

namespace MacUI.Sharp.Controls;

/// <summary>
/// Authentic Apple macOS navigation back button featuring a crisp SF-style left chevron (&lt;),
/// soft Squircle or Liquid Glass hover/pressed pill, and optional trailing navigation title.
/// </summary>
public class MacBackButton : MacElement
{
    private static readonly Action<MacElement, MacWeakCommandSubscription> s_onCommandCanExecuteChanged =
        static (element, subscription) => ((MacBackButton)element).OnCommandCanExecuteChanged(subscription);

    private string? _label;
    private Theme.ControlSize _controlSize = Theme.ControlSize.Regular;
    private bool _showBackground;
    private bool _pressedInside;
    private ICommand? _command;
    private object? _commandParameter;
    private MacWeakCommandSubscription? _commandSubscription;

    public event Action? Clicked;

    public MacBackButton(
        string? label = null,
        Theme.ControlSize controlSize = Theme.ControlSize.Regular)
    {
        _label = label;
        _controlSize = controlSize;
        IsFocusable = true;
        Cursor = MacCursorType.Hand;
    }

    public string? Label
    {
        get => _label;
        set
        {
            if (string.Equals(_label, value, StringComparison.Ordinal)) return;
            _label = value;
            InvalidateMeasure();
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

    public bool ShowBackground
    {
        get => _showBackground;
        set
        {
            if (_showBackground == value) return;
            _showBackground = value;
            InvalidateVisual();
        }
    }

    /// <summary>
    /// Optional <see cref="ICommand"/> invoked when the back button is clicked or activated via keyboard.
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
    /// Programmatically triggers navigation back, raising <see cref="Clicked"/> and invoking <see cref="Command"/> when enabled.
    /// </summary>
    public void Click()
    {
        if (!IsEnabled)
            return;
        Clicked?.Invoke();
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
            Click();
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

    private float GetChevronBoxSize() =>
        _controlSize switch
        {
            Theme.ControlSize.Mini => 11f,
            Theme.ControlSize.Small => 13f,
            Theme.ControlSize.Regular => 15f,
            Theme.ControlSize.Large => 17f,
            _ => 15f
        };

    protected override MacSize MeasureOverride(MacSize availableSize)
    {
        float height = MacButtonChrome.GetIconButtonSize(_controlSize);
        bool hasLabel = !string.IsNullOrEmpty(_label);

        if (!hasLabel)
            return new MacSize(height + Padding.Horizontal, height + Padding.Vertical);

        float fontSize = ControlSizeMetrics.GetFontSize(_controlSize);
        MacTextStyle style = EffectiveTheme.Typography.Body with
        {
            FontSize = fontSize,
            Weight = MacFontWeight.Medium
        };

        float chevronW = GetChevronBoxSize();
        float gap = 3.5f;
        float textW = MacTextMetrics.MeasureSingleLineWidth(_label!, style);
        float horizontalPad = _controlSize switch
        {
            Theme.ControlSize.Mini => 10f,
            Theme.ControlSize.Small => 14f,
            Theme.ControlSize.Regular => 16f,
            Theme.ControlSize.Large => 20f,
            _ => 16f
        };

        float width = Math.Max(height + 12f, chevronW + gap + textW + horizontalPad);
        return new MacSize(width + Padding.Horizontal, height + Padding.Vertical);
    }

    protected override void OnRender(IMacCanvas canvas)
    {
        if (Bounds.IsEmpty)
            return;

        MacTheme theme = EffectiveTheme;
        bool pressed = IsPressed || _pressedInside;
        bool hasLabel = !string.IsNullOrEmpty(_label);

        float radius = theme.IsLiquidGlass
            ? Bounds.Height * 0.5f
            : MacButtonChrome.GetButtonCornerRadius(Bounds, _controlSize, isLiquidGlass: false);
        MacCornerRadius corner = new(radius);
        bool useSquircle = !theme.IsLiquidGlass;

        if (IsFocused && IsEnabled)
        {
            MacButtonChrome.DrawFocusRing(
                canvas,
                Bounds,
                radius,
                ApplyElementOpacity(theme.FocusRingColor),
                squircle: useSquircle);
        }

        if (_showBackground)
        {
            MacButtonVariant bgVariant = theme.IsLiquidGlass ? MacButtonVariant.Glass : MacButtonVariant.Secondary;
            MacButtonChrome.DrawButtonSurface(
                canvas,
                Bounds,
                corner,
                theme,
                bgVariant,
                IsHovered,
                pressed,
                ApplyElementOpacity,
                squircle: useSquircle);
        }
        else
        {
            MacButtonChrome.DrawSoftHoverPill(
                canvas,
                Bounds,
                corner,
                theme,
                IsHovered,
                pressed,
                ApplyElementOpacity,
                squircle: useSquircle);
        }

        MacColor fg = IsHovered || pressed || _showBackground
            ? theme.LabelColor
            : theme.LabelColor.MultiplyOpacity(0.86);
        if (pressed)
            fg = theme.IsDark ? fg.Lighten(10) : fg.Darken(12);
        MacColor effectiveFg = ApplyElementOpacity(fg);

        float chevronSize = GetChevronBoxSize();
        float strokeWidth = _controlSize == Theme.ControlSize.Mini ? 1.55f : 1.85f;

        if (!hasLabel)
        {
            // Optical -0.6px horizontal nudge centers the visual mass of '<' cleanly inside the pill
            MacRect chevronRect = new(
                Bounds.X + (Bounds.Width - chevronSize) * 0.5f - 0.6f,
                Bounds.Y + (Bounds.Height - chevronSize) * 0.5f,
                chevronSize,
                chevronSize);
            MacButtonChrome.DrawChevron(canvas, chevronRect, MacChevronDirection.Left, effectiveFg, strokeWidth);
            return;
        }

        float fontSize = ControlSizeMetrics.GetFontSize(_controlSize);
        MacTextStyle textStyle = theme.Typography.Body with
        {
            FontSize = fontSize,
            Weight = MacFontWeight.Medium,
            Color = effectiveFg,
            Alignment = MacTextAlignment.Start,
            VerticalAlignment = MacVerticalAlignment.Center
        };

        float measuredTextW = canvas.MeasureText(_label!, textStyle).Width;
        float gap = 3.5f;
        float horizontalPad = 8f;
        float maxTextW = Math.Max(0f, Bounds.Width - chevronSize - gap - horizontalPad * 2f);
        float textW = Math.Min(maxTextW, measuredTextW);
        float groupW = chevronSize + gap + textW;
        float startX = Bounds.X + (Bounds.Width - groupW) * 0.5f;

        MacRect iconRect = new(
            startX,
            Bounds.Y + (Bounds.Height - chevronSize) * 0.5f,
            chevronSize,
            chevronSize);
        MacButtonChrome.DrawChevron(canvas, iconRect, MacChevronDirection.Left, effectiveFg, strokeWidth);

        bool fitsWithoutTrim = measuredTextW <= maxTextW + 0.5f;
        MacRect textRect = new(
            iconRect.Right + gap,
            Bounds.Y,
            Math.Max(0f, fitsWithoutTrim ? measuredTextW + 2f : maxTextW),
            Bounds.Height);

        canvas.DrawText(
            _label!,
            textRect,
            textStyle with
            {
                Trimming = fitsWithoutTrim ? MacTextTrimming.None : MacTextTrimming.CharacterEllipsis
            });
    }

    /// <inheritdoc />
    public override MacAccessibilityRole GetAccessibilityRole() => MacAccessibilityRole.Button;

    /// <inheritdoc />
    public override string GetAccessibilityName()
    {
        if (!string.IsNullOrWhiteSpace(AccessibilityName))
            return AccessibilityName!;
        if (!string.IsNullOrWhiteSpace(_label))
            return _label!;
        if (!string.IsNullOrWhiteSpace(Tooltip))
            return Tooltip!;
        if (!string.IsNullOrWhiteSpace(Name))
            return Name!;
        return "Back";
    }
}
