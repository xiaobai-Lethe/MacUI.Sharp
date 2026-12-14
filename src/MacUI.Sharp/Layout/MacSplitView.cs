using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Animation;
using MacUI.Sharp.Compatibility;
using MacUI.Sharp.Core;
using MacUI.Sharp.Facades;
using MacUI.Sharp.Primitives;
using MacUI.Sharp.Theme;

namespace MacUI.Sharp.Layout;

/// <summary>
/// Authentic Apple macOS 2-pane or 3-pane collapsible workspace split view (<c>NSSplitViewController</c>)
/// supporting <see cref="LeadingPane"/>, optional <see cref="MiddlePane"/>, and <see cref="TrailingPane"/>
/// in horizontal or vertical orientation with interactive draggable hairline splitters and smooth
/// spring-animated pane collapse/expand transitions.
/// </summary>
public class MacSplitView : MacElement
{
    private const float DividerVisualThickness = 1f;

    private readonly SpringAnimation _leadingOpenSpring = new(MacSprings.Smooth, 1.0);
    private readonly SpringAnimation _middleOpenSpring = new(MacSprings.Smooth, 1.0);

    private MacElement? _leadingPane;
    private MacElement? _middlePane;
    private MacElement? _trailingPane;

    private MacOrientation _orientation = MacOrientation.Horizontal;
    private float _leadingWidth = 220f;
    private float _minLeadingWidth = 140f;
    private float _maxLeadingWidth = 420f;
    private float _middleWidth = 260f;
    private float _minMiddleWidth = 160f;
    private float _maxMiddleWidth = 520f;
    private float _minTrailingWidth = 180f;
    private float _dividerHitThickness = 4f;

    private bool _isLeadingCollapsed;
    private bool _isMiddleCollapsed;
    private bool _animateCollapse = true;

    // Last arranged live pane slots and divider positions (in window DIP coordinates)
    private MacRect _leadingRect = MacRect.Empty;
    private MacRect _middleRect = MacRect.Empty;
    private MacRect _trailingRect = MacRect.Empty;
    private bool _hasDivider0;
    private bool _hasDivider1;
    private float _divider0Center;
    private float _divider1Center;
    private float _lastReportedLeading = -1f;
    private float _lastReportedMiddle = -1f;
    private float _lastReportedTrailing = -1f;

    // Interactive splitter drag/hover state (-1 = none, 0 = leading divider, 1 = middle divider)
    private int _hoveredDivider = -1;
    private int _draggingDivider = -1;
    private float _dragStartCoord;
    private float _dragStartPaneSize;

    /// <summary>
    /// Raised whenever live pane sizes change (arguments: leadingSize, middleSize, trailingSize).
    /// </summary>
    public event Action<float, float, float>? PaneSizesChanged;

    /// <summary>
    /// Raised whenever <see cref="IsLeadingCollapsed"/> or <see cref="IsMiddleCollapsed"/> changes.
    /// </summary>
    public event Action<bool, bool>? CollapsedStateChanged;

    public MacSplitView(MacOrientation orientation = MacOrientation.Horizontal)
    {
        _orientation = orientation;
    }

    public MacElement? LeadingPane
    {
        get => _leadingPane;
        set
        {
            if (ReferenceEquals(_leadingPane, value))
                return;
            DetachIfAssignedToOtherSlot(value, ref _middlePane, ref _trailingPane);
            if (_leadingPane != null)
                RemoveChild(_leadingPane);
            _leadingPane = value;
            if (_leadingPane != null)
                InsertChild(0, _leadingPane);
            InvalidateMeasure();
            InvalidateVisual();
        }
    }

    public MacElement? MiddlePane
    {
        get => _middlePane;
        set
        {
            if (ReferenceEquals(_middlePane, value))
                return;
            DetachIfAssignedToOtherSlot(value, ref _leadingPane, ref _trailingPane);
            if (_middlePane != null)
                RemoveChild(_middlePane);
            _middlePane = value;
            if (_middlePane != null)
            {
                int insertIndex = _leadingPane != null ? 1 : 0;
                InsertChild(insertIndex, _middlePane);
            }
            InvalidateMeasure();
            InvalidateVisual();
        }
    }

