using System.Collections;
using System.Globalization;
using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Compatibility;
using MacUI.Sharp.Core;
using MacUI.Sharp.Data;
using MacUI.Sharp.Localization;
using MacUI.Sharp.Primitives;
using MacUI.Sharp.Theme;

namespace MacUI.Sharp.Controls;

/// <summary>
/// High-performance O(visible) virtualized Apple macOS multi-column collection/gallery view
/// capable of smoothly rendering 100,000+ cards with responsive column auto-layout or a fixed
/// column count, single/multi/range selection via <see cref="MacSelectionModel"/>, full 2D
/// keyboard navigation, overlay <see cref="MacScrollBar"/>, authentic frosted squircle default
/// card styling, and optional custom card rendering.
/// </summary>
public class MacCollectionView : MacElement
{
    private const float MinItemDimension = 16f;
    private const int RowOverscan = 1;

    private readonly MacSelectionModel _selection;
    private readonly MacScrollBar _scrollBar;

    private IReadOnlyList<object>? _itemsSource;
    private int _itemCount;
    private float _itemWidth = 160f;
    private float _itemHeight = 120f;
    private float _columnSpacing = 12f;
    private float _rowSpacing = 12f;
    private int? _fixedColumnCount;
    private float _scrollOffsetY;
    private string? _emptyText;

    private Action<IMacCanvas, MacRect, int, object?, bool, bool>? _itemRenderer;
    private Func<object?, string>? _itemLabelSelector;
    private Func<object?, string>? _itemSubtitleSelector;

    private int _hoveredIndex = -1;
    private int _pressedIndex = -1;
    private bool _suppressChildLayoutInvalidation;

    // Tracks pure contiguous selection ranges so SelectedIndices stays O(1) for SelectAll/SelectRange.
    private bool _hasPureRange;
    private int _pureRangeStart;
    private int _pureRangeCount;
    private IReadOnlyList<int>? _cachedSelectedIndices;

    /// <summary>
    /// Raised when the primary <see cref="SelectedIndex"/> or selection state changes.
    /// </summary>
    public event Action<int>? SelectionChanged;

    /// <summary>
    /// Raised when the set of <see cref="SelectedIndices"/> changes.
    /// </summary>
    public event Action<IReadOnlyList<int>>? SelectedIndicesChanged;

    /// <summary>
    /// Raised when an item is activated via double-click or the Enter key.
    /// Parameters are <c>(index, item)</c>.
    /// </summary>
    public event Action<int, object?>? ItemActivated;

    public MacCollectionView()
    {
        IsFocusable = true;
        ClipToBounds = false;
        Padding = new MacThickness(12f);

        _selection = new MacSelectionModel(MacSelectionMode.Single);
        _selection.SelectionChanged += OnSelectionModelChanged;

        _scrollBar = new MacScrollBar();
        _scrollBar.OffsetChanged += OnScrollBarOffsetChanged;
        AddChild(_scrollBar);
    }

    /// <summary>
    /// Backing collection of data items displayed by this view, or <see langword="null"/> when
    /// operating in virtual count-only mode via <see cref="SetItemCount"/>.
    /// </summary>
    public IReadOnlyList<object>? ItemsSource
    {
        get => _itemsSource;
        set => SetItems(value);
    }

    /// <summary>
    /// Total number of items in the collection. Setting this property switches to virtual
    /// count-only mode (equivalent to calling <see cref="SetItemCount"/>).
    /// </summary>
    public int ItemCount
    {
        get => _itemCount;
        set => SetItemCount(value);
    }

    /// <summary>
    /// Target minimum card width in DIP used to compute responsive <see cref="ColumnsCount"/>
    /// when <see cref="FixedColumnCount"/> is <see langword="null"/>.
    /// </summary>
    public float ItemWidth
    {
        get => _itemWidth;
        set
        {
            float safe = float.IsNaN(value) || float.IsInfinity(value)
                ? 160f
                : Math.Max(MinItemDimension, value);
            if (MathHelper.Approximately(_itemWidth, safe))
                return;

            _itemWidth = safe;
            ClampScrollOffset();
            InvalidateMeasure();
            InvalidateVisual();
        }
    }

    /// <summary>
    /// Uniform height of each card in DIP.
    /// </summary>
    public float ItemHeight
    {
        get => _itemHeight;
        set
        {
            float safe = float.IsNaN(value) || float.IsInfinity(value)
                ? 120f
                : Math.Max(MinItemDimension, value);
            if (MathHelper.Approximately(_itemHeight, safe))
                return;

            _itemHeight = safe;
            ClampScrollOffset();
            InvalidateMeasure();
            InvalidateVisual();
        }
    }

    /// <summary>
    /// Horizontal gap in DIP between adjacent card columns.
    /// </summary>
    public float ColumnSpacing
    {
        get => _columnSpacing;
        set
        {
            float safe = float.IsNaN(value) || float.IsInfinity(value)
                ? 12f
                : Math.Max(0f, value);
            if (MathHelper.Approximately(_columnSpacing, safe))
                return;

            _columnSpacing = safe;
            ClampScrollOffset();
            InvalidateMeasure();
            InvalidateVisual();
        }
    }

    /// <summary>
    /// Vertical gap in DIP between adjacent card rows.
    /// </summary>
    public float RowSpacing
    {
        get => _rowSpacing;
        set
        {
            float safe = float.IsNaN(value) || float.IsInfinity(value)
                ? 12f
                : Math.Max(0f, value);
            if (MathHelper.Approximately(_rowSpacing, safe))
                return;

            _rowSpacing = safe;
            ClampScrollOffset();
            InvalidateMeasure();
            InvalidateVisual();
        }
    }

    /// <summary>
    /// Optional fixed column count (<c>&gt;= 1</c>). When <see langword="null"/>,
    /// <see cref="ColumnsCount"/> is automatically computed from the viewport width,
    /// <see cref="ItemWidth"/>, and <see cref="ColumnSpacing"/>.
    /// </summary>
    public int? FixedColumnCount
    {
        get => _fixedColumnCount;
        set
        {
            int? normalized = value.HasValue ? Math.Max(1, value.Value) : (int?)null;
            if (_fixedColumnCount == normalized)
                return;

            _fixedColumnCount = normalized;
            ClampScrollOffset();
            InvalidateMeasure();
            InvalidateVisual();
        }
    }

