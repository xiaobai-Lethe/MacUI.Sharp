using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Compatibility;
using MacUI.Sharp.Core;
using MacUI.Sharp.Overlay;
using MacUI.Sharp.Primitives;
using MacUI.Sharp.Theme;

namespace MacUI.Sharp.Controls;

/// <summary>
/// Authentic Apple macOS <c>NSPopover</c> frosted glass bubble featuring a crisp directional beak/pointer arrow
/// aimed at its anchor element, optional header title and subtitle, Squircle geometry, elevation shadow,
/// and automatic viewport-aware edge flipping via <see cref="MacPopupLayer"/>.
/// </summary>
public class MacPopover : MacElement
{
    private enum BeakEdge
    {
        None = 0,
        Top = 1,
        Bottom = 2,
        Left = 3,
        Right = 4
    }

    private string? _title;
    private string? _subtitle;
    private MacElement? _content;
    private MacRect _anchor = MacRect.Empty;
    private MacPopupPlacement _placement = MacPopupPlacement.BottomCenter;
    private bool _showArrow = true;
    private float _arrowSize = 10f;
    private float _offset = 4f;
    private bool _lightDismiss = true;
    private bool _closeOnEscape = true;
    private float? _cornerRadius;

    private MacPopupLayer? _hostLayer;
    private MacPopupEntry? _activeEntry;
    private bool _isOpen;

    /// <summary>
    /// Raised immediately after this popover opens.
    /// </summary>
    public event Action? Opened;

    /// <summary>
    /// Raised immediately after this popover closes.
    /// </summary>
    public event Action? Closed;

    public MacPopover(string? title = null, MacElement? content = null)
    {
        _title = title;
        Padding = new MacThickness(14f, 12f);
        MinWidth = 140f;
        MinHeight = 48f;
        if (content != null)
        {
            Content = content;
        }
    }

    /// <summary>
    /// Optional header title rendered at the top of the popover bubble.
    /// </summary>
    public string? Title
    {
        get => _title;
        set
        {
            if (string.Equals(_title, value, StringComparison.Ordinal))
                return;

            _title = value;
            InvalidateMeasure();
            InvalidateVisual();
            _hostLayer?.RepositionAll();
        }
    }

    /// <summary>
    /// Optional secondary subtitle displayed beneath <see cref="Title"/>.
    /// </summary>
    public string? Subtitle
    {
        get => _subtitle;
        set
        {
            if (string.Equals(_subtitle, value, StringComparison.Ordinal))
                return;

            _subtitle = value;
            InvalidateMeasure();
            InvalidateVisual();
            _hostLayer?.RepositionAll();
        }
    }

    /// <summary>
    /// Body content element hosted inside the popover bubble.
    /// </summary>
    public MacElement? Content
    {
        get => _content;
        set
        {
            if (ReferenceEquals(_content, value))
                return;

            if (_content != null)
                RemoveChild(_content);

            _content = value;
            if (_content != null)
                AddChild(_content);

            InvalidateMeasure();
            InvalidateVisual();
            _hostLayer?.RepositionAll();
        }
    }

    /// <summary>
    /// Anchor rectangle in window DIP coordinates that the popover beak points toward.
    /// </summary>
    public MacRect Anchor
    {
        get => _anchor;
        set
        {
            if (_anchor == value)
                return;

            _anchor = value;
            if (_activeEntry != null)
            {
                _activeEntry.Anchor = value;
                _hostLayer?.RepositionAll();
            }
            InvalidateVisual();
        }
    }

    /// <summary>
    /// Preferred placement relative to <see cref="Anchor"/>. Defaults to <see cref="MacPopupPlacement.BottomCenter"/>.
    /// </summary>
    public MacPopupPlacement Placement
    {
        get => _placement;
        set
        {
            if (_placement == value)
                return;

            _placement = value;
            if (_activeEntry != null)
            {
                _activeEntry.Placement = value;
                _hostLayer?.RepositionAll();
            }
            InvalidateMeasure();
            InvalidateVisual();
        }
    }

    /// <summary>
    /// Controls whether the directional macOS popover beak/arrow is rendered. Defaults to <see langword="true"/>.
    /// </summary>
    public bool ShowArrow
    {
        get => _showArrow;
        set
        {
            if (_showArrow == value)
                return;

            _showArrow = value;
            InvalidateMeasure();
            InvalidateVisual();
            _hostLayer?.RepositionAll();
        }
    }

