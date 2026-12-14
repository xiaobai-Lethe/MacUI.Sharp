using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Core;
using MacUI.Sharp.Primitives;
using MacUI.Sharp.Theme;

namespace MacUI.Sharp.Controls;

/// <summary>
/// Authentic Apple macOS top-attached sheet modal panel with frosted glass backdrop,
/// optional title/subtitle header, scrollable/flexible content slot, and footer action bar.
/// </summary>
public class MacSheet : MacElement
{
    private string? _title;
    private string? _subtitle;
    private MacElement? _content;
    private MacElement? _footer;
    private bool _dismissRequested;

    public event Action? DismissRequested;

    public MacSheet(string? title = null, string? subtitle = null)
    {
        _title = title;
        _subtitle = subtitle;
        Width = 460f;
        Padding = new MacThickness(22f, 20f, 22f, 18f);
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
            if (_content != null) InsertChild(0, _content);
            InvalidateMeasure();
            InvalidateVisual();
        }
    }

    public MacElement? Footer
    {
        get => _footer;
        set
        {
            if (ReferenceEquals(_footer, value)) return;
            if (_footer != null) RemoveChild(_footer);
            _footer = value;
            if (_footer != null) AddChild(_footer);
            InvalidateMeasure();
            InvalidateVisual();
        }
    }

    /// <summary>
    /// Requests dismissal of this sheet, invoking <see cref="DismissRequested"/> at most once per presentation.
    /// </summary>
    public void RequestDismiss()
    {
        if (_dismissRequested)
            return;

        _dismissRequested = true;
        DismissRequested?.Invoke();
    }

    internal void ResetDismissState()
    {
        _dismissRequested = false;
    }

    public override void OnKeyDown(MacKeyEventArgs e)
    {
        if (e == null || e.Handled || !IsEffectivelyEnabled)
            return;

        if (e.Key == MacKey.Escape)
        {
            e.Handled = true;
            RequestDismiss();
        }
    }

    private float ComputeHeaderHeight()
    {
        bool hasTitle = !string.IsNullOrWhiteSpace(_title);
        bool hasSub = !string.IsNullOrWhiteSpace(_subtitle);
        if (!hasTitle && !hasSub) return 0f;

        float h = 0f;
        if (hasTitle) h += 24f;
        if (hasSub) h += 18f;
        return h + 14f;
    }

    protected override MacSize MeasureOverride(MacSize availableSize)
    {
        float sheetW = Width ?? Math.Min(480f, availableSize.Width);
        float innerW = Math.Max(160f, sheetW - Padding.Horizontal);
        float headerH = ComputeHeaderHeight();
        float contentH = 0f;
        float footerH = 0f;

        if (_content != null && _content.IsVisible)
            contentH = _content.Measure(new MacSize(innerW, float.PositiveInfinity)).Height;

        if (_footer != null && _footer.IsVisible)
            footerH = _footer.Measure(new MacSize(innerW, float.PositiveInfinity)).Height + 16f;

        float totalH = headerH + contentH + footerH + Padding.Vertical;
        return new MacSize(sheetW, Math.Max(120f, totalH));
    }

    protected override void ArrangeOverride(MacRect bounds)
    {
        MacRect inner = bounds.Deflate(Padding);
        float headerH = ComputeHeaderHeight();
        float footerH = _footer != null && _footer.IsVisible ? _footer.DesiredSize.Height : 0f;
        float contentTop = inner.Y + headerH;
        float contentBottom = footerH > 0f ? inner.Bottom - footerH - 16f : inner.Bottom;

        if (_content != null && _content.IsVisible)
        {
            _content.Arrange(new MacRect(inner.X, contentTop, inner.Width, Math.Max(0f, contentBottom - contentTop)));
        }

        if (_footer != null && _footer.IsVisible)
        {
            _footer.Arrange(new MacRect(inner.X, inner.Bottom - footerH, inner.Width, footerH));
        }
    }

    protected override void OnRender(IMacCanvas canvas)
    {
        MacTheme theme = EffectiveTheme;
        float r = theme.IsLiquidGlass ? 20f : 12f;
        MacCornerRadius corner = new(r);

        canvas.DrawShadow(Bounds, corner, theme.PopupShadow, squircle: true);
        canvas.DrawBackdropBlur(Bounds, corner, theme.OverlayGlass, squircle: true);
        canvas.DrawRoundRect(
            Bounds,
            corner,
            fill: null,
            stroke: ApplyElementOpacity(theme.OverlayGlass.SpecularBorderColor),
            strokeWidth: theme.OverlayGlass.BorderThickness,
            squircle: true);

        if (theme.OverlayGlass.TopSpecularHighlight.HasValue)
        {
            float inset = Math.Min(r, Bounds.Width * 0.25f);
            canvas.DrawLine(
                new MacPoint(Bounds.Left + inset, Bounds.Top + 0.85f),
                new MacPoint(Bounds.Right - inset, Bounds.Top + 0.85f),
                ApplyElementOpacity(theme.OverlayGlass.TopSpecularHighlight.Value),
                1.1f,
                roundCap: true);
        }

        MacRect inner = Bounds.Deflate(Padding);
        float y = inner.Y;

        if (!string.IsNullOrWhiteSpace(_title))
        {
            MacTextStyle titleStyle = theme.Typography.GetStyle(
                MacTypographyRole.Title3,
                ApplyElementOpacity(theme.LabelColor),
                MacTextAlignment.Start) with
            {
                FontSize = 16f,
                Weight = MacFontWeight.SemiBold,
                VerticalAlignment = MacVerticalAlignment.Top
            };
            canvas.DrawText(_title!, new MacRect(inner.X, y, inner.Width, 24f), titleStyle);
            y += 24f;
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
            canvas.DrawText(_subtitle!, new MacRect(inner.X, y, inner.Width, 18f), subStyle);
        }

        if (_footer != null && _footer.IsVisible && !_footer.Bounds.IsEmpty)
        {
            float sepY = _footer.Bounds.Top - 9f;
            canvas.DrawLine(
                new MacPoint(Bounds.Left + 1f, sepY),
                new MacPoint(Bounds.Right - 1f, sepY),
                ApplyElementOpacity(theme.SeparatorColor),
                1f,
                roundCap: false);
        }
    }

    public override MacAccessibilityRole GetAccessibilityRole() => MacAccessibilityRole.Dialog;

    public override string GetAccessibilityName()
    {
        if (!string.IsNullOrEmpty(AccessibilityName))
            return AccessibilityName!;
        if (!string.IsNullOrEmpty(_title))
            return _title!;
        return Name ?? string.Empty;
    }

    public override string? GetAccessibilityValue() => _subtitle;
}
