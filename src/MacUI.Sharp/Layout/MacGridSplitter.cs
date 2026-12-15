using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Animation;
using MacUI.Sharp.Compatibility;
using MacUI.Sharp.Core;
using MacUI.Sharp.Facades;
using MacUI.Sharp.Primitives;
using MacUI.Sharp.Theme;

namespace MacUI.Sharp.Layout;

/// <summary>
/// Specifies whether a <see cref="MacGridSplitter"/> resizes adjacent columns or rows of its parent <see cref="MacGrid"/>.
/// </summary>
public enum MacGridResizeDirection
{
    /// <summary>
    /// Automatically determines the resize axis from the splitter's placement in its parent <see cref="MacGrid"/>
    /// and its arranged aspect ratio (resolves to <see cref="Columns"/> when placed in a narrow column or when
    /// <c>Height &gt;= Width</c>, otherwise <see cref="Rows"/>).
    /// </summary>
    Auto = 0,

    /// <summary>
    /// Resizes the columns immediately preceding and following the splitter.
    /// </summary>
    Columns = 1,

    /// <summary>
    /// Resizes the rows immediately preceding and following the splitter.
    /// </summary>
    Rows = 2
}

/// <summary>
/// Interactive draggable separator for <see cref="MacGrid"/> that resizes adjacent columns or rows
/// via pointer dragging or keyboard arrow keys while respecting each track's <see cref="MacGridTrackDefinition.MinLength"/>
/// and <see cref="MacGridTrackDefinition.MaxLength"/> constraints.
/// </summary>
public class MacGridSplitter : MacElement
{
    private const float DefaultSplitterThickness = 6f;
    private const float DefaultSplitterCrossLength = 24f;
    private const float NarrowTrackThreshold = 24f;
    private const float MinStarWeight = 0.0001f;
    private const float DeltaEpsilon = 0.0001f;

    private readonly SpringAnimation _highlightSpring = new(MacSprings.Smooth, 0.0);

    private MacGridResizeDirection _resizeDirection = MacGridResizeDirection.Auto;
    private float _keyboardIncrement = 10f;
    private float _dragIncrement = 1f;
    private bool _showGripPill = true;
    private bool _isPointerOver;

    // Active pointer drag session state
    private MacGridResizeDirection _dragDirection = MacGridResizeDirection.Columns;
    private float _dragStartCoord;
    private float _lastAppliedDragDelta;
    private MacGrid? _dragGrid;
    private MacGridTrackDefinition? _dragPrevTrack;
    private MacGridTrackDefinition? _dragNextTrack;
    private MacGridLength _dragStartPrevLength;
    private MacGridLength _dragStartNextLength;
    private float _dragStartPrevSize;
    private float _dragStartNextSize;
    private float _dragOtherUnlockedStarWeight;
    private float _dragOtherUnlockedStarPixels;

    /// <summary>
    /// Raised whenever a non-zero resize delta (in DIPs) is applied to adjacent tracks via pointer dragging or keyboard arrows.
    /// </summary>
    public event Action<float>? DragDeltaApplied;

    /// <summary>
    /// Initializes a new <see cref="MacGridSplitter"/> with keyboard focus and default accessibility metadata enabled.
    /// </summary>
    public MacGridSplitter()
    {
        IsFocusable = true;
        Name = "Grid Splitter";
        Cursor = MacCursorType.ResizeHorizontal;
    }

    /// <summary>
    /// Controls whether this splitter resizes columns, rows, or automatically infers the axis.
    /// Defaults to <see cref="MacGridResizeDirection.Auto"/>.
    /// </summary>
    public MacGridResizeDirection ResizeDirection
    {
        get => _resizeDirection;
        set
        {
            if (_resizeDirection == value)
                return;

            _resizeDirection = value;
            UpdateCursor();
            InvalidateMeasure();
            InvalidateVisual();
        }
    }

    /// <summary>
    /// Gets the resolved concrete resize axis (<see cref="MacGridResizeDirection.Columns"/> or <see cref="MacGridResizeDirection.Rows"/>).
    /// </summary>
    public MacGridResizeDirection EffectiveResizeDirection => ResolveResizeDirection();

    /// <summary>
    /// Distance in DIPs moved per arrow key press when this splitter has keyboard focus (default <c>10</c>).
    /// </summary>
    public float KeyboardIncrement
    {
        get => _keyboardIncrement;
        set => _keyboardIncrement = (float.IsNaN(value) || float.IsInfinity(value))
            ? 10f
            : Math.Max(0.1f, value);
    }

