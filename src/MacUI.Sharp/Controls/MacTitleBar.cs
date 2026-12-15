using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Core;
using MacUI.Sharp.Layout;
using MacUI.Sharp.Primitives;
using MacUI.Sharp.Theme;

namespace MacUI.Sharp.Controls;

/// <summary>
/// Unified 52px Apple macOS window titlebar featuring traffic lights, title/subtitle,
/// optional leading/trailing toolbar slots, hairline bottom separator, and caption hit-testing.
/// </summary>
public class MacTitleBar : MacElement
{
    public const float DefaultHeight = 52f;

    private string _title = "MacUI.Sharp";
    private string? _subtitle;
    private bool _showTrafficLights = true;
    private bool _isWindowActive = true;
    private MacElement? _leadingContent;
    private MacElement? _trailingContent;
    private float _sidebarInset;

    public event Action<string>? TitleChanged;

    public MacTitleBar()
    {
        Height = DefaultHeight;
        TrafficLights = new MacTrafficLights();
        AddChild(TrafficLights);
    }

    public MacTrafficLights TrafficLights { get; }

    public string Title
    {
        get => _title;
        set
        {
            string next = value ?? string.Empty;
            if (string.Equals(_title, next, StringComparison.Ordinal)) return;
            _title = next;
            InvalidateVisual();
            TitleChanged?.Invoke(_title);
        }
    }

    public string? Subtitle
    {
        get => _subtitle;
        set
        {
            if (string.Equals(_subtitle, value, StringComparison.Ordinal)) return;
            _subtitle = value;
            InvalidateVisual();
        }
    }

    public bool ShowTrafficLights
    {
        get => _showTrafficLights;
        set
        {
            if (_showTrafficLights == value) return;
            _showTrafficLights = value;
            TrafficLights.IsVisible = value;
            InvalidateMeasure();
            InvalidateVisual();
        }
    }

    public bool IsWindowActive
    {
        get => _isWindowActive;
        set
        {
            if (_isWindowActive == value) return;
            _isWindowActive = value;
            TrafficLights.IsWindowActive = value;
            InvalidateVisual();
        }
    }

    /// <summary>
    /// Optional horizontal offset aligning the title region with a split-view sidebar divider.
    /// </summary>
    public float SidebarInset
    {
        get => _sidebarInset;
        set
        {
            float clamped = Math.Max(0f, value);
            if (Math.Abs(_sidebarInset - clamped) < 0.01f) return;
            _sidebarInset = clamped;
            InvalidateMeasure();
            InvalidateVisual();
        }
    }

    public MacElement? LeadingContent
    {
        get => _leadingContent;
        set
        {
            if (ReferenceEquals(_leadingContent, value)) return;
            if (_leadingContent != null) RemoveChild(_leadingContent);
            _leadingContent = value;
            if (_leadingContent != null) AddChild(_leadingContent);
            InvalidateMeasure();
            InvalidateVisual();
        }
    }

    public MacElement? TrailingContent
    {
        get => _trailingContent;
        set
        {
            if (ReferenceEquals(_trailingContent, value)) return;
            if (_trailingContent != null) RemoveChild(_trailingContent);
            _trailingContent = value;
            if (_trailingContent != null) AddChild(_trailingContent);
            InvalidateMeasure();
            InvalidateVisual();
        }
    }

    /// <summary>
    /// Determines whether <paramref name="point"/> lies on empty draggable titlebar chrome
    /// rather than traffic lights or interactive toolbar controls.
    /// </summary>
    public bool IsPointInDraggableCaption(MacPoint point)
    {
        if (!IsVisible || Bounds.IsEmpty || !Bounds.Contains(point))
            return false;

        if (_showTrafficLights && TrafficLights.Bounds.Inflate(6f, 6f).Contains(point))
            return false;

        MacElement? hit = HitTest(point);
        if (hit == null)
            return false;

        if (ReferenceEquals(hit, this))
            return true;

        if (!IsDraggableCaptionSurface(hit))
            return false;

        // Walk up to this titlebar so a non-interactive child inside an interactive control never starts a window drag.
        MacElement? cursor = hit;
        while (cursor != null && !ReferenceEquals(cursor, this))
        {
            if (IsInteractiveTitleBarControl(cursor))
                return false;

            cursor = cursor.Parent;
        }

        return true;
    }

