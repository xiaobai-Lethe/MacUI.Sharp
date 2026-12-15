using System.Collections.Concurrent;
#if NET8_0_OR_GREATER
using System.Diagnostics.CodeAnalysis;
#endif
using System.Globalization;
using System.Reflection;
using System.Runtime.CompilerServices;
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
/// column headers with multi-column sort indicators, drag-reorder, visibility menu, Star/Auto/Fill sizing,
/// left/right frozen columns, per-column filtering, checkbox cells, TSV/CSV export, draggable horizontal
/// scrollbar, inline cell editing with IME composition, optional pinned summary footer, and an overlay
/// <see cref="MacScrollBar"/>.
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
    private const float SortBadgeReserveWidth = 16f;
    private const float FilterIconReserveWidth = 16f;
    private const float ColumnDragThreshold = 6f;
    private const float FreezeShadowWidth = 8f;
    private const float HorizontalScrollBarHitHeight = 12f;
    private const int DefaultOverscanRows = 2;
    private const int MaxAutoSizeSampleRows = 64;

    private static readonly char[] CsvQuoteChars = { ',', '"', '\r', '\n' };
    private static readonly ConcurrentDictionary<PropertyCacheKey, PropertyInfo?> PropertyCache = new();
    private static readonly Func<PropertyCacheKey, PropertyInfo?> ResolvePropertyDelegate = ResolvePropertyCore;

    private readonly List<MacDataGridColumn> _columns = new();
    private readonly List<MacDataGridColumn> _visibleColumns = new();
    private readonly List<int> _visibleColumnDeclIndices = new();
    private readonly List<MacDataGridSortDescriptor> _sortDescriptors = new();
    private readonly List<ColumnFilterSnapshot> _columnFilterSnapshots = new();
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
    private bool _allowColumnReorder = true;

    private float _scrollOffsetY;
    private float _scrollOffsetX;
    private string? _sortColumnKey;
    private MacSortDirection _sortDirection = MacSortDirection.None;
    private string? _filterText;
    private Func<object, bool>? _customFilter;
    private string? _emptyText;
    private string? _noResultsText;

    // Column band layout cache (Left frozen -> Scrollable center -> Right frozen)
    private int _leftFrozenCount;
    private int _scrollableCount;
    private int _rightFrozenCount;
    private float _leftFrozenWidth;
    private float _scrollableTotalWidth;
    private float _rightFrozenWidth;
    private float _totalVisibleColumnsWidth;
    private bool _visibleColumnsDirty = true;
    private bool _columnsLayoutDirty = true;
    private float _lastLayoutViewportWidth = -1f;
    private bool _suppressColumnChanged;
    private bool _suppressSelectionChanged;

    // Inline editing & IME composition state
    private int _editingRowIndex = -1;
    private string? _editingColumnKey;
    private string _editingText = string.Empty;
    private int _editCaretIndex;
    private MacTextSelection _editSelection = MacTextSelection.Empty;
    private float _editScrollShift;
    private double _caretTimer;
    private bool _caretVisible = true;
    private string _imeCompositionText = string.Empty;
    private int _imeCursorIndex;

    // Hover, column resize, header drag-reorder & horizontal scrollbar interaction state
    private int _hoveredRowIndex = -1;
    private int _hoveredHeaderColumnIndex = -1;
    private int _hoveredResizeColumnIndex = -1;
    private int _resizingColumnIndex = -1;
    private MacDataGridColumn? _resizingColumn;
    private bool _resizeInvertDelta;
    private float _resizeStartX;
    private float _resizeStartWidth;

    private MacDataGridColumn? _dragCandidateColumn;
    private int _dragCandidateVisibleIndex = -1;
    private float _dragStartX;
    private float _dragCurrentX;
    private MacKeyModifiers _dragPressModifiers;
    private bool _isDraggingColumn;
    private int _dragDropTargetVisibleIndex = -1;

    private bool _isDraggingHorizontalScrollBar;
    private bool _isHoveringHorizontalScrollBar;
    private float _hScrollDragStartX;
    private float _hScrollDragStartOffsetX;

    // Reusable zero-alloc per-frame scratch buffers & summary cache
    private float[] _columnWidthsScratch = Array.Empty<float>();
    private string[] _summaryCache = Array.Empty<string>();
    private bool _summaryDirty = true;
    private bool _suppressChildLayoutInvalidation;

    public event Action? SelectionChanged;
    public event Action<string, MacSortDirection>? SortChanged;
    public event Action<int, string, string>? CellEdited;
    public event Action<int, object>? RowDoubleClicked;

    /// <summary>
    /// Raised after a column is interactively dragged or programmatically moved to a new display position.
    /// Parameters are <c>(column, oldDisplayIndex, newDisplayIndex)</c>.
    /// </summary>
    public event Action<MacDataGridColumn, int, int>? ColumnReordered;

    /// <summary>
    /// Raised when a data row is right-clicked. Parameters are <c>(viewRowIndex, rowItem, pointerPosition)</c>.
    /// </summary>
    public event Action<int, object, MacPoint>? RowContextMenuRequested;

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
    /// Registered column definitions in declaration order.
    /// </summary>
    public IReadOnlyList<MacDataGridColumn> Columns => _columns;

    /// <summary>
    /// Active visible columns ordered by <see cref="MacDataGridFreezePosition.Left"/>, then
    /// <see cref="MacDataGridFreezePosition.None"/> (sorted by <see cref="MacDataGridColumn.DisplayIndex"/>
    /// and declaration order), then <see cref="MacDataGridFreezePosition.Right"/>.
    /// </summary>
    public IReadOnlyList<MacDataGridColumn> VisibleColumns
    {
        get
        {
            EnsureVisibleColumns();
            return _visibleColumns;
        }
    }

    /// <summary>
    /// Active multi-column sort descriptors ordered by ascending <see cref="MacDataGridSortDescriptor.OrderIndex"/>.
    /// </summary>
    public IReadOnlyList<MacDataGridSortDescriptor> SortDescriptors => _sortDescriptors;

    /// <summary>
    /// Enables interactive column header drag-reordering (default <see langword="true"/>).
    /// </summary>
    public bool AllowColumnReorder
    {
        get => _allowColumnReorder;
        set
        {
            if (_allowColumnReorder == value)
                return;
            _allowColumnReorder = value;
            if (!_allowColumnReorder)
                ResetColumnDragState();
        }
    }

    /// <summary>
    /// Optional context menu opened automatically when right-clicking a data row.
    /// </summary>
    public MacContextMenu? RowContextMenu { get; set; }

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
    /// Maximum horizontal scroll offset based on scrollable column extent and un-frozen center viewport width.
    /// </summary>
    public float MaxScrollOffsetX
    {
        get
        {
            float viewportW = Bounds.Width;
            if (viewportW <= 0f)
                return 0f;
            EnsureColumnLayout(viewportW);
            float centerViewportW = GetCenterViewportWidth(viewportW);
            return Math.Max(0f, _scrollableTotalWidth - centerViewportW);
        }
    }

    /// <summary>
    /// Key of the primary currently sorted column, or <see langword="null"/> when unsorted.
    /// </summary>
    public string? SortColumnKey
    {
        get => _sortColumnKey;
        set
        {
            if (string.IsNullOrEmpty(value))
            {
                if (_sortColumnKey == null && _sortDirection == MacSortDirection.None && _sortDescriptors.Count == 0)
                    return;
                string prevKey = _sortColumnKey ?? string.Empty;
                _sortDescriptors.Clear();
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
                _sortDescriptors.Clear();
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
            ClearImeCompositionState();
            _editCaretIndex = _editingText.Length;
            _editSelection = MacTextSelection.CaretAt(_editCaretIndex);
            ResetCaretBlink();
            InvalidateVisual();
        }
    }

    /// <summary>
    /// Current in-progress native IME pre-edit composition text inside the active inline cell editor.
    /// </summary>
    public string ImeCompositionText => _imeCompositionText;

    /// <summary>
    /// Returns <see langword="true"/> when an inline cell IME composition session is active.
    /// </summary>
    public bool IsImeComposing => IsEditing && _imeCompositionText.Length > 0;

    /// <summary>
    /// Returns <see langword="true"/> when an inline cell editor is active.
    /// </summary>
    public bool IsEditing => _editingRowIndex >= 0 && !string.IsNullOrEmpty(_editingColumnKey);

    public override bool SupportsInlineImeComposition => IsEnabled && IsEditing;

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
        _columnFilterSnapshots.Add(CaptureFilterSnapshot(column));
        _visibleColumnsDirty = true;
        _columnsLayoutDirty = true;
        _summaryDirty = true;

        bool matchesPendingSingleSort =
            _sortDescriptors.Count == 0 &&
            _sortDirection != MacSortDirection.None &&
            string.Equals(_sortColumnKey, column.Key, StringComparison.Ordinal) &&
            column.IsSortable;
        if (matchesPendingSingleSort)
        {
            _sortDescriptors.Add(new MacDataGridSortDescriptor(
                column,
                ascending: _sortDirection == MacSortDirection.Ascending,
                orderIndex: 0));
        }

        if (_items.Count > 0 &&
            (!string.IsNullOrWhiteSpace(_filterText) ||
             IsColumnFiltered(column) ||
             matchesPendingSingleSort))
        {
            RebuildView();
        }
        else
        {
            if (!Bounds.IsEmpty)
                EnsureColumnLayout(Bounds.Width);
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
        ResetColumnDragState();
        _resizingColumn = null;
        _resizingColumnIndex = -1;

        for (int i = 0; i < _columns.Count; i++)
        {
            _columns[i].Changed -= OnColumnChanged;
        }

        _columns.Clear();
        _visibleColumns.Clear();
        _visibleColumnDeclIndices.Clear();
        _columnFilterSnapshots.Clear();
        _sortDescriptors.Clear();
        _sortColumnKey = null;
        _sortDirection = MacSortDirection.None;
        _leftFrozenCount = 0;
        _scrollableCount = 0;
        _rightFrozenCount = 0;
        _leftFrozenWidth = 0f;
        _scrollableTotalWidth = 0f;
        _rightFrozenWidth = 0f;
        _totalVisibleColumnsWidth = 0f;
        _visibleColumnsDirty = true;
        _columnsLayoutDirty = true;
        _summaryDirty = true;
        ClampScrollOffsets();
        InvalidateMeasure();
        InvalidateVisual();
    }

    /// <summary>
    /// Shows or hides <paramref name="column"/> and updates active column layout immediately.
    /// </summary>
    public void ToggleColumnVisibility(MacDataGridColumn column, bool visible)
    {
        if (column == null)
            throw new ArgumentNullException(nameof(column));

        if (!visible && IsEditing && string.Equals(_editingColumnKey, column.Key, StringComparison.Ordinal))
        {
            CancelEdit();
        }

        if (column.IsVisible == visible)
            return;

        column.IsVisible = visible;
    }

    /// <summary>
    /// Builds a macOS context menu listing all registered columns with checkmarks to show or hide each column.
    /// </summary>
    public MacContextMenu BuildColumnVisibilityMenu()
    {
        var menu = new MacContextMenu
        {
            LocalTheme = LocalTheme
        };

        for (int i = 0; i < _columns.Count; i++)
        {
            MacDataGridColumn column = _columns[i];
            string title = !string.IsNullOrEmpty(column.Header) ? column.Header : column.Key;
            menu.AddItem(
                title,
                onClick: () => ToggleColumnVisibility(column, !column.IsVisible),
                isChecked: column.IsVisible,
                id: "datagrid.column.visibility." + column.Key);
        }

        return menu;
    }

    /// <summary>
    /// Moves <paramref name="column"/> to <paramref name="newDisplayIndex"/> within its freeze group,
    /// normalizing <see cref="MacDataGridColumn.DisplayIndex"/> values and raising <see cref="ColumnReordered"/>.
    /// </summary>
    public void ReorderColumn(MacDataGridColumn column, int newDisplayIndex)
    {
        if (column == null)
            throw new ArgumentNullException(nameof(column));

        EnsureVisibleColumns();
        int currentVisIndex = _visibleColumns.IndexOf(column);
        if (currentVisIndex < 0)
            return;

        GetFreezeBandRange(column.FreezePosition, out int bandStart, out int bandCount);
        if (bandCount <= 1)
            return;

        int oldLocalIndex = currentVisIndex - bandStart;
        int targetLocalIndex = MathHelper.Clamp(newDisplayIndex, 0, bandCount - 1);
        if (targetLocalIndex == oldLocalIndex)
            return;

        CommitColumnBandReorder(column, bandStart, bandCount, oldLocalIndex, targetLocalIndex);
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

        _columnsLayoutDirty = true;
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
        _columnsLayoutDirty = true;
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
            if (_sortColumnKey != null || _sortDirection != MacSortDirection.None || _sortDescriptors.Count > 0)
            {
                string prevKey = _sortColumnKey ?? string.Empty;
                _sortDescriptors.Clear();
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
        else if (string.Equals(_sortColumnKey, columnKey, StringComparison.Ordinal) && _sortDescriptors.Count <= 1)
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
        _sortDescriptors.Clear();

        if (nextDirection == MacSortDirection.None)
        {
            _sortColumnKey = null;
            _sortDirection = MacSortDirection.None;
        }
        else
        {
            _sortColumnKey = columnKey;
            _sortDirection = nextDirection;
            if (column != null)
            {
                _sortDescriptors.Add(new MacDataGridSortDescriptor(
                    column,
                    ascending: nextDirection == MacSortDirection.Ascending,
                    orderIndex: 0));
            }
        }

        RebuildView();
        SortChanged?.Invoke(columnKey, nextDirection);
    }

    /// <summary>
    /// Applies single-column or Shift multi-column sorting for <paramref name="column"/>.
    /// When <paramref name="appendMultiSort"/> is <see langword="true"/>, appends <paramref name="column"/>
    /// to <see cref="SortDescriptors"/> or cycles its direction (<c>Ascending -&gt; Descending -&gt; Removed</c>).
    /// </summary>
    public void ApplyColumnSort(MacDataGridColumn column, bool appendMultiSort = false)
    {
        if (column == null)
            throw new ArgumentNullException(nameof(column));
        if (!column.IsSortable)
            return;

        CancelEdit();

        int existingIndex = FindSortDescriptorIndex(column);
        MacSortDirection reportedDirection;

        if (!appendMultiSort)
        {
            if (existingIndex == 0 && _sortDescriptors.Count == 1)
            {
                if (_sortDescriptors[0].Ascending)
                {
                    _sortDescriptors[0].Ascending = false;
                    reportedDirection = MacSortDirection.Descending;
                }
                else
                {
                    _sortDescriptors.Clear();
                    reportedDirection = MacSortDirection.None;
                }
            }
            else if (existingIndex == 0 && _sortDescriptors.Count > 1)
            {
                bool nextAsc = !_sortDescriptors[0].Ascending;
                _sortDescriptors.Clear();
                if (!nextAsc)
                {
                    _sortDescriptors.Add(new MacDataGridSortDescriptor(column, ascending: false, orderIndex: 0));
                    reportedDirection = MacSortDirection.Descending;
                }
                else
                {
                    reportedDirection = MacSortDirection.None;
                }
            }
            else
            {
                _sortDescriptors.Clear();
                _sortDescriptors.Add(new MacDataGridSortDescriptor(column, ascending: true, orderIndex: 0));
                reportedDirection = MacSortDirection.Ascending;
            }
        }
        else
        {
            if (existingIndex >= 0)
            {
                if (_sortDescriptors[existingIndex].Ascending)
                {
                    _sortDescriptors[existingIndex].Ascending = false;
                    reportedDirection = MacSortDirection.Descending;
                }
                else
                {
                    _sortDescriptors.RemoveAt(existingIndex);
                    reportedDirection = MacSortDirection.None;
                }
            }
            else
            {
                _sortDescriptors.Add(new MacDataGridSortDescriptor(column, ascending: true, orderIndex: _sortDescriptors.Count));
                reportedDirection = MacSortDirection.Ascending;
            }
        }

        SyncSortStateFromDescriptors();
        RebuildView();
        SortChanged?.Invoke(column.Key, reportedDirection);
    }

    /// <summary>
    /// Applies an ordered multi-column sort specification and refreshes <see cref="ViewItems"/>
    /// while preserving selected row identities.
    /// </summary>
    public void SortByColumns(IEnumerable<MacDataGridSortDescriptor> descriptors)
    {
        if (descriptors == null)
            throw new ArgumentNullException(nameof(descriptors));

        CancelEdit();

        string prevKey = _sortColumnKey ?? string.Empty;
        var incoming = new List<(MacDataGridSortDescriptor Descriptor, int Seq)>();
        int seq = 0;
        foreach (MacDataGridSortDescriptor descriptor in descriptors)
        {
            if (descriptor == null || !descriptor.Column.IsSortable)
                continue;
            incoming.Add((descriptor, seq++));
        }

        // Stable sort by caller-supplied OrderIndex (preserves argument order when OrderIndex ties).
        incoming.Sort((a, b) =>
        {
            int cmp = a.Descriptor.OrderIndex.CompareTo(b.Descriptor.OrderIndex);
            return cmp != 0 ? cmp : a.Seq.CompareTo(b.Seq);
        });

        _sortDescriptors.Clear();
        for (int i = 0; i < incoming.Count; i++)
        {
            MacDataGridSortDescriptor d = incoming[i].Descriptor;
            if (FindSortDescriptorIndex(d.Column) >= 0)
                continue;

            _sortDescriptors.Add(new MacDataGridSortDescriptor(d.Column, d.Ascending, _sortDescriptors.Count));
        }

        SyncSortStateFromDescriptors();
        RebuildView();

        if (_sortDescriptors.Count > 0)
            SortChanged?.Invoke(_sortDescriptors[0].Column.Key, _sortDescriptors[0].Direction);
        else if (prevKey.Length > 0)
            SortChanged?.Invoke(prevKey, MacSortDirection.None);
    }

    /// <summary>
    /// Applies an ordered multi-column sort specification from inline descriptors.
    /// </summary>
    public void SortByColumns(params MacDataGridSortDescriptor[] descriptors)
    {
        SortByColumns((IEnumerable<MacDataGridSortDescriptor>)(descriptors ?? Array.Empty<MacDataGridSortDescriptor>()));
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
    /// Sets or clears the per-column text filter on <paramref name="column"/> and refreshes <see cref="ViewItems"/>.
    /// </summary>
    public void SetColumnFilter(MacDataGridColumn column, string? filterText)
    {
        if (column == null)
            throw new ArgumentNullException(nameof(column));

        string? normalized = string.IsNullOrWhiteSpace(filterText) ? null : filterText;
        if (string.Equals(column.FilterText, normalized, StringComparison.Ordinal))
            return;

        _suppressColumnChanged = true;
        try
        {
            column.FilterText = normalized;
        }
        finally
        {
            _suppressColumnChanged = false;
        }

        SyncColumnFilterSnapshots();
        CancelEdit();
        RebuildView();
    }

    /// <summary>
    /// Clears all per-column text filters and predicates across registered columns and refreshes <see cref="ViewItems"/>.
    /// </summary>
    public void ClearColumnFilters()
    {
        bool anyChanged = false;
        _suppressColumnChanged = true;
        try
        {
            for (int i = 0; i < _columns.Count; i++)
            {
                MacDataGridColumn col = _columns[i];
                if (col.FilterText != null || col.FilterPredicate != null)
                {
                    col.FilterText = null;
                    col.FilterPredicate = null;
                    anyChanged = true;
                }
            }
        }
        finally
        {
            _suppressColumnChanged = false;
        }

        SyncColumnFilterSnapshots();
        if (!anyChanged)
            return;

        CancelEdit();
        RebuildView();
    }

    /// <summary>
    /// Formats the currently selected rows (in visible column order) as tab-separated values (TSV),
    /// copies the result to the active clipboard, and returns the generated string.
    /// </summary>
    public string CopySelectionAsTsv(bool includeHeaders = false)
    {
        EnsureVisibleColumns();
        if (_visibleColumns.Count == 0)
            return string.Empty;

        var sb = new StringBuilder();
        bool hasAnyLine = false;

        if (includeHeaders)
        {
            for (int c = 0; c < _visibleColumns.Count; c++)
            {
                if (c > 0)
                    sb.Append('\t');
                AppendSanitizedTsvField(sb, _visibleColumns[c].Header);
            }
            hasAnyLine = true;
        }

        if (_selection.HasSelection && _viewItems.Count > 0)
        {
            foreach (int rowIndex in _selection.SelectedIndices)
            {
                if (rowIndex < 0 || rowIndex >= _viewItems.Count)
                    continue;

                if (hasAnyLine)
                    sb.Append('\n');
                hasAnyLine = true;

                object item = _viewItems[rowIndex];
                for (int c = 0; c < _visibleColumns.Count; c++)
                {
                    if (c > 0)
                        sb.Append('\t');
                    AppendSanitizedTsvField(sb, GetCellText(item, _visibleColumns[c]));
                }
            }
        }

        string tsv = sb.ToString();
        if (tsv.Length > 0)
            ResolveClipboard().SetText(tsv);
        return tsv;
    }

    /// <summary>
    /// Formats the currently selected rows (in visible column order) as RFC 4180 CSV with proper quoting.
    /// </summary>
    public string ExportSelectionAsCsv(bool includeHeaders = true)
    {
        EnsureVisibleColumns();
        if (_visibleColumns.Count == 0)
            return string.Empty;

        var sb = new StringBuilder();
        bool hasAnyLine = false;

        if (includeHeaders)
        {
            for (int c = 0; c < _visibleColumns.Count; c++)
            {
                if (c > 0)
                    sb.Append(',');
                AppendCsvField(sb, _visibleColumns[c].Header);
            }
            hasAnyLine = true;
        }

        if (_selection.HasSelection && _viewItems.Count > 0)
        {
            foreach (int rowIndex in _selection.SelectedIndices)
            {
                if (rowIndex < 0 || rowIndex >= _viewItems.Count)
                    continue;

                if (hasAnyLine)
                    sb.Append('\n');
                hasAnyLine = true;

                object item = _viewItems[rowIndex];
                for (int c = 0; c < _visibleColumns.Count; c++)
                {
                    if (c > 0)
                        sb.Append(',');
                    AppendCsvField(sb, GetCellText(item, _visibleColumns[c]));
                }
            }
        }

        return sb.ToString();
    }

    /// <summary>
    /// Enters inline edit mode for the cell at <paramref name="rowIndex"/> and <paramref name="columnKey"/>,
    /// provided the row index is in range, the target column is visible, not a checkbox column,
    /// and has <see cref="MacDataGridColumn.IsEditable"/> enabled. Automatically scrolls both vertically
    /// and horizontally so the edited cell is in view.
    /// </summary>
    public void BeginEdit(int rowIndex, string columnKey)
    {
        if (!IsEnabled || rowIndex < 0 || rowIndex >= _viewItems.Count || string.IsNullOrEmpty(columnKey))
            return;

        MacDataGridColumn? column = FindColumn(columnKey);
        if (column == null || !column.IsEditable || !column.IsVisible || column.IsCheckBoxColumn)
            return;

        if (_editingRowIndex == rowIndex && string.Equals(_editingColumnKey, column.Key, StringComparison.Ordinal))
        {
            ScrollToRow(rowIndex);
            ScrollToColumn(column);
            ResetCaretBlink();
            InvalidateVisual();
            return;
        }

        ClearImeCompositionState();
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
        ScrollToColumn(column);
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

        ClearImeCompositionState();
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

        ClearImeCompositionState();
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
    /// Scrolls the horizontal viewport minimally so that <paramref name="column"/> is completely visible
    /// inside the un-frozen center viewport. Frozen columns require no scrolling.
    /// </summary>
    public void ScrollToColumn(MacDataGridColumn column)
    {
        if (column == null || !column.IsVisible || column.FreezePosition != MacDataGridFreezePosition.None)
            return;

        float viewportW = Bounds.Width;
        EnsureColumnLayout(viewportW);

        int visIdx = _visibleColumns.IndexOf(column);
        int scrollStart = _leftFrozenCount;
        int scrollEnd = _leftFrozenCount + _scrollableCount;
        if (visIdx < scrollStart || visIdx >= scrollEnd)
            return;

        float colContentLeft = 0f;
        for (int i = scrollStart; i < visIdx; i++)
            colContentLeft += _columnWidthsScratch[i];

        float colWidth = _columnWidthsScratch[visIdx];
        float colContentRight = colContentLeft + colWidth;
        float centerViewportW = viewportW > 0f ? GetCenterViewportWidth(viewportW) : 0f;

        if (centerViewportW <= 0f)
        {
            ScrollOffsetX = colContentLeft;
            return;
        }

        if (colContentLeft < _scrollOffsetX)
        {
            ScrollOffsetX = colContentLeft;
        }
        else if (colContentRight > _scrollOffsetX + centerViewportW)
        {
            float target = Math.Min(colContentLeft, Math.Max(0f, colContentRight - centerViewportW));
            ScrollOffsetX = target;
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
        _columnsLayoutDirty = true;

        bool hasSort = _sortDescriptors.Count > 0 ||
                       (_sortDirection != MacSortDirection.None && !string.IsNullOrEmpty(_sortColumnKey));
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

        // 1. Active draggable horizontal scrollbar thumb drag
        if (_isDraggingHorizontalScrollBar)
        {
            if (TryGetHorizontalScrollBarMetrics(out MacRect trackRect, out MacRect thumbRect, out float maxScrollX))
            {
                float scrollableTrack = Math.Max(1f, trackRect.Width - thumbRect.Width);
                float deltaX = e.Position.X - _hScrollDragStartX;
                ScrollOffsetX = _hScrollDragStartOffsetX + (deltaX / scrollableTrack) * maxScrollX;
            }
            Cursor = MacCursorType.Arrow;
            e.Handled = true;
            return;
        }

        // 2. Active column resize drag
        if (_resizingColumn != null)
        {
            float rawDelta = e.Position.X - _resizeStartX;
            float deltaX = _resizeInvertDelta ? -rawDelta : rawDelta;
            float nextWidth = _resizingColumn.ClampWidth(_resizeStartWidth + deltaX);

            _suppressColumnChanged = true;
            try
            {
                if (_resizingColumn.WidthMode != MacDataGridColumnWidthMode.Pixel)
                    _resizingColumn.WidthMode = MacDataGridColumnWidthMode.Pixel;
                _resizingColumn.Width = nextWidth;
            }
            finally
            {
                _suppressColumnChanged = false;
            }

            _columnsLayoutDirty = true;
            if (!Bounds.IsEmpty)
                EnsureColumnLayout(Bounds.Width);
            Cursor = MacCursorType.ResizeHorizontal;
            ClampScrollOffsets();
            InvalidateVisual();
            e.Handled = true;
            return;
        }

        // 3. Active column header drag-reorder candidate or live drag
        if (_dragCandidateColumn != null)
        {
            _dragCurrentX = e.Position.X;
            if (!_isDraggingColumn && Math.Abs(_dragCurrentX - _dragStartX) >= ColumnDragThreshold)
            {
                _isDraggingColumn = true;
            }

            if (_isDraggingColumn)
            {
                _dragDropTargetVisibleIndex = ComputeColumnDropTargetSlot(_dragCandidateColumn, _dragCurrentX);
                Cursor = MacCursorType.Grabbing;
                InvalidateVisual();
                e.Handled = true;
            }
            return;
        }

        EnsureColumnLayout(Bounds.Width);

        MacRect headerRect = GetHeaderRect();
        if (headerRect.Contains(e.Position))
        {
            int resizeIdx = HitTestResizeHandle(e.Position, out _);
            int headerIdx = resizeIdx >= 0 ? -1 : HitTestHeaderColumn(e.Position);
            bool visualChanged = _hoveredRowIndex != -1 ||
                                 _isHoveringHorizontalScrollBar ||
                                 _hoveredResizeColumnIndex != resizeIdx ||
                                 _hoveredHeaderColumnIndex != headerIdx;

            _hoveredRowIndex = -1;
            _isHoveringHorizontalScrollBar = false;
            _hoveredResizeColumnIndex = resizeIdx;
            _hoveredHeaderColumnIndex = headerIdx;

            if (resizeIdx >= 0)
            {
                Cursor = MacCursorType.ResizeHorizontal;
            }
            else if (headerIdx >= 0 && headerIdx < _visibleColumns.Count &&
                     (_visibleColumns[headerIdx].IsSortable || _allowColumnReorder))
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
            bool overHScroll = TryGetHorizontalScrollBarMetrics(out MacRect hTrack, out _, out _) &&
                               hTrack.Contains(e.Position);
            int rowIdx = overHScroll ? -1 : HitTestRow(e.Position);
            bool visualChanged = _hoveredRowIndex != rowIdx ||
                                 _isHoveringHorizontalScrollBar != overHScroll ||
                                 _hoveredHeaderColumnIndex != -1 ||
                                 _hoveredResizeColumnIndex != -1;

            _hoveredHeaderColumnIndex = -1;
            _hoveredResizeColumnIndex = -1;
            _isHoveringHorizontalScrollBar = overHScroll;
            _hoveredRowIndex = rowIdx;

            if (overHScroll)
            {
                Cursor = MacCursorType.Arrow;
            }
            else if (IsEditing && rowIdx == _editingRowIndex)
            {
                int visColIdx = HitTestVisibleColumn(e.Position.X);
                bool overEditCell = visColIdx >= 0 &&
                                    visColIdx < _visibleColumns.Count &&
                                    string.Equals(_visibleColumns[visColIdx].Key, _editingColumnKey, StringComparison.Ordinal);
                Cursor = overEditCell ? MacCursorType.IBeam : MacCursorType.Arrow;
            }
            else if (rowIdx >= 0 && rowIdx < _viewItems.Count)
            {
                int visColIdx = HitTestVisibleColumn(e.Position.X);
                bool overCheckBox = visColIdx >= 0 &&
                                    visColIdx < _visibleColumns.Count &&
                                    _visibleColumns[visColIdx].IsCheckBoxColumn;
                Cursor = overCheckBox ? MacCursorType.Hand : MacCursorType.Arrow;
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
        if (_resizingColumn != null || _dragCandidateColumn != null || _isDraggingHorizontalScrollBar)
            return;

        ClearHoverState();
    }

    public override void OnPointerPressed(MacPointerEventArgs e)
    {
        if (!IsEnabled)
            return;

        EnsureColumnLayout(Bounds.Width);

        // Right-click handling: header column visibility menu OR row context menu
        if (e.Button == MacPointerButton.Right)
        {
            MacRect rightHeaderRect = GetHeaderRect();
            if (rightHeaderRect.Contains(e.Position))
            {
                if (IsEditing)
                    CommitEdit();

                MacContextMenu menu = BuildColumnVisibilityMenu();
                menu.ShowFor(this, e.Position);
                e.Handled = true;
                return;
            }

            MacRect rightBodyRect = GetBodyViewportRect();
            if (rightBodyRect.Contains(e.Position))
            {
                if (IsEditing)
                    CommitEdit();

                int rowIndex = HitTestRow(e.Position);
                if (rowIndex >= 0 && rowIndex < _viewItems.Count)
                {
                    if (!_selection.IsSelected(rowIndex))
                        _selection.Select(rowIndex);

                    RowContextMenuRequested?.Invoke(rowIndex, _viewItems[rowIndex], e.Position);
                    RowContextMenu?.ShowFor(this, e.Position);
                    e.Handled = true;
                    return;
                }
            }

            return;
        }

        if (e.Button != MacPointerButton.Left)
            return;

        // 1. Header bar hit: column resize handle, drag-reorder, or sort toggle
        MacRect headerRect = GetHeaderRect();
        if (headerRect.Contains(e.Position))
        {
            if (IsEditing)
                CommitEdit();

            int resizeIdx = HitTestResizeHandle(e.Position, out bool invertDelta);
            if (resizeIdx >= 0 && resizeIdx < _visibleColumns.Count)
            {
                MacDataGridColumn resizeCol = _visibleColumns[resizeIdx];
                _resizingColumnIndex = resizeIdx;
                _resizingColumn = resizeCol;
                _resizeInvertDelta = invertDelta;
                _resizeStartX = e.Position.X;
                _resizeStartWidth = GetVisibleColumnWidth(resizeIdx);
                Cursor = MacCursorType.ResizeHorizontal;
                e.Handled = true;
                InvalidateVisual();
                return;
            }

            int headerColIdx = HitTestHeaderColumn(e.Position);
            if (headerColIdx >= 0 && headerColIdx < _visibleColumns.Count)
            {
                MacDataGridColumn col = _visibleColumns[headerColIdx];
                if (_allowColumnReorder)
                {
                    _dragCandidateColumn = col;
                    _dragCandidateVisibleIndex = headerColIdx;
                    _dragStartX = e.Position.X;
                    _dragCurrentX = e.Position.X;
                    _dragPressModifiers = e.Modifiers;
                    _isDraggingColumn = false;
                    _dragDropTargetVisibleIndex = -1;
                }
                else if (col.IsSortable)
                {
                    ApplyColumnSort(col, MacInputHelpers.HasShiftModifier(e.Modifiers));
                }

                e.Handled = true;
                return;
            }

            e.Handled = true;
            return;
        }

        // 2. Body viewport hit: horizontal scrollbar, inline cell edit caret, checkbox toggle, selection, or double-click
        MacRect bodyRect = GetBodyViewportRect();
        if (bodyRect.Contains(e.Position))
        {
            // Horizontal overlay scrollbar gets priority over body rows at the bottom strip
            if (TryGetHorizontalScrollBarMetrics(out MacRect hTrackRect, out MacRect hThumbRect, out float maxScrollX) &&
                hTrackRect.Contains(e.Position))
            {
                if (IsEditing)
                    CommitEdit();

                if (!hThumbRect.Contains(e.Position))
                {
                    float scrollableTrack = Math.Max(1f, hTrackRect.Width - hThumbRect.Width);
                    float clickRatio = MathHelper.Clamp((e.Position.X - hTrackRect.Left - hThumbRect.Width * 0.5f) / scrollableTrack, 0f, 1f);
                    ScrollOffsetX = clickRatio * maxScrollX;
                }

                _isDraggingHorizontalScrollBar = true;
                _isHoveringHorizontalScrollBar = true;
                _hScrollDragStartX = e.Position.X;
                _hScrollDragStartOffsetX = _scrollOffsetX;
                InvalidateVisual();
                e.Handled = true;
                return;
            }

            int rowIndex = HitTestRow(e.Position);
            int visColIndex = HitTestVisibleColumn(e.Position.X);

            // Clicking inside the active inline cell editor moves the caret without committing
            if (IsEditing &&
                rowIndex == _editingRowIndex &&
                visColIndex >= 0 &&
                visColIndex < _visibleColumns.Count &&
                string.Equals(_visibleColumns[visColIndex].Key, _editingColumnKey, StringComparison.Ordinal))
            {
                ClearImeCompositionState();
                MacRect cellRect = ComputeVisibleCellRect(rowIndex, visColIndex);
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
                MacDataGridColumn? hitCol = visColIndex >= 0 && visColIndex < _visibleColumns.Count
                    ? _visibleColumns[visColIndex]
                    : null;

                if (e.ClickCount >= 2)
                {
                    if (!_selection.IsSelected(rowIndex))
                        _selection.Select(rowIndex);

                    RowDoubleClicked?.Invoke(rowIndex, _viewItems[rowIndex]);

                    if (hitCol != null && hitCol.IsEditable && !hitCol.IsCheckBoxColumn)
                    {
                        BeginEdit(rowIndex, hitCol.Key);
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
                else if (hitCol != null && hitCol.IsCheckBoxColumn)
                {
                    if (!_selection.IsSelected(rowIndex))
                        _selection.Select(rowIndex);
                    ToggleCheckBoxCell(rowIndex, hitCol);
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
        if (_isDraggingHorizontalScrollBar)
        {
            _isDraggingHorizontalScrollBar = false;
            _isHoveringHorizontalScrollBar = TryGetHorizontalScrollBarMetrics(out MacRect hTrack, out _, out _) &&
                                             hTrack.Contains(e.Position);
            InvalidateVisual();
            e.Handled = true;
            return;
        }

        if (_resizingColumn != null)
        {
            _resizingColumn = null;
            _resizingColumnIndex = -1;
            _resizeInvertDelta = false;
            int resizeIdx = GetHeaderRect().Contains(e.Position) ? HitTestResizeHandle(e.Position, out _) : -1;
            _hoveredResizeColumnIndex = resizeIdx;
            Cursor = resizeIdx >= 0 ? MacCursorType.ResizeHorizontal : MacCursorType.Arrow;
            InvalidateVisual();
            e.Handled = true;
            return;
        }

        if (_dragCandidateColumn != null)
        {
            MacDataGridColumn col = _dragCandidateColumn;
            bool wasDragging = _isDraggingColumn;
            int dropSlot = _dragDropTargetVisibleIndex;
            int origVisIdx = _dragCandidateVisibleIndex;
            MacKeyModifiers combinedMods = _dragPressModifiers | e.Modifiers;
            ResetColumnDragState();

            if (wasDragging)
            {
                EnsureVisibleColumns();
                GetFreezeBandRange(col.FreezePosition, out int bandStart, out int bandCount);
                if (bandCount > 1 && origVisIdx >= bandStart && origVisIdx < bandStart + bandCount && dropSlot >= bandStart)
                {
                    int oldLocal = origVisIdx - bandStart;
                    int insertSlotLocal = MathHelper.Clamp(dropSlot - bandStart, 0, bandCount);
                    int newLocal = insertSlotLocal > oldLocal ? insertSlotLocal - 1 : insertSlotLocal;
                    newLocal = MathHelper.Clamp(newLocal, 0, bandCount - 1);
                    if (newLocal != oldLocal)
                    {
                        CommitColumnBandReorder(col, bandStart, bandCount, oldLocal, newLocal);
                    }
                }
            }
            else if (col.IsSortable && GetHeaderRect().Contains(e.Position))
            {
                ApplyColumnSort(col, MacInputHelpers.HasShiftModifier(combinedMods));
            }

            Cursor = MacCursorType.Arrow;
            InvalidateVisual();
            e.Handled = true;
        }
    }

    public override void OnPointerCaptureLost()
    {
        bool changed = false;

        if (_isDraggingHorizontalScrollBar)
        {
            _isDraggingHorizontalScrollBar = false;
            _isHoveringHorizontalScrollBar = false;
            changed = true;
        }

        if (_resizingColumn != null || _resizingColumnIndex >= 0)
        {
            _resizingColumn = null;
            _resizingColumnIndex = -1;
            _resizeInvertDelta = false;
            _hoveredResizeColumnIndex = -1;
            changed = true;
        }

        if (_dragCandidateColumn != null || _isDraggingColumn)
        {
            ResetColumnDragState();
            changed = true;
        }

        if (changed)
        {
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

        ClearImeCompositionState();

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

    public override void OnImeComposition(MacImeCompositionEventArgs e)
    {
        if (e == null || !IsEnabled || !IsEditing)
            return;

        if (e.IsCommitted)
        {
            ClearImeCompositionState();

            if (!string.IsNullOrEmpty(e.CompositionText))
            {
                string sanitized = MacInputHelpers.SanitizeSingleLineText(e.CompositionText);
                if (sanitized.Length > 0)
                    InsertEditText(sanitized);
            }
            else
            {
                ResetCaretBlink();
                InvalidateVisual();
            }

            e.Handled = true;
            return;
        }

        if (e.IsActive)
        {
            string composition = MacInputHelpers.SanitizeSingleLineText(e.CompositionText);
            _imeCompositionText = composition;
            _imeCursorIndex = MathHelper.Clamp(e.CursorIndex, 0, composition.Length);
            ResetCaretBlink();
            InvalidateVisual();
            e.Handled = true;
            return;
        }

        if (_imeCompositionText.Length > 0)
        {
            ClearImeCompositionState();
            ResetCaretBlink();
            InvalidateVisual();
        }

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

        if (primary && e.Key == MacKey.C)
        {
            if (_selection.HasSelection)
                CopySelectionAsTsv(includeHeaders: false);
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

            case MacKey.Space:
                if (TryTogglePrimarySelectedCheckBoxRow())
                {
                    e.Handled = true;
                }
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
        if (!isFocused)
        {
            ClearImeCompositionState();
            if (IsEditing)
            {
                CommitEdit();
            }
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

        EnsureColumnLayout(Bounds.Width);
        int visColIndex = _editingColumnKey != null ? FindVisibleColumnIndex(_editingColumnKey) : -1;
        if (_editingRowIndex < 0 || _editingRowIndex >= _viewItems.Count || visColIndex < 0 || visColIndex >= _visibleColumns.Count)
            return null;

        MacRect bodyRect = GetBodyViewportRect();
        if (bodyRect.IsEmpty)
            return null;

        MacRect cellRect = ComputeVisibleCellRect(_editingRowIndex, visColIndex);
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

        string combined = BuildEditCompositionDisplay(_editingText, out _, out _, out int visualCaret);
        float caretOffsetX = combined.Length > 0
            ? MacTextMetrics.MeasurePrefixWidth(combined, visualCaret, editStyle)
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
        float measureViewportW = float.IsInfinity(availableSize.Width) ? 0f : availableSize.Width;
        ResolveColumnWidths(measureViewportW);
        float totalColsW = _totalVisibleColumnsWidth;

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
            ResolveColumnWidths(bounds.Width);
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

        // Resolve ordered visible columns & Pixel/Auto/Star/Fill ActualWidth values
        EnsureColumnLayout(Bounds.Width);
        int visibleCount = _visibleColumns.Count;
        ColumnBandMetrics bands = ComputeBandMetrics(Bounds);

        MacRect headerRect = GetHeaderRect();
        MacRect bodyRect = GetBodyViewportRect();
        MacRect summaryRect = GetSummaryRect();

        canvas.Save();
        try
        {
            canvas.ClipRoundRect(Bounds, outerCorner, squircle: true);

            // 1. Virtualized Body Viewport (strictly O(visible)) with Left/Center/Right frozen bands
            if (!bodyRect.IsEmpty)
            {
                RenderBody(canvas, theme, bodyRect, bands, visibleCount);
            }

            // 2. Active column resize guide hairline across body
            if (_resizingColumn != null && !bodyRect.IsEmpty)
            {
                int resizingVisIdx = _visibleColumns.IndexOf(_resizingColumn);
                if (resizingVisIdx >= 0 && resizingVisIdx < visibleCount)
                {
                    float guideX = _resizeInvertDelta
                        ? GetVisibleColumnX(resizingVisIdx, bands)
                        : GetVisibleColumnX(resizingVisIdx, bands) + _columnWidthsScratch[resizingVisIdx];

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
            }

            // 3. Sticky Frosted Column Header Bar
            if (!headerRect.IsEmpty)
            {
                RenderHeader(canvas, theme, headerRect, bands, visibleCount);
            }

            // 4. Optional Pinned Summary Footer Bar
            if (_showSummaryRow && !summaryRect.IsEmpty)
            {
                RenderSummaryRow(canvas, theme, summaryRect, bands, visibleCount);
            }

            // 5. Subtle frozen Left/Right edge separation shadows across header + body + summary
            if (_leftFrozenCount > 0 || _rightFrozenCount > 0)
            {
                RenderFreezeShadows(canvas, theme, bands, Bounds.Top, Bounds.Bottom);
            }

            // 6. Active column header drag-reorder drop indicator & ghost pill
            if (_isDraggingColumn && _dragCandidateColumn != null && !headerRect.IsEmpty)
            {
                RenderColumnDragOverlay(canvas, theme, headerRect, bodyRect, bands);
            }

            // 7. Interactive draggable horizontal scrollbar capsule when scrollable columns overflow
            if (MaxScrollOffsetX > 0.5f && !bodyRect.IsEmpty)
            {
                RenderHorizontalScrollIndicator(canvas, theme, bodyRect);
            }
        }
        finally
        {
            canvas.Restore();
        }

        // 8. Crisp outer macOS hairline border, optional inset focus ring & Liquid Glass top specular rim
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

    private void RenderHeader(
        IMacCanvas canvas,
        MacTheme theme,
        MacRect headerRect,
        ColumnBandMetrics bands,
        int visibleCount)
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
            MacColor dragSourceFill = ApplyElementOpacity(theme.IsDark
                ? MacColor.FromRgba(255, 255, 255, 0.03)
                : MacColor.FromRgba(0, 0, 0, 0.05));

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

            int scrollStart = _leftFrozenCount;
            int rightStart = _leftFrozenCount + _scrollableCount;

            // 1. Scrollable middle header band (clipped to un-frozen center viewport)
            if (_scrollableCount > 0 && bands.CenterViewportWidth > 0.5f)
            {
                MacRect centerClip = new(bands.CenterClipLeft, headerRect.Y, bands.CenterViewportWidth, headerRect.Height);
                canvas.Save();
                try
                {
                    canvas.ClipRect(centerClip);
                    RenderHeaderBand(
                        canvas,
                        theme,
                        headerRect,
                        centerClip,
                        scrollStart,
                        rightStart,
                        bands.CenterClipLeft - _scrollOffsetX,
                        baseHeaderStyle,
                        activeHeaderTextColor,
                        chevronColor,
                        dividerColor,
                        accentDividerColor,
                        hoverFill,
                        dragSourceFill);
                }
                finally
                {
                    canvas.Restore();
                }
            }

            // 2. Left frozen header band pinned at Bounds.Left
            if (_leftFrozenCount > 0 && bands.LeftFrozenWidth > 0.5f)
            {
                MacRect leftClip = new(bands.LeftFrozenStartX, headerRect.Y, Math.Min(bands.LeftFrozenWidth, headerRect.Width), headerRect.Height);
                canvas.Save();
                try
                {
                    canvas.ClipRect(leftClip);
                    RenderHeaderBand(
                        canvas,
                        theme,
                        headerRect,
                        leftClip,
                        0,
                        _leftFrozenCount,
                        bands.LeftFrozenStartX,
                        baseHeaderStyle,
                        activeHeaderTextColor,
                        chevronColor,
                        dividerColor,
                        accentDividerColor,
                        hoverFill,
                        dragSourceFill);
                }
                finally
                {
                    canvas.Restore();
                }
            }

            // 3. Right frozen header band pinned at Bounds.Right
            if (_rightFrozenCount > 0 && bands.RightFrozenWidth > 0.5f)
            {
                MacRect rightClip = new(bands.RightFrozenStartX, headerRect.Y, Math.Max(0f, headerRect.Right - bands.RightFrozenStartX), headerRect.Height);
                if (!rightClip.IsEmpty)
                {
                    canvas.Save();
                    try
                    {
                        canvas.ClipRect(rightClip);
                        RenderHeaderBand(
                            canvas,
                            theme,
                            headerRect,
                            rightClip,
                            rightStart,
                            visibleCount,
                            bands.RightFrozenStartX,
                            baseHeaderStyle,
                            activeHeaderTextColor,
                            chevronColor,
                            dividerColor,
                            accentDividerColor,
                            hoverFill,
                            dragSourceFill);
                    }
                    finally
                    {
                        canvas.Restore();
                    }
                }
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

    private void RenderHeaderBand(
        IMacCanvas canvas,
        MacTheme theme,
        MacRect headerRect,
        MacRect clipRect,
        int startIndex,
        int endIndex,
        float startX,
        MacTextStyle baseHeaderStyle,
        MacColor activeHeaderTextColor,
        MacColor chevronColor,
        MacColor dividerColor,
        MacColor accentDividerColor,
        MacColor hoverFill,
        MacColor dragSourceFill)
    {
        bool showMultiSortBadge = _sortDescriptors.Count > 1;
        float colX = startX;

        for (int c = startIndex; c < endIndex; c++)
        {
            float colW = _columnWidthsScratch[c];
            float colRight = colX + colW;

            if (colRight >= clipRect.Left - 1f && colX <= clipRect.Right + 1f)
            {
                MacDataGridColumn col = _visibleColumns[c];
                MacRect cellRect = new(colX, headerRect.Y, colW, headerRect.Height);

                MacDataGridSortDescriptor? sortDesc = FindSortDescriptor(col);
                bool isSorted = sortDesc != null ||
                                (_sortDescriptors.Count == 0 &&
                                 _sortDirection != MacSortDirection.None &&
                                 string.Equals(_sortColumnKey, col.Key, StringComparison.Ordinal));
                bool sortAscending = sortDesc != null
                    ? sortDesc.Ascending
                    : _sortDirection == MacSortDirection.Ascending;
                bool isFiltered = IsColumnFiltered(col);
                bool isDragSource = _isDraggingColumn && ReferenceEquals(col, _dragCandidateColumn);
                bool isHovered = !_isDraggingColumn && c == _hoveredHeaderColumnIndex && (col.IsSortable || _allowColumnReorder);

                if (isDragSource)
                {
                    canvas.DrawRect(cellRect, new MacSolidBrush(dragSourceFill));
                }
                else if (isHovered)
                {
                    canvas.DrawRect(cellRect, new MacSolidBrush(hoverFill));
                }

                // Compute trailing badge/icon reservation cleanly from right to left
                float indicatorCursorX = colRight - 6f;
                float rightReserve = CellHorizontalPadding;

                if (isSorted && colW >= 24f)
                {
                    float chevronCenterX = colRight - 13f;
                    DrawSortChevron(canvas, chevronCenterX, headerRect.CenterY, sortAscending, chevronColor);
                    rightReserve = SortChevronReserveWidth + 4f;
                    indicatorCursorX = chevronCenterX - 7f;

                    if (showMultiSortBadge && sortDesc != null && colW >= 40f)
                    {
                        float badgeCenterX = indicatorCursorX - 7f;
                        DrawSortOrderBadge(canvas, theme, badgeCenterX, headerRect.CenterY, sortDesc.OrderIndex + 1, chevronColor);
                        rightReserve += SortBadgeReserveWidth;
                        indicatorCursorX = badgeCenterX - 9f;
                    }
                }

                if (isFiltered && colW >= 26f)
                {
                    float filterCenterX = isSorted ? indicatorCursorX - 6f : colRight - 13f;
                    if (filterCenterX > colX + 8f)
                    {
                        DrawFilterIcon(canvas, filterCenterX, headerRect.CenterY, chevronColor);
                        rightReserve += isSorted ? FilterIconReserveWidth : (FilterIconReserveWidth + 4f);
                    }
                }

                // Header label
                float textW = Math.Max(0f, colW - CellHorizontalPadding - rightReserve);
                if (textW > 1f && col.Header.Length > 0)
                {
                    MacRect textRect = new(colX + CellHorizontalPadding, headerRect.Y, textW, headerRect.Height);
                    MacTextStyle textStyle = baseHeaderStyle with
                    {
                        Alignment = col.Alignment,
                        Color = (isSorted || isFiltered) ? activeHeaderTextColor : baseHeaderStyle.Color
                    };
                    canvas.DrawText(col.Header, textRect, textStyle);
                }

                // Crisp Finder-style inset vertical divider & active resize handle feedback
                bool isResizeActive = c == _resizingColumnIndex || c == _hoveredResizeColumnIndex;
                if (colRight <= clipRect.Right + 0.5f)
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
    }

    private void RenderBody(
        IMacCanvas canvas,
        MacTheme theme,
        MacRect bodyRect,
        ColumnBandMetrics bands,
        int visibleCount)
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

        int scrollStart = _leftFrozenCount;
        int rightStart = _leftFrozenCount + _scrollableCount;
        bool hasLeft = _leftFrozenCount > 0 && bands.LeftFrozenWidth > 0.5f;
        bool hasCenter = _scrollableCount > 0 && bands.CenterViewportWidth > 0.5f;
        bool hasRight = _rightFrozenCount > 0 && bands.RightFrozenWidth > 0.5f && bands.RightFrozenStartX < bodyRect.Right;
        bool needsBandClipping = hasLeft || hasRight;

        MacRect centerClip = new(bands.CenterClipLeft, bodyRect.Y, bands.CenterViewportWidth, bodyRect.Height);
        MacRect leftClip = new(bands.LeftFrozenStartX, bodyRect.Y, Math.Min(bands.LeftFrozenWidth, bodyRect.Width), bodyRect.Height);
        MacRect rightClip = new(bands.RightFrozenStartX, bodyRect.Y, Math.Max(0f, bodyRect.Right - bands.RightFrozenStartX), bodyRect.Height);

        canvas.Save();
        try
        {
            canvas.ClipRect(bodyRect);

            int renderedRows = 0;
            float pillWidth = Math.Max(0f, bodyRect.Width - rowInsetX * 2f);
            float pillHeight = Math.Max(0f, _rowHeight - 2f);

            // Pass 1: Row backgrounds & horizontal grid lines across full row width
            for (int rowIndex = visible.StartIndex; rowIndex <= visible.EndIndex; rowIndex++)
            {
                float rowY = (float)(bodyRect.Y + (rowIndex * (double)_rowHeight - _scrollOffsetY));
                MacRect rowRect = new(bodyRect.X, rowY, bodyRect.Width, _rowHeight);
                renderedRows++;

                bool isSelected = _selection.IsSelected(rowIndex);
                bool isHovered = rowIndex == _hoveredRowIndex;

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

                // Fast zero-extra-clip path when no columns are frozen
                if (!needsBandClipping)
                {
                    RenderRowCellsBand(
                        canvas,
                        theme,
                        rowIndex,
                        _viewItems[rowIndex],
                        rowY,
                        isSelected,
                        0,
                        visibleCount,
                        bodyRect.X - _scrollOffsetX,
                        bodyRect.Left,
                        bodyRect.Right,
                        normalStartStyle,
                        normalCenterStyle,
                        normalEndStyle,
                        selectedStartStyle,
                        selectedCenterStyle,
                        selectedEndStyle);
                }
            }

            // Pass 2 (frozen columns active): draw Center clipped, then Left frozen, then Right frozen
            if (needsBandClipping)
            {
                if (hasCenter)
                {
                    canvas.Save();
                    try
                    {
                        canvas.ClipRect(centerClip);
                        for (int rowIndex = visible.StartIndex; rowIndex <= visible.EndIndex; rowIndex++)
                        {
                            float rowY = (float)(bodyRect.Y + (rowIndex * (double)_rowHeight - _scrollOffsetY));
                            RenderRowCellsBand(
                                canvas,
                                theme,
                                rowIndex,
                                _viewItems[rowIndex],
                                rowY,
                                _selection.IsSelected(rowIndex),
                                scrollStart,
                                rightStart,
                                bands.CenterClipLeft - _scrollOffsetX,
                                centerClip.Left,
                                centerClip.Right,
                                normalStartStyle,
                                normalCenterStyle,
                                normalEndStyle,
                                selectedStartStyle,
                                selectedCenterStyle,
                                selectedEndStyle);
                        }
                    }
                    finally
                    {
                        canvas.Restore();
                    }
                }

                if (hasLeft)
                {
                    canvas.Save();
                    try
                    {
                        canvas.ClipRect(leftClip);
                        for (int rowIndex = visible.StartIndex; rowIndex <= visible.EndIndex; rowIndex++)
                        {
                            float rowY = (float)(bodyRect.Y + (rowIndex * (double)_rowHeight - _scrollOffsetY));
                            RenderRowCellsBand(
                                canvas,
                                theme,
                                rowIndex,
                                _viewItems[rowIndex],
                                rowY,
                                _selection.IsSelected(rowIndex),
                                0,
                                _leftFrozenCount,
                                bands.LeftFrozenStartX,
                                leftClip.Left,
                                leftClip.Right,
                                normalStartStyle,
                                normalCenterStyle,
                                normalEndStyle,
                                selectedStartStyle,
                                selectedCenterStyle,
                                selectedEndStyle);
                        }
                    }
                    finally
                    {
                        canvas.Restore();
                    }
                }

                if (hasRight)
                {
                    canvas.Save();
                    try
                    {
                        canvas.ClipRect(rightClip);
                        for (int rowIndex = visible.StartIndex; rowIndex <= visible.EndIndex; rowIndex++)
                        {
                            float rowY = (float)(bodyRect.Y + (rowIndex * (double)_rowHeight - _scrollOffsetY));
                            RenderRowCellsBand(
                                canvas,
                                theme,
                                rowIndex,
                                _viewItems[rowIndex],
                                rowY,
                                _selection.IsSelected(rowIndex),
                                rightStart,
                                visibleCount,
                                bands.RightFrozenStartX,
                                rightClip.Left,
                                rightClip.Right,
                                normalStartStyle,
                                normalCenterStyle,
                                normalEndStyle,
                                selectedStartStyle,
                                selectedCenterStyle,
                                selectedEndStyle);
                        }
                    }
                    finally
                    {
                        canvas.Restore();
                    }
                }
            }

            // Optional vertical column grid hairlines drawn cleanly per band across visible body height
            if (_showGridLines && visibleCount > 1)
            {
                float maxContentY = Math.Min(bodyRect.Bottom, (float)(bodyRect.Y + (totalRows * (double)_rowHeight - _scrollOffsetY)));
                RenderVerticalGridLinesBand(canvas, gridLineColor, bodyRect.Top, maxContentY, scrollStart, rightStart, bands.CenterClipLeft - _scrollOffsetX, bands.CenterClipLeft, bands.CenterClipRight);
                if (hasLeft)
                    RenderVerticalGridLinesBand(canvas, gridLineColor, bodyRect.Top, maxContentY, 0, _leftFrozenCount, bands.LeftFrozenStartX, leftClip.Left, leftClip.Right);
                if (hasRight)
                    RenderVerticalGridLinesBand(canvas, gridLineColor, bodyRect.Top, maxContentY, rightStart, visibleCount, bands.RightFrozenStartX, rightClip.Left, rightClip.Right);
            }

            LastRenderedRowCount = renderedRows;
        }
        finally
        {
            canvas.Restore();
        }
    }

    private void RenderRowCellsBand(
        IMacCanvas canvas,
        MacTheme theme,
        int rowIndex,
        object item,
        float rowY,
        bool isSelected,
        int startCol,
        int endCol,
        float startX,
        float clipLeft,
        float clipRight,
        MacTextStyle normalStartStyle,
        MacTextStyle normalCenterStyle,
        MacTextStyle normalEndStyle,
        MacTextStyle selectedStartStyle,
        MacTextStyle selectedCenterStyle,
        MacTextStyle selectedEndStyle)
    {
        bool rowIsEditing = _editingRowIndex == rowIndex && !string.IsNullOrEmpty(_editingColumnKey);
        float colX = startX;

        for (int c = startCol; c < endCol; c++)
        {
            float colW = _columnWidthsScratch[c];
            float colRight = colX + colW;

            if (colRight < clipLeft)
            {
                colX = colRight;
                continue;
            }

            if (colX > clipRight)
                break;

            MacDataGridColumn col = _visibleColumns[c];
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
            else if (col.IsCheckBoxColumn)
            {
                bool isChecked = GetCellCheckState(item, col);
                RenderCheckBoxCell(canvas, theme, cellRect, isChecked, isSelected);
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

    private void RenderVerticalGridLinesBand(
        IMacCanvas canvas,
        MacColor gridLineColor,
        float topY,
        float bottomY,
        int startCol,
        int endCol,
        float startX,
        float clipLeft,
        float clipRight)
    {
        float colX = startX;
        for (int c = startCol; c < endCol; c++)
        {
            colX += _columnWidthsScratch[c];
            if (colX >= clipLeft && colX <= clipRight)
            {
                canvas.DrawLine(
                    new MacPoint(colX - 0.5f, topY),
                    new MacPoint(colX - 0.5f, bottomY),
                    gridLineColor,
                    0.75f,
                    roundCap: false);
            }
        }
    }

    private void RenderCheckBoxCell(IMacCanvas canvas, MacTheme theme, MacRect cellRect, bool isChecked, bool isSelected)
    {
        float maxBox = Math.Min(cellRect.Width - 6f, cellRect.Height - 6f);
        if (maxBox < 8f)
            return;

        float boxSize = MathHelper.Clamp(maxBox, 10f, 16f);
        float boxX = cellRect.X + (cellRect.Width - boxSize) * 0.5f;
        float boxY = cellRect.Y + (cellRect.Height - boxSize) * 0.5f;
        MacRect boxRect = new(boxX, boxY, boxSize, boxSize);
        float radius = boxSize * (4.5f / 16f);
        MacCornerRadius corner = new(radius);

        if (isChecked)
        {
            if (isSelected)
            {
                canvas.DrawRoundRect(
                    boxRect,
                    corner,
                    new MacSolidBrush(ApplyElementOpacity(MacColor.FromRgba(255, 255, 255, 0.95))),
                    stroke: ApplyElementOpacity(MacColor.FromRgba(255, 255, 255, 0.45)),
                    strokeWidth: 0.75f,
                    squircle: true);
            }
            else
            {
                canvas.DrawRoundRect(
                    boxRect,
                    corner,
                    MacLinearGradientBrush.Vertical(
                        ApplyElementOpacity(theme.AccentLight),
                        ApplyElementOpacity(theme.AccentColor)),
                    stroke: ApplyElementOpacity(theme.AccentDark2.WithOpacity(0.50)),
                    strokeWidth: 0.75f,
                    squircle: true);

                canvas.DrawRoundRect(
                    boxRect.Deflate(0.75f),
                    new MacCornerRadius(Math.Max(1f, radius - 0.75f)),
                    fill: null,
                    stroke: ApplyElementOpacity(MacColor.FromRgba(255, 255, 255, 0.24)),
                    strokeWidth: 0.75f,
                    squircle: true);
            }

            MacColor checkColor = ApplyElementOpacity(isSelected ? theme.AccentColor : MacColor.White);
            var check = new MacVectorPath()
                .MoveTo(boxRect.X + boxSize * 0.22f, boxRect.Y + boxSize * 0.53f)
                .LineTo(boxRect.X + boxSize * 0.42f, boxRect.Y + boxSize * 0.74f)
                .LineTo(boxRect.X + boxSize * 0.79f, boxRect.Y + boxSize * 0.28f);
            canvas.DrawPath(
                check,
                fill: null,
                stroke: checkColor,
                strokeWidth: Math.Max(1.6f, boxSize * 0.13f),
                roundCap: true);
        }
        else if (isSelected)
        {
            canvas.DrawRoundRect(
                boxRect,
                corner,
                new MacSolidBrush(ApplyElementOpacity(MacColor.FromRgba(255, 255, 255, 0.18))),
                stroke: ApplyElementOpacity(MacColor.FromRgba(255, 255, 255, 0.78)),
                strokeWidth: 1f,
                squircle: true);
        }
        else
        {
            canvas.DrawRoundRect(
                boxRect,
                corner,
                new MacSolidBrush(ApplyElementOpacity(theme.InputBackground)),
                stroke: ApplyElementOpacity(theme.BorderHigh),
                strokeWidth: 1f,
                squircle: true);

            canvas.DrawShadow(boxRect, corner, theme.ControlRecessedShadow, squircle: true);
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

            string combined = BuildEditCompositionDisplay(_editingText, out int compStart, out int compLen, out int visualCaret);
            bool hasComposition = compLen > 0;

            float caretOffsetX = MacInputHelpers.MeasurePrefixWidth(canvas, combined, visualCaret, editStyle);
            float scrollShift = caretOffsetX > textRect.Width - 4f
                ? caretOffsetX - (textRect.Width - 4f)
                : 0f;
            _editScrollShift = scrollShift;

            // Selection highlight inside inline editor (suppressed while IME pre-edit replaces selection)
            if (!hasComposition && !_editSelection.IsEmpty && combined.Length > 0)
            {
                float selStartX = MacInputHelpers.MeasurePrefixWidth(canvas, combined, _editSelection.Start, editStyle);
                float selEndX = MacInputHelpers.MeasurePrefixWidth(canvas, combined, _editSelection.End, editStyle);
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

            if (combined.Length > 0)
            {
                MacRect shiftedTextRect = new(
                    textRect.X - scrollShift,
                    textRect.Y,
                    textRect.Width + scrollShift + 8f,
                    textRect.Height);
                canvas.DrawText(combined, shiftedTextRect, editStyle);

                // Crisp macOS IME pre-edit underline
                if (hasComposition)
                {
                    float compStartX = MacInputHelpers.MeasurePrefixWidth(canvas, combined, compStart, editStyle);
                    float compEndX = MacInputHelpers.MeasurePrefixWidth(canvas, combined, compStart + compLen, editStyle);
                    float compLeftX = Math.Min(compStartX, compEndX);
                    float compRightX = Math.Max(compLeftX + 2f, Math.Max(compStartX, compEndX));
                    float textBandH = Math.Min(textRect.Height - 4f, editStyle.FontSize * 1.2f);
                    float underlineY = textRect.Y + (textRect.Height + textBandH) * 0.5f;
                    canvas.DrawLine(
                        new MacPoint(textRect.X + compLeftX - scrollShift, underlineY),
                        new MacPoint(textRect.X + compRightX - scrollShift, underlineY),
                        ApplyElementOpacity(theme.AccentColor.WithOpacity(theme.IsDark ? 0.85 : 0.78)),
                        1.5f,
                        roundCap: true);
                }
            }

            // Blinking accent caret
            if (_caretVisible && IsEnabled && (_editSelection.IsEmpty || hasComposition))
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

    private void RenderSummaryRow(
        IMacCanvas canvas,
        MacTheme theme,
        MacRect summaryRect,
        ColumnBandMetrics bands,
        int visibleCount)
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

            int scrollStart = _leftFrozenCount;
            int rightStart = _leftFrozenCount + _scrollableCount;

            if (_scrollableCount > 0 && bands.CenterViewportWidth > 0.5f)
            {
                MacRect centerClip = new(bands.CenterClipLeft, summaryRect.Y, bands.CenterViewportWidth, summaryRect.Height);
                canvas.Save();
                try
                {
                    canvas.ClipRect(centerClip);
                    RenderSummaryBand(canvas, summaryRect, centerClip, scrollStart, rightStart, bands.CenterClipLeft - _scrollOffsetX, baseSummaryStyle);
                }
                finally
                {
                    canvas.Restore();
                }
            }

            if (_leftFrozenCount > 0 && bands.LeftFrozenWidth > 0.5f)
            {
                MacRect leftClip = new(bands.LeftFrozenStartX, summaryRect.Y, Math.Min(bands.LeftFrozenWidth, summaryRect.Width), summaryRect.Height);
                canvas.Save();
                try
                {
                    canvas.ClipRect(leftClip);
                    RenderSummaryBand(canvas, summaryRect, leftClip, 0, _leftFrozenCount, bands.LeftFrozenStartX, baseSummaryStyle);
                }
                finally
                {
                    canvas.Restore();
                }
            }

            if (_rightFrozenCount > 0 && bands.RightFrozenWidth > 0.5f)
            {
                MacRect rightClip = new(bands.RightFrozenStartX, summaryRect.Y, Math.Max(0f, summaryRect.Right - bands.RightFrozenStartX), summaryRect.Height);
                if (!rightClip.IsEmpty)
                {
                    canvas.Save();
                    try
                    {
                        canvas.ClipRect(rightClip);
                        RenderSummaryBand(canvas, summaryRect, rightClip, rightStart, visibleCount, bands.RightFrozenStartX, baseSummaryStyle);
                    }
                    finally
                    {
                        canvas.Restore();
                    }
                }
            }
        }
        finally
        {
            canvas.Restore();
        }
    }

    private void RenderSummaryBand(
        IMacCanvas canvas,
        MacRect summaryRect,
        MacRect clipRect,
        int startIndex,
        int endIndex,
        float startX,
        MacTextStyle baseSummaryStyle)
    {
        float colX = startX;
        for (int c = startIndex; c < endIndex; c++)
        {
            float colW = _columnWidthsScratch[c];
            float colRight = colX + colW;

            if (colRight >= clipRect.Left && colX <= clipRect.Right)
            {
                int declIdx = _visibleColumnDeclIndices[c];
                string summaryText = declIdx >= 0 && declIdx < _summaryCache.Length ? _summaryCache[declIdx] : string.Empty;
                if (summaryText.Length > 0)
                {
                    float textW = Math.Max(0f, colW - CellHorizontalPadding * 2f);
                    if (textW > 1f)
                    {
                        MacRect textRect = new(colX + CellHorizontalPadding, summaryRect.Y + 1f, textW, Math.Max(0f, summaryRect.Height - 1f));
                        MacTextStyle style = baseSummaryStyle with { Alignment = _visibleColumns[c].Alignment };
                        canvas.DrawText(summaryText, textRect, style);
                    }
                }
            }

            colX = colRight;
        }
    }

    private void RenderFreezeShadows(
        IMacCanvas canvas,
        MacTheme theme,
        ColumnBandMetrics bands,
        float topY,
        float bottomY)
    {
        float height = Math.Max(0f, bottomY - topY);
        if (height <= 0f || bands.CenterViewportWidth <= 0.5f)
            return;

        MacColor seamLine = ApplyElementOpacity(theme.SeparatorColor.MultiplyOpacity(0.85));
        float maxScrollX = MaxScrollOffsetX;

        if (_leftFrozenCount > 0 && bands.LeftFrozenWidth > 0.5f)
        {
            float seamX = bands.CenterClipLeft;
            canvas.DrawLine(
                new MacPoint(seamX - 0.5f, topY),
                new MacPoint(seamX - 0.5f, bottomY),
                seamLine,
                1f,
                roundCap: false);

            double opacity = theme.IsDark
                ? (_scrollOffsetX > 0.5f ? 0.34 : 0.16)
                : (_scrollOffsetX > 0.5f ? 0.14 : 0.06);
            MacColor shadowEdge = ApplyElementOpacity(MacColor.FromRgba(0, 0, 0, opacity));
            float shadowW = Math.Min(FreezeShadowWidth, bands.CenterViewportWidth);
            if (shadowW > 0.5f)
            {
                canvas.DrawRect(
                    new MacRect(seamX, topY, shadowW, height),
                    MacLinearGradientBrush.Horizontal(shadowEdge, MacColor.Transparent));
            }
        }

        if (_rightFrozenCount > 0 && bands.RightFrozenWidth > 0.5f)
        {
            float seamX = bands.RightFrozenStartX;
            canvas.DrawLine(
                new MacPoint(seamX + 0.5f, topY),
                new MacPoint(seamX + 0.5f, bottomY),
                seamLine,
                1f,
                roundCap: false);

            bool hasRightScroll = maxScrollX > 0.5f && _scrollOffsetX < maxScrollX - 0.5f;
            double opacity = theme.IsDark
                ? (hasRightScroll ? 0.34 : 0.16)
                : (hasRightScroll ? 0.14 : 0.06);
            MacColor shadowEdge = ApplyElementOpacity(MacColor.FromRgba(0, 0, 0, opacity));
            float shadowW = Math.Min(FreezeShadowWidth, bands.CenterViewportWidth);
            if (shadowW > 0.5f)
            {
                canvas.DrawRect(
                    new MacRect(seamX - shadowW, topY, shadowW, height),
                    MacLinearGradientBrush.Horizontal(MacColor.Transparent, shadowEdge));
            }
        }
    }

    private void RenderColumnDragOverlay(
        IMacCanvas canvas,
        MacTheme theme,
        MacRect headerRect,
        MacRect bodyRect,
        ColumnBandMetrics bands)
    {
        if (_dragCandidateColumn == null)
            return;

        // 1. Crisp vertical accent drop-target line
        if (_dragDropTargetVisibleIndex >= 0)
        {
            GetFreezeBandRange(_dragCandidateColumn.FreezePosition, out int bandStart, out int bandCount);
            int bandEnd = bandStart + bandCount;
            if (bandCount > 0)
            {
                float dropX;
                if (_dragDropTargetVisibleIndex < bandEnd)
                {
                    dropX = GetVisibleColumnX(_dragDropTargetVisibleIndex, bands);
                }
                else
                {
                    int lastIdx = bandEnd - 1;
                    dropX = GetVisibleColumnX(lastIdx, bands) + _columnWidthsScratch[lastIdx];
                }

                dropX = MathHelper.Clamp(dropX, headerRect.Left + 2f, headerRect.Right - 2f);
                MacColor accent = ApplyElementOpacity(theme.AccentColor);

                if (!bodyRect.IsEmpty)
                {
                    canvas.DrawLine(
                        new MacPoint(dropX, bodyRect.Top),
                        new MacPoint(dropX, bodyRect.Bottom),
                        ApplyElementOpacity(theme.AccentColor.WithOpacity(0.32)),
                        1.5f,
                        roundCap: false);
                }

                canvas.DrawLine(
                    new MacPoint(dropX, headerRect.Top + 2f),
                    new MacPoint(dropX, headerRect.Bottom - 2f),
                    accent,
                    2.5f,
                    roundCap: true);

                canvas.DrawRoundRect(
                    new MacRect(dropX - 3f, headerRect.Top + 1f, 6f, 6f),
                    new MacCornerRadius(3f),
                    new MacSolidBrush(accent),
                    squircle: false);
                canvas.DrawRoundRect(
                    new MacRect(dropX - 3f, headerRect.Bottom - 7f, 6f, 6f),
                    new MacCornerRadius(3f),
                    new MacSolidBrush(accent),
                    squircle: false);
            }
        }

        // 2. Translucent floating header pill tracking pointer X
        int origVisIdx = _dragCandidateVisibleIndex;
        float colW = origVisIdx >= 0 && origVisIdx < _visibleColumns.Count
            ? MathHelper.Clamp(_columnWidthsScratch[origVisIdx], 48f, Math.Max(48f, headerRect.Width * 0.55f))
            : 120f;
        float ghostX = MathHelper.Clamp(_dragCurrentX - colW * 0.5f, headerRect.Left + 2f, Math.Max(headerRect.Left + 2f, headerRect.Right - colW - 2f));
        MacRect ghostRect = new(ghostX, headerRect.Y + 2f, colW, Math.Max(14f, headerRect.Height - 4f));
        MacCornerRadius ghostCorner = new(6f);

        MacColor ghostBg = theme.IsDark
            ? MacColor.FromRgba(58, 60, 68, 0.88)
            : MacColor.FromRgba(255, 255, 255, 0.90);
        canvas.DrawRoundRect(
            ghostRect,
            ghostCorner,
            new MacSolidBrush(ApplyElementOpacity(ghostBg)),
            stroke: ApplyElementOpacity(theme.AccentColor.WithOpacity(0.75)),
            strokeWidth: 1.25f,
            squircle: true);

        if (_dragCandidateColumn.Header.Length > 0 && ghostRect.Width > 16f)
        {
            MacTextStyle ghostStyle = theme.Typography.GetStyle(
                MacTypographyRole.Subheadline,
                ApplyElementOpacity(theme.LabelColor),
                MacTextAlignment.Center) with
            {
                FontSize = 11.5f,
                Weight = MacFontWeight.SemiBold,
                VerticalAlignment = MacVerticalAlignment.Center,
                Trimming = MacTextTrimming.CharacterEllipsis
            };
            canvas.DrawText(_dragCandidateColumn.Header, ghostRect.Deflate(new MacThickness(8f, 0f)), ghostStyle);
        }
    }

    private void RenderHorizontalScrollIndicator(IMacCanvas canvas, MacTheme theme, MacRect bodyRect)
    {
        if (!TryGetHorizontalScrollBarMetrics(out MacRect trackHitRect, out MacRect thumbHitRect, out _))
            return;

        bool active = _isDraggingHorizontalScrollBar || _isHoveringHorizontalScrollBar;
        if (active)
        {
            MacColor trackColor = theme.IsDark
                ? MacColor.FromRgba(255, 255, 255, 0.08)
                : MacColor.FromRgba(0, 0, 0, 0.06);
            canvas.DrawRoundRect(
                new MacRect(trackHitRect.Left, bodyRect.Bottom - 9.5f, trackHitRect.Width, 8f),
                new MacCornerRadius(4f),
                new MacSolidBrush(ApplyElementOpacity(trackColor)),
                squircle: false);
        }

        float thumbH = active ? 6f : 4.5f;
        float thumbY = bodyRect.Bottom - (active ? 8.5f : 6.5f);
        double thumbAlpha = _isDraggingHorizontalScrollBar
            ? (theme.IsDark ? 0.62 : 0.56)
            : _isHoveringHorizontalScrollBar
                ? (theme.IsDark ? 0.46 : 0.40)
                : (theme.IsDark ? 0.28 : 0.24);

        MacColor thumbColor = theme.IsDark
            ? MacColor.FromRgba(255, 255, 255, thumbAlpha)
            : MacColor.FromRgba(0, 0, 0, thumbAlpha);

        canvas.DrawRoundRect(
            new MacRect(thumbHitRect.X, thumbY, thumbHitRect.Width, thumbH),
            new MacCornerRadius(thumbH * 0.5f),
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
        string message = HasAnyActiveFilter()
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

    private void DrawSortOrderBadge(
        IMacCanvas canvas,
        MacTheme theme,
        float centerX,
        float centerY,
        int oneBasedOrder,
        MacColor accentColor)
    {
        const float size = 14f;
        MacRect pill = new(centerX - size * 0.5f, centerY - size * 0.5f, size, size);
        MacColor bg = ApplyElementOpacity(theme.AccentColor.WithOpacity(theme.IsDark ? 0.28 : 0.16));
        canvas.DrawRoundRect(pill, new MacCornerRadius(size * 0.5f), new MacSolidBrush(bg), squircle: false);

        MacTextStyle badgeStyle = theme.Typography.GetStyle(
            MacTypographyRole.Caption2,
            accentColor,
            MacTextAlignment.Center) with
        {
            FontSize = 9.5f,
            Weight = MacFontWeight.SemiBold,
            VerticalAlignment = MacVerticalAlignment.Center,
            Trimming = MacTextTrimming.None
        };
        canvas.DrawText(oneBasedOrder.ToString(CultureInfo.InvariantCulture), pill, badgeStyle);
    }

    private static void DrawFilterIcon(IMacCanvas canvas, float centerX, float centerY, MacColor color)
    {
        // Miniature crisp macOS funnel glyph (9x8 DIP)
        var funnel = new MacVectorPath()
            .MoveTo(centerX - 4.2f, centerY - 3.6f)
            .LineTo(centerX + 4.2f, centerY - 3.6f)
            .LineTo(centerX + 1.1f, centerY + 0.2f)
            .LineTo(centerX + 1.1f, centerY + 3.6f)
            .LineTo(centerX - 1.1f, centerY + 2.6f)
            .LineTo(centerX - 1.1f, centerY + 0.2f)
            .Close();

        canvas.DrawPath(funnel, new MacSolidBrush(color));
    }

    private void HandleEditingKeyDown(MacKeyEventArgs e)
    {
        if (_imeCompositionText.Length > 0)
        {
            e.Handled = true;
            return;
        }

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

    private void ClearImeCompositionState()
    {
        _imeCompositionText = string.Empty;
        _imeCursorIndex = 0;
    }

    private string BuildEditCompositionDisplay(
        string displayText,
        out int compositionStart,
        out int compositionLength,
        out int visualCaretIndex)
    {
        if (_imeCompositionText.Length == 0 || !IsEditing || !IsEnabled)
        {
            compositionStart = 0;
            compositionLength = 0;
            visualCaretIndex = MathHelper.Clamp(_editCaretIndex, 0, displayText.Length);
            return displayText;
        }

        int insertStart = _editSelection.IsEmpty
            ? MathHelper.Clamp(_editCaretIndex, 0, displayText.Length)
            : MathHelper.Clamp(_editSelection.Start, 0, displayText.Length);
        int insertEnd = _editSelection.IsEmpty
            ? insertStart
            : MathHelper.Clamp(_editSelection.End, insertStart, displayText.Length);

        compositionStart = insertStart;
        compositionLength = _imeCompositionText.Length;
        visualCaretIndex = insertStart + MathHelper.Clamp(_imeCursorIndex, 0, _imeCompositionText.Length);
        return displayText.Substring(0, insertStart) + _imeCompositionText + displayText.Substring(insertEnd);
    }

    private void AdvanceInlineEditCell(int rowIndex, string currentColKey, bool reverse)
    {
        EnsureVisibleColumns();
        if (_viewItems.Count == 0 || _visibleColumns.Count == 0)
            return;

        int currentVisIdx = FindVisibleColumnIndex(currentColKey);
        if (currentVisIdx < 0)
            return;

        int step = reverse ? -1 : 1;
        int r = rowIndex;
        int c = currentVisIdx + step;

        while (r >= 0 && r < _viewItems.Count)
        {
            while (c >= 0 && c < _visibleColumns.Count)
            {
                MacDataGridColumn candidate = _visibleColumns[c];
                if (candidate.IsEditable && !candidate.IsCheckBoxColumn)
                {
                    BeginEdit(r, candidate.Key);
                    return;
                }
                c += step;
            }

            r += step;
            c = reverse ? _visibleColumns.Count - 1 : 0;
        }
    }

    private bool TryBeginEditPrimarySelectedRow()
    {
        EnsureVisibleColumns();
        int rowIndex = _selection.PrimaryIndex;
        if (rowIndex < 0 || rowIndex >= _viewItems.Count)
            return false;

        for (int c = 0; c < _visibleColumns.Count; c++)
        {
            MacDataGridColumn col = _visibleColumns[c];
            if (col.IsEditable && !col.IsCheckBoxColumn)
            {
                BeginEdit(rowIndex, col.Key);
                return true;
            }
        }

        return false;
    }

    private bool TryTogglePrimarySelectedCheckBoxRow()
    {
        EnsureVisibleColumns();
        if (!_selection.HasSelection || _viewItems.Count == 0)
            return false;

        MacDataGridColumn? checkCol = null;
        for (int c = 0; c < _visibleColumns.Count; c++)
        {
            if (_visibleColumns[c].IsCheckBoxColumn)
            {
                checkCol = _visibleColumns[c];
                break;
            }
        }

        if (checkCol == null)
            return false;

        int rowIndex = _selection.PrimaryIndex;
        if (rowIndex < 0 || rowIndex >= _viewItems.Count)
        {
            foreach (int idx in _selection.SelectedIndices)
            {
                if (idx >= 0 && idx < _viewItems.Count)
                {
                    rowIndex = idx;
                    break;
                }
            }
        }

        if (rowIndex < 0 || rowIndex >= _viewItems.Count)
            return false;

        ToggleCheckBoxCell(rowIndex, checkCol);
        return true;
    }

    private void ToggleCheckBoxCell(int rowIndex, MacDataGridColumn column)
    {
        if (!IsEnabled || rowIndex < 0 || rowIndex >= _viewItems.Count)
            return;

        object item = _viewItems[rowIndex];
        bool nextValue = !GetCellCheckState(item, column);
        ApplyCellCheckState(item, column, nextValue);
        _summaryDirty = true;
        InvalidateVisual();
        CellEdited?.Invoke(rowIndex, column.Key, nextValue ? bool.TrueString : bool.FalseString);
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
        // Snapshot selected item identities before filtering/sorting so exact logical rows stay selected.
        HashSet<object>? selectedIdentitySet = null;
        object? primaryItem = null;
        int previousSelectedCount = _selection.SelectedCount;
        int previousPrimaryIndex = _selection.PrimaryIndex;

        if (_selection.HasSelection && _viewItems.Count > 0)
        {
            selectedIdentitySet = new HashSet<object>(ObjectReferenceEqualityComparer.Instance);
            if (previousPrimaryIndex >= 0 && previousPrimaryIndex < _viewItems.Count)
                primaryItem = _viewItems[previousPrimaryIndex];

            foreach (int idx in _selection.SelectedIndices)
            {
                if (idx >= 0 && idx < _viewItems.Count)
                    selectedIdentitySet.Add(_viewItems[idx]);
            }
        }

        _viewItems.Clear();
        if (_viewItems.Capacity < _items.Count)
            _viewItems.Capacity = _items.Count;

        bool hasTextFilter = !string.IsNullOrWhiteSpace(_filterText);
        bool hasCustomFilter = _customFilter != null;
        List<ActiveColumnFilter>? columnFilters = CollectActiveColumnFilters();

        if (!hasTextFilter && !hasCustomFilter && columnFilters == null)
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
                if (columnFilters != null && !MatchesColumnFilters(item, columnFilters))
                    continue;
                _viewItems.Add(item);
            }
        }

        if (_viewItems.Count > 1)
        {
            if (_sortDescriptors.Count > 1)
            {
                SortViewItemsMulti(_sortDescriptors);
            }
            else if (_sortDescriptors.Count == 1)
            {
                SortViewItems(_sortDescriptors[0].Column, !_sortDescriptors[0].Ascending);
            }
            else if (_sortDirection != MacSortDirection.None && !string.IsNullOrEmpty(_sortColumnKey))
            {
                MacDataGridColumn? sortCol = FindColumn(_sortColumnKey!);
                if (sortCol != null)
                {
                    SortViewItems(sortCol, _sortDirection == MacSortDirection.Descending);
                }
            }
        }

        _summaryDirty = true;
        _columnsLayoutDirty = true;

        if (selectedIdentitySet != null)
        {
            RestoreSelectionByIdentity(selectedIdentitySet, primaryItem, previousSelectedCount, previousPrimaryIndex);
        }
        else
        {
            _selection.ClampToCount(_viewItems.Count);
        }

        if (_hoveredRowIndex >= _viewItems.Count)
            _hoveredRowIndex = -1;

        if (!Bounds.IsEmpty)
            EnsureColumnLayout(Bounds.Width);

        ClampScrollOffsets();
        SyncScrollBarLayout();
        InvalidateMeasure();
        InvalidateVisual();
    }

    private void RestoreSelectionByIdentity(
        HashSet<object> selectedIdentitySet,
        object? primaryItem,
        int previousSelectedCount,
        int previousPrimaryIndex)
    {
        var remapped = new List<int>();
        int newPrimaryIndex = -1;

        for (int i = 0; i < _viewItems.Count; i++)
        {
            object item = _viewItems[i];
            if (selectedIdentitySet.Contains(item))
            {
                remapped.Add(i);
                if (primaryItem != null && ReferenceEquals(item, primaryItem))
                    newPrimaryIndex = i;
            }
        }

        bool indicesChanged = remapped.Count != previousSelectedCount || newPrimaryIndex != previousPrimaryIndex;
        if (!indicesChanged)
        {
            for (int i = 0; i < remapped.Count; i++)
            {
                if (!_selection.IsSelected(remapped[i]))
                {
                    indicesChanged = true;
                    break;
                }
            }
        }

        _suppressSelectionChanged = true;
        try
        {
            if (remapped.Count == 0)
            {
                _selection.Clear();
            }
            else if (remapped.Count == 1 || _selection.SelectionMode == MacSelectionMode.Single)
            {
                int target = newPrimaryIndex >= 0 ? newPrimaryIndex : remapped[0];
                _selection.Select(target);
            }
            else if (remapped.Count == _viewItems.Count)
            {
                _selection.SelectAll(_viewItems.Count);
            }
            else if (IsContiguousAscending(remapped))
            {
                int first = remapped[0];
                int last = remapped[remapped.Count - 1];
                if (newPrimaryIndex == first)
                    _selection.SelectRange(last, first);
                else
                    _selection.SelectRange(first, last);
            }
            else
            {
                _selection.Clear();
                for (int i = 0; i < remapped.Count; i++)
                {
                    int idx = remapped[i];
                    if (idx != newPrimaryIndex)
                        _selection.Toggle(idx);
                }

                if (newPrimaryIndex >= 0)
                    _selection.Toggle(newPrimaryIndex);
            }
        }
        finally
        {
            _suppressSelectionChanged = false;
        }

        if (indicesChanged)
            SelectionChanged?.Invoke();
    }

    private static bool IsContiguousAscending(List<int> sortedIndices)
    {
        if (sortedIndices.Count <= 1)
            return true;
        return sortedIndices[sortedIndices.Count - 1] - sortedIndices[0] == sortedIndices.Count - 1;
    }

    private List<ActiveColumnFilter>? CollectActiveColumnFilters()
    {
        List<ActiveColumnFilter>? list = null;
        for (int c = 0; c < _columns.Count; c++)
        {
            MacDataGridColumn col = _columns[c];
            if (!col.IsFilterable)
                continue;

            bool hasText = !string.IsNullOrWhiteSpace(col.FilterText);
            Func<object, bool>? predicate = col.FilterPredicate;
            if (!hasText && predicate == null)
                continue;

            list ??= new List<ActiveColumnFilter>(2);
            list.Add(new ActiveColumnFilter(col, hasText ? col.FilterText!.Trim() : null, predicate));
        }

        return list;
    }

    private static bool MatchesColumnFilters(object item, List<ActiveColumnFilter> filters)
    {
        for (int i = 0; i < filters.Count; i++)
        {
            ActiveColumnFilter filter = filters[i];
            if (filter.Predicate != null && !filter.Predicate(item))
                return false;

            if (filter.TrimmedText != null)
            {
                string cellText = GetCellText(item, filter.Column);
                if (cellText.Length == 0 ||
                    cellText.IndexOf(filter.TrimmedText, StringComparison.OrdinalIgnoreCase) < 0)
                {
                    return false;
                }
            }
        }

        return true;
    }

    private bool HasAnyActiveFilter()
    {
        if (!string.IsNullOrWhiteSpace(_filterText) || _customFilter != null)
            return true;

        for (int i = 0; i < _columns.Count; i++)
        {
            if (IsColumnFiltered(_columns[i]))
                return true;
        }

        return false;
    }

    private static bool IsColumnFiltered(MacDataGridColumn column) =>
        column.IsFilterable && (!string.IsNullOrWhiteSpace(column.FilterText) || column.FilterPredicate != null);

    private bool PassesFilters(object item)
    {
        if (_customFilter != null && !_customFilter(item))
            return false;

        if (!string.IsNullOrWhiteSpace(_filterText) && !MatchesTextFilter(item, _filterText!.Trim()))
            return false;

        List<ActiveColumnFilter>? columnFilters = CollectActiveColumnFilters();
        if (columnFilters != null && !MatchesColumnFilters(item, columnFilters))
            return false;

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

    private void SortViewItemsMulti(IReadOnlyList<MacDataGridSortDescriptor> descriptors)
    {
        int count = _viewItems.Count;
        int levelCount = descriptors.Count;
        var descendingFlags = new bool[levelCount];
        var cols = new MacDataGridColumn[levelCount];
        for (int k = 0; k < levelCount; k++)
        {
            cols[k] = descriptors[k].Column;
            descendingFlags[k] = !descriptors[k].Ascending;
        }

        var entries = new MultiSortEntry[count];
        for (int i = 0; i < count; i++)
        {
            object item = _viewItems[i];
            var keys = new object?[levelCount];
            for (int k = 0; k < levelCount; k++)
            {
                keys[k] = GetCellSortValue(item, cols[k]);
            }

            entries[i] = new MultiSortEntry(item, keys, i);
        }

        Array.Sort(entries, new MultiSortEntryComparer(descendingFlags));

        for (int i = 0; i < count; i++)
        {
            _viewItems[i] = entries[i].Item;
        }
    }

    private static string GetCellText(object item, MacDataGridColumn column)
    {
        if (column.ValueSelector != null)
            return column.ValueSelector(item) ?? string.Empty;

        if (column.IsCheckBoxColumn && column.CheckStateSelector != null)
            return column.CheckStateSelector(item) ? bool.TrueString : bool.FalseString;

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
        if (column.IsCheckBoxColumn && column.CheckStateSelector != null)
            return column.CheckStateSelector(item);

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

    private static bool GetCellCheckState(object item, MacDataGridColumn column)
    {
        if (column.CheckStateSelector != null)
            return column.CheckStateSelector(item);

        if (item is MacDataGridRow row && row.TryGetValue(column.Key, out object? raw))
            return CoerceToBool(raw);

        if (item is IReadOnlyDictionary<string, object?> roDict && roDict.TryGetValue(column.Key, out object? rv))
            return CoerceToBool(rv);

        if (item is IDictionary<string, object?> dict && dict.TryGetValue(column.Key, out object? dv))
            return CoerceToBool(dv);

        if (column.ValueSelector != null)
            return CoerceToBool(column.ValueSelector(item));

        if (!string.IsNullOrEmpty(column.Key) && TryGetReflectionPropertyValue(item, column.Key, out object? val))
            return CoerceToBool(val);

        return false;
    }

    private static void ApplyCellCheckState(object item, MacDataGridColumn column, bool isChecked)
    {
        if (column.CheckStateSetter != null)
        {
            column.CheckStateSetter(item, isChecked);
            return;
        }

        if (item is MacDataGridRow row)
        {
            row[column.Key] = isChecked;
            return;
        }

        if (item is IDictionary<string, object?> dict)
        {
            dict[column.Key] = isChecked;
            return;
        }

        if (column.ValueSetter != null)
        {
            column.ValueSetter(item, isChecked ? bool.TrueString : bool.FalseString);
            return;
        }

        if (!string.IsNullOrEmpty(column.Key))
        {
            TrySetReflectionBoolOrPropertyValue(item, column.Key, isChecked);
        }
    }

    private static bool CoerceToBool(object? value)
    {
        if (value == null)
            return false;

        switch (value)
        {
            case bool b:
                return b;
            case string s:
                if (bool.TryParse(s, out bool parsed))
                    return parsed;
                string trimmed = s.Trim();
                return string.Equals(trimmed, "1", StringComparison.Ordinal) ||
                       string.Equals(trimmed, "yes", StringComparison.OrdinalIgnoreCase);
            case int i:
                return i != 0;
            case long l:
                return l != 0L;
            case double d:
                return !double.IsNaN(d) && Math.Abs(d) > double.Epsilon;
            case float f:
                return !float.IsNaN(f) && Math.Abs(f) > float.Epsilon;
            case decimal m:
                return m != 0m;
            default:
                return false;
        }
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

    private static void TrySetReflectionBoolOrPropertyValue(object item, string propertyName, bool newValue)
    {
        if (!TryGetReflectionProperty(item.GetType(), propertyName, out PropertyInfo? prop) ||
            prop == null ||
            !prop.CanWrite)
        {
            return;
        }

        try
        {
            if (prop.PropertyType == typeof(bool) || prop.PropertyType == typeof(bool?) || prop.PropertyType == typeof(object))
            {
                prop.SetValue(item, newValue, null);
                return;
            }

            TrySetReflectionPropertyValue(item, propertyName, newValue ? bool.TrueString : bool.FalseString);
        }
        catch
        {
            // Gracefully degrade under NativeAOT when reflection metadata is unavailable.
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

    private static void AppendSanitizedTsvField(StringBuilder sb, string? value)
    {
        if (string.IsNullOrEmpty(value))
            return;

        string source = value!;
        for (int i = 0; i < source.Length; i++)
        {
            char c = source[i];
            if (c == '\t' || c == '\r' || c == '\n')
                sb.Append(' ');
            else
                sb.Append(c);
        }
    }

    private static void AppendCsvField(StringBuilder sb, string? value)
    {
        if (string.IsNullOrEmpty(value))
            return;

        string source = value!;
        if (source.IndexOfAny(CsvQuoteChars) < 0)
        {
            sb.Append(source);
            return;
        }

        sb.Append('"');
        for (int i = 0; i < source.Length; i++)
        {
            char c = source[i];
            if (c == '"')
                sb.Append("\"\"");
            else
                sb.Append(c);
        }
        sb.Append('"');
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

    private int FindVisibleColumnIndex(string key)
    {
        if (string.IsNullOrEmpty(key))
            return -1;

        EnsureVisibleColumns();
        for (int i = 0; i < _visibleColumns.Count; i++)
        {
            if (string.Equals(_visibleColumns[i].Key, key, StringComparison.Ordinal))
                return i;
        }

        return -1;
    }

    private int FindSortDescriptorIndex(MacDataGridColumn column)
    {
        for (int i = 0; i < _sortDescriptors.Count; i++)
        {
            MacDataGridColumn descCol = _sortDescriptors[i].Column;
            if (ReferenceEquals(descCol, column) ||
                (!string.IsNullOrEmpty(column.Key) && string.Equals(descCol.Key, column.Key, StringComparison.Ordinal)))
            {
                return i;
            }
        }

        return -1;
    }

    private MacDataGridSortDescriptor? FindSortDescriptor(MacDataGridColumn column)
    {
        int idx = FindSortDescriptorIndex(column);
        return idx >= 0 ? _sortDescriptors[idx] : null;
    }

    private void SyncSortStateFromDescriptors()
    {
        for (int i = 0; i < _sortDescriptors.Count; i++)
        {
            _sortDescriptors[i].OrderIndex = i;
        }

        if (_sortDescriptors.Count == 0)
        {
            _sortColumnKey = null;
            _sortDirection = MacSortDirection.None;
        }
        else
        {
            _sortColumnKey = _sortDescriptors[0].Column.Key;
            _sortDirection = _sortDescriptors[0].Direction;
        }
    }

    private void EnsureVisibleColumns()
    {
        if (!_visibleColumnsDirty)
            return;

        _visibleColumns.Clear();
        _visibleColumnDeclIndices.Clear();

        var left = new List<OrderedColumnEntry>();
        var center = new List<OrderedColumnEntry>();
        var right = new List<OrderedColumnEntry>();

        for (int i = 0; i < _columns.Count; i++)
        {
            MacDataGridColumn col = _columns[i];
            if (!col.IsVisible)
            {
                col.ActualWidth = 0f;
                continue;
            }

            int effOrder = col.DisplayIndex >= 0 ? col.DisplayIndex : i;
            int explicitPriority = col.DisplayIndex >= 0 ? 0 : 1;
            var entry = new OrderedColumnEntry(col, i, effOrder, explicitPriority);

            switch (col.FreezePosition)
            {
                case MacDataGridFreezePosition.Left:
                    left.Add(entry);
                    break;
                case MacDataGridFreezePosition.Right:
                    right.Add(entry);
                    break;
                default:
                    center.Add(entry);
                    break;
            }
        }

        left.Sort(OrderedColumnEntry.Compare);
        center.Sort(OrderedColumnEntry.Compare);
        right.Sort(OrderedColumnEntry.Compare);

        for (int i = 0; i < left.Count; i++)
        {
            _visibleColumns.Add(left[i].Column);
            _visibleColumnDeclIndices.Add(left[i].DeclarationIndex);
        }

        for (int i = 0; i < center.Count; i++)
        {
            _visibleColumns.Add(center[i].Column);
            _visibleColumnDeclIndices.Add(center[i].DeclarationIndex);
        }

        for (int i = 0; i < right.Count; i++)
        {
            _visibleColumns.Add(right[i].Column);
            _visibleColumnDeclIndices.Add(right[i].DeclarationIndex);
        }

        _leftFrozenCount = left.Count;
        _scrollableCount = center.Count;
        _rightFrozenCount = right.Count;
        _visibleColumnsDirty = false;
        _columnsLayoutDirty = true;
    }

    private void EnsureColumnLayout(float viewportWidth)
    {
        float normalizedViewport = float.IsNaN(viewportWidth) || float.IsInfinity(viewportWidth) || viewportWidth < 0f
            ? 0f
            : viewportWidth;

        if (!_visibleColumnsDirty && !_columnsLayoutDirty && MathHelper.Approximately(_lastLayoutViewportWidth, normalizedViewport))
            return;

        ResolveColumnWidths(normalizedViewport);
    }

    private void ResolveColumnWidths(float viewportWidth)
    {
        EnsureVisibleColumns();

        int visCount = _visibleColumns.Count;
        EnsureColumnWidthScratch(visCount);

        if (visCount == 0)
        {
            _leftFrozenWidth = 0f;
            _scrollableTotalWidth = 0f;
            _rightFrozenWidth = 0f;
            _totalVisibleColumnsWidth = 0f;
            _columnsLayoutDirty = false;
            _lastLayoutViewportWidth = viewportWidth;
            return;
        }

        float consumedWidth = 0f;
        int starOrFillCount = 0;

        MacTheme? themeCache = null;
        MacTextStyle? headerStyleCache = null;
        MacTextStyle? cellStyleCache = null;

        // Pass 1: Fixed Pixel and Auto-sized columns
        for (int i = 0; i < visCount; i++)
        {
            MacDataGridColumn col = _visibleColumns[i];
            if (col.WidthMode == MacDataGridColumnWidthMode.Pixel)
            {
                float w = col.ResolveWidth();
                _columnWidthsScratch[i] = w;
                consumedWidth += w;
            }
            else if (col.WidthMode == MacDataGridColumnWidthMode.Auto)
            {
                themeCache ??= EffectiveTheme;
                headerStyleCache ??= themeCache.Typography.GetStyle(
                    MacTypographyRole.Subheadline,
                    themeCache.LabelColor,
                    MacTextAlignment.Start) with
                {
                    FontSize = 11.5f,
                    Weight = MacFontWeight.SemiBold,
                    Trimming = MacTextTrimming.None
                };

                float measured = MeasureAutoColumnWidth(col, themeCache, headerStyleCache, ref cellStyleCache);
                float w = col.ClampWidth(measured);
                _columnWidthsScratch[i] = w;
                consumedWidth += w;
            }
            else
            {
                _columnWidthsScratch[i] = 0f;
                starOrFillCount++;
            }
        }

        // Pass 2: Distribute remaining viewport width across Star & Fill columns by StarWeight
        if (starOrFillCount > 0)
        {
            if (viewportWidth <= 0f)
            {
                for (int i = 0; i < visCount; i++)
                {
                    MacDataGridColumn col = _visibleColumns[i];
                    if (col.WidthMode == MacDataGridColumnWidthMode.Star || col.WidthMode == MacDataGridColumnWidthMode.Fill)
                    {
                        _columnWidthsScratch[i] = col.ResolveWidth();
                    }
                }
            }
            else
            {
                float remaining = Math.Max(0f, viewportWidth - consumedWidth);
                var resolved = new bool[visCount];
                for (int i = 0; i < visCount; i++)
                {
                    MacDataGridColumnWidthMode mode = _visibleColumns[i].WidthMode;
                    if (mode != MacDataGridColumnWidthMode.Star && mode != MacDataGridColumnWidthMode.Fill)
                        resolved[i] = true;
                }

                for (int pass = 0; pass <= starOrFillCount; pass++)
                {
                    float totalWeight = 0f;
                    for (int i = 0; i < visCount; i++)
                    {
                        if (!resolved[i])
                            totalWeight += _visibleColumns[i].StarWeight;
                    }

                    if (totalWeight <= 0f)
                        break;

                    bool anyClamped = false;
                    for (int i = 0; i < visCount; i++)
                    {
                        if (resolved[i])
                            continue;

                        MacDataGridColumn col = _visibleColumns[i];
                        float share = remaining * (col.StarWeight / totalWeight);
                        float clamped = col.ClampWidth(share);
                        if (!MathHelper.Approximately(clamped, share))
                        {
                            _columnWidthsScratch[i] = clamped;
                            resolved[i] = true;
                            remaining = Math.Max(0f, remaining - clamped);
                            anyClamped = true;
                        }
                    }

                    if (!anyClamped)
                    {
                        for (int i = 0; i < visCount; i++)
                        {
                            if (resolved[i])
                                continue;

                            MacDataGridColumn col = _visibleColumns[i];
                            float share = remaining * (col.StarWeight / totalWeight);
                            _columnWidthsScratch[i] = col.ClampWidth(share);
                            resolved[i] = true;
                        }
                        break;
                    }
                }
            }
        }

        // Pass 3: Publish ActualWidth & aggregate freeze band totals
        float leftW = 0f;
        float centerW = 0f;
        float rightW = 0f;
        int rightStart = _leftFrozenCount + _scrollableCount;

        for (int i = 0; i < visCount; i++)
        {
            float w = _columnWidthsScratch[i];
            _visibleColumns[i].ActualWidth = w;
            if (i < _leftFrozenCount)
                leftW += w;
            else if (i < rightStart)
                centerW += w;
            else
                rightW += w;
        }

        _leftFrozenWidth = leftW;
        _scrollableTotalWidth = centerW;
        _rightFrozenWidth = rightW;
        _totalVisibleColumnsWidth = leftW + centerW + rightW;
        _columnsLayoutDirty = false;
        _lastLayoutViewportWidth = viewportWidth;
    }

    private float MeasureAutoColumnWidth(
        MacDataGridColumn column,
        MacTheme theme,
        MacTextStyle headerStyle,
        ref MacTextStyle? cellStyleCache)
    {
        float maxW = CellHorizontalPadding * 2f + 8f;

        if (!string.IsNullOrEmpty(column.Header))
        {
            float headerReserve = CellHorizontalPadding * 2f + (column.IsSortable ? SortChevronReserveWidth : 0f) + 6f;
            float headerW = MacTextMetrics.MeasureSingleLineWidth(column.Header, headerStyle) + headerReserve;
            if (headerW > maxW)
                maxW = headerW;
        }

        if (column.IsCheckBoxColumn)
            return Math.Max(maxW, 44f);

        int totalRows = _viewItems.Count;
        if (totalRows == 0)
            return maxW;

        cellStyleCache ??= BuildCellTextStyle(theme, theme.LabelColor, MacTextAlignment.Start, false) with
        {
            Trimming = MacTextTrimming.None
        };

        int sampleCount = Math.Min(totalRows, MaxAutoSizeSampleRows);
        int firstVisible = _rowHeight > 0f
            ? MathHelper.Clamp((int)Math.Floor(_scrollOffsetY / _rowHeight), 0, totalRows - 1)
            : 0;
        int startRow = Math.Max(0, Math.Min(firstVisible, totalRows - sampleCount));
        int endRow = startRow + sampleCount;

        for (int r = startRow; r < endRow; r++)
        {
            string text = GetCellText(_viewItems[r], column);
            if (text.Length == 0)
                continue;

            float w = MacTextMetrics.MeasureSingleLineWidth(text, cellStyleCache) + CellHorizontalPadding * 2f + 6f;
            if (w > maxW)
                maxW = w;
        }

        return maxW;
    }

    private void GetFreezeBandRange(MacDataGridFreezePosition position, out int bandStart, out int bandCount)
    {
        switch (position)
        {
            case MacDataGridFreezePosition.Left:
                bandStart = 0;
                bandCount = _leftFrozenCount;
                break;
            case MacDataGridFreezePosition.Right:
                bandStart = _leftFrozenCount + _scrollableCount;
                bandCount = _rightFrozenCount;
                break;
            default:
                bandStart = _leftFrozenCount;
                bandCount = _scrollableCount;
                break;
        }
    }

    private int ComputeColumnDropTargetSlot(MacDataGridColumn column, float pointerX)
    {
        EnsureColumnLayout(Bounds.Width);
        ColumnBandMetrics bands = ComputeBandMetrics(Bounds);
        GetFreezeBandRange(column.FreezePosition, out int bandStart, out int bandCount);
        int bandEnd = bandStart + bandCount;

        for (int i = bandStart; i < bandEnd; i++)
        {
            float colX = GetVisibleColumnX(i, bands);
            float midX = colX + _columnWidthsScratch[i] * 0.5f;
            if (pointerX < midX)
                return i;
        }

        return bandEnd;
    }

    private void CommitColumnBandReorder(
        MacDataGridColumn column,
        int bandStart,
        int bandCount,
        int oldLocalIndex,
        int newLocalIndex)
    {
        var bandCols = new List<MacDataGridColumn>(bandCount);
        for (int i = 0; i < bandCount; i++)
            bandCols.Add(_visibleColumns[bandStart + i]);

        bandCols.RemoveAt(oldLocalIndex);
        bandCols.Insert(newLocalIndex, column);

        _suppressColumnChanged = true;
        try
        {
            for (int i = 0; i < bandCols.Count; i++)
            {
                bandCols[i].DisplayIndex = i;
            }
        }
        finally
        {
            _suppressColumnChanged = false;
        }

        _visibleColumnsDirty = true;
        _columnsLayoutDirty = true;
        if (!Bounds.IsEmpty)
            EnsureColumnLayout(Bounds.Width);

        InvalidateVisual();
        ColumnReordered?.Invoke(column, oldLocalIndex, newLocalIndex);
    }

    private void ResetColumnDragState()
    {
        _dragCandidateColumn = null;
        _dragCandidateVisibleIndex = -1;
        _dragStartX = 0f;
        _dragCurrentX = 0f;
        _dragPressModifiers = MacKeyModifiers.None;
        _isDraggingColumn = false;
        _dragDropTargetVisibleIndex = -1;
    }

    private ColumnBandMetrics ComputeBandMetrics(MacRect bounds)
    {
        float leftStart = bounds.X;
        float centerLeft = leftStart + _leftFrozenWidth;
        float centerRight = Math.Max(centerLeft, bounds.Right - _rightFrozenWidth);
        float centerW = Math.Max(0f, centerRight - centerLeft);
        return new ColumnBandMetrics(
            leftStart,
            _leftFrozenWidth,
            centerLeft,
            centerRight,
            centerW,
            centerRight,
            _rightFrozenWidth);
    }

    private float GetCenterViewportWidth(float viewportWidth) =>
        Math.Max(0f, viewportWidth - _leftFrozenWidth - _rightFrozenWidth);

    private float GetVisibleColumnWidth(int visIndex)
    {
        if (visIndex < 0 || visIndex >= _visibleColumns.Count)
            return 0f;
        return visIndex < _columnWidthsScratch.Length && _columnWidthsScratch[visIndex] > 0f
            ? _columnWidthsScratch[visIndex]
            : _visibleColumns[visIndex].ResolveWidth();
    }

    private float GetVisibleColumnX(int visIndex, ColumnBandMetrics bands)
    {
        int scrollStart = _leftFrozenCount;
        int rightStart = _leftFrozenCount + _scrollableCount;

        if (visIndex < scrollStart)
        {
            float x = bands.LeftFrozenStartX;
            for (int i = 0; i < visIndex; i++)
                x += _columnWidthsScratch[i];
            return x;
        }

        if (visIndex < rightStart)
        {
            float x = bands.CenterClipLeft - _scrollOffsetX;
            for (int i = scrollStart; i < visIndex; i++)
                x += _columnWidthsScratch[i];
            return x;
        }

        float rx = bands.RightFrozenStartX;
        for (int i = rightStart; i < visIndex; i++)
            rx += _columnWidthsScratch[i];
        return rx;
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

    private MacRect ComputeVisibleCellRect(int rowIndex, int visColIndex)
    {
        EnsureColumnLayout(Bounds.Width);
        MacRect bodyRect = GetBodyViewportRect();
        ColumnBandMetrics bands = ComputeBandMetrics(Bounds);
        float x = GetVisibleColumnX(visColIndex, bands);
        float w = GetVisibleColumnWidth(visColIndex);
        float y = (float)(bodyRect.Y + (rowIndex * (double)_rowHeight - _scrollOffsetY));
        return new MacRect(x, y, w, _rowHeight);
    }

    private static MacRect GetInlineEditorTextRect(MacRect cellRect)
    {
        MacRect box = cellRect.Deflate(new MacThickness(3f, 2f));
        return new MacRect(box.X + 7f, box.Y, Math.Max(0f, box.Width - 14f), box.Height);
    }

    private bool TryGetHorizontalScrollBarMetrics(out MacRect trackHitRect, out MacRect thumbHitRect, out float maxScrollX)
    {
        trackHitRect = MacRect.Empty;
        thumbHitRect = MacRect.Empty;
        maxScrollX = MaxScrollOffsetX;

        if (maxScrollX <= 0.5f)
            return false;

        MacRect bodyRect = GetBodyViewportRect();
        if (bodyRect.IsEmpty || bodyRect.Height < HorizontalScrollBarHitHeight + 2f)
            return false;

        float trackW = Math.Max(0f, bodyRect.Width - 18f);
        if (trackW <= 24f)
            return false;

        float centerViewport = Math.Max(1f, GetCenterViewportWidth(Bounds.Width));
        float scrollableExtent = Math.Max(centerViewport, _scrollableTotalWidth);
        float ratio = MathHelper.Clamp(centerViewport / scrollableExtent, 0.08f, 1f);
        float thumbW = MathHelper.Clamp(trackW * ratio, 28f, trackW);
        float t = MathHelper.Clamp(_scrollOffsetX / maxScrollX, 0f, 1f);
        float trackLeft = bodyRect.Left + 4f;
        float thumbX = trackLeft + (trackW - thumbW) * t;
        float hitTop = bodyRect.Bottom - HorizontalScrollBarHitHeight;

        trackHitRect = new MacRect(trackLeft, hitTop, trackW, HorizontalScrollBarHitHeight);
        thumbHitRect = new MacRect(thumbX, hitTop, thumbW, HorizontalScrollBarHitHeight);
        return true;
    }

    private int HitTestRow(MacPoint point)
    {
        MacRect bodyRect = GetBodyViewportRect();
        if (bodyRect.IsEmpty || !bodyRect.Contains(point))
            return -1;

        float contentY = (point.Y - bodyRect.Y) + _scrollOffsetY;
        return MacVirtualizingViewport.ComputeIndexAtOffset(_viewItems.Count, _rowHeight, contentY);
    }

    private int HitTestVisibleColumn(float x)
    {
        EnsureColumnLayout(Bounds.Width);
        int visCount = _visibleColumns.Count;
        if (visCount == 0)
            return -1;

        ColumnBandMetrics bands = ComputeBandMetrics(Bounds);
        int scrollStart = _leftFrozenCount;
        int rightStart = _leftFrozenCount + _scrollableCount;

        // 1. Frozen Left columns get hit-test priority over scrollable middle columns
        if (_leftFrozenCount > 0 && x >= bands.LeftFrozenStartX && x < bands.CenterClipLeft)
        {
            float colX = bands.LeftFrozenStartX;
            for (int c = 0; c < _leftFrozenCount; c++)
            {
                float w = _columnWidthsScratch[c];
                if (x >= colX && x < colX + w)
                    return c;
                colX += w;
            }
        }

        // 2. Frozen Right columns get hit-test priority over scrollable middle columns
        if (_rightFrozenCount > 0 && x >= bands.RightFrozenStartX && x <= Bounds.Right)
        {
            float colX = bands.RightFrozenStartX;
            for (int c = rightStart; c < visCount; c++)
            {
                float w = _columnWidthsScratch[c];
                if (x >= colX && x < colX + w)
                    return c;
                colX += w;
            }
        }

        // 3. Scrollable middle columns clipped strictly to the un-frozen center viewport
        if (_scrollableCount > 0 && x >= bands.CenterClipLeft && x < bands.CenterClipRight)
        {
            float colX = bands.CenterClipLeft - _scrollOffsetX;
            for (int c = scrollStart; c < rightStart; c++)
            {
                float w = _columnWidthsScratch[c];
                if (x >= colX && x < colX + w)
                    return c;
                colX += w;
            }
        }

        return -1;
    }

    private int HitTestHeaderColumn(MacPoint point)
    {
        if (!GetHeaderRect().Contains(point))
            return -1;
        return HitTestVisibleColumn(point.X);
    }

    private int HitTestResizeHandle(MacPoint point, out bool invertDelta)
    {
        invertDelta = false;
        if (!GetHeaderRect().Contains(point))
            return -1;

        EnsureColumnLayout(Bounds.Width);
        int visCount = _visibleColumns.Count;
        if (visCount == 0)
            return -1;

        ColumnBandMetrics bands = ComputeBandMetrics(Bounds);
        int scrollStart = _leftFrozenCount;
        int rightStart = _leftFrozenCount + _scrollableCount;

        // 1. Left frozen column resize handles
        if (_leftFrozenCount > 0)
        {
            float colX = bands.LeftFrozenStartX;
            for (int c = 0; c < _leftFrozenCount; c++)
            {
                float colRight = colX + _columnWidthsScratch[c];
                if (_visibleColumns[c].IsResizable && Math.Abs(point.X - colRight) <= ResizeHandleHalfWidth)
                    return c;
                colX = colRight;
            }
        }

        // 2. Right frozen column resize handles (including left seam of first right-frozen column)
        if (_rightFrozenCount > 0)
        {
            if (_visibleColumns[rightStart].IsResizable &&
                Math.Abs(point.X - bands.RightFrozenStartX) <= ResizeHandleHalfWidth)
            {
                invertDelta = true;
                return rightStart;
            }

            float colX = bands.RightFrozenStartX;
            for (int c = rightStart; c < visCount; c++)
            {
                float colRight = colX + _columnWidthsScratch[c];
                if (_visibleColumns[c].IsResizable && Math.Abs(point.X - colRight) <= ResizeHandleHalfWidth)
                    return c;
                colX = colRight;
            }
        }

        // 3. Scrollable middle column resize handles within visible center band
        if (_scrollableCount > 0 && bands.CenterViewportWidth > 0.5f)
        {
            float colX = bands.CenterClipLeft - _scrollOffsetX;
            for (int c = scrollStart; c < rightStart; c++)
            {
                float colRight = colX + _columnWidthsScratch[c];
                if (_visibleColumns[c].IsResizable &&
                    colRight >= bands.CenterClipLeft - ResizeHandleHalfWidth &&
                    colRight <= bands.CenterClipRight + ResizeHandleHalfWidth &&
                    Math.Abs(point.X - colRight) <= ResizeHandleHalfWidth)
                {
                    return c;
                }
                colX = colRight;
            }
        }

        return -1;
    }

    private void ClearHoverState()
    {
        bool changed = _hoveredRowIndex != -1 ||
                       _hoveredHeaderColumnIndex != -1 ||
                       _hoveredResizeColumnIndex != -1 ||
                       _isHoveringHorizontalScrollBar;
        _hoveredRowIndex = -1;
        _hoveredHeaderColumnIndex = -1;
        _hoveredResizeColumnIndex = -1;
        _isHoveringHorizontalScrollBar = false;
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
        if (_suppressSelectionChanged)
            return;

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
        if (_suppressColumnChanged)
            return;

        _summaryDirty = true;
        _visibleColumnsDirty = true;
        _columnsLayoutDirty = true;

        bool filterChanged = HasColumnFilterChangedAndSync();
        if (IsEditing && !string.IsNullOrEmpty(_editingColumnKey))
        {
            MacDataGridColumn? editingCol = FindColumn(_editingColumnKey!);
            if (editingCol == null || !editingCol.IsVisible || !editingCol.IsEditable || editingCol.IsCheckBoxColumn)
                CancelEdit();
        }

        if (filterChanged)
        {
            CancelEdit();
            RebuildView();
            return;
        }

        if (!Bounds.IsEmpty)
            EnsureColumnLayout(Bounds.Width);

        ClampScrollOffsets();
        InvalidateMeasure();
        InvalidateVisual();
    }

    private bool HasColumnFilterChangedAndSync()
    {
        bool changed = _columnFilterSnapshots.Count != _columns.Count;
        if (changed)
        {
            SyncColumnFilterSnapshots();
            return true;
        }

        for (int i = 0; i < _columns.Count; i++)
        {
            ColumnFilterSnapshot current = CaptureFilterSnapshot(_columns[i]);
            if (!current.Equals(_columnFilterSnapshots[i]))
            {
                _columnFilterSnapshots[i] = current;
                changed = true;
            }
        }

        return changed;
    }

    private void SyncColumnFilterSnapshots()
    {
        _columnFilterSnapshots.Clear();
        for (int i = 0; i < _columns.Count; i++)
        {
            _columnFilterSnapshots.Add(CaptureFilterSnapshot(_columns[i]));
        }
    }

    private static ColumnFilterSnapshot CaptureFilterSnapshot(MacDataGridColumn column) =>
        new(column.IsFilterable, column.FilterText, column.FilterPredicate);

    private static float SanitizePositive(float value, float min, float fallback)
    {
        if (float.IsNaN(value) || float.IsInfinity(value))
            return fallback;
        return Math.Max(min, value);
    }

    /// <inheritdoc />
    public override MacAccessibilityRole GetAccessibilityRole() => MacAccessibilityRole.DataGrid;

    /// <inheritdoc />
    public override string GetAccessibilityName()
    {
        if (!string.IsNullOrEmpty(AccessibilityName))
            return AccessibilityName!;
        if (!string.IsNullOrEmpty(Name))
            return Name!;
        return "Data Grid";
    }

    /// <inheritdoc />
    public override string? GetAccessibilityValue()
    {
        int rowCount = _viewItems.Count;
        int visibleColCount = 0;
        for (int i = 0; i < _columns.Count; i++)
        {
            if (_columns[i].IsVisible)
                visibleColCount++;
        }

        int selectedCount = _selection.SelectedCount;
        string rowsText = rowCount.ToString(CultureInfo.InvariantCulture) + (rowCount == 1 ? " row" : " rows");
        string colsText = visibleColCount.ToString(CultureInfo.InvariantCulture) + (visibleColCount == 1 ? " column" : " columns");
        if (selectedCount > 0)
            return rowsText + ", " + colsText + ", " + selectedCount.ToString(CultureInfo.InvariantCulture) + " selected";

        return rowsText + ", " + colsText;
    }

    private readonly struct ColumnBandMetrics
    {
        public readonly float LeftFrozenStartX;
        public readonly float LeftFrozenWidth;
        public readonly float CenterClipLeft;
        public readonly float CenterClipRight;
        public readonly float CenterViewportWidth;
        public readonly float RightFrozenStartX;
        public readonly float RightFrozenWidth;

        public ColumnBandMetrics(
            float leftFrozenStartX,
            float leftFrozenWidth,
            float centerClipLeft,
            float centerClipRight,
            float centerViewportWidth,
            float rightFrozenStartX,
            float rightFrozenWidth)
        {
            LeftFrozenStartX = leftFrozenStartX;
            LeftFrozenWidth = leftFrozenWidth;
            CenterClipLeft = centerClipLeft;
            CenterClipRight = centerClipRight;
            CenterViewportWidth = centerViewportWidth;
            RightFrozenStartX = rightFrozenStartX;
            RightFrozenWidth = rightFrozenWidth;
        }
    }

    private readonly struct OrderedColumnEntry
    {
        public readonly MacDataGridColumn Column;
        public readonly int DeclarationIndex;
        public readonly int EffectiveOrder;
        public readonly int ExplicitPriority;

        public OrderedColumnEntry(MacDataGridColumn column, int declarationIndex, int effectiveOrder, int explicitPriority)
        {
            Column = column;
            DeclarationIndex = declarationIndex;
            EffectiveOrder = effectiveOrder;
            ExplicitPriority = explicitPriority;
        }

        public static int Compare(OrderedColumnEntry a, OrderedColumnEntry b)
        {
            int orderCmp = a.EffectiveOrder.CompareTo(b.EffectiveOrder);
            if (orderCmp != 0)
                return orderCmp;

            int explicitCmp = a.ExplicitPriority.CompareTo(b.ExplicitPriority);
            if (explicitCmp != 0)
                return explicitCmp;

            return a.DeclarationIndex.CompareTo(b.DeclarationIndex);
        }
    }

    private readonly struct ColumnFilterSnapshot : IEquatable<ColumnFilterSnapshot>
    {
        public readonly bool IsFilterable;
        public readonly string? FilterText;
        public readonly Func<object, bool>? FilterPredicate;

        public ColumnFilterSnapshot(bool isFilterable, string? filterText, Func<object, bool>? filterPredicate)
        {
            IsFilterable = isFilterable;
            FilterText = filterText;
            FilterPredicate = filterPredicate;
        }

        public bool Equals(ColumnFilterSnapshot other) =>
            IsFilterable == other.IsFilterable &&
            string.Equals(FilterText, other.FilterText, StringComparison.Ordinal) &&
            ReferenceEquals(FilterPredicate, other.FilterPredicate);
    }

    private readonly struct ActiveColumnFilter
    {
        public readonly MacDataGridColumn Column;
        public readonly string? TrimmedText;
        public readonly Func<object, bool>? Predicate;

        public ActiveColumnFilter(MacDataGridColumn column, string? trimmedText, Func<object, bool>? predicate)
        {
            Column = column;
            TrimmedText = trimmedText;
            Predicate = predicate;
        }
    }

    private sealed class ObjectReferenceEqualityComparer : IEqualityComparer<object>
    {
        public static readonly ObjectReferenceEqualityComparer Instance = new();

        public new bool Equals(object? x, object? y) => ReferenceEquals(x, y);

        public int GetHashCode(object obj) => RuntimeHelpers.GetHashCode(obj);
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

    private readonly struct MultiSortEntry
    {
        public readonly object Item;
        public readonly object?[] SortKeys;
        public readonly int OriginalIndex;

        public MultiSortEntry(object item, object?[] sortKeys, int originalIndex)
        {
            Item = item;
            SortKeys = sortKeys;
            OriginalIndex = originalIndex;
        }
    }

    private sealed class MultiSortEntryComparer : IComparer<MultiSortEntry>
    {
        private readonly bool[] _descendingFlags;

        public MultiSortEntryComparer(bool[] descendingFlags)
        {
            _descendingFlags = descendingFlags;
        }

        public int Compare(MultiSortEntry x, MultiSortEntry y)
        {
            int count = _descendingFlags.Length;
            for (int k = 0; k < count; k++)
            {
                int cmp = SortEntryComparer.CompareValues(x.SortKeys[k], y.SortKeys[k]);
                if (cmp != 0)
                    return _descendingFlags[k] ? -cmp : cmp;
            }

            // Stable tie-breaker preserves original order
            return x.OriginalIndex.CompareTo(y.OriginalIndex);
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

        internal static int CompareValues(object? a, object? b)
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
