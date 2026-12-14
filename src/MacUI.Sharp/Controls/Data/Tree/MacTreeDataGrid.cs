using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Animation;
using MacUI.Sharp.Compatibility;
using MacUI.Sharp.Core;
using MacUI.Sharp.Data;
using MacUI.Sharp.Localization;
using MacUI.Sharp.Primitives;
using MacUI.Sharp.Theme;

namespace MacUI.Sharp.Controls;

/// <summary>
/// Column definition for <see cref="MacTreeDataGrid"/> mapping a <see cref="MacTreeNode.ColumnValues"/>
/// key to a sticky macOS column header, width, and horizontal cell alignment.
/// </summary>
public sealed record MacTreeColumn(
    string Key,
    string Header,
    float Width = 140f,
    MacTextAlignment Alignment = MacTextAlignment.Start);

/// <summary>
/// Authentic Apple macOS Finder List View / Devolutions-inspired hierarchical multi-column tree data grid.
/// Combines a sticky macOS column header with O(1) virtualized alternating rows where column 0 hosts
/// hierarchical indentation, rotating disclosure chevrons, icons, and labels while columns 1..N render
/// <see cref="MacTreeNode.ColumnValues"/> cells.
/// </summary>
public sealed class MacTreeDataGrid : MacElement
{
    private const float RowSelectionInsetX = 4f;
    private const float LeadingEdgePad = 8f;
    private const float DisclosureSlotWidth = 18f;
    private const float IconSize = 14.5f;
    private const float CellPadX = 10f;
    private const float MinColumnWidth = 48f;
    private const float ResizeGripHalfWidth = 4f;

    private readonly List<MacTreeColumn> _columns = new();
    private readonly List<float> _columnWidths = new();
    private readonly List<MacTreeNode> _roots = new();
    private readonly List<MacFlattenedTreeRow> _visibleRows = new();
    private readonly List<ResolvedColumn> _resolvedColumnsScratch = new();
    private readonly Dictionary<MacTreeNode, SpringAnimation> _chevronSprings = new();
    private readonly MacScrollBar _scrollBar;

    private MacTreeNode? _selectedNode;
    private float _headerHeight = 32f;
    private float _rowHeight = 28f;
    private float _indentWidth = 18f;
    private bool _alternatingRows = true;
    private bool _showIndentGuides = true;
    private bool _showColumnDividers = true;
    private float _scrollOffsetY;
    private string? _emptyText;

    private int _hoveredRowIndex = -1;
    private int _hoveredChevronRowIndex = -1;
    private int _resizingColumnIndex = -1;
    private float _resizeStartX;
    private float _resizeStartWidth;
    private int _suppressNodeChanged;
    private bool _suppressChildLayoutInvalidation;

    /// <summary>
    /// Raised when <see cref="SelectedNode"/> changes.
    /// </summary>
    public event Action<MacTreeNode?>? SelectionChanged;

    /// <summary>
    /// Raised when a tree node is expanded or collapsed.
    /// </summary>
    public event Action<MacTreeNode, bool>? NodeExpandedChanged;

    /// <summary>
    /// Raised when a row is activated via double-click or Enter key.
    /// </summary>
    public event Action<MacTreeNode>? NodeActivated;

