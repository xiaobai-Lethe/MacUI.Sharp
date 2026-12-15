using System.Windows.Input;
using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Core;
using MacUI.Sharp.Primitives;
using MacUI.Sharp.Theme;

namespace MacUI.Sharp.Controls;

/// <summary>
/// Authentic Apple macOS icon-only action and toolbar button (<c>macos_ui</c> IconButton / ToolbarIconButton)
/// with soft circular or Squircle hover pill, optional raised/Liquid Glass bezel, pressed tactile feedback,
/// and keyboard activation.
/// </summary>
public class MacIconButton : MacElement
{
    private static readonly Action<MacElement, MacWeakCommandSubscription> s_onCommandCanExecuteChanged =
        static (element, subscription) => ((MacIconButton)element).OnCommandCanExecuteChanged(subscription);

    private MacIconGlyph _icon;
    private MacSvgDocument? _svgIcon;
    private MacImageSource? _imageIcon;
    private Theme.ControlSize _controlSize = Theme.ControlSize.Regular;
    private bool _isCircular;
    private bool _showBackground;
    private string? _tooltipText;
    private MacColor? _iconColor;
    private bool _pressedInside;
    private ICommand? _command;
    private object? _commandParameter;
    private MacWeakCommandSubscription? _commandSubscription;

    public event Action? Clicked;

    public MacIconButton(
        MacIconGlyph icon = MacIconGlyph.None,
        Theme.ControlSize controlSize = Theme.ControlSize.Regular,
        bool isCircular = false,
        bool showBackground = false,
        string? tooltipText = null)
    {
        _icon = icon;
        _controlSize = controlSize;
        _isCircular = isCircular;
        _showBackground = showBackground;
        _tooltipText = tooltipText;
        IsFocusable = true;
        Cursor = MacCursorType.Hand;
    }

    public MacIconGlyph Icon
    {
        get => _icon;
        set
        {
            if (_icon == value) return;
            _icon = value;
            InvalidateVisual();
        }
    }

    /// <summary>
    /// Optional multi-layer <see cref="MacSvgDocument"/> rendered inside the icon area.
    /// Takes rendering priority over <see cref="ImageIcon"/> and <see cref="Icon"/>.
    /// </summary>
    public MacSvgDocument? SvgIcon
    {
        get => _svgIcon;
        set
        {
            if (ReferenceEquals(_svgIcon, value))
                return;
            _svgIcon = value;
            InvalidateVisual();
        }
    }