    /// <summary>
    /// Minimum drag snap increment in DIPs applied during pointer dragging (default <c>1</c>; set to <c>0</c> for continuous resizing).
    /// </summary>
    public float DragIncrement
    {
        get => _dragIncrement;
        set => _dragIncrement = (float.IsNaN(value) || float.IsInfinity(value))
            ? 1f
            : Math.Max(0f, value);
    }

    /// <summary>
    /// Gets whether the user is currently dragging this splitter with the pointer.
    /// </summary>
    public bool IsDragging { get; private set; }

    /// <summary>
    /// Controls whether the centered Apple pill grip indicator is rendered over the hairline separator (default <see langword="true"/>).
    /// </summary>
    public bool ShowGripPill
    {
        get => _showGripPill;
        set
        {
            if (_showGripPill == value)
                return;

            _showGripPill = value;
            InvalidateVisual();
        }
    }

    /// <summary>
    /// Gets a value indicating whether the hover/drag highlight spring or base element has an active animation.
    /// </summary>
    public override bool HasActiveAnimation => !_highlightSpring.IsSettled || base.HasActiveAnimation;

    /// <summary>
    /// Advances the hover/focus/drag highlight spring animation by <paramref name="deltaTime"/> seconds.
    /// </summary>
    /// <param name="deltaTime">Elapsed frame time in seconds.</param>
    public override void OnAnimationTick(double deltaTime)
    {
        if (MacConfig.ReduceMotion || !MacConfig.AnimationEnabled)
        {
            if (!_highlightSpring.IsSettled)
            {
                _highlightSpring.SnapTo(ComputeHighlightTarget());
                InvalidateVisual();
            }
            return;
        }

        double previous = _highlightSpring.Value;
        bool stepped = _highlightSpring.Step(deltaTime);
        if (stepped || !MathHelper.Approximately(previous, _highlightSpring.Value))
        {
            InvalidateVisual();
        }
    }

    /// <summary>
    /// Returns the accessibility role exposed for this grid splitter.
    /// </summary>
    /// <returns><see cref="MacAccessibilityRole.Custom"/>.</returns>
    public override MacAccessibilityRole GetAccessibilityRole() => MacAccessibilityRole.Custom;

    /// <summary>
    /// Returns the accessibility name for this grid splitter, falling back to <see cref="MacElement.Name"/> or <c>"Grid Splitter"</c>.
    /// </summary>
    /// <returns>A non-empty accessibility display name.</returns>
    public override string GetAccessibilityName()
    {
        if (!string.IsNullOrEmpty(AccessibilityName))
            return AccessibilityName!;

        return !string.IsNullOrEmpty(Name) ? Name! : "Grid Splitter";
    }

    /// <inheritdoc />
    protected override void OnAttachedToVisualTree()
    {
        base.OnAttachedToVisualTree();
        UpdateCursor();
        UpdateHighlightTarget(snap: true);
    }

    /// <inheritdoc />
    protected override void OnDetachedFromVisualTree()
    {
        base.OnDetachedFromVisualTree();
        ResetDragState();
        _isPointerOver = false;
        UpdateHighlightTarget(snap: true);
    }

    /// <inheritdoc />
    protected override void OnVisibilityChanged(bool isVisible)
    {
        base.OnVisibilityChanged(isVisible);
        if (!isVisible)
        {
            ResetDragState();
            _isPointerOver = false;
            UpdateHighlightTarget(snap: true);
        }
    }

    /// <inheritdoc />
    protected override MacSize MeasureOverride(MacSize availableSize)
    {
        UpdateCursor();
        bool isColumns = ResolveResizeDirection() == MacGridResizeDirection.Columns;

        if (isColumns)
        {
            float defaultW = DefaultSplitterThickness + Padding.Horizontal;
            float w = (float.IsInfinity(availableSize.Width) || float.IsNaN(availableSize.Width))
                ? defaultW
                : Math.Min(availableSize.Width, defaultW);
            float h = (float.IsInfinity(availableSize.Height) || float.IsNaN(availableSize.Height))
                ? DefaultSplitterCrossLength + Padding.Vertical
                : availableSize.Height;
            return new MacSize(Math.Max(0f, w), Math.Max(0f, h));
        }
        else
        {
            float defaultH = DefaultSplitterThickness + Padding.Vertical;
            float w = (float.IsInfinity(availableSize.Width) || float.IsNaN(availableSize.Width))
                ? DefaultSplitterCrossLength + Padding.Horizontal
                : availableSize.Width;
            float h = (float.IsInfinity(availableSize.Height) || float.IsNaN(availableSize.Height))
                ? defaultH
                : Math.Min(availableSize.Height, defaultH);
            return new MacSize(Math.Max(0f, w), Math.Max(0f, h));
        }
    }

