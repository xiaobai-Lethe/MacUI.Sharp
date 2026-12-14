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
/// Authentic Apple macOS Finder / Xcode Project Navigator hierarchical tree view featuring
/// O(1) virtualized rendering via <see cref="MacVirtualizingViewport"/>, smooth rotating disclosure
/// chevrons, optional hairline indent guides, native macOS Squircle tri-state checkboxes with
/// cascading parent/descendant state synchronization, rounded accent selection pills, overlay
/// <see cref="MacScrollBar"/>, and full keyboard navigation.
/// </summary>
public class MacTreeView : MacElement
{
    private const float RowHorizontalInset = 4f;
    private const float LeadingEdgePad = 6f;
    private const float DisclosureSlotWidth = 18f;
    private const float CheckBoxSize = 15f;
    private const float IconSize = 14.5f;

    private readonly List<MacTreeNode> _roots = new();
    private readonly List<MacFlattenedTreeRow> _visibleRows = new();
    private readonly Dictionary<MacTreeNode, SpringAnimation> _chevronSprings = new();
    private readonly MacScrollBar _scrollBar;

    private MacTreeNode? _selectedNode;
    private bool _showCheckBoxes;
    private bool _cascadeCheckState = true;
    private bool _showIndentGuides = true;
    private bool _showContainerChrome = true;
    private float _rowHeight = 28f;
    private float _indentWidth = 18f;
    private float _scrollOffsetY;
    private string _filterText = string.Empty;
    private string? _emptyText;

    private int _hoveredRowIndex = -1;
    private int _hoveredChevronRowIndex = -1;
    private int _hoveredCheckRowIndex = -1;
    private int _pressedCheckRowIndex = -1;
    private int _suppressNodeChanged;
    private bool _suppressChildLayoutInvalidation;

    /// <summary>
    /// Raised when <see cref="SelectedNode"/> changes.
    /// </summary>
    public event Action<MacTreeNode?>? SelectionChanged;

    /// <summary>
    /// Raised when a node's expanded state changes.
    /// </summary>
    public event Action<MacTreeNode, bool>? NodeExpandedChanged;

    /// <summary>
    /// Raised when a node's <see cref="MacTreeNode.CheckState"/> changes.
    /// </summary>
    public event Action<MacTreeNode, MacCheckState>? NodeCheckChanged;

    /// <summary>
    /// Raised when a node is activated via double-click or Enter key.
    /// </summary>
    public event Action<MacTreeNode>? NodeActivated;

    /// <summary>
    /// Internal hook raised when a node's row body (outside the disclosure chevron) is clicked.
    /// </summary>
    internal event Action<MacTreeNode>? RowBodyClicked;

    public MacTreeView()
    {
        IsFocusable = true;
        ClipToBounds = false;
        Padding = new MacThickness(4f);

        _scrollBar = new MacScrollBar();
        _scrollBar.OffsetChanged += OnScrollBarOffsetChanged;
        AddChild(_scrollBar);
    }

    /// <summary>
    /// Top-level root nodes in the tree.
    /// </summary>
    public IReadOnlyList<MacTreeNode> Roots => _roots;

    /// <summary>
    /// Flattened visible row cache reflecting current node expansion (and optional search filter).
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
    /// Displays native macOS Squircle tri-state checkboxes on each tree row when <see langword="true"/>.
    /// </summary>
    public bool ShowCheckBoxes
    {
        get => _showCheckBoxes;
        set
        {
            if (_showCheckBoxes == value)
                return;
            _showCheckBoxes = value;
            InvalidateVisual();
        }
    }

    /// <summary>
    /// When <see langword="true"/>, checking or unchecking a node cascades to all descendants and
    /// updates ancestor states (setting parents with partial children to <see cref="MacCheckState.Indeterminate"/>).
    /// </summary>
    public bool CascadeCheckState
    {
        get => _cascadeCheckState;
        set => _cascadeCheckState = value;
    }

    /// <summary>
    /// Renders subtle vertical macOS hairline indentation guides beneath expanded parent levels.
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
    /// Renders the recessed Finder/Xcode outer container background and border.
    /// Set to <see langword="false"/> when embedding inside a frosted popover or dropdown panel.
    /// </summary>
    public bool ShowContainerChrome
    {
        get => _showContainerChrome;
        set
        {
            if (_showContainerChrome == value)
                return;
            _showContainerChrome = value;
            InvalidateVisual();
        }
    }