    /// <summary>
    /// Protrusion length of the directional beak in DIP. Defaults to 10 DIP.
    /// </summary>
    public float ArrowSize
    {
        get => _arrowSize;
        set
        {
            float clamped = MathHelper.Clamp(value, 5f, 20f);
            if (MathHelper.Approximately(_arrowSize, clamped))
                return;

            _arrowSize = clamped;
            InvalidateMeasure();
            InvalidateVisual();
            _hostLayer?.RepositionAll();
        }
    }

    /// <summary>
    /// Gap in DIP between the anchor edge and the tip of the popover beak.
    /// </summary>
    public float Offset
    {
        get => _offset;
        set
        {
            if (Math.Abs(_offset - value) < 0.001f)
                return;

            _offset = value;
            if (_activeEntry != null)
            {
                _activeEntry.Offset = value;
                _hostLayer?.RepositionAll();
            }
        }
    }

    /// <summary>
    /// When <see langword="true"/>, clicking outside the popover automatically closes it.
    /// </summary>
    public bool LightDismiss
    {
        get => _lightDismiss;
        set
        {
            _lightDismiss = value;
            if (_activeEntry != null)
                _activeEntry.LightDismiss = value;
        }
    }

    /// <summary>
    /// When <see langword="true"/>, pressing Escape closes this popover when topmost.
    /// </summary>
    public bool CloseOnEscape
    {
        get => _closeOnEscape;
        set
        {
            _closeOnEscape = value;
            if (_activeEntry != null)
                _activeEntry.CloseOnEscape = value;
        }
    }

    /// <summary>
    /// Optional explicit Squircle corner radius for the popover bubble.
    /// </summary>
    public float? CornerRadius
    {
        get => _cornerRadius;
        set
        {
            if (_cornerRadius == value)
                return;

            _cornerRadius = value;
            InvalidateVisual();
        }
    }

    /// <summary>
    /// Indicates whether this popover is currently open in a <see cref="MacPopupLayer"/>.
    /// </summary>
    public bool IsOpen => _isOpen;

    /// <summary>
    /// Actual placement resolved after automatic viewport flipping.
    /// </summary>
    public MacPopupPlacement ResolvedPlacement => _activeEntry?.ResolvedPlacement ?? _placement;

    /// <summary>
    /// Opens this popover inside <paramref name="layer"/> pointing at <paramref name="anchor"/>.
    /// </summary>
    public void Open(MacPopupLayer layer, MacRect anchor)
    {
        if (layer == null)
            throw new ArgumentNullException(nameof(layer));

        if (_isOpen)
            Close();

        _anchor = anchor;
        _hostLayer = layer;
        _isOpen = true;

        _activeEntry = layer.Open(
            this,
            anchor,
            _placement,
            _offset,
            _lightDismiss,
            _closeOnEscape,
            HandleEntryClosed);

        InvalidateMeasure();
        InvalidateVisual();
        Opened?.Invoke();
    }

    /// <summary>
    /// Resolves the hosting <see cref="MacPopupLayer"/> via <see cref="MacWindowRoot.FindFor(MacElement?)"/>
    /// and opens this popover pointing at <paramref name="ownerAnchor"/>.
    /// </summary>
    public bool Open(MacElement ownerAnchor)
    {
        if (ownerAnchor == null)
            throw new ArgumentNullException(nameof(ownerAnchor));

        MacPopupLayer? layer = MacWindowRoot.FindFor(ownerAnchor)?.PopupLayer;
        if (layer == null)
            return false;

        Open(layer, ownerAnchor.Bounds);
        return true;
    }

    /// <summary>
    /// Closes this popover if currently open.
    /// </summary>
    public void Close()
    {
        if (!_isOpen)
            return;

        MacPopupLayer? layer = _hostLayer;
        MacPopupEntry? entry = _activeEntry;

        if (layer != null && entry != null && layer.Close(entry))
            return;

        HandleEntryClosed();
    }

    private void HandleEntryClosed()
    {
        if (!_isOpen && _activeEntry == null && _hostLayer == null)
            return;

        _isOpen = false;
        _activeEntry = null;
        _hostLayer = null;
        InvalidateVisual();
        Closed?.Invoke();
    }

