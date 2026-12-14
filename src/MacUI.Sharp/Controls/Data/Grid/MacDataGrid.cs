using System.Collections.Concurrent;
#if NET8_0_OR_GREATER
using System.Diagnostics.CodeAnalysis;
#endif
using System.Globalization;
using System.Reflection;
using System.Text;
using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Compatibility;
using MacUI.Sharp.Core;
using MacUI.Sharp.Data;
using MacUI.Sharp.Localization;
using MacUI.Sharp.Primitives;
using MacUI.Sharp.Text;
using MacUI.Sharp.Theme;

namespace MacUI.Sharp.Controls;

/// <summary>
/// Enterprise virtualized Apple macOS data grid inspired by Finder, Numbers, and Activity Monitor.
/// Uses <see cref="MacVirtualizingViewport.ComputeFixedHeightRange"/> for strict O(visible) rendering
/// at 100,000+ rows, <see cref="MacSelectionModel"/> for single/multi/range selection, frosted sticky
/// column headers with sort indicators and resize drag handles, inline cell editing, filtering,
/// optional pinned summary footer, and an overlay <see cref="MacScrollBar"/>.
/// </summary>
/// <remarks>
/// For NativeAOT and trimmed .NET 8+ applications, prefer explicit <see cref="MacDataGridColumn.ValueSelector"/>
/// and <see cref="MacDataGridColumn.ValueSetter"/> delegates (or <see cref="MacDataGridRow"/> / dictionary rows)
/// for zero-reflection binding. When neither delegates nor dictionary rows are provided, reflection lookup by
/// <see cref="MacDataGridColumn.Key"/> is used as a fallback and gracefully degrades without throwing if property
/// metadata has been trimmed.
/// </remarks>
public class MacDataGrid : MacElement
{
    private const float ResizeHandleHalfWidth = 5f;
    private const float CellHorizontalPadding = 10f;
    private const float SortChevronReserveWidth = 18f;
    private const int DefaultOverscanRows = 2;

    private static readonly ConcurrentDictionary<PropertyCacheKey, PropertyInfo?> PropertyCache = new();
    private static readonly Func<PropertyCacheKey, PropertyInfo?> ResolvePropertyDelegate = ResolvePropertyCore;

    private readonly List<MacDataGridColumn> _columns = new();
    private readonly List<object> _items = new();
    private readonly List<object> _viewItems = new();
    private readonly MacSelectionModel _selection;
    private readonly MacScrollBar _scrollBar;
    private readonly IMacClipboard _fallbackClipboard = new InMemoryClipboard();

    private float _headerHeight = 32f;
    private float _rowHeight = 30f;
    private float _summaryHeight = 32f;
    private bool _showSummaryRow;
    private bool _alternatingRows = true;
    private bool _showGridLines;

    private float _scrollOffsetY;
    private float _scrollOffsetX;
    private string? _sortColumnKey;
    private MacSortDirection _sortDirection = MacSortDirection.None;
    private string? _filterText;
    private Func<object, bool>? _customFilter;
    private string? _emptyText;
    private string? _noResultsText;

    // Inline editing state
    private int _editingRowIndex = -1;
    private string? _editingColumnKey;
    private string _editingText = string.Empty;
    private int _editCaretIndex;
    private MacTextSelection _editSelection = MacTextSelection.Empty;
    private float _editScrollShift;
    private double _caretTimer;
    private bool _caretVisible = true;

    // Hover & column resize interaction state
    private int _hoveredRowIndex = -1;
    private int _hoveredHeaderColumnIndex = -1;
    private int _hoveredResizeColumnIndex = -1;
    private int _resizingColumnIndex = -1;
    private float _resizeStartX;
    private float _resizeStartWidth;

    // Reusable zero-alloc per-frame scratch buffers & summary cache
    private float[] _columnWidthsScratch = Array.Empty<float>();
    private string[] _summaryCache = Array.Empty<string>();
    private bool _summaryDirty = true;
    private bool _suppressChildLayoutInvalidation;

    public event Action? SelectionChanged;
    public event Action<string, MacSortDirection>? SortChanged;
    public event Action<int, string, string>? CellEdited;
    public event Action<int, object>? RowDoubleClicked;

    public MacDataGrid()
    {
        IsFocusable = true;
        ClipToBounds = true;

        _selection = new MacSelectionModel(MacSelectionMode.Multiple);
        _selection.SelectionChanged += OnSelectionModelChanged;

        _scrollBar = new MacScrollBar();
        _scrollBar.OffsetChanged += OnScrollBarOffsetChanged;
        AddChild(_scrollBar);
    }

    /// <summary>
    /// Registered column definitions in visual left-to-right order.
    /// </summary>
    public IReadOnlyList<MacDataGridColumn> Columns => _columns;

    /// <summary>
    /// Full unfiltered, unsorted backing dataset. Accepts <see cref="MacDataGridRow"/> or arbitrary POCOs.
    /// </summary>
    public IReadOnlyList<object> Items => _items;

    /// <summary>
    /// Post-filter and post-sort projected row list rendered by the virtualized viewport.
    /// </summary>
    public IReadOnlyList<object> ViewItems => _viewItems;

    /// <summary>
    /// Selection model managing Single, Multiple, None, Ctrl+Click toggle, and Shift+Range selection.
    /// </summary>
    public MacSelectionModel Selection => _selection;

    /// <summary>
    /// Embedded vertical overlay scrollbar.
    /// </summary>
    public MacScrollBar ScrollBar => _scrollBar;

    /// <summary>
    /// Height of the frosted sticky column header bar in DIP (default <c>32</c>).
    /// </summary>
    public float HeaderHeight
    {
        get => _headerHeight;
        set
        {
            float clamped = SanitizePositive(value, 20f, 32f);
            if (MathHelper.Approximately(_headerHeight, clamped))
                return;
            _headerHeight = clamped;
            ClampScrollOffsets();
            SyncScrollBarLayout();
            InvalidateMeasure();
            InvalidateVisual();
        }
    }

    /// <summary>
    /// Uniform height of each virtualized data row in DIP (default <c>30</c>).
    /// </summary>
    public float RowHeight
    {
        get => _rowHeight;
        set
        {
            float clamped = SanitizePositive(value, 18f, 30f);
            if (MathHelper.Approximately(_rowHeight, clamped))
                return;
            _rowHeight = clamped;
            ClampScrollOffsets();
            SyncScrollBarLayout();
            InvalidateMeasure();
            InvalidateVisual();
        }
    }

    /// <summary>
    /// Height of the optional pinned bottom summary row in DIP (default <c>32</c>).
    /// </summary>
    public float SummaryHeight
    {
        get => _summaryHeight;
        set
        {
            float clamped = SanitizePositive(value, 20f, 32f);
            if (MathHelper.Approximately(_summaryHeight, clamped))
                return;
            _summaryHeight = clamped;
            ClampScrollOffsets();
            SyncScrollBarLayout();
            InvalidateMeasure();
            InvalidateVisual();
        }
    }

    /// <summary>
    /// Displays a pinned bottom summary bar invoking each column's <see cref="MacDataGridColumn.SummarySelector"/>.
    /// </summary>
    public bool ShowSummaryRow
    {
        get => _showSummaryRow;
        set
        {
            if (_showSummaryRow == value)
                return;
            _showSummaryRow = value;
            _summaryDirty = true;
            ClampScrollOffsets();
            SyncScrollBarLayout();
            InvalidateMeasure();
            InvalidateVisual();
        }
    }

    /// <summary>
    /// Draws subtle macOS Finder alternating row background stripes (default <see langword="true"/>).
    /// </summary>
    public bool AlternatingRows
    {
        get => _alternatingRows;
        set
        {
            if (_alternatingRows == value)
                return;
            _alternatingRows = value;
            InvalidateVisual();
        }
    }

    /// <summary>
    /// Draws subtle horizontal and vertical cell grid hairlines (default <see langword="false"/>).
    /// </summary>
    public bool ShowGridLines
    {
        get => _showGridLines;
        set
        {
            if (_showGridLines == value)
                return;
            _showGridLines = value;
            InvalidateVisual();
        }
    }

    /// <summary>
    /// Current vertical scroll offset in DIP.
    /// </summary>
    public float ScrollOffsetY
    {
        get => _scrollOffsetY;
        set
        {
            float safe = float.IsNaN(value) || float.IsInfinity(value) ? 0f : Math.Max(0f, value);
            float clamped = !Bounds.IsEmpty ? MathHelper.Clamp(safe, 0f, MaxScrollOffsetY) : safe;
            if (MathHelper.Approximately(_scrollOffsetY, clamped))
                return;
            _scrollOffsetY = clamped;
            _scrollBar.Offset = _scrollOffsetY;
            _scrollBar.WakeOverlay();
            InvalidateVisual();
        }
    }

    /// <summary>
    /// Current horizontal scroll offset in DIP.
    /// </summary>
    public float ScrollOffsetX
    {
        get => _scrollOffsetX;
        set
        {
            float safe = float.IsNaN(value) || float.IsInfinity(value) ? 0f : Math.Max(0f, value);
            float clamped = !Bounds.IsEmpty ? MathHelper.Clamp(safe, 0f, MaxScrollOffsetX) : safe;
            if (MathHelper.Approximately(_scrollOffsetX, clamped))
                return;
            _scrollOffsetX = clamped;
            InvalidateVisual();
        }
    }

    /// <summary>
    /// Maximum vertical scroll offset based on current <see cref="ViewItems"/> count and body viewport height.
    /// </summary>
    public float MaxScrollOffsetY
    {
        get
        {
            float viewportH = GetBodyViewportRect().Height;
            if (viewportH <= 0f)
                return 0f;
            double totalH = _viewItems.Count * (double)_rowHeight;
            return (float)Math.Max(0d, totalH - viewportH);
        }
    }

    /// <summary>
    /// Maximum horizontal scroll offset based on total column width and control width.
    /// </summary>
    public float MaxScrollOffsetX
    {
        get
        {
            float viewportW = Bounds.Width;
            if (viewportW <= 0f)
                return 0f;
            float totalW = ComputeTotalColumnsWidth();
            return Math.Max(0f, totalW - viewportW);
        }
    }

    /// <summary>
    /// Key of the currently sorted column, or <see langword="null"/> when unsorted.
    /// </summary>
    public string? SortColumnKey
    {
        get => _sortColumnKey;
        set
        {
            if (string.IsNullOrEmpty(value))
            {
                if (_sortColumnKey == null && _sortDirection == MacSortDirection.None)
                    return;
                string prevKey = _sortColumnKey ?? string.Empty;
                _sortColumnKey = null;
                _sortDirection = MacSortDirection.None;
                RebuildView();
                SortChanged?.Invoke(prevKey, MacSortDirection.None);
                return;
            }

            MacSortDirection targetDir = _sortDirection == MacSortDirection.None
                ? MacSortDirection.Ascending
                : _sortDirection;
            SortBy(value!, targetDir);
        }
    }

    /// <summary>
    /// Active sort direction applied to <see cref="SortColumnKey"/>.
    /// </summary>
    public MacSortDirection SortDirection
    {
        get => _sortDirection;
        set
        {
            if (_sortDirection == value)
                return;

            if (value == MacSortDirection.None)
            {
                string prevKey = _sortColumnKey ?? string.Empty;
                _sortDirection = MacSortDirection.None;
                _sortColumnKey = null;
                RebuildView();
                if (prevKey.Length > 0)
                    SortChanged?.Invoke(prevKey, MacSortDirection.None);
            }
            else if (!string.IsNullOrEmpty(_sortColumnKey))
            {
                SortBy(_sortColumnKey!, value);
            }
            else
            {
                _sortDirection = value;
            }
        }
    }

    /// <summary>
    /// Case-insensitive substring filter matched across all column values.
    /// </summary>
    public string? FilterText
    {
        get => _filterText;
        set => SetFilter(value);
    }

    /// <summary>
    /// Optional predicate filter combined with <see cref="FilterText"/> when projecting <see cref="ViewItems"/>.
    /// </summary>
    public Func<object, bool>? CustomFilter
    {
        get => _customFilter;
        set
        {
            if (ReferenceEquals(_customFilter, value))
                return;
            _customFilter = value;
            CancelEdit();
            RebuildView();
        }
    }

    /// <summary>
    /// Row index in <see cref="ViewItems"/> currently in inline edit mode, or <c>-1</c> when idle.
    /// </summary>
    public int EditingRowIndex => _editingRowIndex;