    /// <summary>
    /// Active number of card columns (<c>&gt;= 1</c>), computed from <see cref="FixedColumnCount"/>
    /// or responsively derived from the current viewport width.
    /// </summary>
    public int ColumnsCount => ComputeColumnsCount(GetEffectiveViewportWidth());

    /// <summary>
    /// Total number of logical rows required to lay out <see cref="ItemCount"/> items across
    /// <see cref="ColumnsCount"/> columns.
    /// </summary>
    public int RowCount => ComputeRowCount(_itemCount, ColumnsCount);

    /// <summary>
    /// Selection cardinality mode (<see cref="MacSelectionMode.Single"/>,
    /// <see cref="MacSelectionMode.Multiple"/>, or <see cref="MacSelectionMode.None"/>).
    /// </summary>
    public MacSelectionMode SelectionMode
    {
        get => _selection.SelectionMode;
        set
        {
            if (_selection.SelectionMode == value)
                return;

            _hasPureRange = false;
            _selection.SelectionMode = value;
            SyncPureRangeAfterModeChange();
            InvalidateVisual();
        }
    }

    /// <summary>
    /// Primary selected item index, or <c>-1</c> when nothing is selected.
    /// </summary>
    public int SelectedIndex
    {
        get => _selection.PrimaryIndex;
        set
        {
            if (value < 0 || _itemCount <= 0)
            {
                ClearSelection();
                return;
            }

            if (_selection.SelectionMode == MacSelectionMode.None)
                return;

            int clamped = MathHelper.Clamp(value, 0, _itemCount - 1);
            SelectSingleInternal(clamped);
        }
    }

    /// <summary>
    /// Read-only sorted list of all currently selected item indices.
    /// Uses an O(1) virtual range view for contiguous selections such as <see cref="SelectAll"/>.
    /// </summary>
    public IReadOnlyList<int> SelectedIndices => _cachedSelectedIndices ??= BuildSelectedIndicesSnapshot();

    /// <summary>
    /// Current vertical scroll offset in DIP.
    /// </summary>
    public float ScrollOffsetY
    {
        get => _scrollOffsetY;
        set => SetScrollOffset(value, wakeOverlay: true);
    }

    /// <summary>
    /// Maximum vertical scroll offset in DIP.
    /// </summary>
    public float MaxScrollOffsetY => ComputeMaxScrollOffset();

    /// <summary>
    /// Embedded vertical overlay scrollbar synchronized with this collection view.
    /// </summary>
    public MacScrollBar ScrollBar => _scrollBar;

    /// <summary>
    /// Exact number of cards rendered during the most recent <see cref="OnRender"/> pass,
    /// confirming O(visible) virtualization regardless of total <see cref="ItemCount"/>.
    /// </summary>
    public int LastRenderedItemCount { get; private set; }

    /// <summary>
    /// Optional custom card renderer invoked for each materialized visible card with
    /// <c>(canvas, rect, index, item, isSelected, isHovered)</c>.
    /// </summary>
    public Action<IMacCanvas, MacRect, int, object?, bool, bool>? ItemRenderer
    {
        get => _itemRenderer;
        set
        {
            if (ReferenceEquals(_itemRenderer, value))
                return;
            _itemRenderer = value;
            InvalidateVisual();
        }
    }

    /// <summary>
    /// Optional selector extracting the primary card title string from an item when
    /// <see cref="ItemRenderer"/> is <see langword="null"/>.
    /// </summary>
    public Func<object?, string>? ItemLabelSelector
    {
        get => _itemLabelSelector;
        set
        {
            if (ReferenceEquals(_itemLabelSelector, value))
                return;
            _itemLabelSelector = value;
            InvalidateVisual();
        }
    }

    /// <summary>
    /// Optional selector extracting a secondary subtitle string from an item when
    /// <see cref="ItemRenderer"/> is <see langword="null"/>.
    /// </summary>
    public Func<object?, string>? ItemSubtitleSelector
    {
        get => _itemSubtitleSelector;
        set
        {
            if (ReferenceEquals(_itemSubtitleSelector, value))
                return;
            _itemSubtitleSelector = value;
            InvalidateVisual();
        }
    }

    /// <summary>
    /// Placeholder label displayed when <see cref="ItemCount"/> is zero.
    /// Resolves dynamically from <see cref="MacLocalization.Current"/> unless explicitly overridden.
    /// </summary>
    public string EmptyText
    {
        get => _emptyText ?? MacLocalization.Current.Get("common.noItems", "No Items");
        set
        {
            if (string.Equals(_emptyText, value, StringComparison.Ordinal))
                return;
            _emptyText = value;
            InvalidateVisual();
        }
    }

    /// <summary>
    /// Binds a data item collection to this view and refreshes virtualization extents and selection bounds.
    /// </summary>
    public void SetItems(IReadOnlyList<object>? items)
    {
        int newCount = items?.Count ?? 0;
        if (items == null && _itemsSource == null && _itemCount == 0)
            return;

        _itemsSource = items;
        ApplyItemCount(newCount);
    }

    /// <summary>
    /// Configures the view in virtual count-only mode for <paramref name="count"/> items
    /// without requiring a materialized object list (ideal for 100,000+ virtual cards).
    /// </summary>
    public void SetItemCount(int count)
    {
        int clamped = Math.Max(0, count);
        if (_itemsSource == null && _itemCount == clamped)
            return;

        _itemsSource = null;
        ApplyItemCount(clamped);
    }

    /// <summary>
    /// Scrolls the viewport vertically so the row containing <paramref name="index"/> is brought into view at the top.
    /// </summary>
    public void ScrollToIndex(int index)
    {
        if (_itemCount <= 0)
            return;

        int clampedIdx = MathHelper.Clamp(index, 0, _itemCount - 1);
        int cols = ColumnsCount;
        int row = clampedIdx / cols;
        double targetY = row * ((double)_itemHeight + _rowSpacing);
        SetScrollOffset((float)targetY, wakeOverlay: true);
    }