    public MacElement? TrailingPane
    {
        get => _trailingPane;
        set
        {
            if (ReferenceEquals(_trailingPane, value))
                return;
            DetachIfAssignedToOtherSlot(value, ref _leadingPane, ref _middlePane);
            if (_trailingPane != null)
                RemoveChild(_trailingPane);
            _trailingPane = value;
            if (_trailingPane != null)
            {
                int insertIndex = (_leadingPane != null ? 1 : 0) + (_middlePane != null ? 1 : 0);
                InsertChild(insertIndex, _trailingPane);
            }
            InvalidateMeasure();
            InvalidateVisual();
        }
    }

    public MacOrientation Orientation
    {
        get => _orientation;
        set
        {
            if (_orientation == value)
                return;
            _orientation = value;
            if (_hoveredDivider >= 0 || _draggingDivider >= 0)
                Cursor = GetSplitterCursor();
            InvalidateMeasure();
            InvalidateVisual();
        }
    }

    public float LeadingWidth
    {
        get => _leadingWidth;
        set
        {
            float clamped = MathHelper.Clamp(value, _minLeadingWidth, _maxLeadingWidth);
            if (MathHelper.Approximately(_leadingWidth, clamped))
                return;
            _leadingWidth = clamped;
            RefreshPaneMetricsIfArranged();
            InvalidateMeasure();
            InvalidateVisual();
        }
    }

    public float MinLeadingWidth
    {
        get => _minLeadingWidth;
        set
        {
            _minLeadingWidth = Math.Max(40f, value);
            if (_maxLeadingWidth < _minLeadingWidth)
                _maxLeadingWidth = _minLeadingWidth;
            LeadingWidth = _leadingWidth;
        }
    }

    public float MaxLeadingWidth
    {
        get => _maxLeadingWidth;
        set
        {
            _maxLeadingWidth = Math.Max(_minLeadingWidth, value);
            LeadingWidth = _leadingWidth;
        }
    }

    public float MiddleWidth
    {
        get => _middleWidth;
        set
        {
            float clamped = MathHelper.Clamp(value, _minMiddleWidth, _maxMiddleWidth);
            if (MathHelper.Approximately(_middleWidth, clamped))
                return;
            _middleWidth = clamped;
            RefreshPaneMetricsIfArranged();
            InvalidateMeasure();
            InvalidateVisual();
        }
    }

    public float MinMiddleWidth
    {
        get => _minMiddleWidth;
        set
        {
            _minMiddleWidth = Math.Max(40f, value);
            if (_maxMiddleWidth < _minMiddleWidth)
                _maxMiddleWidth = _minMiddleWidth;
            MiddleWidth = _middleWidth;
        }
    }

    public float MaxMiddleWidth
    {
        get => _maxMiddleWidth;
        set
        {
            _maxMiddleWidth = Math.Max(_minMiddleWidth, value);
            MiddleWidth = _middleWidth;
        }
    }

    public float MinTrailingWidth
    {
        get => _minTrailingWidth;
        set
        {
            float clamped = Math.Max(40f, value);
            if (MathHelper.Approximately(_minTrailingWidth, clamped))
                return;
            _minTrailingWidth = clamped;
            RefreshPaneMetricsIfArranged();
            InvalidateMeasure();
            InvalidateVisual();
        }
    }

    public float DividerHitThickness
    {
        get => _dividerHitThickness;
        set => _dividerHitThickness = Math.Max(4f, value);
    }

    public bool IsLeadingCollapsed
    {
        get => _isLeadingCollapsed;
        set => SetLeadingCollapsed(value, _animateCollapse);
    }

    public bool IsMiddleCollapsed
    {
        get => _isMiddleCollapsed;
        set => SetMiddleCollapsed(value, _animateCollapse);
    }

    public bool AnimateCollapse
    {
        get => _animateCollapse;
        set => _animateCollapse = value;
    }

    public float CurrentLeadingSize =>
        _orientation == MacOrientation.Horizontal ? _leadingRect.Width : _leadingRect.Height;

    public float CurrentMiddleSize =>
        _orientation == MacOrientation.Horizontal ? _middleRect.Width : _middleRect.Height;

    public float CurrentTrailingSize =>
        _orientation == MacOrientation.Horizontal ? _trailingRect.Width : _trailingRect.Height;

    public bool IsAnimating => !_leadingOpenSpring.IsSettled || !_middleOpenSpring.IsSettled;