    public override void OnKeyDown(MacKeyEventArgs e)
    {
        if (e == null || e.Handled || !IsEnabled)
            return;

        if (_closeOnEscape && _isOpen && e.Key == MacKey.Escape)
        {
            Close();
            e.Handled = true;
        }
    }

    private static BeakEdge ResolveBeakEdge(MacPopupPlacement placement)
    {
        switch (placement)
        {
            case MacPopupPlacement.BottomStart:
            case MacPopupPlacement.BottomCenter:
            case MacPopupPlacement.BottomEnd:
                return BeakEdge.Top;

            case MacPopupPlacement.TopStart:
            case MacPopupPlacement.TopCenter:
            case MacPopupPlacement.TopEnd:
                return BeakEdge.Bottom;

            case MacPopupPlacement.RightStart:
                return BeakEdge.Left;

            case MacPopupPlacement.LeftStart:
                return BeakEdge.Right;

            default:
                return BeakEdge.None;
        }
    }

    private MacRect GetBubbleRect(MacRect totalBounds, out BeakEdge edge)
    {
        edge = _showArrow ? ResolveBeakEdge(ResolvedPlacement) : BeakEdge.None;
        if (edge == BeakEdge.None)
            return totalBounds;

        float depth = _arrowSize;
        switch (edge)
        {
            case BeakEdge.Top:
                return new MacRect(totalBounds.X, totalBounds.Y + depth, totalBounds.Width, Math.Max(0f, totalBounds.Height - depth));

            case BeakEdge.Bottom:
                return new MacRect(totalBounds.X, totalBounds.Y, totalBounds.Width, Math.Max(0f, totalBounds.Height - depth));

            case BeakEdge.Left:
                return new MacRect(totalBounds.X + depth, totalBounds.Y, Math.Max(0f, totalBounds.Width - depth), totalBounds.Height);

            case BeakEdge.Right:
                return new MacRect(totalBounds.X, totalBounds.Y, Math.Max(0f, totalBounds.Width - depth), totalBounds.Height);

            default:
                return totalBounds;
        }
    }

    private float ComputeHeaderHeight(bool hasContent)
    {
        bool hasTitle = !string.IsNullOrWhiteSpace(_title);
        bool hasSub = !string.IsNullOrWhiteSpace(_subtitle);
        if (!hasTitle && !hasSub)
            return 0f;

        float h = 0f;
        if (hasTitle) h += 20f;
        if (hasSub) h += 16f;
        if (hasTitle && hasSub) h += 2f;
        if (hasContent) h += 12f;
        return h;
    }

    protected override MacSize MeasureOverride(MacSize availableSize)
    {
        BeakEdge edge = _showArrow ? ResolveBeakEdge(ResolvedPlacement) : BeakEdge.None;
        float extraW = (edge == BeakEdge.Left || edge == BeakEdge.Right) ? _arrowSize : 0f;
        float extraH = (edge == BeakEdge.Top || edge == BeakEdge.Bottom) ? _arrowSize : 0f;

        MacSize bubbleAvail = new(
            float.IsInfinity(availableSize.Width) ? float.PositiveInfinity : Math.Max(0f, availableSize.Width - extraW),
            float.IsInfinity(availableSize.Height) ? float.PositiveInfinity : Math.Max(0f, availableSize.Height - extraH));

        MacSize innerAvail = bubbleAvail.Deflate(Padding);

        bool hasContent = _content != null && _content.IsVisible;
        float headerH = ComputeHeaderHeight(hasContent);

        MacTheme theme = EffectiveTheme;
        float headerW = 0f;
        if (!string.IsNullOrWhiteSpace(_title))
        {
            MacTextStyle titleStyle = theme.Typography.Headline with { FontSize = 13.5f, Weight = MacFontWeight.SemiBold };
            headerW = Math.Max(headerW, MacTextMetrics.MeasureSingleLineWidth(_title!, titleStyle));
        }
        if (!string.IsNullOrWhiteSpace(_subtitle))
        {
            MacTextStyle subStyle = theme.Typography.Subheadline with { FontSize = 11.5f };
            headerW = Math.Max(headerW, MacTextMetrics.MeasureSingleLineWidth(_subtitle!, subStyle));
        }

        float contentW = 0f;
        float contentH = 0f;
        if (hasContent)
        {
            float remH = float.IsInfinity(innerAvail.Height) ? float.PositiveInfinity : Math.Max(0f, innerAvail.Height - headerH);
            MacSize measured = _content!.Measure(new MacSize(innerAvail.Width, remH));
            contentW = measured.Width;
            contentH = measured.Height;
        }

        float bubbleW = Math.Max(headerW, contentW) + Padding.Horizontal;
        float bubbleH = headerH + contentH + Padding.Vertical;
        return new MacSize(bubbleW + extraW, bubbleH + extraH);
    }

