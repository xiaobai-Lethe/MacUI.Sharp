using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Core;
using MacUI.Sharp.Primitives;
using MacUI.Sharp.Theme;

namespace MacUI.Sharp.Controls;

/// <summary>
/// Authentic Apple macOS pulldown / dropdown button (<c>macos_ui</c> <c>MacosPulldownButton</c> /
/// Avalonia <c>DropDownButton</c>) featuring Sequoia &amp; Liquid Glass chrome, optional icon and label,
/// active open state feedback, and a crisp trailing down chevron.
/// </summary>
public class MacDropDownButton : MacElement
{
    private string _text;
    private MacIconGlyph _icon;
    private Theme.ControlSize _controlSize = Theme.ControlSize.Regular;
    private bool _isOpen;
    private bool _showChevron = true;
    private MacButtonVariant _variant = MacButtonVariant.Secondary;
    private bool _pressedInside;

    public event Action? Clicked;
    public event Action<bool>? OpenChanged;

    public MacDropDownButton(
        string text = "",
        MacIconGlyph icon = MacIconGlyph.None,
        Theme.ControlSize controlSize = Theme.ControlSize.Regular,
        bool showChevron = true)
    {
        _text = text ?? string.Empty;
        _icon = icon;
        _controlSize = controlSize;
        _showChevron = showChevron;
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

    public bool IsOpen
    {
        get => _isOpen;
        set
        {
            if (_isOpen == value) return;
            _isOpen = value;
            InvalidateVisual();
            OpenChanged?.Invoke(_isOpen);
        }
    }

    public bool ShowChevron
    {
        get => _showChevron;
        set
        {
            if (_showChevron == value) return;
            _showChevron = value;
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
    /// Programmatically activates the dropdown button, toggling <see cref="IsOpen"/> and raising
    /// <see cref="OpenChanged"/> and <see cref="Clicked"/> when enabled.
    /// </summary>
    public void Click()
    {
        if (!IsEnabled)
            return;

        IsOpen = !_isOpen;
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

        switch (e.Key)
        {
            case MacKey.Space:
            case MacKey.Enter:
            case MacKey.Down:
                e.Handled = true;
                Click();
                break;

            case MacKey.Escape:
                if (_isOpen)
                {
                    e.Handled = true;
                    IsOpen = false;
                }
                break;
        }
    }

    private float GetChevronSize() =>
        _controlSize switch
        {
            Theme.ControlSize.Mini => 9.5f,
            Theme.ControlSize.Small => 11f,
            Theme.ControlSize.Regular => 12.5f,
            Theme.ControlSize.Large => 14f,
            _ => 12.5f
        };

    protected override MacSize MeasureOverride(MacSize availableSize)
    {
        MacTheme theme = EffectiveTheme;
        float height = MacButtonChrome.GetButtonHeight(_controlSize);
        MacThickness pad = ControlSizeMetrics.GetPadding(_controlSize);
        float fontSize = ControlSizeMetrics.GetFontSize(_controlSize);
        float iconSize = ControlSizeMetrics.GetIconSize(_controlSize);
        float chevronSize = GetChevronSize();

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

        if (_showChevron)
        {
            if (hasIcon || hasText)
                contentW += 7f;
            contentW += chevronSize;
        }

        float totalW = hasText
            ? Math.Max(height + 24f, contentW + pad.Horizontal + 6f)
            : Math.Max(height + (_showChevron ? 12f : 0f), contentW + 14f);

        return new MacSize(totalW + Padding.Horizontal, height + Padding.Vertical);
    }

    protected override void OnRender(IMacCanvas canvas)
    {
        if (Bounds.IsEmpty)
            return;

        MacTheme theme = EffectiveTheme;
        bool pressed = IsPressed || _pressedInside || _isOpen;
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

        float fontSize = ControlSizeMetrics.GetFontSize(_controlSize);
        float iconSize = ControlSizeMetrics.GetIconSize(_controlSize);
        float chevronSize = GetChevronSize();
        MacColor effectiveFg = ApplyElementOpacity(foreground);

        MacTextStyle textStyle = theme.Typography.Body with
        {
            FontSize = fontSize,
            Weight = _variant == MacButtonVariant.Primary || _variant == MacButtonVariant.Destructive
                ? MacFontWeight.SemiBold
                : MacFontWeight.Medium,
            Color = effectiveFg,
            Alignment = MacTextAlignment.Start,
            VerticalAlignment = MacVerticalAlignment.Center
        };

        bool hasIcon = _icon != MacIconGlyph.None;
        bool hasText = !string.IsNullOrEmpty(_text);

        if (!_showChevron)
        {
            MacButtonChrome.DrawCenteredIconAndText(
                canvas,
                Bounds,
                _icon,
                _text,
                iconSize,
                gap: 6f,
                textStyle,
                effectiveFg);
            return;
        }

        float chevronStroke = _controlSize == Theme.ControlSize.Mini ? 1.4f : 1.6f;
        MacChevronDirection chevronDir = _isOpen ? MacChevronDirection.Up : MacChevronDirection.Down;

        // Icon-only pulldown button: optically center [icon + gap + chevron]
        if (!hasText && hasIcon)
        {
            float gap = 5f;
            float groupW = iconSize + gap + chevronSize;
            float startX = Bounds.X + (Bounds.Width - groupW) * 0.5f;

            MacRect iconRect = new(startX, Bounds.Y + (Bounds.Height - iconSize) * 0.5f, iconSize, iconSize);
            MacGlyphPaths.DrawGlyph(canvas, _icon, iconRect, effectiveFg, 1.6f);

            MacRect chevRect = new(
                iconRect.Right + gap,
                Bounds.Y + (Bounds.Height - chevronSize) * 0.5f + (_isOpen ? -0.2f : 0.3f),
                chevronSize,
                chevronSize);
            MacButtonChrome.DrawChevron(canvas, chevRect, chevronDir, effectiveFg.MultiplyOpacity(0.85), chevronStroke);
            return;
        }

        // Chevron-only pulldown button
        if (!hasText && !hasIcon)
        {
            MacRect chevRect = new(
                Bounds.X + (Bounds.Width - chevronSize) * 0.5f,
                Bounds.Y + (Bounds.Height - chevronSize) * 0.5f + (_isOpen ? -0.2f : 0.3f),
                chevronSize,
                chevronSize);
            MacButtonChrome.DrawChevron(canvas, chevRect, chevronDir, effectiveFg, chevronStroke);
            return;
        }

        // Standard macOS pulldown button with text (and optional leading icon) + crisp trailing chevron
        float rightPad = _controlSize switch
        {
            Theme.ControlSize.Mini => 6f,
            Theme.ControlSize.Small => 8f,
            Theme.ControlSize.Regular => 9f,
            Theme.ControlSize.Large => 11f,
            _ => 9f
        };
        float leftPad = rightPad + 1f;
        float chevronGap = 6f;

        MacRect trailingChevronRect = new(
            Bounds.Right - rightPad - chevronSize,
            Bounds.Y + (Bounds.Height - chevronSize) * 0.5f + (_isOpen ? -0.2f : 0.3f),
            chevronSize,
            chevronSize);

        // On macOS pulldown buttons in Secondary/Glass mode, add subtle accent/neutral chevron tint
        MacColor chevronColor = _isOpen && _variant != MacButtonVariant.Primary && _variant != MacButtonVariant.Destructive
            ? ApplyElementOpacity(theme.AccentColor)
            : effectiveFg.MultiplyOpacity(0.82);

        MacButtonChrome.DrawChevron(canvas, trailingChevronRect, chevronDir, chevronColor, chevronStroke);

        float contentAreaLeft = Bounds.X + leftPad;
        float contentAreaRight = Math.Max(contentAreaLeft, trailingChevronRect.Left - chevronGap);
        float contentAreaW = Math.Max(0f, contentAreaRight - contentAreaLeft);

        float measuredTextW = canvas.MeasureText(_text, textStyle).Width;
        float iconGap = 6f;

        if (hasIcon)
        {
            float maxTextW = Math.Max(0f, contentAreaW - iconSize - iconGap);
            float usedTextW = Math.Min(maxTextW, measuredTextW);
            float groupW = iconSize + iconGap + usedTextW;
            // Optically center within the leading content zone when compact, or start cleanly when wider
            float startX = contentAreaW - groupW <= 12f
                ? contentAreaLeft + (contentAreaW - groupW) * 0.5f
                : contentAreaLeft;

            MacRect iconRect = new(startX, Bounds.Y + (Bounds.Height - iconSize) * 0.5f, iconSize, iconSize);
            MacGlyphPaths.DrawGlyph(canvas, _icon, iconRect, effectiveFg, 1.6f);

            bool fitsWithoutTrim = measuredTextW <= maxTextW + 0.5f;
            MacRect textRect = new(
                iconRect.Right + iconGap,
                Bounds.Y,
                Math.Max(0f, fitsWithoutTrim ? measuredTextW + 2f : maxTextW),
                Bounds.Height);

            canvas.DrawText(
                _text,
                textRect,
                textStyle with
                {
                    Trimming = fitsWithoutTrim ? MacTextTrimming.None : MacTextTrimming.CharacterEllipsis
                });
        }
        else
        {
            bool fitsWithoutTrim = measuredTextW <= contentAreaW + 0.5f;
            float startX = contentAreaW - Math.Min(contentAreaW, measuredTextW) <= 12f
                ? contentAreaLeft + Math.Max(0f, (contentAreaW - measuredTextW) * 0.5f)
                : contentAreaLeft;

            MacRect textRect = new(
                startX,
                Bounds.Y,
                Math.Max(0f, fitsWithoutTrim ? measuredTextW + 2f : contentAreaW),
                Bounds.Height);

            canvas.DrawText(
                _text,
                textRect,
                textStyle with
                {
                    Trimming = fitsWithoutTrim ? MacTextTrimming.None : MacTextTrimming.CharacterEllipsis
                });
        }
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
        return "Drop Down Button";
    }

    /// <inheritdoc />
    public override string? GetAccessibilityValue() => _isOpen ? "Expanded" : "Collapsed";

    /// <inheritdoc />
    public override bool? GetAccessibilityExpandedState() => _isOpen;
}
