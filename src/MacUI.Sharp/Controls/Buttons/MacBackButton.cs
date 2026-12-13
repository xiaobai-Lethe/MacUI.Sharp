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
    private string? _label;
    private Theme.ControlSize _controlSize = Theme.ControlSize.Regular;
    private bool _showBackground;
    private bool _pressedInside;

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
    /// Programmatically triggers navigation back and raises <see cref="Clicked"/> when enabled.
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
}