    /// <summary>
    /// Selects all items in <c>[0, ItemCount - 1]</c> in O(1) time and memory when in
    /// <see cref="MacSelectionMode.Multiple"/>, or selects index <c>0</c> in
    /// <see cref="MacSelectionMode.Single"/>.
    /// </summary>
    public void SelectAll()
    {
        if (_itemCount <= 0 || _selection.SelectionMode == MacSelectionMode.None)
            return;

        if (_selection.SelectionMode == MacSelectionMode.Multiple)
        {
            _hasPureRange = true;
            _pureRangeStart = 0;
            _pureRangeCount = _itemCount;
        }
        else
        {
            _hasPureRange = true;
            _pureRangeStart = 0;
            _pureRangeCount = 1;
        }

        _selection.SelectAll(_itemCount);
    }

    /// <summary>
    /// Clears all selected indices and resets <see cref="SelectedIndex"/> to <c>-1</c>.
    /// </summary>
    public void ClearSelection()
    {
        _hasPureRange = true;
        _pureRangeStart = 0;
        _pureRangeCount = 0;
        _selection.Clear();
    }

    /// <summary>
    /// Returns <see langword="true"/> if item <paramref name="index"/> is currently selected.
    /// </summary>
    public bool IsIndexSelected(int index)
    {
        if (index < 0 || index >= _itemCount)
            return false;

        return _selection.IsSelected(index);
    }

    /// <summary>
    /// Computes the bounding rectangle of item <paramref name="index"/> in this control's
    /// local coordinate space accounting for current responsive columns and <see cref="ScrollOffsetY"/>.
    /// Returns <see cref="MacRect.Empty"/> if <paramref name="index"/> is out of range.
    /// </summary>
    public MacRect GetItemBounds(int index)
    {
        if (index < 0 || index >= _itemCount)
            return MacRect.Empty;

        MacRect viewport = GetViewportRect();
        float viewportW = GetEffectiveViewportWidth();
        int cols = ComputeColumnsCount(viewportW);
        float cardW = ComputeCardWidth(viewportW, cols);

        int row = index / cols;
        int col = index % cols;

        float originX = Bounds.IsEmpty ? Padding.Left : viewport.X;
        float originY = Bounds.IsEmpty ? Padding.Top : viewport.Y;

        float x = originX + col * (cardW + _columnSpacing);
        double contentY = row * ((double)_itemHeight + _rowSpacing);
        float y = (float)(originY + (contentY - (double)_scrollOffsetY));

        return new MacRect(x, y, cardW, _itemHeight);
    }

    /// <inheritdoc />
    public override MacAccessibilityRole GetAccessibilityRole() => MacAccessibilityRole.List;

    /// <inheritdoc />
    public override string? GetAccessibilityValue()
    {
        int selected = SelectedIndex;
        if (selected < 0 || selected >= _itemCount)
            return null;

        return ResolveItemTitle(selected, GetItem(selected));
    }

    private void ApplyItemCount(int newCount)
    {
        _itemCount = newCount;
        if (_hoveredIndex >= _itemCount)
            _hoveredIndex = -1;
        if (_pressedIndex >= _itemCount)
            _pressedIndex = -1;

        ClampPureRangeToCount(_itemCount);
        _selection.ClampToCount(_itemCount);
        ClampScrollOffset();
        InvalidateMeasure();
        InvalidateVisual();
    }

    private object? GetItem(int index)
    {
        IReadOnlyList<object>? source = _itemsSource;
        return source != null && index >= 0 && index < source.Count ? source[index] : null;
    }

    private void SelectSingleInternal(int index)
    {
        _hasPureRange = true;
        _pureRangeStart = index;
        _pureRangeCount = 1;
        _selection.Select(index);
    }

    private void SelectRangeInternal(int anchor, int target)
    {
        if (_selection.SelectionMode == MacSelectionMode.None)
            return;

        if (_selection.SelectionMode == MacSelectionMode.Single)
        {
            SelectSingleInternal(Math.Max(0, target));
            return;
        }

        int safeFrom = Math.Max(0, anchor);
        int safeTo = Math.Max(0, target);
        int start = Math.Min(safeFrom, safeTo);
        int end = Math.Max(safeFrom, safeTo);
        _hasPureRange = true;
        _pureRangeStart = start;
        _pureRangeCount = end - start + 1;
        _selection.SelectRange(safeFrom, safeTo);
    }

    private void ToggleInternal(int index)
    {
        _hasPureRange = false;
        _selection.Toggle(index);
    }

    private void ClampPureRangeToCount(int count)
    {
        if (!_hasPureRange)
            return;

        if (count <= 0 || _pureRangeStart >= count || _pureRangeCount <= 0)
        {
            _pureRangeStart = 0;
            _pureRangeCount = 0;
            return;
        }

        int maxEnd = count - 1;
        int end = Math.Min(maxEnd, _pureRangeStart + _pureRangeCount - 1);
        _pureRangeCount = Math.Max(0, end - _pureRangeStart + 1);
    }

    private void SyncPureRangeAfterModeChange()
    {
        if (!_selection.HasSelection)
        {
            _hasPureRange = true;
            _pureRangeStart = 0;
            _pureRangeCount = 0;
        }
        else if (_selection.SelectedCount == 1 && _selection.PrimaryIndex >= 0 && _selection.IsSelected(_selection.PrimaryIndex))
        {
            _hasPureRange = true;
            _pureRangeStart = _selection.PrimaryIndex;
            _pureRangeCount = 1;
        }
    }

    private IReadOnlyList<int> BuildSelectedIndicesSnapshot()
    {
        int count = _selection.SelectedCount;
        if (count <= 0)
            return Array.Empty<int>();

        if (count == 1 && _selection.PrimaryIndex >= 0 && _selection.IsSelected(_selection.PrimaryIndex))
            return new[] { _selection.PrimaryIndex };

        if (_hasPureRange &&
            _pureRangeCount == count &&
            _pureRangeStart >= 0 &&
            _selection.IsSelected(_pureRangeStart) &&
            _selection.IsSelected(_pureRangeStart + _pureRangeCount - 1))
        {
            return new ContiguousRangeReadOnlyList(_pureRangeStart, _pureRangeCount);
        }

        var snapshot = new int[count];
        int i = 0;
        foreach (int idx in _selection.SelectedIndices)
        {
            if (i < snapshot.Length)
                snapshot[i++] = idx;
        }

        if (i == snapshot.Length)
            return snapshot;

        var trimmed = new int[i];
        Array.Copy(snapshot, trimmed, i);
        return trimmed;
    }

