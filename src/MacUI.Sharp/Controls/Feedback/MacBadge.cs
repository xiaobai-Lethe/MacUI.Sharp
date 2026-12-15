using System.Globalization;
using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Compatibility;
using MacUI.Sharp.Core;
using MacUI.Sharp.Primitives;
using MacUI.Sharp.Theme;

namespace MacUI.Sharp.Controls;

/// <summary>
/// Semantic appearance variants for <see cref="MacBadge"/> matching Apple macOS notification pills and status dots.
/// </summary>
public enum MacBadgeVariant
{
    Accent = 0,
    Danger = 1,
    Success = 2,
    Warning = 3,
    Neutral = 4,
    Dot = 5
}

/// <summary>
/// Authentic Apple macOS status pill, counter badge, or notification dot that can render standalone
/// or wrap a child <see cref="Content"/> element with the badge pinned cleanly to its top-right corner.
/// </summary>
public class MacBadge : MacElement
{
    private string? _text;
    private int? _count;
    private int _overflowCount = 99;
    private MacBadgeVariant _variant = MacBadgeVariant.Accent;
    private MacElement? _content;
    private bool _showZero;
    private MacPoint _badgeOffset = MacPoint.Zero;

    public MacBadge()
    {
    }

    public MacBadge(string? text, MacBadgeVariant variant = MacBadgeVariant.Accent)
    {
        _text = text;
        _variant = variant;
    }

    public MacBadge(int count, MacBadgeVariant variant = MacBadgeVariant.Danger)
    {
        _count = count;
        _variant = variant;
    }

    public string? Text
    {
        get => _text;
        set
        {
            if (string.Equals(_text, value, StringComparison.Ordinal)) return;
            _text = value;
            InvalidateMeasure();
            InvalidateVisual();
        }
    }

    public int? Count
    {
        get => _count;
        set
        {
            if (_count == value) return;
            _count = value;
            InvalidateMeasure();
            InvalidateVisual();
        }
    }

    public int OverflowCount
    {
        get => _overflowCount;
        set
        {
            int clamped = Math.Max(1, value);
            if (_overflowCount == clamped) return;
            _overflowCount = clamped;
            InvalidateMeasure();
            InvalidateVisual();
        }
    }

    public MacBadgeVariant Variant
    {
        get => _variant;
        set
        {
            if (_variant == value) return;
            _variant = value;
            InvalidateMeasure();
            InvalidateVisual();
        }
    }

    /// <summary>
    /// When true, numeric zero (<see cref="Count"/> == 0) is displayed instead of hiding the badge.
    /// </summary>
    public bool ShowZero
    {
        get => _showZero;
        set
        {
            if (_showZero == value) return;
            _showZero = value;
            InvalidateMeasure();
            InvalidateVisual();
        }
    }

    /// <summary>
    /// Optional fine-grained pixel nudge applied to the overlay badge when wrapping <see cref="Content"/>.
    /// </summary>
    public MacPoint BadgeOffset
    {
        get => _badgeOffset;
        set
        {
            if (_badgeOffset == value) return;
            _badgeOffset = value;
            InvalidateVisual();
        }
    }

    /// <summary>
    /// Optional wrapped child element. When set, the badge floats pinned to the top-right corner of this content.
    /// </summary>
    public MacElement? Content
    {
        get => _content;
        set
        {
            if (ReferenceEquals(_content, value)) return;
            if (_content != null)
                RemoveChild(_content);
            _content = value;
            if (_content != null)
                AddChild(_content);
            InvalidateMeasure();
            InvalidateVisual();
        }
    }

    /// <summary>
    /// Resolved string displayed inside the badge pill, or empty for <see cref="MacBadgeVariant.Dot"/> or hidden counts.
    /// </summary>
    public string DisplayText
    {
        get
        {
            if (_variant == MacBadgeVariant.Dot)
                return string.Empty;

            if (!string.IsNullOrEmpty(_text))
                return _text!;

            if (_count.HasValue)
            {
                if (_count.Value <= 0 && !_showZero)
                    return string.Empty;

                if (_count.Value > _overflowCount)
                    return string.Format(CultureInfo.InvariantCulture, "{0}+", _overflowCount);

                return _count.Value.ToString(CultureInfo.InvariantCulture);
            }

            return string.Empty;
        }
    }

    /// <summary>
    /// Indicates whether the badge indicator itself should currently be rendered.
    /// </summary>
    public bool IsBadgeVisible
    {
        get
        {
            if (_variant == MacBadgeVariant.Dot)
                return true;

            if (!string.IsNullOrEmpty(_text))
                return true;

            if (_count.HasValue)
                return _count.Value > 0 || _showZero;

            return false;
        }
    }