    /// <summary>
    /// Toggles the collapsed state of <see cref="LeadingPane"/> and returns the new <see cref="IsLeadingCollapsed"/> state.
    /// </summary>
    public bool ToggleLeading()
    {
        SetLeadingCollapsed(!_isLeadingCollapsed, _animateCollapse);
        return _isLeadingCollapsed;
    }

    /// <summary>
    /// Toggles the collapsed state of <see cref="MiddlePane"/> and returns the new <see cref="IsMiddleCollapsed"/> state.
    /// </summary>
    public bool ToggleMiddle()
    {
        SetMiddleCollapsed(!_isMiddleCollapsed, _animateCollapse);
        return _isMiddleCollapsed;
    }

    public void SetLeadingCollapsed(bool collapsed, bool animate = true)
    {
        bool changed = _isLeadingCollapsed != collapsed;
        _isLeadingCollapsed = collapsed;
        double target = collapsed ? 0.0 : 1.0;

        bool shouldAnimate = animate && !MacConfig.ReduceMotion && MacConfig.AnimationEnabled;
        if (shouldAnimate)
            _leadingOpenSpring.SetTarget(target);
        else
            _leadingOpenSpring.SnapTo(target);

        RefreshPaneMetricsIfArranged();
        InvalidateMeasure();
        InvalidateVisual();

        if (changed)
            CollapsedStateChanged?.Invoke(_isLeadingCollapsed, _isMiddleCollapsed);
    }

    public void SetMiddleCollapsed(bool collapsed, bool animate = true)
    {
        bool changed = _isMiddleCollapsed != collapsed;
        _isMiddleCollapsed = collapsed;
        double target = collapsed ? 0.0 : 1.0;

        bool shouldAnimate = animate && !MacConfig.ReduceMotion && MacConfig.AnimationEnabled;
        if (shouldAnimate)
            _middleOpenSpring.SetTarget(target);
        else
            _middleOpenSpring.SnapTo(target);

        RefreshPaneMetricsIfArranged();
        InvalidateMeasure();
        InvalidateVisual();

        if (changed)
            CollapsedStateChanged?.Invoke(_isLeadingCollapsed, _isMiddleCollapsed);
    }

    private void DetachIfAssignedToOtherSlot(MacElement? incoming, ref MacElement? otherA, ref MacElement? otherB)
    {
        if (incoming == null)
            return;

        if (ReferenceEquals(otherA, incoming))
        {
            otherA = null;
            RemoveChild(incoming);
        }
        else if (ReferenceEquals(otherB, incoming))
        {
            otherB = null;
            RemoveChild(incoming);
        }
    }

    private void RefreshPaneMetricsIfArranged()
    {
        if (!Bounds.IsEmpty)
        {
            UpdatePaneMetrics(Bounds, out _, out _, out _);
        }
    }

    private MacCursorType GetSplitterCursor() =>
        _orientation == MacOrientation.Horizontal
            ? MacCursorType.ResizeHorizontal
            : MacCursorType.ResizeVertical;

    public int HitTestDivider(MacPoint point)
    {
        if (Bounds.IsEmpty)
            return -1;

        MacRect inner = Bounds.Deflate(Padding);
        if (!inner.Contains(point))
            return -1;

        float halfHit = Math.Max(2f, _dividerHitThickness * 0.5f);
        float coord = _orientation == MacOrientation.Horizontal ? point.X : point.Y;

        if (_hasDivider0 && Math.Abs(coord - _divider0Center) <= halfHit)
            return 0;
        if (_hasDivider1 && Math.Abs(coord - _divider1Center) <= halfHit)
            return 1;

        return -1;
    }

    protected override MacElement? HitTestCore(MacPoint localPoint)
    {
        if (!Bounds.Contains(localPoint))
            return null;

        if (_draggingDivider >= 0 || HitTestDivider(localPoint) >= 0)
            return this;

        if (_trailingPane != null && _trailingPane.IsVisible && !_trailingRect.IsEmpty && _trailingRect.Contains(localPoint))
        {
            MacElement? hit = _trailingPane.HitTest(localPoint);
            if (hit != null) return hit;
        }

        if (_middlePane != null && _middlePane.IsVisible && !_middleRect.IsEmpty && _middleRect.Contains(localPoint))
        {
            MacElement? hit = _middlePane.HitTest(localPoint);
            if (hit != null) return hit;
        }

        if (_leadingPane != null && _leadingPane.IsVisible && !_leadingRect.IsEmpty && _leadingRect.Contains(localPoint))
        {
            MacElement? hit = _leadingPane.HitTest(localPoint);
            if (hit != null) return hit;
        }

        return HitTestSelf(localPoint) ? this : null;
    }

