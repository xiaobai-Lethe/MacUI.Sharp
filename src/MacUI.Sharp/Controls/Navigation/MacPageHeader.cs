using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Core;
using MacUI.Sharp.Primitives;
using MacUI.Sharp.Theme;

namespace MacUI.Sharp.Controls;

/// <summary>
/// Authentic Apple macOS Settings &amp; NavigationStack top page header composing a <see cref="MacBackButton"/>,
/// crisp HIG Title1/LargeTitle typography with optional inline <see cref="BadgeContent"/> and secondary
/// <see cref="Subtitle"/>, optional right-aligned <see cref="TrailingContent"/> toolbar actions, and a bottom hairline divider.
/// </summary>
public sealed class MacPageHeader : MacElement
{
    private const float BackButtonGap = 10f;
    private const float BadgeGap = 10f;
    private const float TrailingGap = 14f;
    private const float SubtitleGap = 3f;
    private const float DividerThickness = 1f;

    private readonly MacBackButton _backButton;

    private string _title = string.Empty;
    private string? _subtitle;
    private bool _showBackButton = true;
    private string? _backLabel;
    private bool _showBottomDivider = true;
    private bool _useLargeTitle;
    private MacElement? _trailingContent;
    private MacElement? _badgeContent;

    private MacRect _titleRect = MacRect.Empty;
    private MacRect _subtitleRect = MacRect.Empty;

    /// <summary>
    /// Raised when the composed <see cref="MacBackButton"/> is clicked.
    /// </summary>
    public event Action? BackClicked;

    public MacPageHeader(
        string title = "",
        string? subtitle = null,
        bool showBackButton = true,
        string? backLabel = null)
    {
        _title = title ?? string.Empty;
        _subtitle = subtitle;
        _showBackButton = showBackButton;
        _backLabel = backLabel;
        Padding = new MacThickness(16f, 12f, 16f, 12f);

        _backButton = new MacBackButton(backLabel, Theme.ControlSize.Regular)
        {
            IsVisible = showBackButton
        };
        _backButton.Clicked += OnBackButtonClicked;
        AddChild(_backButton);
    }

    /// <summary>
    /// Exposes the composed macOS navigation back button for optional styling or programmatic clicks.
    /// </summary>
    public MacBackButton BackButton => _backButton;

    /// <summary>
    /// Primary page title rendered in Apple macOS HIG Title1 (or LargeTitle when <see cref="UseLargeTitle"/> is enabled).
    /// </summary>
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

    /// <summary>
    /// Optional secondary subtitle rendered beneath <see cref="Title"/>.
    /// </summary>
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

    /// <summary>
    /// Controls visibility of the leading <see cref="MacBackButton"/> (defaults to <see langword="true"/>).
    /// </summary>
    public bool ShowBackButton
    {
        get => _showBackButton;
        set
        {
            if (_showBackButton == value) return;
            _showBackButton = value;
            _backButton.IsVisible = value;
            InvalidateMeasure();
            InvalidateVisual();
        }
    }

    /// <summary>
    /// Optional navigation label displayed beside the leading back chevron (e.g., <c>"Settings"</c>).
    /// </summary>
    public string? BackLabel
    {
        get => _backLabel;
        set
        {
            if (string.Equals(_backLabel, value, StringComparison.Ordinal)) return;
            _backLabel = value;
            _backButton.Label = value;
            InvalidateMeasure();
            InvalidateVisual();
        }
    }

    /// <summary>
    /// Optional right-aligned toolbar or action content hosted on the trailing edge of the header.
    /// </summary>
    public MacElement? TrailingContent
    {
        get => _trailingContent;
        set
        {
            if (ReferenceEquals(_trailingContent, value)) return;
            if (_trailingContent != null)
                RemoveChild(_trailingContent);
            _trailingContent = value;
            if (_trailingContent != null)
                AddChild(_trailingContent);
            InvalidateMeasure();
            InvalidateVisual();
        }
    }