    private void OnSelectionModelChanged()
    {
        _cachedSelectedIndices = null;
        InvalidateVisual();
        SelectionChanged?.Invoke(_selection.PrimaryIndex);
        if (SelectedIndicesChanged != null)
            SelectedIndicesChanged.Invoke(SelectedIndices);
    }

    private MacRect GetViewportRect() => Bounds.Deflate(Padding);

    private float GetEffectiveViewportWidth()
    {
        if (!Bounds.IsEmpty)
            return Math.Max(0f, Bounds.Width - Padding.Horizontal);

        if (Width.HasValue && !float.IsNaN(Width.Value) && !float.IsInfinity(Width.Value))
            return Math.Max(0f, Width.Value - Padding.Horizontal);

        return 0f;
    }

    private int ComputeColumnsCount(float viewportWidth)
    {
        if (_fixedColumnCount.HasValue)
            return Math.Max(1, _fixedColumnCount.Value);

        if (viewportWidth <= 0f)
            return 1;

        double stride = (double)_itemWidth + _columnSpacing;
        if (stride <= 0d)
            return 1;

        int cols = (int)Math.Floor(((double)viewportWidth + _columnSpacing + 0.001d) / stride);
        return Math.Max(1, cols);
    }

    private static int ComputeRowCount(int itemCount, int columns)
    {
        if (itemCount <= 0)
            return 0;

        int safeCols = Math.Max(1, columns);
        return (int)(((long)itemCount + safeCols - 1L) / safeCols);
    }

    private float ComputeCardWidth(float viewportWidth, int columns)
    {
        if (viewportWidth <= 0f || columns <= 0)
            return _itemWidth;

        float totalSpacing = (columns - 1) * _columnSpacing;
        if (viewportWidth > totalSpacing)
            return Math.Max(1f, (viewportWidth - totalSpacing) / columns);

        return Math.Max(1f, viewportWidth / columns);
    }

    private double ComputeTotalContentHeightDouble(int rows)
    {
        if (rows <= 0)
            return 0d;

        return rows * (double)_itemHeight + (rows - 1) * (double)_rowSpacing;
    }

    private float ComputeMaxScrollOffset()
    {
        int rows = RowCount;
        if (rows <= 0)
            return 0f;

        double totalH = ComputeTotalContentHeightDouble(rows);
        float viewportH = GetViewportRect().Height;
        if (viewportH <= 0f)
            return (float)Math.Max(0d, totalH - _itemHeight);

        return (float)Math.Max(0d, totalH - viewportH);
    }

    private void SetScrollOffset(float value, bool wakeOverlay)
    {
        float safe = float.IsNaN(value) || float.IsInfinity(value) ? 0f : value;
        float clamped = MathHelper.Clamp(safe, 0f, ComputeMaxScrollOffset());
        if (MathHelper.Approximately(_scrollOffsetY, clamped))
        {
            if (wakeOverlay)
                _scrollBar.WakeOverlay();
            return;
        }

        _scrollOffsetY = clamped;
        _scrollBar.Offset = _scrollOffsetY;
        if (wakeOverlay)
            _scrollBar.WakeOverlay();
        InvalidateVisual();
    }

    private void ClampScrollOffset()
    {
        _scrollOffsetY = MathHelper.Clamp(_scrollOffsetY, 0f, ComputeMaxScrollOffset());
        SyncScrollBarMetrics();
    }

    private void SyncScrollBarMetrics()
    {
        float viewportH = GetViewportRect().Height;
        float extentH = (float)ComputeTotalContentHeightDouble(RowCount);
        _scrollBar.ViewportSize = viewportH;
        _scrollBar.ExtentSize = extentH;
        _scrollBar.Offset = _scrollOffsetY;
        _scrollBar.IsVisible = _scrollBar.CanScroll;
    }

    private void OnScrollBarOffsetChanged(float newOffset)
    {
        float clamped = MathHelper.Clamp(newOffset, 0f, ComputeMaxScrollOffset());
        if (MathHelper.Approximately(_scrollOffsetY, clamped))
            return;

        _scrollOffsetY = clamped;
        InvalidateVisual();
    }

    private void EnsureIndexVisible(int index)
    {
        if (_itemCount <= 0 || index < 0 || index >= _itemCount)
            return;

        float viewportH = GetViewportRect().Height;
        if (viewportH <= 0f)
        {
            ScrollToIndex(index);
            return;
        }

        int cols = ColumnsCount;
        int row = index / cols;
        double itemTop = row * ((double)_itemHeight + _rowSpacing);
        double itemBottom = itemTop + _itemHeight;

        if (itemTop < _scrollOffsetY)
            SetScrollOffset((float)itemTop, wakeOverlay: true);
        else if (itemBottom > _scrollOffsetY + (double)viewportH)
            SetScrollOffset((float)(itemBottom - viewportH), wakeOverlay: true);
    }

    private int HitTestItemIndex(MacPoint point)
    {
        MacRect viewport = GetViewportRect();
        if (viewport.IsEmpty || !viewport.Contains(point) || _itemCount <= 0)
            return -1;

        int cols = ComputeColumnsCount(viewport.Width);
        float cardW = ComputeCardWidth(viewport.Width, cols);
        double colStride = (double)cardW + _columnSpacing;
        double rowStride = (double)_itemHeight + _rowSpacing;
        if (colStride <= 0d || rowStride <= 0d)
            return -1;

        double relX = point.X - viewport.X;
        double relY = (point.Y - viewport.Y) + (double)_scrollOffsetY;
        if (relX < 0d || relY < 0d)
            return -1;

        int col = (int)Math.Floor(relX / colStride);
        int row = (int)Math.Floor(relY / rowStride);
        if (col < 0 || col >= cols || row < 0)
            return -1;

        double inColX = relX - col * colStride;
        double inRowY = relY - row * rowStride;
        if (inColX > cardW || inRowY > _itemHeight)
            return -1;

        long idxLong = (long)row * cols + col;
        return idxLong >= 0 && idxLong < _itemCount ? (int)idxLong : -1;
    }