    protected override MacSize MeasureOverride(MacSize availableSize)
    {
        if (_content != null)
        {
            MacSize innerAvail = availableSize.Deflate(Padding);
            MacSize contentSize = _content.IsVisible ? _content.Measure(innerAvail) : MacSize.Zero;
            return new MacSize(contentSize.Width + Padding.Horizontal, contentSize.Height + Padding.Vertical);
        }

        if (!IsBadgeVisible)
            return MacSize.Zero;

        MacSize pillSize = MeasureBadgePillSize(EffectiveTheme);
        return new MacSize(pillSize.Width + Padding.Horizontal, pillSize.Height + Padding.Vertical);
    }

    protected override void ArrangeOverride(MacRect bounds)
    {
        if (_content != null && _content.IsVisible)
        {
            _content.Arrange(bounds.Deflate(Padding));
        }
    }

    protected override void OnRender(IMacCanvas canvas)
    {
        // Standalone mode draws directly in OnRender.
        // Wrapped Content mode draws in RenderChildren after Content renders so the badge always floats on top.
        if (_content != null || !IsBadgeVisible)
            return;

        MacTheme theme = EffectiveTheme;
        MacRect inner = Bounds.Deflate(Padding);
        MacSize pillSize = MeasureBadgePillSize(theme);

        float pillW = Math.Min(inner.Width, pillSize.Width);
        float pillH = Math.Min(inner.Height, pillSize.Height);
        if (pillW <= 0f || pillH <= 0f)
            return;

        MacRect badgeRect = new(
            inner.X + (inner.Width - pillW) * 0.5f,
            inner.Y + (inner.Height - pillH) * 0.5f,
            pillW,
            pillH);

        DrawBadgePill(canvas, theme, badgeRect, isOverlay: false);
    }

    protected override void RenderChildren(IMacCanvas canvas)
    {
        base.RenderChildren(canvas);

        if (_content == null || !IsBadgeVisible)
            return;

        MacTheme theme = EffectiveTheme;
        MacSize pillSize = MeasureBadgePillSize(theme);
        MacRect anchor = _content.Bounds.IsEmpty ? Bounds.Deflate(Padding) : _content.Bounds;

        // Pin centered slightly inset from the top-right corner, matching macOS Dock & Toolbar badges
        float centerX = anchor.Right - 2f + _badgeOffset.X;
        float centerY = anchor.Top + 2f + _badgeOffset.Y;

        MacRect badgeRect = new(
            centerX - pillSize.Width * 0.5f,
            centerY - pillSize.Height * 0.5f,
            pillSize.Width,
            pillSize.Height);

        DrawBadgePill(canvas, theme, badgeRect, isOverlay: true);
    }

    private MacSize MeasureBadgePillSize(MacTheme theme)
    {
        if (_variant == MacBadgeVariant.Dot)
            return new MacSize(9f, 9f);

        string display = DisplayText;
        float height = 18f;
        MacTextStyle textStyle = CreateBadgeTextStyle(theme, MacColor.White);
        float textW = MacTextMetrics.MeasureSingleLineWidth(display, textStyle);
        float width = display.Length <= 1
            ? height
            : Math.Max(height, (float)Math.Ceiling(textW) + 11f);

        return new MacSize(width, height);
    }