    /// <summary>
    /// Column key currently in inline edit mode, or <see langword="null"/> when idle.
    /// </summary>
    public string? EditingColumnKey => _editingColumnKey;

    /// <summary>
    /// Current draft text inside the active inline cell editor.
    /// </summary>
    public string EditingText
    {
        get => _editingText;
        set
        {
            string next = value ?? string.Empty;
            if (string.Equals(_editingText, next, StringComparison.Ordinal))
                return;
            _editingText = next;
            _editCaretIndex = _editingText.Length;
            _editSelection = MacTextSelection.CaretAt(_editCaretIndex);
            ResetCaretBlink();
            InvalidateVisual();
        }
    }

    /// <summary>
    /// Returns <see langword="true"/> when an inline cell editor is active.
    /// </summary>
    public bool IsEditing => _editingRowIndex >= 0 && !string.IsNullOrEmpty(_editingColumnKey);

    public override bool IsAcceptingTextInput => IsEnabled && IsEditing;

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
    /// Diagnostic count of rows rendered during the most recent <see cref="OnRender"/> pass,
    /// proving strict O(visible) virtualization regardless of dataset size.
    /// </summary>
    public int LastRenderedRowCount { get; private set; }

    /// <summary>
    /// Appends a column definition to the grid.
    /// </summary>
    /// <remarks>
    /// In NativeAOT and trimmed applications, prefer setting <see cref="MacDataGridColumn.ValueSelector"/>
    /// and <see cref="MacDataGridColumn.ValueSetter"/> on <paramref name="column"/> (zero reflection)
    /// rather than relying on reflection-based property lookup by <see cref="MacDataGridColumn.Key"/>.
    /// </remarks>
    public MacDataGrid AddColumn(MacDataGridColumn column)
    {
        if (column == null)
            throw new ArgumentNullException(nameof(column));

        column.Changed += OnColumnChanged;
        _columns.Add(column);
        _summaryDirty = true;

        if (_items.Count > 0 &&
            (!string.IsNullOrWhiteSpace(_filterText) ||
             (_sortDirection != MacSortDirection.None && string.Equals(_sortColumnKey, column.Key, StringComparison.Ordinal))))
        {
            RebuildView();
        }
        else
        {
            ClampScrollOffsets();
            InvalidateMeasure();
            InvalidateVisual();
        }

        return this;
    }

    /// <summary>
    /// Convenience overload creating and appending a <see cref="MacDataGridColumn"/>.
    /// </summary>
    /// <remarks>
    /// Works reflection-free with <see cref="MacDataGridRow"/> and dictionary rows. When binding POCO items
    /// in NativeAOT or trimmed builds, prefer <see cref="AddColumn(MacDataGridColumn)"/> with explicit
    /// <see cref="MacDataGridColumn.ValueSelector"/> and <see cref="MacDataGridColumn.ValueSetter"/> delegates
    /// instead of relying on reflection lookup via <paramref name="key"/>.
    /// </remarks>
    public MacDataGrid AddColumn(
        string key,
        string header,
        float width = 140f,
        MacTextAlignment alignment = MacTextAlignment.Start,
        bool isSortable = true,
        bool isEditable = false)
    {
        return AddColumn(new MacDataGridColumn(key, header, width, alignment)
        {
            IsSortable = isSortable,
            IsEditable = isEditable
        });
    }

    /// <summary>
    /// Removes all columns from the grid.
    /// </summary>
    public void ClearColumns()
    {
        CancelEdit();
        for (int i = 0; i < _columns.Count; i++)
        {
            _columns[i].Changed -= OnColumnChanged;
        }

        _columns.Clear();
        _sortColumnKey = null;
        _sortDirection = MacSortDirection.None;
        _summaryDirty = true;
        ClampScrollOffsets();
        InvalidateMeasure();
        InvalidateVisual();
    }

    /// <summary>
    /// Replaces the backing item collection with <paramref name="items"/> and refreshes sorting,
    /// filtering, selection bounds, summary caches, and virtualized scroll extent.
    /// </summary>
    /// <remarks>
    /// For NativeAOT and trimmed deployments, bind <see cref="MacDataGridRow"/> items or supply
    /// <see cref="MacDataGridColumn.ValueSelector"/> and <see cref="MacDataGridColumn.ValueSetter"/>
    /// on each column for zero-reflection access to POCO rows.
    /// </remarks>
    public void SetItems(IEnumerable<object> items)
    {
        if (items == null)
            throw new ArgumentNullException(nameof(items));

        CancelEdit();
        _items.Clear();

        if (items is ICollection<object> col && col.Count > _items.Capacity)
        {
            _items.Capacity = col.Count;
        }
        else if (items is IReadOnlyCollection<object> roCol && roCol.Count > _items.Capacity)
        {
            _items.Capacity = roCol.Count;
        }

        foreach (object item in items)
        {
            if (item != null)
                _items.Add(item);
        }

        RebuildView();
    }

    /// <summary>
    /// Appends a single row or POCO item to the grid efficiently.
    /// </summary>
    /// <remarks>
    /// For NativeAOT and trimmed deployments, prefer <see cref="MacDataGridRow"/> items or configure
    /// <see cref="MacDataGridColumn.ValueSelector"/> and <see cref="MacDataGridColumn.ValueSetter"/>
    /// on each column to avoid reflection fallback.
    /// </remarks>
    public void AddItem(object item)
    {
        if (item == null)
            throw new ArgumentNullException(nameof(item));

        AppendItem(item);
    }

    /// <summary>
    /// Clears all items from the grid and resets selection and scroll offsets.
    /// </summary>
    public void ClearItems()
    {
        CancelEdit();
        _items.Clear();
        _viewItems.Clear();
        _selection.Clear();
        _scrollOffsetY = 0f;
        _hoveredRowIndex = -1;
        _summaryDirty = true;
        SyncScrollBarLayout();
        InvalidateMeasure();
        InvalidateVisual();
    }

    /// <summary>
    /// Sorts <see cref="ViewItems"/> by <paramref name="columnKey"/>.
    /// When <paramref name="direction"/> is <see langword="null"/>, cycles
    /// <c>None -&gt; Ascending -&gt; Descending -&gt; None</c>.
    /// </summary>
    public void SortBy(string columnKey, MacSortDirection? direction = null)
    {
        if (string.IsNullOrEmpty(columnKey))
        {
            if (_sortColumnKey != null || _sortDirection != MacSortDirection.None)
            {
                string prevKey = _sortColumnKey ?? string.Empty;
                _sortColumnKey = null;
                _sortDirection = MacSortDirection.None;
                CancelEdit();
                RebuildView();
                SortChanged?.Invoke(prevKey, MacSortDirection.None);
            }
            return;
        }

        MacDataGridColumn? column = FindColumn(columnKey);
        if (column != null && !column.IsSortable)
            return;

        MacSortDirection nextDirection;
        if (direction.HasValue)
        {
            nextDirection = direction.Value;
        }
        else if (string.Equals(_sortColumnKey, columnKey, StringComparison.Ordinal))
        {
            nextDirection = _sortDirection switch
            {
                MacSortDirection.None => MacSortDirection.Ascending,
                MacSortDirection.Ascending => MacSortDirection.Descending,
                MacSortDirection.Descending => MacSortDirection.None,
                _ => MacSortDirection.Ascending
            };
        }
        else
        {
            nextDirection = MacSortDirection.Ascending;
        }

        CancelEdit();

        if (nextDirection == MacSortDirection.None)
        {
            _sortColumnKey = null;
            _sortDirection = MacSortDirection.None;
        }
        else
        {
            _sortColumnKey = columnKey;
            _sortDirection = nextDirection;
        }

        RebuildView();
        SortChanged?.Invoke(columnKey, nextDirection);
    }

    /// <summary>
    /// Applies a case-insensitive text query across all columns and refreshes <see cref="ViewItems"/>.
    /// Pass <see langword="null"/> or an empty string to clear the text filter.
    /// </summary>
    public void SetFilter(string? query)
    {
        if (string.Equals(_filterText, query, StringComparison.Ordinal))
            return;

        _filterText = query;
        CancelEdit();
        RebuildView();
    }

    /// <summary>
    /// Enters inline edit mode for the cell at <paramref name="rowIndex"/> and <paramref name="columnKey"/>,
    /// provided the row index is in range and the target column has <see cref="MacDataGridColumn.IsEditable"/> enabled.
    /// </summary>
    public void BeginEdit(int rowIndex, string columnKey)
    {
        if (!IsEnabled || rowIndex < 0 || rowIndex >= _viewItems.Count || string.IsNullOrEmpty(columnKey))
            return;

        MacDataGridColumn? column = FindColumn(columnKey);
        if (column == null || !column.IsEditable)
            return;

        if (_editingRowIndex == rowIndex && string.Equals(_editingColumnKey, column.Key, StringComparison.Ordinal))
        {
            ResetCaretBlink();
            InvalidateVisual();
            return;
        }

        _editingRowIndex = rowIndex;
        _editingColumnKey = column.Key;
        _editingText = GetCellText(_viewItems[rowIndex], column);
        _editCaretIndex = _editingText.Length;
        _editSelection = MacTextSelection.CaretAt(_editCaretIndex);
        _editScrollShift = 0f;
        ResetCaretBlink();

        if (!_selection.IsSelected(rowIndex))
            _selection.Select(rowIndex);

        ScrollToRow(rowIndex);
        InvalidateVisual();
    }

    /// <summary>
    /// Commits the current inline cell edit, updating the underlying item/row and raising <see cref="CellEdited"/>.
    /// </summary>
    public void CommitEdit()
    {
        if (!IsEditing)
            return;

        int rowIndex = _editingRowIndex;
        string columnKey = _editingColumnKey!;
        string committedText = _editingText;

        _editingRowIndex = -1;
        _editingColumnKey = null;
        _editingText = string.Empty;
        _editCaretIndex = 0;
        _editSelection = MacTextSelection.Empty;
        _editScrollShift = 0f;

        if (rowIndex >= 0 && rowIndex < _viewItems.Count)
        {
            MacDataGridColumn? column = FindColumn(columnKey);
            if (column != null)
            {
                ApplyCellValue(_viewItems[rowIndex], column, committedText);
                _summaryDirty = true;
            }

            InvalidateVisual();
            CellEdited?.Invoke(rowIndex, columnKey, committedText);
        }
        else
        {
            InvalidateVisual();
        }
    }

    /// <summary>
    /// Aborts the current inline cell edit without modifying the underlying item or raising <see cref="CellEdited"/>.
    /// </summary>
    public void CancelEdit()
    {
        if (!IsEditing)
            return;

        _editingRowIndex = -1;
        _editingColumnKey = null;
        _editingText = string.Empty;
        _editCaretIndex = 0;
        _editSelection = MacTextSelection.Empty;
        _editScrollShift = 0f;
        InvalidateVisual();
    }

    /// <summary>
    /// Scrolls the vertical viewport minimally so that <paramref name="rowIndex"/> is completely visible.
    /// </summary>
    public void ScrollToRow(int rowIndex)
    {
        if (_viewItems.Count == 0)
            return;

        int clampedRow = MathHelper.Clamp(rowIndex, 0, _viewItems.Count - 1);
        float rowTop = MacVirtualizingViewport.ComputeOffsetForIndex(clampedRow, _rowHeight);
        float rowBottom = rowTop + _rowHeight;
        float viewportH = GetBodyViewportRect().Height;

        if (viewportH <= 0f)
        {
            ScrollOffsetY = rowTop;
            return;
        }

        if (rowTop < _scrollOffsetY)
        {
            ScrollOffsetY = rowTop;
        }
        else if (rowBottom > _scrollOffsetY + viewportH)
        {
            ScrollOffsetY = Math.Max(0f, rowBottom - viewportH);
        }
    }

    /// <summary>
    /// Forces recomputation of cached column summary labels on the next render pass.
    /// </summary>
    public void InvalidateSummaries()
    {
        _summaryDirty = true;
        InvalidateVisual();
    }

    protected void AppendItem(object item)
    {
        _items.Add(item);
        _summaryDirty = true;

        bool hasSort = _sortDirection != MacSortDirection.None && !string.IsNullOrEmpty(_sortColumnKey);
        if (hasSort)
        {
            RebuildView();
            return;
        }

        if (PassesFilters(item))
        {
            _viewItems.Add(item);
        }

        SyncScrollBarLayout();
        InvalidateMeasure();
        InvalidateVisual();
    }

