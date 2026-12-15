using System.Globalization;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Animation;
using MacUI.Sharp.Compatibility;
using MacUI.Sharp.Core;
using MacUI.Sharp.Data;
using MacUI.Sharp.Layout;
using MacUI.Sharp.Localization;
using MacUI.Sharp.Primitives;
using MacUI.Sharp.Text;
using MacUI.Sharp.Theme;

namespace MacUI.Sharp.Controls;

/// <summary>
/// Column definition for <see cref="MacTreeDataGrid"/> mapping a <see cref="MacTreeNode.ColumnValues"/>
/// key to a sticky macOS column header, width, horizontal cell alignment, and optional sorting behavior.
/// </summary>
public sealed record MacTreeColumn(
    string Key,
    string Header,
    float Width = 140f,
    MacTextAlignment Alignment = MacTextAlignment.Start)
{
    /// <summary>
    /// Controls whether clicking this column's header toggles hierarchical sibling sorting (default <see langword="true"/>).
    /// </summary>
    public bool IsSortable { get; init; } = true;

    /// <summary>
    /// Optional custom sibling comparator used when sorting by this column.
    /// When <see langword="null"/>, a numeric-aware case-insensitive cell text comparator is used.
    /// </summary>
    public Comparison<MacTreeNode>? SortComparer { get; init; }
}

/// <summary>
/// Authentic Apple macOS Finder List View / Devolutions-inspired hierarchical multi-column tree data grid.
/// Combines a sticky sortable macOS column header, O(1) virtualized alternating rows, hierarchical recursive
/// sibling sorting, ancestor-preserving filtering, single/multi-node selection, async lazy child expansion,
/// <c>F2</c> inline node renaming with IME support, and bidirectional overlay scrollbars.
/// </summary>
public sealed class MacTreeDataGrid : MacElement
{
    private const float RowSelectionInsetX = 4f;
    private const float LeadingEdgePad = 8f;
    private const float DisclosureSlotWidth = 18f;
    private const float IconSize = 14.5f;
    private const float CellPadX = 10f;
    private const float SortChevronReserveWidth = 18f;
    private const float MinColumnWidth = 48f;
    private const float ResizeGripHalfWidth = 4f;

    private readonly List<MacTreeColumn> _columns = new();
    private readonly List<float> _columnWidths = new();
    private readonly List<MacTreeNode> _roots = new();
    private readonly List<MacFlattenedTreeRow> _visibleRows = new();
    private readonly List<ResolvedColumn> _resolvedColumnsScratch = new();
    private readonly Dictionary<MacTreeNode, SpringAnimation> _chevronSprings = new();
    private readonly List<MacTreeNode> _selectedNodes = new();
    private readonly HashSet<MacTreeNode> _selectedSet = new();
    private readonly MacScrollBar _scrollBar;
    private readonly MacScrollBar _horizontalScrollBar;
    private readonly IMacClipboard _fallbackClipboard = new InMemoryClipboard();

    private MacSelectionMode _selectionMode = MacSelectionMode.Single;
    private MacTreeNode? _selectedNode;
    private MacTreeNode? _selectionAnchorNode;

    private float _headerHeight = 32f;
    private float _rowHeight = 28f;
    private float _indentWidth = 18f;
    private bool _alternatingRows = true;
    private bool _showIndentGuides = true;
    private bool _showColumnDividers = true;
    private float _scrollOffsetY;
    private float _scrollOffsetX;
    private string? _filterText;
    private Func<MacTreeNode, bool>? _filterPredicate;
    private string? _emptyText;

    // Inline rename state
    private MacTreeNode? _renamingNode;
    private string _renameOriginalLabel = string.Empty;
    private string _renameText = string.Empty;
    private int _renameCaretIndex;
    private MacTextSelection _renameSelection = MacTextSelection.Empty;
    private float _renameScrollShift;
    private string _renameImeComposition = string.Empty;
    private int _renameImeCursorIndex;
    private double _caretTimer;
    private bool _caretVisible = true;

    // Async lazy-load spinner state
    private int _activeLazyLoads;
    private bool _renderedLoadingSpinner;
    private double _loadingSpinnerAngle;

    // Hover & column resize interaction state
    private int _hoveredRowIndex = -1;
    private int _hoveredChevronRowIndex = -1;
    private int _hoveredHeaderColumnIndex = -1;
    private int _hoveredResizeColumnIndex = -1;
    private int _resizingColumnIndex = -1;
    private float _resizeStartX;
    private float _resizeStartWidth;

    private int _suppressNodeChanged;
    private bool _syncingScrollBars;
    private bool _suppressChildLayoutInvalidation;

    /// <summary>
    /// Raised when <see cref="SelectedNode"/> or the active selection set changes.
    /// </summary>
    public event Action<MacTreeNode?>? SelectionChanged;

    /// <summary>
    /// Raised when <see cref="SelectedNodes"/> changes.
    /// </summary>
    public event Action<IReadOnlyList<MacTreeNode>>? SelectedNodesChanged;

    /// <summary>
    /// Raised when a tree node is expanded or collapsed.
    /// </summary>
    public event Action<MacTreeNode, bool>? NodeExpandedChanged;

    /// <summary>
    /// Raised when a row is activated via double-click or Enter key.
    /// </summary>
    public event Action<MacTreeNode>? NodeActivated;

    /// <summary>
    /// Raised when <see cref="SortColumnIndex"/> or <see cref="SortAscending"/> changes.
    /// </summary>
    public event Action<int, bool>? SortChanged;

    /// <summary>
    /// Raised after an inline rename commits a new <see cref="MacTreeNode.Label"/> value:
    /// <c>(node, oldLabel, newLabel)</c>.
    /// </summary>
    public event Action<MacTreeNode, string, string>? NodeRenamed;

