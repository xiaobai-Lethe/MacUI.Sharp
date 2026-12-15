using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Core;
using MacUI.Sharp.Primitives;
using MacUI.Sharp.Theme;

namespace MacUI.Sharp.Controls;

/// <summary>
/// Semantic severity levels shared across <see cref="MacAlertBanner"/> and <see cref="MacResultView"/>.
/// </summary>
public enum MacAlertSeverity
{
    Info = 0,
    Success = 1,
    Warning = 2,
    Error = 3
}

/// <summary>
/// Authentic Apple HIG inline status banner with tinted Liquid Glass or subtle Sequoia fill,
/// semantic severity emblem, bold title and body copy, optional trailing action button, and close button.
/// </summary>
public class MacAlertBanner : MacElement
{
    private const float EmblemSize = 22f;
    private const float CloseButtonSize = 20f;
    private const float ContentGap = 12f;

    private string _title;
    private string _message;
    private MacAlertSeverity _severity = MacAlertSeverity.Info;
    private bool _isClosable;
    private string? _actionText;
    private MacPushButton? _actionButton;

    private bool _isCloseHovered;
    private bool _isClosePressed;
    private MacRect _closeButtonRect = MacRect.Empty;

    public event Action? ActionClicked;
    public event Action? Closed;

    public MacAlertBanner(
        string title = "",
        string message = "",
        MacAlertSeverity severity = MacAlertSeverity.Info,
        bool isClosable = false,
        string? actionText = null)
    {
        _title = title ?? string.Empty;
        _message = message ?? string.Empty;
        _severity = severity;
        _isClosable = isClosable;
        Padding = new MacThickness(14f, 12f);

        if (!string.IsNullOrWhiteSpace(actionText))
        {
            ActionText = actionText;
        }
    }

    public string Title
    {
        get => _title;
        set
        {
            string next = value ?? string.Empty;
            if (string.Equals(_title, next, StringComparison.Ordinal)) return;
            _title = next;
            InvalidateMeasure();
            InvalidateVisual();
        }
    }

    public string Message
    {
        get => _message;
        set
        {
            string next = value ?? string.Empty;
            if (string.Equals(_message, next, StringComparison.Ordinal)) return;
            _message = next;
            InvalidateMeasure();
            InvalidateVisual();
        }
    }

