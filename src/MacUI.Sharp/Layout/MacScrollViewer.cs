using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Compatibility;
using MacUI.Sharp.Controls;
using MacUI.Sharp.Core;
using MacUI.Sharp.Facades;
using MacUI.Sharp.Input;
using MacUI.Sharp.Primitives;

namespace MacUI.Sharp.Layout;

/// <summary>
/// Bidirectional scrollable viewport with optional smooth exponential wheel damping and
/// native-style overlay vertical and horizontal <see cref="MacScrollBar"/> controls.
/// </summary>
public class MacScrollViewer : MacElement, IMacScrollIntoViewHost
{
    private const float WheelStep = 40f;
    private const float SmoothSnapEpsilon = 0.25f;

    private MacElement? _content;
    private readonly MacScrollBar _scrollBar;
    private readonly MacScrollBar _horizontalScrollBar;

    private float _scrollOffsetX;
    private float _scrollOffsetY;
    private float _targetScrollOffsetX;
    private float _targetScrollOffsetY;
    private float _maxScrollOffsetX;
    private float _maxScrollOffsetY;

    private bool _horizontalScrollEnabled;
    private bool _verticalScrollEnabled = true;
    private bool _smoothScrolling = true;
    private bool _smoothScrollingExplicit;
    private bool _hasReceivedAnimationTick;

    private bool _showScrollBar = true;
    private bool? _showHorizontalScrollBar;
    private float _contentExtentWidth;
    private float _contentExtentHeight;
    private bool _syncingScrollBars;
    private bool _suppressChildLayoutInvalidation;

    public event Action<float>? Scrolled;
    public event Action<float, float>? ScrollOffsetChanged;

