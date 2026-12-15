using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Animation;
using MacUI.Sharp.Compatibility;
using MacUI.Sharp.Core;
using MacUI.Sharp.Facades;
using MacUI.Sharp.Layout;
using MacUI.Sharp.Primitives;
using MacUI.Sharp.Theme;

namespace MacUI.Sharp.Controls;

/// <summary>
/// Edge placement options for <see cref="MacDrawer"/>.
/// </summary>
public enum MacDrawerPlacement
{
    Right = 0,
    Left = 1,
    Top = 2,
    Bottom = 3
}

/// <summary>
/// Authentic Apple macOS sliding frosted glass drawer panel supporting all four viewport edges,
/// spring-driven entrance/exit motion (<see cref="MacSprings.Smooth"/>), translucent modal scrim,
/// header with title/subtitle/close button and hairline divider, scrollable content area, optional footer,
/// backdrop click dismissal, and Escape key dismissal.
/// </summary>
public class MacDrawer : MacElement
{
    private const float HeaderPaddingH = 20f;
    private const float HeaderTopPad = 16f;
    private const float HeaderBottomPad = 14f;
    private const float CloseButtonSize = 26f;
    private const float FooterPaddingH = 20f;
    private const float FooterPaddingV = 14f;

    private readonly MacScrollViewer _scrollViewer;

    private string? _title;
    private string? _subtitle;
    private MacElement? _footer;
    private MacDrawerPlacement _placement = MacDrawerPlacement.Right;
    private float _drawerSize = 360f;
    private bool _isOpen;
    private bool _showBackdrop = true;
    private bool _closeOnBackdropClick = true;

    private MacRect _panelRect = MacRect.Empty;
    private MacRect _closeButtonRect = MacRect.Empty;
    private MacRect _lastArrangedBounds = MacRect.Empty;
    private double _lastArrangedProgress = double.NaN;
    private float _headerHeight;
    private float _footerHeight;

    private bool _isCloseHovered;
    private bool _isClosePressed;

    public event Action<bool>? OpenChanged;