    private static bool IsDraggableCaptionSurface(MacElement element) =>
        element is MacToolbar
            or MacGrid
            or MacDockPanel
            or MacBorder
            or MacWrapPanel
            or MacStackPanel
            or MacUniformGrid
            or MacViewbox
            or MacLabel
            or MacGlassPanel;

    private static bool IsInteractiveTitleBarControl(MacElement element)
    {
        if (element is MacToolbar)
            return false;

        if (element.IsFocusable || element.IsAcceptingTextInput)
            return true;

        return element is MacTrafficLights
            or MacPushButton
            or MacTextField
            or MacTabView
            or MacSlider
            or MacSwitch
            or MacCheckBox
            or MacRadioButton
            or MacSegmentedControl
            or MacMenuBar
            or MacScrollBar
            or MacScrollViewer;
    }

    protected override MacSize MeasureOverride(MacSize availableSize)
    {
        float h = Height ?? DefaultHeight;
        if (_showTrafficLights)
            TrafficLights.Measure(new MacSize(80f, h));

        _leadingContent?.Measure(new MacSize(Math.Max(0f, availableSize.Width * 0.45f), h - 12f));
        _trailingContent?.Measure(new MacSize(Math.Max(0f, availableSize.Width * 0.45f), h - 12f));

        float w = float.IsInfinity(availableSize.Width) ? 640f : availableSize.Width;
        return new MacSize(w, h);
    }

    protected override void ArrangeOverride(MacRect bounds)
    {
        float leftCursor = bounds.Left + 18f;

        if (_showTrafficLights && TrafficLights.IsVisible)
        {
            MacSize tlSize = TrafficLights.DesiredSize;
            float tlY = bounds.Y + (bounds.Height - tlSize.Height) * 0.5f;
            TrafficLights.Arrange(new MacRect(leftCursor, tlY, tlSize.Width, tlSize.Height));
            leftCursor += tlSize.Width + 16f;
        }

        if (_sidebarInset > leftCursor - bounds.Left)
        {
            leftCursor = bounds.Left + _sidebarInset + 16f;
        }

        if (_leadingContent != null && _leadingContent.IsVisible)
        {
            MacSize leadSize = _leadingContent.DesiredSize;
            float leadY = bounds.Y + (bounds.Height - leadSize.Height) * 0.5f;
            _leadingContent.Arrange(new MacRect(leftCursor, leadY, leadSize.Width, leadSize.Height));
        }

        if (_trailingContent != null && _trailingContent.IsVisible)
        {
            MacSize trailSize = _trailingContent.DesiredSize;
            float trailX = Math.Max(leftCursor + 12f, bounds.Right - 16f - trailSize.Width);
            float trailY = bounds.Y + (bounds.Height - trailSize.Height) * 0.5f;
            _trailingContent.Arrange(new MacRect(trailX, trailY, trailSize.Width, trailSize.Height));
        }
    }

