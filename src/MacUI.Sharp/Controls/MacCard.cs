using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Core;
using MacUI.Sharp.Primitives;
using MacUI.Sharp.Theme;

namespace MacUI.Sharp.Controls;

/// <summary>
/// Apple macOS elevated card container adapting automatically between Classic Sequoia cards
/// and macOS 26 Tahoe Liquid Glass frosted surfaces, with optional header title/subtitle.
/// </summary>
public class MacCard : MacElement
{
    private string? _title;
    private string? _subtitle;
    private MacElement? _content;
    private float? _cornerRadius;
    private bool? _useLiquidGlass;
    private bool _showShadow = true;

    public MacCard(string? title = null, string? subtitle = null)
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

    public bool? UseLiquidGlass
    {
        get => _useLiquidGlass;
        set
        {
            if (_useLiquidGlass == value) return;
            _useLiquidGlass = value;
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
        return h + 12f; // spacing below header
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
        else if (Children.Count > 0)
        {
            float remH = float.IsInfinity(inner.Height) ? float.PositiveInfinity : Math.Max(0f, inner.Height - headerH);
            for (int i = 0; i < Children.Count; i++)
            {
                if (!Children[i].IsVisible) continue;
                MacSize m = Children[i].Measure(new MacSize(inner.Width, remH));
                contentW = Math.Max(contentW, m.Width);
                contentH = Math.Max(contentH, m.Height);
            }
        }

        if (!string.IsNullOrWhiteSpace(_title))
        {
            MacTextStyle titleStyle = EffectiveTheme.Typography.Headline;
            contentW = Math.Max(contentW, MacTextMetrics.MeasureSingleLineWidth(_title!, titleStyle));
        }

        float w = float.IsInfinity(inner.Width) ? contentW : Math.Max(inner.Width, contentW);
        return new MacSize(w + Padding.Horizontal, headerH + contentH + Padding.Vertical);
    }

    protected override void ArrangeOverride(MacRect bounds)
    {
        MacRect inner = bounds.Deflate(Padding);
        float headerH = ComputeHeaderHeight();
        MacRect contentSlot = new(inner.X, inner.Y + headerH, inner.Width, Math.Max(0f, inner.Height - headerH));

        if (_content != null && _content.IsVisible)
        {
            _content.Arrange(contentSlot);
            return;
        }

        for (int i = 0; i < Children.Count; i++)
        {
            if (Children[i].IsVisible)
                Children[i].Arrange(contentSlot);
        }
    }

    protected override void OnRender(IMacCanvas canvas)
    {
        MacTheme theme = EffectiveTheme;
        float radius = _cornerRadius ?? theme.CardCornerRadius;
        MacCornerRadius corner = new(radius);
        bool glass = _useLiquidGlass ?? theme.IsLiquidGlass;

        if (_showShadow)
        {
            canvas.DrawShadow(Bounds, corner, theme.CardShadow, squircle: true);
        }

        if (glass)
        {
            canvas.DrawBackdropBlur(Bounds, corner, theme.CardGlass, squircle: true);
            canvas.DrawRoundRect(
                Bounds,
                corner,
                fill: null,
                stroke: ApplyElementOpacity(theme.IsDark ? MacColor.FromRgba(255, 255, 255, 0.16) : theme.BorderLow),
                strokeWidth: 1f,
                squircle: true);

            // Crisp top specular edge rim
            if (theme.CardGlass.TopSpecularHighlight.HasValue)
            {
                float inset = Math.Min(radius, Bounds.Width * 0.25f);
                canvas.DrawLine(
                    new MacPoint(Bounds.Left + inset, Bounds.Top + 0.75f),
                    new MacPoint(Bounds.Right - inset, Bounds.Top + 0.75f),
                    ApplyElementOpacity(theme.CardGlass.TopSpecularHighlight.Value),
                    1f,
                    roundCap: true);
            }
        }
        else
        {
            canvas.DrawRoundRect(
                Bounds,
                corner,
                new MacSolidBrush(ApplyElementOpacity(theme.CardBackground)),
                stroke: ApplyElementOpacity(theme.IsDark ? MacColor.FromRgba(255, 255, 255, 0.09) : theme.BorderLow),
                strokeWidth: 1f,
                squircle: true);

            // Subtle dark-mode top rim light
            if (theme.IsDark)
            {
                float inset = Math.Min(radius, Bounds.Width * 0.2f);
                canvas.DrawLine(
                    new MacPoint(Bounds.Left + inset, Bounds.Top + 0.75f),
                    new MacPoint(Bounds.Right - inset, Bounds.Top + 0.75f),
                    ApplyElementOpacity(MacColor.FromRgba(255, 255, 255, 0.10)),
                    0.85f,
                    roundCap: true);
            }
        }

        // Header title & subtitle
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

    /// <inheritdoc />
    public override MacAccessibilityRole GetAccessibilityRole() => MacAccessibilityRole.Group;

    /// <inheritdoc />
    public override string GetAccessibilityName()
    {
        if (!string.IsNullOrWhiteSpace(AccessibilityName))
            return AccessibilityName!;
        if (!string.IsNullOrWhiteSpace(_title))
            return _title!;
        if (!string.IsNullOrWhiteSpace(Tooltip))
            return Tooltip!;
        if (!string.IsNullOrWhiteSpace(Name))
            return Name!;
        return "Card";
    }

    /// <inheritdoc />
    public override string? GetAccessibilityValue() =>
        !string.IsNullOrWhiteSpace(_subtitle) ? _subtitle : null;
}