    protected override void ArrangeOverride(MacRect bounds)
    {
        MacRect bubble = GetBubbleRect(bounds, out _);
        MacRect inner = bubble.Deflate(Padding);
        bool hasContent = _content != null && _content.IsVisible;
        float headerH = ComputeHeaderHeight(hasContent);

        if (hasContent)
        {
            _content!.Arrange(new MacRect(
                inner.X,
                inner.Y + headerH,
                inner.Width,
                Math.Max(0f, inner.Height - headerH)));
        }
    }

    protected override void OnRender(IMacCanvas canvas)
    {
        if (Bounds.IsEmpty)
            return;

        MacTheme theme = EffectiveTheme;
        MacRect bubble = GetBubbleRect(Bounds, out BeakEdge edge);
        if (bubble.IsEmpty)
            return;

        float radius = _cornerRadius ?? (theme.IsLiquidGlass ? 15f : 11f);
        radius = Math.Min(radius, Math.Min(bubble.Width, bubble.Height) * 0.45f);
        MacCornerRadius corner = new(radius);
        MacBackdropBlurStyle glass = theme.OverlayGlass;
        MacColor borderColor = ApplyElementOpacity(glass.SpecularBorderColor);
        float borderWidth = glass.BorderThickness;

        // 1. Popover elevation shadow
        canvas.DrawShadow(bubble, corner, theme.PopupShadow, squircle: true);

        // 2. Frosted vibrancy / Liquid Glass surface
        canvas.DrawBackdropBlur(bubble, corner, glass, squircle: true);

        // 3. Outer subtle contrast ring in Dark mode
        if (theme.IsDark)
        {
            canvas.DrawRoundRect(
                bubble.Inflate(0.5f, 0.5f),
                new MacCornerRadius(radius + 0.5f),
                fill: null,
                stroke: ApplyElementOpacity(MacColor.FromRgba(0, 0, 0, 0.44)),
                strokeWidth: 0.75f,
                squircle: true);
        }

        // 4. Bubble perimeter border
        canvas.DrawRoundRect(
            bubble,
            corner,
            fill: null,
            stroke: borderColor,
            strokeWidth: borderWidth,
            squircle: true);

        // 5. Directional NSPopover beak/pointer arrow (drawn seamlessly over border seam)
        float beakGapStart = 0f;
        float beakGapEnd = 0f;
        bool hasTopBeak = false;

        if (edge != BeakEdge.None)
        {
            DrawBeak(canvas, bubble, edge, radius, theme, glass, borderColor, borderWidth, out beakGapStart, out beakGapEnd);
            hasTopBeak = edge == BeakEdge.Top;
        }

        // 6. Refractive top specular rim highlight (splits cleanly around top beak if present)
        if (glass.TopSpecularHighlight.HasValue && bubble.Width > radius * 2f)
        {
            MacColor topRim = ApplyElementOpacity(glass.TopSpecularHighlight.Value);
            float rimLeft = bubble.Left + Math.Min(radius, bubble.Width * 0.25f);
            float rimRight = bubble.Right - Math.Min(radius, bubble.Width * 0.25f);
            float rimY = bubble.Top + 0.85f;

            if (hasTopBeak)
            {
                if (beakGapStart - rimLeft > 4f)
                {
                    canvas.DrawLine(new MacPoint(rimLeft, rimY), new MacPoint(beakGapStart - 1f, rimY), topRim, 1.05f, roundCap: true);
                }
                if (rimRight - beakGapEnd > 4f)
                {
                    canvas.DrawLine(new MacPoint(beakGapEnd + 1f, rimY), new MacPoint(rimRight, rimY), topRim, 1.05f, roundCap: true);
                }
            }
            else if (rimRight > rimLeft)
            {
                canvas.DrawLine(new MacPoint(rimLeft, rimY), new MacPoint(rimRight, rimY), topRim, 1.05f, roundCap: true);
            }
        }

        // 7. Optional header (Title + Subtitle + subtle divider)
        RenderHeader(canvas, bubble, theme);
    }