    protected override MacElement? HitTestCore(MacPoint localPoint)
    {
        if (Bounds.IsEmpty || !Bounds.Contains(localPoint))
            return null;

        if (_scrollBar.IsVisible && _scrollBar.CanScroll)
        {
            MacElement? barHit = _scrollBar.HitTest(localPoint);
            if (barHit != null)
                return barHit;
        }

        return this;
    }

    public override void OnPointerMoved(MacPointerEventArgs e)
    {
        if (!IsEnabled)
            return;

        int idx = HitTestItemIndex(e.Position);
        Cursor = idx >= 0 ? MacCursorType.Hand : MacCursorType.Arrow;
        if (_hoveredIndex != idx)
        {
            _hoveredIndex = idx;
            InvalidateVisual();
        }
    }

    public override void OnPointerExited(MacPointerEventArgs e)
    {
        bool changed = _hoveredIndex != -1 || _pressedIndex != -1;
        _hoveredIndex = -1;
        _pressedIndex = -1;
        Cursor = MacCursorType.Arrow;
        if (changed)
            InvalidateVisual();
    }

    public override void OnPointerPressed(MacPointerEventArgs e)
    {
        if (e.Button != MacPointerButton.Left || !IsEnabled)
            return;

        int idx = HitTestItemIndex(e.Position);
        if (idx < 0)
            return;

        _pressedIndex = idx;

        if (_selection.SelectionMode == MacSelectionMode.Multiple)
        {
            bool toggleMod = (e.Modifiers & (MacKeyModifiers.Control | MacKeyModifiers.Meta)) != 0;
            bool shiftMod = (e.Modifiers & MacKeyModifiers.Shift) != 0;

            if (shiftMod)
            {
                int anchor = _selection.AnchorIndex >= 0 ? _selection.AnchorIndex : idx;
                SelectRangeInternal(anchor, idx);
            }
            else if (toggleMod)
            {
                ToggleInternal(idx);
            }
            else
            {
                SelectSingleInternal(idx);
            }
        }
        else if (_selection.SelectionMode == MacSelectionMode.Single)
        {
            SelectSingleInternal(idx);
        }

        EnsureIndexVisible(idx);

        if (e.ClickCount >= 2)
        {
            ItemActivated?.Invoke(idx, GetItem(idx));
        }

        InvalidateVisual();
        e.Handled = true;
    }

    public override void OnPointerReleased(MacPointerEventArgs e)
    {
        if (_pressedIndex != -1)
        {
            _pressedIndex = -1;
            InvalidateVisual();
        }
    }

    public override void OnPointerCaptureLost()
    {
        base.OnPointerCaptureLost();
        bool changed = _pressedIndex != -1 || _hoveredIndex != -1;
        _pressedIndex = -1;
        _hoveredIndex = -1;
        Cursor = MacCursorType.Arrow;
        if (changed)
            InvalidateVisual();
    }

    public override void OnScrollWheel(MacScrollEventArgs e)
    {
        if (!IsEnabled || Math.Abs(e.DeltaY) < 0.001f || ComputeMaxScrollOffset() <= 0.5f)
            return;

        float step = Math.Max(36f, (_itemHeight + _rowSpacing) * 0.45f);
        float before = _scrollOffsetY;
        SetScrollOffset(_scrollOffsetY - e.DeltaY * step, wakeOverlay: false);

        if (!MathHelper.Approximately(before, _scrollOffsetY))
        {
            _scrollBar.WakeOverlay();
            e.Handled = true;
        }
    }

    public override void OnKeyDown(MacKeyEventArgs e)
    {
        if (!IsEnabled || _itemCount <= 0)
            return;

        bool shift = (e.Modifiers & MacKeyModifiers.Shift) != 0;
        bool accel = (e.Modifiers & (MacKeyModifiers.Control | MacKeyModifiers.Meta)) != 0;

        if (accel && e.Key == MacKey.A && _selection.SelectionMode == MacSelectionMode.Multiple)
        {
            SelectAll();
            e.Handled = true;
            return;
        }

        int current = _selection.PrimaryIndex;
        int cols = ColumnsCount;

        switch (e.Key)
        {
            case MacKey.Left:
                ApplyNavigationSelection(current <= 0 ? 0 : current - 1, shift);
                e.Handled = true;
                break;

            case MacKey.Right:
                ApplyNavigationSelection(current < 0 ? 0 : Math.Min(_itemCount - 1, current + 1), shift);
                e.Handled = true;
                break;

            case MacKey.Up:
            {
                int target;
                if (current < 0)
                    target = 0;
                else if (current >= cols)
                    target = current - cols;
                else
                    target = current;

                ApplyNavigationSelection(target, shift);
                e.Handled = true;
                break;
            }

            case MacKey.Down:
            {
                int target;
                if (current < 0)
                {
                    target = 0;
                }
                else if (current + cols < _itemCount)
                {
                    target = current + cols;
                }
                else
                {
                    int currentRow = current / cols;
                    int lastRow = (_itemCount - 1) / cols;
                    target = currentRow < lastRow ? _itemCount - 1 : current;
                }

                ApplyNavigationSelection(target, shift);
                e.Handled = true;
                break;
            }

            case MacKey.Home:
                ApplyNavigationSelection(0, shift);
                e.Handled = true;
                break;

            case MacKey.End:
                ApplyNavigationSelection(_itemCount - 1, shift);
                e.Handled = true;
                break;

            case MacKey.PageDown:
            {
                int visibleRows = ComputePageRowCount();
                int baseIndex = current < 0 ? 0 : current;
                long nextLong = (long)baseIndex + (long)visibleRows * cols;
                int next = nextLong >= _itemCount ? _itemCount - 1 : (int)nextLong;
                ApplyNavigationSelection(next, shift);
                e.Handled = true;
                break;
            }

            case MacKey.PageUp:
            {
                int visibleRows = ComputePageRowCount();
                int baseIndex = current < 0 ? 0 : current;
                long nextLong = (long)baseIndex - (long)visibleRows * cols;
                int next = nextLong <= 0 ? 0 : (int)nextLong;
                ApplyNavigationSelection(next, shift);
                e.Handled = true;
                break;
            }

            case MacKey.Enter:
            case MacKey.NumpadEnter:
                if (current >= 0 && current < _itemCount)
                {
                    ItemActivated?.Invoke(current, GetItem(current));
                    e.Handled = true;
                }
                break;
        }
    }

