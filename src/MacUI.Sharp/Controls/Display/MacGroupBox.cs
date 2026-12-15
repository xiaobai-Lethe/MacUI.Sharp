using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Core;
using MacUI.Sharp.Primitives;
using MacUI.Sharp.Theme;

namespace MacUI.Sharp.Controls;

/// <summary>
/// Authentic macOS System Settings grouped section box (<c>NSBox</c>-inspired) featuring a subtle
/// recessed container surface, crisp hairline perimeter, and an optional section header positioned cleanly above.
/// </summary>
public class MacGroupBox : MacElement
{
    private const float HeaderRowHeight = 18f;
    private const float HeaderBottomGap = 6f;

    private string _header = string.Empty;
    private MacElement? _content;
    private float? _cornerRadius;

    public MacGroupBox(string header = "", MacElement? content = null)
    {
        _header = header ?? string.Empty;
        Padding = new MacThickness(14f);
        if (content != null)
        {
            Content = content;
        }
    }

    public string Header
    {
        get => _header;
        set
        {
            string next = value ?? string.Empty;
            if (string.Equals(_header, next, StringComparison.Ordinal)) return;
            _header = next;
            InvalidateMeasure();
            InvalidateVisual();
        }
    }

    public MacElement? Content
    {
        get => _content;
        set
        {
            if (ReferenceEquals(_content, value)) return;
            if (_content != null) RemoveChild(_content);
            _content = value;
            if (_content != null) AddChild(_content);
            InvalidateMeasure();
            InvalidateVisual();
        }
    }

    public float? CornerRadius
    {
        get => _cornerRadius;
        set
        {
            if (_cornerRadius == value) return;
            _cornerRadius = value;
            InvalidateVisual();
        }
    }

    private float ComputeHeaderAreaHeight() =>
        string.IsNullOrWhiteSpace(_header) ? 0f : HeaderRowHeight + HeaderBottomGap;

    protected override MacSize MeasureOverride(MacSize availableSize)
    {
        float headerH = ComputeHeaderAreaHeight();
        float availW = availableSize.Width;
        float availBodyH = float.IsInfinity(availableSize.Height)
            ? float.PositiveInfinity
            : Math.Max(0f, availableSize.Height - headerH);

        MacSize contentAvail = new MacSize(availW, availBodyH).Deflate(Padding);
        float contentW = 0f;
        float contentH = 0f;

        if (_content != null && _content.IsVisible)
        {
            MacSize measured = _content.Measure(contentAvail);
            contentW = measured.Width;
            contentH = measured.Height;
        }

        float boxW = contentW + Padding.Horizontal;
        if (!string.IsNullOrWhiteSpace(_header))
        {
            MacTextStyle headerStyle = CreateHeaderStyle(EffectiveTheme);
            float headerW = MacTextMetrics.MeasureSingleLineWidth(_header, headerStyle) + 12f;
            if (headerW > boxW)
                boxW = headerW;
        }

        if (!float.IsInfinity(availW) && availW > boxW)
        {
            boxW = availW;
        }

        float totalH = headerH + contentH + Padding.Vertical;
        return new MacSize(boxW, totalH);
    }

    protected override void ArrangeOverride(MacRect bounds)
    {
        float headerH = ComputeHeaderAreaHeight();
        MacRect boxRect = new(bounds.X, bounds.Y + headerH, bounds.Width, Math.Max(0f, bounds.Height - headerH));
        MacRect inner = boxRect.Deflate(Padding);

        if (_content != null && _content.IsVisible)
        {
            _content.Arrange(inner);
        }
    }

    protected override void OnRender(IMacCanvas canvas)
    {
        if (Bounds.IsEmpty)
            return;

        MacTheme theme = EffectiveTheme;
        float headerH = ComputeHeaderAreaHeight();

        // Crisp macOS System Settings section header above the recessed box
        if (!string.IsNullOrWhiteSpace(_header))
        {
            MacTextStyle headerStyle = CreateHeaderStyle(theme);
            MacRect headerRect = new(Bounds.X + 4f, Bounds.Y, Math.Max(0f, Bounds.Width - 8f), HeaderRowHeight);
            canvas.DrawText(_header, headerRect, headerStyle);
        }

        MacRect boxRect = new(Bounds.X, Bounds.Y + headerH, Bounds.Width, Math.Max(0f, Bounds.Height - headerH));
        if (boxRect.IsEmpty)
            return;

        float radius = _cornerRadius ?? (theme.IsLiquidGlass ? 12f : 8f);
        MacCornerRadius corner = new(radius);

        if (theme.IsLiquidGlass)
        {
            MacBackdropBlurStyle groupGlass = new(
                BlurRadius: 18f,
                TintColor: theme.IsDark
                    ? MacColor.FromRgba(255, 255, 255, 0.045)
                    : MacColor.FromRgba(0, 0, 0, 0.025),
                SpecularBorderColor: theme.IsDark
                    ? MacColor.FromRgba(255, 255, 255, 0.14)
                    : MacColor.FromRgba(0, 0, 0, 0.09),
                BorderThickness: 1f,
                NoiseOpacity: 0.015f,
                TopSpecularHighlight: theme.IsDark
                    ? MacColor.FromRgba(255, 255, 255, 0.12)
                    : MacColor.FromRgba(255, 255, 255, 0.65));

            canvas.DrawBackdropBlur(boxRect, corner, groupGlass, squircle: true);
            canvas.DrawRoundRect(
                boxRect,
                corner,
                fill: null,
                stroke: ApplyElementOpacity(groupGlass.SpecularBorderColor),
                strokeWidth: 1f,
                squircle: true);
        }
        else
        {
            // Authentic macOS subtle recessed Settings section well
            MacColor fill = theme.IsDark
                ? MacColor.FromRgba(255, 255, 255, 0.042)
                : MacColor.FromRgba(0, 0, 0, 0.028);

            MacColor border = theme.IsDark
                ? MacColor.FromRgba(255, 255, 255, 0.085)
                : MacColor.FromRgba(0, 0, 0, 0.085);

            canvas.DrawRoundRect(
                boxRect,
                corner,
                new MacSolidBrush(ApplyElementOpacity(fill)),
                stroke: ApplyElementOpacity(border),
                strokeWidth: 1f,
                squircle: true);

            // Subtle recessed top inner depth shadow (NSBox groove aesthetic)
            MacBoxShadow innerGroove = new(
                0f,
                0.75f,
                2f,
                0f,
                ApplyElementOpacity(MacColor.FromRgba(0, 0, 0, theme.IsDark ? 0.20 : 0.045)),
                IsInset: true);
            canvas.DrawShadow(boxRect, corner, innerGroove, squircle: true);
        }
    }

    private MacTextStyle CreateHeaderStyle(MacTheme theme) =>
        theme.Typography.GetStyle(
            MacTypographyRole.Headline,
            ApplyElementOpacity(theme.SecondaryLabelColor),
            MacTextAlignment.Start) with
        {
            FontSize = 12f,
            Weight = MacFontWeight.SemiBold,
            LetterSpacing = 0.05f,
            VerticalAlignment = MacVerticalAlignment.Center
        };

    public override MacAccessibilityRole GetAccessibilityRole() => MacAccessibilityRole.Group;

    public override string GetAccessibilityName()
    {
        if (!string.IsNullOrWhiteSpace(AccessibilityName))
            return AccessibilityName!;
        if (!string.IsNullOrWhiteSpace(_header))
            return _header;
        if (!string.IsNullOrWhiteSpace(Name))
            return Name!;
        return "Group Box";
    }
}