    public override void OnPointerEntered(MacPointerEventArgs e)
    {
        UpdateHoverDivider(e.Position);
    }

    public override void OnPointerExited(MacPointerEventArgs e)
    {
        if (_draggingDivider < 0)
        {
            bool hadHover = _hoveredDivider >= 0;
            _hoveredDivider = -1;
            Cursor = MacCursorType.Arrow;
            if (hadHover)
                InvalidateVisual();
        }
    }

    public override void OnPointerMoved(MacPointerEventArgs e)
    {
        if (_draggingDivider >= 0)
        {
            MacRect inner = Bounds.Deflate(Padding);
            float totalPrimary = _orientation == MacOrientation.Horizontal ? inner.Width : inner.Height;
            float coord = _orientation == MacOrientation.Horizontal ? e.Position.X : e.Position.Y;
            float delta = coord - _dragStartCoord;

            if (_draggingDivider == 0)
            {
                float middleReserved = HasVisibleMiddle() && !_isMiddleCollapsed ? CurrentMiddleSize + DividerVisualThickness : 0f;
                float trailingReserved = HasVisibleTrailing() ? _minTrailingWidth + DividerVisualThickness : 0f;
                float maxAllowed = Math.Max(_minLeadingWidth, Math.Min(_maxLeadingWidth, totalPrimary - middleReserved - trailingReserved));
                LeadingWidth = MathHelper.Clamp(_dragStartPaneSize + delta, _minLeadingWidth, maxAllowed);
            }
            else if (_draggingDivider == 1)
            {
                float leadingReserved = HasVisibleLeading() && !_isLeadingCollapsed ? CurrentLeadingSize + DividerVisualThickness : 0f;
                float trailingReserved = HasVisibleTrailing() ? _minTrailingWidth + DividerVisualThickness : 0f;
                float maxAllowed = Math.Max(_minMiddleWidth, Math.Min(_maxMiddleWidth, totalPrimary - leadingReserved - trailingReserved));
                MiddleWidth = MathHelper.Clamp(_dragStartPaneSize + delta, _minMiddleWidth, maxAllowed);
            }

            Cursor = GetSplitterCursor();
            e.Handled = true;
            return;
        }

        UpdateHoverDivider(e.Position);
    }

    public override void OnPointerPressed(MacPointerEventArgs e)
    {
        if (e.Button != MacPointerButton.Left || !IsEnabled)
            return;

        int divider = HitTestDivider(e.Position);
        if (divider >= 0)
        {
            _draggingDivider = divider;
            _hoveredDivider = divider;
            _dragStartCoord = _orientation == MacOrientation.Horizontal ? e.Position.X : e.Position.Y;
            _dragStartPaneSize = divider == 0 ? CurrentLeadingSize : CurrentMiddleSize;
            Cursor = GetSplitterCursor();
            e.Handled = true;
            InvalidateVisual();
        }
    }

    public override void OnPointerReleased(MacPointerEventArgs e)
    {
        if (_draggingDivider >= 0)
        {
            _draggingDivider = -1;
            UpdateHoverDivider(e.Position);
            e.Handled = true;
            InvalidateVisual();
        }
    }

    public override void OnPointerCaptureLost()
    {
        base.OnPointerCaptureLost();
        bool changed = _draggingDivider >= 0 || _hoveredDivider >= 0;
        _draggingDivider = -1;
        _hoveredDivider = -1;
        _dragStartCoord = 0f;
        _dragStartPaneSize = 0f;
        Cursor = MacCursorType.Arrow;
        if (changed)
            InvalidateVisual();
    }

    public override bool HasActiveAnimation => !_leadingOpenSpring.IsSettled || !_middleOpenSpring.IsSettled || base.HasActiveAnimation;

