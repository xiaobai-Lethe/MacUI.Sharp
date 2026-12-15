using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Core;
using MacUI.Sharp.Primitives;
using MacUI.Sharp.Theme;

namespace MacUI.Sharp.Controls;

/// <summary>
/// Frosted Apple macOS tooltip bubble with crisp elevation shadow, hairline glass rim,
/// caption text, and optional keyboard shortcut hint.
/// </summary>
public class MacTooltip : MacElement
{
    private string _text;
    private string? _shortcut;

    public MacTooltip(string text = "", string? shortcut = null)
    {
        _text = text ?? string.Empty;
        _shortcut = shortcut;
        Padding = new MacThickness(10f, 5f);
        IsHitTestVisible = false;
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

    public string? Shortcut
    {
        get => _shortcut;
        set
        {
            if (string.Equals(_shortcut, value, StringComparison.Ordinal)) return;
            _shortcut = value;
            InvalidateMeasure();
            InvalidateVisual();
        }
    }

    protected override MacSize MeasureOverride(MacSize availableSize)
    {
        MacTheme theme = EffectiveTheme;
        MacTextStyle textStyle = theme.Typography.Subheadline with
        {
            FontSize = 11.5f,
            Weight = MacFontWeight.Medium
        };

        float textW = MacTextMetrics.MeasureSingleLineWidth(_text, textStyle);
        float shortcutW = string.IsNullOrWhiteSpace(_shortcut)
            ? 0f
            : MacTextMetrics.MeasureSingleLineWidth(_shortcut!, textStyle) + 14f;

        return new MacSize(
            Math.Max(28f, textW + shortcutW + Padding.Horizontal),
            Math.Max(24f, 15f + Padding.Vertical));
    }

    protected override void OnRender(IMacCanvas canvas)
    {
        if (string.IsNullOrEmpty(_text))
            return;

        float opacity = EffectiveOpacity;
        if (opacity <= 0.001f)
            return;

        MacTheme theme = EffectiveTheme;
        float radius = theme.IsLiquidGlass ? 9f : 6f;
        MacCornerRadius corner = new(radius);

        MacBoxShadow shadow = new(
            0f,
            4f,
            14f,
            0f,
            ApplyElementOpacity(MacColor.FromRgba(0, 0, 0, theme.IsDark ? 0.45 : 0.18)));

        MacBackdropBlurStyle glass = opacity >= 0.999f
            ? theme.OverlayGlass
            : theme.OverlayGlass with
            {
                BlurRadius = theme.OverlayGlass.BlurRadius * opacity,
                TintColor = ApplyElementOpacity(theme.OverlayGlass.TintColor),
                SpecularBorderColor = ApplyElementOpacity(theme.OverlayGlass.SpecularBorderColor),
                NoiseOpacity = theme.OverlayGlass.NoiseOpacity * opacity,
                TopSpecularHighlight = theme.OverlayGlass.TopSpecularHighlight.HasValue
                    ? ApplyElementOpacity(theme.OverlayGlass.TopSpecularHighlight.Value)
                    : (MacColor?)null
            };

        canvas.DrawShadow(Bounds, corner, shadow, squircle: true);
        canvas.DrawBackdropBlur(Bounds, corner, glass, squircle: true);
        canvas.DrawRoundRect(
            Bounds,
            corner,
            fill: null,
            stroke: ApplyElementOpacity(theme.BorderMid),
            strokeWidth: 0.85f,
            squircle: true);

        MacRect inner = Bounds.Deflate(Padding);
        MacTextStyle labelStyle = theme.Typography.GetStyle(
            MacTypographyRole.Subheadline,
            ApplyElementOpacity(theme.LabelColor),
            MacTextAlignment.Start) with
        {
            FontSize = 11.5f,
            Weight = MacFontWeight.Medium,
            VerticalAlignment = MacVerticalAlignment.Center
        };

        if (!string.IsNullOrWhiteSpace(_shortcut))
        {
            MacTextStyle keyStyle = labelStyle with
            {
                Color = ApplyElementOpacity(theme.SecondaryLabelColor),
                Alignment = MacTextAlignment.End
            };

            float keyW = MacTextMetrics.MeasureSingleLineWidth(_shortcut!, keyStyle) + 4f;
            canvas.DrawText(_text, new MacRect(inner.X, inner.Y, Math.Max(0f, inner.Width - keyW - 8f), inner.Height), labelStyle);
            canvas.DrawText(_shortcut!, new MacRect(inner.Right - keyW, inner.Y, keyW, inner.Height), keyStyle);
        }
        else
        {
            canvas.DrawText(_text, inner, labelStyle);
        }
    }

    /// <inheritdoc />
    public override MacAccessibilityRole GetAccessibilityRole() => MacAccessibilityRole.Tooltip;

    /// <inheritdoc />
    public override string GetAccessibilityName()
    {
        if (!string.IsNullOrEmpty(AccessibilityName))
            return AccessibilityName!;
        if (!string.IsNullOrEmpty(_text))
            return _text;
        if (!string.IsNullOrEmpty(Name))
            return Name!;
        return "Tooltip";
    }

    /// <inheritdoc />
    public override string? GetAccessibilityValue() =>
        !string.IsNullOrEmpty(_shortcut) ? _shortcut : null;
}