    /// <summary>
    /// Optional inline badge, status pill, or tag positioned beside <see cref="Title"/>.
    /// </summary>
    public MacElement? BadgeContent
    {
        get => _badgeContent;
        set
        {
            if (ReferenceEquals(_badgeContent, value)) return;
            if (_badgeContent != null)
                RemoveChild(_badgeContent);
            _badgeContent = value;
            if (_badgeContent != null)
                AddChild(_badgeContent);
            InvalidateMeasure();
            InvalidateVisual();
        }
    }

    /// <summary>
    /// When <see langword="true"/> (default), renders a crisp macOS hairline separator along the bottom edge.
    /// </summary>
    public bool ShowBottomDivider
    {
        get => _showBottomDivider;
        set
        {
            if (_showBottomDivider == value) return;
            _showBottomDivider = value;
            InvalidateMeasure();
            InvalidateVisual();
        }
    }

    /// <summary>
    /// When <see langword="true"/>, uses macOS HIG LargeTitle (26pt) instead of Title1 (22pt).
    /// </summary>
    public bool UseLargeTitle
    {
        get => _useLargeTitle;
        set
        {
            if (_useLargeTitle == value) return;
            _useLargeTitle = value;
            InvalidateMeasure();
            InvalidateVisual();
        }
    }

    private void OnBackButtonClicked()
    {
        if (!IsEnabled)
            return;
        BackClicked?.Invoke();
    }

    private MacTextStyle CreateTitleStyle(MacTheme theme, MacColor color)
    {
        MacTextStyle baseStyle = _useLargeTitle ? theme.Typography.LargeTitle : theme.Typography.Title1;
        return baseStyle with
        {
            Weight = MacFontWeight.Bold,
            Color = color,
            Alignment = MacTextAlignment.Start,
            VerticalAlignment = MacVerticalAlignment.Center,
            Trimming = MacTextTrimming.CharacterEllipsis
        };
    }

    private static MacTextStyle CreateSubtitleStyle(MacTheme theme, MacColor color) =>
        theme.Typography.Body with
        {
            FontSize = 12.5f,
            LineHeight = 17f,
            Weight = MacFontWeight.Regular,
            Color = color,
            Alignment = MacTextAlignment.Start,
            VerticalAlignment = MacVerticalAlignment.Center,
            Trimming = MacTextTrimming.CharacterEllipsis
        };

    protected override MacSize MeasureOverride(MacSize availableSize)
    {
        MacTheme theme = EffectiveTheme;
        MacSize innerAvail = availableSize.Deflate(Padding);
        float dividerH = _showBottomDivider ? DividerThickness : 0f;
        MacSize childAvail = new(
            float.IsInfinity(innerAvail.Width) ? float.PositiveInfinity : innerAvail.Width,
            float.IsInfinity(innerAvail.Height) ? float.PositiveInfinity : Math.Max(0f, innerAvail.Height - dividerH));

        MacSize backSize = MacSize.Zero;
        if (_showBackButton && _backButton.IsVisible)
        {
            backSize = _backButton.Measure(childAvail);
        }

        MacSize trailingSize = MacSize.Zero;
        if (_trailingContent != null && _trailingContent.IsVisible)
        {
            trailingSize = _trailingContent.Measure(childAvail);
        }

        MacSize badgeSize = MacSize.Zero;
        if (_badgeContent != null && _badgeContent.IsVisible)
        {
            badgeSize = _badgeContent.Measure(childAvail);
        }

        MacTextStyle titleStyle = CreateTitleStyle(theme, theme.LabelColor);
        float titleH = titleStyle.LineHeight > 0f ? titleStyle.LineHeight : titleStyle.FontSize * 1.24f;
        float titleW = string.IsNullOrEmpty(_title)
            ? 0f
            : (float)Math.Ceiling(MacTextMetrics.MeasureSingleLineWidth(_title, titleStyle)) + 2f;

        bool hasSubtitle = !string.IsNullOrWhiteSpace(_subtitle);
        float subtitleW = 0f;
        float subtitleH = 0f;
        if (hasSubtitle)
        {
            MacTextStyle subStyle = CreateSubtitleStyle(theme, theme.SecondaryLabelColor);
            subtitleH = subStyle.LineHeight > 0f ? subStyle.LineHeight : 17f;
            subtitleW = (float)Math.Ceiling(MacTextMetrics.MeasureSingleLineWidth(_subtitle!, subStyle)) + 2f;
        }

        bool hasBadge = _badgeContent != null && _badgeContent.IsVisible && !badgeSize.IsEmpty;
        float titleRowW = titleW + (hasBadge ? (titleW > 0f ? BadgeGap : 0f) + badgeSize.Width : 0f);
        float titleRowH = Math.Max(titleH, hasBadge ? badgeSize.Height : 0f);
        float centerW = Math.Max(titleRowW, subtitleW);
        float centerH = hasSubtitle ? titleRowH + SubtitleGap + subtitleH : titleRowH;

        float totalW = centerW;
        if (_showBackButton && _backButton.IsVisible)
            totalW += backSize.Width + BackButtonGap;
        if (_trailingContent != null && _trailingContent.IsVisible)
            totalW += TrailingGap + trailingSize.Width;

        float desiredInnerW = totalW;
        if (!float.IsInfinity(innerAvail.Width) && innerAvail.Width > desiredInnerW)
            desiredInnerW = innerAvail.Width;

        float contentH = Math.Max(centerH, Math.Max(backSize.Height, trailingSize.Height));
        return new MacSize(
            desiredInnerW + Padding.Horizontal,
            contentH + Padding.Vertical + dividerH);
    }

