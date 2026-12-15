using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Core;
using MacUI.Sharp.Localization;
using MacUI.Sharp.Primitives;
using MacUI.Sharp.Theme;

namespace MacUI.Sharp.Controls;

/// <summary>
/// Clean Apple macOS Finder/Mail-inspired empty state view (<c>ContentUnavailableView</c>) featuring
/// a soft squircle icon emblem, refined centered typography hierarchy, and optional CTA button.
/// </summary>
public class MacEmptyState : MacElement
{
    private const float EmblemSize = 64f;
    private const float MaxCopyWidth = 340f;

    private MacIconGlyph _icon = MacIconGlyph.Folder;
    private string? _customTitle;
    private string _description;
    private string? _actionText;
    private MacColor? _iconTint;
    private MacPushButton? _actionButton;

    public event Action? ActionClicked;

    public MacEmptyState(
        string? title = null,
        string description = "",
        MacIconGlyph icon = MacIconGlyph.Folder,
        string? actionText = null)
    {
        _customTitle = title;
        _description = description ?? string.Empty;
        _icon = icon;
        Padding = new MacThickness(24f, 32f);

        if (!string.IsNullOrWhiteSpace(actionText))
        {
            ActionText = actionText;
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

    public string Title
    {
        get => _customTitle ?? MacLocalization.Current.Get("common.noItems", "No Items");
        set
        {
            if (string.Equals(_customTitle, value, StringComparison.Ordinal)) return;
            _customTitle = value;
            InvalidateMeasure();
            InvalidateVisual();
        }
    }

    public string Description
    {
        get => _description;
        set
        {
            string next = value ?? string.Empty;
            if (string.Equals(_description, next, StringComparison.Ordinal)) return;
            _description = next;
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

    public MacColor? IconTint
    {
        get => _iconTint;
        set
        {
            if (_iconTint == value) return;
            _iconTint = value;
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
            _actionButton = new MacPushButton(_actionText!, MacButtonVariant.Primary, ControlSize.Regular)
            {
                Height = 28f
            };
            _actionButton.Clicked += () => ActionClicked?.Invoke();
            AddChild(_actionButton);
        }
    }

    private float ComputeContentHeight(MacTheme theme, float copyWidth, out float titleH, out float descH)
    {
        float h = 0f;
        string title = Title;
        bool hasIcon = _icon != MacIconGlyph.None;
        bool hasTitle = !string.IsNullOrWhiteSpace(title);
        bool hasDesc = !string.IsNullOrWhiteSpace(_description);

        if (hasIcon)
        {
            h += EmblemSize;
            if (hasTitle || hasDesc || _actionButton != null)
                h += 16f;
        }

        titleH = 0f;
        if (hasTitle)
        {
            titleH = MacTextMetrics.Measure(title, CreateTitleStyle(theme, theme.LabelColor), copyWidth).Height;
            h += titleH;
            if (hasDesc) h += 6f;
            else if (_actionButton != null) h += 18f;
        }

        descH = 0f;
        if (hasDesc)
        {
            descH = MacTextMetrics.Measure(_description, CreateDescriptionStyle(theme, theme.SecondaryLabelColor), copyWidth).Height;
            h += descH;
            if (_actionButton != null) h += 18f;
        }

        if (_actionButton != null && _actionButton.IsVisible)
        {
            h += 28f;
        }

        return h;
    }

    protected override MacSize MeasureOverride(MacSize availableSize)
    {
        MacTheme theme = EffectiveTheme;
        float availW = float.IsInfinity(availableSize.Width) ? 360f : availableSize.Width;
        float innerW = Math.Max(120f, availW - Padding.Horizontal);
        float copyW = Math.Min(innerW, MaxCopyWidth);

        if (_actionButton != null && _actionButton.IsVisible)
        {
            _actionButton.Measure(new MacSize(copyW, 28f));
        }

        float contentH = ComputeContentHeight(theme, copyW, out _, out _);
        return new MacSize(availW, contentH + Padding.Vertical);
    }

    protected override void ArrangeOverride(MacRect bounds)
    {
        if (_actionButton == null || !_actionButton.IsVisible)
            return;

        MacTheme theme = EffectiveTheme;
        MacRect inner = bounds.Deflate(Padding);
        float copyW = Math.Min(inner.Width, MaxCopyWidth);
        float totalH = ComputeContentHeight(theme, copyW, out _, out _);
        float startY = inner.Y + Math.Max(0f, (inner.Height - totalH) * 0.5f);

        float btnW = Math.Min(Math.Max(96f, _actionButton.DesiredSize.Width), inner.Width);
        float btnH = 28f;
        float btnY = startY + totalH - btnH;
        float btnX = inner.CenterX - btnW * 0.5f;

        _actionButton.Arrange(new MacRect(btnX, btnY, btnW, btnH));
    }

    protected override void OnRender(IMacCanvas canvas)
    {
        MacTheme theme = EffectiveTheme;
        MacRect inner = Bounds.Deflate(Padding);
        if (inner.IsEmpty)
            return;

        float copyW = Math.Min(inner.Width, MaxCopyWidth);
        float totalH = ComputeContentHeight(theme, copyW, out float titleH, out float descH);
        float y = inner.Y + Math.Max(0f, (inner.Height - totalH) * 0.5f);

        string title = Title;
        bool hasIcon = _icon != MacIconGlyph.None;
        bool hasTitle = !string.IsNullOrWhiteSpace(title);
        bool hasDesc = !string.IsNullOrWhiteSpace(_description);

        if (hasIcon)
        {
            MacRect emblemRect = new(inner.CenterX - EmblemSize * 0.5f, y, EmblemSize, EmblemSize);
            MacCornerRadius emblemRadius = new(16f);

            if (theme.IsLiquidGlass)
            {
                MacBackdropBlurStyle emblemGlass = new(
                    BlurRadius: 20f,
                    TintColor: ApplyElementOpacity(theme.IsDark
                        ? MacColor.FromRgba(255, 255, 255, 0.08)
                        : MacColor.FromRgba(255, 255, 255, 0.68)),
                    SpecularBorderColor: ApplyElementOpacity(theme.IsDark
                        ? MacColor.FromRgba(255, 255, 255, 0.18)
                        : MacColor.FromRgba(255, 255, 255, 0.88)),
                    BorderThickness: 1f,
                    NoiseOpacity: 0.015f,
                    TopSpecularHighlight: ApplyElementOpacity(MacColor.FromRgba(255, 255, 255, theme.IsDark ? 0.25 : 0.90)));

                canvas.DrawShadow(
                    emblemRect,
                    emblemRadius,
                    new MacBoxShadow(0f, 4f, 14f, 0f, MacColor.FromRgba(0, 0, 0, theme.IsDark ? 0.30 : 0.08)),
                    squircle: true);
                canvas.DrawBackdropBlur(emblemRect, emblemRadius, emblemGlass, squircle: true);
                canvas.DrawRoundRect(
                    emblemRect,
                    emblemRadius,
                    fill: null,
                    stroke: ApplyElementOpacity(theme.BorderLow),
                    strokeWidth: 0.85f,
                    squircle: true);
            }
            else
            {
                MacColor emblemTop = theme.IsDark
                    ? MacColor.FromRgba(255, 255, 255, 0.09)
                    : MacColor.FromRgba(0, 0, 0, 0.035);
                MacColor emblemBottom = theme.IsDark
                    ? MacColor.FromRgba(255, 255, 255, 0.05)
                    : MacColor.FromRgba(0, 0, 0, 0.065);

                canvas.DrawRoundRect(
                    emblemRect,
                    emblemRadius,
                    MacLinearGradientBrush.Vertical(ApplyElementOpacity(emblemTop), ApplyElementOpacity(emblemBottom)),
                    stroke: ApplyElementOpacity(theme.BorderLow),
                    strokeWidth: 1f,
                    squircle: true);
            }

            MacColor glyphColor = _iconTint ?? theme.SecondaryLabelColor;
            MacGlyphPaths.DrawGlyph(
                canvas,
                _icon,
                emblemRect.Deflate(17f),
                ApplyElementOpacity(glyphColor),
                1.85f);

            y += EmblemSize + 16f;
        }

        float copyX = inner.CenterX - copyW * 0.5f;

        if (hasTitle)
        {
            MacTextStyle titleStyle = CreateTitleStyle(theme, ApplyElementOpacity(theme.LabelColor));
            canvas.DrawText(title, new MacRect(copyX, y, copyW, titleH + 4f), titleStyle);
            y += titleH + 6f;
        }

        if (hasDesc)
        {
            MacTextStyle descStyle = CreateDescriptionStyle(theme, ApplyElementOpacity(theme.SecondaryLabelColor));
            canvas.DrawText(_description, new MacRect(copyX, y, copyW, descH + 6f), descStyle);
        }
    }

    private static MacTextStyle CreateTitleStyle(MacTheme theme, MacColor color) =>
        theme.Typography.Title3 with
        {
            FontSize = 16f,
            Weight = MacFontWeight.SemiBold,
            LineHeight = 21f,
            Color = color,
            Alignment = MacTextAlignment.Center,
            VerticalAlignment = MacVerticalAlignment.Top,
            WordWrap = true,
            Trimming = MacTextTrimming.None
        };

    private static MacTextStyle CreateDescriptionStyle(MacTheme theme, MacColor color) =>
        theme.Typography.Body with
        {
            FontSize = 13f,
            Weight = MacFontWeight.Regular,
            LineHeight = 18.5f,
            Color = color,
            Alignment = MacTextAlignment.Center,
            VerticalAlignment = MacVerticalAlignment.Top,
            WordWrap = true,
            Trimming = MacTextTrimming.None
        };

    public override MacAccessibilityRole GetAccessibilityRole() => MacAccessibilityRole.Group;

    public override string GetAccessibilityName()
    {
        if (!string.IsNullOrWhiteSpace(AccessibilityName))
            return AccessibilityName!;
        string title = Title;
        if (!string.IsNullOrWhiteSpace(title))
            return title;
        if (!string.IsNullOrWhiteSpace(Name))
            return Name!;
        return "Empty State";
    }

    public override string? GetAccessibilityValue() =>
        string.IsNullOrWhiteSpace(_description) ? null : _description;
}