    /// <summary>
    /// Optional raster <see cref="MacImageSource"/> rendered inside the icon area with uniform aspect-preserving scaling.
    /// Used when <see cref="SvgIcon"/> is <see langword="null"/>, taking priority over <see cref="Icon"/>.
    /// </summary>
    public MacImageSource? ImageIcon
    {
        get => _imageIcon;
        set
        {
            if (ReferenceEquals(_imageIcon, value))
                return;
            _imageIcon = value;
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

    public bool IsCircular
    {
        get => _isCircular;
        set
        {
            if (_isCircular == value) return;
            _isCircular = value;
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

    public string? TooltipText
    {
        get => _tooltipText;
        set
        {
            if (string.Equals(_tooltipText, value, StringComparison.Ordinal)) return;
            _tooltipText = value;
            InvalidateVisual();
        }
    }

    /// <inheritdoc />
    public override string? ResolveTooltipText(MacPoint windowPoint, out string? shortcut)
    {
        shortcut = TooltipShortcut;
        if (!string.IsNullOrWhiteSpace(_tooltipText))
            return _tooltipText;

        return base.ResolveTooltipText(windowPoint, out shortcut);
    }

    public MacColor? IconColor
    {
        get => _iconColor;
        set
        {
            if (_iconColor == value) return;
            _iconColor = value;
            InvalidateVisual();
        }
    }

    /// <summary>
    /// Optional <see cref="ICommand"/> invoked when the button is clicked or activated via keyboard.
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
    /// Programmatically triggers the button, raising <see cref="Clicked"/> and invoking <see cref="Command"/> when enabled.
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

    protected override MacSize MeasureOverride(MacSize availableSize)
    {
        float side = MacButtonChrome.GetIconButtonSize(_controlSize);
        return new MacSize(side + Padding.Horizontal, side + Padding.Vertical);
    }

    protected override void OnRender(IMacCanvas canvas)
    {
        if (Bounds.IsEmpty)
            return;

        MacTheme theme = EffectiveTheme;
        bool pressed = IsPressed || _pressedInside;
        float minDim = Math.Min(Bounds.Width, Bounds.Height);

        MacRect surfaceRect = _isCircular
            ? new MacRect(
                Bounds.X + (Bounds.Width - minDim) * 0.5f,
                Bounds.Y + (Bounds.Height - minDim) * 0.5f,
                minDim,
                minDim)
            : Bounds;

        float radius = _isCircular
            ? minDim * 0.5f
            : MacButtonChrome.GetButtonCornerRadius(surfaceRect, _controlSize, theme.IsLiquidGlass);
        MacCornerRadius corner = new(radius);
        bool useSquircle = !_isCircular;

        if (IsFocused && IsEnabled)
        {
            MacButtonChrome.DrawFocusRing(
                canvas,
                surfaceRect,
                radius,
                ApplyElementOpacity(theme.FocusRingColor),
                squircle: useSquircle);
        }

        if (_showBackground)
        {
            MacButtonVariant bgVariant = theme.IsLiquidGlass ? MacButtonVariant.Glass : MacButtonVariant.Secondary;
            MacButtonChrome.DrawButtonSurface(
                canvas,
                surfaceRect,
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
                surfaceRect,
                corner,
                theme,
                IsHovered,
                pressed,
                ApplyElementOpacity,
                squircle: useSquircle);
        }

        if (_svgIcon != null || _imageIcon != null || _icon != MacIconGlyph.None)
        {
            float iconSize = _controlSize switch
            {
                Theme.ControlSize.Mini => 11f,
                Theme.ControlSize.Small => 13f,
                Theme.ControlSize.Regular => 15f,
                Theme.ControlSize.Large => 18f,
                _ => 15f
            };

            iconSize = Math.Min(iconSize, Math.Max(4f, minDim - 6f));

            MacRect iconRect = new(
                surfaceRect.X + (surfaceRect.Width - iconSize) * 0.5f,
                surfaceRect.Y + (surfaceRect.Height - iconSize) * 0.5f,
                iconSize,
                iconSize);

            if (_svgIcon != null)
            {
                MacColor tintColor = ResolveIconColor(theme, pressed);
                _svgIcon.Render(canvas, iconRect, EffectiveOpacity, tintColor);
            }
            else if (_imageIcon != null)
            {
                canvas.DrawImage(_imageIcon, iconRect, MacImageStretch.Uniform, opacity: EffectiveOpacity);
            }
            else
            {
                MacColor baseColor = ResolveIconColor(theme, pressed);
                float strokeW = _controlSize == Theme.ControlSize.Mini ? 1.45f : 1.65f;
                MacGlyphPaths.DrawGlyph(canvas, _icon, iconRect, ApplyElementOpacity(baseColor), strokeW);
            }
        }
    }

    private MacColor ResolveIconColor(MacTheme theme, bool pressed)
    {
        MacColor baseColor = _iconColor ?? (IsHovered || pressed || _showBackground
            ? theme.LabelColor
            : theme.LabelColor.MultiplyOpacity(0.84));
        if (pressed)
            baseColor = theme.IsDark ? baseColor.Lighten(10) : baseColor.Darken(12);
        return baseColor;
    }

    /// <inheritdoc />
    public override MacAccessibilityRole GetAccessibilityRole() => MacAccessibilityRole.Button;

    /// <inheritdoc />
    public override string GetAccessibilityName()
    {
        if (!string.IsNullOrWhiteSpace(AccessibilityName))
            return AccessibilityName!;
        if (!string.IsNullOrWhiteSpace(_tooltipText))
            return _tooltipText!;
        if (!string.IsNullOrWhiteSpace(Tooltip))
            return Tooltip!;
        if (!string.IsNullOrWhiteSpace(Name))
            return Name!;
        return "Icon Button";
    }
}