    /// <inheritdoc />
    protected override void ArrangeOverride(MacRect bounds)
    {
        base.ArrangeOverride(bounds);
        UpdateCursor();
    }

    /// <summary>
    /// Updates hover state, resize cursor, and highlight animation when the pointer enters this splitter.
    /// </summary>
    /// <param name="e">The pointer event arguments.</param>
    public override void OnPointerEntered(MacPointerEventArgs e)
    {
        _isPointerOver = true;
        UpdateCursor();
        UpdateHighlightTarget();
        InvalidateVisual();
    }

    /// <summary>
    /// Clears hover state and updates the highlight animation when the pointer leaves this splitter.
    /// </summary>
    /// <param name="e">The pointer event arguments.</param>
    public override void OnPointerExited(MacPointerEventArgs e)
    {
        _isPointerOver = false;
        UpdateHighlightTarget();
        InvalidateVisual();
    }

    /// <summary>
    /// Begins an interactive resize drag session on left-button press and snapshots adjacent <see cref="MacGrid"/> tracks.
    /// </summary>
    /// <param name="e">The pointer press event arguments.</param>
    public override void OnPointerPressed(MacPointerEventArgs e)
    {
        if (e == null || e.Button != MacPointerButton.Left || !IsEffectivelyEnabled)
            return;

        MacGridResizeDirection direction = ResolveResizeDirection();
        float startCoord = direction == MacGridResizeDirection.Columns ? e.Position.X : e.Position.Y;
        if (float.IsNaN(startCoord) || float.IsInfinity(startCoord))
            return;

        IsDragging = true;
        _dragDirection = direction;
        _dragStartCoord = startCoord;
        _lastAppliedDragDelta = 0f;
        _dragGrid = null;
        _dragPrevTrack = null;
        _dragNextTrack = null;
        _dragOtherUnlockedStarWeight = 0f;
        _dragOtherUnlockedStarPixels = 0f;

        if (Parent is MacGrid grid &&
            TryGetAdjacentTracks(grid, direction, out IReadOnlyList<MacGridTrackDefinition> tracks, out int prevIndex, out int nextIndex))
        {
            MacGridTrackDefinition prevTrack = tracks[prevIndex];
            MacGridTrackDefinition nextTrack = tracks[nextIndex];

            EstimateTrackSizes(grid, tracks, prevIndex, nextIndex, out float prevSize, out float nextSize);

            _dragGrid = grid;
            _dragPrevTrack = prevTrack;
            _dragNextTrack = nextTrack;
            _dragStartPrevLength = prevTrack.Length;
            _dragStartNextLength = nextTrack.Length;
            _dragStartPrevSize = prevSize;
            _dragStartNextSize = nextSize;

            if (_dragStartPrevLength.IsStar != _dragStartNextLength.IsStar)
            {
                int starIndex = _dragStartPrevLength.IsStar ? prevIndex : nextIndex;
                ComputeOtherUnlockedStarTotals(
                    tracks,
                    starIndex,
                    out _dragOtherUnlockedStarWeight,
                    out _dragOtherUnlockedStarPixels);
            }
        }

        UpdateCursor();
        UpdateHighlightTarget();
        e.Handled = true;
        InvalidateVisual();
    }

    /// <summary>
    /// Applies quantized, min/max-clamped resize deltas to adjacent <see cref="MacGrid"/> tracks while dragging.
    /// </summary>
    /// <param name="e">The pointer move event arguments.</param>
    public override void OnPointerMoved(MacPointerEventArgs e)
    {
        if (e == null)
            return;

        if (!IsDragging)
        {
            UpdateCursor();
            return;
        }

        if (!IsEffectivelyEnabled)
        {
            ResetDragState();
            UpdateHighlightTarget();
            InvalidateVisual();
            return;
        }

        if (_dragGrid != null &&
            ReferenceEquals(_dragGrid, Parent) &&
            _dragPrevTrack != null &&
            _dragNextTrack != null)
        {
            float coord = _dragDirection == MacGridResizeDirection.Columns ? e.Position.X : e.Position.Y;
            if (!float.IsNaN(coord) && !float.IsInfinity(coord))
            {
                float rawDelta = coord - _dragStartCoord;
                float quantizedDelta = _dragIncrement > DeltaEpsilon
                    ? (float)(Math.Round((double)rawDelta / _dragIncrement, MidpointRounding.AwayFromZero) * _dragIncrement)
                    : rawDelta;

                float clampedDelta = ClampResizeDelta(
                    quantizedDelta,
                    _dragStartPrevSize,
                    _dragStartNextSize,
                    _dragPrevTrack,
                    _dragNextTrack);

                float stepDelta = clampedDelta - _lastAppliedDragDelta;
                if (Math.Abs(stepDelta) > DeltaEpsilon)
                {
                    ApplyTrackLengths(
                        _dragGrid,
                        _dragPrevTrack,
                        _dragNextTrack,
                        _dragStartPrevLength,
                        _dragStartNextLength,
                        _dragStartPrevSize,
                        _dragStartNextSize,
                        clampedDelta,
                        _dragOtherUnlockedStarWeight,
                        _dragOtherUnlockedStarPixels);

                    _lastAppliedDragDelta = clampedDelta;
                    DragDeltaApplied?.Invoke(stepDelta);
                }
            }
        }

        UpdateCursor();
        e.Handled = true;
    }