    protected override void ArrangeOverride(MacRect bounds)
    {
        MacTheme theme = EffectiveTheme;
        float dividerH = _showBottomDivider ? DividerThickness : 0f;
        MacRect contentBounds = new(
            bounds.X,
            bounds.Y,
            bounds.Width,
            Math.Max(0f, bounds.Height - dividerH));
        MacRect inner = contentBounds.Deflate(Padding);

        bool hasBack = _showBackButton && _backButton.IsVisible;
        bool hasTrailing = _trailingContent != null && _trailingContent.IsVisible;
        bool hasBadge = _badgeContent != null && _badgeContent.IsVisible;
        bool hasSubtitle = !string.IsNullOrWhiteSpace(_subtitle);

        MacTextStyle titleStyle = CreateTitleStyle(theme, theme.LabelColor);
        float titleH = titleStyle.LineHeight > 0f ? titleStyle.LineHeight : titleStyle.FontSize * 1.24f;
        float subtitleH = hasSubtitle ? 17f : 0f;

        float backW = 0f;
        float backH = 0f;
        if (hasBack)
        {
            MacSize bs = _backButton.DesiredSize.IsEmpty
                ? _backButton.Measure(new MacSize(inner.Width, inner.Height))
                : _backButton.DesiredSize;
            backW = Math.Min(inner.Width, bs.Width);
            backH = Math.Min(inner.Height, bs.Height);
        }

        float trailingW = 0f;
        float trailingH = 0f;
        if (hasTrailing)
        {
            MacSize ts = _trailingContent!.DesiredSize.IsEmpty
                ? _trailingContent.Measure(new MacSize(inner.Width, inner.Height))
                : _trailingContent.DesiredSize;
            trailingW = Math.Min(Math.Max(0f, inner.Width - backW), ts.Width);
            trailingH = Math.Min(inner.Height, ts.Height);
        }

        float badgeW = 0f;
        float badgeH = 0f;
        if (hasBadge)
        {
            MacSize bds = _badgeContent!.DesiredSize.IsEmpty
                ? _badgeContent.Measure(new MacSize(inner.Width, inner.Height))
                : _badgeContent.DesiredSize;
            badgeW = bds.Width;
            badgeH = bds.Height;
        }

        float titleRowH = Math.Max(titleH, hasBadge ? badgeH : 0f);
        float centerBlockH = hasSubtitle ? titleRowH + SubtitleGap + subtitleH : titleRowH;
        float blockY = inner.Y + Math.Max(0f, (inner.Height - centerBlockH) * 0.5f);

        // Arrange leading MacBackButton optically aligned with the title row
        if (hasBack)
        {
            float backY = hasSubtitle
                ? blockY + (titleRowH - backH) * 0.5f
                : inner.Y + (inner.Height - backH) * 0.5f;
            _backButton.Arrange(new MacRect(inner.X, backY, backW, backH));
        }

        // Arrange trailing toolbar/actions right-aligned and vertically centered
        if (hasTrailing)
        {
            float trailingX = inner.Right - trailingW;
            float trailingY = inner.Y + (inner.Height - trailingH) * 0.5f;
            _trailingContent!.Arrange(new MacRect(trailingX, trailingY, trailingW, trailingH));
        }

        float centerX = inner.X + (hasBack ? backW + BackButtonGap : 0f);
        float centerRight = inner.Right - (hasTrailing ? trailingW + TrailingGap : 0f);
        float centerW = Math.Max(0f, centerRight - centerX);

        float titleY = blockY + (titleRowH - titleH) * 0.5f;

        if (hasBadge && badgeW > 0f)
        {
            float measuredTitleW = string.IsNullOrEmpty(_title)
                ? 0f
                : (float)Math.Ceiling(MacTextMetrics.MeasureSingleLineWidth(_title, titleStyle)) + 2f;
            float maxTitleW = Math.Max(0f, centerW - badgeW - (measuredTitleW > 0f ? BadgeGap : 0f));
            float allocatedTitleW = Math.Min(measuredTitleW, maxTitleW);
            float badgeX = centerX + (allocatedTitleW > 0f ? allocatedTitleW + BadgeGap : 0f);
            float clampedBadgeW = Math.Min(badgeW, Math.Max(0f, centerRight - badgeX));
            float badgeY = blockY + (titleRowH - badgeH) * 0.5f;

            _titleRect = new MacRect(centerX, titleY, Math.Max(0f, allocatedTitleW + 2f), titleH);
            _badgeContent!.Arrange(new MacRect(badgeX, badgeY, clampedBadgeW, badgeH));
        }
        else
        {
            _titleRect = new MacRect(centerX, titleY, centerW, titleH);
        }

        _subtitleRect = hasSubtitle
            ? new MacRect(centerX, blockY + titleRowH + SubtitleGap, centerW, subtitleH)
            : MacRect.Empty;
    }

