using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Core;
using MacUI.Sharp.Primitives;
using MacUI.Sharp.Theme;

namespace MacUI.Sharp.Controls;

/// <summary>
/// Iconic Apple macOS circular help button (<c>NSButton.BezelStyle.helpButton</c>) featuring a
/// 20-22px recessed/elevated circular bezel, hairline rim, soft drop shadow, Liquid Glass support,
/// and optically centered '?' glyph.
/// </summary>
public class MacHelpButton : MacElement
{
    private Theme.ControlSize _controlSize = Theme.ControlSize.Regular;
    private bool _pressedInside;

    public event Action? Clicked;

    public MacHelpButton(Theme.ControlSize controlSize = Theme.ControlSize.Regular)
    {
        _controlSize = controlSize;
        IsFocusable = true;
        Cursor = MacCursorType.Hand;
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
    /// Programmatically triggers the help action and raises <see cref="Clicked"/> when enabled.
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

    private float GetDiameter() =>
        _controlSize switch
        {
            Theme.ControlSize.Mini => 16f,
            Theme.ControlSize.Small => 20f,
            Theme.ControlSize.Regular => 22f,
            Theme.ControlSize.Large => 26f,
            _ => 22f
        };

    protected override MacSize MeasureOverride(MacSize availableSize)
    {
        float d = GetDiameter();
        return new MacSize(d + Padding.Horizontal, d + Padding.Vertical);
    }

    protected override void OnRender(IMacCanvas canvas)
    {
        if (Bounds.IsEmpty)
            return;

        MacTheme theme = EffectiveTheme;
        bool pressed = IsPressed || _pressedInside;

        float diameter = Math.Min(Bounds.Width, Bounds.Height);
        MacRect circleRect = new(
            Bounds.X + (Bounds.Width - diameter) * 0.5f,
            Bounds.Y + (Bounds.Height - diameter) * 0.5f,
            diameter,
            diameter);
        float radius = diameter * 0.5f;
        MacCornerRadius corner = new(radius);

        if (IsFocused && IsEnabled)
        {
            MacButtonChrome.DrawFocusRing(
                canvas,
                circleRect,
                radius,
                ApplyElementOpacity(theme.FocusRingColor),
                squircle: false);
        }

        if (!pressed)
        {
            MacBoxShadow shadow = new(
                0f,
                0.75f,
                2.25f,
                0f,
                MacColor.FromRgba(0, 0, 0, theme.IsDark ? 0.36 : 0.16));
            canvas.DrawShadow(circleRect, corner, shadow, squircle: false);
        }

        if (theme.IsLiquidGlass)
        {
            MacColor tint = theme.IsDark
                ? MacColor.FromRgba(255, 255, 255, pressed ? 0.20 : IsHovered ? 0.15 : 0.10)
                : MacColor.FromRgba(255, 255, 255, pressed ? 0.62 : IsHovered ? 0.86 : 0.76);

            MacBackdropBlurStyle glass = new(
                BlurRadius: 16f,
                TintColor: ApplyElementOpacity(tint),
                SpecularBorderColor: ApplyElementOpacity(theme.IsDark
                    ? MacColor.FromRgba(255, 255, 255, 0.28)
                    : MacColor.FromRgba(255, 255, 255, 0.92)),
                BorderThickness: 1f,
                NoiseOpacity: 0.014f,
                TopSpecularHighlight: ApplyElementOpacity(MacColor.FromRgba(255, 255, 255, theme.IsDark ? 0.34 : 0.95)));

            canvas.DrawBackdropBlur(circleRect, corner, glass, squircle: false);
            canvas.DrawEllipse(
                circleRect,
                fill: null,
                stroke: ApplyElementOpacity(theme.BorderMid),
                strokeWidth: 0.85f);
        }
        else
        {
            MacColor baseFill = pressed
                ? theme.ControlPressedBackground
                : IsHovered
                    ? theme.ControlHoverBackground
                    : theme.ControlBackground;

            MacColor top = theme.IsDark ? baseFill.Lighten(7) : baseFill;
            MacColor bottom = theme.IsDark ? baseFill : baseFill.Darken(3);

            canvas.DrawEllipse(
                circleRect,
                MacLinearGradientBrush.Vertical(ApplyElementOpacity(top), ApplyElementOpacity(bottom)),
                stroke: ApplyElementOpacity(theme.BorderMid),
                strokeWidth: 0.85f);

            if (pressed)
            {
                canvas.DrawShadow(circleRect, corner, theme.ControlRecessedShadow, squircle: false);
            }
            else if (theme.IsDark)
            {
                MacRect innerRing = circleRect.Deflate(0.85f);
                if (!innerRing.IsEmpty)
                {
                    canvas.DrawEllipse(
                        innerRing,
                        fill: null,
                        stroke: ApplyElementOpacity(MacColor.FromRgba(255, 255, 255, 0.14)),
                        strokeWidth: 0.7f);
                }
            }
        }

        // Crisp optically centered '?' glyph measured via canvas.MeasureText
        float fontSize = Math.Max(9.5f, diameter * 0.62f);
        MacColor glyphColor = pressed
            ? theme.LabelColor
            : IsHovered
                ? theme.LabelColor
                : theme.LabelColor.MultiplyOpacity(0.85);

        MacTextStyle qStyle = theme.Typography.Body with
        {
            FontSize = fontSize,
            Weight = MacFontWeight.Medium,
            Color = ApplyElementOpacity(glyphColor),
            Alignment = MacTextAlignment.Start,
            VerticalAlignment = MacVerticalAlignment.Center,
            Trimming = MacTextTrimming.None
        };

        MacSize measured = canvas.MeasureText("?", qStyle);
        float textX = circleRect.X + (circleRect.Width - measured.Width) * 0.5f;
        MacRect textRect = new(textX, circleRect.Y, Math.Max(measured.Width + 2f, 4f), circleRect.Height);
        canvas.DrawText("?", textRect, qStyle);
    }

    /// <inheritdoc />
    public override MacAccessibilityRole GetAccessibilityRole() => MacAccessibilityRole.Button;

    /// <inheritdoc />
    public override string GetAccessibilityName()
    {
        if (!string.IsNullOrWhiteSpace(AccessibilityName))
            return AccessibilityName!;
        if (!string.IsNullOrWhiteSpace(Tooltip))
            return Tooltip!;
        if (!string.IsNullOrWhiteSpace(Name))
            return Name!;
        return "Help";
    }
}