    protected override MacElement? HitTestCore(MacPoint localPoint)
    {
        if (Bounds.IsEmpty || !Bounds.Contains(localPoint))
            return null;

        // Overlay scrollbar gets hit priority over rows
        if (_scrollBar.IsVisible && _scrollBar.CanScroll)
        {
            MacElement? barHit = _scrollBar.HitTest(localPoint);
            if (barHit != null)
                return barHit;
        }

        return HitTestSelf(localPoint) ? this : null;
    }

    public override void OnPointerMoved(MacPointerEventArgs e)
    {
        if (!IsEnabled)
            return;

        // Active column resize drag
        if (_resizingColumnIndex >= 0 && _resizingColumnIndex < _columns.Count)
        {
            MacDataGridColumn col = _columns[_resizingColumnIndex];
            float deltaX = e.Position.X - _resizeStartX;
            col.Width = col.ClampWidth(_resizeStartWidth + deltaX);
            Cursor = MacCursorType.ResizeHorizontal;
            ClampScrollOffsets();
            InvalidateVisual();
            e.Handled = true;
            return;
        }

        MacRect headerRect = GetHeaderRect();
        if (headerRect.Contains(e.Position))
        {
            int resizeIdx = HitTestResizeHandle(e.Position);
            int headerIdx = resizeIdx >= 0 ? -1 : HitTestHeaderColumn(e.Position);
            bool visualChanged = _hoveredRowIndex != -1 ||
                                 _hoveredResizeColumnIndex != resizeIdx ||
                                 _hoveredHeaderColumnIndex != headerIdx;

            _hoveredRowIndex = -1;
            _hoveredResizeColumnIndex = resizeIdx;
            _hoveredHeaderColumnIndex = headerIdx;

            if (resizeIdx >= 0)
            {
                Cursor = MacCursorType.ResizeHorizontal;
            }
            else if (headerIdx >= 0 && _columns[headerIdx].IsSortable)
            {
                Cursor = MacCursorType.Hand;
            }
            else
            {
                Cursor = MacCursorType.Arrow;
            }

            if (visualChanged)
                InvalidateVisual();
            return;
        }

        MacRect bodyRect = GetBodyViewportRect();
        if (bodyRect.Contains(e.Position))
        {
            int rowIdx = HitTestRow(e.Position);
            bool visualChanged = _hoveredRowIndex != rowIdx ||
                                 _hoveredHeaderColumnIndex != -1 ||
                                 _hoveredResizeColumnIndex != -1;

            _hoveredHeaderColumnIndex = -1;
            _hoveredResizeColumnIndex = -1;
            _hoveredRowIndex = rowIdx;

            if (IsEditing && rowIdx == _editingRowIndex)
            {
                int colIdx = HitTestBodyColumn(e.Position.X);
                bool overEditCell = colIdx >= 0 &&
                                    string.Equals(_columns[colIdx].Key, _editingColumnKey, StringComparison.Ordinal);
                Cursor = overEditCell ? MacCursorType.IBeam : MacCursorType.Arrow;
            }
            else
            {
                Cursor = MacCursorType.Arrow;
            }

            if (visualChanged)
                InvalidateVisual();
            return;
        }

        ClearHoverState();
    }

    public override void OnPointerExited(MacPointerEventArgs e)
    {
        if (_resizingColumnIndex >= 0)
            return;

        ClearHoverState();
    }

    public override void OnPointerPressed(MacPointerEventArgs e)
    {
        if (!IsEnabled || e.Button != MacPointerButton.Left)
            return;

        // 1. Header bar hit: column resize handle OR column sort toggle
        MacRect headerRect = GetHeaderRect();
        if (headerRect.Contains(e.Position))
        {
            if (IsEditing)
                CommitEdit();

            int resizeIdx = HitTestResizeHandle(e.Position);
            if (resizeIdx >= 0 && resizeIdx < _columns.Count)
            {
                _resizingColumnIndex = resizeIdx;
                _resizeStartX = e.Position.X;
                _resizeStartWidth = _columns[resizeIdx].ResolveWidth();
                Cursor = MacCursorType.ResizeHorizontal;
                e.Handled = true;
                InvalidateVisual();
                return;
            }

            int headerColIdx = HitTestHeaderColumn(e.Position);
            if (headerColIdx >= 0 && headerColIdx < _columns.Count)
            {
                MacDataGridColumn col = _columns[headerColIdx];
                if (col.IsSortable)
                {
                    SortBy(col.Key);
                }
                e.Handled = true;
                return;
            }

            e.Handled = true;
            return;
        }

        // 2. Body viewport hit: inline cell edit caret, selection, or double-click action
        MacRect bodyRect = GetBodyViewportRect();
        if (bodyRect.Contains(e.Position))
        {
            int rowIndex = HitTestRow(e.Position);
            int colIndex = HitTestBodyColumn(e.Position.X);

            // Clicking inside the active inline cell editor moves the caret without committing
            if (IsEditing &&
                rowIndex == _editingRowIndex &&
                colIndex >= 0 &&
                string.Equals(_columns[colIndex].Key, _editingColumnKey, StringComparison.Ordinal))
            {
                MacRect cellRect = ComputeCellRect(rowIndex, colIndex);
                MacRect editorTextRect = GetInlineEditorTextRect(cellRect);
                MacTextStyle editStyle = BuildCellTextStyle(EffectiveTheme, EffectiveTheme.LabelColor, MacTextAlignment.Start, false);
                float localX = e.Position.X - editorTextRect.X + _editScrollShift;
                int hitCaret = MacTextMetrics.HitTestCaretIndex(_editingText, localX, editStyle);

                if (e.ClickCount >= 2)
                {
                    _editSelection = MacInputHelpers.SelectWordRange(_editingText, hitCaret);
                    _editCaretIndex = _editSelection.Caret;
                }
                else if (MacInputHelpers.HasShiftModifier(e.Modifiers))
                {
                    _editSelection = _editSelection.ExtendTo(hitCaret);
                    _editCaretIndex = _editSelection.Caret;
                }
                else
                {
                    _editCaretIndex = hitCaret;
                    _editSelection = MacTextSelection.CaretAt(hitCaret);
                }

                ResetCaretBlink();
                InvalidateVisual();
                e.Handled = true;
                return;
            }

            // Clicking outside the active editing cell commits it cleanly
            if (IsEditing)
                CommitEdit();

            if (rowIndex >= 0 && rowIndex < _viewItems.Count)
            {
                bool ctrlOrMeta = MacInputHelpers.HasPrimaryShortcutModifier(e.Modifiers);
                bool shift = MacInputHelpers.HasShiftModifier(e.Modifiers);

                if (e.ClickCount >= 2)
                {
                    if (!_selection.IsSelected(rowIndex))
                        _selection.Select(rowIndex);

                    RowDoubleClicked?.Invoke(rowIndex, _viewItems[rowIndex]);

                    if (colIndex >= 0 && colIndex < _columns.Count && _columns[colIndex].IsEditable)
                    {
                        BeginEdit(rowIndex, _columns[colIndex].Key);
                    }
                }
                else if (shift)
                {
                    int anchor = _selection.AnchorIndex >= 0
                        ? _selection.AnchorIndex
                        : (_selection.PrimaryIndex >= 0 ? _selection.PrimaryIndex : rowIndex);
                    _selection.SelectRange(anchor, rowIndex);
                }
                else if (ctrlOrMeta)
                {
                    _selection.Toggle(rowIndex);
                }
                else
                {
                    _selection.Select(rowIndex);
                }

                e.Handled = true;
                return;
            }

            // Clicking empty space below rows clears selection
            if (_selection.HasSelection)
                _selection.Clear();

            e.Handled = true;
            return;
        }

        // Clicking summary row commits any active edit
        if (IsEditing)
            CommitEdit();
    }

    public override void OnPointerReleased(MacPointerEventArgs e)
    {
        if (_resizingColumnIndex >= 0)
        {
            _resizingColumnIndex = -1;
            int resizeIdx = GetHeaderRect().Contains(e.Position) ? HitTestResizeHandle(e.Position) : -1;
            _hoveredResizeColumnIndex = resizeIdx;
            Cursor = resizeIdx >= 0 ? MacCursorType.ResizeHorizontal : MacCursorType.Arrow;
            InvalidateVisual();
            e.Handled = true;
        }
    }

    public override void OnPointerCaptureLost()
    {
        if (_resizingColumnIndex >= 0)
        {
            _resizingColumnIndex = -1;
            _hoveredResizeColumnIndex = -1;
            Cursor = MacCursorType.Arrow;
            InvalidateVisual();
        }
    }

    public override void OnScrollWheel(MacScrollEventArgs e)
    {
        if (!IsEnabled)
            return;

        bool handled = false;
        bool shift = MacInputHelpers.HasShiftModifier(e.Modifiers);

        // Horizontal scroll via explicit DeltaX or Shift+Wheel
        float horizontalDelta = Math.Abs(e.DeltaX) > 0.001f
            ? e.DeltaX
            : (shift ? e.DeltaY : 0f);

        if (Math.Abs(horizontalDelta) > 0.001f && MaxScrollOffsetX > 0.5f)
        {
            float beforeX = _scrollOffsetX;
            ScrollOffsetX = _scrollOffsetX - horizontalDelta * 40f;
            if (!MathHelper.Approximately(beforeX, _scrollOffsetX))
                handled = true;
        }

        // Vertical scroll
        if (!shift && Math.Abs(e.DeltaY) > 0.001f && MaxScrollOffsetY > 0.5f)
        {
            float step = Math.Max(30f, _rowHeight * 1.5f);
            float beforeY = _scrollOffsetY;
            ScrollOffsetY = _scrollOffsetY - e.DeltaY * step;
            if (!MathHelper.Approximately(beforeY, _scrollOffsetY))
            {
                _scrollBar.WakeOverlay();
                handled = true;
            }
        }

        if (handled)
            e.Handled = true;
    }

    public override void OnTextInput(MacTextInputEventArgs e)
    {
        if (!IsEnabled || !IsEditing || string.IsNullOrEmpty(e.Text))
            return;

        var filtered = new StringBuilder(e.Text.Length);
        for (int i = 0; i < e.Text.Length; i++)
        {
            char c = e.Text[i];
            if (!char.IsControl(c))
                filtered.Append(c);
        }

        if (filtered.Length == 0)
            return;

        InsertEditText(filtered.ToString());
        e.Handled = true;
    }

    public override void OnKeyDown(MacKeyEventArgs e)
    {
        if (!IsEnabled)
            return;

        if (IsEditing)
        {
            HandleEditingKeyDown(e);
            return;
        }

        if (_viewItems.Count == 0)
        {
            if (e.Key == MacKey.Escape && _selection.HasSelection)
            {
                _selection.Clear();
                e.Handled = true;
            }
            return;
        }

        bool primary = MacInputHelpers.HasPrimaryShortcutModifier(e.Modifiers);
        bool shift = MacInputHelpers.HasShiftModifier(e.Modifiers);

        if (primary && e.Key == MacKey.A)
        {
            _selection.SelectAll(_viewItems.Count);
            e.Handled = true;
            return;
        }

        int current = _selection.PrimaryIndex;
        int pageRows = Math.Max(1, (int)Math.Floor(GetBodyViewportRect().Height / _rowHeight));

        switch (e.Key)
        {
            case MacKey.Down:
                NavigateSelection(current < 0 ? 0 : Math.Min(_viewItems.Count - 1, current + 1), shift);
                e.Handled = true;
                break;

            case MacKey.Up:
                NavigateSelection(current <= 0 ? 0 : current - 1, shift);
                e.Handled = true;
                break;

            case MacKey.PageDown:
                NavigateSelection(current < 0 ? Math.Min(_viewItems.Count - 1, pageRows) : Math.Min(_viewItems.Count - 1, current + pageRows), shift);
                e.Handled = true;
                break;

            case MacKey.PageUp:
                NavigateSelection(current <= 0 ? 0 : Math.Max(0, current - pageRows), shift);
                e.Handled = true;
                break;

            case MacKey.Home:
                NavigateSelection(0, shift);
                e.Handled = true;
                break;

            case MacKey.End:
                NavigateSelection(_viewItems.Count - 1, shift);
                e.Handled = true;
                break;

            case MacKey.Enter:
                if (TryBeginEditPrimarySelectedRow())
                {
                    e.Handled = true;
                }
                else if (current >= 0 && current < _viewItems.Count)
                {
                    RowDoubleClicked?.Invoke(current, _viewItems[current]);
                    e.Handled = true;
                }
                break;

            case MacKey.Escape:
                if (_selection.HasSelection)
                {
                    _selection.Clear();
                    e.Handled = true;
                }
                break;

            case MacKey.F2:
                if (TryBeginEditPrimarySelectedRow())
                {
                    e.Handled = true;
                }
                break;
        }
    }