    /// <summary>
    /// Completes the active pointer drag session and updates cursor and highlight state.
    /// </summary>
    /// <param name="e">The pointer release event arguments.</param>
    public override void OnPointerReleased(MacPointerEventArgs e)
    {
        if (!IsDragging)
            return;

        ResetDragState();
        UpdateCursor();
        UpdateHighlightTarget();
        if (e != null)
            e.Handled = true;
        InvalidateVisual();
    }

    /// <summary>
    /// Resets drag and hover state cleanly when pointer capture is revoked.
    /// </summary>
    public override void OnPointerCaptureLost()
    {
        base.OnPointerCaptureLost();
        bool changed = IsDragging || _isPointerOver;
        ResetDragState();
        _isPointerOver = false;
        UpdateCursor();
        UpdateHighlightTarget();
        if (changed)
            InvalidateVisual();
    }

    /// <summary>
    /// Updates highlight appearance when keyboard focus enters or leaves this splitter.
    /// </summary>
    /// <param name="isFocused"><see langword="true"/> if this splitter gained focus; <see langword="false"/> if it lost focus.</param>
    public override void OnFocusChanged(bool isFocused)
    {
        base.OnFocusChanged(isFocused);
        UpdateHighlightTarget();
        InvalidateVisual();
    }

    /// <summary>
    /// Handles directional arrow keys to resize adjacent tracks by <see cref="KeyboardIncrement"/>,
    /// and <see cref="MacKey.Escape"/> to cancel an active drag and restore original track lengths.
    /// </summary>
    /// <param name="e">The key down event arguments.</param>
    public override void OnKeyDown(MacKeyEventArgs e)
    {
        if (e == null || !IsEffectivelyEnabled)
            return;

        if (e.Key == MacKey.Escape && IsDragging)
        {
            CancelActiveDragAndRestore();
            e.Handled = true;
            return;
        }

        MacGridResizeDirection direction = ResolveResizeDirection();
        float delta = 0f;

        if (direction == MacGridResizeDirection.Columns)
        {
            if (e.Key == MacKey.Left)
                delta = -_keyboardIncrement;
            else if (e.Key == MacKey.Right)
                delta = _keyboardIncrement;
            else
                return;
        }
        else
        {
            if (e.Key == MacKey.Up)
                delta = -_keyboardIncrement;
            else if (e.Key == MacKey.Down)
                delta = _keyboardIncrement;
            else
                return;
        }

        ApplyIncrementalResize(direction, delta);
        e.Handled = true;
    }

