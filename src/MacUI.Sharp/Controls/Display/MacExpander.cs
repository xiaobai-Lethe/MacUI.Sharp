using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Animation;
using MacUI.Sharp.Compatibility;
using MacUI.Sharp.Core;
using MacUI.Sharp.Primitives;
using MacUI.Sharp.Theme;

namespace MacUI.Sharp.Controls;

/// <summary>
/// Apple macOS disclosure accordion control with RK4 spring-animated expansion (<see cref="MacSprings.Snappy"/>),
/// rotating disclosure chevron, optional subtitle, and smooth clipped content reveal.
/// </summary>
public class MacExpander : MacElement
{
    private const float HeaderHorizontalPadding = 14f;
    private const float HeaderHeightSingleLine = 40f;
    private const float HeaderHeightWithSubtitle = 52f;
    private const float ChevronBoxSize = 14f;
    private const float ChevronGap = 8f;

    private readonly SpringAnimation _expandSpring;
    private string _header = string.Empty;
    private string? _subtitle;
    private MacElement? _content;
    private bool _isExpanded;
    private bool _headerHovered;
    private bool _headerPressed;
    private float _fullContentHeight;

    public event Action<bool>? ExpandedChanged;

    public MacExpander(
        string header = "",
        MacElement? content = null,
        bool isExpanded = false,
        string? subtitle = null)
    {
        _header = header ?? string.Empty;
        _subtitle = subtitle;
        _isExpanded = isExpanded;
        _expandSpring = new SpringAnimation(MacSprings.Snappy, isExpanded ? 1.0 : 0.0);
        Padding = new MacThickness(14f, 12f, 14f, 14f);
        IsFocusable = true;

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

    public bool IsExpanded
    {
        get => _isExpanded;
        set
        {
            if (_isExpanded == value) return;
            _isExpanded = value;
            _expandSpring.SetTarget(_isExpanded ? 1.0 : 0.0);
            InvalidateMeasure();
            InvalidateVisual();
            ExpandedChanged?.Invoke(_isExpanded);
        }
    }

    /// <summary>
    /// Current RK4 spring-animated expansion progress in <c>[0, 1]</c>.
    /// </summary>
    public double ExpandProgress => _expandSpring.Value;

    public void Toggle()
    {
        if (!IsEnabled) return;
        IsExpanded = !_isExpanded;
    }

    /// <summary>
    /// Immediately snaps the spring animation to match <see cref="IsExpanded"/> without interpolation.
    /// </summary>
    public void SnapAnimation()
    {
        _expandSpring.SnapTo(_isExpanded ? 1.0 : 0.0);
        InvalidateMeasure();
        InvalidateVisual();
    }

    private float ComputeHeaderHeight() =>
        string.IsNullOrWhiteSpace(_subtitle) ? HeaderHeightSingleLine : HeaderHeightWithSubtitle;

    private MacRect GetHeaderRect() =>
        new(Bounds.X, Bounds.Y, Bounds.Width, Math.Min(Bounds.Height, ComputeHeaderHeight()));

    protected override MacElement? HitTestCore(MacPoint localPoint)
    {
        if (!IsVisible || !IsHitTestVisible || Bounds.IsEmpty || !Bounds.Contains(localPoint))
            return null;

        MacRect headerRect = GetHeaderRect();
        if (headerRect.Contains(localPoint))
            return this;

        if (_content != null && _content.IsVisible && ExpandProgress > 0.02)
        {
            MacRect bodyClip = new(
                Bounds.X,
                Bounds.Y + headerRect.Height,
                Bounds.Width,
                Math.Max(0f, Bounds.Height - headerRect.Height));

            if (bodyClip.Contains(localPoint))
            {
                MacElement? hit = _content.HitTest(localPoint);
                if (hit != null)
                    return hit;
            }
        }

        return this;
    }

    public override void OnPointerMoved(MacPointerEventArgs e)
    {
        bool overHeader = GetHeaderRect().Contains(e.Position);
        Cursor = overHeader && IsEnabled ? MacCursorType.Hand : MacCursorType.Arrow;
        if (_headerHovered != overHeader)
        {
            _headerHovered = overHeader;
            InvalidateVisual();
        }
    }

    public override void OnPointerExited(MacPointerEventArgs e)
    {
        Cursor = MacCursorType.Arrow;
        if (_headerHovered)
        {
            _headerHovered = false;
            InvalidateVisual();
        }
    }

    public override void OnPointerPressed(MacPointerEventArgs e)
    {
        if (e.Button != MacPointerButton.Left || !IsEnabled)
            return;

        if (GetHeaderRect().Contains(e.Position))
        {
            _headerPressed = true;
            e.Handled = true;
            InvalidateVisual();
        }
    }

    public override void OnPointerReleased(MacPointerEventArgs e)
    {
        if (!_headerPressed)
            return;

        _headerPressed = false;
        e.Handled = true;
        InvalidateVisual();

        if (IsEnabled && GetHeaderRect().Contains(e.Position))
        {
            Toggle();
        }
    }

    public override void OnKeyDown(MacKeyEventArgs e)
    {
        if (!IsEnabled) return;

        switch (e.Key)
        {
            case MacKey.Space:
            case MacKey.Enter:
                e.Handled = true;
                Toggle();
                break;

            case MacKey.Right:
                if (!_isExpanded)
                {
                    e.Handled = true;
                    IsExpanded = true;
                }
                break;

            case MacKey.Left:
                if (_isExpanded)
                {
                    e.Handled = true;
                    IsExpanded = false;
                }
                break;
        }
    }

    public override bool HasActiveAnimation => !_expandSpring.IsSettled || base.HasActiveAnimation;

    public override void OnAnimationTick(double deltaTime)
    {
        if (!_expandSpring.IsSettled)
        {
            _expandSpring.Step(deltaTime);
            InvalidateMeasure();
            InvalidateVisual();
        }
    }

    protected override MacSize MeasureOverride(MacSize availableSize)
    {
        MacTheme theme = EffectiveTheme;
        float headerH = ComputeHeaderHeight();

        MacTextStyle titleStyle = theme.Typography.Headline with { FontSize = 13.5f, Weight = MacFontWeight.SemiBold };
        float headerTextW = MacTextMetrics.MeasureSingleLineWidth(_header, titleStyle);
        if (!string.IsNullOrWhiteSpace(_subtitle))
        {
            MacTextStyle subStyle = theme.Typography.Subheadline with { FontSize = 11.5f };
            float subW = MacTextMetrics.MeasureSingleLineWidth(_subtitle!, subStyle);
            if (subW > headerTextW)
                headerTextW = subW;
        }

        float minHeaderW = (HeaderHorizontalPadding * 2f) + ChevronBoxSize + ChevronGap + headerTextW;
        float contentW = 0f;
        float fullBodyH = 0f;

        if (_content != null && _content.IsVisible)
        {
            MacSize innerAvail = new MacSize(
                float.IsInfinity(availableSize.Width) ? float.PositiveInfinity : Math.Max(0f, availableSize.Width - Padding.Horizontal),
                float.PositiveInfinity);

            MacSize measured = _content.Measure(innerAvail);
            contentW = measured.Width + Padding.Horizontal;
            fullBodyH = measured.Height + Padding.Vertical;
        }

        _fullContentHeight = fullBodyH;

        float progress = (float)MathHelper.Clamp(_expandSpring.Value, 0.0, 1.0);
        float animatedBodyH = fullBodyH * progress;
        float desiredW = Math.Max(minHeaderW, contentW);
        if (!float.IsInfinity(availableSize.Width) && availableSize.Width > desiredW)
        {
            desiredW = availableSize.Width;
        }

        return new MacSize(desiredW, headerH + animatedBodyH);
    }

    protected override void ArrangeOverride(MacRect bounds)
    {
        if (_content == null || !_content.IsVisible)
            return;

        float headerH = ComputeHeaderHeight();
        float innerW = Math.Max(0f, bounds.Width - Padding.Horizontal);
        float naturalContentH = Math.Max(0f, _fullContentHeight - Padding.Vertical);
        if (naturalContentH <= 0.001f)
        {
            naturalContentH = _content.Measure(new MacSize(innerW, float.PositiveInfinity)).Height;
        }

        _content.Arrange(new MacRect(
            bounds.X + Padding.Left,
            bounds.Y + headerH + Padding.Top,
            innerW,
            naturalContentH));
    }

    protected override void OnRender(IMacCanvas canvas)
    {
        if (Bounds.IsEmpty)
            return;

        MacTheme theme = EffectiveTheme;
        float radius = theme.IsLiquidGlass ? 14f : 10f;
        MacCornerRadius corner = new(radius);
        float progress = (float)MathHelper.Clamp(_expandSpring.Value, 0.0, 1.0);

        // Focus ring halo
        if (IsFocused && IsEnabled)
        {
            canvas.DrawRoundRect(
                Bounds.Inflate(2f, 2f),
                new MacCornerRadius(radius + 2f),
                fill: null,
                stroke: ApplyElementOpacity(theme.FocusRingColor),
                strokeWidth: 2.5f,
                squircle: true);
        }

        // Card / Liquid Glass shell
        canvas.DrawShadow(Bounds, corner, theme.CardShadow, squircle: true);

        if (theme.IsLiquidGlass)
        {
            canvas.DrawBackdropBlur(Bounds, corner, theme.CardGlass, squircle: true);
            canvas.DrawRoundRect(
                Bounds,
                corner,
                fill: null,
                stroke: ApplyElementOpacity(theme.IsDark ? MacColor.FromRgba(255, 255, 255, 0.16) : theme.BorderLow),
                strokeWidth: 1f,
                squircle: true);

            if (theme.CardGlass.TopSpecularHighlight.HasValue)
            {
                float inset = Math.Min(radius, Bounds.Width * 0.22f);
                canvas.DrawLine(
                    new MacPoint(Bounds.Left + inset, Bounds.Top + 0.8f),
                    new MacPoint(Bounds.Right - inset, Bounds.Top + 0.8f),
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
        }

        // Interactive header row highlight
        MacRect headerRect = GetHeaderRect();
        if ((_headerHovered || _headerPressed) && IsEnabled)
        {
            MacColor tint = _headerPressed
                ? (theme.IsDark ? MacColor.FromRgba(255, 255, 255, 0.09) : MacColor.FromRgba(0, 0, 0, 0.06))
                : (theme.IsDark ? MacColor.FromRgba(255, 255, 255, 0.05) : MacColor.FromRgba(0, 0, 0, 0.032));

            float bottomCorner = progress > 0.05f ? 0f : radius;
            MacCornerRadius headerCorners = new(radius, radius, bottomCorner, bottomCorner);
            canvas.DrawRoundRect(
                headerRect.Deflate(1f),
                headerCorners,
                new MacSolidBrush(ApplyElementOpacity(tint)),
                squircle: true);
        }

        // Rotating SF-style disclosure chevron (0 deg right -> 90 deg down)
        float chevronX = headerRect.X + HeaderHorizontalPadding;
        float chevronY = headerRect.CenterY - (ChevronBoxSize * 0.5f);
        MacRect chevronRect = new(chevronX, chevronY, ChevronBoxSize, ChevronBoxSize);
        float rotationDegrees = (float)(MathHelper.Clamp(_expandSpring.Value, -0.05, 1.05) * 90.0);

        MacColor chevronColor = ApplyElementOpacity(
            _headerHovered && IsEnabled ? theme.LabelColor : theme.SecondaryLabelColor);

        canvas.Save();
        try
        {
            canvas.Rotate(rotationDegrees, chevronRect.CenterX, chevronRect.CenterY);
            MacGlyphPaths.DrawGlyph(canvas, MacIconGlyph.ChevronRight, chevronRect, chevronColor, strokeWidth: 1.75f);
        }
        finally
        {
            canvas.Restore();
        }

        // Header title & optional subtitle
        float textX = chevronRect.Right + ChevronGap;
        float textW = Math.Max(0f, headerRect.Right - textX - HeaderHorizontalPadding);

        if (string.IsNullOrWhiteSpace(_subtitle))
        {
            MacTextStyle titleStyle = theme.Typography.GetStyle(
                MacTypographyRole.Headline,
                ApplyElementOpacity(theme.LabelColor),
                MacTextAlignment.Start) with
            {
                FontSize = 13.5f,
                Weight = MacFontWeight.SemiBold,
                VerticalAlignment = MacVerticalAlignment.Center
            };
            canvas.DrawText(_header, new MacRect(textX, headerRect.Y, textW, headerRect.Height), titleStyle);
        }
        else
        {
            MacTextStyle titleStyle = theme.Typography.GetStyle(
                MacTypographyRole.Headline,
                ApplyElementOpacity(theme.LabelColor),
                MacTextAlignment.Start) with
            {
                FontSize = 13.5f,
                Weight = MacFontWeight.SemiBold,
                VerticalAlignment = MacVerticalAlignment.Top
            };
            MacTextStyle subStyle = theme.Typography.GetStyle(
                MacTypographyRole.Subheadline,
                ApplyElementOpacity(theme.SecondaryLabelColor),
                MacTextAlignment.Start) with
            {
                FontSize = 11.5f,
                VerticalAlignment = MacVerticalAlignment.Top
            };

            float topOffset = headerRect.Y + 8f;
            canvas.DrawText(_header, new MacRect(textX, topOffset, textW, 18f), titleStyle);
            canvas.DrawText(_subtitle!, new MacRect(textX, topOffset + 19f, textW, 16f), subStyle);
        }

        // Hairline separator fading in cleanly beneath the header as body opens
        if (progress > 0.03f)
        {
            MacColor sepColor = ApplyElementOpacity(theme.SeparatorColor.MultiplyOpacity(progress));
            canvas.DrawLine(
                new MacPoint(Bounds.Left + 1f, headerRect.Bottom),
                new MacPoint(Bounds.Right - 1f, headerRect.Bottom),
                sepColor,
                1f,
                roundCap: false);
        }
    }

    protected override void RenderChildren(IMacCanvas canvas)
    {
        if (_content == null || !_content.IsVisible)
            return;

        float progress = (float)MathHelper.Clamp(_expandSpring.Value, 0.0, 1.0);
        if (progress <= 0.002f)
            return;

        float headerH = ComputeHeaderHeight();
        MacRect bodyClip = new(
            Bounds.X,
            Bounds.Y + headerH,
            Bounds.Width,
            Math.Max(0f, Bounds.Height - headerH));

        if (bodyClip.IsEmpty)
            return;

        canvas.Save();
        try
        {
            canvas.ClipRect(bodyClip);
            _content.Render(canvas);
        }
        finally
        {
            canvas.Restore();
        }
    }

    public override MacAccessibilityRole GetAccessibilityRole() => MacAccessibilityRole.Group;

    public override string GetAccessibilityName()
    {
        if (!string.IsNullOrWhiteSpace(AccessibilityName))
            return AccessibilityName!;
        if (!string.IsNullOrWhiteSpace(_header))
            return _header;
        if (!string.IsNullOrWhiteSpace(_subtitle))
            return _subtitle!;
        if (!string.IsNullOrWhiteSpace(Name))
            return Name!;
        return "Expander";
    }

    public override string? GetAccessibilityValue() => _isExpanded ? "Expanded" : "Collapsed";

    public override bool? GetAccessibilityExpandedState() => _isExpanded;
}