    public MacAlertSeverity Severity
    {
        get => _severity;
        set
        {
            if (_severity == value) return;
            _severity = value;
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
                _isClosePressed = false;
                _closeButtonRect = MacRect.Empty;
            }
            InvalidateMeasure();
            InvalidateVisual();
        }
    }

    public string? ActionText
    {
        get => _actionText;
        set
        {
            string? next = string.IsNullOrWhiteSpace(value) ? null : value!.Trim();
            if (string.Equals(_actionText, next, StringComparison.Ordinal)) return;
            _actionText = next;
            RebuildActionButton();
            InvalidateMeasure();
            InvalidateVisual();
        }
    }

    public MacPushButton? ActionButton => _actionButton;

    private void RebuildActionButton()
    {
        if (_actionButton != null)
        {
            RemoveChild(_actionButton);
            _actionButton = null;
        }

        if (!string.IsNullOrEmpty(_actionText))
        {
            _actionButton = new MacPushButton(_actionText!, MacButtonVariant.Secondary, ControlSize.Small)
            {
                Height = 24f
            };
            _actionButton.Clicked += () => ActionClicked?.Invoke();
            AddChild(_actionButton);
        }
    }

    public override void OnPointerMoved(MacPointerEventArgs e)
    {
        if (!_isClosable)
            return;

        bool hover = !_closeButtonRect.IsEmpty && _closeButtonRect.Inflate(2f, 2f).Contains(e.Position);
        if (hover != _isCloseHovered)
        {
            _isCloseHovered = hover;
            Cursor = hover ? MacCursorType.Hand : MacCursorType.Arrow;
            InvalidateVisual();
        }
    }

    public override void OnPointerExited(MacPointerEventArgs e)
    {
        if (_isCloseHovered)
        {
            _isCloseHovered = false;
            Cursor = MacCursorType.Arrow;
            InvalidateVisual();
        }
    }

    public override void OnPointerPressed(MacPointerEventArgs e)
    {
        if (e.Button != MacPointerButton.Left || !IsEnabled || !_isClosable)
            return;

        if (!_closeButtonRect.IsEmpty && _closeButtonRect.Inflate(2f, 2f).Contains(e.Position))
        {
            _isClosePressed = true;
            e.Handled = true;
            InvalidateVisual();
        }
    }

    public override void OnPointerReleased(MacPointerEventArgs e)
    {
        if (!_isClosePressed)
            return;

        _isClosePressed = false;
        e.Handled = true;
        InvalidateVisual();

        if (IsEnabled && _isClosable && !_closeButtonRect.IsEmpty && _closeButtonRect.Inflate(3f, 3f).Contains(e.Position))
        {
            Closed?.Invoke();
        }
    }

    protected override MacSize MeasureOverride(MacSize availableSize)
    {
        MacTheme theme = EffectiveTheme;
        float availW = float.IsInfinity(availableSize.Width) ? 460f : availableSize.Width;
        float innerW = Math.Max(80f, availW - Padding.Horizontal);

        float trailingW = 0f;
        float actionH = 0f;
        if (_actionButton != null && _actionButton.IsVisible)
        {
            MacSize btnSize = _actionButton.Measure(new MacSize(innerW * 0.45f, 24f));
            trailingW += ContentGap + btnSize.Width;
            actionH = btnSize.Height;
        }

        if (_isClosable)
        {
            trailingW += (_actionButton != null ? 8f : ContentGap) + CloseButtonSize;
        }

        float textAvailW = Math.Max(60f, innerW - EmblemSize - ContentGap - trailingW);

        bool hasTitle = !string.IsNullOrWhiteSpace(_title);
        bool hasMsg = !string.IsNullOrWhiteSpace(_message);
        float textH = 0f;

        if (hasTitle)
        {
            MacTextStyle titleStyle = CreateTitleStyle(theme, theme.LabelColor);
            textH += MacTextMetrics.Measure(_title, titleStyle, textAvailW).Height;
        }

        if (hasMsg)
        {
            if (hasTitle) textH += 3f;
            MacTextStyle msgStyle = CreateMessageStyle(theme, theme.SecondaryLabelColor);
            textH += MacTextMetrics.Measure(_message, msgStyle, textAvailW).Height;
        }

        float bodyH = Math.Max(EmblemSize, Math.Max(textH, actionH));
        return new MacSize(availW, bodyH + Padding.Vertical);
    }

    protected override void ArrangeOverride(MacRect bounds)
    {
        MacRect inner = bounds.Deflate(Padding);
        float rightX = inner.Right;

        if (_isClosable)
        {
            _closeButtonRect = new MacRect(
                rightX - CloseButtonSize,
                inner.Y + (inner.Height - CloseButtonSize) * 0.5f,
                CloseButtonSize,
                CloseButtonSize);
            rightX = _closeButtonRect.Left - 8f;
        }
        else
        {
            _closeButtonRect = MacRect.Empty;
        }

        if (_actionButton != null && _actionButton.IsVisible)
        {
            float btnW = Math.Min(_actionButton.DesiredSize.Width, Math.Max(50f, inner.Width * 0.45f));
            float btnH = 24f;
            float btnX = Math.Max(inner.X, rightX - btnW);
            float btnY = inner.Y + (inner.Height - btnH) * 0.5f;
            _actionButton.Arrange(new MacRect(btnX, btnY, btnW, btnH));
        }
    }

    protected override void OnRender(IMacCanvas canvas)
    {
        MacTheme theme = EffectiveTheme;
        if (Bounds.IsEmpty)
            return;

        MacColor severityColor = ResolveSeverityColor(theme);
        float radiusVal = theme.IsLiquidGlass ? 14f : 10f;
        MacCornerRadius corner = new(radiusVal);

        // Soft elevation shadow
        canvas.DrawShadow(
            Bounds,
            corner,
            new MacBoxShadow(0f, 2f, 8f, 0f, MacColor.FromRgba(0, 0, 0, theme.IsDark ? 0.28 : 0.06)),
            squircle: true);

        if (theme.IsLiquidGlass)
        {
            MacColor glassTint = MacColor.AlphaBlend(
                severityColor.WithOpacity(theme.IsDark ? 0.18 : 0.11),
                theme.CardGlass.TintColor);

            MacBackdropBlurStyle bannerGlass = new(
                BlurRadius: 24f,
                TintColor: ApplyElementOpacity(glassTint),
                SpecularBorderColor: ApplyElementOpacity(severityColor.WithOpacity(theme.IsDark ? 0.36 : 0.28)),
                BorderThickness: 1f,
                NoiseOpacity: 0.02f,
                TopSpecularHighlight: ApplyElementOpacity(MacColor.FromRgba(255, 255, 255, theme.IsDark ? 0.28 : 0.85)));

            canvas.DrawBackdropBlur(Bounds, corner, bannerGlass, squircle: true);
            canvas.DrawRoundRect(
                Bounds,
                corner,
                fill: null,
                stroke: ApplyElementOpacity(severityColor.WithOpacity(theme.IsDark ? 0.34 : 0.26)),
                strokeWidth: 1f,
                squircle: true);

            // Crisp top specular rim light
            float inset = Math.Min(radiusVal, Bounds.Width * 0.22f);
            canvas.DrawLine(
                new MacPoint(Bounds.Left + inset, Bounds.Top + 0.8f),
                new MacPoint(Bounds.Right - inset, Bounds.Top + 0.8f),
                ApplyElementOpacity(MacColor.FromRgba(255, 255, 255, theme.IsDark ? 0.26 : 0.82)),
                0.95f,
                roundCap: true);
        }
        else
        {
            MacColor baseFill = MacColor.AlphaBlend(
                severityColor.WithOpacity(theme.IsDark ? 0.16 : 0.09),
                theme.CardBackground);

            canvas.DrawRoundRect(
                Bounds,
                corner,
                new MacSolidBrush(ApplyElementOpacity(baseFill)),
                stroke: ApplyElementOpacity(severityColor.WithOpacity(theme.IsDark ? 0.36 : 0.26)),
                strokeWidth: 1f,
                squircle: true);

            if (theme.IsDark)
            {
                float inset = Math.Min(radiusVal, Bounds.Width * 0.22f);
                canvas.DrawLine(
                    new MacPoint(Bounds.Left + inset, Bounds.Top + 0.75f),
                    new MacPoint(Bounds.Right - inset, Bounds.Top + 0.75f),
                    ApplyElementOpacity(MacColor.FromRgba(255, 255, 255, 0.10)),
                    0.85f,
                    roundCap: true);
            }
        }

        MacRect inner = Bounds.Deflate(Padding);

        // Leading severity emblem circle
        bool hasTitle = !string.IsNullOrWhiteSpace(_title);
        bool hasMsg = !string.IsNullOrWhiteSpace(_message);
        float emblemY = hasTitle && hasMsg
            ? inner.Y + 1f
            : inner.Y + (inner.Height - EmblemSize) * 0.5f;
        MacRect emblemRect = new(inner.X, emblemY, EmblemSize, EmblemSize);
        DrawSeverityEmblem(canvas, emblemRect, severityColor);

        // Text column bounds
        float textLeft = emblemRect.Right + ContentGap;
        float textRight = inner.Right;
        if (_actionButton != null && _actionButton.IsVisible && !_actionButton.Bounds.IsEmpty)
        {
            textRight = Math.Min(textRight, _actionButton.Bounds.Left - ContentGap);
        }
        else if (_isClosable && !_closeButtonRect.IsEmpty)
        {
            textRight = Math.Min(textRight, _closeButtonRect.Left - ContentGap);
        }

        float textW = Math.Max(0f, textRight - textLeft);
        if (textW > 1f)
        {
            MacTextStyle titleStyle = CreateTitleStyle(theme, ApplyElementOpacity(theme.LabelColor));
            MacTextStyle msgStyle = CreateMessageStyle(theme, ApplyElementOpacity(theme.SecondaryLabelColor));

            float titleH = hasTitle ? MacTextMetrics.Measure(_title, titleStyle, textW).Height : 0f;
            float msgH = hasMsg ? MacTextMetrics.Measure(_message, msgStyle, textW).Height : 0f;
            float totalTextH = titleH + (hasTitle && hasMsg ? 3f : 0f) + msgH;
            float ty = inner.Y + Math.Max(0f, (inner.Height - totalTextH) * 0.5f);

            if (hasTitle)
            {
                canvas.DrawText(_title, new MacRect(textLeft, ty, textW, titleH + 2f), titleStyle);
                ty += titleH + 3f;
            }

            if (hasMsg)
            {
                canvas.DrawText(_message, new MacRect(textLeft, ty, textW, msgH + 4f), msgStyle);
            }
        }

        // Optional circular hover-close button
        if (_isClosable && !_closeButtonRect.IsEmpty)
        {
            if (_isCloseHovered || _isClosePressed)
            {
                MacColor closeBg = theme.IsDark
                    ? MacColor.FromRgba(255, 255, 255, _isClosePressed ? 0.22 : 0.13)
                    : MacColor.FromRgba(0, 0, 0, _isClosePressed ? 0.14 : 0.08);
                canvas.DrawEllipse(_closeButtonRect, new MacSolidBrush(ApplyElementOpacity(closeBg)));
            }

            MacColor crossColor = _isCloseHovered || _isClosePressed
                ? theme.LabelColor
                : theme.SecondaryLabelColor;
            MacGlyphPaths.DrawGlyph(
                canvas,
                MacIconGlyph.Close,
                _closeButtonRect.Deflate(5f),
                ApplyElementOpacity(crossColor),
                1.55f);
        }
    }

    private void DrawSeverityEmblem(IMacCanvas canvas, MacRect rect, MacColor color)
    {
        canvas.DrawEllipse(
            rect,
            MacLinearGradientBrush.Vertical(
                ApplyElementOpacity(color.Lighten(10)),
                ApplyElementOpacity(color.Darken(8))),
            stroke: ApplyElementOpacity(MacColor.FromRgba(255, 255, 255, 0.28)),
            strokeWidth: 0.75f);

        MacColor symbolColor = ApplyElementOpacity(MacColor.White);
        float cx = rect.CenterX;
        float cy = rect.CenterY;
        float r = rect.Width * 0.5f;

        switch (_severity)
        {
            case MacAlertSeverity.Success:
            {
                var check = new MacVectorPath();
                check.MoveTo(cx - r * 0.42f, cy + r * 0.02f);
                check.LineTo(cx - r * 0.12f, cy + r * 0.34f);
                check.LineTo(cx + r * 0.44f, cy - r * 0.30f);
                canvas.DrawPath(check, fill: null, stroke: symbolColor, strokeWidth: 2f, roundCap: true);
                break;
            }

            case MacAlertSeverity.Warning:
            {
                canvas.DrawLine(
                    new MacPoint(cx, cy - r * 0.44f),
                    new MacPoint(cx, cy + r * 0.08f),
                    symbolColor,
                    2f,
                    roundCap: true);
                canvas.DrawEllipse(
                    new MacRect(cx - 1.25f, cy + r * 0.34f - 1.25f, 2.5f, 2.5f),
                    new MacSolidBrush(symbolColor));
                break;
            }

            case MacAlertSeverity.Error:
            {
                float d = r * 0.36f;
                canvas.DrawLine(new MacPoint(cx - d, cy - d), new MacPoint(cx + d, cy + d), symbolColor, 2f, roundCap: true);
                canvas.DrawLine(new MacPoint(cx + d, cy - d), new MacPoint(cx - d, cy + d), symbolColor, 2f, roundCap: true);
                break;
            }

            default: // Info
            {
                canvas.DrawEllipse(
                    new MacRect(cx - 1.25f, cy - r * 0.42f - 1.25f, 2.5f, 2.5f),
                    new MacSolidBrush(symbolColor));
                canvas.DrawLine(
                    new MacPoint(cx, cy - r * 0.10f),
                    new MacPoint(cx, cy + r * 0.44f),
                    symbolColor,
                    2f,
                    roundCap: true);
                break;
            }
        }
    }

    private MacColor ResolveSeverityColor(MacTheme theme) =>
        _severity switch
        {
            MacAlertSeverity.Success => MacSystemColors.SystemGreen.Resolve(theme.IsDark),
            MacAlertSeverity.Warning => MacSystemColors.SystemOrange.Resolve(theme.IsDark),
            MacAlertSeverity.Error => MacSystemColors.SystemRed.Resolve(theme.IsDark),
            _ => MacSystemColors.SystemBlue.Resolve(theme.IsDark)
        };

    private static MacTextStyle CreateTitleStyle(MacTheme theme, MacColor color) =>
        theme.Typography.Headline with
        {
            FontSize = 13f,
            Weight = MacFontWeight.SemiBold,
            LineHeight = 17f,
            Color = color,
            Alignment = MacTextAlignment.Start,
            VerticalAlignment = MacVerticalAlignment.Top,
            WordWrap = true,
            Trimming = MacTextTrimming.None
        };

    private static MacTextStyle CreateMessageStyle(MacTheme theme, MacColor color) =>
        theme.Typography.Subheadline with
        {
            FontSize = 12f,
            Weight = MacFontWeight.Regular,
            LineHeight = 16.5f,
            Color = color,
            Alignment = MacTextAlignment.Start,
            VerticalAlignment = MacVerticalAlignment.Top,
            WordWrap = true,
            Trimming = MacTextTrimming.None
        };

    public override MacAccessibilityRole GetAccessibilityRole() => MacAccessibilityRole.StatusBar;

    public override string GetAccessibilityName()
    {
        if (!string.IsNullOrWhiteSpace(AccessibilityName))
            return AccessibilityName!;
        if (!string.IsNullOrWhiteSpace(_title))
            return _title;
        if (!string.IsNullOrWhiteSpace(_message))
            return _message;
        if (!string.IsNullOrWhiteSpace(Name))
            return Name!;
        return "Alert Banner";
    }

    public override string? GetAccessibilityValue() =>
        !string.IsNullOrWhiteSpace(_message)
            ? string.Concat(_severity.ToString(), ": ", _message)
            : _severity.ToString();
}