    public override void OnFocusChanged(bool isFocused)
    {
        if (!isFocused && IsEditing)
        {
            CommitEdit();
        }

        InvalidateVisual();
    }

    public override bool HasActiveAnimation => (IsEditing && IsEnabled) || base.HasActiveAnimation;

    public override double? GetNextAnimationWakeDelaySeconds() =>
        (IsEditing && IsEnabled) ? ComputePeriodicWakeDelay(_caretTimer, 0.53) : (double?)null;

    public override void OnAnimationTick(double deltaTime)
    {
        if (!IsEditing || !IsEnabled || double.IsNaN(deltaTime) || double.IsInfinity(deltaTime) || deltaTime <= 0.0)
            return;

        bool prevVisible = _caretVisible;
        _caretTimer += deltaTime;
        if (_caretTimer >= 0.53)
        {
            _caretTimer %= 0.53;
            _caretVisible = !_caretVisible;
        }

        if (prevVisible != _caretVisible)
            InvalidateCaretVisual();
    }

    public override MacRect? GetImeCaretRect()
    {
        if (!IsFocused || !IsEnabled || !IsEditing || Bounds.IsEmpty)
            return null;

        int colIndex = _editingColumnKey != null ? FindColumnIndex(_editingColumnKey) : -1;
        if (_editingRowIndex < 0 || _editingRowIndex >= _viewItems.Count || colIndex < 0 || colIndex >= _columns.Count)
            return null;

        MacRect bodyRect = GetBodyViewportRect();
        if (bodyRect.IsEmpty)
            return null;

        MacRect cellRect = ComputeCellRect(_editingRowIndex, colIndex);
        MacRect textRect = GetInlineEditorTextRect(cellRect);
        if (textRect.IsEmpty)
            return null;

        MacTheme theme = EffectiveTheme;
        MacTextStyle editStyle = BuildCellTextStyle(
            theme,
            ApplyElementOpacity(theme.LabelColor),
            MacTextAlignment.Start,
            isSelected: false) with
        {
            Trimming = MacTextTrimming.None
        };

        int clampedCaret = MathHelper.Clamp(_editCaretIndex, 0, _editingText.Length);
        float caretOffsetX = _editingText.Length > 0
            ? MacTextMetrics.MeasurePrefixWidth(_editingText, clampedCaret, editStyle)
            : 0f;
        float scrollShift = caretOffsetX > textRect.Width - 4f
            ? caretOffsetX - (textRect.Width - 4f)
            : 0f;

        float rawCaretX = MathHelper.Clamp(textRect.X + caretOffsetX - scrollShift, textRect.Left, textRect.Right);
        float caretX = MathHelper.Clamp(rawCaretX, bodyRect.Left, bodyRect.Right);
        float caretH = Math.Min(Math.Max(1f, textRect.Height - 6f), editStyle.FontSize * 1.24f);
        float rawCaretY = textRect.Y + (textRect.Height - caretH) * 0.5f;
        float caretY = MathHelper.Clamp(rawCaretY, bodyRect.Top, Math.Max(bodyRect.Top, bodyRect.Bottom - caretH));
        return new MacRect(caretX, caretY, 1.5f, Math.Max(1f, caretH));
    }

    protected override MacSize MeasureOverride(MacSize availableSize)
    {
        float totalColsW = ComputeTotalColumnsWidth();
        float desiredW = float.IsInfinity(availableSize.Width)
            ? Math.Max(320f, totalColsW)
            : availableSize.Width;

        double bodyExtent = _viewItems.Count * (double)_rowHeight;
        double summaryH = _showSummaryRow ? _summaryHeight : 0d;
        double fullH = _headerHeight + bodyExtent + summaryH;

        float desiredH = float.IsInfinity(availableSize.Height)
            ? (float)MathHelper.Clamp(fullH, _headerHeight + _rowHeight * 4d + summaryH, 480d)
            : availableSize.Height;

        _scrollBar.Measure(new MacSize(10f, Math.Max(0f, desiredH - _headerHeight - (float)summaryH)));
        return new MacSize(desiredW, desiredH);
    }

    protected override void ArrangeOverride(MacRect bounds)
    {
        _suppressChildLayoutInvalidation = true;
        try
        {
            ClampScrollOffsets();
            SyncScrollBarLayout();
        }
        finally
        {
            _suppressChildLayoutInvalidation = false;
        }
    }

    protected override void RenderChildren(IMacCanvas canvas)
    {
        if (_scrollBar.IsVisible && _scrollBar.CanScroll)
        {
            _scrollBar.Render(canvas);
        }
    }

    protected override void OnRender(IMacCanvas canvas)
    {
        LastRenderedRowCount = 0;
        if (Bounds.IsEmpty)
            return;

        MacTheme theme = EffectiveTheme;
        float outerRadius = theme.IsLiquidGlass ? 12f : 8f;
        MacCornerRadius outerCorner = new(outerRadius);

        // Subtle ambient elevation shadow behind container
        if (!theme.IsDark)
        {
            canvas.DrawShadow(Bounds, outerCorner, theme.CardShadow, squircle: true);
        }

        MacColor surfaceBg = theme.IsDark
            ? (theme.IsLiquidGlass ? MacColor.FromRgba(26, 28, 34, 0.88) : MacColor.FromRgba(30, 30, 32, 0.94))
            : (theme.IsLiquidGlass ? MacColor.FromRgba(255, 255, 255, 0.90) : theme.InputBackground);

        // Fill base surface
        canvas.DrawRoundRect(
            Bounds,
            outerCorner,
            new MacSolidBrush(ApplyElementOpacity(surfaceBg)),
            squircle: true);

        // Prepare zero-allocation column width scratch buffer
        int colCount = _columns.Count;
        EnsureColumnWidthScratch(colCount);
        float totalColsWidth = 0f;
        for (int c = 0; c < colCount; c++)
        {
            float w = _columns[c].ResolveWidth();
            _columnWidthsScratch[c] = w;
            totalColsWidth += w;
        }

        MacRect headerRect = GetHeaderRect();
        MacRect bodyRect = GetBodyViewportRect();
        MacRect summaryRect = GetSummaryRect();

        canvas.Save();
        try
        {
            canvas.ClipRoundRect(Bounds, outerCorner, squircle: true);

            // 1. Virtualized Body Viewport (strictly O(visible))
            if (!bodyRect.IsEmpty)
            {
                RenderBody(canvas, theme, bodyRect, colCount);
            }

            // 2. Active column resize guide hairline across body
            if (_resizingColumnIndex >= 0 && _resizingColumnIndex < colCount && !bodyRect.IsEmpty)
            {
                float guideX = Bounds.X - _scrollOffsetX;
                for (int c = 0; c <= _resizingColumnIndex; c++)
                    guideX += _columnWidthsScratch[c];

                if (guideX >= bodyRect.Left && guideX <= bodyRect.Right)
                {
                    canvas.DrawLine(
                        new MacPoint(guideX, bodyRect.Top),
                        new MacPoint(guideX, bodyRect.Bottom),
                        ApplyElementOpacity(theme.AccentColor.WithOpacity(0.55)),
                        1f,
                        roundCap: false);
                }
            }

            // 3. Sticky Frosted Column Header Bar
            if (!headerRect.IsEmpty)
            {
                RenderHeader(canvas, theme, headerRect, colCount);
            }

            // 4. Optional Pinned Summary Footer Bar
            if (_showSummaryRow && !summaryRect.IsEmpty)
            {
                RenderSummaryRow(canvas, theme, summaryRect, colCount);
            }

            // 5. Subtle horizontal scroll indicator capsule when columns overflow horizontally
            if (MaxScrollOffsetX > 0.5f && !bodyRect.IsEmpty)
            {
                RenderHorizontalScrollIndicator(canvas, theme, bodyRect, totalColsWidth);
            }
        }
        finally
        {
            canvas.Restore();
        }

        // 6. Crisp outer macOS hairline border, optional inset focus ring & Liquid Glass top specular rim
        bool showFocus = IsFocused && IsEnabled && ShowFocusRing;
        if (showFocus)
        {
            MacRect focusRect = Bounds.Deflate(1.5f);
            if (!focusRect.IsEmpty)
            {
                canvas.DrawRoundRect(
                    focusRect,
                    new MacCornerRadius(Math.Max(0f, outerRadius - 1.5f)),
                    fill: null,
                    stroke: ApplyElementOpacity(theme.FocusRingColor),
                    strokeWidth: 3f,
                    squircle: true);
            }
        }

        MacColor borderColor = showFocus
            ? theme.AccentColor.WithOpacity(theme.IsDark ? 0.65 : 0.55)
            : (theme.IsDark
                ? MacColor.FromRgba(255, 255, 255, theme.IsLiquidGlass ? 0.16 : 0.12)
                : theme.BorderLow);

        canvas.DrawRoundRect(
            Bounds.Deflate(0.5f),
            new MacCornerRadius(Math.Max(0f, outerRadius - 0.5f)),
            fill: null,
            stroke: ApplyElementOpacity(borderColor),
            strokeWidth: 1f,
            squircle: true);

        if (theme.IsLiquidGlass)
        {
            MacColor topGlint = theme.IsDark
                ? MacColor.FromRgba(255, 255, 255, 0.20)
                : MacColor.FromRgba(255, 255, 255, 0.78);
            canvas.DrawLine(
                new MacPoint(Bounds.Left + outerRadius, Bounds.Top + 1f),
                new MacPoint(Bounds.Right - outerRadius, Bounds.Top + 1f),
                ApplyElementOpacity(topGlint),
                1f,
                roundCap: true);
        }
    }