    /// <inheritdoc />
    protected override void OnRender(IMacCanvas canvas)
    {
        if (canvas == null)
            return;

        MacRect inner = Bounds.Deflate(Padding);
        if (inner.IsEmpty)
            return;

        MacTheme theme = EffectiveTheme;
        bool isColumns = ResolveResizeDirection() == MacGridResizeDirection.Columns;
        double highlight = (!IsAttachedToVisualTree || MacConfig.ReduceMotion || !MacConfig.AnimationEnabled)
            ? ComputeHighlightTarget()
            : MathHelper.Clamp(_highlightSpring.Value, 0.0, 1.0);

        if (IsFocused && IsEffectivelyEnabled && ShowFocusRing)
        {
            float focusRadius = Math.Min(3f, Math.Min(inner.Width, inner.Height) * 0.5f);
            DrawFocusRing(canvas, inner, focusRadius);
        }

        MacColor hoverLine = theme.IsLiquidGlass
            ? MacColor.Lerp(theme.BorderHigh, theme.AccentColor.WithOpacity(0.65), 0.35)
            : theme.BorderHigh;
        MacColor activeLine = theme.AccentColor.WithOpacity(0.85);
        MacColor lineColor = highlight <= 0.55
            ? MacColor.Lerp(theme.SeparatorColor, hoverLine, highlight / 0.55)
            : MacColor.Lerp(hoverLine, activeLine, (highlight - 0.55) / 0.45);

        float lineThickness = 1f + (float)(highlight * 0.5);
        if (isColumns)
        {
            float centerX = inner.CenterX;
            canvas.DrawLine(
                new MacPoint(centerX, inner.Top),
                new MacPoint(centerX, inner.Bottom),
                ApplyElementOpacity(lineColor),
                lineThickness,
                roundCap: false);
        }
        else
        {
            float centerY = inner.CenterY;
            canvas.DrawLine(
                new MacPoint(inner.Left, centerY),
                new MacPoint(inner.Right, centerY),
                ApplyElementOpacity(lineColor),
                lineThickness,
                roundCap: false);
        }

        if (!_showGripPill)
            return;

        MacColor restGrip = theme.TertiaryLabelColor.WithOpacity(theme.IsDark ? 0.42 : 0.36);
        MacColor hoverGrip = theme.IsLiquidGlass
            ? theme.AccentColor.WithOpacity(0.62)
            : theme.SecondaryLabelColor.WithOpacity(0.72);
        MacColor activeGrip = theme.AccentColor;

        MacColor gripFill = highlight <= 0.55
            ? MacColor.Lerp(restGrip, hoverGrip, highlight / 0.55)
            : MacColor.Lerp(hoverGrip, activeGrip, (highlight - 0.55) / 0.45);

        if (isColumns)
        {
            float maxLen = Math.Max(0f, inner.Height - 8f);
            if (maxLen < 6f)
                return;

            float gripH = Math.Min(maxLen, Math.Min(32f, Math.Max(14f, inner.Height * 0.16f)));
            float gripW = Math.Min(inner.Width, 2.5f + (float)(highlight * 1.0));
            if (gripW <= 0.5f)
                return;

            MacRect gripRect = new(
                inner.CenterX - gripW * 0.5f,
                inner.CenterY - gripH * 0.5f,
                gripW,
                gripH);

            canvas.DrawRoundRect(
                gripRect,
                new MacCornerRadius(gripW * 0.5f),
                new MacSolidBrush(ApplyElementOpacity(gripFill)),
                squircle: false);
        }
        else
        {
            float maxLen = Math.Max(0f, inner.Width - 8f);
            if (maxLen < 6f)
                return;

            float gripW = Math.Min(maxLen, Math.Min(32f, Math.Max(14f, inner.Width * 0.16f)));
            float gripH = Math.Min(inner.Height, 2.5f + (float)(highlight * 1.0));
            if (gripH <= 0.5f)
                return;

            MacRect gripRect = new(
                inner.CenterX - gripW * 0.5f,
                inner.CenterY - gripH * 0.5f,
                gripW,
                gripH);

            canvas.DrawRoundRect(
                gripRect,
                new MacCornerRadius(gripH * 0.5f),
                new MacSolidBrush(ApplyElementOpacity(gripFill)),
                squircle: false);
        }
    }

    private MacGridResizeDirection ResolveResizeDirection()
    {
        if (_resizeDirection != MacGridResizeDirection.Auto)
            return _resizeDirection;

        if (Parent is MacGrid grid)
        {
            int col = grid.GetColumn(this);
            int colSpan = grid.GetColumnSpan(this);
            int row = grid.GetRow(this);
            int rowSpan = grid.GetRowSpan(this);

            bool canResizeColumns = col > 0 && col + colSpan < grid.ColumnDefinitions.Count;
            bool canResizeRows = row > 0 && row + rowSpan < grid.RowDefinitions.Count;

            if (canResizeColumns && !canResizeRows)
                return MacGridResizeDirection.Columns;

            if (canResizeRows && !canResizeColumns)
                return MacGridResizeDirection.Rows;

            if (canResizeColumns && canResizeRows)
            {
                bool narrowCol = colSpan == 1 && IsNarrowSplitterTrack(grid.ColumnDefinitions[col]);
                bool narrowRow = rowSpan == 1 && IsNarrowSplitterTrack(grid.RowDefinitions[row]);

                if (narrowCol && !narrowRow)
                    return MacGridResizeDirection.Columns;

                if (narrowRow && !narrowCol)
                    return MacGridResizeDirection.Rows;
            }
        }

        if (!Bounds.IsEmpty)
            return Bounds.Height >= Bounds.Width
                ? MacGridResizeDirection.Columns
                : MacGridResizeDirection.Rows;

        if (Width.HasValue && Height.HasValue)
            return Height.Value >= Width.Value
                ? MacGridResizeDirection.Columns
                : MacGridResizeDirection.Rows;

        if (Width.HasValue && !Height.HasValue)
            return MacGridResizeDirection.Columns;

        if (Height.HasValue && !Width.HasValue)
            return MacGridResizeDirection.Rows;

        return MacGridResizeDirection.Columns;
    }

