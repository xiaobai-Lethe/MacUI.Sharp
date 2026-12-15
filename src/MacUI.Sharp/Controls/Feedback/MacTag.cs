using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Core;
using MacUI.Sharp.Primitives;
using MacUI.Sharp.Theme;

namespace MacUI.Sharp.Controls;

/// <summary>
/// Curated Apple macOS semantic color tones for <see cref="MacTag"/> pills.
/// </summary>
public enum MacTagColor
{
    Neutral = 0,
    Accent = 1,
    Blue = 2,
    Green = 3,
    Orange = 4,
    Red = 5,
    Purple = 6,
    Pink = 7
}

/// <summary>
/// Crisp Apple macOS rounded pill tag with translucent tinted fill, subtle hairline border,
/// optional leading SF-style glyph, selectable highlight state, and circular hover-close button.
/// </summary>
public class MacTag : MacElement
{
    private const float TagHeight = 24f;
    private const float IconSize = 12f;
    private const float CloseHitSize = 15f;

    private string _text;
    private MacIconGlyph _icon = MacIconGlyph.None;
    private MacTagColor _tagColor = MacTagColor.Neutral;
    private bool _isClosable;
    private bool _isSelected;
    private bool _pressedBody;
    private bool _pressedClose;
    private bool _isCloseHovered;
    private MacRect _pillRect = MacRect.Empty;
    private MacRect _closeButtonRect = MacRect.Empty;

    public event Action? Closed;
    public event Action? Clicked;