    /// <summary>
    /// Uniform height of each tree row in DIP.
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
    /// Horizontal indentation in DIP applied per nesting depth level.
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
    /// Current vertical scroll offset in DIP.
    /// </summary>
    public float ScrollOffsetY
    {
        get => _scrollOffsetY;
        set => SetScrollOffset(value, wakeOverlay: true);
    }

    /// <summary>
    /// Maximum vertical scroll offset based on current visible row extent and viewport height.
    /// </summary>
    public float MaxScrollOffsetY => ComputeMaxScrollOffset();

    /// <summary>
    /// Exact number of rows painted during the most recent <see cref="OnRender"/> pass.
    /// </summary>
    public int LastRenderedRowCount { get; private set; }

    /// <summary>
    /// Optional case-insensitive filter query. Matching nodes and their ancestor chains are
    /// temporarily revealed without mutating each node's stored <see cref="MacTreeNode.IsExpanded"/> flag.
    /// </summary>
    public string FilterText
    {
        get => _filterText;
        set
        {
            string next = value ?? string.Empty;
            if (string.Equals(_filterText, next, StringComparison.Ordinal))
                return;
            _filterText = next;
            RebuildVisibleRows();
            SetScrollOffset(0f, wakeOverlay: false);
            InvalidateMeasure();
            InvalidateVisual();
        }
    }

    /// <summary>
    /// Placeholder text rendered when no tree rows are visible.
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
    /// Adds a root node to the tree and rebuilds <see cref="VisibleRows"/>.
    /// </summary>
    public MacTreeView AddRoot(MacTreeNode root)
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
        _hoveredCheckRowIndex = -1;
        _pressedCheckRowIndex = -1;