    private void RenderHeader(IMacCanvas canvas, MacTheme theme, MacRect headerRect, int colCount)
    {
        canvas.Save();
        try
        {
            canvas.ClipRect(headerRect);

            if (theme.IsLiquidGlass)
            {
                // Frosted vibrancy backdrop material for sticky header
                MacBackdropBlurStyle headerGlass = new(
                    BlurRadius: 26f,
                    TintColor: ApplyElementOpacity(theme.IsDark
                        ? MacColor.FromRgba(38, 40, 46, 0.76)
                        : MacColor.FromRgba(246, 247, 250, 0.80)),
                    SpecularBorderColor: MacColor.Transparent,
                    BorderThickness: 0f,
                    NoiseOpacity: 0.02f,
                    TopSpecularHighlight: null);

                canvas.DrawBackdropBlur(headerRect, MacCornerRadius.Zero, headerGlass, squircle: false);
            }
            else
            {
                // Opaque Classic mode: use a solid header fill directly (avoids per-frame backdrop blur readback)
                MacColor solidHeaderBg = theme.IsDark
                    ? MacColor.FromRgb(38, 40, 46)
                    : MacColor.FromRgb(246, 247, 250);
                canvas.DrawRect(headerRect, new MacSolidBrush(ApplyElementOpacity(solidHeaderBg)));
            }

            // Subtle vertical Apple sheen gradient over frosted header
            MacColor topSheen = theme.IsDark
                ? MacColor.FromRgba(255, 255, 255, 0.045)
                : MacColor.FromRgba(255, 255, 255, 0.55);
            MacColor bottomSheen = theme.IsDark
                ? MacColor.FromRgba(0, 0, 0, 0.08)
                : MacColor.FromRgba(0, 0, 0, 0.025);
            canvas.DrawRect(
                headerRect,
                MacLinearGradientBrush.Vertical(ApplyElementOpacity(topSheen), ApplyElementOpacity(bottomSheen)));

            // Top inner specular highlight
            MacColor innerTopLine = theme.IsDark
                ? MacColor.FromRgba(255, 255, 255, 0.09)
                : MacColor.FromRgba(255, 255, 255, 0.85);
            canvas.DrawLine(
                new MacPoint(headerRect.Left, headerRect.Top + 0.5f),
                new MacPoint(headerRect.Right, headerRect.Top + 0.5f),
                ApplyElementOpacity(innerTopLine),
                1f,
                roundCap: false);

            MacColor dividerColor = ApplyElementOpacity(theme.SeparatorColor);
            MacColor accentDividerColor = ApplyElementOpacity(theme.AccentColor);
            MacColor hoverFill = ApplyElementOpacity(theme.IsDark
                ? MacColor.FromRgba(255, 255, 255, 0.06)
                : MacColor.FromRgba(0, 0, 0, 0.04));

            MacTextStyle baseHeaderStyle = theme.Typography.GetStyle(
                MacTypographyRole.Subheadline,
                ApplyElementOpacity(theme.SecondaryLabelColor),
                MacTextAlignment.Start) with
            {
                FontSize = 11.5f,
                Weight = MacFontWeight.SemiBold,
                VerticalAlignment = MacVerticalAlignment.Center,
                Trimming = MacTextTrimming.CharacterEllipsis
            };

            MacColor activeHeaderTextColor = ApplyElementOpacity(theme.LabelColor);
            MacColor chevronColor = ApplyElementOpacity(theme.AccentColor);

            float colX = headerRect.X - _scrollOffsetX;
            for (int c = 0; c < colCount; c++)
            {
                float colW = _columnWidthsScratch[c];
                float colRight = colX + colW;

                if (colRight >= headerRect.Left - 1f && colX <= headerRect.Right + 1f)
                {
                    MacDataGridColumn col = _columns[c];
                    MacRect cellRect = new(colX, headerRect.Y, colW, headerRect.Height);

                    bool isSorted = _sortDirection != MacSortDirection.None &&
                                    string.Equals(_sortColumnKey, col.Key, StringComparison.Ordinal);
                    bool isHovered = c == _hoveredHeaderColumnIndex && col.IsSortable;

                    if (isHovered)
                    {
                        canvas.DrawRect(cellRect, new MacSolidBrush(hoverFill));
                    }

                    // Header label
                    float rightPad = isSorted ? SortChevronReserveWidth + 4f : CellHorizontalPadding;
                    float textW = Math.Max(0f, colW - CellHorizontalPadding - rightPad);
                    if (textW > 1f && col.Header.Length > 0)
                    {
                        MacRect textRect = new(colX + CellHorizontalPadding, headerRect.Y, textW, headerRect.Height);
                        MacTextStyle textStyle = baseHeaderStyle with
                        {
                            Alignment = col.Alignment,
                            Color = isSorted ? activeHeaderTextColor : baseHeaderStyle.Color
                        };
                        canvas.DrawText(col.Header, textRect, textStyle);
                    }

                    // Crisp geometric sort triangle chevron (▲ / ▼)
                    if (isSorted && colW >= 24f)
                    {
                        DrawSortChevron(canvas, colRight - 13f, headerRect.CenterY, _sortDirection == MacSortDirection.Ascending, chevronColor);
                    }

                    // Crisp Finder-style inset vertical divider & active resize handle feedback
                    bool isResizeActive = c == _resizingColumnIndex || c == _hoveredResizeColumnIndex;
                    if (colRight <= headerRect.Right + 0.5f)
                    {
                        float sepTop = isResizeActive ? headerRect.Top + 3f : headerRect.Top + 7f;
                        float sepBottom = isResizeActive ? headerRect.Bottom - 3f : headerRect.Bottom - 7f;
                        canvas.DrawLine(
                            new MacPoint(colRight - 0.5f, sepTop),
                            new MacPoint(colRight - 0.5f, sepBottom),
                            isResizeActive ? accentDividerColor : dividerColor,
                            isResizeActive ? 1.5f : 1f,
                            roundCap: true);
                    }
                }

                colX = colRight;
            }

            // Crisp hairline bottom border under sticky header
            MacColor headerBottomLine = theme.IsDark
                ? MacColor.FromRgba(255, 255, 255, 0.14)
                : theme.BorderLow;
            canvas.DrawLine(
                new MacPoint(headerRect.Left, headerRect.Bottom - 0.5f),
                new MacPoint(headerRect.Right, headerRect.Bottom - 0.5f),
                ApplyElementOpacity(headerBottomLine),
                1f,
                roundCap: false);
        }
        finally
        {
            canvas.Restore();
        }
    }

    private void RenderBody(IMacCanvas canvas, MacTheme theme, MacRect bodyRect, int colCount)
    {
        int totalRows = _viewItems.Count;
        if (totalRows == 0)
        {
            LastRenderedRowCount = 0;
            RenderEmptyState(canvas, theme, bodyRect);
            return;
        }

        MacVisibleRange visible = MacVirtualizingViewport.ComputeFixedHeightRange(
            totalRows,
            _rowHeight,
            _scrollOffsetY,
            bodyRect.Height,
            DefaultOverscanRows);

        if (visible.IsEmpty)
        {
            LastRenderedRowCount = 0;
            return;
        }

        // Pre-allocate brushes & text styles OUTSIDE the row loop (zero per-row allocations)
        float rowInsetX = _showGridLines ? 2f : 6f;
        float pillRadius = _showGridLines ? 4f : (theme.IsLiquidGlass ? 8f : 6f);
        MacCornerRadius pillCorner = new(pillRadius);

        MacBrush selectedBrush = MacLinearGradientBrush.Vertical(
            ApplyElementOpacity(theme.AccentLight),
            ApplyElementOpacity(theme.AccentColor));
        MacBrush hoverBrush = new MacSolidBrush(ApplyElementOpacity(theme.IsDark
            ? MacColor.FromRgba(255, 255, 255, 0.065)
            : MacColor.FromRgba(0, 0, 0, 0.045)));
        MacBrush stripeBrush = new MacSolidBrush(ApplyElementOpacity(theme.IsDark
            ? MacColor.FromRgba(255, 255, 255, 0.028)
            : MacColor.FromRgba(0, 0, 0, 0.024)));

        MacColor selectedSpecular = ApplyElementOpacity(MacColor.FromRgba(255, 255, 255, theme.IsDark ? 0.18 : 0.28));
        MacColor gridLineColor = ApplyElementOpacity(theme.SeparatorColor.MultiplyOpacity(0.55));

        MacColor labelColor = ApplyElementOpacity(theme.LabelColor);
        MacColor selectedTextColor = ApplyElementOpacity(MacColor.White);

        MacTextStyle normalStartStyle = BuildCellTextStyle(theme, labelColor, MacTextAlignment.Start, false);
        MacTextStyle normalCenterStyle = normalStartStyle with { Alignment = MacTextAlignment.Center };
        MacTextStyle normalEndStyle = normalStartStyle with { Alignment = MacTextAlignment.End };

        MacTextStyle selectedStartStyle = BuildCellTextStyle(theme, selectedTextColor, MacTextAlignment.Start, true);
        MacTextStyle selectedCenterStyle = selectedStartStyle with { Alignment = MacTextAlignment.Center };
        MacTextStyle selectedEndStyle = selectedStartStyle with { Alignment = MacTextAlignment.End };

        canvas.Save();
        try
        {
            canvas.ClipRect(bodyRect);

            int renderedRows = 0;
            float pillWidth = Math.Max(0f, bodyRect.Width - rowInsetX * 2f);
            float pillHeight = Math.Max(0f, _rowHeight - 2f);

            for (int rowIndex = visible.StartIndex; rowIndex <= visible.EndIndex; rowIndex++)
            {
                object item = _viewItems[rowIndex];
                float rowY = (float)(bodyRect.Y + (rowIndex * (double)_rowHeight - _scrollOffsetY));
                MacRect rowRect = new(bodyRect.X, rowY, bodyRect.Width, _rowHeight);
                renderedRows++;

                bool isSelected = _selection.IsSelected(rowIndex);
                bool isHovered = rowIndex == _hoveredRowIndex;

                // Row background pill (Finder selection / hover / zebra striping)
                if (pillWidth > 0f && pillHeight > 0f)
                {
                    MacRect pillRect = new(rowRect.X + rowInsetX, rowRect.Y + 1f, pillWidth, pillHeight);
                    if (isSelected)
                    {
                        canvas.DrawRoundRect(pillRect, pillCorner, selectedBrush, squircle: true);
                        if (theme.IsLiquidGlass)
                        {
                            canvas.DrawLine(
                                new MacPoint(pillRect.Left + pillRadius, pillRect.Top + 0.75f),
                                new MacPoint(pillRect.Right - pillRadius, pillRect.Top + 0.75f),
                                selectedSpecular,
                                0.75f,
                                roundCap: true);
                        }
                    }
                    else if (isHovered)
                    {
                        canvas.DrawRoundRect(pillRect, pillCorner, hoverBrush, squircle: true);
                    }
                    else if (_alternatingRows && (rowIndex & 1) == 1)
                    {
                        canvas.DrawRoundRect(pillRect, pillCorner, stripeBrush, squircle: true);
                    }
                }

                // Optional horizontal row hairline
                if (_showGridLines)
                {
                    float lineY = rowRect.Bottom - 0.5f;
                    canvas.DrawLine(
                        new MacPoint(bodyRect.Left, lineY),
                        new MacPoint(bodyRect.Right, lineY),
                        gridLineColor,
                        0.75f,
                        roundCap: false);
                }

                // Render visible columns for this row (with horizontal viewport culling)
                bool rowIsEditing = _editingRowIndex == rowIndex && !string.IsNullOrEmpty(_editingColumnKey);
                float colX = bodyRect.X - _scrollOffsetX;

                for (int c = 0; c < colCount; c++)
                {
                    float colW = _columnWidthsScratch[c];
                    float colRight = colX + colW;

                    if (colRight < bodyRect.Left)
                    {
                        colX = colRight;
                        continue;
                    }

                    if (colX > bodyRect.Right)
                        break;

                    MacDataGridColumn col = _columns[c];
                    MacRect cellRect = new(colX, rowY, colW, _rowHeight);

                    if (rowIsEditing && string.Equals(col.Key, _editingColumnKey, StringComparison.Ordinal))
                    {
                        RenderInlineCellEditor(canvas, theme, cellRect, normalStartStyle);
                    }
                    else if (col.CustomCellRenderer != null)
                    {
                        canvas.Save();
                        try
                        {
                            canvas.ClipRect(cellRect);
                            col.CustomCellRenderer(canvas, cellRect, item, isSelected, theme);
                        }
                        finally
                        {
                            canvas.Restore();
                        }
                    }
                    else
                    {
                        string cellText = GetCellText(item, col);
                        if (cellText.Length > 0)
                        {
                            float textW = Math.Max(0f, colW - CellHorizontalPadding * 2f);
                            if (textW > 1f)
                            {
                                MacRect textRect = new(colX + CellHorizontalPadding, rowY, textW, _rowHeight);
                                MacTextStyle style = SelectCellStyle(
                                    col.Alignment,
                                    isSelected,
                                    normalStartStyle,
                                    normalCenterStyle,
                                    normalEndStyle,
                                    selectedStartStyle,
                                    selectedCenterStyle,
                                    selectedEndStyle);
                                canvas.DrawText(cellText, textRect, style);
                            }
                        }
                    }

                    colX = colRight;
                }
            }

            // Optional vertical column grid hairlines drawn cleanly across visible body height
            if (_showGridLines && colCount > 1)
            {
                float maxContentY = Math.Min(bodyRect.Bottom, (float)(bodyRect.Y + (totalRows * (double)_rowHeight - _scrollOffsetY)));
                float colX = bodyRect.X - _scrollOffsetX;
                for (int c = 0; c < colCount - 1; c++)
                {
                    colX += _columnWidthsScratch[c];
                    if (colX >= bodyRect.Left && colX <= bodyRect.Right)
                    {
                        canvas.DrawLine(
                            new MacPoint(colX - 0.5f, bodyRect.Top),
                            new MacPoint(colX - 0.5f, maxContentY),
                            gridLineColor,
                            0.75f,
                            roundCap: false);
                    }
                }
            }

            LastRenderedRowCount = renderedRows;
        }
        finally
        {
            canvas.Restore();
        }
    }