    private static bool IsNarrowSplitterTrack(MacGridTrackDefinition definition)
    {
        if (definition.Length.IsPixel)
            return definition.Length.Value <= NarrowTrackThreshold;

        if (definition.Length.IsAuto)
            return definition.ActualLength <= 0f || definition.ActualLength <= NarrowTrackThreshold;

        return definition.ActualLength > 0f && definition.ActualLength <= NarrowTrackThreshold;
    }

    private void UpdateCursor()
    {
        MacGridResizeDirection direction = IsDragging ? _dragDirection : ResolveResizeDirection();
        Cursor = direction == MacGridResizeDirection.Rows
            ? MacCursorType.ResizeVertical
            : MacCursorType.ResizeHorizontal;
    }

    private double ComputeHighlightTarget()
    {
        if (!IsEffectivelyEnabled)
            return 0.0;

        if (IsDragging)
            return 1.0;

        if (IsFocused)
            return 0.75;

        if (IsHovered || _isPointerOver)
            return 0.55;

        return 0.0;
    }

    private void UpdateHighlightTarget(bool snap = false)
    {
        double target = ComputeHighlightTarget();
        bool shouldSnap = snap ||
                          !IsAttachedToVisualTree ||
                          MacConfig.ReduceMotion ||
                          !MacConfig.AnimationEnabled;

        if (shouldSnap)
            _highlightSpring.SnapTo(target);
        else
            _highlightSpring.SetTarget(target);
    }

    private void ResetDragState()
    {
        IsDragging = false;
        _dragStartCoord = 0f;
        _lastAppliedDragDelta = 0f;
        _dragGrid = null;
        _dragPrevTrack = null;
        _dragNextTrack = null;
        _dragOtherUnlockedStarWeight = 0f;
        _dragOtherUnlockedStarPixels = 0f;
    }

    private void CancelActiveDragAndRestore()
    {
        MacGrid? grid = _dragGrid;
        MacGridTrackDefinition? prevTrack = _dragPrevTrack;
        MacGridTrackDefinition? nextTrack = _dragNextTrack;
        MacGridLength originalPrev = _dragStartPrevLength;
        MacGridLength originalNext = _dragStartNextLength;
        float appliedBeforeCancel = _lastAppliedDragDelta;

        ResetDragState();
        UpdateCursor();
        UpdateHighlightTarget();

        if (grid != null && ReferenceEquals(grid, Parent) && prevTrack != null && nextTrack != null)
        {
            prevTrack.Length = originalPrev;
            nextTrack.Length = originalNext;
            grid.InvalidateMeasure();
            grid.InvalidateArrange();
            grid.InvalidateVisual();

            if (Math.Abs(appliedBeforeCancel) > DeltaEpsilon)
                DragDeltaApplied?.Invoke(-appliedBeforeCancel);
        }

        InvalidateVisual();
    }

    private bool ApplyIncrementalResize(MacGridResizeDirection direction, float requestedDelta)
    {
        if (Math.Abs(requestedDelta) <= DeltaEpsilon || Parent is not MacGrid grid)
            return false;

        if (!TryGetAdjacentTracks(grid, direction, out IReadOnlyList<MacGridTrackDefinition> tracks, out int prevIndex, out int nextIndex))
            return false;

        MacGridTrackDefinition prevTrack = tracks[prevIndex];
        MacGridTrackDefinition nextTrack = tracks[nextIndex];
        MacGridLength prevLength = prevTrack.Length;
        MacGridLength nextLength = nextTrack.Length;

        EstimateTrackSizes(grid, tracks, prevIndex, nextIndex, out float prevSize, out float nextSize);

        float clampedDelta = ClampResizeDelta(requestedDelta, prevSize, nextSize, prevTrack, nextTrack);
        if (Math.Abs(clampedDelta) <= DeltaEpsilon)
            return false;

        float otherUnlockedStarWeight = 0f;
        float otherUnlockedStarPixels = 0f;
        if (prevLength.IsStar != nextLength.IsStar)
        {
            int starIndex = prevLength.IsStar ? prevIndex : nextIndex;
            ComputeOtherUnlockedStarTotals(tracks, starIndex, out otherUnlockedStarWeight, out otherUnlockedStarPixels);
        }

        ApplyTrackLengths(
            grid,
            prevTrack,
            nextTrack,
            prevLength,
            nextLength,
            prevSize,
            nextSize,
            clampedDelta,
            otherUnlockedStarWeight,
            otherUnlockedStarPixels);

        DragDeltaApplied?.Invoke(clampedDelta);
        return true;
    }