    private void DrawBeak(
        IMacCanvas canvas,
        MacRect bubble,
        BeakEdge edge,
        float cornerRadius,
        MacTheme theme,
        MacBackdropBlurStyle glass,
        MacColor borderColor,
        float borderWidth,
        out float gapStart,
        out float gapEnd)
    {
        float depth = _arrowSize;
        float halfBase = depth * 1.05f;
        float apexCurve = Math.Min(2.4f, depth * 0.25f);
        float baseOverlap = 1.6f;

        // Slightly boosted glass tint so beak blends cleanly with backdrop blur while masking the bubble edge underneath
        MacColor beakBase = MacColor.AlphaBlend(
            glass.TintColor,
            theme.IsDark ? MacColor.FromRgba(28, 30, 36, 0.85) : MacColor.FromRgba(246, 248, 250, 0.85));
        MacBrush beakFill = new MacSolidBrush(ApplyElementOpacity(beakBase));

        var fillPath = new MacVectorPath();
        var strokePath = new MacVectorPath();

        if (edge == BeakEdge.Top || edge == BeakEdge.Bottom)
        {
            float minCenter = bubble.Left + cornerRadius + halfBase;
            float maxCenter = bubble.Right - cornerRadius - halfBase;
            float desiredX = ResolveHorizontalBeakCenter(bubble, cornerRadius, halfBase);
            float cx = minCenter <= maxCenter
                ? MathHelper.Clamp(desiredX, minCenter, maxCenter)
                : bubble.CenterX;

            gapStart = cx - halfBase;
            gapEnd = cx + halfBase;

            if (edge == BeakEdge.Top)
            {
                float baseY = bubble.Top;
                float tipY = bubble.Top - depth;

                fillPath.MoveTo(cx - halfBase, baseY + baseOverlap);
                fillPath.LineTo(cx - halfBase, baseY);
                fillPath.LineTo(cx - apexCurve, tipY + apexCurve);
                fillPath.QuadTo(cx, tipY, cx + apexCurve, tipY + apexCurve);
                fillPath.LineTo(cx + halfBase, baseY);
                fillPath.LineTo(cx + halfBase, baseY + baseOverlap);
                fillPath.Close();

                strokePath.MoveTo(cx - halfBase, baseY);
                strokePath.LineTo(cx - apexCurve, tipY + apexCurve);
                strokePath.QuadTo(cx, tipY, cx + apexCurve, tipY + apexCurve);
                strokePath.LineTo(cx + halfBase, baseY);
            }
            else
            {
                float baseY = bubble.Bottom;
                float tipY = bubble.Bottom + depth;

                fillPath.MoveTo(cx - halfBase, baseY - baseOverlap);
                fillPath.LineTo(cx - halfBase, baseY);
                fillPath.LineTo(cx - apexCurve, tipY - apexCurve);
                fillPath.QuadTo(cx, tipY, cx + apexCurve, tipY - apexCurve);
                fillPath.LineTo(cx + halfBase, baseY);
                fillPath.LineTo(cx + halfBase, baseY - baseOverlap);
                fillPath.Close();

                strokePath.MoveTo(cx - halfBase, baseY);
                strokePath.LineTo(cx - apexCurve, tipY - apexCurve);
                strokePath.QuadTo(cx, tipY, cx + apexCurve, tipY - apexCurve);
                strokePath.LineTo(cx + halfBase, baseY);
            }
        }
        else
        {
            float minCenter = bubble.Top + cornerRadius + halfBase;
            float maxCenter = bubble.Bottom - cornerRadius - halfBase;
            float desiredY = !_anchor.IsEmpty ? _anchor.CenterY : bubble.CenterY;
            float cy = minCenter <= maxCenter
                ? MathHelper.Clamp(desiredY, minCenter, maxCenter)
                : bubble.CenterY;

            gapStart = cy - halfBase;
            gapEnd = cy + halfBase;

            if (edge == BeakEdge.Left)
            {
                float baseX = bubble.Left;
                float tipX = bubble.Left - depth;

                fillPath.MoveTo(baseX + baseOverlap, cy - halfBase);
                fillPath.LineTo(baseX, cy - halfBase);
                fillPath.LineTo(tipX + apexCurve, cy - apexCurve);
                fillPath.QuadTo(tipX, cy, tipX + apexCurve, cy + apexCurve);
                fillPath.LineTo(baseX, cy + halfBase);
                fillPath.LineTo(baseX + baseOverlap, cy + halfBase);
                fillPath.Close();

                strokePath.MoveTo(baseX, cy - halfBase);
                strokePath.LineTo(tipX + apexCurve, cy - apexCurve);
                strokePath.QuadTo(tipX, cy, tipX + apexCurve, cy + apexCurve);
                strokePath.LineTo(baseX, cy + halfBase);
            }
            else
            {
                float baseX = bubble.Right;
                float tipX = bubble.Right + depth;

                fillPath.MoveTo(baseX - baseOverlap, cy - halfBase);
                fillPath.LineTo(baseX, cy - halfBase);
                fillPath.LineTo(tipX - apexCurve, cy - apexCurve);
                fillPath.QuadTo(tipX, cy, tipX - apexCurve, cy + apexCurve);
                fillPath.LineTo(baseX, cy + halfBase);
                fillPath.LineTo(baseX - baseOverlap, cy + halfBase);
                fillPath.Close();

                strokePath.MoveTo(baseX, cy - halfBase);
                strokePath.LineTo(tipX - apexCurve, cy - apexCurve);
                strokePath.QuadTo(tipX, cy, tipX - apexCurve, cy + apexCurve);
                strokePath.LineTo(baseX, cy + halfBase);
            }
        }

        canvas.DrawPath(fillPath, fill: beakFill, stroke: null);
        canvas.DrawPath(strokePath, fill: null, stroke: borderColor, strokeWidth: borderWidth, roundCap: true);
    }