    public MacTreeDataGrid()
    {
        IsFocusable = true;
        ClipToBounds = false;

        _scrollBar = new MacScrollBar();
        _scrollBar.OffsetChanged += OnScrollBarOffsetChanged;
        AddChild(_scrollBar);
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
    /// Flattened visible row projection for O(1) virtualized rendering.
    /// </summary>
    public IReadOnlyList<MacFlattenedTreeRow> VisibleRows => _visibleRows;

    /// <summary>
    /// Currently selected tree node, or <see langword="null"/> when no node is selected.
    /// </summary>
    public MacTreeNode? SelectedNode
    {
        get => _selectedNode;
        set => SelectNode(value);
    }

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
            ClampScrollOffset();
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
            ClampScrollOffset();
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

    /// <summary>
    /// Appends a column definition to the grid.
    /// </summary>
    public MacTreeDataGrid AddColumn(MacTreeColumn column)
    {
        if (column == null)
            throw new ArgumentNullException(nameof(column));

        _columns.Add(column);
        _columnWidths.Add(Math.Max(MinColumnWidth, column.Width));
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
        InvalidateMeasure();
        InvalidateVisual();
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
        ClampScrollOffset();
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

        if (_selectedNode != null && !ContainsNodeInTree(_selectedNode))
        {
            _selectedNode = null;
            SelectionChanged?.Invoke(null);
        }

        _hoveredRowIndex = -1;
        _hoveredChevronRowIndex = -1;
        RebuildVisibleRows();
        ClampScrollOffset();
        InvalidateMeasure();
        InvalidateVisual();
    }

    /// <summary>
    /// Clears all root nodes and resets selection.
    /// </summary>
    public void ClearRoots()
    {
        bool hadSelection = _selectedNode != null;
        DetachRootSubscriptions();
        _roots.Clear();
        _visibleRows.Clear();
        _chevronSprings.Clear();
        _selectedNode = null;
        _hoveredRowIndex = -1;
        _hoveredChevronRowIndex = -1;
        _scrollOffsetY = 0f;
        SyncScrollBarMetrics();
        InvalidateMeasure();
        InvalidateVisual();

        if (hadSelection)
            SelectionChanged?.Invoke(null);
    }

    /// <summary>
    /// Expands <paramref name="node"/> and updates <see cref="VisibleRows"/>.
    /// </summary>
    public void Expand(MacTreeNode node)
    {
        if (node == null)
            throw new ArgumentNullException(nameof(node));
        SetNodeExpandedInternal(node, expanded: true, animate: false);
    }

    /// <summary>
    /// Collapses <paramref name="node"/> and updates <see cref="VisibleRows"/>.
    /// </summary>
    public void Collapse(MacTreeNode node)
    {
        if (node == null)
            throw new ArgumentNullException(nameof(node));
        SetNodeExpandedInternal(node, expanded: false, animate: false);
    }

    /// <summary>
    /// Toggles expansion of <paramref name="node"/>.
    /// </summary>
    public void ToggleExpand(MacTreeNode node)
    {
        if (node == null)
            throw new ArgumentNullException(nameof(node));
        SetNodeExpandedInternal(node, expanded: !node.IsExpanded, animate: false);
    }

    /// <summary>
    /// Expands every branch node across the entire tree.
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
    /// Selects <paramref name="node"/> (or clears selection when <see langword="null"/>).
    /// </summary>
    public void SelectNode(MacTreeNode? node)
    {
        if (node != null && !node.IsEnabled)
            return;

        if (ReferenceEquals(_selectedNode, node))
            return;

        _selectedNode = node;
        InvalidateVisual();
        SelectionChanged?.Invoke(_selectedNode);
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
        ClampScrollOffset();
        InvalidateMeasure();
        InvalidateVisual();
    }

    private void OnNodeTreeChanged()
    {
        if (_suppressNodeChanged > 0)
            return;

        RebuildVisibleRows();
        ClampScrollOffset();
        InvalidateMeasure();
        InvalidateVisual();
    }

    private void SetNodeExpandedInternal(MacTreeNode node, bool expanded, bool animate)
    {
        if (node.IsExpanded == expanded)
            return;

        if (animate && node.HasChildren)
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

        RebuildVisibleRows();
        ClampScrollOffset();
        InvalidateMeasure();
        InvalidateVisual();
        NodeExpandedChanged?.Invoke(node, expanded);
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

        RebuildVisibleRows();
        ClampScrollOffset();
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

    private void RebuildVisibleRows()
    {
        _visibleRows.Clear();
        for (int i = 0; i < _roots.Count; i++)
        {
            AppendVisible(_roots[i], depth: 0);
        }

        if (_hoveredRowIndex >= _visibleRows.Count)
        {
            _hoveredRowIndex = -1;
            _hoveredChevronRowIndex = -1;
        }
    }

    private void AppendVisible(MacTreeNode node, int depth)
    {
        _visibleRows.Add(new MacFlattenedTreeRow(node, depth));
        if (!node.IsExpanded || !node.HasChildren)
            return;

        IReadOnlyList<MacTreeNode> children = node.Children;
        for (int i = 0; i < children.Count; i++)
        {
            AppendVisible(children[i], depth + 1);
        }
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

    private float ComputeMaxScrollOffset()
    {
        float bodyH = GetBodyRect().Height;
        if (bodyH <= 0f)
            return Math.Max(0f, ComputeTotalExtentHeight() - _rowHeight);

        return Math.Max(0f, ComputeTotalExtentHeight() - bodyH);
    }

    private void SetScrollOffset(float value, bool wakeOverlay)
    {
        float clamped = MathHelper.Clamp(value, 0f, ComputeMaxScrollOffset());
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
        float bodyH = GetBodyRect().Height;
        _scrollBar.ViewportSize = bodyH;
        _scrollBar.ExtentSize = ComputeTotalExtentHeight();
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

    private List<ResolvedColumn> ResolveColumns(float left, float totalWidth)
    {
        List<ResolvedColumn> result = _resolvedColumnsScratch;
        result.Clear();

        if (_columns.Count == 0)
        {
            result.Add(new ResolvedColumn(
                new MacTreeColumn("Name", MacLocalization.Current.Get("fileDialog.name", "Name"), Math.Max(MinColumnWidth, totalWidth), MacTextAlignment.Start),
                left,
                Math.Max(0f, totalWidth)));
            return result;
        }

        if (result.Capacity < _columns.Count)
            result.Capacity = _columns.Count;

        float sumConfigured = 0f;
        for (int i = 0; i < _columnWidths.Count; i++)
        {
            sumConfigured += _columnWidths[i];
        }

        float extraForLast = totalWidth > sumConfigured ? (totalWidth - sumConfigured) : 0f;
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

        List<ResolvedColumn> cols = ResolveColumns(header.X, header.Width);
        for (int i = 0; i < cols.Count - 1; i++)
        {
            float edgeX = cols[i].Right;
            if (Math.Abs(point.X - edgeX) <= ResizeGripHalfWidth)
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

    private MacRect GetDisclosureRect(MacRect rowRect, int depth)
    {
        float x = rowRect.X + RowSelectionInsetX + LeadingEdgePad + depth * _indentWidth;
        float y = rowRect.Y + (rowRect.Height - DisclosureSlotWidth) * 0.5f;
        return new MacRect(x, y, DisclosureSlotWidth, DisclosureSlotWidth);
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

        if (_resizingColumnIndex >= 0 && _resizingColumnIndex < _columnWidths.Count)
        {
            float delta = e.Position.X - _resizeStartX;
            float nextW = Math.Max(MinColumnWidth, _resizeStartWidth + delta);
            if (!MathHelper.Approximately(_columnWidths[_resizingColumnIndex], nextW))
            {
                _columnWidths[_resizingColumnIndex] = nextW;
                InvalidateVisual();
            }
            Cursor = MacCursorType.ResizeHorizontal;
            e.Handled = true;
            return;
        }

        int gripIdx = HitTestHeaderResizeGrip(e.Position);
        if (gripIdx >= 0)
        {
            Cursor = MacCursorType.ResizeHorizontal;
            if (_hoveredRowIndex != -1 || _hoveredChevronRowIndex != -1)
            {
                _hoveredRowIndex = -1;
                _hoveredChevronRowIndex = -1;
                InvalidateVisual();
            }
            return;
        }

        int rowIdx = HitTestRowIndex(e.Position);
        int chevIdx = -1;

        if (rowIdx >= 0)
        {
            MacRect body = GetBodyRect();
            List<ResolvedColumn> cols = ResolveColumns(Bounds.X, Bounds.Width);
            MacFlattenedTreeRow row = _visibleRows[rowIdx];
            MacRect rowRect = GetRowRect(body, rowIdx);
            if (row.Node.HasChildren &&
                e.Position.X < cols[0].Right &&
                GetDisclosureRect(rowRect, row.Depth).Inflate(2f, 2f).Contains(e.Position))
            {
                chevIdx = rowIdx;
            }
            Cursor = row.Node.IsEnabled || chevIdx >= 0 ? MacCursorType.Hand : MacCursorType.Arrow;
        }
        else
        {
            Cursor = MacCursorType.Arrow;
        }

        if (_hoveredRowIndex != rowIdx || _hoveredChevronRowIndex != chevIdx)
        {
            _hoveredRowIndex = rowIdx;
            _hoveredChevronRowIndex = chevIdx;
            InvalidateVisual();
        }
    }

    public override void OnPointerExited(MacPointerEventArgs e)
    {
        if (_resizingColumnIndex >= 0)
            return;

        if (_hoveredRowIndex != -1 || _hoveredChevronRowIndex != -1)
        {
            _hoveredRowIndex = -1;
            _hoveredChevronRowIndex = -1;
            InvalidateVisual();
        }
        Cursor = MacCursorType.Arrow;
    }

    public override void OnPointerPressed(MacPointerEventArgs e)
    {
        if (e.Button != MacPointerButton.Left || !IsEnabled)
            return;

        int gripIdx = HitTestHeaderResizeGrip(e.Position);
        if (gripIdx >= 0)
        {
            _resizingColumnIndex = gripIdx;
            _resizeStartX = e.Position.X;
            _resizeStartWidth = _columnWidths[gripIdx];
            Cursor = MacCursorType.ResizeHorizontal;
            e.Handled = true;
            return;
        }

        int rowIdx = HitTestRowIndex(e.Position);
        if (rowIdx < 0)
            return;

        MacRect body = GetBodyRect();
        List<ResolvedColumn> cols = ResolveColumns(Bounds.X, Bounds.Width);
        MacFlattenedTreeRow row = _visibleRows[rowIdx];
        MacTreeNode node = row.Node;
        MacRect rowRect = GetRowRect(body, rowIdx);

        if (node.HasChildren &&
            e.Position.X < cols[0].Right &&
            GetDisclosureRect(rowRect, row.Depth).Inflate(2f, 2f).Contains(e.Position))
        {
            SetNodeExpandedInternal(node, !node.IsExpanded, animate: true);
            e.Handled = true;
            return;
        }

        if (node.IsEnabled)
        {
            SelectNode(node);
            EnsureNodeVisible(node);

            if (e.ClickCount >= 2)
            {
                if (node.HasChildren)
                    SetNodeExpandedInternal(node, !node.IsExpanded, animate: true);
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
            Cursor = MacCursorType.Arrow;
            e.Handled = true;
        }
    }

    public override void OnPointerCaptureLost()
    {
        if (_resizingColumnIndex >= 0)
        {
            _resizingColumnIndex = -1;
            Cursor = MacCursorType.Arrow;
            InvalidateVisual();
        }
    }

    public override void OnScrollWheel(MacScrollEventArgs e)
    {
        if (!IsEnabled || ComputeMaxScrollOffset() <= 0.5f)
            return;

        float step = _rowHeight * 1.5f;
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
        if (!IsEnabled || _visibleRows.Count == 0)
            return;

        int currentIdx = FindNearestVisibleRowIndex(_selectedNode);

        switch (e.Key)
        {
            case MacKey.Down:
            {
                int nextIdx = currentIdx < 0
                    ? FindNextEnabledRowIndex(0, +1)
                    : FindNextEnabledRowIndex(currentIdx + 1, +1);
                if (nextIdx >= 0)
                {
                    SelectNode(_visibleRows[nextIdx].Node);
                    EnsureNodeVisible(_visibleRows[nextIdx].Node);
                }
                e.Handled = true;
                break;
            }

            case MacKey.Up:
            {
                int prevIdx = currentIdx < 0
                    ? FindNextEnabledRowIndex(_visibleRows.Count - 1, -1)
                    : FindNextEnabledRowIndex(currentIdx - 1, -1);
                if (prevIdx >= 0)
                {
                    SelectNode(_visibleRows[prevIdx].Node);
                    EnsureNodeVisible(_visibleRows[prevIdx].Node);
                }
                e.Handled = true;
                break;
            }

            case MacKey.Home:
            {
                int first = FindNextEnabledRowIndex(0, +1);
                if (first >= 0)
                {
                    SelectNode(_visibleRows[first].Node);
                    EnsureNodeVisible(_visibleRows[first].Node);
                }
                e.Handled = true;
                break;
            }

            case MacKey.End:
            {
                int last = FindNextEnabledRowIndex(_visibleRows.Count - 1, -1);
                if (last >= 0)
                {
                    SelectNode(_visibleRows[last].Node);
                    EnsureNodeVisible(_visibleRows[last].Node);
                }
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
                {
                    SelectNode(_visibleRows[resolved].Node);
                    EnsureNodeVisible(_visibleRows[resolved].Node);
                }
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
                {
                    SelectNode(_visibleRows[resolved].Node);
                    EnsureNodeVisible(_visibleRows[resolved].Node);
                }
                e.Handled = true;
                break;
            }

            case MacKey.Right:
            {
                if (_selectedNode != null && _selectedNode.HasChildren)
                {
                    if (!_selectedNode.IsExpanded)
                    {
                        SetNodeExpandedInternal(_selectedNode, expanded: true, animate: true);
                    }
                    else
                    {
                        IReadOnlyList<MacTreeNode> children = _selectedNode.Children;
                        for (int i = 0; i < children.Count; i++)
                        {
                            if (children[i].IsEnabled)
                            {
                                SelectNode(children[i]);
                                EnsureNodeVisible(children[i]);
                                break;
                            }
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
                    if (_selectedNode.HasChildren && _selectedNode.IsExpanded)
                    {
                        SetNodeExpandedInternal(_selectedNode, expanded: false, animate: true);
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

            case MacKey.Enter:
            {
                if (_selectedNode != null && _selectedNode.IsEnabled)
                {
                    NodeActivated?.Invoke(_selectedNode);
                    e.Handled = true;
                }
                break;
            }
        }
    }

    public override bool HasActiveAnimation => _chevronSprings.Count > 0 || base.HasActiveAnimation;

    public override void OnAnimationTick(double deltaTime)
    {
        if (_chevronSprings.Count == 0)
            return;

        List<MacTreeNode>? settled = null;
        bool anyMoved = false;

        foreach (KeyValuePair<MacTreeNode, SpringAnimation> pair in _chevronSprings)
        {
            pair.Value.Step(deltaTime);
            anyMoved = true;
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

        if (anyMoved)
            InvalidateVisual();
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
        _suppressChildLayoutInvalidation = true;
        try
        {
            ClampScrollOffset();
            float bodyTop = bounds.Top + Math.Min(_headerHeight, bounds.Height);
            float barH = Math.Max(0f, bounds.Bottom - bodyTop - 6f);
            MacRect barRect = new(bounds.Right - 11f, bodyTop + 3f, 10f, barH);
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
        LastRenderedRowCount = 0;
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
        canvas.ClipRoundRect(Bounds, containerRadius, squircle: true);

        canvas.DrawRect(Bounds, new MacSolidBrush(ApplyElementOpacity(surfaceBg)));

        MacRect headerRect = GetHeaderRect();
        MacRect bodyRect = GetBodyRect();
        List<ResolvedColumn> cols = ResolveColumns(Bounds.X, Bounds.Width);

        // 1. Render virtualized data rows inside body viewport
        if (!bodyRect.IsEmpty)
        {
            RenderBodyRows(canvas, bodyRect, cols, theme);
        }

        // 2. Render sticky macOS Finder column header on top
        if (!headerRect.IsEmpty)
        {
            RenderHeader(canvas, headerRect, cols, theme);
        }

        canvas.Restore();

        // 3. Outer crisp hairline container border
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

        // Bottom hairline separator
        canvas.DrawLine(
            new MacPoint(headerRect.Left, headerRect.Bottom - 0.5f),
            new MacPoint(headerRect.Right, headerRect.Bottom - 0.5f),
            ApplyElementOpacity(theme.SeparatorColor),
            1f,
            roundCap: false);

        MacColor dividerColor = ApplyElementOpacity(theme.SeparatorColor);

        for (int c = 0; c < cols.Count; c++)
        {
            ResolvedColumn col = cols[c];
            MacRect cellRect = new(col.X + CellPadX, headerRect.Y, Math.Max(0f, col.Width - CellPadX * 2f), headerRect.Height);

            if (!cellRect.IsEmpty && !string.IsNullOrEmpty(col.Definition.Header))
            {
                MacTextStyle headerStyle = theme.Typography.GetStyle(
                    MacTypographyRole.Subheadline,
                    ApplyElementOpacity(theme.SecondaryLabelColor),
                    col.Definition.Alignment) with
                {
                    FontSize = 11.5f,
                    Weight = MacFontWeight.SemiBold,
                    VerticalAlignment = MacVerticalAlignment.Center,
                    Trimming = MacTextTrimming.CharacterEllipsis
                };

                canvas.DrawText(col.Definition.Header, cellRect, headerStyle);
            }

            if (c < cols.Count - 1)
            {
                float sepX = col.Right - 0.5f;
                canvas.DrawLine(
                    new MacPoint(sepX, headerRect.Top + 6f),
                    new MacPoint(sepX, headerRect.Bottom - 6f),
                    dividerColor,
                    1f,
                    roundCap: true);
            }
        }
    }

    private void RenderBodyRows(
        IMacCanvas canvas,
        MacRect bodyRect,
        List<ResolvedColumn> cols,
        MacTheme theme)
    {
        if (_visibleRows.Count == 0)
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
        canvas.ClipRect(bodyRect);

        int rendered = 0;
        for (int i = range.StartIndex; i <= range.EndIndex; i++)
        {
            MacFlattenedTreeRow row = _visibleRows[i];
            MacTreeNode node = row.Node;
            MacRect rowRect = GetRowRect(bodyRect, i);
            rendered++;

            bool isSelected = ReferenceEquals(node, _selectedNode);
            bool isHovered = i == _hoveredRowIndex && node.IsEnabled;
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

            // Column 0: hierarchy (indent guides + disclosure chevron + icon + label)
            ResolvedColumn col0 = cols[0];
            MacRect col0Clip = new(col0.X, rowRect.Y, Math.Max(0f, col0.Width - 2f), rowRect.Height);
            if (!col0Clip.IsEmpty)
            {
                canvas.Save();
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
                        float guideX = rowRect.X + RowSelectionInsetX + LeadingEdgePad + d * _indentWidth + DisclosureSlotWidth * 0.5f;
                        canvas.DrawLine(
                            new MacPoint(guideX, rowRect.Top),
                            new MacPoint(guideX, rowRect.Bottom),
                            finalGuide,
                            1f,
                            roundCap: false);
                    }
                }

                MacRect chevronRect = GetDisclosureRect(rowRect, row.Depth);
                float cursorX = chevronRect.Right + 2f;

                if (node.HasChildren)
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

                    double progress = ResolveChevronProgress(node);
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

                canvas.Restore();
            }

            // Columns 1..N: node.ColumnValues[col.Key]
            MacColor cellFg = (isSelected
                ? MacColor.FromRgba(255, 255, 255, 0.92)
                : theme.SecondaryLabelColor).MultiplyOpacity(nodeAlpha);

            for (int c = 1; c < cols.Count; c++)
            {
                ResolvedColumn col = cols[c];
                string text = node.GetColumnValue(col.Definition.Key);
                if (string.IsNullOrEmpty(text))
                    continue;

                float rightPad = (c == cols.Count - 1 && _scrollBar.CanScroll) ? 16f : CellPadX;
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
                canvas.DrawLine(
                    new MacPoint(sepX, bodyRect.Top),
                    new MacPoint(sepX, bodyRect.Bottom),
                    colDividerColor,
                    1f,
                    roundCap: false);
            }
        }

        canvas.Restore();
        LastRenderedRowCount = rendered;
    }

    private double ResolveChevronProgress(MacTreeNode node)
    {
        if (_chevronSprings.TryGetValue(node, out SpringAnimation? spring))
            return MathHelper.Clamp(spring.Value, -0.1, 1.1);

        return node.IsExpanded ? 1.0 : 0.0;
    }
}