    private int ComputePageRowCount()
    {
        float viewportH = GetViewportRect().Height;
        double stride = (double)_itemHeight + _rowSpacing;
        if (viewportH <= 0f || stride <= 0d)
            return 1;

        return Math.Max(1, (int)Math.Floor((viewportH + _rowSpacing) / stride));
    }

    private void ApplyNavigationSelection(int targetIndex, bool extendRange)
    {
        int clamped = MathHelper.Clamp(targetIndex, 0, _itemCount - 1);
        if (extendRange && _selection.SelectionMode == MacSelectionMode.Multiple)
        {
            int anchor = _selection.AnchorIndex >= 0
                ? _selection.AnchorIndex
                : (_selection.PrimaryIndex >= 0 ? _selection.PrimaryIndex : 0);
            SelectRangeInternal(anchor, clamped);
        }
        else if (_selection.SelectionMode != MacSelectionMode.None)
        {
            SelectSingleInternal(clamped);
        }

        EnsureIndexVisible(clamped);
    }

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

    protected override MacSize MeasureOverride(MacSize availableSize)
    {
        float defaultW = Math.Max(360f, _itemWidth * 2f + _columnSpacing + Padding.Horizontal);
        float w = float.IsInfinity(availableSize.Width) ? defaultW : availableSize.Width;

        float viewportW = Math.Max(0f, w - Padding.Horizontal);
        int cols = ComputeColumnsCount(viewportW);
        int rows = ComputeRowCount(_itemCount, cols);
        double totalH = Math.Max(_itemHeight, ComputeTotalContentHeightDouble(rows)) + Padding.Vertical;
        float h = float.IsInfinity(availableSize.Height)
            ? (float)Math.Min(420d, totalH)
            : availableSize.Height;

        _scrollBar.Measure(new MacSize(10f, Math.Max(0f, h - 6f)));
        return new MacSize(w, h);
    }

    protected override void ArrangeOverride(MacRect bounds)
    {
        _suppressChildLayoutInvalidation = true;
        try
        {
            ClampScrollOffset();
            var barRect = new MacRect(
                bounds.Right - 11f,
                bounds.Top + 3f,
                10f,
                Math.Max(0f, bounds.Height - 6f));
            if (_scrollBar.IsVisible && _scrollBar.IsMeasureDirty)
                _scrollBar.Measure(barRect.Size);
            _scrollBar.Arrange(barRect);
        }
        finally
        {
            _suppressChildLayoutInvalidation = false;
        }
    }

    protected override void OnRender(IMacCanvas canvas)
    {
        LastRenderedItemCount = 0;
        if (Bounds.IsEmpty)
            return;

        MacTheme theme = EffectiveTheme;
        float containerRadiusVal = theme.IsLiquidGlass ? 12f : 8f;
        MacCornerRadius containerRadius = new(containerRadiusVal);

        if (IsFocused && IsEnabled && ShowFocusRing)
        {
            MacButtonChrome.DrawFocusRing(
                canvas,
                Bounds,
                containerRadiusVal,
                ApplyElementOpacity(theme.FocusRingColor),
                squircle: true);
        }

        MacColor containerBg = theme.IsDark
            ? MacColor.FromRgba(26, 26, 30, theme.IsLiquidGlass ? 0.80 : 0.90)
            : theme.UnderPageBackground;

        canvas.DrawRoundRect(
            Bounds,
            containerRadius,
            new MacSolidBrush(ApplyElementOpacity(containerBg)),
            stroke: ApplyElementOpacity(IsFocused && IsEnabled ? theme.AccentColor.WithOpacity(0.65) : theme.BorderLow),
            strokeWidth: 1f,
            squircle: true);

        MacRect viewport = GetViewportRect();
        if (viewport.IsEmpty)
            return;

        if (_itemCount <= 0)
        {
            string emptyText = EmptyText;
            if (!string.IsNullOrEmpty(emptyText))
            {
                MacTextStyle emptyStyle = theme.Typography.GetStyle(
                    MacTypographyRole.Subheadline,
                    ApplyElementOpacity(theme.TertiaryLabelColor),
                    MacTextAlignment.Center) with
                {
                    FontSize = 12f,
                    VerticalAlignment = MacVerticalAlignment.Center
                };
                canvas.DrawText(emptyText, viewport, emptyStyle);
            }
            return;
        }

        int cols = ComputeColumnsCount(viewport.Width);
        int totalRows = ComputeRowCount(_itemCount, cols);
        if (totalRows <= 0)
            return;

        double rowStride = (double)_itemHeight + _rowSpacing;
        if (rowStride <= 0d)
            return;

        double visibleTop = _scrollOffsetY;
        double visibleBottom = visibleTop + viewport.Height;

        int firstVisibleRow = MathHelper.Clamp((int)Math.Floor(visibleTop / rowStride), 0, totalRows - 1);
        int lastVisibleRow = MathHelper.Clamp((int)Math.Ceiling(visibleBottom / rowStride) - 1, firstVisibleRow, totalRows - 1);

        int startRow = Math.Max(0, firstVisibleRow - RowOverscan);
        int endRow = Math.Min(totalRows - 1, lastVisibleRow + RowOverscan);

        float cardW = ComputeCardWidth(viewport.Width, cols);
        float colStride = cardW + _columnSpacing;
        Action<IMacCanvas, MacRect, int, object?, bool, bool>? customRenderer = _itemRenderer;

        canvas.Save();
        int rendered = 0;
        try
        {
            canvas.ClipRect(viewport);

            for (int r = startRow; r <= endRow; r++)
            {
                float cardY = (float)(viewport.Y + (r * rowStride - (double)_scrollOffsetY));
                long rowBaseIndex = (long)r * cols;

                for (int c = 0; c < cols; c++)
                {
                    long indexLong = rowBaseIndex + c;
                    if (indexLong >= _itemCount)
                        break;

                    int index = (int)indexLong;
                    float cardX = viewport.X + c * colStride;
                    var cardRect = new MacRect(cardX, cardY, cardW, _itemHeight);

                    object? item = GetItem(index);
                    bool isSelected = _selection.IsSelected(index);
                    bool isHovered = index == _hoveredIndex;
                    bool isPressed = index == _pressedIndex;
                    rendered++;

                    if (customRenderer != null)
                    {
                        customRenderer(canvas, cardRect, index, item, isSelected, isHovered);
                    }
                    else
                    {
                        RenderDefaultCard(canvas, cardRect, index, item, isSelected, isHovered, isPressed, theme);
                    }
                }
            }
        }
        finally
        {
            canvas.Restore();
        }

        LastRenderedItemCount = rendered;
    }

