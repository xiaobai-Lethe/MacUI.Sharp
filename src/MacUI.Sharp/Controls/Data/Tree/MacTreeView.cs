using System.Globalization;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Animation;
using MacUI.Sharp.Compatibility;
using MacUI.Sharp.Core;
using MacUI.Sharp.Data;
using MacUI.Sharp.Facades;
using MacUI.Sharp.Layout;
using MacUI.Sharp.Localization;
using MacUI.Sharp.Primitives;
using MacUI.Sharp.Text;
using MacUI.Sharp.Theme;

namespace MacUI.Sharp.Controls;

/// <summary>
/// Authentic Apple macOS Finder / Xcode Project Navigator hierarchical tree view featuring
/// O(1) virtualized rendering via <see cref="MacVirtualizingViewport"/>, smooth rotating disclosure
/// chevrons, async lazy child loading, single/multi/range selection, pointer drag-reorder and
/// reparenting with cycle protection, <c>F2</c> inline node renaming, optional hairline indent guides,
/// native macOS Squircle tri-state checkboxes with cascading parent/descendant state synchronization,
/// rounded accent selection pills, vertical and horizontal overlay <see cref="MacScrollBar"/> controls,
/// and full keyboard navigation.
/// </summary>
public class MacTreeView : MacElement
{
    private const float RowHorizontalInset = 4f;
    private const float LeadingEdgePad = 6f;
    private const float DisclosureSlotWidth = 18f;
    private const float CheckBoxSize = 15f;
    private const float IconSize = 14.5f;
    private const float DragStartThreshold = 5f;
    private const float HorizontalWheelStep = 40f;

    private enum DragDropPosition
    {
        None = 0,
        Before = 1,
        Inside = 2,
        After = 3
    }

    private readonly List<MacTreeNode> _roots = new();
    private readonly List<MacFlattenedTreeRow> _visibleRows = new();
    private readonly List<MacTreeNode> _selectedNodes = new();
    private readonly HashSet<MacTreeNode> _selectedNodeSet = new();
    private readonly Dictionary<MacTreeNode, SpringAnimation> _chevronSprings = new();
    private readonly MacScrollBar _scrollBar;
    private readonly MacScrollBar _horizontalScrollBar;
    private readonly IMacClipboard _fallbackClipboard = new InMemoryClipboard();

    private MacSelectionMode _selectionMode = MacSelectionMode.Single;
    private MacTreeNode? _selectedNode;
    private MacTreeNode? _selectionAnchorNode;

    private bool _showCheckBoxes;
    private bool _cascadeCheckState = true;
    private bool _showIndentGuides = true;
    private bool _showContainerChrome = true;
    private bool _allowDragReorder;
    private bool _allowInlineRename = true;

    private float _rowHeight = 28f;
    private float _indentWidth = 18f;
    private float _scrollOffsetY;
    private float _scrollOffsetX;
    private float _contentMaxWidth;
    private string _filterText = string.Empty;
    private string? _emptyText;

    // Hover & checkbox interaction state
    private int _hoveredRowIndex = -1;
    private int _hoveredChevronRowIndex = -1;
    private int _hoveredCheckRowIndex = -1;
    private int _pressedCheckRowIndex = -1;

    // Drag-reorder / reparent interaction state
    private MacTreeNode? _dragCandidateNode;
    private MacPoint _dragStartPoint;
    private bool _isDraggingNode;
    private int _dropTargetRowIndex = -1;
    private DragDropPosition _dropPosition = DragDropPosition.None;

    // Inline rename state
    private string _renameDraftText = string.Empty;
    private int _renameCaretIndex;
    private MacTextSelection _renameSelection = MacTextSelection.Empty;
    private double _renameCaretTimer;
    private bool _renameCaretVisible = true;
    private MacRect _lastRenameEditorRect = MacRect.Empty;
    private MacRect _lastRenameCaretRect = MacRect.Empty;

    // Async lazy load animation state
    private int _activeLazyLoadCount;
    private float _loadingSpinnerAngle;

    private int _suppressNodeChanged;
    private bool _suppressChildLayoutInvalidation;

    /// <summary>
    /// Raised when <see cref="SelectedNode"/> (the primary selection) changes.
    /// </summary>
    public event Action<MacTreeNode?>? SelectionChanged;

    /// <summary>
    /// Raised when the set of <see cref="SelectedNodes"/> changes.
    /// </summary>
    public event Action<IReadOnlyList<MacTreeNode>>? SelectedNodesChanged;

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
    /// Raised when a node is moved or reparented via <see cref="TryMoveNode"/> or interactive drag-and-drop.
    /// Arguments are <c>(movedNode, newParent, newIndex)</c>.
    /// </summary>
    public event Action<MacTreeNode, MacTreeNode?, int>? NodeMoved;

    /// <summary>
    /// Raised when an inline rename is committed via <see cref="CommitRename"/>.
    /// Arguments are <c>(node, oldLabel, newLabel)</c>.
    /// </summary>
    public event Action<MacTreeNode, string, string>? NodeRenamed;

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