    public MacTreeDataGrid()
    {
        IsFocusable = true;
        ClipToBounds = false;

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

    /// <summary>
    /// Ordered column definitions displayed in the sticky header and row cells.
    /// </summary>
    public IReadOnlyList<MacTreeColumn> Columns => _columns;

    /// <summary>
    /// Top-level root tree nodes.
    /// </summary>
    public IReadOnlyList<MacTreeNode> Roots => _roots;

    /// <summary>
    /// Flattened visible row projection for O(1) virtualized rendering, reflecting active sorting and filtering.
    /// </summary>
    public IReadOnlyList<MacFlattenedTreeRow> VisibleRows => _visibleRows;

    /// <summary>
    /// Selection cardinality mode (<see cref="MacSelectionMode.Single"/>, <see cref="MacSelectionMode.Multiple"/>,
    /// or <see cref="MacSelectionMode.None"/>). Defaults to <see cref="MacSelectionMode.Single"/>.
    /// </summary>
    public MacSelectionMode SelectionMode
    {
        get => _selectionMode;
        set
        {
            if (_selectionMode == value)
                return;

            _selectionMode = value;

            if (_selectionMode == MacSelectionMode.None)
            {
                ClearSelection();
            }
            else if (_selectionMode == MacSelectionMode.Single && _selectedNodes.Count > 1)
            {
                MacTreeNode keep = _selectedNode != null && _selectedSet.Contains(_selectedNode)
                    ? _selectedNode
                    : _selectedNodes[_selectedNodes.Count - 1];

                _selectedNodes.Clear();
                _selectedSet.Clear();
                _selectedNodes.Add(keep);
                _selectedSet.Add(keep);
                _selectedNode = keep;
                _selectionAnchorNode = keep;

                InvalidateVisual();
                RaiseSelectionChanged();
            }
        }
    }

    /// <summary>
    /// Primary currently selected tree node, or <see langword="null"/> when no node is selected.
    /// </summary>
    public MacTreeNode? SelectedNode
    {
        get => _selectedNode;
        set => SelectNode(value);
    }

    /// <summary>
    /// Ordered read-only list of all currently selected tree nodes.
    /// Node identity is preserved across sorting, filtering, expansion, and collapse operations.
    /// </summary>
    public IReadOnlyList<MacTreeNode> SelectedNodes => _selectedNodes;

    /// <summary>
    /// Zero-based index of the currently sorted column, or <c>-1</c> when unsorted.
    /// </summary>
    public int SortColumnIndex { get; private set; } = -1;

    /// <summary>
    /// Indicates whether the active column sort is ascending (<see langword="true"/>) or descending (<see langword="false"/>).
    /// </summary>
    public bool SortAscending { get; private set; } = true;

    /// <summary>
    /// Optional case-insensitive substring filter applied across node labels, subtitles, and all column cells.
    /// Matching nodes and their ancestor paths are revealed in view without mutating stored <see cref="MacTreeNode.IsExpanded"/> flags.
    /// </summary>
    public string? FilterText
    {
        get => _filterText;
        set
        {
            if (string.Equals(_filterText, value, StringComparison.Ordinal))
                return;
            _filterText = value;
            OnFilterChanged();
        }
    }

    /// <summary>
    /// Optional custom predicate filter. When active, nodes satisfying the predicate (and <see cref="FilterText"/> when also set)
    /// plus all of their ancestor nodes are retained and auto-expanded in view without mutating stored <see cref="MacTreeNode.IsExpanded"/> flags.
    /// </summary>
    public Func<MacTreeNode, bool>? FilterPredicate
    {
        get => _filterPredicate;
        set
        {
            if (ReferenceEquals(_filterPredicate, value))
                return;
            _filterPredicate = value;
            OnFilterChanged();
        }
    }

    /// <summary>
    /// Returns <see langword="true"/> while an inline <c>F2</c> rename editor is active.
    /// </summary>
    public bool IsRenaming => _renamingNode != null;

    /// <summary>
    /// Tree node currently being renamed inline, or <see langword="null"/> when idle.
    /// </summary>
    public MacTreeNode? RenamingNode => _renamingNode;

    /// <summary>
    /// Current draft text inside the active inline rename editor, or an empty string when not renaming.
    /// </summary>
    public string RenameText => _renameText;

    /// <summary>
    /// Embedded vertical overlay scrollbar.
    /// </summary>
    public MacScrollBar ScrollBar => _scrollBar;

    /// <summary>
    /// Embedded horizontal overlay scrollbar.
    /// </summary>
    public MacScrollBar HorizontalScrollBar => _horizontalScrollBar;

    /// <summary>
    /// Height of the sticky macOS column header bar in DIP.
    /// </summary>
    public float HeaderHeight
    {
        get => _headerHeight;
        set
        {
            float clamped = Math.Max(22f, value);
            if (MathHelper.Approximately(_headerHeight, clamped))
                return;
            _headerHeight = clamped;
            ClampScrollOffsets();
            InvalidateMeasure();
            InvalidateVisual();
        }
    }

    /// <summary>
    /// Uniform height of each hierarchical data row in DIP.
    /// </summary>
    public float RowHeight
    {
        get => _rowHeight;
        set
        {
            float clamped = Math.Max(20f, value);
            if (MathHelper.Approximately(_rowHeight, clamped))
                return;
            _rowHeight = clamped;
            ClampScrollOffsets();
            InvalidateMeasure();
            InvalidateVisual();
        }
    }

    /// <summary>
    /// Horizontal indentation in DIP applied per nesting depth level in column 0.
    /// </summary>
    public float IndentWidth
    {
        get => _indentWidth;
        set
        {
            float clamped = Math.Max(10f, value);
            if (MathHelper.Approximately(_indentWidth, clamped))
                return;
            _indentWidth = clamped;
            InvalidateVisual();
        }
    }

    /// <summary>
    /// Enables Finder-style alternating row background stripes.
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
    /// Renders subtle vertical hairline indentation guides inside column 0.
    /// </summary>
    public bool ShowIndentGuides
    {
        get => _showIndentGuides;
        set
        {
            if (_showIndentGuides == value)
                return;
            _showIndentGuides = value;
            InvalidateVisual();
        }
    }

    /// <summary>
    /// Renders subtle vertical hairline dividers separating columns across the grid body.
    /// </summary>
    public bool ShowColumnDividers
    {
        get => _showColumnDividers;
        set
        {
            if (_showColumnDividers == value)
                return;
            _showColumnDividers = value;
            InvalidateVisual();
        }
    }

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
    /// Current horizontal scroll offset in DIP.
    /// </summary>
    public float ScrollOffsetX
    {
        get => _scrollOffsetX;
        set => SetScrollOffsetX(value, wakeOverlay: true);
    }

    /// <summary>
    /// Maximum horizontal scroll offset in DIP based on total column width and viewport width.
    /// </summary>
    public float MaxScrollOffsetX => ComputeMaxScrollOffsetX();

    /// <summary>
    /// Exact number of visible rows rendered during the most recent <see cref="OnRender"/> pass.
    /// </summary>
    public int LastRenderedRowCount { get; private set; }

    /// <summary>
    /// Placeholder label rendered when no rows are present.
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

    public override bool IsAcceptingTextInput => IsRenaming && IsEnabled;

    public override bool SupportsInlineImeComposition => IsRenaming && IsEnabled;

    private bool IsFilterActive => !string.IsNullOrWhiteSpace(_filterText) || _filterPredicate != null;

    /// <summary>
    /// Appends a column definition to the grid.
    /// </summary>
    public MacTreeDataGrid AddColumn(MacTreeColumn column)
    {
        if (column == null)
            throw new ArgumentNullException(nameof(column));

        _columns.Add(column);
        _columnWidths.Add(Math.Max(MinColumnWidth, column.Width));
        ClampScrollOffsets();
        InvalidateMeasure();
        InvalidateVisual();
        return this;
    }

    /// <summary>
    /// Creates and appends a <see cref="MacTreeColumn"/> to the grid.
    /// </summary>
    public MacTreeDataGrid AddColumn(
        string key,
        string header,
        float width = 140f,
        MacTextAlignment alignment = MacTextAlignment.Start) =>
        AddColumn(new MacTreeColumn(key, header, width, alignment));

    /// <summary>
    /// Replaces all columns with <paramref name="columns"/>.
    /// </summary>
    public void SetColumns(IEnumerable<MacTreeColumn> columns)
    {
        if (columns == null)
            throw new ArgumentNullException(nameof(columns));

        _columns.Clear();
        _columnWidths.Clear();

        foreach (MacTreeColumn col in columns)
        {
            if (col != null)
            {
                _columns.Add(col);
                _columnWidths.Add(Math.Max(MinColumnWidth, col.Width));
            }
        }

        int effectiveCols = _columns.Count > 0 ? _columns.Count : 1;
        if (SortColumnIndex >= effectiveCols)
        {
            SortColumnIndex = -1;
            SortAscending = true;
            RebuildVisibleRows();
        }

        ClampScrollOffsets();
        InvalidateMeasure();
        InvalidateVisual();
    }

    /// <summary>
    /// Removes all column definitions.
    /// </summary>
    public void ClearColumns()
    {
        _columns.Clear();
        _columnWidths.Clear();
        if (SortColumnIndex > 0)
        {
            SortColumnIndex = -1;
            SortAscending = true;
            RebuildVisibleRows();
        }
        _scrollOffsetX = 0f;
        ClampScrollOffsets();
        InvalidateMeasure();
        InvalidateVisual();
    }

    /// <summary>
    /// Sorts sibling nodes recursively at every tree level by <paramref name="columnIndex"/>
    /// while preserving node expand/collapse state and selected node identity.
    /// Passing <paramref name="ascending"/> as <see langword="null"/> toggles the direction when
    /// already sorting by <paramref name="columnIndex"/>, or sorts ascending for a new column.
    /// </summary>
    public void SortByColumn(int columnIndex, bool? ascending = null)
    {
        if (columnIndex < 0)
        {
            ClearSort();
            return;
        }

        int effectiveColCount = _columns.Count > 0 ? _columns.Count : 1;
        if (columnIndex >= effectiveColCount)
            throw new ArgumentOutOfRangeException(nameof(columnIndex));

        if (IsRenaming)
            CommitRename();

        bool nextAscending = ascending.HasValue
            ? ascending.Value
            : (SortColumnIndex == columnIndex ? !SortAscending : true);

        bool changed = SortColumnIndex != columnIndex || SortAscending != nextAscending;
        SortColumnIndex = columnIndex;
        SortAscending = nextAscending;

        RebuildVisibleRows();
        ClampScrollOffsets();
        InvalidateVisual();

        if (changed)
            SortChanged?.Invoke(SortColumnIndex, SortAscending);
    }

    /// <summary>
    /// Clears active column sorting and restores the natural source ordering of sibling nodes at every tree level.
    /// </summary>
    public void ClearSort()
    {
        if (SortColumnIndex == -1 && SortAscending)
            return;

        if (IsRenaming)
            CommitRename();

        SortColumnIndex = -1;
        SortAscending = true;

        RebuildVisibleRows();
        ClampScrollOffsets();
        InvalidateVisual();
        SortChanged?.Invoke(-1, true);
    }

    /// <summary>
    /// Adds a root node to the hierarchy and rebuilds <see cref="VisibleRows"/>.
    /// </summary>
    public MacTreeDataGrid AddRoot(MacTreeNode root)
    {
        if (root == null)
            throw new ArgumentNullException(nameof(root));

        if (!_roots.Contains(root))
        {
            _roots.Add(root);
            root.TreeChanged += OnNodeTreeChanged;
        }

        RebuildVisibleRows();
        ClampScrollOffsets();
        InvalidateMeasure();
        InvalidateVisual();
        return this;
    }

    /// <summary>
    /// Replaces all root nodes with <paramref name="roots"/> and rebuilds <see cref="VisibleRows"/>.
    /// </summary>
    public void SetRoots(IEnumerable<MacTreeNode> roots)
    {
        if (roots == null)
            throw new ArgumentNullException(nameof(roots));

        if (IsRenaming)
            CancelRename();

        DetachRootSubscriptions();
        _roots.Clear();
        _chevronSprings.Clear();

        foreach (MacTreeNode root in roots)
        {
            if (root != null && !_roots.Contains(root))
            {
                _roots.Add(root);
                root.TreeChanged += OnNodeTreeChanged;
            }
        }

        bool selectionChanged = PruneDetachedSelection();

        _hoveredRowIndex = -1;
        _hoveredChevronRowIndex = -1;
        RebuildVisibleRows();
        ClampScrollOffsets();
        InvalidateMeasure();
        InvalidateVisual();

        if (selectionChanged)
            RaiseSelectionChanged();
    }

    /// <summary>
    /// Clears all root nodes and resets selection.
    /// </summary>
    public void ClearRoots()
    {
        if (IsRenaming)
            CancelRename();

        bool hadSelection = _selectedNodes.Count > 0 || _selectedNode != null;
        DetachRootSubscriptions();
        _roots.Clear();
        _visibleRows.Clear();
        _chevronSprings.Clear();
        _selectedNodes.Clear();
        _selectedSet.Clear();
        _selectedNode = null;
        _selectionAnchorNode = null;
        _hoveredRowIndex = -1;
        _hoveredChevronRowIndex = -1;
        _scrollOffsetY = 0f;
        ClampScrollOffsets();
        InvalidateMeasure();
        InvalidateVisual();

        if (hadSelection)
            RaiseSelectionChanged();
    }

    /// <summary>
    /// Expands <paramref name="node"/> and updates <see cref="VisibleRows"/>.
    /// When <see cref="MacTreeNode.HasUnrealizedChildren"/> is <see langword="true"/> and
    /// <see cref="MacTreeNode.ChildrenLoader"/> is configured, triggers <see cref="MacTreeNode.LoadChildrenAsync"/>.
    /// </summary>
    public void Expand(MacTreeNode node)
    {
        if (node == null)
            throw new ArgumentNullException(nameof(node));
        SetNodeExpandedInternal(node, expanded: true, animate: false, triggerLazyLoad: true);
    }

    /// <summary>
    /// Asynchronously realizes any <see cref="MacTreeNode.HasUnrealizedChildren"/> via
    /// <see cref="MacTreeNode.LoadChildrenAsync"/> and expands <paramref name="node"/>.
    /// </summary>
    public async Task ExpandAsync(MacTreeNode node, CancellationToken cancellationToken = default)
    {
        if (node == null)
            throw new ArgumentNullException(nameof(node));

        if (node.HasUnrealizedChildren && node.ChildrenLoader != null)
        {
            _activeLazyLoads++;
            InvalidateVisual();
            try
            {
                await node.LoadChildrenAsync(cancellationToken);
            }
            finally
            {
                _activeLazyLoads = Math.Max(0, _activeLazyLoads - 1);
                InvalidateVisual();
            }
        }

        if (node.IsExpanded)
        {
            RebuildVisibleRows();
            ClampScrollOffsets();
            InvalidateMeasure();
            InvalidateVisual();
            return;
        }

        SetNodeExpandedInternal(node, expanded: true, animate: false, triggerLazyLoad: false);
    }

    /// <summary>
    /// Collapses <paramref name="node"/> and updates <see cref="VisibleRows"/>.
    /// </summary>
    public void Collapse(MacTreeNode node)
    {
        if (node == null)
            throw new ArgumentNullException(nameof(node));
        SetNodeExpandedInternal(node, expanded: false, animate: false, triggerLazyLoad: false);
    }

    /// <summary>
    /// Toggles expansion of <paramref name="node"/> (triggering lazy loading when expanding an unrealized branch).
    /// </summary>
    public void ToggleExpand(MacTreeNode node)
    {
        if (node == null)
            throw new ArgumentNullException(nameof(node));
        SetNodeExpandedInternal(node, expanded: !node.IsExpanded, animate: false, triggerLazyLoad: true);
    }

    /// <summary>
    /// Expands every realized branch node across the entire tree.
    /// </summary>
    public void ExpandAll()
    {
        SetExpandedAllInternal(expanded: true);
    }

    /// <summary>
    /// Collapses every branch node across the entire tree.
    /// </summary>
    public void CollapseAll()
    {
        SetExpandedAllInternal(expanded: false);
    }

    /// <summary>
    /// Exclusively selects <paramref name="node"/> (or clears selection when <see langword="null"/>).
    /// </summary>
    public void SelectNode(MacTreeNode? node)
    {
        if (node == null)
        {
            ClearSelection();
            return;
        }

        if (_selectionMode == MacSelectionMode.None || !node.IsEnabled)
            return;

        if (_selectedNodes.Count == 1 &&
            ReferenceEquals(_selectedNodes[0], node) &&
            ReferenceEquals(_selectedNode, node))
        {
            _selectionAnchorNode = node;
            return;
        }

        _selectedNodes.Clear();
        _selectedSet.Clear();
        _selectedNodes.Add(node);
        _selectedSet.Add(node);
        _selectedNode = node;
        _selectionAnchorNode = node;

        InvalidateVisual();
        RaiseSelectionChanged();
    }

    /// <summary>
    /// Replaces the current selection with the enabled nodes in <paramref name="nodes"/>.
    /// In <see cref="MacSelectionMode.Single"/>, only the last enabled node is retained.
    /// </summary>
    public void SelectNodes(IEnumerable<MacTreeNode> nodes)
    {
        if (nodes == null)
            throw new ArgumentNullException(nameof(nodes));

        if (_selectionMode == MacSelectionMode.None)
        {
            ClearSelection();
            return;
        }

        var nextList = new List<MacTreeNode>();
        var nextSet = new HashSet<MacTreeNode>();

        foreach (MacTreeNode candidate in nodes)
        {
            if (candidate != null && candidate.IsEnabled && nextSet.Add(candidate))
            {
                nextList.Add(candidate);
            }
        }

        if (_selectionMode == MacSelectionMode.Single && nextList.Count > 1)
        {
            MacTreeNode last = nextList[nextList.Count - 1];
            nextList.Clear();
            nextSet.Clear();
            nextList.Add(last);
            nextSet.Add(last);
        }

        MacTreeNode? nextPrimary = nextList.Count > 0 ? nextList[nextList.Count - 1] : null;
        if (SelectionEquals(nextList, nextPrimary))
            return;

        _selectedNodes.Clear();
        _selectedSet.Clear();
        for (int i = 0; i < nextList.Count; i++)
        {
            _selectedNodes.Add(nextList[i]);
            _selectedSet.Add(nextList[i]);
        }

        _selectedNode = nextPrimary;
        _selectionAnchorNode = nextPrimary;

        InvalidateVisual();
        RaiseSelectionChanged();
    }

    /// <summary>
    /// Toggles selection membership of <paramref name="node"/> (matching <c>Ctrl+Click</c> / <c>Cmd+Click</c> semantics).
    /// </summary>
    public void ToggleNodeSelection(MacTreeNode node)
    {
        if (node == null)
            throw new ArgumentNullException(nameof(node));

        if (_selectionMode == MacSelectionMode.None || !node.IsEnabled)
            return;

        if (_selectionMode == MacSelectionMode.Single)
        {
            if (_selectedSet.Contains(node))
            {
                ClearSelection();
            }
            else
            {
                SelectNode(node);
            }
            return;
        }

        if (_selectedSet.Remove(node))
        {
            _selectedNodes.Remove(node);
            if (ReferenceEquals(_selectedNode, node))
            {
                _selectedNode = _selectedNodes.Count > 0 ? _selectedNodes[_selectedNodes.Count - 1] : null;
            }
            if (_selectedNodes.Count == 0)
            {
                _selectionAnchorNode = null;
            }
        }
        else
        {
            _selectedSet.Add(node);
            _selectedNodes.Add(node);
            _selectedNode = node;
            _selectionAnchorNode = node;
        }

        InvalidateVisual();
        RaiseSelectionChanged();
    }

    /// <summary>
    /// Selects the contiguous visible range of enabled nodes between <paramref name="fromNode"/>
    /// and <paramref name="toNode"/> (matching <c>Shift+Click</c> range selection semantics).
    /// </summary>
    public void SelectRange(MacTreeNode fromNode, MacTreeNode toNode)
    {
        if (toNode == null)
            throw new ArgumentNullException(nameof(toNode));

        if (_selectionMode == MacSelectionMode.None)
            return;

        if (_selectionMode == MacSelectionMode.Single)
        {
            SelectNode(toNode);
            return;
        }

        int toIdx = FindVisibleRowIndex(toNode);
        if (toIdx < 0)
        {
            if (toNode.IsEnabled)
                SelectNode(toNode);
            return;
        }

        int fromIdx = fromNode != null ? FindVisibleRowIndex(fromNode) : -1;
        if (fromIdx < 0)
            fromIdx = toIdx;

        SelectVisibleRange(fromIdx, toIdx, additive: false);
    }

    /// <summary>
    /// Selects all currently visible enabled rows when <see cref="SelectionMode"/> is <see cref="MacSelectionMode.Multiple"/>.
    /// </summary>
    public void SelectAll()
    {
        if (_selectionMode == MacSelectionMode.None || _visibleRows.Count == 0)
            return;

        if (_selectionMode == MacSelectionMode.Single)
        {
            int first = FindNextEnabledRowIndex(0, +1);
            if (first >= 0)
                SelectNode(_visibleRows[first].Node);
            return;
        }

        var nextList = new List<MacTreeNode>(_visibleRows.Count);
        for (int i = 0; i < _visibleRows.Count; i++)
        {
            MacTreeNode node = _visibleRows[i].Node;
            if (node.IsEnabled)
                nextList.Add(node);
        }

        if (nextList.Count == 0)
            return;

        MacTreeNode nextPrimary = _selectedNode != null && _selectedSet.Contains(_selectedNode)
            ? _selectedNode
            : nextList[nextList.Count - 1];

        if (SelectionEquals(nextList, nextPrimary))
            return;

        _selectedNodes.Clear();
        _selectedSet.Clear();
        for (int i = 0; i < nextList.Count; i++)
        {
            _selectedNodes.Add(nextList[i]);
            _selectedSet.Add(nextList[i]);
        }

        _selectedNode = nextPrimary;
        if (_selectionAnchorNode == null)
            _selectionAnchorNode = nextList[0];

        InvalidateVisual();
        RaiseSelectionChanged();
    }

    /// <summary>
    /// Clears all selected nodes.
    /// </summary>
    public void ClearSelection()
    {
        if (_selectedNodes.Count == 0 && _selectedNode == null && _selectionAnchorNode == null)
            return;

        _selectedNodes.Clear();
        _selectedSet.Clear();
        _selectedNode = null;
        _selectionAnchorNode = null;

        InvalidateVisual();
        RaiseSelectionChanged();
    }

    /// <summary>
    /// Returns <see langword="true"/> if <paramref name="node"/> is currently selected.
    /// </summary>
    public bool IsNodeSelected(MacTreeNode? node) => node != null && _selectedSet.Contains(node);

    /// <summary>
    /// Begins interactive inline renaming of <paramref name="node"/> (or the current <see cref="SelectedNode"/>
    /// when <see langword="null"/>) if the node is enabled and <see cref="MacTreeNode.CanRename"/> is <see langword="true"/>.
    /// </summary>
    public bool BeginRename(MacTreeNode? node = null)
    {
        if (!IsEnabled)
            return false;

        MacTreeNode? target = node ?? _selectedNode;
        if (target == null || !target.IsEnabled || !target.CanRename)
            return false;

        if (!ContainsNodeInTree(target))
            return false;

        if (IsRenaming)
        {
            if (ReferenceEquals(_renamingNode, target))
            {
                ResetCaretBlink();
                InvalidateVisual();
                return true;
            }
            CommitRename();
        }

        // Expand collapsed ancestors when unfiltered so the target row is visible for inline editing
        int rowIdx = FindVisibleRowIndex(target);
        if (rowIdx < 0 && !IsFilterActive)
        {
            ExpandAncestorsFor(target);
            rowIdx = FindVisibleRowIndex(target);
        }

        if (rowIdx < 0)
            return false;

        if (_selectionMode != MacSelectionMode.None && !IsNodeSelected(target))
        {
            SelectNode(target);
        }

        EnsureNodeVisible(target);

        // Ensure column 0's rename area is scrolled horizontally into view if currently panned right
        if (_scrollOffsetX > 0f)
        {
            MacFlattenedTreeRow row = _visibleRows[rowIdx];
            float desiredLeft = RowSelectionInsetX + LeadingEdgePad + row.Depth * _indentWidth;
            if (_scrollOffsetX > desiredLeft)
            {
                SetScrollOffsetX(Math.Max(0f, desiredLeft - 12f), wakeOverlay: false);
            }
        }

        _renamingNode = target;
        _renameOriginalLabel = target.Label;
        _renameText = target.Label;
        _renameCaretIndex = _renameText.Length;
        _renameSelection = MacTextSelection.SelectAll(_renameText);
        _renameScrollShift = 0f;
        _renameImeComposition = string.Empty;
        _renameImeCursorIndex = 0;
        ResetCaretBlink();
        InvalidateVisual();
        return true;
    }

    /// <summary>
    /// Commits the active inline rename, updating <see cref="MacTreeNode.Label"/> and raising
    /// <see cref="NodeRenamed"/> when the trimmed label is non-empty and changed.
    /// </summary>
    public bool CommitRename()
    {
        if (_renamingNode == null)
            return false;

        MacTreeNode node = _renamingNode;
        string oldLabel = _renameOriginalLabel;
        string rawDraft = _renameText;

        ClearRenameState();

        if (string.IsNullOrWhiteSpace(rawDraft))
        {
            InvalidateVisual();
            return false;
        }

        string committed = rawDraft.Trim();
        if (!string.Equals(oldLabel, committed, StringComparison.Ordinal))
        {
            node.Label = committed;
            InvalidateVisual();
            NodeRenamed?.Invoke(node, oldLabel, committed);
        }
        else
        {
            InvalidateVisual();
        }

        return true;
    }

    /// <summary>
    /// Aborts the active inline rename without modifying <see cref="MacTreeNode.Label"/> or raising <see cref="NodeRenamed"/>.
    /// </summary>
    public void CancelRename()
    {
        if (_renamingNode == null)
            return;

        ClearRenameState();
        InvalidateVisual();
    }

    /// <summary>
    /// Scrolls vertically as needed so <paramref name="node"/> is visible inside the grid body.
    /// </summary>
    public void EnsureNodeVisible(MacTreeNode node)
    {
        if (node == null)
            return;

        int rowIndex = FindVisibleRowIndex(node);
        if (rowIndex < 0)
            return;

        float bodyH = GetBodyRect().Height;
        if (bodyH <= 0f)
            return;

        float rowTop = MacVirtualizingViewport.ComputeOffsetForIndex(rowIndex, _rowHeight);
        float rowBottom = rowTop + _rowHeight;

        if (rowTop < _scrollOffsetY)
            SetScrollOffset(rowTop, wakeOverlay: true);
        else if (rowBottom > _scrollOffsetY + bodyH)
            SetScrollOffset(rowBottom - bodyH, wakeOverlay: true);
    }

    /// <summary>
    /// Forces a rebuild of <see cref="VisibleRows"/> and refreshes scroll metrics.
    /// </summary>
    public void Refresh()
    {
        RebuildVisibleRows();
        ClampScrollOffsets();
        InvalidateMeasure();
        InvalidateVisual();
    }

    private void OnFilterChanged()
    {
        if (IsRenaming)
            CancelRename();

        RebuildVisibleRows();
        SetScrollOffset(0f, wakeOverlay: false);
        ClampScrollOffsets();
        InvalidateMeasure();
        InvalidateVisual();
    }

    private void OnNodeTreeChanged()
    {
        if (_suppressNodeChanged > 0)
            return;

        if (_renamingNode != null && !ContainsNodeInTree(_renamingNode))
            ClearRenameState();

        bool selectionChanged = PruneDetachedSelection();

        RebuildVisibleRows();
        ClampScrollOffsets();
        InvalidateMeasure();
        InvalidateVisual();

        if (selectionChanged)
            RaiseSelectionChanged();
    }

    private void SetNodeExpandedInternal(MacTreeNode node, bool expanded, bool animate, bool triggerLazyLoad)
    {
        if (expanded && triggerLazyLoad && node.HasUnrealizedChildren && node.ChildrenLoader != null)
        {
            BeginLazyExpand(node, animate);
            return;
        }

        if (node.IsExpanded == expanded)
            return;

        if (animate && CanShowDisclosure(node))
        {
            if (!_chevronSprings.TryGetValue(node, out SpringAnimation? spring))
            {
                spring = new SpringAnimation(MacSprings.Snappy, node.IsExpanded ? 1.0 : 0.0);
                _chevronSprings[node] = spring;
            }
            spring.SetTarget(expanded ? 1.0 : 0.0);
        }
        else
        {
            _chevronSprings.Remove(node);
        }

        _suppressNodeChanged++;
        try
        {
            node.SetExpandedSilent(expanded);
        }
        finally
        {
            _suppressNodeChanged--;
        }

        if (!expanded && _renamingNode != null && !ReferenceEquals(_renamingNode, node) && _renamingNode.IsDescendantOf(node))
        {
            CommitRename();
        }

        RebuildVisibleRows();
        ClampScrollOffsets();
        InvalidateMeasure();
        InvalidateVisual();
        NodeExpandedChanged?.Invoke(node, expanded);
    }

    private void BeginLazyExpand(MacTreeNode node, bool animate)
    {
        if (node.IsLoadingChildren)
            return;

        Task<bool> loadTask = node.LoadChildrenAsync();
        if (loadTask.IsCompleted)
        {
            CompleteLazyExpandSync(node, loadTask, animate);
            return;
        }

        _activeLazyLoads++;
        InvalidateVisual();
        _ = ObserveLazyExpandAsync(node, loadTask, animate);
    }

    private void CompleteLazyExpandSync(MacTreeNode node, Task<bool> loadTask, bool animate)
    {
        if (loadTask.IsFaulted)
        {
            // Observe exception to prevent unobserved task exception teardown
            _ = loadTask.Exception;
            InvalidateVisual();
            return;
        }

        if (loadTask.IsCanceled)
        {
            InvalidateVisual();
            return;
        }

        if (ContainsNodeInTree(node))
        {
            SetNodeExpandedInternal(node, expanded: true, animate: animate, triggerLazyLoad: false);
        }
    }

    private async Task ObserveLazyExpandAsync(MacTreeNode node, Task<bool> loadTask, bool animate)
    {
        bool succeeded = false;
        try
        {
            await loadTask;
            succeeded = true;
        }
        catch (OperationCanceledException)
        {
            succeeded = false;
        }
        catch
        {
            succeeded = false;
        }
        finally
        {
            _activeLazyLoads = Math.Max(0, _activeLazyLoads - 1);
        }

        if (succeeded && ContainsNodeInTree(node))
        {
            if (node.IsExpanded)
            {
                RebuildVisibleRows();
                ClampScrollOffsets();
                InvalidateMeasure();
                InvalidateVisual();
            }
            else
            {
                SetNodeExpandedInternal(node, expanded: true, animate: animate, triggerLazyLoad: false);
            }
        }
        else
        {
            InvalidateVisual();
        }
    }

    private void ExpandAncestorsFor(MacTreeNode node)
    {
        var toExpand = new List<MacTreeNode>();
        MacTreeNode? cursor = node.Parent;
        while (cursor != null)
        {
            if (!cursor.IsExpanded)
                toExpand.Add(cursor);
            cursor = cursor.Parent;
        }

        if (toExpand.Count == 0)
            return;

        _suppressNodeChanged++;
        try
        {
            for (int i = toExpand.Count - 1; i >= 0; i--)
            {
                toExpand[i].SetExpandedSilent(true);
            }
        }
        finally
        {
            _suppressNodeChanged--;
        }

        RebuildVisibleRows();
        ClampScrollOffsets();
        InvalidateMeasure();
        InvalidateVisual();

        for (int i = toExpand.Count - 1; i >= 0; i--)
        {
            NodeExpandedChanged?.Invoke(toExpand[i], true);
        }
    }

    private void SetExpandedAllInternal(bool expanded)
    {
        var changed = new List<MacTreeNode>();
        _chevronSprings.Clear();

        _suppressNodeChanged++;
        try
        {
            for (int i = 0; i < _roots.Count; i++)
            {
                ApplyExpandedRecursive(_roots[i], expanded, changed);
            }
        }
        finally
        {
            _suppressNodeChanged--;
        }

        if (changed.Count == 0)
            return;

        if (!expanded && _renamingNode != null && _renamingNode.Parent != null)
            CommitRename();

        RebuildVisibleRows();
        ClampScrollOffsets();
        InvalidateMeasure();
        InvalidateVisual();

        for (int i = 0; i < changed.Count; i++)
        {
            NodeExpandedChanged?.Invoke(changed[i], expanded);
        }
    }

    private static void ApplyExpandedRecursive(MacTreeNode node, bool expanded, List<MacTreeNode> changed)
    {
        if (node.HasChildren && node.IsExpanded != expanded)
        {
            node.SetExpandedSilent(expanded);
            changed.Add(node);
        }

        IReadOnlyList<MacTreeNode> children = node.Children;
        for (int i = 0; i < children.Count; i++)
        {
            ApplyExpandedRecursive(children[i], expanded, changed);
        }
    }

    private static bool CanShowDisclosure(MacTreeNode node) =>
        node.HasChildren || node.HasUnrealizedChildren || node.IsLoadingChildren;

    private void RebuildVisibleRows()
    {
        _visibleRows.Clear();

        bool hasTextFilter = !string.IsNullOrWhiteSpace(_filterText);
        string query = hasTextFilter ? _filterText!.Trim() : string.Empty;
        Func<MacTreeNode, bool>? predicate = _filterPredicate;
        bool filterActive = hasTextFilter || predicate != null;

        IReadOnlyList<MacTreeNode> orderedRoots = GetOrderedSiblings(_roots);

        if (!filterActive)
        {
            for (int i = 0; i < orderedRoots.Count; i++)
            {
                AppendVisibleUnfiltered(orderedRoots[i], depth: 0);
            }
        }
        else
        {
            for (int i = 0; i < orderedRoots.Count; i++)
            {
                AppendVisibleFiltered(orderedRoots[i], depth: 0, hasTextFilter, query, predicate);
            }
        }

        if (_hoveredRowIndex >= _visibleRows.Count)
        {
            _hoveredRowIndex = -1;
            _hoveredChevronRowIndex = -1;
        }
    }

    private void AppendVisibleUnfiltered(MacTreeNode node, int depth)
    {
        _visibleRows.Add(new MacFlattenedTreeRow(node, depth));
        if (!node.IsExpanded || !node.HasChildren)
            return;

        IReadOnlyList<MacTreeNode> children = GetOrderedSiblings(node.Children);
        for (int i = 0; i < children.Count; i++)
        {
            AppendVisibleUnfiltered(children[i], depth + 1);
        }
    }

    private bool AppendVisibleFiltered(
        MacTreeNode node,
        int depth,
        bool hasTextFilter,
        string query,
        Func<MacTreeNode, bool>? predicate)
    {
        bool selfMatches = MatchesActiveFilter(node, hasTextFilter, query, predicate);
        int insertIndex = _visibleRows.Count;
        _visibleRows.Add(new MacFlattenedTreeRow(node, depth));

        bool anyDescendantMatches = false;
        if (node.HasChildren)
        {
            IReadOnlyList<MacTreeNode> children = GetOrderedSiblings(node.Children);
            for (int i = 0; i < children.Count; i++)
            {
                if (AppendVisibleFiltered(children[i], depth + 1, hasTextFilter, query, predicate))
                    anyDescendantMatches = true;
            }
        }

        if (!selfMatches && !anyDescendantMatches)
        {
            _visibleRows.RemoveAt(insertIndex);
            return false;
        }

        return true;
    }

    private bool MatchesActiveFilter(
        MacTreeNode node,
        bool hasTextFilter,
        string query,
        Func<MacTreeNode, bool>? predicate)
    {
        if (predicate != null && !predicate(node))
            return false;

        if (hasTextFilter && !MatchesFilterText(node, query))
            return false;

        return true;
    }

    private bool MatchesFilterText(MacTreeNode node, string query)
    {
        if (!string.IsNullOrEmpty(node.Label) &&
            node.Label.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0)
        {
            return true;
        }

        if (!string.IsNullOrEmpty(node.Subtitle) &&
            node.Subtitle!.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0)
        {
            return true;
        }

        for (int c = 0; c < _columns.Count; c++)
        {
            string cellValue = node.GetColumnValue(_columns[c].Key);
            if (!string.IsNullOrEmpty(cellValue) &&
                cellValue.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return true;
            }
        }

        if (node.ColumnValues != null)
        {
            foreach (KeyValuePair<string, string> pair in node.ColumnValues)
            {
                if (!string.IsNullOrEmpty(pair.Value) &&
                    pair.Value.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    return true;
                }
            }
        }

        return false;
    }

    private IReadOnlyList<MacTreeNode> GetOrderedSiblings(IReadOnlyList<MacTreeNode> siblings)
    {
        int count = siblings.Count;
        if (SortColumnIndex < 0 || count <= 1)
            return siblings;

        int colIndex = SortColumnIndex;
        MacTreeColumn? sortCol = colIndex >= 0 && colIndex < _columns.Count ? _columns[colIndex] : null;
        Comparison<MacTreeNode>? customComparer = sortCol?.SortComparer;

        var entries = new SortEntry[count];
        for (int i = 0; i < count; i++)
        {
            MacTreeNode node = siblings[i];
            string cellText = customComparer != null ? string.Empty : GetNodeSortCellText(node, colIndex);
            entries[i] = new SortEntry(node, cellText, i);
        }

        Array.Sort(entries, new SortEntryComparer(SortAscending, customComparer));

        var sorted = new MacTreeNode[count];
        for (int i = 0; i < count; i++)
        {
            sorted[i] = entries[i].Node;
        }

        return sorted;
    }

    private string GetNodeSortCellText(MacTreeNode node, int columnIndex)
    {
        if (columnIndex == 0)
            return node.Label ?? string.Empty;

        if (columnIndex > 0 && columnIndex < _columns.Count)
            return node.GetColumnValue(_columns[columnIndex].Key);

        return string.Empty;
    }

    private void SelectVisibleRange(int anchorRowIdx, int targetRowIdx, bool additive)
    {
        if (_visibleRows.Count == 0 || targetRowIdx < 0 || targetRowIdx >= _visibleRows.Count)
            return;

        int safeAnchor = MathHelper.Clamp(anchorRowIdx, 0, _visibleRows.Count - 1);
        int start = Math.Min(safeAnchor, targetRowIdx);
        int end = Math.Max(safeAnchor, targetRowIdx);

        var nextList = new List<MacTreeNode>();
        var nextSet = new HashSet<MacTreeNode>();

        if (additive)
        {
            for (int i = 0; i < _selectedNodes.Count; i++)
            {
                MacTreeNode existing = _selectedNodes[i];
                if (nextSet.Add(existing))
                    nextList.Add(existing);
            }
        }

        MacTreeNode? lastEnabledInRange = null;
        for (int i = start; i <= end; i++)
        {
            MacTreeNode candidate = _visibleRows[i].Node;
            if (candidate.IsEnabled)
            {
                lastEnabledInRange = candidate;
                if (nextSet.Add(candidate))
                    nextList.Add(candidate);
            }
        }

        if (nextList.Count == 0)
            return;

        MacTreeNode targetNode = _visibleRows[targetRowIdx].Node;
        MacTreeNode nextPrimary = targetNode.IsEnabled ? targetNode : (lastEnabledInRange ?? nextList[nextList.Count - 1]);
        MacTreeNode anchorNode = _visibleRows[safeAnchor].Node;

        bool changed = !SelectionEquals(nextList, nextPrimary);
        _selectionAnchorNode = anchorNode;

        if (!changed)
            return;

        _selectedNodes.Clear();
        _selectedSet.Clear();
        for (int i = 0; i < nextList.Count; i++)
        {
            _selectedNodes.Add(nextList[i]);
            _selectedSet.Add(nextList[i]);
        }

        _selectedNode = nextPrimary;
        InvalidateVisual();
        RaiseSelectionChanged();
    }

    private bool SelectionEquals(List<MacTreeNode> nextList, MacTreeNode? nextPrimary)
    {
        if (!ReferenceEquals(_selectedNode, nextPrimary))
            return false;

        if (_selectedNodes.Count != nextList.Count)
            return false;

        for (int i = 0; i < nextList.Count; i++)
        {
            if (!ReferenceEquals(_selectedNodes[i], nextList[i]))
                return false;
        }

        return true;
    }

    private bool PruneDetachedSelection()
    {
        if (_selectedNodes.Count == 0 && _selectedNode == null && _selectionAnchorNode == null)
            return false;

        bool changed = false;

        for (int i = _selectedNodes.Count - 1; i >= 0; i--)
        {
            MacTreeNode candidate = _selectedNodes[i];
            if (!ContainsNodeInTree(candidate))
            {
                _selectedNodes.RemoveAt(i);
                _selectedSet.Remove(candidate);
                changed = true;
            }
        }

        if (_selectedNode != null && !_selectedSet.Contains(_selectedNode))
        {
            _selectedNode = _selectedNodes.Count > 0 ? _selectedNodes[_selectedNodes.Count - 1] : null;
            changed = true;
        }

        if (_selectionAnchorNode != null && !ContainsNodeInTree(_selectionAnchorNode))
        {
            _selectionAnchorNode = _selectedNode;
        }

        return changed;
    }

    private void RaiseSelectionChanged()
    {
        SelectionChanged?.Invoke(_selectedNode);
        SelectedNodesChanged?.Invoke(_selectedNodes);
    }

    private void ClearRenameState()
    {
        _renamingNode = null;
        _renameOriginalLabel = string.Empty;
        _renameText = string.Empty;
        _renameCaretIndex = 0;
        _renameSelection = MacTextSelection.Empty;
        _renameScrollShift = 0f;
        _renameImeComposition = string.Empty;
        _renameImeCursorIndex = 0;
    }

    private void ResetCaretBlink()
    {
        _caretTimer = 0d;
        _caretVisible = true;
    }

    private IMacClipboard ResolveClipboard() =>
        MacInputHelpers.ResolveClipboard(this, _fallbackClipboard);

    private void InsertRenameText(string text)
    {
        if (string.IsNullOrEmpty(text))
            return;

        string next = _renameSelection.ReplaceSelection(_renameText, text, out int newCaret);
        ApplyRenameReplacement(next, newCaret);
    }

    private void ApplyRenameReplacement(string nextText, int newCaret)
    {
        _renameText = nextText;
        _renameCaretIndex = MathHelper.Clamp(newCaret, 0, _renameText.Length);
        _renameSelection = MacTextSelection.CaretAt(_renameCaretIndex);
        if (_renameText.Length == 0)
            _renameScrollShift = 0f;
        ResetCaretBlink();
        InvalidateVisual();
    }

    private void DetachRootSubscriptions()
    {
        for (int i = 0; i < _roots.Count; i++)
        {
            _roots[i].TreeChanged -= OnNodeTreeChanged;
        }
    }

    private bool ContainsNodeInTree(MacTreeNode target)
    {
        MacTreeNode cursor = target;
        while (cursor.Parent != null)
            cursor = cursor.Parent;
        return _roots.Contains(cursor);
    }

    private int FindVisibleRowIndex(MacTreeNode? node)
    {
        if (node == null)
            return -1;

        for (int i = 0; i < _visibleRows.Count; i++)
        {
            if (ReferenceEquals(_visibleRows[i].Node, node))
                return i;
        }
        return -1;
    }

    private int FindNearestVisibleRowIndex(MacTreeNode? node)
    {
        MacTreeNode? cursor = node;
        while (cursor != null)
        {
            int idx = FindVisibleRowIndex(cursor);
            if (idx >= 0)
                return idx;
            cursor = cursor.Parent;
        }
        return -1;
    }

    private int FindNextEnabledRowIndex(int startIndex, int direction)
    {
        if (_visibleRows.Count == 0)
            return -1;

        int idx = startIndex;
        while (idx >= 0 && idx < _visibleRows.Count)
        {
            if (_visibleRows[idx].Node.IsEnabled)
                return idx;
            idx += direction;
        }
        return -1;
    }

    private int FindFirstVisibleEnabledChildRow(MacTreeNode parent, int parentRowIdx)
    {
        if (parentRowIdx >= 0 && parentRowIdx + 1 < _visibleRows.Count)
        {
            int parentDepth = _visibleRows[parentRowIdx].Depth;
            for (int i = parentRowIdx + 1; i < _visibleRows.Count; i++)
            {
                if (_visibleRows[i].Depth <= parentDepth)
                    break;

                if (ReferenceEquals(_visibleRows[i].Node.Parent, parent) && _visibleRows[i].Node.IsEnabled)
                    return i;
            }
        }

        IReadOnlyList<MacTreeNode> children = parent.Children;
        for (int i = 0; i < children.Count; i++)
        {
            if (children[i].IsEnabled)
            {
                int idx = FindVisibleRowIndex(children[i]);
                if (idx >= 0)
                    return idx;
            }
        }

        return -1;
    }

    private MacRect GetHeaderRect()
    {
        if (Bounds.IsEmpty)
            return MacRect.Empty;
        float h = Math.Min(_headerHeight, Bounds.Height);
        return new MacRect(Bounds.X, Bounds.Y, Bounds.Width, h);
    }

    private MacRect GetBodyRect()
    {
        if (Bounds.IsEmpty)
            return MacRect.Empty;
        float h = Math.Max(0f, Bounds.Height - _headerHeight);
        return new MacRect(Bounds.X, Bounds.Y + _headerHeight, Bounds.Width, h);
    }

    private float ComputeTotalExtentHeight() => (float)(_visibleRows.Count * (double)_rowHeight);

    private float ComputeTotalColumnsWidth()
    {
        if (_columnWidths.Count == 0)
            return Math.Max(MinColumnWidth, Bounds.Width);

        float total = 0f;
        for (int i = 0; i < _columnWidths.Count; i++)
        {
            total += _columnWidths[i];
        }
        return total;
    }

    private float ComputeMaxScrollOffset()
    {
        float bodyH = GetBodyRect().Height;
        if (bodyH <= 0f)
            return Math.Max(0f, ComputeTotalExtentHeight() - _rowHeight);

        return Math.Max(0f, ComputeTotalExtentHeight() - bodyH);
    }

    private float ComputeMaxScrollOffsetX()
    {
        float viewportW = Bounds.Width;
        if (viewportW <= 0f)
            return 0f;

        return Math.Max(0f, ComputeTotalColumnsWidth() - viewportW);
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
        _syncingScrollBars = true;
        try
        {
            _scrollBar.Offset = _scrollOffsetY;
        }
        finally
        {
            _syncingScrollBars = false;
        }

        if (wakeOverlay)
            _scrollBar.WakeOverlay();
        InvalidateVisual();
    }

    private void SetScrollOffsetX(float value, bool wakeOverlay)
    {
        float safe = float.IsNaN(value) || float.IsInfinity(value) ? 0f : Math.Max(0f, value);
        float clamped = !Bounds.IsEmpty ? MathHelper.Clamp(safe, 0f, ComputeMaxScrollOffsetX()) : safe;
        if (MathHelper.Approximately(_scrollOffsetX, clamped))
        {
            if (wakeOverlay)
                _horizontalScrollBar.WakeOverlay();
            return;
        }

        _scrollOffsetX = clamped;
        _syncingScrollBars = true;
        try
        {
            _horizontalScrollBar.Offset = _scrollOffsetX;
        }
        finally
        {
            _syncingScrollBars = false;
        }

        if (wakeOverlay)
            _horizontalScrollBar.WakeOverlay();
        InvalidateVisual();
    }

    private void ClampScrollOffsets()
    {
        _scrollOffsetY = MathHelper.Clamp(_scrollOffsetY, 0f, ComputeMaxScrollOffset());
        if (!Bounds.IsEmpty)
            _scrollOffsetX = MathHelper.Clamp(_scrollOffsetX, 0f, ComputeMaxScrollOffsetX());
        SyncScrollBarMetricsAndArrange();
    }

    private void SyncScrollBarMetricsAndArrange()
    {
        bool prevSuppress = _suppressChildLayoutInvalidation;
        bool prevSyncing = _syncingScrollBars;
        _suppressChildLayoutInvalidation = true;
        _syncingScrollBars = true;
        try
        {
            float bodyH = GetBodyRect().Height;
            float viewportW = Bounds.Width;

            _scrollBar.ViewportSize = bodyH;
            _scrollBar.ExtentSize = ComputeTotalExtentHeight();
            _scrollBar.Offset = _scrollOffsetY;
            bool verticalVisible = _scrollBar.CanScroll && (Bounds.IsEmpty || bodyH > 16f);
            _scrollBar.IsVisible = verticalVisible;

            _horizontalScrollBar.ViewportSize = viewportW;
            _horizontalScrollBar.ExtentSize = ComputeTotalColumnsWidth();
            _horizontalScrollBar.Offset = _scrollOffsetX;
            bool horizontalVisible = _horizontalScrollBar.CanScroll && (Bounds.IsEmpty || viewportW > 24f);
            _horizontalScrollBar.IsVisible = horizontalVisible;

            if (!Bounds.IsEmpty)
            {
                float cornerClearance = (verticalVisible && horizontalVisible) ? 12f : 0f;
                float bodyTop = Bounds.Top + Math.Min(_headerHeight, Bounds.Height);

                var vBarRect = new MacRect(
                    Bounds.Right - 11f,
                    bodyTop + 3f,
                    10f,
                    Math.Max(0f, Bounds.Bottom - bodyTop - 6f - cornerClearance));
                if (verticalVisible && _scrollBar.IsMeasureDirty)
                    _scrollBar.Measure(vBarRect.Size);
                _scrollBar.Arrange(vBarRect);

                var hBarRect = new MacRect(
                    Bounds.Left + 3f,
                    Bounds.Bottom - 11f,
                    Math.Max(0f, Bounds.Width - 6f - cornerClearance),
                    10f);
                if (horizontalVisible && _horizontalScrollBar.IsMeasureDirty)
                    _horizontalScrollBar.Measure(hBarRect.Size);
                _horizontalScrollBar.Arrange(hBarRect);
            }
        }
        finally
        {
            _syncingScrollBars = prevSyncing;
            _suppressChildLayoutInvalidation = prevSuppress;
        }
    }

    private void OnScrollBarOffsetChanged(float newOffset)
    {
        if (_syncingScrollBars)
            return;

        float clamped = MathHelper.Clamp(newOffset, 0f, ComputeMaxScrollOffset());
        if (MathHelper.Approximately(_scrollOffsetY, clamped))
            return;

        _scrollOffsetY = clamped;
        InvalidateVisual();
    }

    private void OnHorizontalScrollBarOffsetChanged(float newOffset)
    {
        if (_syncingScrollBars)
            return;

        float clamped = MathHelper.Clamp(newOffset, 0f, ComputeMaxScrollOffsetX());
        if (MathHelper.Approximately(_scrollOffsetX, clamped))
            return;

        _scrollOffsetX = clamped;
        InvalidateVisual();
    }

    private readonly struct ResolvedColumn
    {
        public ResolvedColumn(MacTreeColumn definition, float x, float width)
        {
            Definition = definition;
            X = x;
            Width = width;
        }

        public MacTreeColumn Definition { get; }
        public float X { get; }
        public float Width { get; }
        public float Right => X + Width;
    }

    private List<ResolvedColumn> ResolveColumns(float left, float viewportWidth)
    {
        List<ResolvedColumn> result = _resolvedColumnsScratch;
        result.Clear();

        if (_columns.Count == 0)
        {
            result.Add(new ResolvedColumn(
                new MacTreeColumn("Name", MacLocalization.Current.Get("fileDialog.name", "Name"), Math.Max(MinColumnWidth, viewportWidth), MacTextAlignment.Start),
                left,
                Math.Max(0f, viewportWidth)));
            return result;
        }

        if (result.Capacity < _columns.Count)
            result.Capacity = _columns.Count;

        float sumConfigured = 0f;
        for (int i = 0; i < _columnWidths.Count; i++)
        {
            sumConfigured += _columnWidths[i];
        }

        float extraForLast = viewportWidth > sumConfigured ? (viewportWidth - sumConfigured) : 0f;
        float cursorX = left;

        for (int i = 0; i < _columns.Count; i++)
        {
            float w = _columnWidths[i];
            if (i == _columns.Count - 1)
                w += extraForLast;

            result.Add(new ResolvedColumn(_columns[i], cursorX, w));
            cursorX += w;
        }

        return result;
    }

    private int HitTestHeaderResizeGrip(MacPoint point)
    {
        MacRect header = GetHeaderRect();
        if (_columns.Count < 2 || !header.Contains(point))
            return -1;

        List<ResolvedColumn> cols = ResolveColumns(header.X - _scrollOffsetX, header.Width);
        for (int i = 0; i < cols.Count - 1; i++)
        {
            float edgeX = cols[i].Right;
            if (edgeX >= header.Left - ResizeGripHalfWidth &&
                edgeX <= header.Right + ResizeGripHalfWidth &&
                Math.Abs(point.X - edgeX) <= ResizeGripHalfWidth)
            {
                return i;
            }
        }

        return -1;
    }

    private int HitTestHeaderColumn(MacPoint point)
    {
        MacRect header = GetHeaderRect();
        if (!header.Contains(point))
            return -1;

        List<ResolvedColumn> cols = ResolveColumns(header.X - _scrollOffsetX, header.Width);
        for (int i = 0; i < cols.Count; i++)
        {
            if (point.X >= cols[i].X && point.X < cols[i].Right)
                return i;
        }

        return -1;
    }

    private int HitTestRowIndex(MacPoint point)
    {
        MacRect body = GetBodyRect();
        if (body.IsEmpty || !body.Contains(point) || _visibleRows.Count == 0)
            return -1;

        double contentY = (point.Y - body.Y) + (double)_scrollOffsetY;
        if (contentY < 0d)
            return -1;

        int idx = (int)Math.Floor(contentY / (double)_rowHeight);
        return idx >= 0 && idx < _visibleRows.Count ? idx : -1;
    }

    private MacRect GetRowRect(MacRect body, int rowIndex)
    {
        float rowY = (float)(body.Y + (rowIndex * (double)_rowHeight - (double)_scrollOffsetY));
        return new MacRect(body.X, rowY, body.Width, _rowHeight);
    }

    private MacRect GetDisclosureRect(float col0X, MacRect rowRect, int depth)
    {
        float x = col0X + RowSelectionInsetX + LeadingEdgePad + depth * _indentWidth;
        float y = rowRect.Y + (rowRect.Height - DisclosureSlotWidth) * 0.5f;
        return new MacRect(x, y, DisclosureSlotWidth, DisclosureSlotWidth);
    }

    private MacRect ComputeRenameEditorBoxRect(MacRect rowRect, MacFlattenedTreeRow row, ResolvedColumn col0)
    {
        MacRect chevronRect = GetDisclosureRect(col0.X, rowRect, row.Depth);
        float cursorX = chevronRect.Right + 2f;
        if (row.Node.Icon != MacIconGlyph.None)
            cursorX += IconSize + 6f;

        float boxX = cursorX - 4f;
        float boxRight = col0.Right - 4f;
        float boxW = Math.Max(0f, boxRight - boxX);
        float boxH = Math.Max(0f, rowRect.Height - 4f);
        return new MacRect(boxX, rowRect.Y + 2f, boxW, boxH);
    }

    private static MacRect GetRenameEditorTextRect(MacRect editorBox) =>
        new(editorBox.X + 5f, editorBox.Y, Math.Max(0f, editorBox.Width - 10f), editorBox.Height);

    private static MacTextStyle BuildRenameTextStyle(MacTheme theme, MacColor color) =>
        theme.Typography.GetStyle(MacTypographyRole.Body, color, MacTextAlignment.Start) with
        {
            FontSize = 13f,
            Weight = MacFontWeight.Regular,
            VerticalAlignment = MacVerticalAlignment.Center,
            Trimming = MacTextTrimming.None
        };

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

        if (_horizontalScrollBar.IsVisible && _horizontalScrollBar.CanScroll)
        {
            MacElement? hBarHit = _horizontalScrollBar.HitTest(localPoint);
            if (hBarHit != null)
                return hBarHit;
        }

        return this;
    }