    private void RenderInlineCellEditor(IMacCanvas canvas, MacTheme theme, MacRect cellRect, MacTextStyle baseTextStyle)
    {
        MacRect editorBox = cellRect.Deflate(new MacThickness(3f, 2f));
        if (editorBox.IsEmpty)
            return;

        float radius = theme.IsLiquidGlass ? 6f : 4.5f;
        MacCornerRadius corner = new(radius);

        // Translucent macOS focus halo
        if (ShowFocusRing)
        {
            canvas.DrawRoundRect(
                editorBox.Inflate(1.5f, 1.5f),
                new MacCornerRadius(radius + 1.5f),
                fill: null,
                stroke: ApplyElementOpacity(theme.FocusRingColor),
                strokeWidth: 2.5f,
                squircle: true);
        }

        // Recessed input well
        canvas.DrawRoundRect(
            editorBox,
            corner,
            new MacSolidBrush(ApplyElementOpacity(theme.InputBackground)),
            stroke: ApplyElementOpacity(theme.AccentColor.WithOpacity(0.90)),
            strokeWidth: 1.25f,
            squircle: true);

        MacRect textRect = GetInlineEditorTextRect(cellRect);
        if (textRect.IsEmpty)
            return;

        MacTextStyle editStyle = baseTextStyle with
        {
            Alignment = MacTextAlignment.Start,
            Trimming = MacTextTrimming.None,
            Color = ApplyElementOpacity(theme.LabelColor)
        };

        canvas.Save();
        try
        {
            canvas.ClipRect(textRect.Inflate(1f, 0f));

            float caretOffsetX = MacInputHelpers.MeasurePrefixWidth(canvas, _editingText, _editCaretIndex, editStyle);
            float scrollShift = caretOffsetX > textRect.Width - 4f
                ? caretOffsetX - (textRect.Width - 4f)
                : 0f;
            _editScrollShift = scrollShift;

            // Selection highlight inside inline editor
            if (!_editSelection.IsEmpty && _editingText.Length > 0)
            {
                float selStartX = MacInputHelpers.MeasurePrefixWidth(canvas, _editingText, _editSelection.Start, editStyle);
                float selEndX = MacInputHelpers.MeasurePrefixWidth(canvas, _editingText, _editSelection.End, editStyle);
                float selW = Math.Max(2f, selEndX - selStartX);
                float selH = Math.Min(textRect.Height - 4f, editStyle.FontSize * 1.28f);
                float selY = textRect.Y + (textRect.Height - selH) * 0.5f;
                MacRect selRect = new(textRect.X + selStartX - scrollShift, selY, selW, selH);

                canvas.DrawRoundRect(
                    selRect,
                    new MacCornerRadius(2.5f),
                    new MacSolidBrush(ApplyElementOpacity(theme.AccentSelection)),
                    squircle: false);
            }

            if (_editingText.Length > 0)
            {
                MacRect shiftedTextRect = new(
                    textRect.X - scrollShift,
                    textRect.Y,
                    textRect.Width + scrollShift + 8f,
                    textRect.Height);
                canvas.DrawText(_editingText, shiftedTextRect, editStyle);
            }

            // Blinking accent caret
            if (_caretVisible && IsEnabled && _editSelection.IsEmpty)
            {
                float caretX = textRect.X + caretOffsetX - scrollShift;
                float caretH = Math.Min(textRect.Height - 6f, editStyle.FontSize * 1.24f);
                float caretY = textRect.Y + (textRect.Height - caretH) * 0.5f;
                canvas.DrawLine(
                    new MacPoint(caretX, caretY),
                    new MacPoint(caretX, caretY + caretH),
                    ApplyElementOpacity(theme.AccentColor),
                    1.5f,
                    roundCap: true);
            }
        }
        finally
        {
            canvas.Restore();
        }
    }

    private void RenderSummaryRow(IMacCanvas canvas, MacTheme theme, MacRect summaryRect, int colCount)
    {
        EnsureSummaryCache();

        canvas.Save();
        try
        {
            canvas.ClipRect(summaryRect);

            // Subtle elevated footer surface (Apple Numbers style)
            MacColor topBg = theme.IsDark
                ? MacColor.FromRgba(40, 42, 48, theme.IsLiquidGlass ? 0.88 : 0.96)
                : MacColor.FromRgba(247, 248, 251, theme.IsLiquidGlass ? 0.90 : 0.98);
            MacColor bottomBg = theme.IsDark
                ? MacColor.FromRgba(33, 35, 40, theme.IsLiquidGlass ? 0.92 : 0.98)
                : MacColor.FromRgba(241, 242, 246, theme.IsLiquidGlass ? 0.92 : 0.98);

            canvas.DrawRect(
                summaryRect,
                MacLinearGradientBrush.Vertical(ApplyElementOpacity(topBg), ApplyElementOpacity(bottomBg)));

            // Elevated top divider hairline + crisp inner highlight
            MacColor topDivider = theme.IsDark
                ? MacColor.FromRgba(255, 255, 255, 0.16)
                : theme.BorderMid;
            canvas.DrawLine(
                new MacPoint(summaryRect.Left, summaryRect.Top + 0.5f),
                new MacPoint(summaryRect.Right, summaryRect.Top + 0.5f),
                ApplyElementOpacity(topDivider),
                1f,
                roundCap: false);

            MacColor topHighlight = theme.IsDark
                ? MacColor.FromRgba(255, 255, 255, 0.06)
                : MacColor.FromRgba(255, 255, 255, 0.72);
            canvas.DrawLine(
                new MacPoint(summaryRect.Left, summaryRect.Top + 1.5f),
                new MacPoint(summaryRect.Right, summaryRect.Top + 1.5f),
                ApplyElementOpacity(topHighlight),
                1f,
                roundCap: false);

            MacTextStyle baseSummaryStyle = theme.Typography.GetStyle(
                MacTypographyRole.Callout,
                ApplyElementOpacity(theme.LabelColor),
                MacTextAlignment.Start) with
            {
                FontSize = 12f,
                Weight = MacFontWeight.Bold,
                VerticalAlignment = MacVerticalAlignment.Center,
                Trimming = MacTextTrimming.CharacterEllipsis
            };

            float colX = summaryRect.X - _scrollOffsetX;
            for (int c = 0; c < colCount; c++)
            {
                float colW = _columnWidthsScratch[c];
                float colRight = colX + colW;

                if (colRight >= summaryRect.Left && colX <= summaryRect.Right)
                {
                    string summaryText = c < _summaryCache.Length ? _summaryCache[c] : string.Empty;
                    if (summaryText.Length > 0)
                    {
                        float textW = Math.Max(0f, colW - CellHorizontalPadding * 2f);
                        if (textW > 1f)
                        {
                            MacRect textRect = new(colX + CellHorizontalPadding, summaryRect.Y + 1f, textW, Math.Max(0f, summaryRect.Height - 1f));
                            MacTextStyle style = baseSummaryStyle with { Alignment = _columns[c].Alignment };
                            canvas.DrawText(summaryText, textRect, style);
                        }
                    }
                }

                colX = colRight;
            }
        }
        finally
        {
            canvas.Restore();
        }
    }

    private void RenderHorizontalScrollIndicator(IMacCanvas canvas, MacTheme theme, MacRect bodyRect, float totalColsWidth)
    {
        float trackW = Math.Max(0f, bodyRect.Width - 18f);
        if (trackW <= 24f || totalColsWidth <= 0f)
            return;

        float ratio = MathHelper.Clamp(bodyRect.Width / totalColsWidth, 0.08f, 1f);
        float thumbW = MathHelper.Clamp(trackW * ratio, 28f, trackW);
        float maxScroll = MaxScrollOffsetX;
        float t = maxScroll > 0.001f ? MathHelper.Clamp(_scrollOffsetX / maxScroll, 0f, 1f) : 0f;
        float thumbX = bodyRect.Left + 4f + (trackW - thumbW) * t;
        float thumbY = bodyRect.Bottom - 6.5f;

        MacColor thumbColor = theme.IsDark
            ? MacColor.FromRgba(255, 255, 255, 0.28)
            : MacColor.FromRgba(0, 0, 0, 0.24);

        canvas.DrawRoundRect(
            new MacRect(thumbX, thumbY, thumbW, 4.5f),
            new MacCornerRadius(2.25f),
            new MacSolidBrush(ApplyElementOpacity(thumbColor)),
            squircle: false);
    }

    /// <summary>
    /// Empty-state message displayed when the grid has no rows.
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
    /// Empty-state message displayed when active filters match zero rows.
    /// Resolves dynamically from <see cref="MacLocalization.Current"/> unless explicitly overridden.
    /// </summary>
    public string NoResultsText
    {
        get => _noResultsText ?? MacLocalization.Current.Get("common.noResults", "No Matching Results");
        set
        {
            if (string.Equals(_noResultsText, value, StringComparison.Ordinal))
                return;
            _noResultsText = value;
            InvalidateVisual();
        }
    }

    private void RenderEmptyState(IMacCanvas canvas, MacTheme theme, MacRect bodyRect)
    {
        string message = !string.IsNullOrWhiteSpace(_filterText) || _customFilter != null
            ? NoResultsText
            : EmptyText;
        if (string.IsNullOrEmpty(message))
            return;

        MacTextStyle emptyStyle = theme.Typography.GetStyle(
            MacTypographyRole.Callout,
            ApplyElementOpacity(theme.TertiaryLabelColor),
            MacTextAlignment.Center) with
        {
            FontSize = 13f,
            Weight = MacFontWeight.Medium,
            VerticalAlignment = MacVerticalAlignment.Center
        };

        canvas.DrawText(message, bodyRect, emptyStyle);
    }

    private static void DrawSortChevron(IMacCanvas canvas, float centerX, float centerY, bool ascending, MacColor color)
    {
        const float halfW = 3.5f;
        const float halfH = 2.25f;
        var path = new MacVectorPath();

        if (ascending)
        {
            // Crisp upward triangle ▲
            path.MoveTo(centerX, centerY - halfH);
            path.LineTo(centerX + halfW, centerY + halfH);
            path.LineTo(centerX - halfW, centerY + halfH);
            path.Close();
        }
        else
        {
            // Crisp downward triangle ▼
            path.MoveTo(centerX - halfW, centerY - halfH);
            path.LineTo(centerX + halfW, centerY - halfH);
            path.LineTo(centerX, centerY + halfH);
            path.Close();
        }

        canvas.DrawPath(path, new MacSolidBrush(color));
    }

    private void HandleEditingKeyDown(MacKeyEventArgs e)
    {
        bool primary = MacInputHelpers.HasPrimaryShortcutModifier(e.Modifiers);
        bool shift = MacInputHelpers.HasShiftModifier(e.Modifiers);

        if (primary)
        {
            switch (e.Key)
            {
                case MacKey.A:
                    _editSelection = MacTextSelection.SelectAll(_editingText);
                    _editCaretIndex = _editingText.Length;
                    ResetCaretBlink();
                    InvalidateVisual();
                    e.Handled = true;
                    return;

                case MacKey.C:
                    if (!_editSelection.IsEmpty)
                        ResolveClipboard().SetText(_editSelection.GetSelectedText(_editingText));
                    e.Handled = true;
                    return;

                case MacKey.X:
                    if (!_editSelection.IsEmpty)
                    {
                        ResolveClipboard().SetText(_editSelection.GetSelectedText(_editingText));
                        ApplyEditReplacement(_editSelection.ReplaceSelection(_editingText, string.Empty, out int cutCaret), cutCaret);
                    }
                    e.Handled = true;
                    return;

                case MacKey.V:
                    string? clip = ResolveClipboard().GetText();
                    if (!string.IsNullOrEmpty(clip))
                    {
                        string sanitized = MacInputHelpers.SanitizeSingleLineText(clip);
                        if (sanitized.Length > 0)
                            InsertEditText(sanitized);
                    }
                    e.Handled = true;
                    return;
            }
        }

        switch (e.Key)
        {
            case MacKey.Enter:
                CommitEdit();
                e.Handled = true;
                break;

            case MacKey.Escape:
                CancelEdit();
                e.Handled = true;
                break;

            case MacKey.Tab:
                int currentRow = _editingRowIndex;
                string currentColKey = _editingColumnKey ?? string.Empty;
                CommitEdit();
                AdvanceInlineEditCell(currentRow, currentColKey, reverse: shift);
                e.Handled = true;
                break;

            case MacKey.Backspace:
                if (!_editSelection.IsEmpty)
                {
                    ApplyEditReplacement(_editSelection.ReplaceSelection(_editingText, string.Empty, out int newCaret), newCaret);
                }
                else if (_editCaretIndex > 0 && _editingText.Length > 0)
                {
                    int removeAt = MacInputHelpers.StepPreviousCodePoint(_editingText, _editCaretIndex);
                    int removeLen = _editCaretIndex - removeAt;
                    if (removeLen > 0)
                        ApplyEditReplacement(_editingText.Remove(removeAt, removeLen), removeAt);
                }
                e.Handled = true;
                break;

            case MacKey.Delete:
                if (!_editSelection.IsEmpty)
                {
                    ApplyEditReplacement(_editSelection.ReplaceSelection(_editingText, string.Empty, out int newCaret), newCaret);
                }
                else if (_editCaretIndex < _editingText.Length)
                {
                    int nextIndex = MacInputHelpers.StepNextCodePoint(_editingText, _editCaretIndex);
                    int removeLen = nextIndex - _editCaretIndex;
                    if (removeLen > 0)
                        ApplyEditReplacement(_editingText.Remove(_editCaretIndex, removeLen), _editCaretIndex);
                }
                e.Handled = true;
                break;

            case MacKey.Left:
                if (shift)
                {
                    _editSelection = _editSelection.ExtendTo(MacInputHelpers.StepPreviousCodePoint(_editingText, _editSelection.Caret));
                    _editCaretIndex = _editSelection.Caret;
                }
                else if (!_editSelection.IsEmpty)
                {
                    _editSelection = _editSelection.CollapseToStart();
                    _editCaretIndex = _editSelection.Caret;
                }
                else
                {
                    _editCaretIndex = MacInputHelpers.StepPreviousCodePoint(_editingText, _editCaretIndex);
                    _editSelection = MacTextSelection.CaretAt(_editCaretIndex);
                }
                ResetCaretBlink();
                InvalidateVisual();
                e.Handled = true;
                break;

            case MacKey.Right:
                if (shift)
                {
                    _editSelection = _editSelection.ExtendTo(MacInputHelpers.StepNextCodePoint(_editingText, _editSelection.Caret));
                    _editCaretIndex = _editSelection.Caret;
                }
                else if (!_editSelection.IsEmpty)
                {
                    _editSelection = _editSelection.CollapseToEnd();
                    _editCaretIndex = _editSelection.Caret;
                }
                else
                {
                    _editCaretIndex = MacInputHelpers.StepNextCodePoint(_editingText, _editCaretIndex);
                    _editSelection = MacTextSelection.CaretAt(_editCaretIndex);
                }
                ResetCaretBlink();
                InvalidateVisual();
                e.Handled = true;
                break;

            case MacKey.Home:
                if (shift)
                {
                    _editSelection = _editSelection.ExtendTo(0);
                    _editCaretIndex = 0;
                }
                else
                {
                    _editCaretIndex = 0;
                    _editSelection = MacTextSelection.CaretAt(0);
                }
                ResetCaretBlink();
                InvalidateVisual();
                e.Handled = true;
                break;

            case MacKey.End:
                if (shift)
                {
                    _editSelection = _editSelection.ExtendTo(_editingText.Length);
                    _editCaretIndex = _editingText.Length;
                }
                else
                {
                    _editCaretIndex = _editingText.Length;
                    _editSelection = MacTextSelection.CaretAt(_editingText.Length);
                }
                ResetCaretBlink();
                InvalidateVisual();
                e.Handled = true;
                break;
        }
    }