        RebuildVisibleRows();
        ClampScrollOffset();
        InvalidateMeasure();
        InvalidateVisual();
    }

    /// <summary>
    /// Removes all root nodes and clears selection.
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
        _hoveredCheckRowIndex = -1;
        _pressedCheckRowIndex = -1;
        _scrollOffsetY = 0f;
        SyncScrollBarMetrics();
        InvalidateMeasure();
        InvalidateVisual();

        if (hadSelection)
            SelectionChanged?.Invoke(null);
    }

    /// <summary>
    /// Expands <paramref name="node"/> and rebuilds <see cref="VisibleRows"/>.
    /// </summary>
    public void Expand(MacTreeNode node)
    {
        if (node == null)
            throw new ArgumentNullException(nameof(node));
        SetNodeExpandedInternal(node, expanded: true, animate: false);
    }

    /// <summary>
    /// Collapses <paramref name="node"/> and rebuilds <see cref="VisibleRows"/>.
    /// </summary>
    public void Collapse(MacTreeNode node)
    {
        if (node == null)
            throw new ArgumentNullException(nameof(node));
        SetNodeExpandedInternal(node, expanded: false, animate: false);
    }

    /// <summary>
    /// Toggles the expansion state of <paramref name="node"/>.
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
    /// Selects <paramref name="node"/> (or clears selection when <see langword="null"/>)
    /// and raises <see cref="SelectionChanged"/> if changed.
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
    /// Sets the checked state of <paramref name="node"/>, performing downward descendant cascading
    /// and upward parent tri-state (<see cref="MacCheckState.Indeterminate"/>) recalculation when
    /// <see cref="CascadeCheckState"/> is enabled.
    /// </summary>
    public void SetChecked(MacTreeNode node, bool isChecked)
    {
        if (node == null)
            throw new ArgumentNullException(nameof(node));

        MacCheckState targetState = isChecked ? MacCheckState.Checked : MacCheckState.Unchecked;
        var changed = new List<(MacTreeNode Node, MacCheckState State)>();

        _suppressNodeChanged++;
        try
        {
            if (_cascadeCheckState)
            {
                ApplyCheckStateDownward(node, targetState, changed);
                UpdateAncestorCheckStates(node.Parent, changed);
            }
            else if (node.CheckState != targetState)
            {
                node.SetCheckStateSilent(targetState);
                changed.Add((node, targetState));
            }
        }
        finally
        {
            _suppressNodeChanged--;
        }

        if (changed.Count > 0)
        {
            InvalidateVisual();
            for (int i = 0; i < changed.Count; i++)
            {
                NodeCheckChanged?.Invoke(changed[i].Node, changed[i].State);
            }
        }
    }

    /// <summary>
    /// Returns all nodes in the tree (including collapsed subtrees) whose <see cref="MacTreeNode.CheckState"/>
    /// is <see cref="MacCheckState.Checked"/> in depth-first pre-order.
    /// </summary>
    public IReadOnlyList<MacTreeNode> GetCheckedNodes()
    {
        var result = new List<MacTreeNode>();
        for (int i = 0; i < _roots.Count; i++)
        {
            CollectCheckedNodes(_roots[i], result);
        }
        return result;
    }

    /// <summary>
    /// Scrolls vertically as needed so that <paramref name="node"/> is visible inside the viewport.
    /// </summary>
    public void EnsureNodeVisible(MacTreeNode node)
    {
        if (node == null)
            return;

        int rowIndex = FindVisibleRowIndex(node);
        if (rowIndex < 0)
            return;

        float viewportH = GetViewportRect().Height;
        if (viewportH <= 0f)
            return;

        float rowTop = MacVirtualizingViewport.ComputeOffsetForIndex(rowIndex, _rowHeight);
        float rowBottom = rowTop + _rowHeight;

        if (rowTop < _scrollOffsetY)
            SetScrollOffset(rowTop, wakeOverlay: true);
        else if (rowBottom > _scrollOffsetY + viewportH)
            SetScrollOffset(rowBottom - viewportH, wakeOverlay: true);
    }

    /// <summary>
    /// Forces a rebuild of <see cref="VisibleRows"/> and refreshes scrollbar metrics.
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

    private static void ApplyCheckStateDownward(
        MacTreeNode node,
        MacCheckState targetState,
        List<(MacTreeNode Node, MacCheckState State)> changed)
    {
        if (node.CheckState != targetState)
        {
            node.SetCheckStateSilent(targetState);
            changed.Add((node, targetState));
        }

        IReadOnlyList<MacTreeNode> children = node.Children;
        for (int i = 0; i < children.Count; i++)
        {
            ApplyCheckStateDownward(children[i], targetState, changed);
        }
    }

    private static void UpdateAncestorCheckStates(
        MacTreeNode? ancestor,
        List<(MacTreeNode Node, MacCheckState State)> changed)
    {
        while (ancestor != null)
        {
            IReadOnlyList<MacTreeNode> children = ancestor.Children;
            int checkedCount = 0;
            int uncheckedCount = 0;
            int indeterminateCount = 0;

            for (int i = 0; i < children.Count; i++)
            {
                switch (children[i].CheckState)
                {
                    case MacCheckState.Checked:
                        checkedCount++;
                        break;
                    case MacCheckState.Indeterminate:
                        indeterminateCount++;
                        break;
                    default:
                        uncheckedCount++;
                        break;
                }
            }

            MacCheckState nextState;
            if (indeterminateCount > 0 || (checkedCount > 0 && uncheckedCount > 0))
            {
                nextState = MacCheckState.Indeterminate;
            }
            else if (checkedCount > 0 && checkedCount == children.Count)
            {
                nextState = MacCheckState.Checked;
            }
            else
            {
                nextState = MacCheckState.Unchecked;
            }

            if (ancestor.CheckState != nextState)
            {
                ancestor.SetCheckStateSilent(nextState);
                changed.Add((ancestor, nextState));
            }

            ancestor = ancestor.Parent;
        }
    }

    private static void CollectCheckedNodes(MacTreeNode node, List<MacTreeNode> results)
    {
        if (node.CheckState == MacCheckState.Checked)
            results.Add(node);

        IReadOnlyList<MacTreeNode> children = node.Children;
        for (int i = 0; i < children.Count; i++)
        {
            CollectCheckedNodes(children[i], results);
        }
    }

    private void RebuildVisibleRows()
    {
        _visibleRows.Clear();
        bool hasFilter = !string.IsNullOrWhiteSpace(_filterText);
        string query = hasFilter ? _filterText.Trim() : string.Empty;

        if (!hasFilter)
        {
            for (int i = 0; i < _roots.Count; i++)
            {
                AppendVisibleUnfiltered(_roots[i], depth: 0);
            }
        }
        else
        {
            for (int i = 0; i < _roots.Count; i++)
            {
                AppendVisibleFiltered(_roots[i], depth: 0, query);
            }
        }

        if (_hoveredRowIndex >= _visibleRows.Count)
        {
            _hoveredRowIndex = -1;
            _hoveredChevronRowIndex = -1;
            _hoveredCheckRowIndex = -1;
        }
    }

    private void AppendVisibleUnfiltered(MacTreeNode node, int depth)
    {
        _visibleRows.Add(new MacFlattenedTreeRow(node, depth));
        if (!node.IsExpanded || !node.HasChildren)
            return;

        IReadOnlyList<MacTreeNode> children = node.Children;
        for (int i = 0; i < children.Count; i++)
        {
            AppendVisibleUnfiltered(children[i], depth + 1);
        }
    }

    private bool AppendVisibleFiltered(MacTreeNode node, int depth, string query)
    {
        bool selfMatches = MatchesQuery(node, query);
        int insertIndex = _visibleRows.Count;
        _visibleRows.Add(new MacFlattenedTreeRow(node, depth));

        bool anyChildMatches = false;
        IReadOnlyList<MacTreeNode> children = node.Children;
        for (int i = 0; i < children.Count; i++)
        {
            if (AppendVisibleFiltered(children[i], depth + 1, query))
                anyChildMatches = true;
        }

        if (!selfMatches && !anyChildMatches)
        {
            _visibleRows.RemoveAt(insertIndex);
            return false;
        }

        return true;
    }

    private static bool MatchesQuery(MacTreeNode node, string query)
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

        return false;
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

    private void DetachRootSubscriptions()
    {
        for (int i = 0; i < _roots.Count; i++)
        {
            _roots[i].TreeChanged -= OnNodeTreeChanged;
        }
    }

    private MacRect GetViewportRect() => Bounds.Deflate(Padding);

    private float ComputeTotalExtentHeight() => (float)(_visibleRows.Count * (double)_rowHeight);

    private float ComputeMaxScrollOffset()
    {
        float viewportH = GetViewportRect().Height;
        if (viewportH <= 0f)
            return Math.Max(0f, ComputeTotalExtentHeight() - _rowHeight);

        return Math.Max(0f, ComputeTotalExtentHeight() - viewportH);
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
        float clamped = MathHelper.Clamp(_scrollOffsetY, 0f, ComputeMaxScrollOffset());
        _scrollOffsetY = clamped;
        SyncScrollBarMetrics();
    }

    private void SyncScrollBarMetrics()
    {
        float viewportH = GetViewportRect().Height;
        float extentH = ComputeTotalExtentHeight();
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

    private MacRect GetRowRect(MacRect viewport, int rowIndex)
    {
        float rowY = (float)(viewport.Y + (rowIndex * (double)_rowHeight - (double)_scrollOffsetY));
        return new MacRect(
            viewport.X + RowHorizontalInset,
            rowY,
            Math.Max(0f, viewport.Width - RowHorizontalInset * 2f),
            _rowHeight);
    }

    private MacRect GetDisclosureRect(MacRect rowRect, int depth)
    {
        float x = rowRect.X + LeadingEdgePad + depth * _indentWidth;
        float y = rowRect.Y + (rowRect.Height - DisclosureSlotWidth) * 0.5f;
        return new MacRect(x, y, DisclosureSlotWidth, DisclosureSlotWidth);
    }

    private MacRect GetCheckBoxRect(MacRect rowRect, int depth)
    {
        float x = rowRect.X + LeadingEdgePad + depth * _indentWidth + DisclosureSlotWidth + 2f;
        float y = rowRect.Y + (rowRect.Height - CheckBoxSize) * 0.5f;
        return new MacRect(x, y, CheckBoxSize, CheckBoxSize);
    }

    private int HitTestRowIndex(MacPoint point)
    {
        MacRect viewport = GetViewportRect();
        if (viewport.IsEmpty || !viewport.Contains(point) || _visibleRows.Count == 0)
            return -1;

        double contentY = (point.Y - viewport.Y) + (double)_scrollOffsetY;
        if (contentY < 0d)
            return -1;

        int index = (int)Math.Floor(contentY / (double)_rowHeight);
        return index >= 0 && index < _visibleRows.Count ? index : -1;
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

        return HitTestSelf(localPoint) ? this : null;
    }

    public override void OnPointerMoved(MacPointerEventArgs e)
    {
        if (!IsEnabled)
            return;

        int rowIdx = HitTestRowIndex(e.Position);
        int chevIdx = -1;
        int checkIdx = -1;

        if (rowIdx >= 0)
        {
            MacRect viewport = GetViewportRect();
            MacFlattenedTreeRow row = _visibleRows[rowIdx];
            MacRect rowRect = GetRowRect(viewport, rowIdx);

            if (row.Node.HasChildren && GetDisclosureRect(rowRect, row.Depth).Inflate(2f, 2f).Contains(e.Position))
            {
                chevIdx = rowIdx;
            }
            else if (_showCheckBoxes && row.Node.IsEnabled &&
                     GetCheckBoxRect(rowRect, row.Depth).Inflate(2f, 2f).Contains(e.Position))
            {
                checkIdx = rowIdx;
            }

            Cursor = row.Node.IsEnabled || chevIdx >= 0 ? MacCursorType.Hand : MacCursorType.Arrow;
        }
        else
        {
            Cursor = MacCursorType.Arrow;
        }

        if (_hoveredRowIndex != rowIdx || _hoveredChevronRowIndex != chevIdx || _hoveredCheckRowIndex != checkIdx)
        {
            _hoveredRowIndex = rowIdx;
            _hoveredChevronRowIndex = chevIdx;
            _hoveredCheckRowIndex = checkIdx;
            InvalidateVisual();
        }
    }

    public override void OnPointerExited(MacPointerEventArgs e)
    {
        if (_hoveredRowIndex != -1 || _hoveredChevronRowIndex != -1 || _hoveredCheckRowIndex != -1)
        {
            _hoveredRowIndex = -1;
            _hoveredChevronRowIndex = -1;
            _hoveredCheckRowIndex = -1;
            InvalidateVisual();
        }
        Cursor = MacCursorType.Arrow;
    }

    public override void OnPointerPressed(MacPointerEventArgs e)
    {
        if (e.Button != MacPointerButton.Left || !IsEnabled)
            return;

        int rowIdx = HitTestRowIndex(e.Position);
        if (rowIdx < 0)
            return;

        MacRect viewport = GetViewportRect();
        MacFlattenedTreeRow row = _visibleRows[rowIdx];
        MacTreeNode node = row.Node;
        MacRect rowRect = GetRowRect(viewport, rowIdx);

        // 1. Disclosure chevron click toggles expand/collapse without disturbing selection
        if (node.HasChildren && GetDisclosureRect(rowRect, row.Depth).Inflate(2f, 2f).Contains(e.Position))
        {
            SetNodeExpandedInternal(node, !node.IsExpanded, animate: true);
            e.Handled = true;
            return;
        }

        // 2. Checkbox click toggles tri-state checkbox
        if (_showCheckBoxes && node.IsEnabled &&
            GetCheckBoxRect(rowRect, row.Depth).Inflate(2f, 2f).Contains(e.Position))
        {
            _pressedCheckRowIndex = rowIdx;
            SetChecked(node, node.CheckState != MacCheckState.Checked);
            e.Handled = true;
            return;
        }

        // 3. Row body click selects node (and double-click toggles expansion / activates)
        if (node.IsEnabled)
        {
            SelectNode(node);
            EnsureNodeVisible(node);
            RowBodyClicked?.Invoke(node);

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
        if (_pressedCheckRowIndex != -1)
        {
            _pressedCheckRowIndex = -1;
            InvalidateVisual();
        }
    }

    public override void OnPointerCaptureLost()
    {
        if (_pressedCheckRowIndex != -1)
        {
            _pressedCheckRowIndex = -1;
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
                int page = Math.Max(1, (int)(GetViewportRect().Height / _rowHeight));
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
                int page = Math.Max(1, (int)(GetViewportRect().Height / _rowHeight));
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
                    if (!_selectedNode.IsExpanded && string.IsNullOrWhiteSpace(_filterText))
                    {
                        SetNodeExpandedInternal(_selectedNode, expanded: true, animate: true);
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
                    if (_selectedNode.HasChildren && _selectedNode.IsExpanded && string.IsNullOrWhiteSpace(_filterText))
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

            case MacKey.Space:
            {
                if (_selectedNode != null && _selectedNode.IsEnabled)
                {
                    if (_showCheckBoxes)
                    {
                        SetChecked(_selectedNode, _selectedNode.CheckState != MacCheckState.Checked);
                    }
                    else if (_selectedNode.HasChildren && string.IsNullOrWhiteSpace(_filterText))
                    {
                        SetNodeExpandedInternal(_selectedNode, !_selectedNode.IsExpanded, animate: true);
                    }
                    e.Handled = true;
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

    private int FindFirstVisibleEnabledChildRow(MacTreeNode parent, int parentRowIdx)
    {
        if (parentRowIdx >= 0 && parentRowIdx + 1 < _visibleRows.Count)
        {
            for (int i = parentRowIdx + 1; i < _visibleRows.Count; i++)
            {
                if (ReferenceEquals(_visibleRows[i].Node.Parent, parent))
                {
                    if (_visibleRows[i].Node.IsEnabled)
                        return i;
                }
                else if (_visibleRows[i].Depth <= _visibleRows[parentRowIdx].Depth)
                {
                    break;
                }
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
        float contentH = Math.Max(_rowHeight, ComputeTotalExtentHeight()) + Padding.Vertical;
        float w = float.IsInfinity(availableSize.Width) ? 280f : availableSize.Width;
        float h = float.IsInfinity(availableSize.Height)
            ? Math.Min(320f, contentH)
            : availableSize.Height;

        _scrollBar.Measure(new MacSize(10f, Math.Max(0f, h - 6f)));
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
            MacRect barRect = new(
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
        LastRenderedRowCount = 0;
        if (Bounds.IsEmpty)
            return;

        MacTheme theme = EffectiveTheme;
        float containerRadiusVal = theme.IsLiquidGlass ? 12f : 8f;
        MacCornerRadius containerRadius = new(containerRadiusVal);

        if (_showContainerChrome)
        {
            if (IsFocused && IsEnabled && ShowFocusRing)
            {
                MacButtonChrome.DrawFocusRing(
                    canvas,
                    Bounds,
                    containerRadiusVal,
                    ApplyElementOpacity(theme.FocusRingColor),
                    squircle: true);
            }

            MacColor bg = theme.IsDark
                ? MacColor.FromRgba(28, 28, 30, 0.90)
                : theme.InputBackground;

            canvas.DrawRoundRect(
                Bounds,
                containerRadius,
                new MacSolidBrush(ApplyElementOpacity(bg)),
                stroke: ApplyElementOpacity(IsFocused && IsEnabled ? theme.AccentColor.WithOpacity(0.65) : theme.BorderLow),
                strokeWidth: 1f,
                squircle: true);
        }

        MacRect viewport = GetViewportRect();
        if (viewport.IsEmpty)
            return;

        if (_visibleRows.Count == 0)
        {
            string emptyText = _emptyText ?? (!string.IsNullOrWhiteSpace(_filterText)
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
                canvas.DrawText(emptyText, viewport, emptyStyle);
            }
            return;
        }

        MacVisibleRange range = MacVirtualizingViewport.ComputeFixedHeightRange(
            _visibleRows.Count,
            _rowHeight,
            _scrollOffsetY,
            viewport.Height,
            overscan: 2);

        if (range.IsEmpty)
            return;

        float rowRadius = theme.IsLiquidGlass ? 7f : 6f;
        MacCornerRadius rowCorner = new(rowRadius);
        bool filterActive = !string.IsNullOrWhiteSpace(_filterText);
        float rightContentPad = _scrollBar.CanScroll ? 14f : 8f;

        canvas.Save();
        canvas.ClipRect(viewport);

        int rendered = 0;
        for (int i = range.StartIndex; i <= range.EndIndex; i++)
        {
            MacFlattenedTreeRow row = _visibleRows[i];
            MacTreeNode node = row.Node;
            MacRect rowRect = GetRowRect(viewport, i);
            rendered++;

            bool isSelected = ReferenceEquals(node, _selectedNode);
            bool isHovered = i == _hoveredRowIndex && node.IsEnabled;
            float nodeAlpha = node.IsEnabled ? 1f : 0.45f;

            // Row background (selection pill / hover tint)
            if (isSelected)
            {
                MacBrush selBrush = MacLinearGradientBrush.Vertical(
                    ApplyElementOpacity(theme.AccentLight),
                    ApplyElementOpacity(theme.AccentColor));
                canvas.DrawRoundRect(rowRect, rowCorner, selBrush, squircle: true);

                MacRect innerRim = rowRect.Deflate(0.75f);
                if (!innerRim.IsEmpty)
                {
                    canvas.DrawRoundRect(
                        innerRim,
                        new MacCornerRadius(Math.Max(1f, rowRadius - 0.75f)),
                        fill: null,
                        stroke: ApplyElementOpacity(MacColor.FromRgba(255, 255, 255, 0.18)),
                        strokeWidth: 0.75f,
                        squircle: true);
                }
            }
            else if (isHovered)
            {
                MacColor hoverBg = theme.IsDark
                    ? MacColor.FromRgba(255, 255, 255, 0.065)
                    : MacColor.FromRgba(0, 0, 0, 0.048);
                canvas.DrawRoundRect(
                    rowRect,
                    rowCorner,
                    new MacSolidBrush(ApplyElementOpacity(hoverBg)),
                    squircle: true);
            }

            // Optional vertical hairline indentation guides
            if (_showIndentGuides && row.Depth > 0)
            {
                MacColor guideColor = isSelected
                    ? MacColor.FromRgba(255, 255, 255, 0.22)
                    : theme.IsDark
                        ? MacColor.FromRgba(255, 255, 255, 0.085)
                        : MacColor.FromRgba(0, 0, 0, 0.075);
                MacColor finalGuide = ApplyElementOpacity(guideColor);

                for (int d = 0; d < row.Depth; d++)
                {
                    float guideX = rowRect.X + LeadingEdgePad + d * _indentWidth + DisclosureSlotWidth * 0.5f;
                    if (guideX < rowRect.Right - 4f)
                    {
                        canvas.DrawLine(
                            new MacPoint(guideX, rowRect.Top),
                            new MacPoint(guideX, rowRect.Bottom),
                            finalGuide,
                            1f,
                            roundCap: false);
                    }
                }
            }

            // Disclosure chevron (> collapsed / v expanded)
            MacRect chevronRect = GetDisclosureRect(rowRect, row.Depth);
            float cursorX = chevronRect.Right + 2f;

            if (node.HasChildren)
            {
                bool chevronHovered = i == _hoveredChevronRowIndex;
                if (chevronHovered && !isSelected)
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

                double progress = ResolveChevronProgress(node, filterActive);
                MacColor chevColor = isSelected
                    ? MacColor.FromRgba(255, 255, 255, chevronHovered ? 1.0 : 0.88)
                    : chevronHovered
                        ? theme.LabelColor
                        : theme.SecondaryLabelColor;

                DrawDisclosureChevron(canvas, chevronRect, progress, ApplyElementOpacity(chevColor));
            }

            // Optional native macOS Squircle tri-state checkbox
            if (_showCheckBoxes)
            {
                MacRect checkRect = GetCheckBoxRect(rowRect, row.Depth);
                bool isChecked = node.CheckState == MacCheckState.Checked;
                bool isIndeterminate = node.CheckState == MacCheckState.Indeterminate;
                bool checkHovered = i == _hoveredCheckRowIndex;
                bool checkPressed = i == _pressedCheckRowIndex;

                if (isSelected && (isChecked || isIndeterminate))
                {
                    canvas.DrawRoundRect(
                        checkRect.Inflate(1f, 1f),
                        new MacCornerRadius(checkRect.Width * (4.5f / 16f) + 1f),
                        fill: null,
                        stroke: ApplyElementOpacity(MacColor.FromRgba(255, 255, 255, 0.55)),
                        strokeWidth: 1f,
                        squircle: true);
                }

                MacSelectorChrome.DrawNativeCheckBox(
                    canvas,
                    checkRect,
                    theme,
                    isChecked,
                    isIndeterminate,
                    checkHovered,
                    checkPressed,
                    c => ApplyElementOpacity(c.MultiplyOpacity(nodeAlpha)));

                cursorX = checkRect.Right + 7f;
            }

            // Leading icon glyph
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

            // Label & optional subtitle
            float textRight = rowRect.Right - rightContentPad;
            float availW = Math.Max(0f, textRight - cursorX);
            if (availW <= 1f)
                continue;

            bool hasSubtitle = !string.IsNullOrWhiteSpace(node.Subtitle);
            MacColor labelColor = (isSelected ? MacColor.White : theme.LabelColor).MultiplyOpacity(nodeAlpha);
            MacColor subColor = (isSelected ? MacColor.FromRgba(255, 255, 255, 0.78) : theme.TertiaryLabelColor)
                .MultiplyOpacity(nodeAlpha);

            if (hasSubtitle && _rowHeight >= 40f)
            {
                MacTextStyle titleStyle = theme.Typography.GetStyle(
                    MacTypographyRole.Body,
                    ApplyElementOpacity(labelColor),
                    MacTextAlignment.Start) with
                {
                    FontSize = 13f,
                    Weight = MacFontWeight.Medium,
                    VerticalAlignment = MacVerticalAlignment.Bottom,
                    Trimming = MacTextTrimming.CharacterEllipsis
                };

                MacTextStyle subStyle = theme.Typography.GetStyle(
                    MacTypographyRole.Subheadline,
                    ApplyElementOpacity(subColor),
                    MacTextAlignment.Start) with
                {
                    FontSize = 11f,
                    VerticalAlignment = MacVerticalAlignment.Top,
                    Trimming = MacTextTrimming.CharacterEllipsis
                };

                float halfH = rowRect.Height * 0.5f;
                canvas.DrawText(node.Label, new MacRect(cursorX, rowRect.Y + 2f, availW, halfH - 1f), titleStyle);
                canvas.DrawText(node.Subtitle!, new MacRect(cursorX, rowRect.Y + halfH + 1f, availW, halfH - 3f), subStyle);
            }
            else
            {
                float labelMaxW = availW;
                if (hasSubtitle)
                {
                    MacTextStyle subStyle = theme.Typography.GetStyle(
                        MacTypographyRole.Subheadline,
                        ApplyElementOpacity(subColor),
                        MacTextAlignment.End) with
                    {
                        FontSize = 11f,
                        VerticalAlignment = MacVerticalAlignment.Center,
                        Trimming = MacTextTrimming.CharacterEllipsis
                    };

                    float subW = Math.Min(availW * 0.42f, MacTextMetrics.MeasureSingleLineWidth(node.Subtitle!, subStyle) + 6f);
                    if (availW - subW > 48f)
                    {
                        MacRect subRect = new(textRight - subW, rowRect.Y, subW, rowRect.Height);
                        canvas.DrawText(node.Subtitle!, subRect, subStyle);
                        labelMaxW = Math.Max(0f, subRect.Left - cursorX - 8f);
                    }
                }

                MacTextStyle titleStyle = theme.Typography.GetStyle(
                    MacTypographyRole.Body,
                    ApplyElementOpacity(labelColor),
                    MacTextAlignment.Start) with
                {
                    FontSize = 13f,
                    Weight = isSelected ? MacFontWeight.Medium : MacFontWeight.Regular,
                    VerticalAlignment = MacVerticalAlignment.Center,
                    Trimming = MacTextTrimming.CharacterEllipsis
                };

                canvas.DrawText(node.Label, new MacRect(cursorX, rowRect.Y, labelMaxW, rowRect.Height), titleStyle);
            }
        }

        canvas.Restore();
        LastRenderedRowCount = rendered;
    }

    private double ResolveChevronProgress(MacTreeNode node, bool filterActive)
    {
        if (filterActive)
            return 1.0;

        if (_chevronSprings.TryGetValue(node, out SpringAnimation? spring))
            return MathHelper.Clamp(spring.Value, -0.1, 1.1);

        return node.IsExpanded ? 1.0 : 0.0;
    }

    internal static void DrawDisclosureChevron(
        IMacCanvas canvas,
        MacRect rect,
        double progress,
        MacColor color)
    {
        float cx = rect.CenterX;
        float cy = rect.CenterY;
        float angleDegrees = (float)(progress * 90.0);
        float halfSpan = Math.Min(rect.Width, rect.Height) * 0.22f;
        float depth = Math.Min(rect.Width, rect.Height) * 0.145f;

        canvas.Save();
        if (Math.Abs(angleDegrees) > 0.01f)
            canvas.Rotate(angleDegrees, cx, cy);

        var path = new MacVectorPath()
            .MoveTo(cx - depth * 0.8f, cy - halfSpan)
            .LineTo(cx + depth * 1.1f, cy)
            .LineTo(cx - depth * 0.8f, cy + halfSpan);

        canvas.DrawPath(path, fill: null, stroke: color, strokeWidth: 1.55f, roundCap: true);
        canvas.Restore();
    }
}
