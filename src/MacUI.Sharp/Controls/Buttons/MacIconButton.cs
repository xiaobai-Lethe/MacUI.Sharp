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
    private MacIconGlyph _icon;
    private Theme.ControlSize _controlSize = Theme.ControlSize.Regular;
    private bool _isCircular;
    private bool _showBackground;
    private string? _tooltipText;
    private MacColor? _iconColor;
    private bool _pressedInside;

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
    /// Programmatically triggers the button and raises <see cref="Clicked"/> when enabled.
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

        if (_icon != MacIconGlyph.None)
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

            MacColor baseColor = _iconColor ?? (IsHovered || pressed || _showBackground
                ? theme.LabelColor
                : theme.LabelColor.MultiplyOpacity(0.84));
            if (pressed)
                baseColor = theme.IsDark ? baseColor.Lighten(10) : baseColor.Darken(12);

            MacRect iconRect = new(
                surfaceRect.X + (surfaceRect.Width - iconSize) * 0.5f,
                surfaceRect.Y + (surfaceRect.Height - iconSize) * 0.5f,
                iconSize,
                iconSize);

            float strokeW = _controlSize == Theme.ControlSize.Mini ? 1.45f : 1.65f;
            MacGlyphPaths.DrawGlyph(canvas, _icon, iconRect, ApplyElementOpacity(baseColor), strokeW);
        }
    }
}