    public override void OnAnimationTick(double deltaTime)
    {
        if (MacConfig.ReduceMotion || !MacConfig.AnimationEnabled)
        {
            if (!_leadingOpenSpring.IsSettled || !_middleOpenSpring.IsSettled)
            {
                _leadingOpenSpring.SnapTo(_isLeadingCollapsed ? 0.0 : 1.0);
                _middleOpenSpring.SnapTo(_isMiddleCollapsed ? 0.0 : 1.0);
                RefreshPaneMetricsIfArranged();
                InvalidateMeasure();
                InvalidateVisual();
            }
            return;
        }

        double prevLeading = _leadingOpenSpring.Value;
        double prevMiddle = _middleOpenSpring.Value;

        bool steppedLeading = _leadingOpenSpring.Step(deltaTime);
        bool steppedMiddle = _middleOpenSpring.Step(deltaTime);

        bool changed = steppedLeading ||
                       steppedMiddle ||
                       !MathHelper.Approximately(prevLeading, _leadingOpenSpring.Value) ||
                       !MathHelper.Approximately(prevMiddle, _middleOpenSpring.Value);

        if (changed)
        {
            RefreshPaneMetricsIfArranged();
            InvalidateMeasure();
            InvalidateVisual();
        }
    }

    private void UpdateHoverDivider(MacPoint position)
    {
        int hit = HitTestDivider(position);
        Cursor = (hit >= 0 || _draggingDivider >= 0) ? GetSplitterCursor() : MacCursorType.Arrow;
        if (_hoveredDivider != hit)
        {
            _hoveredDivider = hit;
            InvalidateVisual();
        }
    }

    private bool HasVisibleLeading() => _leadingPane != null && _leadingPane.IsVisible;
    private bool HasVisibleMiddle() => _middlePane != null && _middlePane.IsVisible;
    private bool HasVisibleTrailing() => _trailingPane != null && _trailingPane.IsVisible;

    private void ComputePaneSizes(
        float totalPrimary,
        out float leadingSize,
        out float middleSize,
        out float trailingSize,
        out bool hasDivider0,
        out bool hasDivider1)
    {
        bool hasLeading = HasVisibleLeading();
        bool hasMiddle = HasVisibleMiddle();
        bool hasTrailing = HasVisibleTrailing();

        float leadFactor = hasLeading ? (float)MathHelper.Clamp(_leadingOpenSpring.Value, 0.0, 1.0) : 0f;
        float midFactor = hasMiddle ? (float)MathHelper.Clamp(_middleOpenSpring.Value, 0.0, 1.0) : 0f;

        bool showLead = hasLeading && leadFactor > 0.005f;
        bool showMid = hasMiddle && midFactor > 0.005f;

        hasDivider0 = showLead && (showMid || hasTrailing);
        hasDivider1 = showMid && hasTrailing;

        float dividerSpace = (hasDivider0 ? DividerVisualThickness : 0f) + (hasDivider1 ? DividerVisualThickness : 0f);
        float avail = Math.Max(0f, totalPrimary - dividerSpace);

        leadingSize = showLead ? _leadingWidth * leadFactor : 0f;
        middleSize = showMid ? _middleWidth * midFactor : 0f;

        if (hasTrailing)
        {
            float minTrail = Math.Min(_minTrailingWidth, avail);
            float maxForLeadAndMid = Math.Max(0f, avail - minTrail);

            if (leadingSize + middleSize > maxForLeadAndMid && leadingSize + middleSize > 0.001f)
            {
                float scale = maxForLeadAndMid / (leadingSize + middleSize);
                leadingSize *= scale;
                middleSize *= scale;
            }

            trailingSize = Math.Max(0f, avail - leadingSize - middleSize);
        }
        else
        {
            trailingSize = 0f;
            if (showLead && showMid)
            {
                leadingSize = Math.Min(leadingSize, avail);
                middleSize = Math.Max(0f, avail - leadingSize);
            }
            else if (showLead)
            {
                leadingSize = avail;
            }
            else if (showMid)
            {
                middleSize = avail;
            }
        }
    }