    private bool TryGetAdjacentTracks(
        MacGrid grid,
        MacGridResizeDirection direction,
        out IReadOnlyList<MacGridTrackDefinition> tracks,
        out int prevIndex,
        out int nextIndex)
    {
        if (direction == MacGridResizeDirection.Columns)
        {
            tracks = grid.ColumnDefinitions;
            int col = grid.GetColumn(this);
            int span = grid.GetColumnSpan(this);
            prevIndex = col - 1;
            nextIndex = col + span;
        }
        else
        {
            tracks = grid.RowDefinitions;
            int row = grid.GetRow(this);
            int span = grid.GetRowSpan(this);
            prevIndex = row - 1;
            nextIndex = row + span;
        }

        return prevIndex >= 0 && nextIndex > prevIndex && nextIndex < tracks.Count;
    }

    private static void EstimateTrackSizes(
        MacGrid grid,
        IReadOnlyList<MacGridTrackDefinition> tracks,
        int prevIndex,
        int nextIndex,
        out float prevSize,
        out float nextSize)
    {
        MacGridTrackDefinition prevTrack = tracks[prevIndex];
        MacGridTrackDefinition nextTrack = tracks[nextIndex];

        if (grid.Bounds.IsEmpty)
        {
            prevSize = EstimateUnarrangedTrackSize(prevTrack);
            nextSize = EstimateUnarrangedTrackSize(nextTrack);
            return;
        }

        if (!grid.IsArrangeDirty)
        {
            prevSize = prevTrack.ActualLength;
            nextSize = nextTrack.ActualLength;
            return;
        }

        if (prevTrack.Length.IsStar && nextTrack.Length.IsStar)
        {
            float pairTotal = prevTrack.ActualLength + nextTrack.ActualLength;
            float weightSum = prevTrack.Length.Value + nextTrack.Length.Value;
            if (pairTotal > DeltaEpsilon && weightSum > DeltaEpsilon)
            {
                prevSize = pairTotal * (prevTrack.Length.Value / weightSum);
                nextSize = Math.Max(0f, pairTotal - prevSize);
                return;
            }
        }
        else if (prevTrack.Length.IsPixel && nextTrack.Length.IsPixel)
        {
            prevSize = ClampToTrackLimits(prevTrack, prevTrack.Length.Value);
            nextSize = ClampToTrackLimits(nextTrack, nextTrack.Length.Value);
            return;
        }
        else if (prevTrack.Length.IsPixel && nextTrack.Length.IsStar)
        {
            prevSize = ClampToTrackLimits(prevTrack, prevTrack.Length.Value);
            float prevShift = prevSize - prevTrack.ActualLength;
            nextSize = Math.Max(0f, nextTrack.ActualLength - prevShift);
            return;
        }
        else if (prevTrack.Length.IsStar && nextTrack.Length.IsPixel)
        {
            nextSize = ClampToTrackLimits(nextTrack, nextTrack.Length.Value);
            float nextShift = nextSize - nextTrack.ActualLength;
            prevSize = Math.Max(0f, prevTrack.ActualLength - nextShift);
            return;
        }

        prevSize = prevTrack.Length.IsPixel
            ? ClampToTrackLimits(prevTrack, prevTrack.Length.Value)
            : prevTrack.ActualLength;
        nextSize = nextTrack.Length.IsPixel
            ? ClampToTrackLimits(nextTrack, nextTrack.Length.Value)
            : nextTrack.ActualLength;
    }

    private static float EstimateUnarrangedTrackSize(MacGridTrackDefinition track)
    {
        if (track.ActualLength > 0f)
            return track.ActualLength;

        if (track.Length.IsPixel)
            return ClampToTrackLimits(track, track.Length.Value);

        if (track.Length.IsStar)
            return ClampToTrackLimits(track, track.Length.Value * 100f);

        if (track.MinLength > 0f)
            return track.MinLength;

        return 0f;
    }

    private static float ClampToTrackLimits(MacGridTrackDefinition track, float size)
    {
        float min = track.MinLength;
        float max = Math.Max(min, track.MaxLength);
        float clamped = Math.Max(min, size);
        if (!float.IsPositiveInfinity(max) && clamped > max)
            clamped = max;
        return Math.Max(0f, clamped);
    }

