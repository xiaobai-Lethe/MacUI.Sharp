using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Core;
using MacUI.Sharp.Primitives;
using MacUI.Sharp.Theme;

namespace MacUI.Sharp.Controls;

/// <summary>
/// Dedicated macOS Liquid Glass / frosted vibrancy surface container that always renders
/// backdrop blur, refractive specular top highlight, subtle glass rim, and soft elevation shadow.
/// </summary>
public class MacGlassPanel : MacElement
{
    private MacElement? _content;
    private string? _title;
    private string? _subtitle;
    private MacBackdropBlurStyle? _blurStyle;
    private float? _cornerRadius;
    private bool _showShadow = true;

    public MacGlassPanel(string? title = null, string? subtitle = null)
    {
        _title = title;
        _subtitle = subtitle;
        Padding = new MacThickness(16f);
    }

    public string? Title
    {
        get => _title;
        set
        {
            if (string.Equals(_title, value, StringComparison.Ordinal)) return;
            _title = value;
            InvalidateMeasure();
            InvalidateVisual();
        }
    }

    public string? Subtitle
    {
        get => _subtitle;
        set
        {
            if (string.Equals(_subtitle, value, StringComparison.Ordinal)) return;
            _subtitle = value;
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

    public MacBackdropBlurStyle? BlurStyle
    {
        get => _blurStyle;
        set
        {
            _blurStyle = value;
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

    public bool ShowShadow
    {
        get => _showShadow;
        set
        {
            if (_showShadow == value) return;
            _showShadow = value;
            InvalidateVisual();
        }
    }

    private float ComputeHeaderHeight()
    {
        bool hasTitle = !string.IsNullOrWhiteSpace(_title);
        bool hasSub = !string.IsNullOrWhiteSpace(_subtitle);
        if (!hasTitle && !hasSub) return 0f;

        float h = 0f;
        if (hasTitle) h += 20f;
        if (hasSub) h += 16f;
        if (hasTitle && hasSub) h += 2f;
        return h + 10f;
    }

    protected override MacSize MeasureOverride(MacSize availableSize)
    {
        MacSize inner = availableSize.Deflate(Padding);
        float headerH = ComputeHeaderHeight();
        float contentW = 0f;
        float contentH = 0f;

        if (_content != null && _content.IsVisible)
        {
            float remH = float.IsInfinity(inner.Height) ? float.PositiveInfinity : Math.Max(0f, inner.Height - headerH);
            MacSize measured = _content.Measure(new MacSize(inner.Width, remH));
            contentW = measured.Width;
            contentH = measured.Height;
        }

        float w = float.IsInfinity(inner.Width) ? contentW : Math.Max(inner.Width, contentW);
        return new MacSize(w + Padding.Horizontal, headerH + contentH + Padding.Vertical);
    }

    protected override void ArrangeOverride(MacRect bounds)
    {
        MacRect inner = bounds.Deflate(Padding);
        float headerH = ComputeHeaderHeight();
        MacRect slot = new(inner.X, inner.Y + headerH, inner.Width, Math.Max(0f, inner.Height - headerH));

        if (_content != null && _content.IsVisible)
            _content.Arrange(slot);
    }

    protected override void OnRender(IMacCanvas canvas)
    {
        MacTheme theme = EffectiveTheme;
        float radius = _cornerRadius ?? Math.Max(14f, theme.CardCornerRadius);
        MacCornerRadius corner = new(radius);
        MacBackdropBlurStyle glass = _blurStyle ?? theme.CardGlass;

        if (_showShadow)
        {
            canvas.DrawShadow(Bounds, corner, theme.CardShadow, squircle: true);
        }

        canvas.DrawBackdropBlur(Bounds, corner, glass, squircle: true);

        // Specular outer glass perimeter
        canvas.DrawRoundRect(
            Bounds,
            corner,
            fill: null,
            stroke: ApplyElementOpacity(glass.SpecularBorderColor),
            strokeWidth: glass.BorderThickness,
            squircle: true);

        // Luminous refractive top rim highlight
        MacColor topRim = glass.TopSpecularHighlight
            ?? (theme.IsDark ? MacColor.FromRgba(255, 255, 255, 0.30) : MacColor.FromRgba(255, 255, 255, 0.92));
        float rimInset = Math.Min(radius, Bounds.Width * 0.22f);
        canvas.DrawLine(
            new MacPoint(Bounds.Left + rimInset, Bounds.Top + 0.85f),
            new MacPoint(Bounds.Right - rimInset, Bounds.Top + 0.85f),
            ApplyElementOpacity(topRim),
            1.15f,
            roundCap: true);

        MacRect inner = Bounds.Deflate(Padding);
        float y = inner.Y;

        if (!string.IsNullOrWhiteSpace(_title))
        {
            MacTextStyle titleStyle = theme.Typography.GetStyle(
                MacTypographyRole.Headline,
                ApplyElementOpacity(theme.LabelColor),
                MacTextAlignment.Start) with
            {
                FontSize = 14f,
                Weight = MacFontWeight.SemiBold,
                VerticalAlignment = MacVerticalAlignment.Top
            };
            canvas.DrawText(_title!, new MacRect(inner.X, y, inner.Width, 20f), titleStyle);
            y += 22f;
        }

        if (!string.IsNullOrWhiteSpace(_subtitle))
        {
            MacTextStyle subStyle = theme.Typography.GetStyle(
                MacTypographyRole.Subheadline,
                ApplyElementOpacity(theme.SecondaryLabelColor),
                MacTextAlignment.Start) with
            {
                FontSize = 12f,
                VerticalAlignment = MacVerticalAlignment.Top
            };
            canvas.DrawText(_subtitle!, new MacRect(inner.X, y, inner.Width, 16f), subStyle);
        }
    }
}