    protected override MacSize MeasureOverride(MacSize availableSize)
    {
        MacSize inner = availableSize.Deflate(Padding);
        bool horizontal = _orientation == MacOrientation.Horizontal;

        float primaryAvail = horizontal
            ? (float.IsInfinity(inner.Width) ? 960f : inner.Width)
            : (float.IsInfinity(inner.Height) ? 600f : inner.Height);
        float crossAvail = horizontal ? inner.Height : inner.Width;

        ComputePaneSizes(
            primaryAvail,
            out float leadSize,
            out float midSize,
            out float trailSize,
            out _,
            out _);

        float maxCross = 0f;
        void MeasurePane(MacElement? pane, float pSize)
        {
            if (pane == null || !pane.IsVisible || pSize <= 0.5f)
                return;
            MacSize constraint = horizontal
                ? new MacSize(pSize, crossAvail)
                : new MacSize(crossAvail, pSize);
            MacSize m = pane.Measure(constraint);
            float cross = horizontal ? m.Height : m.Width;
            if (cross > maxCross) maxCross = cross;
        }

        MeasurePane(_leadingPane, leadSize);
        MeasurePane(_middlePane, midSize);
        MeasurePane(_trailingPane, trailSize);

        float finalW = horizontal
            ? (float.IsInfinity(inner.Width) ? primaryAvail : inner.Width)
            : (float.IsInfinity(inner.Width) ? Math.Max(200f, maxCross) : inner.Width);
        float finalH = horizontal
            ? (float.IsInfinity(inner.Height) ? Math.Max(200f, maxCross) : inner.Height)
            : (float.IsInfinity(inner.Height) ? primaryAvail : inner.Height);

        return new MacSize(finalW + Padding.Horizontal, finalH + Padding.Vertical);
    }

    private void UpdatePaneMetrics(MacRect bounds, out float leadSize, out float midSize, out float trailSize)
    {
        MacRect inner = bounds.Deflate(Padding);
        bool horizontal = _orientation == MacOrientation.Horizontal;
        float totalPrimary = horizontal ? inner.Width : inner.Height;

        ComputePaneSizes(
            totalPrimary,
            out leadSize,
            out midSize,
            out trailSize,
            out _hasDivider0,
            out _hasDivider1);

        float cursor = horizontal ? inner.X : inner.Y;

        if (_leadingPane != null && _leadingPane.IsVisible && leadSize > 0.5f)
        {
            _leadingRect = horizontal
                ? new MacRect(cursor, inner.Y, leadSize, inner.Height)
                : new MacRect(inner.X, cursor, inner.Width, leadSize);
            cursor += leadSize;
        }
        else
        {
            _leadingRect = MacRect.Empty;
        }

        if (_hasDivider0)
        {
            _divider0Center = cursor + DividerVisualThickness * 0.5f;
            cursor += DividerVisualThickness;
        }

        if (_middlePane != null && _middlePane.IsVisible && midSize > 0.5f)
        {
            _middleRect = horizontal
                ? new MacRect(cursor, inner.Y, midSize, inner.Height)
                : new MacRect(inner.X, cursor, inner.Width, midSize);
            cursor += midSize;
        }
        else
        {
            _middleRect = MacRect.Empty;
        }

        if (_hasDivider1)
        {
            _divider1Center = cursor + DividerVisualThickness * 0.5f;
            cursor += DividerVisualThickness;
        }

        if (_trailingPane != null && _trailingPane.IsVisible && trailSize > 0.5f)
        {
            _trailingRect = horizontal
                ? new MacRect(cursor, inner.Y, Math.Max(0f, inner.Right - cursor), inner.Height)
                : new MacRect(inner.X, cursor, inner.Width, Math.Max(0f, inner.Bottom - cursor));
        }
        else
        {
            _trailingRect = MacRect.Empty;
        }

        float repLead = CurrentLeadingSize;
        float repMid = CurrentMiddleSize;
        float repTrail = CurrentTrailingSize;
        if (!MathHelper.Approximately(_lastReportedLeading, repLead) ||
            !MathHelper.Approximately(_lastReportedMiddle, repMid) ||
            !MathHelper.Approximately(_lastReportedTrailing, repTrail))
        {
            _lastReportedLeading = repLead;
            _lastReportedMiddle = repMid;
            _lastReportedTrailing = repTrail;
            PaneSizesChanged?.Invoke(repLead, repMid, repTrail);
        }
    }