        _horizontalScrollBar = new MacScrollBar { Orientation = MacOrientation.Horizontal };
        _horizontalScrollBar.OffsetChanged += OnHorizontalScrollBarOffsetChanged;
        AddChild(_horizontalScrollBar);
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
                SelectNode(null);
            }
            else if (_selectionMode == MacSelectionMode.Single && _selectedNodes.Count > 1)
            {
                MacTreeNode keep = _selectedNode != null && _selectedNodeSet.Contains(_selectedNode)
                    ? _selectedNode
                    : _selectedNodes[0];

                bool primaryChanged = !ReferenceEquals(_selectedNode, keep);
                _selectedNodes.Clear();
                _selectedNodeSet.Clear();
                _selectedNodes.Add(keep);
                _selectedNodeSet.Add(keep);
                _selectedNode = keep;
                _selectionAnchorNode = keep;

                InvalidateVisual();
                if (primaryChanged)
                    SelectionChanged?.Invoke(_selectedNode);
                SelectedNodesChanged?.Invoke(_selectedNodes);
            }
        }
    }

    /// <summary>
    /// Currently selected primary tree node, or <see langword="null"/> when no node is selected.
    /// </summary>
    public MacTreeNode? SelectedNode
    {
        get => _selectedNode;
        set => SelectNode(value);
    }

    /// <summary>
    /// Ordered read-only list of all currently selected tree nodes.
    /// </summary>
    public IReadOnlyList<MacTreeNode> SelectedNodes => _selectedNodes;

    /// <summary>
    /// Enables pointer drag-and-drop reordering and reparenting of tree nodes when <see langword="true"/>.
    /// </summary>
    public bool AllowDragReorder
    {
        get => _allowDragReorder;
        set
        {
            if (_allowDragReorder == value)
                return;
            _allowDragReorder = value;
            if (!_allowDragReorder)
                CancelDrag();
        }
    }

    /// <summary>
    /// Enables <c>F2</c> / programmatic inline node renaming when <see langword="true"/>.
    /// Defaults to <see langword="true"/>.
    /// </summary>
    public bool AllowInlineRename
    {
        get => _allowInlineRename;
        set
        {
            if (_allowInlineRename == value)
                return;
            _allowInlineRename = value;
            if (!_allowInlineRename && RenamingNode != null)
                CancelRename();
        }
    }

    /// <summary>
    /// Node currently being renamed inline, or <see langword="null"/> when not renaming.
    /// </summary>
    public MacTreeNode? RenamingNode { get; private set; }

    /// <summary>
    /// Current draft label text inside the active inline rename editor.
    /// </summary>
    public string RenameDraftText
    {
        get => _renameDraftText;
        set
        {
            string next = value ?? string.Empty;
            if (string.Equals(_renameDraftText, next, StringComparison.Ordinal))
                return;

            _renameDraftText = next;
            _renameCaretIndex = _renameDraftText.Length;
            _renameSelection = MacTextSelection.CaretAt(_renameCaretIndex);
            ResetRenameCaretBlink();
            InvalidateVisual();
        }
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
            RecomputeContentMaxWidth();
            ClampScrollOffset();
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
            RecomputeContentMaxWidth();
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
            RecomputeContentMaxWidth();
            ClampScrollOffset();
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
    /// Current horizontal scroll offset in DIP.
    /// </summary>
    public float ScrollOffsetX
    {
        get => _scrollOffsetX;
        set => SetScrollOffsetX(value, wakeOverlay: true);
    }

    /// <summary>
    /// Maximum horizontal scroll offset based on current visible row width extent and viewport width.
    /// </summary>
    public float MaxScrollOffsetX => ComputeMaxScrollOffsetX();

    /// <summary>
    /// Maximum measured row content width across all currently visible rows in DIP.
    /// </summary>
    public float ContentMaxWidth => _contentMaxWidth;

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
            RebuildFlattenedNodes();
            SetScrollOffset(0f, wakeOverlay: false);
            SetScrollOffsetX(0f, wakeOverlay: false);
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
    /// Returns <see langword="true"/> when inline node renaming is actively accepting keyboard text input.
    /// </summary>
    public override bool IsAcceptingTextInput => RenamingNode != null;

    /// <summary>
    /// Returns the active caret rectangle while inline renaming so OS IME candidate windows align cleanly.
    /// </summary>
    public override MacRect? GetImeCaretRect() =>
        RenamingNode != null && !_lastRenameCaretRect.IsEmpty ? _lastRenameCaretRect : (MacRect?)null;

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

        RebuildFlattenedNodes();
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

        CancelDrag();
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

        bool setChanged = false;
        for (int i = _selectedNodes.Count - 1; i >= 0; i--)
        {
            MacTreeNode candidate = _selectedNodes[i];
            if (!ContainsNodeInTree(candidate))
            {
                _selectedNodes.RemoveAt(i);
                _selectedNodeSet.Remove(candidate);
                setChanged = true;
            }
        }

        if (_selectionAnchorNode != null && !ContainsNodeInTree(_selectionAnchorNode))
            _selectionAnchorNode = _selectedNodes.Count > 0 ? _selectedNodes[0] : null;

        bool primaryChanged = false;
        if (_selectedNode != null && !ContainsNodeInTree(_selectedNode))
        {
            _selectedNode = _selectedNodes.Count > 0 ? _selectedNodes[0] : null;
            primaryChanged = true;
        }

        _hoveredRowIndex = -1;
        _hoveredChevronRowIndex = -1;
        _hoveredCheckRowIndex = -1;
        _pressedCheckRowIndex = -1;

        RebuildFlattenedNodes();
        ClampScrollOffset();
        InvalidateMeasure();
        InvalidateVisual();

        if (primaryChanged)
            SelectionChanged?.Invoke(_selectedNode);
        if (setChanged)
            SelectedNodesChanged?.Invoke(_selectedNodes);
    }

    /// <summary>
    /// Removes all root nodes and clears selection.
    /// </summary>
    public void ClearRoots()
    {
        bool hadPrimary = _selectedNode != null;
        bool hadAnySelected = _selectedNodes.Count > 0;

        CancelDrag();
        CancelRename();

        DetachRootSubscriptions();
        _roots.Clear();
        _visibleRows.Clear();
        _chevronSprings.Clear();
        _selectedNodes.Clear();
        _selectedNodeSet.Clear();
        _selectedNode = null;
        _selectionAnchorNode = null;
        _hoveredRowIndex = -1;
        _hoveredChevronRowIndex = -1;
        _hoveredCheckRowIndex = -1;
        _pressedCheckRowIndex = -1;
        _scrollOffsetY = 0f;
        _scrollOffsetX = 0f;
        _contentMaxWidth = 0f;
        SyncScrollBarMetrics();
        InvalidateMeasure();
        InvalidateVisual();

        if (hadPrimary)
            SelectionChanged?.Invoke(null);
        if (hadAnySelected)
            SelectedNodesChanged?.Invoke(_selectedNodes);
    }

    /// <summary>
    /// Expands <paramref name="node"/> and rebuilds <see cref="VisibleRows"/>.
    /// Automatically invokes <see cref="MacTreeNode.LoadChildrenAsync"/> if the node declares
    /// <see cref="MacTreeNode.HasUnrealizedChildren"/> and <see cref="MacTreeNode.ChildrenLoader"/>.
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
    /// Returns <see langword="true"/> if <paramref name="node"/> is currently included in <see cref="SelectedNodes"/>.
    /// </summary>
    public bool IsNodeSelected(MacTreeNode? node) =>
        node != null && _selectedNodeSet.Contains(node);

    /// <summary>
    /// Exclusively selects <paramref name="node"/> (or clears selection when <see langword="null"/>)
    /// and raises <see cref="SelectionChanged"/> / <see cref="SelectedNodesChanged"/> when changed.
    /// </summary>
    public void SelectNode(MacTreeNode? node)
    {
        if (node != null && (!node.IsEnabled || _selectionMode == MacSelectionMode.None))
            return;

        if (node == null)
        {
            if (_selectedNode == null && _selectedNodes.Count == 0)
                return;

            bool primaryChanged = _selectedNode != null;
            bool setChanged = _selectedNodes.Count > 0;
            _selectedNodes.Clear();
            _selectedNodeSet.Clear();
            _selectedNode = null;
            _selectionAnchorNode = null;
            InvalidateVisual();

            if (primaryChanged)
                SelectionChanged?.Invoke(null);
            if (setChanged)
                SelectedNodesChanged?.Invoke(_selectedNodes);
            return;
        }

        if (ReferenceEquals(_selectedNode, node) && _selectedNodes.Count == 1 && _selectedNodeSet.Contains(node))
            return;

        bool primaryDiff = !ReferenceEquals(_selectedNode, node);
        bool setDiff = _selectedNodes.Count != 1 || !ReferenceEquals(_selectedNodes[0], node);

        _selectedNodes.Clear();
        _selectedNodeSet.Clear();
        _selectedNodes.Add(node);
        _selectedNodeSet.Add(node);
        _selectedNode = node;
        _selectionAnchorNode = node;
        InvalidateVisual();

        if (primaryDiff)
            SelectionChanged?.Invoke(_selectedNode);
        if (setDiff)
            SelectedNodesChanged?.Invoke(_selectedNodes);
    }

    /// <summary>
    /// Clears all selected nodes.
    /// </summary>
    public void ClearSelection() => SelectNode(null);

    /// <summary>
    /// Selects all currently visible enabled nodes when <see cref="SelectionMode"/> is
    /// <see cref="MacSelectionMode.Multiple"/>.
    /// </summary>
    public void SelectAllVisible()
    {
        if (_selectionMode != MacSelectionMode.Multiple || _visibleRows.Count == 0)
            return;

        var nextList = new List<MacTreeNode>(_visibleRows.Count);
        for (int i = 0; i < _visibleRows.Count; i++)
        {
            MacTreeNode candidate = _visibleRows[i].Node;
            if (candidate.IsEnabled)
                nextList.Add(candidate);
        }

        if (nextList.Count == 0)
            return;

        bool setDiff = !AreNodeListsIdentical(_selectedNodes, nextList);
        MacTreeNode nextPrimary = _selectedNode != null && nextList.Contains(_selectedNode)
            ? _selectedNode
            : nextList[0];
        bool primaryDiff = !ReferenceEquals(_selectedNode, nextPrimary);

        if (!setDiff && !primaryDiff)
            return;

        _selectedNodes.Clear();
        _selectedNodeSet.Clear();
        for (int i = 0; i < nextList.Count; i++)
        {
            MacTreeNode item = nextList[i];
            _selectedNodes.Add(item);
            _selectedNodeSet.Add(item);
        }

        _selectedNode = nextPrimary;
        if (_selectionAnchorNode == null || !_selectedNodeSet.Contains(_selectionAnchorNode))
            _selectionAnchorNode = nextList[0];

        InvalidateVisual();

        if (primaryDiff)
            SelectionChanged?.Invoke(_selectedNode);
        if (setDiff)
            SelectedNodesChanged?.Invoke(_selectedNodes);
    }

    /// <summary>
    /// Moves or reparents <paramref name="node"/> beneath <paramref name="newParent"/> (or into <see cref="Roots"/>
    /// when <paramref name="newParent"/> is <see langword="null"/>) at <paramref name="insertIndex"/>, enforcing
    /// ancestor cycle protection (<c>!newParent.IsDescendantOf(node)</c>) and <see cref="MacTreeNode.CanDrop"/>.
    /// </summary>
    public bool TryMoveNode(MacTreeNode node, MacTreeNode? newParent, int insertIndex)
    {
        if (node == null || !ContainsNodeInTree(node))
            return false;

        if (newParent != null)
        {
            if (!ContainsNodeInTree(newParent))
                return false;
            if (newParent.IsDescendantOf(node))
                return false;
            if (!newParent.CanDrop)
                return false;
        }

        MacTreeNode? oldParent = node.Parent;
        int finalIndex;

        if (newParent == null)
        {
            if (oldParent == null)
            {
                int currentIndex = _roots.IndexOf(node);
                if (currentIndex < 0)
                    return false;

                int clampedSlot = MathHelper.Clamp(insertIndex, 0, _roots.Count);
                int targetIndex = clampedSlot > currentIndex ? clampedSlot - 1 : clampedSlot;
                if (targetIndex == currentIndex)
                    return false;

                _roots.RemoveAt(currentIndex);
                _roots.Insert(targetIndex, node);
                finalIndex = targetIndex;
            }
            else
            {
                int clampedSlot = MathHelper.Clamp(insertIndex, 0, _roots.Count);
                _suppressNodeChanged++;
                try
                {
                    if (!oldParent.RemoveChild(node))
                        return false;
                    _roots.Insert(clampedSlot, node);
                    node.TreeChanged += OnNodeTreeChanged;
                }
                finally
                {
                    _suppressNodeChanged--;
                }

                finalIndex = clampedSlot;
            }
        }
        else
        {
            if (ReferenceEquals(oldParent, newParent))
            {
                int currentIndex = IndexOfChild(newParent, node);
                if (currentIndex < 0)
                    return false;

                int clampedSlot = MathHelper.Clamp(insertIndex, 0, newParent.Children.Count);
                int targetIndex = clampedSlot > currentIndex ? clampedSlot - 1 : clampedSlot;
                if (targetIndex == currentIndex)
                    return false;

                _suppressNodeChanged++;
                try
                {
                    newParent.InsertChild(clampedSlot, node);
                }
                finally
                {
                    _suppressNodeChanged--;
                }

                finalIndex = targetIndex;
            }
            else
            {
                int clampedSlot = MathHelper.Clamp(insertIndex, 0, newParent.Children.Count);
                _suppressNodeChanged++;
                try
                {
                    if (oldParent == null)
                    {
                        if (!_roots.Remove(node))
                            return false;
                        node.TreeChanged -= OnNodeTreeChanged;
                    }

                    newParent.InsertChild(clampedSlot, node);
                }
                finally
                {
                    _suppressNodeChanged--;
                }

                finalIndex = clampedSlot;
            }
        }

        RebuildFlattenedNodes();
        if (RenamingNode != null && FindVisibleRowIndex(RenamingNode) < 0)
            ClearRenameState();
        ClampScrollOffset();
        InvalidateMeasure();
        InvalidateVisual();
        NodeMoved?.Invoke(node, newParent, finalIndex);
        return true;
    }

    /// <summary>
    /// Enters inline rename mode for <paramref name="node"/> (or <see cref="SelectedNode"/> when <see langword="null"/>),
    /// provided <see cref="AllowInlineRename"/> and <see cref="MacTreeNode.CanRename"/> are enabled.
    /// </summary>
    public bool BeginRename(MacTreeNode? node = null)
    {
        MacTreeNode? target = node ?? _selectedNode;
        if (!IsEnabled || !_allowInlineRename || target == null || !target.IsEnabled || !target.CanRename)
            return false;

        if (!ContainsNodeInTree(target))
            return false;

        CancelDrag();

        if (ReferenceEquals(RenamingNode, target))
        {
            ResetRenameCaretBlink();
            InvalidateVisual();
            return true;
        }

        RenamingNode = target;
        _renameDraftText = target.Label;
        _renameCaretIndex = _renameDraftText.Length;
        _renameSelection = MacTextSelection.CaretAt(_renameCaretIndex);
        _lastRenameEditorRect = MacRect.Empty;
        _lastRenameCaretRect = MacRect.Empty;
        ResetRenameCaretBlink();

        if (!IsNodeSelected(target) && _selectionMode != MacSelectionMode.None)
            SelectNode(target);

        EnsureNodeVisible(target);
        InvalidateVisual();
        return true;
    }

    /// <summary>
    /// Commits the active inline rename draft to <see cref="RenamingNode"/>, updating <see cref="MacTreeNode.Label"/>
    /// and raising <see cref="NodeRenamed"/> when the label changed to a non-empty value.
    /// </summary>
    public bool CommitRename()
    {
        MacTreeNode? target = RenamingNode;
        if (target == null)
            return false;

        string oldLabel = target.Label;
        string newLabel = _renameDraftText;

        ClearRenameState();

        if (string.IsNullOrWhiteSpace(newLabel) || string.Equals(oldLabel, newLabel, StringComparison.Ordinal))
        {
            InvalidateVisual();
            return false;
        }

        _suppressNodeChanged++;
        try
        {
            target.Label = newLabel;
        }
        finally
        {
            _suppressNodeChanged--;
        }

        RebuildFlattenedNodes();
        ClampScrollOffset();
        InvalidateMeasure();
        InvalidateVisual();
        NodeRenamed?.Invoke(target, oldLabel, newLabel);
        return true;
    }

    /// <summary>
    /// Cancels the active inline rename without modifying <see cref="MacTreeNode.Label"/> or raising <see cref="NodeRenamed"/>.
    /// </summary>
    public void CancelRename()
    {
        if (RenamingNode == null)
            return;

        ClearRenameState();
        InvalidateVisual();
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
        RebuildFlattenedNodes();
        ClampScrollOffset();
        InvalidateMeasure();
        InvalidateVisual();
    }

    private void OnNodeTreeChanged()
    {
        if (_suppressNodeChanged > 0)
            return;

        DispatchToUi(RefreshFromTreeChange);
    }

    private void RefreshFromTreeChange()
    {
        if (_suppressNodeChanged > 0)
            return;

        RebuildFlattenedNodes();
        ClampScrollOffset();
        InvalidateMeasure();
        InvalidateVisual();
    }

    private static void DispatchToUi(Action action)
    {
        if (MacDispatcher.CheckAccess())
            action();
        else
            MacDispatcher.Post(action);
    }

    private static bool HasExpandDisclosure(MacTreeNode node) =>
        node.Children.Count > 0 || node.HasUnrealizedChildren || node.IsLoadingChildren;

    private void SetNodeExpandedInternal(MacTreeNode node, bool expanded, bool animate)
    {
        if (node.IsExpanded == expanded)
        {
            if (expanded && node.HasUnrealizedChildren && node.ChildrenLoader != null && !node.IsLoadingChildren)
                TriggerLazyLoad(node);
            return;
        }

        if (animate && HasExpandDisclosure(node))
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

        RebuildFlattenedNodes();
        ClampScrollOffset();
        InvalidateMeasure();
        InvalidateVisual();
        NodeExpandedChanged?.Invoke(node, expanded);

        if (expanded && node.HasUnrealizedChildren && node.ChildrenLoader != null && !node.IsLoadingChildren)
        {
            TriggerLazyLoad(node);
        }
    }

    private void TriggerLazyLoad(MacTreeNode node)
    {
        _ = LoadNodeChildrenCoreAsync(node);
    }

    private async Task LoadNodeChildrenCoreAsync(MacTreeNode node)
    {
        Interlocked.Increment(ref _activeLazyLoadCount);
        try
        {
            DispatchToUi(() => InvalidateVisual());
            await node.LoadChildrenAsync().ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            // Graceful cancellation during expand-triggered lazy load.
        }
        catch (Exception)
        {
            // Prevent unobserved background exceptions; HasUnrealizedChildren stays intact so users can retry.
        }
        finally
        {
            Interlocked.Decrement(ref _activeLazyLoadCount);
            DispatchToUi(() =>
            {
                RebuildFlattenedNodes();
                ClampScrollOffset();
                InvalidateMeasure();
                InvalidateVisual();
            });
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

        RebuildFlattenedNodes();
        ClampScrollOffset();
        InvalidateMeasure();
        InvalidateVisual();

        for (int i = 0; i < changed.Count; i++)
        {
            MacTreeNode node = changed[i];
            NodeExpandedChanged?.Invoke(node, expanded);
            if (expanded && node.HasUnrealizedChildren && node.ChildrenLoader != null && !node.IsLoadingChildren)
                TriggerLazyLoad(node);
        }
    }

    private static void ApplyExpandedRecursive(MacTreeNode node, bool expanded, List<MacTreeNode> changed)
    {
        if (HasExpandDisclosure(node) && node.IsExpanded != expanded)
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

    private void RebuildFlattenedNodes()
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

        RecomputeContentMaxWidth();

        if (_hoveredRowIndex >= _visibleRows.Count)
        {
            _hoveredRowIndex = -1;
            _hoveredChevronRowIndex = -1;
            _hoveredCheckRowIndex = -1;
        }

        if (_dropTargetRowIndex >= _visibleRows.Count)
        {
            _dropTargetRowIndex = -1;
            _dropPosition = DragDropPosition.None;
        }
    }

    private void RecomputeContentMaxWidth()
    {
        if (_visibleRows.Count == 0)
        {
            _contentMaxWidth = 0f;
            return;
        }

        MacTheme theme = EffectiveTheme;
        MacTextStyle labelStyle = theme.Typography.GetStyle(
            MacTypographyRole.Body,
            theme.LabelColor,
            MacTextAlignment.Start) with
        {
            FontSize = 13f,
            Weight = MacFontWeight.Medium,
            WordWrap = false,
            Trimming = MacTextTrimming.None
        };

        MacTextStyle subStyle = theme.Typography.GetStyle(
            MacTypographyRole.Subheadline,
            theme.TertiaryLabelColor,
            MacTextAlignment.Start) with
        {
            FontSize = 11f,
            WordWrap = false,
            Trimming = MacTextTrimming.None
        };

        float maxWidth = 0f;
        for (int i = 0; i < _visibleRows.Count; i++)
        {
            float rowW = ComputeRowContentWidth(_visibleRows[i], labelStyle, subStyle);
            if (rowW > maxWidth)
                maxWidth = rowW;
        }

        _contentMaxWidth = maxWidth;
    }

    private float ComputeRowContentWidth(MacFlattenedTreeRow row, MacTextStyle labelStyle, MacTextStyle subStyle)
    {
        MacTreeNode node = row.Node;
        float x = RowHorizontalInset + LeadingEdgePad + row.Depth * _indentWidth + DisclosureSlotWidth + 2f;
        if (_showCheckBoxes)
            x += CheckBoxSize + 7f;
        if (node.Icon != MacIconGlyph.None)
            x += IconSize + 6f;

        float labelW = MacTextMetrics.MeasureSingleLineWidth(node.Label, labelStyle);
        bool hasSubtitle = !string.IsNullOrWhiteSpace(node.Subtitle);
        if (hasSubtitle)
        {
            float subW = MacTextMetrics.MeasureSingleLineWidth(node.Subtitle!, subStyle);
            x += _rowHeight >= 40f ? Math.Max(labelW, subW) : (labelW + 14f + subW);
        }
        else
        {
            x += labelW;
        }

        return x + RowHorizontalInset + 16f;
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

    private static int IndexOfChild(MacTreeNode parent, MacTreeNode child)
    {
        IReadOnlyList<MacTreeNode> children = parent.Children;
        for (int i = 0; i < children.Count; i++)
        {
            if (ReferenceEquals(children[i], child))
                return i;
        }
        return -1;
    }

    private int GetIndexInParent(MacTreeNode node)
    {
        if (node.Parent == null)
            return _roots.IndexOf(node);
        return IndexOfChild(node.Parent, node);
    }

    private static bool AreNodeListsIdentical(List<MacTreeNode> a, List<MacTreeNode> b)
    {
        if (a.Count != b.Count)
            return false;

        for (int i = 0; i < a.Count; i++)
        {
            if (!ReferenceEquals(a[i], b[i]))
                return false;
        }
        return true;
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

    private void ToggleNodeSelection(MacTreeNode node)
    {
        if (_selectionMode != MacSelectionMode.Multiple || !node.IsEnabled)
            return;

        bool primaryChanged = false;
        if (_selectedNodeSet.Remove(node))
        {
            _selectedNodes.Remove(node);
            if (ReferenceEquals(_selectedNode, node))
            {
                _selectedNode = _selectedNodes.Count > 0 ? _selectedNodes[_selectedNodes.Count - 1] : null;
                primaryChanged = true;
            }
            if (_selectedNodes.Count == 0)
                _selectionAnchorNode = null;
        }
        else
        {
            _selectedNodeSet.Add(node);
            _selectedNodes.Add(node);
            if (!ReferenceEquals(_selectedNode, node))
            {
                _selectedNode = node;
                primaryChanged = true;
            }
            _selectionAnchorNode = node;
        }

        InvalidateVisual();
        if (primaryChanged)
            SelectionChanged?.Invoke(_selectedNode);
        SelectedNodesChanged?.Invoke(_selectedNodes);
    }

    private void SelectVisibleRange(int targetRowIdx)
    {
        if (targetRowIdx < 0 || targetRowIdx >= _visibleRows.Count)
            return;

        if (_selectionMode != MacSelectionMode.Multiple)
        {
            SelectNode(_visibleRows[targetRowIdx].Node);
            return;
        }

        int anchorIdx = FindVisibleRowIndex(_selectionAnchorNode);
        if (anchorIdx < 0)
            anchorIdx = FindVisibleRowIndex(_selectedNode);
        if (anchorIdx < 0)
            anchorIdx = targetRowIdx;

        int start = Math.Min(anchorIdx, targetRowIdx);
        int end = Math.Max(anchorIdx, targetRowIdx);

        var nextList = new List<MacTreeNode>(end - start + 1);
        for (int i = start; i <= end; i++)
        {
            MacTreeNode candidate = _visibleRows[i].Node;
            if (candidate.IsEnabled)
                nextList.Add(candidate);
        }

        if (nextList.Count == 0)
            return;

        MacTreeNode targetNode = _visibleRows[targetRowIdx].Node;
        MacTreeNode nextPrimary = targetNode.IsEnabled ? targetNode : nextList[nextList.Count - 1];

        bool setDiff = !AreNodeListsIdentical(_selectedNodes, nextList);
        bool primaryDiff = !ReferenceEquals(_selectedNode, nextPrimary);

        _selectionAnchorNode = _visibleRows[anchorIdx].Node;

        if (!setDiff && !primaryDiff)
            return;

        _selectedNodes.Clear();
        _selectedNodeSet.Clear();
        for (int i = 0; i < nextList.Count; i++)
        {
            MacTreeNode item = nextList[i];
            _selectedNodes.Add(item);
            _selectedNodeSet.Add(item);
        }

        _selectedNode = nextPrimary;
        InvalidateVisual();

        if (primaryDiff)
            SelectionChanged?.Invoke(_selectedNode);
        if (setDiff)
            SelectedNodesChanged?.Invoke(_selectedNodes);
    }

    private void ApplyNavigationSelection(int targetRowIdx, bool extendRange)
    {
        if (targetRowIdx < 0 || targetRowIdx >= _visibleRows.Count)
            return;

        if (extendRange && _selectionMode == MacSelectionMode.Multiple)
            SelectVisibleRange(targetRowIdx);
        else
            SelectNode(_visibleRows[targetRowIdx].Node);

        EnsureNodeVisible(_visibleRows[targetRowIdx].Node);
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

    private float ComputeMaxScrollOffsetX()
    {
        float viewportW = GetViewportRect().Width;
        if (viewportW <= 0f)
            return 0f;

        return Math.Max(0f, _contentMaxWidth - viewportW);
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

    private void SetScrollOffsetX(float value, bool wakeOverlay)
    {
        float safe = Math.Max(0f, value);
        float clamped = !Bounds.IsEmpty ? MathHelper.Clamp(safe, 0f, ComputeMaxScrollOffsetX()) : safe;
        if (MathHelper.Approximately(_scrollOffsetX, clamped))
        {
            if (wakeOverlay)
                _horizontalScrollBar.WakeOverlay();
            return;
        }

        _scrollOffsetX = clamped;
        _horizontalScrollBar.Offset = _scrollOffsetX;
        if (wakeOverlay)
            _horizontalScrollBar.WakeOverlay();
        InvalidateVisual();
    }

    private void ClampScrollOffset(bool arrangeScrollBars = true)
    {
        _scrollOffsetY = MathHelper.Clamp(_scrollOffsetY, 0f, ComputeMaxScrollOffset());
        _scrollOffsetX = !Bounds.IsEmpty
            ? MathHelper.Clamp(_scrollOffsetX, 0f, ComputeMaxScrollOffsetX())
            : Math.Max(0f, _scrollOffsetX);
        SyncScrollBarMetrics(arrangeScrollBars);
    }

    private void SyncScrollBarMetrics(bool arrangeScrollBars = true)
    {
        bool prevSuppress = _suppressChildLayoutInvalidation;
        _suppressChildLayoutInvalidation = true;
        try
        {
            MacRect viewport = GetViewportRect();
            float viewportH = viewport.Height;
            float extentH = ComputeTotalExtentHeight();
            _scrollBar.ViewportSize = viewportH;
            _scrollBar.ExtentSize = extentH;
            _scrollBar.Offset = _scrollOffsetY;
            _scrollBar.IsVisible = _scrollBar.CanScroll;

            float viewportW = viewport.Width;
            _horizontalScrollBar.ViewportSize = viewportW;
            _horizontalScrollBar.ExtentSize = _contentMaxWidth;
            _horizontalScrollBar.Offset = _scrollOffsetX;
            _horizontalScrollBar.IsVisible = _horizontalScrollBar.CanScroll;

            if (arrangeScrollBars && !Bounds.IsEmpty)
                ArrangeScrollBars(Bounds);
        }
        finally
        {
            _suppressChildLayoutInvalidation = prevSuppress;
        }
    }

    private void ArrangeScrollBars(MacRect bounds)
    {
        if (bounds.IsEmpty)
            return;

        bool showV = _scrollBar.CanScroll;
        bool showH = _horizontalScrollBar.CanScroll;
        float vReserve = showV ? 10f : 0f;
        float hReserve = showH ? 10f : 0f;

        MacRect vBarRect = new(
            bounds.Right - 11f,
            bounds.Top + 3f,
            10f,
            Math.Max(0f, bounds.Height - 6f - hReserve));
        if (_scrollBar.IsVisible && _scrollBar.IsMeasureDirty)
            _scrollBar.Measure(vBarRect.Size);
        _scrollBar.Arrange(vBarRect);

        MacRect hBarRect = new(
            bounds.Left + 3f,
            bounds.Bottom - 11f,
            Math.Max(0f, bounds.Width - 6f - vReserve),
            10f);
        if (_horizontalScrollBar.IsVisible && _horizontalScrollBar.IsMeasureDirty)
            _horizontalScrollBar.Measure(hBarRect.Size);
        _horizontalScrollBar.Arrange(hBarRect);
    }

    private void OnScrollBarOffsetChanged(float newOffset)
    {
        float clamped = MathHelper.Clamp(newOffset, 0f, ComputeMaxScrollOffset());
        if (MathHelper.Approximately(_scrollOffsetY, clamped))
            return;

        _scrollOffsetY = clamped;
        InvalidateVisual();
    }

    private void OnHorizontalScrollBarOffsetChanged(float newOffset)
    {
        float clamped = MathHelper.Clamp(newOffset, 0f, ComputeMaxScrollOffsetX());
        if (MathHelper.Approximately(_scrollOffsetX, clamped))
            return;

        _scrollOffsetX = clamped;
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
        float x = rowRect.X + LeadingEdgePad + depth * _indentWidth - _scrollOffsetX;
        float y = rowRect.Y + (rowRect.Height - DisclosureSlotWidth) * 0.5f;
        return new MacRect(x, y, DisclosureSlotWidth, DisclosureSlotWidth);
    }

    private MacRect GetCheckBoxRect(MacRect rowRect, int depth)
    {
        float x = rowRect.X + LeadingEdgePad + depth * _indentWidth + DisclosureSlotWidth + 2f - _scrollOffsetX;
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

    private void CancelDrag()
    {
        if (_dragCandidateNode == null && !_isDraggingNode && _dropTargetRowIndex == -1 && _dropPosition == DragDropPosition.None)
            return;

        _dragCandidateNode = null;
        _isDraggingNode = false;
        _dropTargetRowIndex = -1;
        _dropPosition = DragDropPosition.None;
        Cursor = MacCursorType.Arrow;
        InvalidateVisual();
    }

    private void UpdateDragTarget(MacPoint pointerPosition)
    {
        MacTreeNode? dragged = _dragCandidateNode;
        if (dragged == null || _visibleRows.Count == 0)
        {
            _dropTargetRowIndex = -1;
            _dropPosition = DragDropPosition.None;
            return;
        }

        MacRect viewport = GetViewportRect();
        if (viewport.IsEmpty || !viewport.Contains(pointerPosition))
        {
            _dropTargetRowIndex = -1;
            _dropPosition = DragDropPosition.None;
            return;
        }

        double contentY = (pointerPosition.Y - viewport.Y) + (double)_scrollOffsetY;
        int hitRow = (int)Math.Floor(contentY / (double)_rowHeight);
        DragDropPosition candidatePos;

        if (hitRow < 0)
        {
            hitRow = 0;
            candidatePos = DragDropPosition.Before;
        }
        else if (hitRow >= _visibleRows.Count)
        {
            hitRow = _visibleRows.Count - 1;
            candidatePos = DragDropPosition.After;
        }
        else
        {
            float rowTop = (float)(viewport.Y + (hitRow * (double)_rowHeight - (double)_scrollOffsetY));
            float rel = MathHelper.Clamp((pointerPosition.Y - rowTop) / _rowHeight, 0f, 1f);
            if (rel < 0.25f)
            {
                candidatePos = DragDropPosition.Before;
            }
            else if (rel > 0.75f)
            {
                candidatePos = DragDropPosition.After;
            }
            else
            {
                MacTreeNode hoverNode = _visibleRows[hitRow].Node;
                candidatePos = hoverNode.CanDrop
                    ? DragDropPosition.Inside
                    : (rel < 0.5f ? DragDropPosition.Before : DragDropPosition.After);
            }
        }

        if (TryResolveDropTarget(dragged, hitRow, candidatePos, out _, out _))
        {
            _dropTargetRowIndex = hitRow;
            _dropPosition = candidatePos;
        }
        else
        {
            _dropTargetRowIndex = -1;
            _dropPosition = DragDropPosition.None;
        }
    }

    private bool TryResolveDropTarget(
        MacTreeNode dragged,
        int targetRowIndex,
        DragDropPosition position,
        out MacTreeNode? newParent,
        out int insertIndex)
    {
        newParent = null;
        insertIndex = -1;

        if (targetRowIndex < 0 || targetRowIndex >= _visibleRows.Count || position == DragDropPosition.None)
            return false;

        MacTreeNode targetNode = _visibleRows[targetRowIndex].Node;
        if (ReferenceEquals(targetNode, dragged) || targetNode.IsDescendantOf(dragged))
            return false;

        switch (position)
        {
            case DragDropPosition.Inside:
                if (!targetNode.CanDrop)
                    return false;
                newParent = targetNode;
                insertIndex = targetNode.Children.Count;
                return true;

            case DragDropPosition.Before:
                newParent = targetNode.Parent;
                if (newParent != null && (newParent.IsDescendantOf(dragged) || !newParent.CanDrop))
                    return false;
                insertIndex = GetIndexInParent(targetNode);
                return insertIndex >= 0;

            case DragDropPosition.After:
                newParent = targetNode.Parent;
                if (newParent != null && (newParent.IsDescendantOf(dragged) || !newParent.CanDrop))
                    return false;
                int siblingIndex = GetIndexInParent(targetNode);
                if (siblingIndex < 0)
                    return false;
                insertIndex = siblingIndex + 1;
                return true;

            default:
                return false;
        }
    }

    private void ClearRenameState()
    {
        RenamingNode = null;
        _renameDraftText = string.Empty;
        _renameCaretIndex = 0;
        _renameSelection = MacTextSelection.Empty;
        _lastRenameEditorRect = MacRect.Empty;
        _lastRenameCaretRect = MacRect.Empty;
    }

    private void ResetRenameCaretBlink()
    {
        _renameCaretVisible = true;
        _renameCaretTimer = 0.0;
    }

    private IMacClipboard ResolveClipboard() =>
        MacInputHelpers.ResolveClipboard(this, _fallbackClipboard);

    private void InsertRenameText(string text)
    {
        if (string.IsNullOrEmpty(text))
            return;

        string next = _renameSelection.ReplaceSelection(_renameDraftText, text, out int newCaret);
        ApplyRenameReplacement(next, newCaret);
    }

    private void ApplyRenameReplacement(string nextText, int newCaret)
    {
        _renameDraftText = nextText;
        _renameCaretIndex = MathHelper.Clamp(newCaret, 0, _renameDraftText.Length);
        _renameSelection = MacTextSelection.CaretAt(_renameCaretIndex);
        ResetRenameCaretBlink();
        InvalidateVisual();
    }

    private void HandleRenamingKeyDown(MacKeyEventArgs e)
    {
        bool primary = MacInputHelpers.HasPrimaryShortcutModifier(e.Modifiers);
        bool shift = MacInputHelpers.HasShiftModifier(e.Modifiers);

        if (primary)
        {
            switch (e.Key)
            {
                case MacKey.A:
                    _renameSelection = MacTextSelection.SelectAll(_renameDraftText);
                    _renameCaretIndex = _renameDraftText.Length;
                    ResetRenameCaretBlink();
                    InvalidateVisual();
                    e.Handled = true;
                    return;

                case MacKey.C:
                    if (!_renameSelection.IsEmpty)
                        ResolveClipboard().SetText(_renameSelection.GetSelectedText(_renameDraftText));
                    e.Handled = true;
                    return;

                case MacKey.X:
                    if (!_renameSelection.IsEmpty)
                    {
                        ResolveClipboard().SetText(_renameSelection.GetSelectedText(_renameDraftText));
                        ApplyRenameReplacement(
                            _renameSelection.ReplaceSelection(_renameDraftText, string.Empty, out int cutCaret),
                            cutCaret);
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
            case MacKey.Tab:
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
                    ApplyRenameReplacement(
                        _renameSelection.ReplaceSelection(_renameDraftText, string.Empty, out int newCaret),
                        newCaret);
                }
                else if (_renameCaretIndex > 0 && _renameDraftText.Length > 0)
                {
                    int removeAt = MacInputHelpers.StepPreviousCodePoint(_renameDraftText, _renameCaretIndex);
                    int removeLen = _renameCaretIndex - removeAt;
                    if (removeLen > 0)
                        ApplyRenameReplacement(_renameDraftText.Remove(removeAt, removeLen), removeAt);
                }
                e.Handled = true;
                break;

            case MacKey.Delete:
                if (!_renameSelection.IsEmpty)
                {
                    ApplyRenameReplacement(
                        _renameSelection.ReplaceSelection(_renameDraftText, string.Empty, out int newCaret),
                        newCaret);
                }
                else if (_renameCaretIndex < _renameDraftText.Length)
                {
                    int nextIndex = MacInputHelpers.StepNextCodePoint(_renameDraftText, _renameCaretIndex);
                    int removeLen = nextIndex - _renameCaretIndex;
                    if (removeLen > 0)
                        ApplyRenameReplacement(_renameDraftText.Remove(_renameCaretIndex, removeLen), _renameCaretIndex);
                }
                e.Handled = true;
                break;

            case MacKey.Left:
                if (shift)
                {
                    _renameSelection = _renameSelection.ExtendTo(
                        MacInputHelpers.StepPreviousCodePoint(_renameDraftText, _renameSelection.Caret));
                    _renameCaretIndex = _renameSelection.Caret;
                }
                else if (!_renameSelection.IsEmpty)
                {
                    _renameSelection = _renameSelection.CollapseToStart();
                    _renameCaretIndex = _renameSelection.Caret;
                }
                else
                {
                    _renameCaretIndex = MacInputHelpers.StepPreviousCodePoint(_renameDraftText, _renameCaretIndex);
                    _renameSelection = MacTextSelection.CaretAt(_renameCaretIndex);
                }
                ResetRenameCaretBlink();
                InvalidateVisual();
                e.Handled = true;
                break;

            case MacKey.Right:
                if (shift)
                {
                    _renameSelection = _renameSelection.ExtendTo(
                        MacInputHelpers.StepNextCodePoint(_renameDraftText, _renameSelection.Caret));
                    _renameCaretIndex = _renameSelection.Caret;
                }
                else if (!_renameSelection.IsEmpty)
                {
                    _renameSelection = _renameSelection.CollapseToEnd();
                    _renameCaretIndex = _renameSelection.Caret;
                }
                else
                {
                    _renameCaretIndex = MacInputHelpers.StepNextCodePoint(_renameDraftText, _renameCaretIndex);
                    _renameSelection = MacTextSelection.CaretAt(_renameCaretIndex);
                }
                ResetRenameCaretBlink();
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
                ResetRenameCaretBlink();
                InvalidateVisual();
                e.Handled = true;
                break;

            case MacKey.End:
                if (shift)
                {
                    _renameSelection = _renameSelection.ExtendTo(_renameDraftText.Length);
                    _renameCaretIndex = _renameDraftText.Length;
                }
                else
                {
                    _renameCaretIndex = _renameDraftText.Length;
                    _renameSelection = MacTextSelection.CaretAt(_renameDraftText.Length);
                }
                ResetRenameCaretBlink();
                InvalidateVisual();
                e.Handled = true;
                break;
        }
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

        if (_horizontalScrollBar.IsVisible && _horizontalScrollBar.CanScroll)
        {
            MacElement? hBarHit = _horizontalScrollBar.HitTest(localPoint);
            if (hBarHit != null)
                return hBarHit;
        }

        return HitTestSelf(localPoint) ? this : null;
    }

    public override void OnPointerMoved(MacPointerEventArgs e)
    {
        if (!IsEnabled)
            return;

        if (_dragCandidateNode != null)
        {
            if (!_allowDragReorder || !ContainsNodeInTree(_dragCandidateNode))
            {
                CancelDrag();
                return;
            }

            bool startedNow = false;
            if (!_isDraggingNode)
            {
                float dx = e.Position.X - _dragStartPoint.X;
                float dy = e.Position.Y - _dragStartPoint.Y;
                if (dx * dx + dy * dy > DragStartThreshold * DragStartThreshold)
                {
                    _isDraggingNode = true;
                    startedNow = true;
                }
            }

            if (_isDraggingNode)
            {
                int prevTarget = _dropTargetRowIndex;
                DragDropPosition prevPos = _dropPosition;
                UpdateDragTarget(e.Position);
                Cursor = _dropPosition != DragDropPosition.None ? MacCursorType.Hand : MacCursorType.Arrow;
                if (startedNow || prevTarget != _dropTargetRowIndex || prevPos != _dropPosition)
                    InvalidateVisual();
                e.Handled = true;
                return;
            }
        }

        int rowIdx = HitTestRowIndex(e.Position);
        int chevIdx = -1;
        int checkIdx = -1;

        if (rowIdx >= 0)
        {
            MacRect viewport = GetViewportRect();
            MacFlattenedTreeRow row = _visibleRows[rowIdx];
            MacRect rowRect = GetRowRect(viewport, rowIdx);

            if (HasExpandDisclosure(row.Node) && GetDisclosureRect(rowRect, row.Depth).Inflate(2f, 2f).Contains(e.Position))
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
        if (!_isDraggingNode)
            Cursor = MacCursorType.Arrow;
    }

    public override void OnPointerPressed(MacPointerEventArgs e)
    {
        if (e.Button != MacPointerButton.Left || !IsEnabled)
            return;

        if (RenamingNode != null)
        {
            if (!_lastRenameEditorRect.IsEmpty && _lastRenameEditorRect.Contains(e.Position))
            {
                ResetRenameCaretBlink();
                InvalidateVisual();
                e.Handled = true;
                return;
            }

            CommitRename();
        }

        int rowIdx = HitTestRowIndex(e.Position);
        if (rowIdx < 0)
            return;

        MacRect viewport = GetViewportRect();
        MacFlattenedTreeRow row = _visibleRows[rowIdx];
        MacTreeNode node = row.Node;
        MacRect rowRect = GetRowRect(viewport, rowIdx);

        // 1. Disclosure chevron click toggles expand/collapse without disturbing selection
        if (HasExpandDisclosure(node) && GetDisclosureRect(rowRect, row.Depth).Inflate(2f, 2f).Contains(e.Position))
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

        // 3. Row body click updates selection (single, Ctrl+Click toggle, or Shift+Click range),
        //    arms drag-reorder when enabled, and handles double-click expand/activation.
        if (node.IsEnabled)
        {
            bool toggleMod = MacInputHelpers.HasPrimaryShortcutModifier(e.Modifiers);
            bool shiftMod = MacInputHelpers.HasShiftModifier(e.Modifiers);

            if (_selectionMode == MacSelectionMode.Multiple)
            {
                if (shiftMod)
                    SelectVisibleRange(rowIdx);
                else if (toggleMod)
                    ToggleNodeSelection(node);
                else
                    SelectNode(node);
            }
            else if (_selectionMode == MacSelectionMode.Single)
            {
                SelectNode(node);
            }

            EnsureNodeVisible(node);
            RowBodyClicked?.Invoke(node);

            if (e.ClickCount >= 2)
            {
                CancelDrag();
                if (HasExpandDisclosure(node))
                    SetNodeExpandedInternal(node, !node.IsExpanded, animate: true);
                NodeActivated?.Invoke(node);
            }
            else if (_allowDragReorder && node.CanDrag && !toggleMod && !shiftMod)
            {
                _dragCandidateNode = node;
                _dragStartPoint = e.Position;
                _isDraggingNode = false;
                _dropTargetRowIndex = -1;
                _dropPosition = DragDropPosition.None;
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

        if (_dragCandidateNode != null)
        {
            MacTreeNode dragged = _dragCandidateNode;
            bool wasDragging = _isDraggingNode;
            int targetRow = _dropTargetRowIndex;
            DragDropPosition pos = _dropPosition;

            _dragCandidateNode = null;
            _isDraggingNode = false;
            _dropTargetRowIndex = -1;
            _dropPosition = DragDropPosition.None;
            Cursor = MacCursorType.Arrow;

            if (wasDragging &&
                pos != DragDropPosition.None &&
                TryResolveDropTarget(dragged, targetRow, pos, out MacTreeNode? newParent, out int insertIndex))
            {
                bool moved = TryMoveNode(dragged, newParent, insertIndex);
                if (moved && pos == DragDropPosition.Inside && newParent != null && !newParent.IsExpanded)
                {
                    SetNodeExpandedInternal(newParent, expanded: true, animate: true);
                }
                e.Handled = true;
            }

            InvalidateVisual();
        }
    }

    public override void OnPointerCaptureLost()
    {
        base.OnPointerCaptureLost();

        bool needsRepaint = false;
        if (_pressedCheckRowIndex != -1)
        {
            _pressedCheckRowIndex = -1;
            needsRepaint = true;
        }

        if (_dragCandidateNode != null || _isDraggingNode || _dropTargetRowIndex != -1)
        {
            CancelDrag();
            needsRepaint = false;
        }

        if (needsRepaint)
            InvalidateVisual();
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
            SetScrollOffsetX(_scrollOffsetX - horizontalDelta * HorizontalWheelStep, wakeOverlay: false);
            if (!MathHelper.Approximately(beforeX, _scrollOffsetX))
            {
                _horizontalScrollBar.WakeOverlay();
                handled = true;
            }
        }

        // Vertical scroll when Shift is not held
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
        if (!IsEnabled || RenamingNode == null || string.IsNullOrEmpty(e.Text))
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

        InsertRenameText(filtered.ToString());
        e.Handled = true;
    }

    public override void OnFocusChanged(bool isFocused)
    {
        if (!isFocused && RenamingNode != null)
            CommitRename();

        InvalidateVisual();
    }

    public override void OnKeyDown(MacKeyEventArgs e)
    {
        if (!IsEnabled)
            return;

        if (RenamingNode != null)
        {
            HandleRenamingKeyDown(e);
            return;
        }

        if (e.Key == MacKey.Escape && (_isDraggingNode || _dragCandidateNode != null))
        {
            CancelDrag();
            e.Handled = true;
            return;
        }

        if (_visibleRows.Count == 0)
            return;

        bool primaryMod = MacInputHelpers.HasPrimaryShortcutModifier(e.Modifiers);
        bool shiftMod = MacInputHelpers.HasShiftModifier(e.Modifiers);

        if (primaryMod && e.Key == MacKey.A && _selectionMode == MacSelectionMode.Multiple)
        {
            SelectAllVisible();
            e.Handled = true;
            return;
        }

        int currentIdx = FindNearestVisibleRowIndex(_selectedNode);

        switch (e.Key)
        {
            case MacKey.F2:
            {
                if (_allowInlineRename && _selectedNode != null && _selectedNode.IsEnabled && _selectedNode.CanRename)
                {
                    BeginRename(_selectedNode);
                    e.Handled = true;
                }
                break;
            }

            case MacKey.Down:
            {
                int nextIdx = currentIdx < 0
                    ? FindNextEnabledRowIndex(0, +1)
                    : FindNextEnabledRowIndex(currentIdx + 1, +1);
                if (nextIdx >= 0)
                    ApplyNavigationSelection(nextIdx, shiftMod);
                e.Handled = true;
                break;
            }

            case MacKey.Up:
            {
                int prevIdx = currentIdx < 0
                    ? FindNextEnabledRowIndex(_visibleRows.Count - 1, -1)
                    : FindNextEnabledRowIndex(currentIdx - 1, -1);
                if (prevIdx >= 0)
                    ApplyNavigationSelection(prevIdx, shiftMod);
                e.Handled = true;
                break;
            }

            case MacKey.Home:
            {
                int first = FindNextEnabledRowIndex(0, +1);
                if (first >= 0)
                    ApplyNavigationSelection(first, shiftMod);
                e.Handled = true;
                break;
            }

            case MacKey.End:
            {
                int last = FindNextEnabledRowIndex(_visibleRows.Count - 1, -1);
                if (last >= 0)
                    ApplyNavigationSelection(last, shiftMod);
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
                    ApplyNavigationSelection(resolved, shiftMod);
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
                    ApplyNavigationSelection(resolved, shiftMod);
                e.Handled = true;
                break;
            }

            case MacKey.Right:
            {
                if (_selectedNode != null && HasExpandDisclosure(_selectedNode))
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
                    if (HasExpandDisclosure(_selectedNode) && _selectedNode.IsExpanded && string.IsNullOrWhiteSpace(_filterText))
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
                    else if (HasExpandDisclosure(_selectedNode) && string.IsNullOrWhiteSpace(_filterText))
                    {
                        SetNodeExpandedInternal(_selectedNode, !_selectedNode.IsExpanded, animate: true);
                    }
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

    private bool HasLoadingNodes()
    {
        if (Volatile.Read(ref _activeLazyLoadCount) > 0)
            return true;

        for (int i = 0; i < _visibleRows.Count; i++)
        {
            if (_visibleRows[i].Node.IsLoadingChildren)
                return true;
        }
        return false;
    }

    public override bool HasActiveAnimation =>
        _chevronSprings.Count > 0 ||
        HasLoadingNodes() ||
        (RenamingNode != null && IsEnabled) ||
        base.HasActiveAnimation;

    public override double? GetNextAnimationWakeDelaySeconds()
    {
        if (_chevronSprings.Count > 0 || HasLoadingNodes())
            return 0.0;

        if (RenamingNode != null && IsEnabled)
            return ComputePeriodicWakeDelay(_renameCaretTimer, 0.53);

        return base.GetNextAnimationWakeDelaySeconds();
    }

    public override void OnAnimationTick(double deltaTime)
    {
        if (double.IsNaN(deltaTime) || double.IsInfinity(deltaTime) || deltaTime <= 0.0)
            return;

        bool anyVisualChange = false;

        if (_chevronSprings.Count > 0)
        {
            List<MacTreeNode>? settled = null;

            foreach (KeyValuePair<MacTreeNode, SpringAnimation> pair in _chevronSprings)
            {
                pair.Value.Step(deltaTime);
                anyVisualChange = true;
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

        if (HasLoadingNodes())
        {
            _loadingSpinnerAngle = (_loadingSpinnerAngle + (float)(deltaTime * 360.0)) % 360f;
            anyVisualChange = true;
        }

        if (RenamingNode != null && IsEnabled)
        {
            bool prevVisible = _renameCaretVisible;
            _renameCaretTimer += deltaTime;
            if (_renameCaretTimer >= 0.53)
            {
                _renameCaretTimer %= 0.53;
                _renameCaretVisible = !_renameCaretVisible;
            }
            if (_renameCaretVisible != prevVisible)
                anyVisualChange = true;
        }

        if (anyVisualChange)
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
        _suppressChildLayoutInvalidation = true;
        try
        {
            ClampScrollOffset(arrangeScrollBars: false);
            ArrangeScrollBars(bounds);
        }
        finally
        {
            _suppressChildLayoutInvalidation = false;
        }
    }

    protected override void OnRender(IMacCanvas canvas)
    {
        LastRenderedRowCount = 0;
        _lastRenameEditorRect = MacRect.Empty;
        _lastRenameCaretRect = MacRect.Empty;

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
        bool horizontalScrollable = _contentMaxWidth > viewport.Width + 0.5f;

        canvas.Save();
        try
        {
            canvas.ClipRect(viewport);

            int rendered = 0;
            for (int i = range.StartIndex; i <= range.EndIndex; i++)
            {
                MacFlattenedTreeRow row = _visibleRows[i];
                MacTreeNode node = row.Node;
                MacRect rowRect = GetRowRect(viewport, i);
                rendered++;

                bool isSelected = _selectedNodeSet.Contains(node) || ReferenceEquals(node, _selectedNode);
                bool isHovered = i == _hoveredRowIndex && node.IsEnabled && !_isDraggingNode;
                bool isDraggedSource = _isDraggingNode && ReferenceEquals(node, _dragCandidateNode);
                float nodeAlpha = (node.IsEnabled ? 1f : 0.45f) * (isDraggedSource ? 0.55f : 1f);

                // Row background (selection pill / hover tint) spans viewport width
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

                // Optional vertical hairline indentation guides (offset horizontally by -_scrollOffsetX)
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
                        float guideX = rowRect.X + LeadingEdgePad + d * _indentWidth + DisclosureSlotWidth * 0.5f - _scrollOffsetX;
                        if (guideX >= viewport.Left - 2f && guideX < rowRect.Right - 4f)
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

                // Disclosure chevron (> collapsed / v expanded) or subtle loading indicator
                MacRect chevronRect = GetDisclosureRect(rowRect, row.Depth);
                float cursorX = chevronRect.Right + 2f;

                if (node.IsLoadingChildren)
                {
                    MacColor spinnerColor = isSelected
                        ? MacColor.FromRgba(255, 255, 255, 0.90)
                        : theme.AccentColor;
                    DrawLoadingIndicator(canvas, chevronRect, _loadingSpinnerAngle, ApplyElementOpacity(spinnerColor));
                }
                else if (HasExpandDisclosure(node))
                {
                    bool chevronHovered = i == _hoveredChevronRowIndex && !_isDraggingNode;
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
                    bool checkHovered = i == _hoveredCheckRowIndex && !_isDraggingNode;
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

                // Inline rename editor replaces label rendering on the actively renamed node
                if (ReferenceEquals(node, RenamingNode))
                {
                    RenderInlineRenameEditor(canvas, theme, viewport, rowRect, cursorX, rightContentPad);
                    continue;
                }

                // Label & optional subtitle
                float contentRight = horizontalScrollable
                    ? Math.Max(rowRect.Right - rightContentPad, rowRect.X + _contentMaxWidth - _scrollOffsetX - rightContentPad)
                    : rowRect.Right - rightContentPad;
                float availW = Math.Max(0f, contentRight - cursorX);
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
                        Trimming = horizontalScrollable ? MacTextTrimming.None : MacTextTrimming.CharacterEllipsis
                    };

                    MacTextStyle subStyle = theme.Typography.GetStyle(
                        MacTypographyRole.Subheadline,
                        ApplyElementOpacity(subColor),
                        MacTextAlignment.Start) with
                    {
                        FontSize = 11f,
                        VerticalAlignment = MacVerticalAlignment.Top,
                        Trimming = horizontalScrollable ? MacTextTrimming.None : MacTextTrimming.CharacterEllipsis
                    };

                    float halfH = rowRect.Height * 0.5f;
                    canvas.DrawText(node.Label, new MacRect(cursorX, rowRect.Y + 2f, availW, halfH - 1f), titleStyle);
                    canvas.DrawText(node.Subtitle!, new MacRect(cursorX, rowRect.Y + halfH + 1f, availW, halfH - 3f), subStyle);
                }
                else
                {
                    MacTextStyle titleStyle = theme.Typography.GetStyle(
                        MacTypographyRole.Body,
                        ApplyElementOpacity(labelColor),
                        MacTextAlignment.Start) with
                    {
                        FontSize = 13f,
                        Weight = isSelected ? MacFontWeight.Medium : MacFontWeight.Regular,
                        VerticalAlignment = MacVerticalAlignment.Center,
                        Trimming = horizontalScrollable ? MacTextTrimming.None : MacTextTrimming.CharacterEllipsis
                    };

                    if (hasSubtitle && horizontalScrollable)
                    {
                        float labelW = MacTextMetrics.MeasureSingleLineWidth(node.Label, titleStyle);
                        canvas.DrawText(node.Label, new MacRect(cursorX, rowRect.Y, Math.Max(1f, labelW + 4f), rowRect.Height), titleStyle);

                        MacTextStyle subStyle = theme.Typography.GetStyle(
                            MacTypographyRole.Subheadline,
                            ApplyElementOpacity(subColor),
                            MacTextAlignment.Start) with
                        {
                            FontSize = 11f,
                            VerticalAlignment = MacVerticalAlignment.Center,
                            Trimming = MacTextTrimming.None
                        };

                        float subX = cursorX + labelW + 12f;
                        float subAvail = Math.Max(0f, contentRight - subX);
                        if (subAvail > 1f)
                            canvas.DrawText(node.Subtitle!, new MacRect(subX, rowRect.Y, subAvail, rowRect.Height), subStyle);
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
                                MacRect subRect = new(contentRight - subW, rowRect.Y, subW, rowRect.Height);
                                canvas.DrawText(node.Subtitle!, subRect, subStyle);
                                labelMaxW = Math.Max(0f, subRect.Left - cursorX - 8f);
                            }
                        }

                        canvas.DrawText(node.Label, new MacRect(cursorX, rowRect.Y, labelMaxW, rowRect.Height), titleStyle);
                    }
                }
            }

            // Drag-and-drop insertion indicator (Before line / Inside focus ring / After line)
            if (_isDraggingNode &&
                _dropTargetRowIndex >= 0 &&
                _dropTargetRowIndex < _visibleRows.Count &&
                _dropPosition != DragDropPosition.None)
            {
                RenderDropTargetIndicator(canvas, theme, viewport, rowCorner, rightContentPad);
            }

            LastRenderedRowCount = rendered;
        }
        finally
        {
            canvas.Restore();
        }
    }

    private void RenderDropTargetIndicator(
        IMacCanvas canvas,
        MacTheme theme,
        MacRect viewport,
        MacCornerRadius rowCorner,
        float rightContentPad)
    {
        MacFlattenedTreeRow targetRow = _visibleRows[_dropTargetRowIndex];
        MacRect targetRect = GetRowRect(viewport, _dropTargetRowIndex);
        MacColor accent = ApplyElementOpacity(theme.AccentColor);

        if (_dropPosition == DragDropPosition.Inside)
        {
            MacRect ringRect = targetRect.Deflate(0.5f);
            if (!ringRect.IsEmpty)
            {
                canvas.DrawRoundRect(
                    ringRect,
                    rowCorner,
                    new MacSolidBrush(ApplyElementOpacity(theme.AccentColor.WithOpacity(0.14))),
                    stroke: accent,
                    strokeWidth: 2f,
                    squircle: true);
            }
            return;
        }

        float lineY = _dropPosition == DragDropPosition.Before
            ? targetRect.Top + 1f
            : targetRect.Bottom - 1f;

        float rawStartX = targetRect.Left + LeadingEdgePad + targetRow.Depth * _indentWidth - _scrollOffsetX;
        float lineStartX = MathHelper.Clamp(rawStartX, targetRect.Left + 4f, Math.Max(targetRect.Left + 4f, targetRect.Right - 20f));
        float lineEndX = Math.Max(lineStartX + 12f, targetRect.Right - rightContentPad);

        canvas.DrawLine(
            new MacPoint(lineStartX + 3f, lineY),
            new MacPoint(lineEndX, lineY),
            accent,
            2f,
            roundCap: true);

        MacRect dotRect = new(lineStartX - 2.5f, lineY - 2.5f, 5f, 5f);
        canvas.DrawEllipse(
            dotRect,
            new MacSolidBrush(ApplyElementOpacity(theme.InputBackground)),
            stroke: accent,
            strokeWidth: 1.75f);
    }

    private void RenderInlineRenameEditor(
        IMacCanvas canvas,
        MacTheme theme,
        MacRect viewport,
        MacRect rowRect,
        float cursorX,
        float rightContentPad)
    {
        float maxEditorLeft = Math.Max(viewport.Left + 2f, viewport.Right - rightContentPad - 40f);
        float editorLeft = MathHelper.Clamp(cursorX - 4f, viewport.Left + 2f, maxEditorLeft);
        float editorRight = Math.Min(viewport.Right - 2f, Math.Max(editorLeft + 40f, viewport.Right - rightContentPad));
        float editorW = Math.Max(24f, editorRight - editorLeft);
        float editorH = Math.Max(18f, rowRect.Height - 4f);
        float editorY = rowRect.Y + (rowRect.Height - editorH) * 0.5f;

        MacRect editorRect = new(editorLeft, editorY, editorW, editorH);
        _lastRenameEditorRect = editorRect;

        // Soft focus halo
        canvas.DrawRoundRect(
            editorRect.Inflate(1.5f, 1.5f),
            new MacCornerRadius(6.5f),
            fill: null,
            stroke: ApplyElementOpacity(theme.FocusRingColor),
            strokeWidth: 2.5f,
            squircle: true);

        // Rounded focus-bordered editor background
        canvas.DrawRoundRect(
            editorRect,
            new MacCornerRadius(5f),
            new MacSolidBrush(ApplyElementOpacity(theme.InputBackground)),
            stroke: ApplyElementOpacity(theme.AccentColor.WithOpacity(0.92)),
            strokeWidth: 1.25f,
            squircle: true);

        MacRect textRect = editorRect.Deflate(new MacThickness(5f, 1f));
        if (textRect.IsEmpty)
            return;

        MacTextStyle editStyle = theme.Typography.GetStyle(
            MacTypographyRole.Body,
            ApplyElementOpacity(theme.LabelColor),
            MacTextAlignment.Start) with
        {
            FontSize = 13f,
            Weight = MacFontWeight.Regular,
            VerticalAlignment = MacVerticalAlignment.Center,
            WordWrap = false,
            Trimming = MacTextTrimming.None
        };

        canvas.Save();
        try
        {
            canvas.ClipRect(textRect.Inflate(1f, 0f));

            float caretOffsetX = MacInputHelpers.MeasurePrefixWidth(canvas, _renameDraftText, _renameCaretIndex, editStyle);
            float scrollShift = caretOffsetX > textRect.Width - 4f
                ? caretOffsetX - (textRect.Width - 4f)
                : 0f;

            // Selection highlight inside inline rename editor
            if (!_renameSelection.IsEmpty && _renameDraftText.Length > 0)
            {
                float selStartX = MacInputHelpers.MeasurePrefixWidth(canvas, _renameDraftText, _renameSelection.Start, editStyle);
                float selEndX = MacInputHelpers.MeasurePrefixWidth(canvas, _renameDraftText, _renameSelection.End, editStyle);
                float selW = Math.Max(2f, selEndX - selStartX);
                float selH = Math.Min(textRect.Height - 2f, editStyle.FontSize * 1.26f);
                float selY = textRect.Y + (textRect.Height - selH) * 0.5f;
                MacRect selRect = new(textRect.X + selStartX - scrollShift, selY, selW, selH);

                canvas.DrawRoundRect(
                    selRect,
                    new MacCornerRadius(2.5f),
                    new MacSolidBrush(ApplyElementOpacity(theme.AccentSelection)),
                    squircle: false);
            }

            if (_renameDraftText.Length > 0)
            {
                MacRect shiftedTextRect = new(
                    textRect.X - scrollShift,
                    textRect.Y,
                    textRect.Width + scrollShift + 8f,
                    textRect.Height);
                canvas.DrawText(_renameDraftText, shiftedTextRect, editStyle);
            }

            // Blinking accent caret
            float caretX = textRect.X + caretOffsetX - scrollShift;
            float caretH = Math.Min(textRect.Height - 4f, editStyle.FontSize * 1.22f);
            float caretY = textRect.Y + (textRect.Height - caretH) * 0.5f;
            _lastRenameCaretRect = new MacRect(caretX, caretY, 1.5f, caretH);

            if (_renameCaretVisible && IsEnabled && _renameSelection.IsEmpty)
            {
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

    private double ResolveChevronProgress(MacTreeNode node, bool filterActive)
    {
        if (filterActive)
            return 1.0;

        if (_chevronSprings.TryGetValue(node, out SpringAnimation? spring))
            return MathHelper.Clamp(spring.Value, -0.1, 1.1);

        return node.IsExpanded ? 1.0 : 0.0;
    }

    private static void DrawLoadingIndicator(
        IMacCanvas canvas,
        MacRect rect,
        float angleDegrees,
        MacColor color)
    {
        float cx = rect.CenterX;
        float cy = rect.CenterY;
        float outerR = Math.Min(rect.Width, rect.Height) * 0.30f;
        float innerR = outerR * 0.50f;
        const int spokeCount = 8;

        canvas.Save();
        try
        {
            if (Math.Abs(angleDegrees) > 0.01f)
                canvas.Rotate(angleDegrees, cx, cy);

            for (int i = 0; i < spokeCount; i++)
            {
                double rad = (i * (360.0 / spokeCount)) * (Math.PI / 180.0);
                float cos = (float)Math.Cos(rad);
                float sin = (float)Math.Sin(rad);
                double spokeAlpha = 0.25 + 0.75 * (i / (double)(spokeCount - 1));

                canvas.DrawLine(
                    new MacPoint(cx + cos * innerR, cy + sin * innerR),
                    new MacPoint(cx + cos * outerR, cy + sin * outerR),
                    color.MultiplyOpacity((float)spokeAlpha),
                    1.25f,
                    roundCap: true);
            }
        }
        finally
        {
            canvas.Restore();
        }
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
        try
        {
            if (Math.Abs(angleDegrees) > 0.01f)
                canvas.Rotate(angleDegrees, cx, cy);

            var path = new MacVectorPath()
                .MoveTo(cx - depth * 0.8f, cy - halfSpan)
                .LineTo(cx + depth * 1.1f, cy)
                .LineTo(cx - depth * 0.8f, cy + halfSpan);

            canvas.DrawPath(path, fill: null, stroke: color, strokeWidth: 1.55f, roundCap: true);
        }
        finally
        {
            canvas.Restore();
        }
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
        return "Tree View";
    }

    /// <inheritdoc />
    public override string? GetAccessibilityValue()
    {
        if (_selectedNode != null && !string.IsNullOrEmpty(_selectedNode.Label))
        {
            return _selectedNodes.Count > 1
                ? _selectedNode.Label + " (" + _selectedNodes.Count.ToString(CultureInfo.InvariantCulture) + " selected)"
                : _selectedNode.Label;
        }

        if (_selectedNodes.Count > 0)
            return _selectedNodes.Count.ToString(CultureInfo.InvariantCulture) + " selected";

        int count = _visibleRows.Count;
        return count.ToString(CultureInfo.InvariantCulture) + (count == 1 ? " item" : " items");
    }
}