    protected override void OnRender(IMacCanvas canvas)
    {
        MacTheme theme = EffectiveTheme;

        if (theme.IsLiquidGlass)
        {
            MacColor topTint = theme.IsDark
                ? MacColor.FromRgba(36, 39, 48, 0.72)
                : MacColor.FromRgba(252, 253, 255, 0.76);
            MacColor bottomTint = theme.IsDark
                ? MacColor.FromRgba(28, 31, 38, 0.62)
                : MacColor.FromRgba(244, 246, 250, 0.66);

            canvas.DrawRect(Bounds, MacLinearGradientBrush.Vertical(ApplyElementOpacity(topTint), ApplyElementOpacity(bottomTint)));

            // Specular top glass glint
            MacColor topHighlight = theme.IsDark
                ? MacColor.FromRgba(255, 255, 255, 0.14)
                : MacColor.FromRgba(255, 255, 255, 0.85);
            canvas.DrawLine(
                new MacPoint(Bounds.Left, Bounds.Top + 0.5f),
                new MacPoint(Bounds.Right, Bounds.Top + 0.5f),
                ApplyElementOpacity(topHighlight),
                1f,
                roundCap: false);
        }
        else
        {
            MacColor baseBg = _isWindowActive
                ? theme.TitleBarBackground
                : (theme.IsDark ? theme.TitleBarBackground.Darken(6) : theme.TitleBarBackground.Darken(2));

            MacColor topBg = theme.IsDark ? baseBg.Lighten(4) : baseBg.Lighten(2);
            canvas.DrawRect(Bounds, MacLinearGradientBrush.Vertical(ApplyElementOpacity(topBg), ApplyElementOpacity(baseBg)));
        }

        // Bottom hairline separator
        canvas.DrawLine(
            new MacPoint(Bounds.Left, Bounds.Bottom - 0.5f),
            new MacPoint(Bounds.Right, Bounds.Bottom - 0.5f),
            ApplyElementOpacity(theme.SeparatorColor),
            1f,
            roundCap: false);

        // Compute unobstructed title area
        float leftBound = Bounds.Left + (_showTrafficLights ? 88f : 18f);
        if (_sidebarInset > leftBound - Bounds.Left)
            leftBound = Bounds.Left + _sidebarInset + 16f;
        if (_leadingContent != null && _leadingContent.IsVisible && !_leadingContent.Bounds.IsEmpty)
            leftBound = Math.Max(leftBound, _leadingContent.Bounds.Right + 12f);

        float rightBound = Bounds.Right - 18f;
        if (_trailingContent != null && _trailingContent.IsVisible && !_trailingContent.Bounds.IsEmpty)
            rightBound = Math.Min(rightBound, _trailingContent.Bounds.Left - 12f);

        if (rightBound <= leftBound + 20f)
            return;

        // Center title visually if no sidebar inset, or left-align inside content header area like Finder/Settings
        bool alignLeft = _sidebarInset > 1f || (_leadingContent != null && _leadingContent.IsVisible);
        MacRect titleRegion = alignLeft
            ? new MacRect(leftBound, Bounds.Top, rightBound - leftBound, Bounds.Height)
            : new MacRect(Bounds.Left + 92f, Bounds.Top, Math.Max(40f, Bounds.Width - 184f), Bounds.Height);

        MacTextAlignment alignment = alignLeft ? MacTextAlignment.Start : MacTextAlignment.Center;
        MacColor titleColor = _isWindowActive ? theme.LabelColor : theme.SecondaryLabelColor;
        MacColor subtitleColor = theme.SecondaryLabelColor;

        if (!string.IsNullOrWhiteSpace(_subtitle))
        {
            MacTextStyle titleStyle = theme.Typography.GetStyle(MacTypographyRole.Headline, ApplyElementOpacity(titleColor), alignment) with
            {
                FontSize = 13f,
                Weight = MacFontWeight.SemiBold,
                VerticalAlignment = MacVerticalAlignment.Bottom
            };
            MacTextStyle subStyle = theme.Typography.GetStyle(MacTypographyRole.Subheadline, ApplyElementOpacity(subtitleColor), alignment) with
            {
                FontSize = 11f,
                VerticalAlignment = MacVerticalAlignment.Top
            };

            canvas.DrawText(_title, new MacRect(titleRegion.X, titleRegion.Y + 8f, titleRegion.Width, 18f), titleStyle);
            canvas.DrawText(_subtitle!, new MacRect(titleRegion.X, titleRegion.Y + 26f, titleRegion.Width, 16f), subStyle);
        }
        else if (!string.IsNullOrEmpty(_title))
        {
            MacTextStyle titleStyle = theme.Typography.GetStyle(MacTypographyRole.Headline, ApplyElementOpacity(titleColor), alignment) with
            {
                FontSize = 13.5f,
                Weight = MacFontWeight.SemiBold,
                VerticalAlignment = MacVerticalAlignment.Center
            };
            canvas.DrawText(_title, titleRegion, titleStyle);
        }
    }

    /// <inheritdoc />
    public override MacAccessibilityRole GetAccessibilityRole() => MacAccessibilityRole.TitleBar;

    /// <inheritdoc />
    public override string GetAccessibilityName()
    {
        if (!string.IsNullOrWhiteSpace(AccessibilityName))
            return AccessibilityName!;
        if (!string.IsNullOrWhiteSpace(_title))
            return _title;
        if (!string.IsNullOrWhiteSpace(Tooltip))
            return Tooltip!;
        if (!string.IsNullOrWhiteSpace(Name))
            return Name!;
        return "Title Bar";
    }

    /// <inheritdoc />
    public override string? GetAccessibilityValue() =>
        !string.IsNullOrWhiteSpace(_subtitle) ? _subtitle : null;
}