    protected override void OnRender(IMacCanvas canvas)
    {
        if (Bounds.IsEmpty)
            return;

        MacTheme theme = EffectiveTheme;

        if (!string.IsNullOrEmpty(_title) && !_titleRect.IsEmpty)
        {
            MacTextStyle titleStyle = CreateTitleStyle(theme, ApplyElementOpacity(theme.LabelColor));
            canvas.DrawText(_title, _titleRect, titleStyle);
        }

        if (!string.IsNullOrWhiteSpace(_subtitle) && !_subtitleRect.IsEmpty)
        {
            MacTextStyle subStyle = CreateSubtitleStyle(theme, ApplyElementOpacity(theme.SecondaryLabelColor));
            canvas.DrawText(_subtitle!, _subtitleRect, subStyle);
        }

        if (_showBottomDivider)
        {
            float sepY = Bounds.Bottom - 0.5f;
            canvas.DrawLine(
                new MacPoint(Bounds.Left, sepY),
                new MacPoint(Bounds.Right, sepY),
                ApplyElementOpacity(theme.SeparatorColor),
                DividerThickness,
                roundCap: false);
        }
    }

    public override MacAccessibilityRole GetAccessibilityRole() => MacAccessibilityRole.Header;

    public override string GetAccessibilityName()
    {
        if (!string.IsNullOrWhiteSpace(AccessibilityName))
            return AccessibilityName!;
        if (!string.IsNullOrWhiteSpace(_title))
            return _title;
        if (!string.IsNullOrWhiteSpace(Name))
            return Name!;
        return "Page Header";
    }

    public override string? GetAccessibilityValue() =>
        !string.IsNullOrWhiteSpace(_subtitle) ? _subtitle : null;
}