    private float ResolveHorizontalBeakCenter(MacRect bubble, float cornerRadius, float halfBase)
    {
        if (!_anchor.IsEmpty)
            return _anchor.CenterX;

        switch (ResolvedPlacement)
        {
            case MacPopupPlacement.BottomStart:
            case MacPopupPlacement.TopStart:
                return bubble.Left + cornerRadius + halfBase + 8f;

            case MacPopupPlacement.BottomEnd:
            case MacPopupPlacement.TopEnd:
                return bubble.Right - cornerRadius - halfBase - 8f;

            default:
                return bubble.CenterX;
        }
    }

    private void RenderHeader(IMacCanvas canvas, MacRect bubble, MacTheme theme)
    {
        bool hasTitle = !string.IsNullOrWhiteSpace(_title);
        bool hasSub = !string.IsNullOrWhiteSpace(_subtitle);
        if (!hasTitle && !hasSub)
            return;

        MacRect inner = bubble.Deflate(Padding);
        float y = inner.Y;

        if (hasTitle)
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
            canvas.DrawText(_title!, new MacRect(inner.X, y, inner.Width, 20f), titleStyle);
            y += 20f;
        }

        if (hasSub)
        {
            if (hasTitle) y += 2f;
            MacTextStyle subStyle = theme.Typography.GetStyle(
                MacTypographyRole.Subheadline,
                ApplyElementOpacity(theme.SecondaryLabelColor),
                MacTextAlignment.Start) with
            {
                FontSize = 11.5f,
                VerticalAlignment = MacVerticalAlignment.Top
            };
            canvas.DrawText(_subtitle!, new MacRect(inner.X, y, inner.Width, 16f), subStyle);
            y += 16f;
        }

        if (_content != null && _content.IsVisible)
        {
            float sepY = y + 5.5f;
            canvas.DrawLine(
                new MacPoint(bubble.Left + 1f, sepY),
                new MacPoint(bubble.Right - 1f, sepY),
                ApplyElementOpacity(theme.SeparatorColor),
                1f,
                roundCap: false);
        }
    }

    public override MacAccessibilityRole GetAccessibilityRole() => MacAccessibilityRole.Dialog;

    public override string GetAccessibilityName()
    {
        if (!string.IsNullOrWhiteSpace(AccessibilityName))
            return AccessibilityName!;
        if (!string.IsNullOrWhiteSpace(_title))
            return _title!;
        if (!string.IsNullOrWhiteSpace(Name))
            return Name!;
        return "Popover";
    }

    public override string? GetAccessibilityValue() =>
        !string.IsNullOrWhiteSpace(_subtitle) ? _subtitle : (_isOpen ? "Open" : "Closed");

    public override bool? GetAccessibilityExpandedState() => _isOpen;
}