    private void InsertEditText(string text)
    {
        if (string.IsNullOrEmpty(text))
            return;

        string next = _editSelection.ReplaceSelection(_editingText, text, out int newCaret);
        ApplyEditReplacement(next, newCaret);
    }

    private void ApplyEditReplacement(string nextText, int newCaret)
    {
        _editingText = nextText;
        _editCaretIndex = MathHelper.Clamp(newCaret, 0, _editingText.Length);
        _editSelection = MacTextSelection.CaretAt(_editCaretIndex);
        if (_editingText.Length == 0)
            _editScrollShift = 0f;
        ResetCaretBlink();
        InvalidateVisual();
    }

    private void AdvanceInlineEditCell(int rowIndex, string currentColKey, bool reverse)
    {
        if (_viewItems.Count == 0 || _columns.Count == 0)
            return;

        int currentColIdx = FindColumnIndex(currentColKey);
        if (currentColIdx < 0)
            return;

        int step = reverse ? -1 : 1;
        int r = rowIndex;
        int c = currentColIdx + step;

        while (r >= 0 && r < _viewItems.Count)
        {
            while (c >= 0 && c < _columns.Count)
            {
                if (_columns[c].IsEditable)
                {
                    BeginEdit(r, _columns[c].Key);
                    return;
                }
                c += step;
            }

            r += step;
            c = reverse ? _columns.Count - 1 : 0;
        }
    }

    private bool TryBeginEditPrimarySelectedRow()
    {
        int rowIndex = _selection.PrimaryIndex;
        if (rowIndex < 0 || rowIndex >= _viewItems.Count)
            return false;

        for (int c = 0; c < _columns.Count; c++)
        {
            if (_columns[c].IsEditable)
            {
                BeginEdit(rowIndex, _columns[c].Key);
                return true;
            }
        }

        return false;
    }

    private void NavigateSelection(int targetIndex, bool extendRange)
    {
        if (_viewItems.Count == 0)
            return;

        int clamped = MathHelper.Clamp(targetIndex, 0, _viewItems.Count - 1);
        if (extendRange)
        {
            int anchor = _selection.AnchorIndex >= 0
                ? _selection.AnchorIndex
                : (_selection.PrimaryIndex >= 0 ? _selection.PrimaryIndex : clamped);
            _selection.SelectRange(anchor, clamped);
        }
        else
        {
            _selection.Select(clamped);
        }

        ScrollToRow(clamped);
    }

    private void RebuildView()
    {
        _viewItems.Clear();
        if (_viewItems.Capacity < _items.Count)
            _viewItems.Capacity = _items.Count;

        bool hasTextFilter = !string.IsNullOrWhiteSpace(_filterText);
        bool hasCustomFilter = _customFilter != null;

        if (!hasTextFilter && !hasCustomFilter)
        {
            _viewItems.AddRange(_items);
        }
        else
        {
            string query = hasTextFilter ? _filterText!.Trim() : string.Empty;
            for (int i = 0; i < _items.Count; i++)
            {
                object item = _items[i];
                if (hasCustomFilter && !_customFilter!(item))
                    continue;
                if (hasTextFilter && !MatchesTextFilter(item, query))
                    continue;
                _viewItems.Add(item);
            }
        }

        if (_sortDirection != MacSortDirection.None && !string.IsNullOrEmpty(_sortColumnKey) && _viewItems.Count > 1)
        {
            MacDataGridColumn? sortCol = FindColumn(_sortColumnKey!);
            if (sortCol != null)
            {
                SortViewItems(sortCol, _sortDirection == MacSortDirection.Descending);
            }
        }

        _summaryDirty = true;
        _selection.ClampToCount(_viewItems.Count);
        if (_hoveredRowIndex >= _viewItems.Count)
            _hoveredRowIndex = -1;

        ClampScrollOffsets();
        SyncScrollBarLayout();
        InvalidateMeasure();
        InvalidateVisual();
    }

    private bool PassesFilters(object item)
    {
        if (_customFilter != null && !_customFilter(item))
            return false;

        if (!string.IsNullOrWhiteSpace(_filterText))
            return MatchesTextFilter(item, _filterText!.Trim());

        return true;
    }

    private bool MatchesTextFilter(object item, string query)
    {
        int colCount = _columns.Count;
        if (colCount > 0)
        {
            for (int c = 0; c < colCount; c++)
            {
                string text = GetCellText(item, _columns[c]);
                if (text.Length > 0 && text.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0)
                    return true;
            }
            return false;
        }

        if (item is MacDataGridRow row)
        {
            foreach (KeyValuePair<string, object?> pair in row.Cells)
            {
                string? text = pair.Value?.ToString();
                if (!string.IsNullOrEmpty(text) && text!.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0)
                    return true;
            }
            return false;
        }

        string? fallback = item.ToString();
        return !string.IsNullOrEmpty(fallback) && fallback!.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0;
    }

    private void SortViewItems(MacDataGridColumn column, bool descending)
    {
        int count = _viewItems.Count;
        var entries = new SortEntry[count];
        for (int i = 0; i < count; i++)
        {
            object item = _viewItems[i];
            entries[i] = new SortEntry(item, GetCellSortValue(item, column), i);
        }

        Array.Sort(entries, new SortEntryComparer(descending));

        for (int i = 0; i < count; i++)
        {
            _viewItems[i] = entries[i].Item;
        }
    }

    private static string GetCellText(object item, MacDataGridColumn column)
    {
        if (column.ValueSelector != null)
            return column.ValueSelector(item) ?? string.Empty;

        if (item is MacDataGridRow row)
            return row.GetText(column.Key);

        if (item is IReadOnlyDictionary<string, object?> roDict)
            return roDict.TryGetValue(column.Key, out object? v) && v != null ? v.ToString() ?? string.Empty : string.Empty;

        if (item is IDictionary<string, object?> dict)
            return dict.TryGetValue(column.Key, out object? v) && v != null ? v.ToString() ?? string.Empty : string.Empty;

        if (!string.IsNullOrEmpty(column.Key) && TryGetReflectionPropertyValue(item, column.Key, out object? val))
            return val is string s ? s : val?.ToString() ?? string.Empty;

        return string.Empty;
    }

    private static object? GetCellSortValue(object item, MacDataGridColumn column)
    {
        if (column.ValueSelector != null)
            return column.ValueSelector(item);

        if (item is MacDataGridRow row)
            return row.TryGetValue(column.Key, out object? raw) ? raw : null;

        if (item is IReadOnlyDictionary<string, object?> roDict)
            return roDict.TryGetValue(column.Key, out object? v) ? v : null;

        if (item is IDictionary<string, object?> dict)
            return dict.TryGetValue(column.Key, out object? v) ? v : null;

        if (!string.IsNullOrEmpty(column.Key) && TryGetReflectionPropertyValue(item, column.Key, out object? val))
            return val;

        return null;
    }

    private static void ApplyCellValue(object item, MacDataGridColumn column, string newText)
    {
        if (column.ValueSetter != null)
        {
            column.ValueSetter(item, newText);
            return;
        }

        if (item is MacDataGridRow row)
        {
            row[column.Key] = newText;
            return;
        }

        if (item is IDictionary<string, object?> dict)
        {
            dict[column.Key] = newText;
            return;
        }

        if (!string.IsNullOrEmpty(column.Key))
        {
            TrySetReflectionPropertyValue(item, column.Key, newText);
        }
    }

    private static bool TryGetReflectionProperty(Type type, string propertyName, out PropertyInfo? property)
    {
        if (type == null || string.IsNullOrEmpty(propertyName))
        {
            property = null;
            return false;
        }

        try
        {
            var key = new PropertyCacheKey(type, propertyName);
            property = PropertyCache.GetOrAdd(key, ResolvePropertyDelegate);
            return property != null;
        }
        catch
        {
            property = null;
            return false;
        }
    }

    private static bool TryGetReflectionPropertyValue(object item, string propertyName, out object? value)
    {
        if (TryGetReflectionProperty(item.GetType(), propertyName, out PropertyInfo? prop) &&
            prop != null &&
            prop.CanRead)
        {
            try
            {
                value = prop.GetValue(item, null);
                return true;
            }
            catch
            {
                // Gracefully degrade without throwing when property getters are trimmed or unavailable under NativeAOT.
            }
        }

        value = null;
        return false;
    }

    private static void TrySetReflectionPropertyValue(object item, string propertyName, string newText)
    {
        if (!TryGetReflectionProperty(item.GetType(), propertyName, out PropertyInfo? prop) ||
            prop == null ||
            !prop.CanWrite)
        {
            return;
        }

        try
        {
            if (prop.PropertyType == typeof(string) || prop.PropertyType == typeof(object))
            {
                prop.SetValue(item, newText, null);
                return;
            }

            Type targetType = Nullable.GetUnderlyingType(prop.PropertyType) ?? prop.PropertyType;
            object? converted = string.IsNullOrEmpty(newText) && targetType != prop.PropertyType
                ? null
                : Convert.ChangeType(newText, targetType, CultureInfo.InvariantCulture);
            prop.SetValue(item, converted, null);
        }
        catch
        {
            // Gracefully ignore incompatible automatic conversion or trimmed/unavailable reflection setters under NativeAOT.
        }
    }

#if NET8_0_OR_GREATER
    [UnconditionalSuppressMessage(
        "Trimming",
        "IL2075:'this' argument does not satisfy 'DynamicallyAccessedMemberTypes.PublicProperties' in call to 'System.Type.GetProperty(String, BindingFlags)'",
        Justification = "Reflection fallback only runs for untyped POCO rows when MacDataGridColumn.ValueSelector/ValueSetter delegates, MacDataGridRow, or IDictionary rows are not supplied. NativeAOT callers should provide ValueSelector/ValueSetter or MacDataGridRow for reflection-free binding.")]
#endif
    private static PropertyInfo? ResolvePropertyCore(PropertyCacheKey key)
    {
        try
        {
            PropertyInfo? prop;
            try
            {
                prop = key.OwnerType.GetProperty(key.PropertyName, BindingFlags.Public | BindingFlags.Instance);
            }
            catch (AmbiguousMatchException)
            {
                prop = key.OwnerType.GetProperty(
                    key.PropertyName,
                    BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly);
            }

            return prop != null && prop.GetIndexParameters().Length == 0 ? prop : null;
        }
        catch
        {
            // Gracefully degrade under NativeAOT/trimmed builds when reflection metadata is unavailable.
            return null;
        }
    }