    public MacScrollViewer()
    {
        ClipToBounds = true;

        _scrollBar = new MacScrollBar();
        _scrollBar.OffsetChanged += OnScrollBarOffsetChanged;
        AddChild(_scrollBar);

        _horizontalScrollBar = new MacScrollBar
        {
            Orientation = MacOrientation.Horizontal,
            IsVisible = false
        };
        _horizontalScrollBar.OffsetChanged += OnHorizontalScrollBarOffsetChanged;
        AddChild(_horizontalScrollBar);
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
            _scrollOffsetX = 0f;
            _scrollOffsetY = 0f;
            _targetScrollOffsetX = 0f;
            _targetScrollOffsetY = 0f;
            InvalidateMeasure();
            InvalidateVisual();
        }
    }

    public bool HorizontalScrollEnabled
    {
        get => _horizontalScrollEnabled;
        set
        {
            if (_horizontalScrollEnabled == value) return;
            _horizontalScrollEnabled = value;
            if (!_horizontalScrollEnabled)
            {
                _scrollOffsetX = 0f;
                _targetScrollOffsetX = 0f;
                _maxScrollOffsetX = 0f;
                _horizontalScrollBar.IsVisible = false;
            }
            InvalidateMeasure();
            InvalidateVisual();
        }
    }

    public bool VerticalScrollEnabled
    {
        get => _verticalScrollEnabled;
        set
        {
            if (_verticalScrollEnabled == value) return;
            _verticalScrollEnabled = value;
            if (!_verticalScrollEnabled)
            {
                _scrollOffsetY = 0f;
                _targetScrollOffsetY = 0f;
                _maxScrollOffsetY = 0f;
                _scrollBar.IsVisible = false;
            }
            InvalidateMeasure();
            InvalidateVisual();
        }
    }

    public bool SmoothScrolling
    {
        get => _smoothScrolling;
        set
        {
            _smoothScrollingExplicit = true;
            if (_smoothScrolling == value) return;
            _smoothScrolling = value;
            if (!_smoothScrolling)
                SnapSmoothScrollToTarget();
        }
    }

    public float ScrollOffsetX
    {
        get => _scrollOffsetX;
        set => ScrollTo(value, _scrollOffsetY);
    }

    public float ScrollOffsetY
    {
        get => _scrollOffsetY;
        set => ScrollTo(_scrollOffsetX, value);
    }

    public float MaxScrollOffsetX => _maxScrollOffsetX;

    public float MaxScrollOffsetY => _maxScrollOffsetY;

    public bool ShowScrollBar
    {
        get => _showScrollBar;
        set
        {
            if (_showScrollBar == value) return;
            _showScrollBar = value;
            _scrollBar.IsVisible = value && _verticalScrollEnabled && _scrollBar.CanScroll;
            InvalidateVisual();
        }
    }

    public bool ShowHorizontalScrollBar
    {
        get => _showHorizontalScrollBar ?? _horizontalScrollEnabled;
        set
        {
            if (_showHorizontalScrollBar.HasValue && _showHorizontalScrollBar.Value == value)
                return;
            _showHorizontalScrollBar = value;
            _horizontalScrollBar.IsVisible = value && _horizontalScrollEnabled && _horizontalScrollBar.CanScroll;
            InvalidateVisual();
        }
    }

    public MacScrollBar ScrollBar => _scrollBar;

    public MacScrollBar HorizontalScrollBar => _horizontalScrollBar;

    private bool IsSmoothScrollActive =>
        Math.Abs(_targetScrollOffsetX - _scrollOffsetX) > SmoothSnapEpsilon ||
        Math.Abs(_targetScrollOffsetY - _scrollOffsetY) > SmoothSnapEpsilon;

    private bool ShouldUseSmoothScrolling =>
        _smoothScrolling &&
        !MacConfig.ReduceMotion &&
        MacConfig.AnimationEnabled &&
        (_smoothScrollingExplicit || _hasReceivedAnimationTick || MacWindowRoot.FindFor(this) != null);

    public override bool HasActiveAnimation => IsSmoothScrollActive;

    public override void InvalidateMeasure()
    {
        if (_suppressChildLayoutInvalidation)
            return;
        base.InvalidateMeasure();
    }

    public override void InvalidateArrange()
    {
        if (_suppressChildLayoutInvalidation)
            return;
        base.InvalidateArrange();
    }

    public override void InvalidateVisual(MacRect? dirtyBounds)
    {
        if (_suppressChildLayoutInvalidation)
            return;
        base.InvalidateVisual(dirtyBounds);
    }

    /// <summary>
    /// Scrolls vertically to <paramref name="offsetY"/>, clamped within <c>[0, MaxScrollOffsetY]</c>.
    /// </summary>
    public void ScrollTo(float offsetY) => ScrollTo(_scrollOffsetX, offsetY);

    /// <summary>
    /// Scrolls immediately to (<paramref name="offsetX"/>, <paramref name="offsetY"/>), clamped to each axis extent.
    /// </summary>
    public void ScrollTo(float offsetX, float offsetY)
    {
        float clampedX = _horizontalScrollEnabled ? MathHelper.Clamp(offsetX, 0f, _maxScrollOffsetX) : 0f;
        float clampedY = _verticalScrollEnabled ? MathHelper.Clamp(offsetY, 0f, _maxScrollOffsetY) : 0f;

        _targetScrollOffsetX = clampedX;
        _targetScrollOffsetY = clampedY;

        ApplyScrollOffsets(clampedX, clampedY, wakeX: true, wakeY: true);
    }

    /// <summary>
    /// Smoothly animates scroll offsets toward (<paramref name="offsetX"/>, <paramref name="offsetY"/>)
    /// when <see cref="SmoothScrolling"/> is enabled, or jumps immediately when disabled.
    /// </summary>
    public void SmoothScrollTo(float offsetX, float offsetY)
    {
        float clampedX = _horizontalScrollEnabled ? MathHelper.Clamp(offsetX, 0f, _maxScrollOffsetX) : 0f;
        float clampedY = _verticalScrollEnabled ? MathHelper.Clamp(offsetY, 0f, _maxScrollOffsetY) : 0f;

        if (!_smoothScrolling || MacConfig.ReduceMotion || !MacConfig.AnimationEnabled)
        {
            ScrollTo(clampedX, clampedY);
            return;
        }

        bool wakeX = !MathHelper.Approximately(_targetScrollOffsetX, clampedX);
        bool wakeY = !MathHelper.Approximately(_targetScrollOffsetY, clampedY);

        _targetScrollOffsetX = clampedX;
        _targetScrollOffsetY = clampedY;

        if (wakeX) _horizontalScrollBar.WakeOverlay();
        if (wakeY) _scrollBar.WakeOverlay();
        InvalidateVisual();
    }

    /// <summary>
    /// Minimally adjusts horizontal and vertical scroll offsets so <paramref name="element"/> is visible
    /// inside this viewport, respecting <see cref="SmoothScrolling"/> and <see cref="MacConfig.ReduceMotion"/>.
    /// </summary>
    public void ScrollIntoView(MacElement element)
    {
        if (element == null || !IsVisible || Bounds.IsEmpty || element.Bounds.IsEmpty)
            return;

        if (!IsContentDescendant(element))
            return;

        MacRect viewport = Bounds.Deflate(Padding);
        if (viewport.IsEmpty)
            return;

        MacRect elemBounds = element.Bounds;
        bool useSmooth = ShouldUseSmoothScrolling;
        float baseX = (useSmooth && IsSmoothScrollActive) ? _targetScrollOffsetX : _scrollOffsetX;
        float baseY = (useSmooth && IsSmoothScrollActive) ? _targetScrollOffsetY : _scrollOffsetY;
        float nextX = baseX;
        float nextY = baseY;

        if (_horizontalScrollEnabled && _maxScrollOffsetX > 0.5f)
        {
            float elemContentLeft = (elemBounds.Left - viewport.Left) + _scrollOffsetX;
            float elemContentRight = elemContentLeft + elemBounds.Width;

            if (elemContentLeft < baseX && elemContentRight <= baseX + viewport.Width)
            {
                nextX = elemContentLeft;
            }
            else if (elemContentRight > baseX + viewport.Width && elemContentLeft >= baseX)
            {
                nextX = elemBounds.Width >= viewport.Width
                    ? elemContentLeft
                    : elemContentRight - viewport.Width;
            }

            nextX = MathHelper.Clamp(nextX, 0f, _maxScrollOffsetX);
        }

        if (_verticalScrollEnabled && _maxScrollOffsetY > 0.5f)
        {
            float elemContentTop = (elemBounds.Top - viewport.Top) + _scrollOffsetY;
            float elemContentBottom = elemContentTop + elemBounds.Height;

            if (elemContentTop < baseY && elemContentBottom <= baseY + viewport.Height)
            {
                nextY = elemContentTop;
            }
            else if (elemContentBottom > baseY + viewport.Height && elemContentTop >= baseY)
            {
                nextY = elemBounds.Height >= viewport.Height
                    ? elemContentTop
                    : elemContentBottom - viewport.Height;
            }

            nextY = MathHelper.Clamp(nextY, 0f, _maxScrollOffsetY);
        }

        bool changedX = !MathHelper.Approximately(nextX, baseX);
        bool changedY = !MathHelper.Approximately(nextY, baseY);
        if (!changedX && !changedY)
            return;

        if (useSmooth)
            SmoothScrollTo(nextX, nextY);
        else
            ScrollTo(nextX, nextY);
    }

    /// <inheritdoc />
    public void ScrollElementIntoView(MacElement element) => ScrollIntoView(element);

    private bool IsContentDescendant(MacElement element)
    {
        if (_content == null)
            return false;

        MacElement? cursor = element;
        while (cursor != null)
        {
            if (ReferenceEquals(cursor, _content))
                return true;
            if (ReferenceEquals(cursor, this))
                return false;
            cursor = cursor.Parent;
        }

        return false;
    }

    public override void OnScrollWheel(MacScrollEventArgs e)
    {
        if (!IsEnabled)
            return;

        float deltaX = e.DeltaX;
        float deltaY = e.DeltaY;

        // Shift + vertical wheel scrolls horizontally when HorizontalScrollEnabled is active
        bool shiftHeld = (e.Modifiers & MacKeyModifiers.Shift) != 0;
        if (shiftHeld && _horizontalScrollEnabled && Math.Abs(deltaX) < 0.001f && Math.Abs(deltaY) > 0.001f)
        {
            deltaX = deltaY;
            deltaY = 0f;
        }

        bool canScrollX = _horizontalScrollEnabled && _maxScrollOffsetX > 0.5f && Math.Abs(deltaX) > 0.001f;
        bool canScrollY = _verticalScrollEnabled && _maxScrollOffsetY > 0.5f && Math.Abs(deltaY) > 0.001f;

        if (!canScrollX && !canScrollY)
            return;

        if (ShouldUseSmoothScrolling)
        {
            bool consumedX = false;
            bool consumedY = false;

            if (canScrollX)
            {
                float prevTargetX = _targetScrollOffsetX;
                float nextTargetX = MathHelper.Clamp(_targetScrollOffsetX - deltaX * WheelStep, 0f, _maxScrollOffsetX);
                bool targetChangedX = !MathHelper.Approximately(prevTargetX, nextTargetX);
                bool momentumActiveX = Math.Abs(_targetScrollOffsetX - _scrollOffsetX) > SmoothSnapEpsilon;

                if (targetChangedX)
                {
                    _targetScrollOffsetX = nextTargetX;
                    _horizontalScrollBar.WakeOverlay();
                    consumedX = true;
                }
                else if (momentumActiveX)
                {
                    consumedX = true;
                }
            }

            if (canScrollY)
            {
                float prevTargetY = _targetScrollOffsetY;
                float nextTargetY = MathHelper.Clamp(_targetScrollOffsetY - deltaY * WheelStep, 0f, _maxScrollOffsetY);
                bool targetChangedY = !MathHelper.Approximately(prevTargetY, nextTargetY);
                bool momentumActiveY = Math.Abs(_targetScrollOffsetY - _scrollOffsetY) > SmoothSnapEpsilon;

                if (targetChangedY)
                {
                    _targetScrollOffsetY = nextTargetY;
                    _scrollBar.WakeOverlay();
                    consumedY = true;
                }
                else if (momentumActiveY)
                {
                    consumedY = true;
                }
            }

            if (consumedX || consumedY)
            {
                InvalidateVisual();
                e.Handled = true;
            }
            return;
        }

        float beforeX = _scrollOffsetX;
        float beforeY = _scrollOffsetY;
        float nextX = canScrollX ? _scrollOffsetX - deltaX * WheelStep : _scrollOffsetX;
        float nextY = canScrollY ? _scrollOffsetY - deltaY * WheelStep : _scrollOffsetY;
        ScrollTo(nextX, nextY);

        bool changedX = !MathHelper.Approximately(beforeX, _scrollOffsetX);
        bool changedY = !MathHelper.Approximately(beforeY, _scrollOffsetY);

        if (changedX || changedY)
        {
            e.Handled = true;
        }
    }

    public override void OnAnimationTick(double deltaTime)
    {
        _hasReceivedAnimationTick = true;

        if (double.IsNaN(deltaTime) || double.IsInfinity(deltaTime) || deltaTime <= 0.0)
            return;

        if (!IsSmoothScrollActive)
            return;

        if (MacConfig.ReduceMotion || !MacConfig.AnimationEnabled)
        {
            SnapSmoothScrollToTarget();
            return;
        }

        float dt = (float)Math.Min(deltaTime, 0.1);
        float alpha = 1f - (float)Math.Exp(-14.0 * dt);

        float nextX = Math.Abs(_targetScrollOffsetX - _scrollOffsetX) <= SmoothSnapEpsilon
            ? _targetScrollOffsetX
            : MathHelper.Lerp(_scrollOffsetX, _targetScrollOffsetX, alpha);
        float nextY = Math.Abs(_targetScrollOffsetY - _scrollOffsetY) <= SmoothSnapEpsilon
            ? _targetScrollOffsetY
            : MathHelper.Lerp(_scrollOffsetY, _targetScrollOffsetY, alpha);

        if (Math.Abs(_targetScrollOffsetX - nextX) <= SmoothSnapEpsilon)
            nextX = _targetScrollOffsetX;
        if (Math.Abs(_targetScrollOffsetY - nextY) <= SmoothSnapEpsilon)
            nextY = _targetScrollOffsetY;

        ApplyScrollOffsets(nextX, nextY, wakeX: false, wakeY: false);
    }

    public override MacElement? HitTest(MacPoint point)
    {
        if (!IsVisible || !IsHitTestVisible || Bounds.IsEmpty || !Bounds.Contains(point))
            return null;

        // Overlay scrollbars get hit priority over scrolled content
        if (_verticalScrollEnabled && _showScrollBar && _scrollBar.IsVisible && _scrollBar.CanScroll)
        {
            MacElement? barHit = _scrollBar.HitTest(point);
            if (barHit != null)
                return barHit;
        }

        if (_horizontalScrollEnabled && ShowHorizontalScrollBar && _horizontalScrollBar.IsVisible && _horizontalScrollBar.CanScroll)
        {
            MacElement? hBarHit = _horizontalScrollBar.HitTest(point);
            if (hBarHit != null)
                return hBarHit;
        }

        if (_content != null && _content.IsVisible)
        {
            MacElement? contentHit = _content.HitTest(point);
            if (contentHit != null)
                return contentHit;
        }

        return this;
    }

    protected override MacSize MeasureOverride(MacSize availableSize)
    {
        MacSize inner = availableSize.Deflate(Padding);
        float contentW = 0f;
        float contentH = 0f;

        if (_content != null && _content.IsVisible)
        {
            float measureW = _horizontalScrollEnabled ? float.PositiveInfinity : inner.Width;
            float measureH = _verticalScrollEnabled ? float.PositiveInfinity : inner.Height;
            MacSize measured = _content.Measure(new MacSize(measureW, measureH));
            contentW = measured.Width;
            contentH = measured.Height;
        }

        _contentExtentWidth = contentW;
        _contentExtentHeight = contentH;

        float desiredW = float.IsInfinity(inner.Width) ? contentW : inner.Width;
        float desiredH = float.IsInfinity(inner.Height) ? contentH : inner.Height;

        if (!float.IsInfinity(inner.Width))
        {
            _maxScrollOffsetX = _horizontalScrollEnabled ? Math.Max(0f, _contentExtentWidth - inner.Width) : 0f;
            _scrollOffsetX = MathHelper.Clamp(_scrollOffsetX, 0f, _maxScrollOffsetX);
            _targetScrollOffsetX = MathHelper.Clamp(_targetScrollOffsetX, 0f, _maxScrollOffsetX);
        }

        if (!float.IsInfinity(inner.Height))
        {
            _maxScrollOffsetY = _verticalScrollEnabled ? Math.Max(0f, _contentExtentHeight - inner.Height) : 0f;
            _scrollOffsetY = MathHelper.Clamp(_scrollOffsetY, 0f, _maxScrollOffsetY);
            _targetScrollOffsetY = MathHelper.Clamp(_targetScrollOffsetY, 0f, _maxScrollOffsetY);
        }

        _scrollBar.Measure(new MacSize(10f, desiredH));
        _horizontalScrollBar.Measure(new MacSize(desiredW, 10f));
        return new MacSize(desiredW + Padding.Horizontal, desiredH + Padding.Vertical);
    }

    protected override void ArrangeOverride(MacRect bounds)
    {
        MacRect inner = bounds.Deflate(Padding);

        if (_content != null && _content.IsVisible)
        {
            float measureW = _horizontalScrollEnabled ? float.PositiveInfinity : inner.Width;
            float measureH = _verticalScrollEnabled ? float.PositiveInfinity : inner.Height;
            MacSize measured = _content.Measure(new MacSize(measureW, measureH));
            _contentExtentWidth = measured.Width;
            _contentExtentHeight = measured.Height;
        }
        else
        {
            _contentExtentWidth = 0f;
            _contentExtentHeight = 0f;
        }

        _maxScrollOffsetX = _horizontalScrollEnabled ? Math.Max(0f, _contentExtentWidth - inner.Width) : 0f;
        _maxScrollOffsetY = _verticalScrollEnabled ? Math.Max(0f, _contentExtentHeight - inner.Height) : 0f;
        _scrollOffsetX = MathHelper.Clamp(_scrollOffsetX, 0f, _maxScrollOffsetX);
        _scrollOffsetY = MathHelper.Clamp(_scrollOffsetY, 0f, _maxScrollOffsetY);
        _targetScrollOffsetX = MathHelper.Clamp(_targetScrollOffsetX, 0f, _maxScrollOffsetX);
        _targetScrollOffsetY = MathHelper.Clamp(_targetScrollOffsetY, 0f, _maxScrollOffsetY);

        ArrangeContent(bounds);

        _suppressChildLayoutInvalidation = true;
        _syncingScrollBars = true;
        try
        {
            _scrollBar.ViewportSize = inner.Height;
            _scrollBar.ExtentSize = _verticalScrollEnabled ? _contentExtentHeight : inner.Height;
            _scrollBar.Offset = _scrollOffsetY;

            _horizontalScrollBar.ViewportSize = inner.Width;
            _horizontalScrollBar.ExtentSize = _horizontalScrollEnabled ? _contentExtentWidth : inner.Width;
            _horizontalScrollBar.Offset = _scrollOffsetX;

            bool verticalVisible = _verticalScrollEnabled && _showScrollBar && _scrollBar.CanScroll;
            bool horizontalVisible = _horizontalScrollEnabled && ShowHorizontalScrollBar && _horizontalScrollBar.CanScroll;

            _scrollBar.IsVisible = verticalVisible;
            _horizontalScrollBar.IsVisible = horizontalVisible;

            float cornerClearance = (verticalVisible && horizontalVisible) ? 12f : 0f;

            var vBarRect = new MacRect(
                bounds.Right - 11f,
                bounds.Top + 3f,
                10f,
                Math.Max(0f, bounds.Height - 6f - cornerClearance));
            if (verticalVisible && _scrollBar.IsMeasureDirty)
                _scrollBar.Measure(vBarRect.Size);
            _scrollBar.Arrange(vBarRect);

            var hBarRect = new MacRect(
                bounds.Left + 3f,
                bounds.Bottom - 11f,
                Math.Max(0f, bounds.Width - 6f - cornerClearance),
                10f);
            if (horizontalVisible && _horizontalScrollBar.IsMeasureDirty)
                _horizontalScrollBar.Measure(hBarRect.Size);
            _horizontalScrollBar.Arrange(hBarRect);
        }
        finally
        {
            _syncingScrollBars = false;
            _suppressChildLayoutInvalidation = false;
        }
    }

    private void ArrangeContent(MacRect bounds)
    {
        if (_content == null || !_content.IsVisible)
            return;

        MacRect inner = bounds.Deflate(Padding);
        float w = _horizontalScrollEnabled ? Math.Max(inner.Width, _contentExtentWidth) : inner.Width;
        float h = _verticalScrollEnabled ? Math.Max(inner.Height, _contentExtentHeight) : inner.Height;
        _content.Arrange(new MacRect(inner.X - _scrollOffsetX, inner.Y - _scrollOffsetY, w, h));
    }

    protected override void RenderChildren(IMacCanvas canvas)
    {
        MacRect inner = Bounds.Deflate(Padding);

        if (_content != null && _content.IsVisible && !inner.IsEmpty)
        {
            canvas.Save();
            try
            {
                canvas.ClipRect(inner);
                using (MacRenderCullContext.PushClipRect(inner))
                {
                    _content.Render(canvas);
                }
            }
            finally
            {
                canvas.Restore();
            }
        }

        if (_verticalScrollEnabled && _showScrollBar && _scrollBar.IsVisible && _scrollBar.CanScroll)
        {
            _scrollBar.Render(canvas);
        }

        if (_horizontalScrollEnabled && ShowHorizontalScrollBar && _horizontalScrollBar.IsVisible && _horizontalScrollBar.CanScroll)
        {
            _horizontalScrollBar.Render(canvas);
        }
    }

    private void ApplyScrollOffsets(float nextX, float nextY, bool wakeX, bool wakeY)
    {
        float clampedX = _horizontalScrollEnabled ? MathHelper.Clamp(nextX, 0f, _maxScrollOffsetX) : 0f;
        float clampedY = _verticalScrollEnabled ? MathHelper.Clamp(nextY, 0f, _maxScrollOffsetY) : 0f;

        bool changedX = !MathHelper.Approximately(_scrollOffsetX, clampedX);
        bool changedY = !MathHelper.Approximately(_scrollOffsetY, clampedY);

        if (!changedX && !changedY)
            return;

        _scrollOffsetX = clampedX;
        _scrollOffsetY = clampedY;

        _syncingScrollBars = true;
        try
        {
            if (changedX)
            {
                _horizontalScrollBar.Offset = _scrollOffsetX;
                if (wakeX) _horizontalScrollBar.WakeOverlay();
            }

            if (changedY)
            {
                _scrollBar.Offset = _scrollOffsetY;
                if (wakeY) _scrollBar.WakeOverlay();
            }
        }
        finally
        {
            _syncingScrollBars = false;
        }

        if (!Bounds.IsEmpty)
        {
            ArrangeContent(Bounds);
        }

        InvalidateVisual();
        if (changedY)
            Scrolled?.Invoke(_scrollOffsetY);
        ScrollOffsetChanged?.Invoke(_scrollOffsetX, _scrollOffsetY);
    }

    private void SnapSmoothScrollToTarget()
    {
        if (!IsSmoothScrollActive)
            return;
        ApplyScrollOffsets(_targetScrollOffsetX, _targetScrollOffsetY, wakeX: false, wakeY: false);
    }

    private void OnScrollBarOffsetChanged(float newOffset)
    {
        if (_syncingScrollBars)
            return;

        float clamped = _verticalScrollEnabled ? MathHelper.Clamp(newOffset, 0f, _maxScrollOffsetY) : 0f;
        _targetScrollOffsetY = clamped;
        if (MathHelper.Approximately(_scrollOffsetY, clamped))
            return;

        _scrollOffsetY = clamped;
        if (!Bounds.IsEmpty)
            ArrangeContent(Bounds);

        InvalidateVisual();
        Scrolled?.Invoke(_scrollOffsetY);
        ScrollOffsetChanged?.Invoke(_scrollOffsetX, _scrollOffsetY);
    }

    private void OnHorizontalScrollBarOffsetChanged(float newOffset)
    {
        if (_syncingScrollBars)
            return;

        float clamped = _horizontalScrollEnabled ? MathHelper.Clamp(newOffset, 0f, _maxScrollOffsetX) : 0f;
        _targetScrollOffsetX = clamped;
        if (MathHelper.Approximately(_scrollOffsetX, clamped))
            return;

        _scrollOffsetX = clamped;
        if (!Bounds.IsEmpty)
            ArrangeContent(Bounds);

        InvalidateVisual();
        ScrollOffsetChanged?.Invoke(_scrollOffsetX, _scrollOffsetY);
    }
}