    public override void OnPointerMoved(MacPointerEventArgs e)
    {
        if (!IsEnabled)
            return;

        if (_resizingColumnIndex >= 0 && _resizingColumnIndex < _columnWidths.Count)
        {
            float delta = e.Position.X - _resizeStartX;
            float nextW = Math.Max(MinColumnWidth, _resizeStartWidth + delta);
            if (!MathHelper.Approximately(_columnWidths[_resizingColumnIndex], nextW))
            {
                _columnWidths[_resizingColumnIndex] = nextW;
                ClampScrollOffsets();
                InvalidateVisual();
            }
            Cursor = MacCursorType.ResizeHorizontal;
            e.Handled = true;
            return;
        }

        MacRect header = GetHeaderRect();
        if (!header.IsEmpty && header.Contains(e.Position))
        {
            int gripIdx = HitTestHeaderResizeGrip(e.Position);
            int headerColIdx = gripIdx >= 0 ? -1 : HitTestHeaderColumn(e.Position);

            bool visualChanged = _hoveredRowIndex != -1 ||
                                 _hoveredChevronRowIndex != -1 ||
                                 _hoveredResizeColumnIndex != gripIdx ||
                                 _hoveredHeaderColumnIndex != headerColIdx;

            _hoveredRowIndex = -1;
            _hoveredChevronRowIndex = -1;
            _hoveredResizeColumnIndex = gripIdx;
            _hoveredHeaderColumnIndex = headerColIdx;

            if (gripIdx >= 0)
            {
                Cursor = MacCursorType.ResizeHorizontal;
            }
            else if (headerColIdx >= 0 && IsColumnSortable(headerColIdx))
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

        int rowIdx = HitTestRowIndex(e.Position);
        int chevIdx = -1;

        if (rowIdx >= 0)
        {
            MacRect body = GetBodyRect();
            List<ResolvedColumn> cols = ResolveColumns(Bounds.X - _scrollOffsetX, Bounds.Width);
            MacFlattenedTreeRow row = _visibleRows[rowIdx];
            MacRect rowRect = GetRowRect(body, rowIdx);

            bool overRenameBox = IsRenaming &&
                                 ReferenceEquals(row.Node, _renamingNode) &&
                                 ComputeRenameEditorBoxRect(rowRect, row, cols[0]).Contains(e.Position);

            if (overRenameBox)
            {
                Cursor = MacCursorType.IBeam;
            }
            else
            {
                if (CanShowDisclosure(row.Node) &&
                    !row.Node.IsLoadingChildren &&
                    e.Position.X >= Math.Max(body.Left, cols[0].X) &&
                    e.Position.X < Math.Min(body.Right, cols[0].Right) &&
                    GetDisclosureRect(cols[0].X, rowRect, row.Depth).Inflate(2f, 2f).Contains(e.Position))
                {
                    chevIdx = rowIdx;
                }
                Cursor = row.Node.IsEnabled || chevIdx >= 0 ? MacCursorType.Hand : MacCursorType.Arrow;
            }
        }
        else
        {
            Cursor = MacCursorType.Arrow;
        }

        if (_hoveredRowIndex != rowIdx ||
            _hoveredChevronRowIndex != chevIdx ||
            _hoveredHeaderColumnIndex != -1 ||
            _hoveredResizeColumnIndex != -1)
        {
            _hoveredRowIndex = rowIdx;
            _hoveredChevronRowIndex = chevIdx;
            _hoveredHeaderColumnIndex = -1;
            _hoveredResizeColumnIndex = -1;
            InvalidateVisual();
        }
    }

    public override void OnPointerExited(MacPointerEventArgs e)
    {
        if (_resizingColumnIndex >= 0)
            return;

        if (_hoveredRowIndex != -1 ||
            _hoveredChevronRowIndex != -1 ||
            _hoveredHeaderColumnIndex != -1 ||
            _hoveredResizeColumnIndex != -1)
        {
            _hoveredRowIndex = -1;
            _hoveredChevronRowIndex = -1;
            _hoveredHeaderColumnIndex = -1;
            _hoveredResizeColumnIndex = -1;
            InvalidateVisual();
        }
        Cursor = MacCursorType.Arrow;
    }

    public override void OnPointerPressed(MacPointerEventArgs e)
    {
        if (e.Button != MacPointerButton.Left || !IsEnabled)
            return;

        // 1. Sticky column header: resize grip OR sort column toggle
        MacRect header = GetHeaderRect();
        if (!header.IsEmpty && header.Contains(e.Position))
        {
            if (IsRenaming)
                CommitRename();

            int gripIdx = HitTestHeaderResizeGrip(e.Position);
            if (gripIdx >= 0)
            {
                _resizingColumnIndex = gripIdx;
                _resizeStartX = e.Position.X;
                _resizeStartWidth = _columnWidths[gripIdx];
                Cursor = MacCursorType.ResizeHorizontal;
                InvalidateVisual();
                e.Handled = true;
                return;
            }

            int headerColIdx = HitTestHeaderColumn(e.Position);
            if (headerColIdx >= 0 && IsColumnSortable(headerColIdx))
            {
                SortByColumn(headerColIdx);
                e.Handled = true;
                return;
            }

            e.Handled = true;
            return;
        }

        int rowIdx = HitTestRowIndex(e.Position);
        if (rowIdx < 0)
        {
            if (IsRenaming)
                CommitRename();
            return;
        }

        MacRect body = GetBodyRect();
        List<ResolvedColumn> cols = ResolveColumns(Bounds.X - _scrollOffsetX, Bounds.Width);
        MacFlattenedTreeRow row = _visibleRows[rowIdx];
        MacTreeNode node = row.Node;
        MacRect rowRect = GetRowRect(body, rowIdx);

        // 2. Clicking inside active inline rename editor moves caret / word-selects without committing
        if (IsRenaming && ReferenceEquals(node, _renamingNode))
        {
            MacRect editorBox = ComputeRenameEditorBoxRect(rowRect, row, cols[0]);
            if (editorBox.Contains(e.Position))
            {
                MacRect textRect = GetRenameEditorTextRect(editorBox);
                MacTextStyle editStyle = BuildRenameTextStyle(EffectiveTheme, EffectiveTheme.LabelColor);
                float localX = e.Position.X - textRect.X + _renameScrollShift;
                int hitCaret = MacTextMetrics.HitTestCaretIndex(_renameText, localX, editStyle);

                if (e.ClickCount >= 2)
                {
                    _renameSelection = MacInputHelpers.SelectWordRange(_renameText, hitCaret);
                    _renameCaretIndex = _renameSelection.Caret;
                }
                else if (MacInputHelpers.HasShiftModifier(e.Modifiers))
                {
                    _renameSelection = _renameSelection.ExtendTo(hitCaret);
                    _renameCaretIndex = _renameSelection.Caret;
                }
                else
                {
                    _renameCaretIndex = hitCaret;
                    _renameSelection = MacTextSelection.CaretAt(hitCaret);
                }

                ResetCaretBlink();
                InvalidateVisual();
                e.Handled = true;
                return;
            }
        }

        // Clicking outside active inline rename editor commits it cleanly
        if (IsRenaming)
            CommitRename();

        // 3. Disclosure chevron hit (supports both realized and async unrealized children)
        if (CanShowDisclosure(node) &&
            e.Position.X >= Math.Max(body.Left, cols[0].X) &&
            e.Position.X < Math.Min(body.Right, cols[0].Right) &&
            GetDisclosureRect(cols[0].X, rowRect, row.Depth).Inflate(2f, 2f).Contains(e.Position))
        {
            if (!node.IsLoadingChildren && !IsFilterActive)
            {
                SetNodeExpandedInternal(node, !node.IsExpanded, animate: true, triggerLazyLoad: true);
            }
            e.Handled = true;
            return;
        }

        // 4. Row selection (Single / Multiple with Ctrl+Click toggle & Shift+Click range) & double-click activate
        if (node.IsEnabled)
        {
            bool ctrlOrMeta = MacInputHelpers.HasPrimaryShortcutModifier(e.Modifiers);
            bool shift = MacInputHelpers.HasShiftModifier(e.Modifiers);

            if (_selectionMode != MacSelectionMode.None)
            {
                if (shift && _selectionMode == MacSelectionMode.Multiple)
                {
                    int anchorIdx = FindVisibleRowIndex(_selectionAnchorNode);
                    if (anchorIdx < 0)
                        anchorIdx = FindNearestVisibleRowIndex(_selectedNode);
                    if (anchorIdx < 0)
                        anchorIdx = rowIdx;
                    SelectVisibleRange(anchorIdx, rowIdx, additive: ctrlOrMeta);
                }
                else if (ctrlOrMeta)
                {
                    ToggleNodeSelection(node);
                }
                else
                {
                    SelectNode(node);
                }
            }

            EnsureNodeVisible(node);

            if (e.ClickCount >= 2 && !ctrlOrMeta && !shift)
            {
                if (CanShowDisclosure(node) && !node.IsLoadingChildren && !IsFilterActive)
                    SetNodeExpandedInternal(node, !node.IsExpanded, animate: true, triggerLazyLoad: true);
                NodeActivated?.Invoke(node);
            }

            e.Handled = true;
        }
    }

    public override void OnPointerReleased(MacPointerEventArgs e)
    {
        if (_resizingColumnIndex >= 0)
        {
            _resizingColumnIndex = -1;
            int gripIdx = HitTestHeaderResizeGrip(e.Position);
            _hoveredResizeColumnIndex = gripIdx;
            Cursor = gripIdx >= 0 ? MacCursorType.ResizeHorizontal : MacCursorType.Arrow;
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

        if (Math.Abs(horizontalDelta) > 0.001f && ComputeMaxScrollOffsetX() > 0.5f)
        {
            float beforeX = _scrollOffsetX;
            SetScrollOffsetX(_scrollOffsetX - horizontalDelta * 40f, wakeOverlay: false);
            if (!MathHelper.Approximately(beforeX, _scrollOffsetX))
            {
                _horizontalScrollBar.WakeOverlay();
                handled = true;
            }
        }

        // Vertical scroll
        if (!shift && Math.Abs(e.DeltaY) > 0.001f && ComputeMaxScrollOffset() > 0.5f)
        {
            float step = _rowHeight * 1.5f;
            float beforeY = _scrollOffsetY;
            SetScrollOffset(_scrollOffsetY - e.DeltaY * step, wakeOverlay: false);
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
        if (!IsEnabled || !IsRenaming || string.IsNullOrEmpty(e.Text))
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

        _renameImeComposition = string.Empty;
        _renameImeCursorIndex = 0;
        InsertRenameText(filtered.ToString());
        e.Handled = true;
    }

    public override void OnImeComposition(MacImeCompositionEventArgs e)
    {
        if (!IsEnabled || !IsRenaming || e == null)
            return;

        if (e.IsCommitted)
        {
            _renameImeComposition = string.Empty;
            _renameImeCursorIndex = 0;
            string sanitized = MacInputHelpers.SanitizeSingleLineText(e.CompositionText);
            if (sanitized.Length > 0)
            {
                InsertRenameText(sanitized);
            }
            else
            {
                InvalidateVisual();
            }
            e.Handled = true;
            return;
        }

        if (e.IsActive)
        {
            _renameImeComposition = e.CompositionText;
            _renameImeCursorIndex = MathHelper.Clamp(e.CursorIndex, 0, _renameImeComposition.Length);
            ResetCaretBlink();
            InvalidateVisual();
            e.Handled = true;
            return;
        }

        _renameImeComposition = string.Empty;
        _renameImeCursorIndex = 0;
        InvalidateVisual();
        e.Handled = true;
    }

    public override void OnKeyDown(MacKeyEventArgs e)
    {
        if (!IsEnabled)
            return;

        if (IsRenaming)
        {
            HandleRenameKeyDown(e);
            return;
        }

        if (_visibleRows.Count == 0)
        {
            if (e.Key == MacKey.Escape && _selectedNodes.Count > 0)
            {
                ClearSelection();
                e.Handled = true;
            }
            return;
        }

        bool primary = MacInputHelpers.HasPrimaryShortcutModifier(e.Modifiers);
        bool shift = MacInputHelpers.HasShiftModifier(e.Modifiers);

        if (primary && e.Key == MacKey.A && _selectionMode == MacSelectionMode.Multiple)
        {
            SelectAll();
            e.Handled = true;
            return;
        }

        int currentIdx = FindNearestVisibleRowIndex(_selectedNode);

        switch (e.Key)
        {
            case MacKey.Down:
            {
                int nextIdx = currentIdx < 0
                    ? FindNextEnabledRowIndex(0, +1)
                    : FindNextEnabledRowIndex(currentIdx + 1, +1);
                if (nextIdx >= 0)
                    NavigateSelectionToRow(nextIdx, currentIdx, extendRange: shift);
                e.Handled = true;
                break;
            }

            case MacKey.Up:
            {
                int prevIdx = currentIdx < 0
                    ? FindNextEnabledRowIndex(_visibleRows.Count - 1, -1)
                    : FindNextEnabledRowIndex(currentIdx - 1, -1);
                if (prevIdx >= 0)
                    NavigateSelectionToRow(prevIdx, currentIdx, extendRange: shift);
                e.Handled = true;
                break;
            }

            case MacKey.Home:
            {
                int first = FindNextEnabledRowIndex(0, +1);
                if (first >= 0)
                    NavigateSelectionToRow(first, currentIdx, extendRange: shift);
                e.Handled = true;
                break;
            }

            case MacKey.End:
            {
                int last = FindNextEnabledRowIndex(_visibleRows.Count - 1, -1);
                if (last >= 0)
                    NavigateSelectionToRow(last, currentIdx, extendRange: shift);
                e.Handled = true;
                break;
            }

            case MacKey.PageDown:
            {
                int page = Math.Max(1, (int)(GetBodyRect().Height / _rowHeight));
                int target = Math.Min(_visibleRows.Count - 1, (currentIdx < 0 ? 0 : currentIdx) + page);
                int resolved = FindNextEnabledRowIndex(target, -1);
                if (resolved < 0)
                    resolved = FindNextEnabledRowIndex(target, +1);
                if (resolved >= 0)
                    NavigateSelectionToRow(resolved, currentIdx, extendRange: shift);
                e.Handled = true;
                break;
            }

            case MacKey.PageUp:
            {
                int page = Math.Max(1, (int)(GetBodyRect().Height / _rowHeight));
                int target = Math.Max(0, (currentIdx < 0 ? 0 : currentIdx) - page);
                int resolved = FindNextEnabledRowIndex(target, +1);
                if (resolved < 0)
                    resolved = FindNextEnabledRowIndex(target, -1);
                if (resolved >= 0)
                    NavigateSelectionToRow(resolved, currentIdx, extendRange: shift);
                e.Handled = true;
                break;
            }

            case MacKey.Right:
            {
                if (_selectedNode != null && CanShowDisclosure(_selectedNode))
                {
                    if (!_selectedNode.IsExpanded && !IsFilterActive)
                    {
                        if (!_selectedNode.IsLoadingChildren)
                            SetNodeExpandedInternal(_selectedNode, expanded: true, animate: true, triggerLazyLoad: true);
                    }
                    else
                    {
                        int childRow = FindFirstVisibleEnabledChildRow(_selectedNode, currentIdx);
                        if (childRow >= 0)
                        {
                            SelectNode(_visibleRows[childRow].Node);
                            EnsureNodeVisible(_visibleRows[childRow].Node);
                        }
                    }
                    e.Handled = true;
                }
                break;
            }

            case MacKey.Left:
            {
                if (_selectedNode != null)
                {
                    if (CanShowDisclosure(_selectedNode) && _selectedNode.IsExpanded && !IsFilterActive)
                    {
                        SetNodeExpandedInternal(_selectedNode, expanded: false, animate: true, triggerLazyLoad: false);
                        e.Handled = true;
                    }
                    else if (_selectedNode.Parent != null)
                    {
                        MacTreeNode? parent = _selectedNode.Parent;
                        while (parent != null && !parent.IsEnabled)
                            parent = parent.Parent;
                        if (parent != null)
                        {
                            SelectNode(parent);
                            EnsureNodeVisible(parent);
                        }
                        e.Handled = true;
                    }
                }
                break;
            }

            case MacKey.F2:
            {
                if (_selectedNode != null && BeginRename(_selectedNode))
                {
                    e.Handled = true;
                }
                break;
            }

            case MacKey.Enter:
            case MacKey.NumpadEnter:
            {
                if (_selectedNode != null && _selectedNode.IsEnabled)
                {
                    NodeActivated?.Invoke(_selectedNode);
                    e.Handled = true;
                }
                break;
            }

            case MacKey.Escape:
            {
                if (_selectedNodes.Count > 0)
                {
                    ClearSelection();
                    e.Handled = true;
                }
                break;
            }
        }
    }

    private void NavigateSelectionToRow(int targetRowIdx, int currentIdx, bool extendRange)
    {
        if (extendRange && _selectionMode == MacSelectionMode.Multiple)
        {
            int anchorIdx = FindVisibleRowIndex(_selectionAnchorNode);
            if (anchorIdx < 0)
                anchorIdx = currentIdx >= 0 ? currentIdx : targetRowIdx;
            SelectVisibleRange(anchorIdx, targetRowIdx, additive: false);
        }
        else
        {
            SelectNode(_visibleRows[targetRowIdx].Node);
        }

        EnsureNodeVisible(_visibleRows[targetRowIdx].Node);
    }

    private void HandleRenameKeyDown(MacKeyEventArgs e)
    {
        bool primary = MacInputHelpers.HasPrimaryShortcutModifier(e.Modifiers);
        bool shift = MacInputHelpers.HasShiftModifier(e.Modifiers);

        if (primary)
        {
            switch (e.Key)
            {
                case MacKey.A:
                    _renameSelection = MacTextSelection.SelectAll(_renameText);
                    _renameCaretIndex = _renameText.Length;
                    ResetCaretBlink();
                    InvalidateVisual();
                    e.Handled = true;
                    return;

                case MacKey.C:
                    if (!_renameSelection.IsEmpty)
                        ResolveClipboard().SetText(_renameSelection.GetSelectedText(_renameText));
                    e.Handled = true;
                    return;

                case MacKey.X:
                    if (!_renameSelection.IsEmpty)
                    {
                        ResolveClipboard().SetText(_renameSelection.GetSelectedText(_renameText));
                        ApplyRenameReplacement(_renameSelection.ReplaceSelection(_renameText, string.Empty, out int cutCaret), cutCaret);
                    }
                    e.Handled = true;
                    return;

                case MacKey.V:
                    string? clip = ResolveClipboard().GetText();
                    if (!string.IsNullOrEmpty(clip))
                    {
                        string sanitized = MacInputHelpers.SanitizeSingleLineText(clip);
                        if (sanitized.Length > 0)
                            InsertRenameText(sanitized);
                    }
                    e.Handled = true;
                    return;
            }
        }

        switch (e.Key)
        {
            case MacKey.Enter:
            case MacKey.NumpadEnter:
                CommitRename();
                e.Handled = true;
                break;

            case MacKey.Escape:
                CancelRename();
                e.Handled = true;
                break;

            case MacKey.Backspace:
                if (!_renameSelection.IsEmpty)
                {
                    ApplyRenameReplacement(_renameSelection.ReplaceSelection(_renameText, string.Empty, out int newCaret), newCaret);
                }
                else if (_renameCaretIndex > 0 && _renameText.Length > 0)
                {
                    int removeAt = MacInputHelpers.StepPreviousCodePoint(_renameText, _renameCaretIndex);
                    int removeLen = _renameCaretIndex - removeAt;
                    if (removeLen > 0)
                        ApplyRenameReplacement(_renameText.Remove(removeAt, removeLen), removeAt);
                }
                e.Handled = true;
                break;

            case MacKey.Delete:
                if (!_renameSelection.IsEmpty)
                {
                    ApplyRenameReplacement(_renameSelection.ReplaceSelection(_renameText, string.Empty, out int newCaret), newCaret);
                }
                else if (_renameCaretIndex < _renameText.Length)
                {
                    int nextIndex = MacInputHelpers.StepNextCodePoint(_renameText, _renameCaretIndex);
                    int removeLen = nextIndex - _renameCaretIndex;
                    if (removeLen > 0)
                        ApplyRenameReplacement(_renameText.Remove(_renameCaretIndex, removeLen), _renameCaretIndex);
                }
                e.Handled = true;
                break;

            case MacKey.Left:
                if (shift)
                {
                    _renameSelection = _renameSelection.ExtendTo(MacInputHelpers.StepPreviousCodePoint(_renameText, _renameSelection.Caret));
                    _renameCaretIndex = _renameSelection.Caret;
                }
                else if (!_renameSelection.IsEmpty)
                {
                    _renameSelection = _renameSelection.CollapseToStart();
                    _renameCaretIndex = _renameSelection.Caret;
                }
                else
                {
                    _renameCaretIndex = MacInputHelpers.StepPreviousCodePoint(_renameText, _renameCaretIndex);
                    _renameSelection = MacTextSelection.CaretAt(_renameCaretIndex);
                }
                ResetCaretBlink();
                InvalidateVisual();
                e.Handled = true;
                break;

            case MacKey.Right:
                if (shift)
                {
                    _renameSelection = _renameSelection.ExtendTo(MacInputHelpers.StepNextCodePoint(_renameText, _renameSelection.Caret));
                    _renameCaretIndex = _renameSelection.Caret;
                }
                else if (!_renameSelection.IsEmpty)
                {
                    _renameSelection = _renameSelection.CollapseToEnd();
                    _renameCaretIndex = _renameSelection.Caret;
                }
                else
                {
                    _renameCaretIndex = MacInputHelpers.StepNextCodePoint(_renameText, _renameCaretIndex);
                    _renameSelection = MacTextSelection.CaretAt(_renameCaretIndex);
                }
                ResetCaretBlink();
                InvalidateVisual();
                e.Handled = true;
                break;

            case MacKey.Home:
                if (shift)
                {
                    _renameSelection = _renameSelection.ExtendTo(0);
                    _renameCaretIndex = 0;
                }
                else
                {
                    _renameCaretIndex = 0;
                    _renameSelection = MacTextSelection.CaretAt(0);
                }
                ResetCaretBlink();
                InvalidateVisual();
                e.Handled = true;
                break;

            case MacKey.End:
                if (shift)
                {
                    _renameSelection = _renameSelection.ExtendTo(_renameText.Length);
                    _renameCaretIndex = _renameText.Length;
                }
                else
                {
                    _renameCaretIndex = _renameText.Length;
                    _renameSelection = MacTextSelection.CaretAt(_renameText.Length);
                }
                ResetCaretBlink();
                InvalidateVisual();
                e.Handled = true;
                break;
        }
    }

    public override void OnFocusChanged(bool isFocused)
    {
        if (!isFocused && IsRenaming)
        {
            CommitRename();
        }
        InvalidateVisual();
    }

    public override bool HasActiveAnimation =>
        _chevronSprings.Count > 0 ||
        (IsRenaming && IsEnabled) ||
        _activeLazyLoads > 0 ||
        _renderedLoadingSpinner ||
        base.HasActiveAnimation;

    public override double? GetNextAnimationWakeDelaySeconds()
    {
        if (_chevronSprings.Count > 0 || _activeLazyLoads > 0 || _renderedLoadingSpinner)
            return 0.0;

        if (IsRenaming && IsEnabled)
            return ComputePeriodicWakeDelay(_caretTimer, 0.53);

        return base.GetNextAnimationWakeDelaySeconds();
    }

    public override void OnAnimationTick(double deltaTime)
    {
        if (double.IsNaN(deltaTime) || double.IsInfinity(deltaTime) || deltaTime <= 0.0)
            return;

        bool needsFullRepaint = false;

        if (_chevronSprings.Count > 0)
        {
            List<MacTreeNode>? settled = null;

            foreach (KeyValuePair<MacTreeNode, SpringAnimation> pair in _chevronSprings)
            {
                pair.Value.Step(deltaTime);
                needsFullRepaint = true;
                if (pair.Value.IsSettled)
                {
                    settled ??= new List<MacTreeNode>();
                    settled.Add(pair.Key);
                }
            }

            if (settled != null)
            {
                for (int i = 0; i < settled.Count; i++)
                {
                    _chevronSprings.Remove(settled[i]);
                }
            }
        }

        if (_activeLazyLoads > 0 || _renderedLoadingSpinner)
        {
            _loadingSpinnerAngle = (_loadingSpinnerAngle + deltaTime * 360.0) % 360.0;
            needsFullRepaint = true;
        }

        if (IsRenaming && IsEnabled)
        {
            bool prevVisible = _caretVisible;
            _caretTimer += deltaTime;
            if (_caretTimer >= 0.53)
            {
                _caretTimer %= 0.53;
                _caretVisible = !_caretVisible;
            }

            if (prevVisible != _caretVisible && !needsFullRepaint)
                InvalidateCaretVisual();
        }

        if (needsFullRepaint)
            InvalidateVisual();
    }

    public override MacRect? GetImeCaretRect()
    {
        if (!IsFocused || !IsEnabled || !IsRenaming || Bounds.IsEmpty)
            return null;

        int rowIdx = FindVisibleRowIndex(_renamingNode);
        if (rowIdx < 0 || rowIdx >= _visibleRows.Count)
            return null;

        MacRect body = GetBodyRect();
        if (body.IsEmpty)
            return null;

        List<ResolvedColumn> cols = ResolveColumns(Bounds.X - _scrollOffsetX, Bounds.Width);
        MacRect rowRect = GetRowRect(body, rowIdx);
        MacRect editorBox = ComputeRenameEditorBoxRect(rowRect, _visibleRows[rowIdx], cols[0]);
        MacRect textRect = GetRenameEditorTextRect(editorBox);
        if (textRect.IsEmpty)
            return null;

        MacTheme theme = EffectiveTheme;
        MacTextStyle editStyle = BuildRenameTextStyle(theme, ApplyElementOpacity(theme.LabelColor));

        string displayText = _renameImeComposition.Length > 0
            ? _renameText.Substring(0, _renameSelection.Start) + _renameImeComposition + _renameText.Substring(_renameSelection.End)
            : _renameText;
        int visualCaret = _renameImeComposition.Length > 0
            ? _renameSelection.Start + _renameImeCursorIndex
            : _renameCaretIndex;

        int clampedCaret = MathHelper.Clamp(visualCaret, 0, displayText.Length);
        float caretOffsetX = displayText.Length > 0
            ? MacTextMetrics.MeasurePrefixWidth(displayText, clampedCaret, editStyle)
            : 0f;
        float scrollShift = caretOffsetX > textRect.Width - 4f
            ? caretOffsetX - (textRect.Width - 4f)
            : 0f;

        float rawCaretX = MathHelper.Clamp(textRect.X + caretOffsetX - scrollShift, textRect.Left, textRect.Right);
        float caretX = MathHelper.Clamp(rawCaretX, body.Left, body.Right);
        float caretH = Math.Min(Math.Max(1f, textRect.Height - 4f), editStyle.FontSize * 1.24f);
        float rawCaretY = textRect.Y + (textRect.Height - caretH) * 0.5f;
        float caretY = MathHelper.Clamp(rawCaretY, body.Top, Math.Max(body.Top, body.Bottom - caretH));
        return new MacRect(caretX, caretY, 1.5f, Math.Max(1f, caretH));
    }

    protected override MacSize MeasureOverride(MacSize availableSize)
    {
        float colTotalW = 0f;
        for (int i = 0; i < _columnWidths.Count; i++)
        {
            colTotalW += _columnWidths[i];
        }

        float desiredW = colTotalW > 0f ? colTotalW : 460f;
        float w = float.IsInfinity(availableSize.Width) ? desiredW : availableSize.Width;

        float bodyH = Math.Max(_rowHeight, ComputeTotalExtentHeight());
        float totalH = _headerHeight + bodyH;
        float h = float.IsInfinity(availableSize.Height)
            ? Math.Min(360f, totalH)
            : availableSize.Height;

        _scrollBar.Measure(new MacSize(10f, Math.Max(0f, h - _headerHeight - 6f)));
        _horizontalScrollBar.Measure(new MacSize(Math.Max(0f, w - 6f), 10f));
        return new MacSize(w, h);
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

    protected override void ArrangeOverride(MacRect bounds)
    {
        ClampScrollOffsets();
    }

    protected override void OnRender(IMacCanvas canvas)
    {
        LastRenderedRowCount = 0;
        _renderedLoadingSpinner = false;

        if (Bounds.IsEmpty)
            return;

        MacTheme theme = EffectiveTheme;
        float radiusVal = theme.IsLiquidGlass ? 12f : 8f;
        MacCornerRadius containerRadius = new(radiusVal);

        if (IsFocused && IsEnabled && ShowFocusRing)
        {
            MacButtonChrome.DrawFocusRing(
                canvas,
                Bounds,
                radiusVal,
                ApplyElementOpacity(theme.FocusRingColor),
                squircle: true);
        }

        MacColor surfaceBg = theme.IsDark
            ? MacColor.FromRgba(28, 28, 30, 0.92)
            : theme.InputBackground;

        // Clip interior to Squircle container so sticky header & alternating stripes match rounded bezel cleanly
        canvas.Save();
        try
        {
            canvas.ClipRoundRect(Bounds, containerRadius, squircle: true);

            canvas.DrawRect(Bounds, new MacSolidBrush(ApplyElementOpacity(surfaceBg)));

            MacRect headerRect = GetHeaderRect();
            MacRect bodyRect = GetBodyRect();
            List<ResolvedColumn> cols = ResolveColumns(Bounds.X - _scrollOffsetX, Bounds.Width);

            // 1. Render virtualized data rows inside body viewport
            if (!bodyRect.IsEmpty)
            {
                RenderBodyRows(canvas, bodyRect, cols, theme);
            }

            // 2. Active column resize guide hairline across body
            if (_resizingColumnIndex >= 0 && _resizingColumnIndex < cols.Count && !bodyRect.IsEmpty)
            {
                float guideX = cols[_resizingColumnIndex].Right - 0.5f;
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

            // 3. Render sticky macOS Finder column header on top
            if (!headerRect.IsEmpty)
            {
                RenderHeader(canvas, headerRect, cols, theme);
            }
        }
        finally
        {
            canvas.Restore();
        }

        // 4. Outer crisp hairline container border
        MacColor borderColor = IsFocused && IsEnabled
            ? theme.AccentColor.WithOpacity(0.65)
            : theme.BorderMid;

        canvas.DrawRoundRect(
            Bounds,
            containerRadius,
            fill: null,
            stroke: ApplyElementOpacity(borderColor),
            strokeWidth: 1f,
            squircle: true);
    }

    private void RenderHeader(
        IMacCanvas canvas,
        MacRect headerRect,
        List<ResolvedColumn> cols,
        MacTheme theme)
    {
        canvas.Save();
        try
        {
            canvas.ClipRect(headerRect);

            MacColor topColor = theme.IsDark
                ? MacColor.FromRgba(44, 44, 48, 0.98)
                : MacColor.FromRgba(249, 249, 251, 0.98);
            MacColor bottomColor = theme.IsDark
                ? MacColor.FromRgba(36, 36, 40, 0.98)
                : MacColor.FromRgba(242, 242, 246, 0.98);

            canvas.DrawRect(
                headerRect,
                MacLinearGradientBrush.Vertical(ApplyElementOpacity(topColor), ApplyElementOpacity(bottomColor)));

            // Subtle top specular glint
            MacColor topGlint = theme.IsDark
                ? MacColor.FromRgba(255, 255, 255, 0.08)
                : MacColor.FromRgba(255, 255, 255, 0.78);
            canvas.DrawLine(
                new MacPoint(headerRect.Left, headerRect.Top + 0.5f),
                new MacPoint(headerRect.Right, headerRect.Top + 0.5f),
                ApplyElementOpacity(topGlint),
                1f,
                roundCap: false);

            MacColor dividerColor = ApplyElementOpacity(theme.SeparatorColor);
            MacColor accentDividerColor = ApplyElementOpacity(theme.AccentColor);
            MacColor hoverFill = ApplyElementOpacity(theme.IsDark
                ? MacColor.FromRgba(255, 255, 255, 0.06)
                : MacColor.FromRgba(0, 0, 0, 0.04));
            MacColor activeHeaderTextColor = ApplyElementOpacity(theme.LabelColor);
            MacColor defaultHeaderTextColor = ApplyElementOpacity(theme.SecondaryLabelColor);
            MacColor sortChevronColor = ApplyElementOpacity(theme.AccentColor);

            for (int c = 0; c < cols.Count; c++)
            {
                ResolvedColumn col = cols[c];
                if (col.Right < headerRect.Left - 1f || col.X > headerRect.Right + 1f)
                    continue;

                bool isSorted = SortColumnIndex == c;
                bool isHovered = c == _hoveredHeaderColumnIndex && col.Definition.IsSortable;

                if (isHovered)
                {
                    canvas.DrawRect(
                        new MacRect(col.X, headerRect.Y, col.Width, headerRect.Height),
                        new MacSolidBrush(hoverFill));
                }

                float rightPad = isSorted ? SortChevronReserveWidth + 4f : CellPadX;
                MacRect cellRect = new(
                    col.X + CellPadX,
                    headerRect.Y,
                    Math.Max(0f, col.Width - CellPadX - rightPad),
                    headerRect.Height);

                if (!cellRect.IsEmpty && !string.IsNullOrEmpty(col.Definition.Header))
                {
                    MacTextStyle headerStyle = theme.Typography.GetStyle(
                        MacTypographyRole.Subheadline,
                        isSorted ? activeHeaderTextColor : defaultHeaderTextColor,
                        col.Definition.Alignment) with
                    {
                        FontSize = 11.5f,
                        Weight = MacFontWeight.SemiBold,
                        VerticalAlignment = MacVerticalAlignment.Center,
                        Trimming = MacTextTrimming.CharacterEllipsis
                    };

                    canvas.DrawText(col.Definition.Header, cellRect, headerStyle);
                }

                if (isSorted && col.Width >= 24f)
                {
                    DrawSortChevron(canvas, col.Right - 12f, headerRect.CenterY, SortAscending, sortChevronColor);
                }

                if (c < cols.Count - 1)
                {
                    float sepX = col.Right - 0.5f;
                    if (sepX >= headerRect.Left && sepX <= headerRect.Right)
                    {
                        bool isResizeActive = c == _resizingColumnIndex || c == _hoveredResizeColumnIndex;
                        canvas.DrawLine(
                            new MacPoint(sepX, isResizeActive ? headerRect.Top + 3f : headerRect.Top + 6f),
                            new MacPoint(sepX, isResizeActive ? headerRect.Bottom - 3f : headerRect.Bottom - 6f),
                            isResizeActive ? accentDividerColor : dividerColor,
                            isResizeActive ? 1.5f : 1f,
                            roundCap: true);
                    }
                }
            }

            // Bottom hairline separator
            canvas.DrawLine(
                new MacPoint(headerRect.Left, headerRect.Bottom - 0.5f),
                new MacPoint(headerRect.Right, headerRect.Bottom - 0.5f),
                ApplyElementOpacity(theme.SeparatorColor),
                1f,
                roundCap: false);
        }
        finally
        {
            canvas.Restore();
        }
    }

    private void RenderBodyRows(
        IMacCanvas canvas,
        MacRect bodyRect,
        List<ResolvedColumn> cols,
        MacTheme theme)
    {
        bool filterActive = IsFilterActive;

        if (_visibleRows.Count == 0)
        {
            string emptyText = _emptyText ?? (filterActive
                ? MacLocalization.Current.Get("common.noMatchingItems", "No matching items")
                : MacLocalization.Current.Get("common.noItems", "No Items"));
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
                canvas.DrawText(emptyText, bodyRect, emptyStyle);
            }
            return;
        }

        MacVisibleRange range = MacVirtualizingViewport.ComputeFixedHeightRange(
            _visibleRows.Count,
            _rowHeight,
            _scrollOffsetY,
            bodyRect.Height,
            overscan: 2);

        if (range.IsEmpty)
            return;

        float pillRadius = theme.IsLiquidGlass ? 7f : 6f;
        MacCornerRadius pillCorner = new(pillRadius);
        MacColor stripeColor = theme.IsDark
            ? MacColor.FromRgba(255, 255, 255, 0.028)
            : MacColor.FromRgba(0, 0, 0, 0.024);
        MacColor hoverColor = theme.IsDark
            ? MacColor.FromRgba(255, 255, 255, 0.065)
            : MacColor.FromRgba(0, 0, 0, 0.045);
        MacColor colDividerColor = ApplyElementOpacity(theme.IsDark
            ? MacColor.FromRgba(255, 255, 255, 0.05)
            : MacColor.FromRgba(0, 0, 0, 0.05));

        canvas.Save();
        try
        {
            canvas.ClipRect(bodyRect);

            int rendered = 0;
            for (int i = range.StartIndex; i <= range.EndIndex; i++)
            {
                MacFlattenedTreeRow row = _visibleRows[i];
                MacTreeNode node = row.Node;
                MacRect rowRect = GetRowRect(bodyRect, i);
                rendered++;

                bool isSelected = _selectedSet.Contains(node);
                bool isHovered = i == _hoveredRowIndex && node.IsEnabled;
                bool isNodeRenaming = ReferenceEquals(node, _renamingNode);
                float nodeAlpha = node.IsEnabled ? 1f : 0.45f;

                // Row background stripe / hover / Finder accent pill
                if (isSelected)
                {
                    MacRect pillRect = new(
                        rowRect.X + RowSelectionInsetX,
                        rowRect.Y + 1f,
                        Math.Max(0f, rowRect.Width - RowSelectionInsetX * 2f),
                        Math.Max(0f, rowRect.Height - 2f));

                    canvas.DrawRoundRect(
                        pillRect,
                        pillCorner,
                        MacLinearGradientBrush.Vertical(
                            ApplyElementOpacity(theme.AccentLight),
                            ApplyElementOpacity(theme.AccentColor)),
                        squircle: true);

                    MacRect innerRim = pillRect.Deflate(0.75f);
                    if (!innerRim.IsEmpty)
                    {
                        canvas.DrawRoundRect(
                            innerRim,
                            new MacCornerRadius(Math.Max(1f, pillRadius - 0.75f)),
                            fill: null,
                            stroke: ApplyElementOpacity(MacColor.FromRgba(255, 255, 255, 0.18)),
                            strokeWidth: 0.75f,
                            squircle: true);
                    }
                }
                else if (isHovered)
                {
                    MacRect pillRect = new(
                        rowRect.X + RowSelectionInsetX,
                        rowRect.Y + 1f,
                        Math.Max(0f, rowRect.Width - RowSelectionInsetX * 2f),
                        Math.Max(0f, rowRect.Height - 2f));

                    canvas.DrawRoundRect(
                        pillRect,
                        pillCorner,
                        new MacSolidBrush(ApplyElementOpacity(hoverColor)),
                        squircle: true);
                }
                else if (_alternatingRows && (i % 2 == 1))
                {
                    canvas.DrawRect(rowRect, new MacSolidBrush(ApplyElementOpacity(stripeColor)));
                }

                // Column 0: hierarchy (indent guides + disclosure chevron/spinner + icon + label or inline rename)
                ResolvedColumn col0 = cols[0];
                if (col0.Right > bodyRect.Left && col0.X < bodyRect.Right)
                {
                    MacRect col0Clip = new(col0.X, rowRect.Y, Math.Max(0f, col0.Width - 2f), rowRect.Height);
                    if (!col0Clip.IsEmpty)
                    {
                        canvas.Save();
                        try
                        {
                            canvas.ClipRect(col0Clip);

                            if (_showIndentGuides && row.Depth > 0)
                            {
                                MacColor guideColor = isSelected
                                    ? MacColor.FromRgba(255, 255, 255, 0.22)
                                    : theme.IsDark
                                        ? MacColor.FromRgba(255, 255, 255, 0.085)
                                        : MacColor.FromRgba(0, 0, 0, 0.07);
                                MacColor finalGuide = ApplyElementOpacity(guideColor);

                                for (int d = 0; d < row.Depth; d++)
                                {
                                    float guideX = col0.X + RowSelectionInsetX + LeadingEdgePad + d * _indentWidth + DisclosureSlotWidth * 0.5f;
                                    canvas.DrawLine(
                                        new MacPoint(guideX, rowRect.Top),
                                        new MacPoint(guideX, rowRect.Bottom),
                                        finalGuide,
                                        1f,
                                        roundCap: false);
                                }
                            }

                            MacRect chevronRect = GetDisclosureRect(col0.X, rowRect, row.Depth);
                            float cursorX = chevronRect.Right + 2f;

                            if (node.IsLoadingChildren)
                            {
                                _renderedLoadingSpinner = true;
                                MacColor spinnerColor = isSelected
                                    ? MacColor.FromRgba(255, 255, 255, 0.92)
                                    : theme.AccentColor;
                                DrawLoadingSpinner(canvas, chevronRect, _loadingSpinnerAngle, ApplyElementOpacity(spinnerColor));
                            }
                            else if (CanShowDisclosure(node))
                            {
                                bool chevHovered = i == _hoveredChevronRowIndex;
                                if (chevHovered && !isSelected)
                                {
                                    MacColor pillBg = theme.IsDark
                                        ? MacColor.FromRgba(255, 255, 255, 0.10)
                                        : MacColor.FromRgba(0, 0, 0, 0.07);
                                    canvas.DrawRoundRect(
                                        chevronRect,
                                        new MacCornerRadius(4.5f),
                                        new MacSolidBrush(ApplyElementOpacity(pillBg)),
                                        squircle: true);
                                }

                                double progress = ResolveChevronProgress(node, i, filterActive);
                                MacColor chevColor = isSelected
                                    ? MacColor.FromRgba(255, 255, 255, chevHovered ? 1.0 : 0.88)
                                    : chevHovered
                                        ? theme.LabelColor
                                        : theme.SecondaryLabelColor;

                                MacTreeView.DrawDisclosureChevron(canvas, chevronRect, progress, ApplyElementOpacity(chevColor));
                            }

                            if (node.Icon != MacIconGlyph.None)
                            {
                                MacRect iconRect = new(
                                    cursorX,
                                    rowRect.Y + (rowRect.Height - IconSize) * 0.5f,
                                    IconSize,
                                    IconSize);

                                MacColor iconColor = isSelected
                                    ? MacColor.White
                                    : node.Icon == MacIconGlyph.Folder
                                        ? theme.AccentColor
                                        : theme.SecondaryLabelColor;

                                MacGlyphPaths.DrawGlyph(
                                    canvas,
                                    node.Icon,
                                    iconRect,
                                    ApplyElementOpacity(iconColor.MultiplyOpacity(nodeAlpha)),
                                    1.55f);

                                cursorX = iconRect.Right + 6f;
                            }

                            if (isNodeRenaming)
                            {
                                MacRect editorBox = ComputeRenameEditorBoxRect(rowRect, row, col0);
                                RenderInlineRenameEditor(canvas, theme, editorBox);
                            }
                            else
                            {
                                float labelW = Math.Max(0f, col0.Right - CellPadX - cursorX);
                                if (labelW > 1f)
                                {
                                    MacColor labelColor = (isSelected ? MacColor.White : theme.LabelColor).MultiplyOpacity(nodeAlpha);
                                    MacTextStyle labelStyle = theme.Typography.GetStyle(
                                        MacTypographyRole.Body,
                                        ApplyElementOpacity(labelColor),
                                        MacTextAlignment.Start) with
                                    {
                                        FontSize = 13f,
                                        Weight = isSelected ? MacFontWeight.Medium : MacFontWeight.Regular,
                                        VerticalAlignment = MacVerticalAlignment.Center,
                                        Trimming = MacTextTrimming.CharacterEllipsis
                                    };
                                    canvas.DrawText(node.Label, new MacRect(cursorX, rowRect.Y, labelW, rowRect.Height), labelStyle);
                                }
                            }
                        }
                        finally
                        {
                            canvas.Restore();
                        }
                    }
                }

                // Columns 1..N: node.ColumnValues[col.Key] (horizontally culled)
                MacColor cellFg = (isSelected
                    ? MacColor.FromRgba(255, 255, 255, 0.92)
                    : theme.SecondaryLabelColor).MultiplyOpacity(nodeAlpha);

                for (int c = 1; c < cols.Count; c++)
                {
                    ResolvedColumn col = cols[c];
                    if (col.Right < bodyRect.Left)
                        continue;
                    if (col.X > bodyRect.Right)
                        break;

                    string text = node.GetColumnValue(col.Definition.Key);
                    if (string.IsNullOrEmpty(text))
                        continue;

                    float rightPad = (c == cols.Count - 1 && _scrollBar.CanScroll && ComputeMaxScrollOffsetX() <= 0.5f)
                        ? 16f
                        : CellPadX;
                    MacRect cellRect = new(
                        col.X + CellPadX,
                        rowRect.Y,
                        Math.Max(0f, col.Width - CellPadX - rightPad),
                        rowRect.Height);

                    if (cellRect.IsEmpty)
                        continue;

                    MacTextStyle cellStyle = theme.Typography.GetStyle(
                        MacTypographyRole.Callout,
                        ApplyElementOpacity(cellFg),
                        col.Definition.Alignment) with
                    {
                        FontSize = 12.5f,
                        Weight = MacFontWeight.Regular,
                        VerticalAlignment = MacVerticalAlignment.Center,
                        Trimming = MacTextTrimming.CharacterEllipsis
                    };

                    canvas.DrawText(text, cellRect, cellStyle);
                }
            }

            // Subtle vertical column dividers spanning body height
            if (_showColumnDividers && cols.Count > 1)
            {
                for (int c = 0; c < cols.Count - 1; c++)
                {
                    float sepX = cols[c].Right - 0.5f;
                    if (sepX >= bodyRect.Left && sepX <= bodyRect.Right)
                    {
                        canvas.DrawLine(
                            new MacPoint(sepX, bodyRect.Top),
                            new MacPoint(sepX, bodyRect.Bottom),
                            colDividerColor,
                            1f,
                            roundCap: false);
                    }
                }
            }

            LastRenderedRowCount = rendered;
        }
        finally
        {
            canvas.Restore();
        }
    }

    private void RenderInlineRenameEditor(IMacCanvas canvas, MacTheme theme, MacRect editorBox)
    {
        if (editorBox.IsEmpty || editorBox.Width < 12f)
            return;

        float radius = theme.IsLiquidGlass ? 5.5f : 4.5f;
        MacCornerRadius corner = new(radius);

        if (ShowFocusRing)
        {
            canvas.DrawRoundRect(
                editorBox.Inflate(1.25f, 1.25f),
                new MacCornerRadius(radius + 1.25f),
                fill: null,
                stroke: ApplyElementOpacity(theme.FocusRingColor),
                strokeWidth: 2f,
                squircle: true);
        }

        canvas.DrawRoundRect(
            editorBox,
            corner,
            new MacSolidBrush(ApplyElementOpacity(theme.InputBackground)),
            stroke: ApplyElementOpacity(theme.AccentColor.WithOpacity(0.92)),
            strokeWidth: 1.25f,
            squircle: true);

        MacRect textRect = GetRenameEditorTextRect(editorBox);
        if (textRect.IsEmpty)
            return;

        MacTextStyle editStyle = BuildRenameTextStyle(theme, ApplyElementOpacity(theme.LabelColor));

        bool composing = _renameImeComposition.Length > 0;
        string displayText = composing
            ? _renameText.Substring(0, _renameSelection.Start) + _renameImeComposition + _renameText.Substring(_renameSelection.End)
            : _renameText;
        int visualCaret = composing
            ? _renameSelection.Start + _renameImeCursorIndex
            : _renameCaretIndex;

        canvas.Save();
        try
        {
            canvas.ClipRect(textRect.Inflate(1f, 0f));

            float caretOffsetX = MacInputHelpers.MeasurePrefixWidth(canvas, displayText, visualCaret, editStyle);
            float scrollShift = caretOffsetX > textRect.Width - 4f
                ? caretOffsetX - (textRect.Width - 4f)
                : 0f;
            _renameScrollShift = scrollShift;

            // Selection highlight inside inline rename box
            if (!composing && !_renameSelection.IsEmpty && _renameText.Length > 0)
            {
                float selStartX = MacInputHelpers.MeasurePrefixWidth(canvas, _renameText, _renameSelection.Start, editStyle);
                float selEndX = MacInputHelpers.MeasurePrefixWidth(canvas, _renameText, _renameSelection.End, editStyle);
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

            if (displayText.Length > 0)
            {
                MacRect shiftedTextRect = new(
                    textRect.X - scrollShift,
                    textRect.Y,
                    textRect.Width + scrollShift + 8f,
                    textRect.Height);
                canvas.DrawText(displayText, shiftedTextRect, editStyle);
            }

            // IME composition underline
            if (composing)
            {
                float compStartX = MacInputHelpers.MeasurePrefixWidth(canvas, displayText, _renameSelection.Start, editStyle);
                float compEndX = MacInputHelpers.MeasurePrefixWidth(canvas, displayText, _renameSelection.Start + _renameImeComposition.Length, editStyle);
                float underlineY = textRect.Bottom - 3f;
                canvas.DrawLine(
                    new MacPoint(textRect.X + compStartX - scrollShift, underlineY),
                    new MacPoint(textRect.X + compEndX - scrollShift, underlineY),
                    ApplyElementOpacity(theme.AccentColor),
                    1.25f,
                    roundCap: true);
            }

            // Blinking accent caret
            if (_caretVisible && IsEnabled && (composing || _renameSelection.IsEmpty))
            {
                float caretX = textRect.X + caretOffsetX - scrollShift;
                float caretH = Math.Min(textRect.Height - 4f, editStyle.FontSize * 1.24f);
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

    private bool IsColumnSortable(int columnIndex)
    {
        if (_columns.Count == 0)
            return columnIndex == 0;

        return columnIndex >= 0 && columnIndex < _columns.Count && _columns[columnIndex].IsSortable;
    }

    private double ResolveChevronProgress(MacTreeNode node, int rowIndex, bool filterActive)
    {
        if (filterActive)
        {
            bool hasVisibleChild = rowIndex >= 0 &&
                                   rowIndex + 1 < _visibleRows.Count &&
                                   _visibleRows[rowIndex + 1].Depth > _visibleRows[rowIndex].Depth;
            return hasVisibleChild ? 1.0 : 0.0;
        }

        if (_chevronSprings.TryGetValue(node, out SpringAnimation? spring))
            return MathHelper.Clamp(spring.Value, -0.1, 1.1);

        return node.IsExpanded ? 1.0 : 0.0;
    }

    private static void DrawSortChevron(IMacCanvas canvas, float centerX, float centerY, bool ascending, MacColor color)
    {
        const float halfW = 3.5f;
        const float halfH = 2.25f;
        var path = new MacVectorPath();

        if (ascending)
        {
            path.MoveTo(centerX, centerY - halfH);
            path.LineTo(centerX + halfW, centerY + halfH);
            path.LineTo(centerX - halfW, centerY + halfH);
            path.Close();
        }
        else
        {
            path.MoveTo(centerX - halfW, centerY - halfH);
            path.LineTo(centerX + halfW, centerY - halfH);
            path.LineTo(centerX, centerY + halfH);
            path.Close();
        }

        canvas.DrawPath(path, new MacSolidBrush(color));
    }

    private static void DrawLoadingSpinner(IMacCanvas canvas, MacRect rect, double angleDegrees, MacColor color)
    {
        float cx = rect.CenterX;
        float cy = rect.CenterY;
        float radius = Math.Min(rect.Width, rect.Height) * 0.28f;
        if (radius <= 1f)
            return;

        const int segments = 12;
        const double sweepDeg = 250.0;
        var path = new MacVectorPath();

        for (int i = 0; i <= segments; i++)
        {
            double rad = (angleDegrees + sweepDeg * (i / (double)segments)) * (Math.PI / 180.0);
            float x = cx + (float)(Math.Cos(rad) * radius);
            float y = cy + (float)(Math.Sin(rad) * radius);
            if (i == 0)
                path.MoveTo(x, y);
            else
                path.LineTo(x, y);
        }

        canvas.DrawPath(path, fill: null, stroke: color, strokeWidth: 1.55f, roundCap: true);
    }

    /// <inheritdoc />
    public override MacAccessibilityRole GetAccessibilityRole() => MacAccessibilityRole.Tree;

    /// <inheritdoc />
    public override string GetAccessibilityName()
    {
        if (!string.IsNullOrEmpty(AccessibilityName))
            return AccessibilityName!;
        if (!string.IsNullOrEmpty(Name))
            return Name!;
        return "Tree Data Grid";
    }

    /// <inheritdoc />
    public override string? GetAccessibilityValue()
    {
        int rowCount = _visibleRows.Count;
        string rowsText = rowCount.ToString(CultureInfo.InvariantCulture) + (rowCount == 1 ? " row" : " rows");
        if (_selectedNode != null && !string.IsNullOrEmpty(_selectedNode.Label))
        {
            return _selectedNodes.Count > 1
                ? _selectedNode.Label + " (" + _selectedNodes.Count.ToString(CultureInfo.InvariantCulture) + " selected, " + rowsText + ")"
                : _selectedNode.Label + " (" + rowsText + ")";
        }

        if (_selectedNodes.Count > 0)
            return rowsText + ", " + _selectedNodes.Count.ToString(CultureInfo.InvariantCulture) + " selected";

        return rowsText;
    }

    private readonly struct SortEntry
    {
        public readonly MacTreeNode Node;
        public readonly string CellText;
        public readonly int OriginalIndex;

        public SortEntry(MacTreeNode node, string cellText, int originalIndex)
        {
            Node = node;
            CellText = cellText;
            OriginalIndex = originalIndex;
        }
    }

    private sealed class SortEntryComparer : IComparer<SortEntry>
    {
        private readonly bool _ascending;
        private readonly Comparison<MacTreeNode>? _customComparer;

        public SortEntryComparer(bool ascending, Comparison<MacTreeNode>? customComparer)
        {
            _ascending = ascending;
            _customComparer = customComparer;
        }

        public int Compare(SortEntry x, SortEntry y)
        {
            int cmp = _customComparer != null
                ? _customComparer(x.Node, y.Node)
                : CompareCellValues(x.CellText, y.CellText);

            if (cmp != 0)
                return _ascending ? cmp : -cmp;

            return x.OriginalIndex.CompareTo(y.OriginalIndex);
        }

        private static int CompareCellValues(string a, string b)
        {
            if (ReferenceEquals(a, b))
                return 0;

            if (TryParseNumberString(a, out double numA) && TryParseNumberString(b, out double numB))
                return numA.CompareTo(numB);

            int textCmp = StringComparer.OrdinalIgnoreCase.Compare(a, b);
            return textCmp != 0 ? textCmp : StringComparer.Ordinal.Compare(a, b);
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