    private MacDataGridColumn? FindColumn(string key)
    {
        int index = FindColumnIndex(key);
        return index >= 0 ? _columns[index] : null;
    }

    private int FindColumnIndex(string key)
    {
        if (string.IsNullOrEmpty(key))
            return -1;

        for (int i = 0; i < _columns.Count; i++)
        {
            if (string.Equals(_columns[i].Key, key, StringComparison.Ordinal))
                return i;
        }

        return -1;
    }

    private MacRect GetHeaderRect()
    {
        if (Bounds.IsEmpty)
            return MacRect.Empty;
        float h = Math.Min(_headerHeight, Bounds.Height);
        return new MacRect(Bounds.X, Bounds.Y, Bounds.Width, Math.Max(0f, h));
    }

    private MacRect GetSummaryRect()
    {
        if (!_showSummaryRow || Bounds.IsEmpty)
            return MacRect.Empty;
        float available = Math.Max(0f, Bounds.Height - _headerHeight);
        float h = Math.Min(_summaryHeight, available);
        return new MacRect(Bounds.X, Bounds.Bottom - h, Bounds.Width, Math.Max(0f, h));
    }

    private MacRect GetBodyViewportRect()
    {
        if (Bounds.IsEmpty)
            return MacRect.Empty;
        float top = Bounds.Y + _headerHeight;
        float bottom = Bounds.Bottom - (_showSummaryRow ? _summaryHeight : 0f);
        return new MacRect(Bounds.X, top, Bounds.Width, Math.Max(0f, bottom - top));
    }

    private MacRect ComputeCellRect(int rowIndex, int colIndex)
    {
        MacRect bodyRect = GetBodyViewportRect();
        float x = bodyRect.X - _scrollOffsetX;
        for (int c = 0; c < colIndex; c++)
            x += _columns[c].ResolveWidth();

        float y = (float)(bodyRect.Y + (rowIndex * (double)_rowHeight - _scrollOffsetY));
        return new MacRect(x, y, _columns[colIndex].ResolveWidth(), _rowHeight);
    }

    private static MacRect GetInlineEditorTextRect(MacRect cellRect)
    {
        MacRect box = cellRect.Deflate(new MacThickness(3f, 2f));
        return new MacRect(box.X + 7f, box.Y, Math.Max(0f, box.Width - 14f), box.Height);
    }

    private float ComputeTotalColumnsWidth()
    {
        float total = 0f;
        for (int i = 0; i < _columns.Count; i++)
            total += _columns[i].ResolveWidth();
        return total;
    }

    private int HitTestRow(MacPoint point)
    {
        MacRect bodyRect = GetBodyViewportRect();
        if (bodyRect.IsEmpty || !bodyRect.Contains(point))
            return -1;

        float contentY = (point.Y - bodyRect.Y) + _scrollOffsetY;
        return MacVirtualizingViewport.ComputeIndexAtOffset(_viewItems.Count, _rowHeight, contentY);
    }

    private int HitTestBodyColumn(float x)
    {
        float colX = Bounds.X - _scrollOffsetX;
        for (int c = 0; c < _columns.Count; c++)
        {
            float w = _columns[c].ResolveWidth();
            if (x >= colX && x < colX + w)
                return c;
            colX += w;
        }
        return -1;
    }

    private int HitTestHeaderColumn(MacPoint point)
    {
        if (!GetHeaderRect().Contains(point))
            return -1;
        return HitTestBodyColumn(point.X);
    }

    private int HitTestResizeHandle(MacPoint point)
    {
        if (!GetHeaderRect().Contains(point))
            return -1;

        float colX = Bounds.X - _scrollOffsetX;
        for (int c = 0; c < _columns.Count; c++)
        {
            float colRight = colX + _columns[c].ResolveWidth();
            if (_columns[c].IsResizable && Math.Abs(point.X - colRight) <= ResizeHandleHalfWidth)
                return c;
            colX = colRight;
        }

        return -1;
    }

    private void ClearHoverState()
    {
        bool changed = _hoveredRowIndex != -1 || _hoveredHeaderColumnIndex != -1 || _hoveredResizeColumnIndex != -1;
        _hoveredRowIndex = -1;
        _hoveredHeaderColumnIndex = -1;
        _hoveredResizeColumnIndex = -1;
        Cursor = MacCursorType.Arrow;
        if (changed)
            InvalidateVisual();
    }

    private void ClampScrollOffsets()
    {
        if (Bounds.IsEmpty)
            return;

        _scrollOffsetY = MathHelper.Clamp(_scrollOffsetY, 0f, MaxScrollOffsetY);
        _scrollOffsetX = MathHelper.Clamp(_scrollOffsetX, 0f, MaxScrollOffsetX);
    }

    private void SyncScrollBarLayout()
    {
        MacRect body = GetBodyViewportRect();
        float viewportH = body.Height;
        float extentH = (float)(_viewItems.Count * (double)_rowHeight);

        _scrollBar.ViewportSize = viewportH;
        _scrollBar.ExtentSize = extentH;
        _scrollBar.Offset = _scrollOffsetY;
        _scrollBar.IsVisible = _scrollBar.CanScroll && viewportH > 16f;

        if (!body.IsEmpty)
        {
            var barRect = new MacRect(
                body.Right - 11f,
                body.Top + 3f,
                10f,
                Math.Max(0f, body.Height - 6f));
            if (_scrollBar.IsVisible && _scrollBar.IsMeasureDirty)
                _scrollBar.Measure(barRect.Size);
            _scrollBar.Arrange(barRect);
        }
    }

    private void EnsureColumnWidthScratch(int count)
    {
        if (_columnWidthsScratch.Length < count)
        {
            _columnWidthsScratch = new float[Math.Max(count, 8)];
        }
    }

    private void EnsureSummaryCache()
    {
        int colCount = _columns.Count;
        if (!_summaryDirty && _summaryCache.Length == colCount)
            return;

        if (_summaryCache.Length != colCount)
            _summaryCache = colCount == 0 ? Array.Empty<string>() : new string[colCount];

        for (int c = 0; c < colCount; c++)
        {
            Func<IReadOnlyList<object>, string>? selector = _columns[c].SummarySelector;
            _summaryCache[c] = selector != null ? selector(_viewItems) ?? string.Empty : string.Empty;
        }

        _summaryDirty = false;
    }

    private static MacTextStyle BuildCellTextStyle(
        MacTheme theme,
        MacColor color,
        MacTextAlignment alignment,
        bool isSelected)
    {
        return theme.Typography.GetStyle(MacTypographyRole.Body, color, alignment) with
        {
            FontSize = 13f,
            Weight = isSelected ? MacFontWeight.Medium : MacFontWeight.Regular,
            VerticalAlignment = MacVerticalAlignment.Center,
            Trimming = MacTextTrimming.CharacterEllipsis
        };
    }

    private static MacTextStyle SelectCellStyle(
        MacTextAlignment alignment,
        bool isSelected,
        MacTextStyle normalStart,
        MacTextStyle normalCenter,
        MacTextStyle normalEnd,
        MacTextStyle selectedStart,
        MacTextStyle selectedCenter,
        MacTextStyle selectedEnd)
    {
        if (isSelected)
        {
            return alignment switch
            {
                MacTextAlignment.Center => selectedCenter,
                MacTextAlignment.End => selectedEnd,
                _ => selectedStart
            };
        }

        return alignment switch
        {
            MacTextAlignment.Center => normalCenter,
            MacTextAlignment.End => normalEnd,
            _ => normalStart
        };
    }

    private IMacClipboard ResolveClipboard() =>
        MacInputHelpers.ResolveClipboard(this, _fallbackClipboard);

    private void ResetCaretBlink()
    {
        _caretTimer = 0d;
        _caretVisible = true;
    }

    private void OnSelectionModelChanged()
    {
        InvalidateVisual();
        SelectionChanged?.Invoke();
    }

    private void OnScrollBarOffsetChanged(float newOffset)
    {
        float clamped = MathHelper.Clamp(newOffset, 0f, MaxScrollOffsetY);
        if (MathHelper.Approximately(_scrollOffsetY, clamped))
            return;

        _scrollOffsetY = clamped;
        InvalidateVisual();
    }

    private void OnColumnChanged()
    {
        _summaryDirty = true;
        ClampScrollOffsets();
        InvalidateVisual();
    }

    private static float SanitizePositive(float value, float min, float fallback)
    {
        if (float.IsNaN(value) || float.IsInfinity(value))
            return fallback;
        return Math.Max(min, value);
    }

    private readonly struct PropertyCacheKey : IEquatable<PropertyCacheKey>
    {
        public Type OwnerType { get; }
        public string PropertyName { get; }

        public PropertyCacheKey(Type ownerType, string propertyName)
        {
            OwnerType = ownerType;
            PropertyName = propertyName;
        }

        public bool Equals(PropertyCacheKey other) =>
            OwnerType == other.OwnerType &&
            string.Equals(PropertyName, other.PropertyName, StringComparison.Ordinal);

        public override bool Equals(object? obj) =>
            obj is PropertyCacheKey other && Equals(other);

        public override int GetHashCode()
        {
            unchecked
            {
                return ((OwnerType != null ? OwnerType.GetHashCode() : 0) * 397) ^
                       StringComparer.Ordinal.GetHashCode(PropertyName ?? string.Empty);
            }
        }
    }

    private readonly struct SortEntry
    {
        public readonly object Item;
        public readonly object? SortKey;
        public readonly int OriginalIndex;

        public SortEntry(object item, object? sortKey, int originalIndex)
        {
            Item = item;
            SortKey = sortKey;
            OriginalIndex = originalIndex;
        }
    }

    private sealed class SortEntryComparer : IComparer<SortEntry>
    {
        private readonly bool _descending;

        public SortEntryComparer(bool descending)
        {
            _descending = descending;
        }

        public int Compare(SortEntry x, SortEntry y)
        {
            int cmp = CompareValues(x.SortKey, y.SortKey);
            if (cmp != 0)
                return _descending ? -cmp : cmp;

            // Stable tie-breaker preserves original order
            return x.OriginalIndex.CompareTo(y.OriginalIndex);
        }

        private static int CompareValues(object? a, object? b)
        {
            if (ReferenceEquals(a, b))
                return 0;
            if (a == null)
                return -1;
            if (b == null)
                return 1;

            if (TryGetNumericValue(a, out double da) && TryGetNumericValue(b, out double db))
            {
                return da.CompareTo(db);
            }

            if (a.GetType() == b.GetType() && a is IComparable comparable && !(a is string))
            {
                return comparable.CompareTo(b);
            }

            string sa = a is string strA ? strA : a.ToString() ?? string.Empty;
            string sb = b is string strB ? strB : b.ToString() ?? string.Empty;

            if (TryParseNumberString(sa, out double numA) && TryParseNumberString(sb, out double numB))
            {
                return numA.CompareTo(numB);
            }

            int textCmp = StringComparer.OrdinalIgnoreCase.Compare(sa, sb);
            return textCmp != 0 ? textCmp : StringComparer.Ordinal.Compare(sa, sb);
        }

        private static bool TryGetNumericValue(object value, out double number)
        {
            switch (value)
            {
                case int i: number = i; return true;
                case long l: number = l; return true;
                case double d when !double.IsNaN(d) && !double.IsInfinity(d): number = d; return true;
                case float f when !float.IsNaN(f) && !float.IsInfinity(f): number = f; return true;
                case decimal m: number = (double)m; return true;
                case short s: number = s; return true;
                case byte b: number = b; return true;
                case uint ui: number = ui; return true;
                case ulong ul: number = ul; return true;
                case ushort us: number = us; return true;
                case sbyte sb: number = sb; return true;
                default:
                    number = 0d;
                    return false;
            }
        }

        private static bool TryParseNumberString(string text, out double number)
        {
            number = 0d;
            if (string.IsNullOrWhiteSpace(text))
                return false;

            if (double.TryParse(
                    text,
                    NumberStyles.Float | NumberStyles.AllowThousands,
                    CultureInfo.InvariantCulture,
                    out double parsed) &&
                !double.IsNaN(parsed) &&
                !double.IsInfinity(parsed))
            {
                number = parsed;
                return true;
            }

            return false;
        }
    }
}