    public MacTag(
        string text = "",
        MacTagColor tagColor = MacTagColor.Neutral,
        bool isClosable = false,
        MacIconGlyph icon = MacIconGlyph.None)
    {
        _text = text ?? string.Empty;
        _tagColor = tagColor;
        _isClosable = isClosable;
        _icon = icon;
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

    public MacTagColor TagColor
    {
        get => _tagColor;
        set
        {
            if (_tagColor == value) return;
            _tagColor = value;
            InvalidateVisual();
        }
    }

    public bool IsClosable
    {
        get => _isClosable;
        set
        {
            if (_isClosable == value) return;
            _isClosable = value;
            if (!_isClosable)
            {
                _isCloseHovered = false;
                _pressedClose = false;
                _closeButtonRect = MacRect.Empty;
            }
            InvalidateMeasure();
            InvalidateVisual();
        }
    }

    public bool IsSelected
    {
        get => _isSelected;
        set
        {
            if (_isSelected == value) return;
            _isSelected = value;
            InvalidateVisual();
        }
    }

    public override void OnPointerMoved(MacPointerEventArgs e)
    {
        if (!_isClosable)
            return;

        bool hoverClose = !_closeButtonRect.IsEmpty && _closeButtonRect.Inflate(2f, 2f).Contains(e.Position);
        if (hoverClose != _isCloseHovered)
        {
            _isCloseHovered = hoverClose;
            InvalidateVisual();
        }
    }

    public override void OnPointerExited(MacPointerEventArgs e)
    {
        if (_isCloseHovered)
        {
            _isCloseHovered = false;
            InvalidateVisual();
        }
    }

    public override void OnPointerPressed(MacPointerEventArgs e)
    {
        if (e.Button != MacPointerButton.Left || !IsEnabled)
            return;

        if (_isClosable && !_closeButtonRect.IsEmpty && _closeButtonRect.Inflate(2f, 2f).Contains(e.Position))
        {
            _pressedClose = true;
            _pressedBody = false;
        }
        else
        {
            _pressedBody = true;
            _pressedClose = false;
        }

        e.Handled = true;
        InvalidateVisual();
    }

    public override void OnPointerReleased(MacPointerEventArgs e)
    {
        if (!_pressedBody && !_pressedClose)
            return;

        bool wasClose = _pressedClose;
        bool wasBody = _pressedBody;
        _pressedClose = false;
        _pressedBody = false;
        e.Handled = true;
        InvalidateVisual();

        if (!IsEnabled)
            return;

        if (wasClose && _isClosable && !_closeButtonRect.IsEmpty && _closeButtonRect.Inflate(3f, 3f).Contains(e.Position))
        {
            Closed?.Invoke();
        }
        else if (wasBody && _pillRect.Contains(e.Position))
        {
            Clicked?.Invoke();
        }
    }

    public override void OnKeyDown(MacKeyEventArgs e)
    {
        if (!IsEnabled)
            return;

        if (e.Key == MacKey.Enter || e.Key == MacKey.Space)
        {
            e.Handled = true;
            Clicked?.Invoke();
        }
        else if (_isClosable && (e.Key == MacKey.Delete || e.Key == MacKey.Backspace))
        {
            e.Handled = true;
            Closed?.Invoke();
        }
    }

    protected override MacSize MeasureOverride(MacSize availableSize)
    {
        MacTheme theme = EffectiveTheme;
        MacTextStyle textStyle = CreateTextStyle(theme, theme.LabelColor);

        bool hasIcon = _icon != MacIconGlyph.None;
        bool hasText = !string.IsNullOrEmpty(_text);

        float leftPad = hasIcon ? 8f : 10f;
        float rightPad = _isClosable ? 5f : 10f;
        float contentW = 0f;

        if (hasIcon)
            contentW += IconSize;

        if (hasText)
        {
            if (hasIcon) contentW += 5f;
            contentW += (float)Math.Ceiling(MacTextMetrics.MeasureSingleLineWidth(_text, textStyle));
        }

        if (_isClosable)
        {
            if (contentW > 0f) contentW += 5f;
            contentW += CloseHitSize;
        }

        float totalW = Math.Max(TagHeight, leftPad + contentW + rightPad) + Padding.Horizontal;
        float totalH = TagHeight + Padding.Vertical;
        return new MacSize(totalW, totalH);
    }

    protected override void ArrangeOverride(MacRect bounds)
    {
        base.ArrangeOverride(bounds);
        UpdateLayoutRects(bounds);
    }

    private void UpdateLayoutRects(MacRect bounds)
    {
        MacRect inner = bounds.Deflate(Padding);
        if (inner.IsEmpty)
        {
            _pillRect = MacRect.Empty;
            _closeButtonRect = MacRect.Empty;
            return;
        }

        float pillH = Math.Min(inner.Height, Height ?? TagHeight);
        _pillRect = new MacRect(inner.X, inner.Y + (inner.Height - pillH) * 0.5f, inner.Width, pillH);

        if (_isClosable && !_pillRect.IsEmpty)
        {
            float cx = _pillRect.Right - 5f - CloseHitSize;
            float cy = _pillRect.Y + (_pillRect.Height - CloseHitSize) * 0.5f;
            _closeButtonRect = new MacRect(cx, cy, CloseHitSize, CloseHitSize);
        }
        else
        {
            _closeButtonRect = MacRect.Empty;
        }
    }

    protected override void OnRender(IMacCanvas canvas)
    {
        MacTheme theme = EffectiveTheme;
        UpdateLayoutRects(Bounds);
        MacRect pill = _pillRect;
        if (pill.IsEmpty)
            return;

        float radiusVal = pill.Height * 0.5f;
        MacCornerRadius radius = new(radiusVal);

        if (IsFocused && IsEnabled)
        {
            canvas.DrawRoundRect(
                pill.Inflate(2f, 2f),
                new MacCornerRadius(radiusVal + 2f),
                fill: null,
                stroke: ApplyElementOpacity(theme.FocusRingColor),
                strokeWidth: 2.5f,
                squircle: false);
        }

        (MacColor hue, bool isNeutral) = ResolveHue(theme);
        bool pressed = _pressedBody || (IsPressed && !_pressedClose);

        MacColor foreground;
        if (_isSelected)
        {
            MacColor activeHue = isNeutral ? theme.AccentColor : hue;
            MacColor top = pressed ? activeHue.Darken(12) : IsHovered ? activeHue.Lighten(10) : activeHue.Lighten(6);
            MacColor bottom = pressed ? activeHue.Darken(20) : activeHue.Darken(4);

            canvas.DrawShadow(
                pill,
                radius,
                new MacBoxShadow(0f, 1.5f, 4f, 0f, activeHue.WithOpacity(theme.IsDark ? 0.42 : 0.28)),
                squircle: false);

            canvas.DrawRoundRect(
                pill,
                radius,
                MacLinearGradientBrush.Vertical(ApplyElementOpacity(top), ApplyElementOpacity(bottom)),
                stroke: ApplyElementOpacity(activeHue.Darken(18).WithOpacity(0.55)),
                strokeWidth: 0.75f,
                squircle: false);

            // Top inner specular highlight
            MacRect inset = pill.Deflate(0.85f);
            if (!inset.IsEmpty)
            {
                canvas.DrawRoundRect(
                    inset,
                    new MacCornerRadius(Math.Max(1f, inset.Height * 0.5f)),
                    fill: null,
                    stroke: ApplyElementOpacity(MacColor.FromRgba(255, 255, 255, 0.26)),
                    strokeWidth: 0.7f,
                    squircle: false);
            }

            foreground = MacColor.White;
        }
        else if (isNeutral)
        {
            double bgAlpha = theme.IsDark
                ? (pressed ? 0.20 : IsHovered ? 0.15 : 0.11)
                : (pressed ? 0.14 : IsHovered ? 0.10 : 0.065);
            MacColor fill = theme.IsDark
                ? MacColor.FromRgba(255, 255, 255, bgAlpha)
                : MacColor.FromRgba(0, 0, 0, bgAlpha);

            canvas.DrawRoundRect(
                pill,
                radius,
                new MacSolidBrush(ApplyElementOpacity(fill)),
                stroke: ApplyElementOpacity(theme.BorderLow),
                strokeWidth: 0.85f,
                squircle: false);

            foreground = theme.LabelColor;
        }
        else
        {
            double bgAlpha = theme.IsDark
                ? (pressed ? 0.34 : IsHovered ? 0.26 : 0.20)
                : (pressed ? 0.24 : IsHovered ? 0.18 : 0.13);
            double borderAlpha = theme.IsDark ? 0.38 : 0.28;

            canvas.DrawRoundRect(
                pill,
                radius,
                new MacSolidBrush(ApplyElementOpacity(hue.WithOpacity(bgAlpha))),
                stroke: ApplyElementOpacity(hue.WithOpacity(borderAlpha)),
                strokeWidth: 0.85f,
                squircle: false);

            // Subtle specular glass glint when Liquid Glass is active
            if (theme.IsLiquidGlass)
            {
                float glintInset = Math.Min(radiusVal, pill.Width * 0.25f);
                canvas.DrawLine(
                    new MacPoint(pill.Left + glintInset, pill.Top + 0.75f),
                    new MacPoint(pill.Right - glintInset, pill.Top + 0.75f),
                    ApplyElementOpacity(MacColor.FromRgba(255, 255, 255, theme.IsDark ? 0.22 : 0.65)),
                    0.8f,
                    roundCap: true);
            }

            foreground = theme.IsDark ? hue.Lighten(26) : hue.Darken(22);
        }

        // Content layout: [Icon] [Text] [CloseButton]
        bool hasIcon = _icon != MacIconGlyph.None;
        bool hasText = !string.IsNullOrEmpty(_text);

        float x = pill.X + (hasIcon ? 8f : 10f);
        float rightBound = pill.Right - (_isClosable ? 5f + CloseHitSize + 4f : 10f);

        if (hasIcon)
        {
            MacRect iconRect = new(x, pill.Y + (pill.Height - IconSize) * 0.5f, IconSize, IconSize);
            MacGlyphPaths.DrawGlyph(canvas, _icon, iconRect, ApplyElementOpacity(foreground), 1.55f);
            x = iconRect.Right + 5f;
        }

        if (hasText && rightBound > x)
        {
            MacRect textRect = new(x, pill.Y, rightBound - x, pill.Height);
            MacTextStyle textStyle = CreateTextStyle(theme, ApplyElementOpacity(foreground));
            canvas.DrawText(_text, textRect, textStyle);
        }

        if (_isClosable && !_closeButtonRect.IsEmpty)
        {
            if (_isCloseHovered || _pressedClose)
            {
                MacColor circleBg = _isSelected
                    ? MacColor.FromRgba(255, 255, 255, _pressedClose ? 0.36 : 0.24)
                    : foreground.WithOpacity(_pressedClose ? 0.24 : 0.15);
                canvas.DrawEllipse(_closeButtonRect, new MacSolidBrush(ApplyElementOpacity(circleBg)));
            }

            MacRect crossRect = _closeButtonRect.Deflate(3.8f);
            MacColor crossColor = _isCloseHovered || _pressedClose
                ? foreground
                : foreground.WithOpacity(0.72);
            MacGlyphPaths.DrawGlyph(canvas, MacIconGlyph.Close, crossRect, ApplyElementOpacity(crossColor), 1.5f);
        }
    }

    private MacTextStyle CreateTextStyle(MacTheme theme, MacColor color) =>
        theme.Typography.Callout with
        {
            FontSize = 12f,
            Weight = MacFontWeight.Medium,
            Color = color,
            Alignment = MacTextAlignment.Start,
            VerticalAlignment = MacVerticalAlignment.Center,
            Trimming = MacTextTrimming.CharacterEllipsis
        };

    private (MacColor Hue, bool IsNeutral) ResolveHue(MacTheme theme) =>
        _tagColor switch
        {
            MacTagColor.Accent => (theme.AccentColor, false),
            MacTagColor.Blue => (MacSystemColors.SystemBlue.Resolve(theme.IsDark), false),
            MacTagColor.Green => (MacSystemColors.SystemGreen.Resolve(theme.IsDark), false),
            MacTagColor.Orange => (MacSystemColors.SystemOrange.Resolve(theme.IsDark), false),
            MacTagColor.Red => (MacSystemColors.SystemRed.Resolve(theme.IsDark), false),
            MacTagColor.Purple => (MacSystemColors.SystemPurple.Resolve(theme.IsDark), false),
            MacTagColor.Pink => (MacSystemColors.SystemPink.Resolve(theme.IsDark), false),
            _ => (MacSystemColors.SystemGray.Resolve(theme.IsDark), true)
        };

    public override MacAccessibilityRole GetAccessibilityRole() =>
        (_isClosable || Clicked != null || Closed != null)
            ? MacAccessibilityRole.Button
            : MacAccessibilityRole.Text;

    public override string GetAccessibilityName()
    {
        if (!string.IsNullOrWhiteSpace(AccessibilityName))
            return AccessibilityName!;
        if (!string.IsNullOrWhiteSpace(_text))
            return _text;
        if (!string.IsNullOrWhiteSpace(Name))
            return Name!;
        return "Tag";
    }

    public override string? GetAccessibilityValue()
    {
        if (_isSelected)
            return "Selected";
        return GetAccessibilityRole() == MacAccessibilityRole.Text && !string.IsNullOrWhiteSpace(_text)
            ? _text
            : null;
    }
}