    private static float ClampResizeDelta(
        float requestedDelta,
        float prevStart,
        float nextStart,
        MacGridTrackDefinition prevTrack,
        MacGridTrackDefinition nextTrack)
    {
        float prevMin = prevTrack.MinLength;
        float prevMax = Math.Max(prevMin, prevTrack.MaxLength);
        float nextMin = nextTrack.MinLength;
        float nextMax = Math.Max(nextMin, nextTrack.MaxLength);

        float lowPrev = prevMin - prevStart;
        float lowNext = float.IsPositiveInfinity(nextMax)
            ? float.NegativeInfinity
            : nextStart - nextMax;
        float allowedNegative = Math.Min(0f, Math.Max(lowPrev, lowNext));

        float highNext = nextStart - nextMin;
        float highPrev = float.IsPositiveInfinity(prevMax)
            ? float.PositiveInfinity
            : prevMax - prevStart;
        float allowedPositive = Math.Max(0f, Math.Min(highNext, highPrev));

        return MathHelper.Clamp(requestedDelta, allowedNegative, allowedPositive);
    }

    private static void ComputeOtherUnlockedStarTotals(
        IReadOnlyList<MacGridTrackDefinition> tracks,
        int excludedStarIndex,
        out float totalWeight,
        out float totalPixels)
    {
        totalWeight = 0f;
        totalPixels = 0f;

        for (int i = 0; i < tracks.Count; i++)
        {
            if (i == excludedStarIndex)
                continue;

            MacGridTrackDefinition track = tracks[i];
            if (!track.Length.IsStar)
                continue;

            float actual = track.ActualLength;
            float min = track.MinLength;
            float max = Math.Max(min, track.MaxLength);
            bool lockedAtMin = actual <= min + 0.01f && min > 0f;
            bool lockedAtMax = !float.IsPositiveInfinity(max) && actual >= max - 0.01f;
            if (lockedAtMin || lockedAtMax)
                continue;

            totalWeight += track.Length.Value;
            totalPixels += actual;
        }
    }

    private static void ApplyTrackLengths(
        MacGrid grid,
        MacGridTrackDefinition prevTrack,
        MacGridTrackDefinition nextTrack,
        MacGridLength prevStartLength,
        MacGridLength nextStartLength,
        float prevStartSize,
        float nextStartSize,
        float clampedDelta,
        float otherUnlockedStarWeight,
        float otherUnlockedStarPixels)
    {
        float prevTarget = Math.Max(0f, prevStartSize + clampedDelta);
        float nextTarget = Math.Max(0f, nextStartSize - clampedDelta);

        if (prevStartLength.IsStar && nextStartLength.IsStar)
        {
            float totalPixels = prevStartSize + nextStartSize;
            float totalWeight = prevStartLength.Value + nextStartLength.Value;

            if (totalPixels > DeltaEpsilon && totalWeight > MinStarWeight * 2f)
            {
                float prevRatio = MathHelper.Clamp(prevTarget / totalPixels, 0f, 1f);
                float newPrevWeight = MathHelper.Clamp(
                    totalWeight * prevRatio,
                    MinStarWeight,
                    Math.Max(MinStarWeight, totalWeight - MinStarWeight));
                float newNextWeight = Math.Max(MinStarWeight, totalWeight - newPrevWeight);

                prevTrack.Length = MacGridLength.Star(newPrevWeight);
                nextTrack.Length = MacGridLength.Star(newNextWeight);
            }
            else
            {
                prevTrack.Length = MacGridLength.Pixels(prevTarget);
                nextTrack.Length = MacGridLength.Pixels(nextTarget);
            }
        }
        else if (prevStartLength.IsStar)
        {
            nextTrack.Length = MacGridLength.Pixels(nextTarget);
            if (otherUnlockedStarWeight > MinStarWeight && otherUnlockedStarPixels > DeltaEpsilon)
            {
                float newPrevWeight = Math.Max(MinStarWeight, otherUnlockedStarWeight * (prevTarget / otherUnlockedStarPixels));
                prevTrack.Length = MacGridLength.Star(newPrevWeight);
            }
        }
        else if (nextStartLength.IsStar)
        {
            prevTrack.Length = MacGridLength.Pixels(prevTarget);
            if (otherUnlockedStarWeight > MinStarWeight && otherUnlockedStarPixels > DeltaEpsilon)
            {
                float newNextWeight = Math.Max(MinStarWeight, otherUnlockedStarWeight * (nextTarget / otherUnlockedStarPixels));
                nextTrack.Length = MacGridLength.Star(newNextWeight);
            }
        }
        else
        {
            prevTrack.Length = MacGridLength.Pixels(prevTarget);
            nextTrack.Length = MacGridLength.Pixels(nextTarget);
        }

        grid.InvalidateMeasure();
        grid.InvalidateArrange();
        grid.InvalidateVisual();
    }
}