    private void DrawBadgePill(IMacCanvas canvas, MacTheme theme, MacRect rect, bool isOverlay)
    {
        (MacColor fillBase, MacColor foreground, bool isNeutral) = ResolveColors(theme);
        MacCornerRadius radius = new(Math.Min(rect.Width, rect.Height) * 0.5f);

        // Crisp cutout halo ring when overlaid over wrapped content so badge reads cleanly on busy icons
        if (isOverlay)
        {
            MacRect cutoutRect = rect.Inflate(1.6f, 1.6f);
            MacCornerRadius cutoutRadius = new(Math.Min(cutoutRect.Width, cutoutRect.Height) * 0.5f);
            MacColor cutoutColor = theme.IsLiquidGlass ? theme.WindowBackground : theme.CardBackground;
            canvas.DrawRoundRect(
                cutoutRect,
                cutoutRadius,
                new MacSolidBrush(ApplyElementOpacity(cutoutColor)),
                squircle: false);
        }

        // Soft elevation shadow
        if (!isNeutral)
        {
            MacBoxShadow shadow = new(
                0f,
                1.25f,
                3.5f,
                0f,
                fillBase.WithOpacity(theme.IsDark ? 0.45 : 0.32));
            canvas.DrawShadow(rect, radius, shadow, squircle: false);
        }

        if (_variant == MacBadgeVariant.Dot)
        {
            MacColor top = fillBase.Lighten(12);
            MacColor bottom = fillBase.Darken(6);
            canvas.DrawEllipse(
                rect,
                MacLinearGradientBrush.Vertical(ApplyElementOpacity(top), ApplyElementOpacity(bottom)),
                stroke: ApplyElementOpacity(MacColor.FromRgba(255, 255, 255, theme.IsDark ? 0.25 : 0.35)),
                strokeWidth: 0.65f);
            return;
        }

        if (isNeutral)
        {
            MacColor neutralBg = theme.IsDark
                ? MacColor.FromRgba(255, 255, 255, 0.14)
                : MacColor.FromRgba(0, 0, 0, 0.08);
            canvas.DrawRoundRect(
                rect,
                radius,
                new MacSolidBrush(ApplyElementOpacity(neutralBg)),
                stroke: ApplyElementOpacity(theme.BorderLow),
                strokeWidth: 0.75f,
                squircle: false);
        }
        else
        {
            MacColor top = fillBase.Lighten(10);
            MacColor bottom = fillBase.Darken(6);
            canvas.DrawRoundRect(
                rect,
                radius,
                MacLinearGradientBrush.Vertical(ApplyElementOpacity(top), ApplyElementOpacity(bottom)),
                stroke: ApplyElementOpacity(fillBase.Darken(18).WithOpacity(0.45)),
                strokeWidth: 0.65f,
                squircle: false);

            // Subtle inner top specular glint
            MacRect inset = rect.Deflate(0.85f);
            if (!inset.IsEmpty)
            {
                canvas.DrawRoundRect(
                    inset,
                    new MacCornerRadius(Math.Max(1f, Math.Min(inset.Width, inset.Height) * 0.5f)),
                    fill: null,
                    stroke: ApplyElementOpacity(MacColor.FromRgba(255, 255, 255, 0.28)),
                    strokeWidth: 0.65f,
                    squircle: false);
            }
        }

        string display = DisplayText;
        if (!string.IsNullOrEmpty(display))
        {
            MacTextStyle textStyle = CreateBadgeTextStyle(theme, ApplyElementOpacity(foreground));
            canvas.DrawText(display, rect, textStyle);
        }
    }

    private MacTextStyle CreateBadgeTextStyle(MacTheme theme, MacColor color) =>
        theme.Typography.Caption2 with
        {
            FontSize = 11f,
            Weight = MacFontWeight.SemiBold,
            LetterSpacing = -0.1f,
            Color = color,
            Alignment = MacTextAlignment.Center,
            VerticalAlignment = MacVerticalAlignment.Center,
            Trimming = MacTextTrimming.None
        };

    private (MacColor Fill, MacColor Foreground, bool IsNeutral) ResolveColors(MacTheme theme)
    {
        return _variant switch
        {
            MacBadgeVariant.Accent => (theme.AccentColor, theme.AccentForegroundColor, false),
            MacBadgeVariant.Danger => (MacSystemColors.SystemRed.Resolve(theme.IsDark), MacColor.White, false),
            MacBadgeVariant.Success => (MacSystemColors.SystemGreen.Resolve(theme.IsDark), MacColor.White, false),
            MacBadgeVariant.Warning => (MacSystemColors.SystemOrange.Resolve(theme.IsDark), MacColor.White, false),
            MacBadgeVariant.Neutral => (theme.SecondaryLabelColor, theme.LabelColor, true),
            MacBadgeVariant.Dot => (MacSystemColors.SystemRed.Resolve(theme.IsDark), MacColor.White, false),
            _ => (theme.AccentColor, theme.AccentForegroundColor, false)
        };
    }

    public override MacAccessibilityRole GetAccessibilityRole() => MacAccessibilityRole.Text;

    public override string GetAccessibilityName()
    {
        if (!string.IsNullOrWhiteSpace(AccessibilityName))
            return AccessibilityName!;
        string display = DisplayText;
        if (!string.IsNullOrWhiteSpace(display))
            return display;
        if (!string.IsNullOrWhiteSpace(_text))
            return _text!;
        if (_count.HasValue)
            return _count.Value.ToString(CultureInfo.InvariantCulture);
        if (!string.IsNullOrWhiteSpace(Name))
            return Name!;
        return "Badge";
    }

    public override string? GetAccessibilityValue()
    {
        string display = DisplayText;
        if (!string.IsNullOrWhiteSpace(display))
            return display;
        if (_variant == MacBadgeVariant.Dot)
            return "Notification dot";
        return _count.HasValue ? _count.Value.ToString(CultureInfo.InvariantCulture) : null;
    }
}