    protected override void ArrangeOverride(MacRect bounds)
    {
        UpdatePaneMetrics(bounds, out float leadSize, out float midSize, out float trailSize);

        if (_leadingPane != null && _leadingPane.IsVisible && leadSize > 0.5f)
            _leadingPane.Arrange(_leadingRect);
        else
            _leadingPane?.Arrange(MacRect.Empty);

        if (_middlePane != null && _middlePane.IsVisible && midSize > 0.5f)
            _middlePane.Arrange(_middleRect);
        else
            _middlePane?.Arrange(MacRect.Empty);

        if (_trailingPane != null && _trailingPane.IsVisible && trailSize > 0.5f)
            _trailingPane.Arrange(_trailingRect);
        else
            _trailingPane?.Arrange(MacRect.Empty);
    }

    protected override void RenderChildren(IMacCanvas canvas)
    {
        RenderClippedPane(canvas, _leadingPane, _leadingRect);
        RenderClippedPane(canvas, _middlePane, _middleRect);
        RenderClippedPane(canvas, _trailingPane, _trailingRect);

        MacTheme theme = EffectiveTheme;
        MacRect inner = Bounds.Deflate(Padding);

        if (_hasDivider0)
            DrawDivider(canvas, inner, _divider0Center, dividerIndex: 0, theme);
        if (_hasDivider1)
            DrawDivider(canvas, inner, _divider1Center, dividerIndex: 1, theme);
    }

    private static void RenderClippedPane(IMacCanvas canvas, MacElement? pane, MacRect slot)
    {
        if (pane == null || !pane.IsVisible || slot.IsEmpty)
            return;

        canvas.Save();
        try
        {
            canvas.ClipRect(slot);
            using (MacRenderCullContext.PushClipRect(slot))
            {
                pane.Render(canvas);
            }
        }
        finally
        {
            canvas.Restore();
        }
    }

    private void DrawDivider(IMacCanvas canvas, MacRect inner, float center, int dividerIndex, MacTheme theme)
    {
        bool isDragging = _draggingDivider == dividerIndex;
        bool isHovered = _hoveredDivider == dividerIndex;

        MacColor lineColor = isDragging
            ? theme.AccentColor.WithOpacity(0.82)
            : isHovered
                ? theme.BorderHigh
                : theme.SeparatorColor;

        bool horizontal = _orientation == MacOrientation.Horizontal;

        if (horizontal)
        {
            canvas.DrawLine(
                new MacPoint(center, inner.Top),
                new MacPoint(center, inner.Bottom),
                ApplyElementOpacity(lineColor),
                DividerVisualThickness,
                roundCap: false);

            if (isHovered || isDragging)
            {
                float gripH = Math.Min(32f, Math.Max(14f, inner.Height * 0.14f));
                float gripW = isDragging ? 3.5f : 3f;
                MacRect gripRect = new(
                    center - gripW * 0.5f,
                    inner.CenterY - gripH * 0.5f,
                    gripW,
                    gripH);
                MacColor gripFill = isDragging
                    ? theme.AccentColor
                    : theme.IsLiquidGlass
                        ? theme.AccentColor.WithOpacity(0.55)
                        : theme.SecondaryLabelColor.WithOpacity(0.55);

                canvas.DrawRoundRect(
                    gripRect,
                    new MacCornerRadius(gripW * 0.5f),
                    new MacSolidBrush(ApplyElementOpacity(gripFill)),
                    squircle: false);
            }
        }
        else
        {
            canvas.DrawLine(
                new MacPoint(inner.Left, center),
                new MacPoint(inner.Right, center),
                ApplyElementOpacity(lineColor),
                DividerVisualThickness,
                roundCap: false);

            if (isHovered || isDragging)
            {
                float gripW = Math.Min(32f, Math.Max(14f, inner.Width * 0.14f));
                float gripH = isDragging ? 3.5f : 3f;
                MacRect gripRect = new(
                    inner.CenterX - gripW * 0.5f,
                    center - gripH * 0.5f,
                    gripW,
                    gripH);
                MacColor gripFill = isDragging
                    ? theme.AccentColor
                    : theme.IsLiquidGlass
                        ? theme.AccentColor.WithOpacity(0.55)
                        : theme.SecondaryLabelColor.WithOpacity(0.55);

                canvas.DrawRoundRect(
                    gripRect,
                    new MacCornerRadius(gripH * 0.5f),
                    new MacSolidBrush(ApplyElementOpacity(gripFill)),
                    squircle: false);
            }
        }
    }
}