    private string ResolveItemTitle(int index, object? item)
    {
        if (_itemLabelSelector != null)
            return _itemLabelSelector(item) ?? string.Empty;

        if (item != null)
            return item.ToString() ?? string.Empty;

        return MacLocalization.Current.Format("common.itemFormat", index + 1);
    }

    private void RenderDefaultCard(
        IMacCanvas canvas,
        MacRect cardRect,
        int index,
        object? item,
        bool isSelected,
        bool isHovered,
        bool isPressed,
        MacTheme theme)
    {
        if (cardRect.IsEmpty)
            return;

        float radius = Math.Min(theme.IsLiquidGlass ? 14f : 10f, Math.Min(cardRect.Width, cardRect.Height) * 0.25f);
        MacCornerRadius corner = new(radius);

        if (!isPressed)
        {
            MacBoxShadow shadow = isSelected
                ? new MacBoxShadow(0f, 3f, 10f, 0f, ApplyElementOpacity(theme.AccentColor.WithOpacity(theme.IsDark ? 0.26 : 0.16)))
                : isHovered
                    ? new MacBoxShadow(0f, 3f, 10f, 0f, ApplyElementOpacity(MacColor.FromRgba(0, 0, 0, theme.IsDark ? 0.30 : 0.10)))
                    : new MacBoxShadow(0f, 1.5f, 5f, 0f, ApplyElementOpacity(MacColor.FromRgba(0, 0, 0, theme.IsDark ? 0.22 : 0.06)));
            canvas.DrawShadow(cardRect, corner, shadow, squircle: true);
        }

        if (theme.IsLiquidGlass)
        {
            MacColor glassTint = theme.IsDark
                ? MacColor.FromRgba(46, 50, 60, isPressed ? 0.80 : isHovered ? 0.76 : 0.66)
                : MacColor.FromRgba(255, 255, 255, isPressed ? 0.68 : isHovered ? 0.86 : 0.76);

            MacBackdropBlurStyle cardGlass = theme.CardGlass with
            {
                BlurRadius = 20f,
                TintColor = ApplyElementOpacity(glassTint),
                SpecularBorderColor = ApplyElementOpacity(theme.IsDark
                    ? MacColor.FromRgba(255, 255, 255, isHovered ? 0.26 : 0.18)
                    : MacColor.FromRgba(255, 255, 255, isHovered ? 0.94 : 0.84)),
                TopSpecularHighlight = ApplyElementOpacity(MacColor.FromRgba(255, 255, 255, theme.IsDark ? 0.30 : 0.95))
            };

            canvas.DrawBackdropBlur(cardRect, corner, cardGlass, squircle: true);

            if (isSelected)
            {
                canvas.DrawRoundRect(
                    cardRect,
                    corner,
                    new MacSolidBrush(ApplyElementOpacity(theme.AccentTint)),
                    stroke: ApplyElementOpacity(theme.AccentColor),
                    strokeWidth: 2f,
                    squircle: true);
            }
            else
            {
                canvas.DrawRoundRect(
                    cardRect,
                    corner,
                    fill: null,
                    stroke: ApplyElementOpacity(isHovered ? theme.BorderMid : theme.BorderLow),
                    strokeWidth: 0.85f,
                    squircle: true);
            }

            if (cardGlass.TopSpecularHighlight.HasValue && cardRect.Width > radius * 2.2f)
            {
                float inset = Math.Min(radius, cardRect.Width * 0.25f);
                canvas.DrawLine(
                    new MacPoint(cardRect.Left + inset, cardRect.Top + 0.75f),
                    new MacPoint(cardRect.Right - inset, cardRect.Top + 0.75f),
                    cardGlass.TopSpecularHighlight.Value,
                    0.9f,
                    roundCap: true);
            }
        }
        else
        {
            MacColor baseBg = theme.CardBackground;
            MacColor top = isPressed
                ? (theme.IsDark ? baseBg.Darken(8) : baseBg.Darken(4))
                : isHovered
                    ? (theme.IsDark ? baseBg.Lighten(8) : baseBg.Lighten(2))
                    : baseBg;
            MacColor bottom = theme.IsDark ? top.Darken(4) : top.Darken(2);

            canvas.DrawRoundRect(
                cardRect,
                corner,
                MacLinearGradientBrush.Vertical(ApplyElementOpacity(top), ApplyElementOpacity(bottom)),
                stroke: ApplyElementOpacity(isSelected ? theme.AccentColor : isHovered ? theme.BorderMid : theme.BorderLow),
                strokeWidth: isSelected ? 2f : 1f,
                squircle: true);

            if (isSelected)
            {
                canvas.DrawRoundRect(
                    cardRect,
                    corner,
                    new MacSolidBrush(ApplyElementOpacity(theme.AccentTint)),
                    squircle: true);
            }
            else if (theme.IsDark && cardRect.Width > radius * 2.2f)
            {
                float inset = Math.Min(radius, cardRect.Width * 0.2f);
                canvas.DrawLine(
                    new MacPoint(cardRect.Left + inset, cardRect.Top + 0.75f),
                    new MacPoint(cardRect.Right - inset, cardRect.Top + 0.75f),
                    ApplyElementOpacity(MacColor.FromRgba(255, 255, 255, 0.10)),
                    0.8f,
                    roundCap: true);
            }
        }

        MacRect inner = cardRect.Deflate(10f);
        if (inner.IsEmpty)
            return;

        string title = ResolveItemTitle(index, item);
        string? subtitle = _itemSubtitleSelector?.Invoke(item);
        bool hasSubtitle = !string.IsNullOrWhiteSpace(subtitle);

        float textBlockHeight = hasSubtitle ? 34f : 18f;
        bool showPreviewWell = inner.Height >= textBlockHeight + 30f && inner.Width >= 40f;

        float textTop = inner.Y;
        if (showPreviewWell)
        {
            float wellH = Math.Max(22f, inner.Height - textBlockHeight - 8f);
            var wellRect = new MacRect(inner.X, inner.Y, inner.Width, wellH);
            float wellRadius = Math.Min(8f, Math.Min(wellRect.Width, wellRect.Height) * 0.28f);
            MacCornerRadius wellCorner = new(wellRadius);

            MacColor wellTint = isSelected
                ? theme.AccentColor.WithOpacity(theme.IsDark ? 0.30 : 0.18)
                : theme.IsDark
                    ? MacColor.FromRgba(255, 255, 255, isHovered ? 0.08 : 0.05)
                    : MacColor.FromRgba(0, 0, 0, isHovered ? 0.055 : 0.035);
            MacColor wellTintBottom = isSelected
                ? theme.AccentDark.WithOpacity(theme.IsDark ? 0.22 : 0.12)
                : wellTint.MultiplyOpacity(0.65);

            canvas.DrawRoundRect(
                wellRect,
                wellCorner,
                MacLinearGradientBrush.Vertical(ApplyElementOpacity(wellTint), ApplyElementOpacity(wellTintBottom)),
                stroke: ApplyElementOpacity(theme.IsDark
                    ? MacColor.FromRgba(255, 255, 255, 0.08)
                    : MacColor.FromRgba(0, 0, 0, 0.04)),
                strokeWidth: 0.75f,
                squircle: true);

            string badgeText = "#" + (index + 1).ToString(CultureInfo.InvariantCulture);
            MacTextStyle badgeStyle = theme.Typography.GetStyle(
                MacTypographyRole.Caption1,
                ApplyElementOpacity(isSelected ? theme.AccentColor : theme.TertiaryLabelColor),
                MacTextAlignment.Center) with
            {
                FontSize = 11f,
                Weight = MacFontWeight.SemiBold,
                VerticalAlignment = MacVerticalAlignment.Center,
                Trimming = MacTextTrimming.CharacterEllipsis
            };
            canvas.DrawText(badgeText, wellRect, badgeStyle);

            textTop = wellRect.Bottom + 8f;
        }

        float remainingH = Math.Max(0f, inner.Bottom - textTop);
        if (remainingH <= 1f)
            return;

        MacTextStyle titleStyle = theme.Typography.GetStyle(
            MacTypographyRole.Subheadline,
            ApplyElementOpacity(theme.LabelColor),
            MacTextAlignment.Start) with
        {
            FontSize = 12.5f,
            Weight = MacFontWeight.SemiBold,
            VerticalAlignment = hasSubtitle ? MacVerticalAlignment.Top : MacVerticalAlignment.Center,
            Trimming = MacTextTrimming.CharacterEllipsis
        };

        if (hasSubtitle)
        {
            float titleH = Math.Min(18f, remainingH);
            canvas.DrawText(title, new MacRect(inner.X, textTop, inner.Width, titleH), titleStyle);

            float subTop = textTop + titleH + 1f;
            float subH = Math.Max(0f, inner.Bottom - subTop);
            if (subH >= 8f)
            {
                MacTextStyle subStyle = theme.Typography.GetStyle(
                    MacTypographyRole.Caption1,
                    ApplyElementOpacity(theme.SecondaryLabelColor),
                    MacTextAlignment.Start) with
                {
                    FontSize = 11f,
                    VerticalAlignment = MacVerticalAlignment.Top,
                    Trimming = MacTextTrimming.CharacterEllipsis
                };
                canvas.DrawText(subtitle!, new MacRect(inner.X, subTop, inner.Width, subH), subStyle);
            }
        }
        else
        {
            canvas.DrawText(title, new MacRect(inner.X, textTop, inner.Width, remainingH), titleStyle);
        }

        // Crisp macOS Photos-style circular checkmark badge on selected cards
        if (isSelected && cardRect.Width >= 48f && cardRect.Height >= 40f)
        {
            const float badgeSize = 18f;
            var checkCircle = new MacRect(
                cardRect.Right - badgeSize - 7f,
                cardRect.Top + 7f,
                badgeSize,
                badgeSize);

            canvas.DrawEllipse(
                checkCircle,
                new MacSolidBrush(ApplyElementOpacity(theme.AccentColor)),
                stroke: ApplyElementOpacity(MacColor.FromRgba(255, 255, 255, theme.IsDark ? 0.35 : 0.85)),
                strokeWidth: 1f);

            var checkPath = new MacVectorPath();
            checkPath.MoveTo(checkCircle.X + 4.8f, checkCircle.Y + 9.2f);
            checkPath.LineTo(checkCircle.X + 7.8f, checkCircle.Y + 12.2f);
            checkPath.LineTo(checkCircle.X + 13.4f, checkCircle.Y + 6.2f);
            canvas.DrawPath(
                checkPath,
                fill: null,
                stroke: ApplyElementOpacity(theme.AccentForegroundColor),
                strokeWidth: 1.7f,
                roundCap: true);
        }
    }

    private sealed class ContiguousRangeReadOnlyList : IReadOnlyList<int>
    {
        private readonly int _start;
        private readonly int _count;

        public ContiguousRangeReadOnlyList(int start, int count)
        {
            _start = start;
            _count = count;
        }

        public int Count => _count;

        public int this[int index]
        {
            get
            {
                if ((uint)index >= (uint)_count)
                    throw new ArgumentOutOfRangeException(nameof(index));
                return _start + index;
            }
        }

        public IEnumerator<int> GetEnumerator()
        {
            for (int i = 0; i < _count; i++)
                yield return _start + i;
        }

        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
    }
}