    public MacDrawer(string? title = null, string? subtitle = null, MacDrawerPlacement placement = MacDrawerPlacement.Right)
    {
        _title = title;
        _subtitle = subtitle;
        _placement = placement;

        ClipToBounds = true;
        IsFocusable = true;
        SlideProgress = new SpringAnimation(MacSprings.Smooth, initialValue: 0.0);

        _scrollViewer = new MacScrollViewer
        {
            Padding = new MacThickness(20f, 16f)
        };
        AddChild(_scrollViewer);
    }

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
        }
    }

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
        }
    }

    /// <summary>
    /// Primary content displayed inside the drawer's scrollable body viewport.
    /// </summary>
    public MacElement? Content
    {
        get => _scrollViewer.Content;
        set
        {
            if (ReferenceEquals(_scrollViewer.Content, value))
                return;

            _scrollViewer.Content = value;
            InvalidateMeasure();
            InvalidateVisual();
        }
    }

    /// <summary>
    /// Optional fixed footer element pinned beneath a hairline separator at the bottom of the drawer.
    /// </summary>
    public MacElement? Footer
    {
        get => _footer;
        set
        {
            if (ReferenceEquals(_footer, value))
                return;

            if (_footer != null)
                RemoveChild(_footer);

            _footer = value;
            if (_footer != null)
                AddChild(_footer);

            InvalidateMeasure();
            InvalidateVisual();
        }
    }

    public MacDrawerPlacement Placement
    {
        get => _placement;
        set
        {
            if (_placement == value)
                return;

            _placement = value;
            InvalidateMeasure();
            InvalidateVisual();
        }
    }

    /// <summary>
    /// Width (for Left/Right placements) or height (for Top/Bottom placements) of the drawer panel in DIP.
    /// </summary>
    public float DrawerSize
    {
        get => _drawerSize;
        set
        {
            float clamped = Math.Max(160f, value);
            if (MathHelper.Approximately(_drawerSize, clamped))
                return;

            _drawerSize = clamped;
            InvalidateMeasure();
            InvalidateVisual();
        }
    }

    public bool IsOpen
    {
        get => _isOpen;
        set
        {
            if (value)
                Open();
            else
                Close();
        }
    }

    public bool ShowBackdrop
    {
        get => _showBackdrop;
        set
        {
            if (_showBackdrop == value)
                return;

            _showBackdrop = value;
            InvalidateVisual();
        }
    }

    public bool CloseOnBackdropClick
    {
        get => _closeOnBackdropClick;
        set
        {
            if (_closeOnBackdropClick == value)
                return;

            _closeOnBackdropClick = value;
        }
    }

    public SpringAnimation SlideProgress { get; }

    protected override bool CanCullSubtreeByBounds => false;

    public override bool HasActiveAnimation => !SlideProgress.IsSettled || base.HasActiveAnimation;

    /// <summary>
    /// Opens the drawer with smooth spring motion from its configured <see cref="Placement"/> edge.
    /// </summary>
    public void Open()
    {
        if (_isOpen)
            return;

        _isOpen = true;
        if (MacConfig.ReduceMotion || !MacConfig.AnimationEnabled)
            SlideProgress.SnapTo(1.0);
        else
            SlideProgress.SetTarget(1.0);

        if (!Bounds.IsEmpty)
            ArrangeDrawerPanel(Bounds);

        InvalidateMeasure();
        InvalidateVisual();
        OpenChanged?.Invoke(true);
    }

    /// <summary>
    /// Smoothly slides the drawer closed back toward its host edge.
    /// </summary>
    public void Close()
    {
        if (!_isOpen)
            return;

        _isOpen = false;
        _isCloseHovered = false;
        _isClosePressed = false;
        Cursor = MacCursorType.Arrow;
        if (MacConfig.ReduceMotion || !MacConfig.AnimationEnabled)
            SlideProgress.SnapTo(0.0);
        else
            SlideProgress.SetTarget(0.0);

        if (!Bounds.IsEmpty)
            ArrangeDrawerPanel(Bounds);

        InvalidateMeasure();
        InvalidateVisual();
        OpenChanged?.Invoke(false);
    }

    public override void OnAnimationTick(double deltaTime)
    {
        if (double.IsNaN(deltaTime) || double.IsInfinity(deltaTime) || deltaTime <= 0.0)
            return;

        if (SlideProgress.Step(deltaTime))
        {
            if (!Bounds.IsEmpty)
                ArrangeDrawerPanel(Bounds);
            InvalidateVisual();
        }
    }

    protected override MacElement? HitTestCore(MacPoint localPoint)
    {
        if (!IsVisible || !IsHitTestVisible || !IsVisuallyPresent || Bounds.IsEmpty || !Bounds.Contains(localPoint))
            return null;

        EnsureDrawerPanelLayout();

        if (_panelRect.Contains(localPoint))
        {
            if (!_closeButtonRect.IsEmpty && _closeButtonRect.Inflate(2f, 2f).Contains(localPoint))
                return this;

            if (_footer != null && _footer.IsVisible)
            {
                MacElement? footerHit = _footer.HitTest(localPoint);
                if (footerHit != null)
                    return footerHit;
            }

            if (_scrollViewer.IsVisible)
            {
                MacElement? bodyHit = _scrollViewer.HitTest(localPoint);
                if (bodyHit != null)
                    return bodyHit;
            }

            return this;
        }

        // Capture clicks on the modal backdrop scrim when active
        return (_showBackdrop || _closeOnBackdropClick) ? this : null;
    }

    public override void OnPointerMoved(MacPointerEventArgs e)
    {
        if (!IsVisuallyPresent || !IsEnabled)
            return;

        bool hoverClose = !_closeButtonRect.IsEmpty && _closeButtonRect.Inflate(2f, 2f).Contains(e.Position);
        if (hoverClose != _isCloseHovered)
        {
            _isCloseHovered = hoverClose;
            Cursor = hoverClose ? MacCursorType.Hand : MacCursorType.Arrow;
            InvalidateVisual();
        }
    }

    public override void OnPointerExited(MacPointerEventArgs e)
    {
        if (_isCloseHovered)
        {
            _isCloseHovered = false;
            Cursor = MacCursorType.Arrow;
            InvalidateVisual();
        }
    }

    public override void OnPointerPressed(MacPointerEventArgs e)
    {
        if (e.Button != MacPointerButton.Left || !IsEnabled || !IsVisuallyPresent)
            return;

        EnsureDrawerPanelLayout();

        if (!_closeButtonRect.IsEmpty && _closeButtonRect.Inflate(2f, 2f).Contains(e.Position))
        {
            _isClosePressed = true;
            e.Handled = true;
            InvalidateVisual();
            return;
        }

        if (!_panelRect.Contains(e.Position))
        {
            if (_isOpen && _closeOnBackdropClick)
            {
                Close();
            }

            if (_showBackdrop || _closeOnBackdropClick)
            {
                e.Handled = true;
            }
        }
    }

    public override void OnPointerReleased(MacPointerEventArgs e)
    {
        if (!_isClosePressed)
            return;

        _isClosePressed = false;
        e.Handled = true;
        InvalidateVisual();

        if (IsEnabled && _isOpen && !_closeButtonRect.IsEmpty && _closeButtonRect.Inflate(3f, 3f).Contains(e.Position))
        {
            Close();
        }
    }

    public override void OnKeyDown(MacKeyEventArgs e)
    {
        if (!IsEnabled || !_isOpen)
            return;

        if (e.Key == MacKey.Escape)
        {
            e.Handled = true;
            Close();
        }
    }

    protected override MacSize MeasureOverride(MacSize availableSize)
    {
        float availW = float.IsInfinity(availableSize.Width) ? 800f : availableSize.Width;
        float availH = float.IsInfinity(availableSize.Height) ? 600f : availableSize.Height;

        ComputePanelDimensions(availW, availH, out float panelW, out float panelH);
        _headerHeight = ComputeHeaderHeight();

        float footerTotalH = 0f;
        if (_footer != null && _footer.IsVisible)
        {
            MacSize measuredFooter = _footer.Measure(new MacSize(Math.Max(0f, panelW - FooterPaddingH * 2f), Math.Max(0f, panelH * 0.45f)));
            _footerHeight = measuredFooter.Height;
            footerTotalH = _footerHeight + FooterPaddingV * 2f + 1f;
        }
        else
        {
            _footerHeight = 0f;
        }

        float bodyH = Math.Max(0f, panelH - _headerHeight - 1f - footerTotalH);
        _scrollViewer.Measure(new MacSize(panelW, bodyH));

        return new MacSize(
            float.IsInfinity(availableSize.Width) ? panelW : availableSize.Width,
            float.IsInfinity(availableSize.Height) ? panelH : availableSize.Height);
    }

    protected override void ArrangeOverride(MacRect bounds)
    {
        ArrangeDrawerPanel(bounds);
    }

    protected override void OnRender(IMacCanvas canvas)
    {
        if (!IsVisuallyPresent || Bounds.IsEmpty)
            return;

        EnsureDrawerPanelLayout();

        if (_panelRect.IsEmpty)
            return;

        MacTheme theme = EffectiveTheme;
        float progress = MathHelper.Clamp((float)SlideProgress.Value, 0f, 1f);
        float panelAlpha = EffectiveOpacity;

        // 1. Translucent macOS dimming scrim
        if (_showBackdrop && progress > 0.001f)
        {
            double scrimOpacity = (theme.IsDark ? 0.46 : 0.24) * progress * EffectiveOpacity;
            canvas.DrawRect(Bounds, new MacSolidBrush(MacColor.FromRgba(0, 0, 0, scrimOpacity)));
        }

        // 2. Edge-aware elevation shadow & frosted Liquid Glass / Sequoia surface
        float r = theme.IsLiquidGlass ? 18f : 12f;
        MacCornerRadius corner = GetPlacementCornerRadius(r);

        MacBoxShadow panelShadow = CreateEdgeShadow(theme, progress * panelAlpha);
        canvas.DrawShadow(_panelRect, corner, panelShadow, squircle: true);

        MacBackdropBlurStyle glassStyle = new(
            BlurRadius: theme.OverlayGlass.BlurRadius,
            TintColor: theme.OverlayGlass.TintColor.MultiplyOpacity(panelAlpha),
            SpecularBorderColor: theme.OverlayGlass.SpecularBorderColor.MultiplyOpacity(panelAlpha),
            BorderThickness: theme.OverlayGlass.BorderThickness,
            NoiseOpacity: theme.OverlayGlass.NoiseOpacity,
            TopSpecularHighlight: theme.OverlayGlass.TopSpecularHighlight?.MultiplyOpacity(panelAlpha));

        canvas.DrawBackdropBlur(_panelRect, corner, glassStyle, squircle: true);
        canvas.DrawRoundRect(
            _panelRect,
            corner,
            fill: null,
            stroke: ApplyElementOpacity(theme.OverlayGlass.SpecularBorderColor),
            strokeWidth: theme.OverlayGlass.BorderThickness,
            squircle: true);

        // 3. Subtle specular rim glint along the floating inner edge
        DrawEdgeSpecularHighlight(canvas, theme, _panelRect, r);

        // 4. Header: Title, Subtitle, Close button, and hairline divider
        DrawHeader(canvas, theme);

        // 5. Footer hairline divider when Footer is present
        if (_footer != null && _footer.IsVisible && _footerHeight > 0f)
        {
            float sepY = _panelRect.Bottom - (_footerHeight + FooterPaddingV * 2f) - 0.5f;
            canvas.DrawLine(
                new MacPoint(_panelRect.Left + 1f, sepY),
                new MacPoint(_panelRect.Right - 1f, sepY),
                ApplyElementOpacity(theme.SeparatorColor),
                1f,
                roundCap: false);
        }
    }

    protected override void RenderChildren(IMacCanvas canvas)
    {
        if (!IsVisuallyPresent || _panelRect.IsEmpty)
            return;

        MacTheme theme = EffectiveTheme;
        float r = theme.IsLiquidGlass ? 18f : 12f;
        MacCornerRadius corner = GetPlacementCornerRadius(r);

        canvas.Save();
        canvas.ClipRoundRect(_panelRect, corner, squircle: true);

        if (_scrollViewer.IsVisible)
            _scrollViewer.Render(canvas);

        if (_footer != null && _footer.IsVisible)
            _footer.Render(canvas);

        canvas.Restore();
    }

    private bool IsVisuallyPresent => _isOpen || SlideProgress.Value > 0.004;

    private void EnsureDrawerPanelLayout()
    {
        if (Bounds.IsEmpty)
            return;

        if (_panelRect.IsEmpty ||
            _lastArrangedBounds != Bounds ||
            double.IsNaN(_lastArrangedProgress) ||
            !MathHelper.Approximately(_lastArrangedProgress, SlideProgress.Value))
        {
            ArrangeDrawerPanel(Bounds);
        }
    }

    private void ComputePanelDimensions(float viewportW, float viewportH, out float panelW, out float panelH)
    {
        if (_placement == MacDrawerPlacement.Left || _placement == MacDrawerPlacement.Right)
        {
            panelW = Math.Max(0f, Math.Min(_drawerSize, viewportW));
            panelH = Math.Max(0f, viewportH);
        }
        else
        {
            panelW = Math.Max(0f, viewportW);
            panelH = Math.Max(0f, Math.Min(_drawerSize, viewportH));
        }
    }

    private float ComputeHeaderHeight()
    {
        bool hasTitle = !string.IsNullOrWhiteSpace(_title);
        bool hasSubtitle = !string.IsNullOrWhiteSpace(_subtitle);

        float textH = 0f;
        if (hasTitle) textH += 22f;
        if (hasSubtitle) textH += (hasTitle ? 3f : 0f) + 16f;

        float contentH = Math.Max(CloseButtonSize, textH);
        return HeaderTopPad + contentH + HeaderBottomPad;
    }

    private void ArrangeDrawerPanel(MacRect bounds)
    {
        if (bounds.IsEmpty)
        {
            _panelRect = MacRect.Empty;
            _closeButtonRect = MacRect.Empty;
            _lastArrangedBounds = MacRect.Empty;
            _lastArrangedProgress = double.NaN;
            return;
        }

        _lastArrangedBounds = bounds;
        _lastArrangedProgress = SlideProgress.Value;

        ComputePanelDimensions(bounds.Width, bounds.Height, out float panelW, out float panelH);
        float p = MathHelper.Clamp((float)SlideProgress.Value, 0f, 1f);

        float x;
        float y;
        switch (_placement)
        {
            case MacDrawerPlacement.Left:
                x = bounds.Left - (1f - p) * panelW;
                y = bounds.Top;
                break;

            case MacDrawerPlacement.Top:
                x = bounds.Left;
                y = bounds.Top - (1f - p) * panelH;
                break;

            case MacDrawerPlacement.Bottom:
                x = bounds.Left;
                y = bounds.Bottom - panelH * p;
                break;

            default: // Right
                x = bounds.Right - panelW * p;
                y = bounds.Top;
                break;
        }

        _panelRect = new MacRect(x, y, panelW, panelH);
        _headerHeight = ComputeHeaderHeight();

        // Circular close button pinned to top-right of drawer header
        _closeButtonRect = new MacRect(
            _panelRect.Right - HeaderPaddingH - CloseButtonSize + 4f,
            _panelRect.Top + (_headerHeight - CloseButtonSize) * 0.5f,
            CloseButtonSize,
            CloseButtonSize);

        float footerBandH = 0f;
        if (_footer != null && _footer.IsVisible)
        {
            float footerAvailW = Math.Max(0f, panelW - FooterPaddingH * 2f);
            MacSize measuredFooter = _footer.Measure(new MacSize(footerAvailW, Math.Max(0f, panelH * 0.45f)));
            _footerHeight = measuredFooter.Height;
            footerBandH = _footerHeight + FooterPaddingV * 2f + 1f;

            _footer.Arrange(new MacRect(
                _panelRect.Left + FooterPaddingH,
                _panelRect.Bottom - FooterPaddingV - _footerHeight,
                footerAvailW,
                _footerHeight));
        }
        else
        {
            _footerHeight = 0f;
        }

        float bodyTop = _panelRect.Top + _headerHeight + 1f;
        float bodyHeight = Math.Max(0f, _panelRect.Bottom - footerBandH - bodyTop);
        _scrollViewer.Measure(new MacSize(panelW, bodyHeight));
        _scrollViewer.Arrange(new MacRect(_panelRect.Left, bodyTop, panelW, bodyHeight));
    }

    private MacCornerRadius GetPlacementCornerRadius(float r) =>
        _placement switch
        {
            MacDrawerPlacement.Left => new MacCornerRadius(0f, r, r, 0f),
            MacDrawerPlacement.Top => new MacCornerRadius(0f, 0f, r, r),
            MacDrawerPlacement.Bottom => new MacCornerRadius(r, r, 0f, 0f),
            _ => new MacCornerRadius(r, 0f, 0f, r)
        };

    private MacBoxShadow CreateEdgeShadow(MacTheme theme, float opacityScale)
    {
        MacColor shadowColor = MacColor.FromRgba(0, 0, 0, (theme.IsDark ? 0.52 : 0.22) * opacityScale);
        return _placement switch
        {
            MacDrawerPlacement.Left => new MacBoxShadow(8f, 0f, 34f, 0f, shadowColor),
            MacDrawerPlacement.Top => new MacBoxShadow(0f, 10f, 34f, 0f, shadowColor),
            MacDrawerPlacement.Bottom => new MacBoxShadow(0f, -10f, 34f, 0f, shadowColor),
            _ => new MacBoxShadow(-8f, 0f, 34f, 0f, shadowColor)
        };
    }

    private void DrawEdgeSpecularHighlight(IMacCanvas canvas, MacTheme theme, MacRect rect, float radius)
    {
        if (!theme.OverlayGlass.TopSpecularHighlight.HasValue)
            return;

        MacColor glint = ApplyElementOpacity(theme.OverlayGlass.TopSpecularHighlight.Value.MultiplyOpacity(0.85));
        float insetV = Math.Min(radius, rect.Height * 0.2f);
        float insetH = Math.Min(radius, rect.Width * 0.2f);

        switch (_placement)
        {
            case MacDrawerPlacement.Right:
                canvas.DrawLine(
                    new MacPoint(rect.Left + 0.85f, rect.Top + insetV),
                    new MacPoint(rect.Left + 0.85f, rect.Bottom - insetV),
                    glint,
                    1.0f,
                    roundCap: true);
                break;

            case MacDrawerPlacement.Left:
                canvas.DrawLine(
                    new MacPoint(rect.Right - 0.85f, rect.Top + insetV),
                    new MacPoint(rect.Right - 0.85f, rect.Bottom - insetV),
                    glint,
                    1.0f,
                    roundCap: true);
                break;

            case MacDrawerPlacement.Bottom:
                canvas.DrawLine(
                    new MacPoint(rect.Left + insetH, rect.Top + 0.85f),
                    new MacPoint(rect.Right - insetH, rect.Top + 0.85f),
                    glint,
                    1.05f,
                    roundCap: true);
                break;

            case MacDrawerPlacement.Top:
                canvas.DrawLine(
                    new MacPoint(rect.Left + insetH, rect.Bottom - 0.85f),
                    new MacPoint(rect.Right - insetH, rect.Bottom - 0.85f),
                    glint,
                    1.0f,
                    roundCap: true);
                break;
        }
    }

    private void DrawHeader(IMacCanvas canvas, MacTheme theme)
    {
        float textLeft = _panelRect.Left + HeaderPaddingH;
        float textRight = _closeButtonRect.Left - 10f;
        float textW = Math.Max(0f, textRight - textLeft);

        bool hasTitle = !string.IsNullOrWhiteSpace(_title);
        bool hasSub = !string.IsNullOrWhiteSpace(_subtitle);

        float textBlockH = (hasTitle ? 22f : 0f) + (hasSub ? (hasTitle ? 3f : 0f) + 16f : 0f);
        float textY = _panelRect.Top + (_headerHeight - textBlockH) * 0.5f;

        if (hasTitle && textW > 1f)
        {
            MacTextStyle titleStyle = theme.Typography.GetStyle(
                MacTypographyRole.Title3,
                ApplyElementOpacity(theme.LabelColor),
                MacTextAlignment.Start) with
            {
                FontSize = 16f,
                Weight = MacFontWeight.SemiBold,
                VerticalAlignment = MacVerticalAlignment.Center,
                Trimming = MacTextTrimming.CharacterEllipsis
            };
            canvas.DrawText(_title!, new MacRect(textLeft, textY, textW, 22f), titleStyle);
            textY += 25f;
        }

        if (hasSub && textW > 1f)
        {
            MacTextStyle subStyle = theme.Typography.GetStyle(
                MacTypographyRole.Subheadline,
                ApplyElementOpacity(theme.SecondaryLabelColor),
                MacTextAlignment.Start) with
            {
                FontSize = 12f,
                Weight = MacFontWeight.Regular,
                VerticalAlignment = MacVerticalAlignment.Center,
                Trimming = MacTextTrimming.CharacterEllipsis
            };
            canvas.DrawText(_subtitle!, new MacRect(textLeft, textY, textW, 16f), subStyle);
        }

        // Tactile circular close button
        if (!_closeButtonRect.IsEmpty)
        {
            MacColor closeBg = theme.IsDark
                ? MacColor.FromRgba(255, 255, 255, _isClosePressed ? 0.24 : _isCloseHovered ? 0.16 : 0.08)
                : MacColor.FromRgba(0, 0, 0, _isClosePressed ? 0.15 : _isCloseHovered ? 0.09 : 0.05);

            canvas.DrawEllipse(
                _closeButtonRect,
                new MacSolidBrush(ApplyElementOpacity(closeBg)),
                stroke: ApplyElementOpacity(theme.BorderLow),
                strokeWidth: 0.75f);

            MacColor crossColor = _isCloseHovered || _isClosePressed
                ? theme.LabelColor
                : theme.SecondaryLabelColor;

            MacGlyphPaths.DrawGlyph(
                canvas,
                MacIconGlyph.Close,
                _closeButtonRect.Deflate(7f),
                ApplyElementOpacity(crossColor),
                1.65f);
        }

        // Crisp 1px header hairline divider
        float dividerY = _panelRect.Top + _headerHeight + 0.5f;
        canvas.DrawLine(
            new MacPoint(_panelRect.Left + 1f, dividerY),
            new MacPoint(_panelRect.Right - 1f, dividerY),
            ApplyElementOpacity(theme.SeparatorColor),
            1f,
            roundCap: false);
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
        return "Drawer";
    }

    public override string? GetAccessibilityValue() =>
        !string.IsNullOrWhiteSpace(_subtitle) ? _subtitle : (_isOpen ? "Open" : "Closed");

    public override bool? GetAccessibilityExpandedState() => _isOpen;
}
