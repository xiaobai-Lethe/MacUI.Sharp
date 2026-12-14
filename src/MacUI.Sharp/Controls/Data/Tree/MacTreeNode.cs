using System.Threading;
using System.Threading.Tasks;

namespace MacUI.Sharp.Controls;

/// <summary>
/// Tri-state checkbox value used by hierarchical tree nodes in <see cref="MacTreeView"/>.
/// </summary>
public enum MacCheckState
{
    Unchecked = 0,
    Checked = 1,
    Indeterminate = 2
}

/// <summary>
/// Flattened visible row projection pairing a <see cref="MacTreeNode"/> with its hierarchical nesting
/// <see cref="Depth"/> for O(1) virtualized rendering and keyboard navigation.
/// </summary>
public readonly record struct MacFlattenedTreeRow(MacTreeNode Node, int Depth);

/// <summary>
/// Hierarchical data node used by <see cref="MacTreeView"/>, <see cref="MacTreeDataGrid"/>,
/// and <see cref="MacTreeSelect"/>.
/// </summary>
public sealed class MacTreeNode
{
    private readonly List<MacTreeNode> _children = new();
    private string _id;
    private string _label;
    private string? _subtitle;
    private MacIconGlyph _icon;
    private object? _tag;
    private IReadOnlyDictionary<string, string>? _columnValues;
    private bool _isExpanded;
    private MacCheckState _checkState;
    private bool _isEnabled = true;
    private bool _hasUnrealizedChildren;
    private volatile bool _isLoadingChildren;
    private int _loadingChildrenFlag;

    internal event Action? TreeChanged;

    /// <summary>
    /// Initializes an empty tree node suitable for object-initializer construction.
    /// </summary>
    public MacTreeNode()
        : this(string.Empty, string.Empty)
    {
    }

    /// <summary>
    /// Initializes a new <see cref="MacTreeNode"/> with the specified identity, label, and optional metadata.
    /// </summary>
    public MacTreeNode(
        string id,
        string label,
        MacIconGlyph icon = MacIconGlyph.None,
        string? subtitle = null,
        object? tag = null,
        IReadOnlyDictionary<string, string>? columnValues = null)
    {
        _id = id ?? string.Empty;
        _label = label ?? string.Empty;
        _icon = icon;
        _subtitle = subtitle;
        _tag = tag;
        _columnValues = columnValues;
    }

    /// <summary>
    /// Stable application identifier for this node.
    /// </summary>
    public string Id
    {
        get => _id;
        set
        {
            string next = value ?? string.Empty;
            if (string.Equals(_id, next, StringComparison.Ordinal))
                return;
            _id = next;
            NotifyTreeChanged();
        }
    }

    /// <summary>
    /// Primary display label shown in tree views, tree data grids, and tree selectors.
    /// </summary>
    public string Label
    {
        get => _label;
        set
        {
            string next = value ?? string.Empty;
            if (string.Equals(_label, next, StringComparison.Ordinal))
                return;
            _label = next;
            NotifyTreeChanged();
        }
    }

    /// <summary>
    /// Optional secondary caption or metadata text displayed alongside <see cref="Label"/>.
    /// </summary>
    public string? Subtitle
    {
        get => _subtitle;
        set
        {
            if (string.Equals(_subtitle, value, StringComparison.Ordinal))
                return;
            _subtitle = value;
            NotifyTreeChanged();
        }
    }

    /// <summary>
    /// Leading SF-style geometric vector glyph displayed for this node.
    /// </summary>
    public MacIconGlyph Icon
    {
        get => _icon;
        set
        {
            if (_icon == value)
                return;
            _icon = value;
            NotifyTreeChanged();
        }
    }

    /// <summary>
    /// Arbitrary application-defined payload attached to this node.
    /// </summary>
    public object? Tag
    {
        get => _tag;
        set => _tag = value;
    }

    /// <summary>
    /// Optional column key-to-text map rendered by multi-column <see cref="MacTreeDataGrid"/> views.
    /// </summary>
    public IReadOnlyDictionary<string, string>? ColumnValues
    {
        get => _columnValues;
        set
        {
            if (ReferenceEquals(_columnValues, value))
                return;
            _columnValues = value;
            NotifyTreeChanged();
        }
    }

    /// <summary>
    /// Parent node in the hierarchy, or <see langword="null"/> for root nodes.
    /// </summary>
    public MacTreeNode? Parent { get; private set; }

    /// <summary>
    /// Ordered direct child nodes of this node.
    /// </summary>
    public IReadOnlyList<MacTreeNode> Children => _children;

    /// <summary>
    /// Indicates whether this node's children are currently expanded.
    /// </summary>
    public bool IsExpanded
    {
        get => _isExpanded;
        set
        {
            if (_isExpanded == value)
                return;
            _isExpanded = value;
            NotifyTreeChanged();
        }
    }

    /// <summary>
    /// Current tri-state checkbox value for this node.
    /// </summary>
    public MacCheckState CheckState
    {
        get => _checkState;
        set
        {
            if (_checkState == value)
                return;
            _checkState = value;
            NotifyTreeChanged();
        }
    }

    /// <summary>
    /// Indicates whether the node can be selected or checked interactively.
    /// </summary>
    public bool IsEnabled
    {
        get => _isEnabled;
        set
        {
            if (_isEnabled == value)
                return;
            _isEnabled = value;
            NotifyTreeChanged();
        }
    }

    /// <summary>
    /// Returns <see langword="true"/> if this node contains one or more child nodes.
    /// </summary>
    public bool HasChildren => _children.Count > 0;

    /// <summary>
    /// Indicates whether this node has lazily loaded children that have not yet been populated into
    /// <see cref="Children"/>. When <see langword="true"/>, <see cref="MacTreeView"/> displays an
    /// expand disclosure chevron even while <see cref="Children"/> is empty.
    /// </summary>
    public bool HasUnrealizedChildren
    {
        get => _hasUnrealizedChildren;
        set
        {
            if (_hasUnrealizedChildren == value)
                return;
            _hasUnrealizedChildren = value;
            NotifyTreeChanged();
        }
    }

    /// <summary>
    /// Indicates whether <see cref="LoadChildrenAsync"/> is currently executing <see cref="ChildrenLoader"/>.
    /// </summary>
    public bool IsLoadingChildren
    {
        get => _isLoadingChildren;
        private set
        {
            if (_isLoadingChildren == value)
                return;
            _isLoadingChildren = value;
            NotifyTreeChanged();
        }
    }

    /// <summary>
    /// Optional asynchronous loader delegate invoked by <see cref="LoadChildrenAsync"/> to lazily
    /// materialize child nodes for this node.
    /// </summary>
    public Func<MacTreeNode, CancellationToken, Task<IReadOnlyList<MacTreeNode>>>? ChildrenLoader { get; set; }

    /// <summary>
    /// Indicates whether this node allows interactive inline renaming in <see cref="MacTreeView"/>.
    /// Defaults to <see langword="true"/>.
    /// </summary>
    public bool CanRename { get; set; } = true;

    /// <summary>
    /// Indicates whether this node can be dragged to reorder or reparent in <see cref="MacTreeView"/>.
    /// Defaults to <see langword="true"/>.
    /// </summary>
    public bool CanDrag { get; set; } = true;

    /// <summary>
    /// Indicates whether other nodes can be dropped onto or into this node in <see cref="MacTreeView"/>.
    /// Defaults to <see langword="true"/>.
    /// </summary>
    public bool CanDrop { get; set; } = true;

    /// <summary>
    /// Asynchronously invokes <see cref="ChildrenLoader"/> to populate <see cref="Children"/>,
    /// guarding against concurrent duplicate invocations and clearing <see cref="HasUnrealizedChildren"/>
    /// upon completion.
    /// </summary>
    /// <param name="cancellationToken">Optional cancellation token passed to <see cref="ChildrenLoader"/>.</param>
    /// <returns>
    /// <see langword="true"/> when <see cref="ChildrenLoader"/> completed and populated this node;
    /// <see langword="false"/> when <see cref="ChildrenLoader"/> is <see langword="null"/> or a load
    /// is already in progress.
    /// </returns>
    public async Task<bool> LoadChildrenAsync(CancellationToken cancellationToken = default)
    {
        Func<MacTreeNode, CancellationToken, Task<IReadOnlyList<MacTreeNode>>>? loader = ChildrenLoader;
        if (loader == null)
            return false;

        if (Interlocked.CompareExchange(ref _loadingChildrenFlag, 1, 0) != 0)
            return false;

        IReadOnlyList<MacTreeNode>? loadedChildren = null;
        bool loadSucceeded = false;

        try
        {
            cancellationToken.ThrowIfCancellationRequested();

            IsLoadingChildren = true;

            Task<IReadOnlyList<MacTreeNode>>? loadTask = loader(this, cancellationToken);
            if (loadTask != null)
            {
                loadedChildren = await loadTask;
            }

            cancellationToken.ThrowIfCancellationRequested();
            loadSucceeded = true;
        }
        finally
        {
            try
            {
                if (loadSucceeded)
                {
                    PopulateLoadedChildren(loadedChildren);
                    _hasUnrealizedChildren = false;
                }
            }
            finally
            {
                bool wasLoading = _isLoadingChildren;
                _isLoadingChildren = false;
                Interlocked.Exchange(ref _loadingChildrenFlag, 0);
                if (wasLoading || loadSucceeded)
                {
                    NotifyTreeChanged();
                }
            }
        }

        return loadSucceeded;
    }

    /// <summary>
    /// Determines whether this node is identical to <paramref name="potentialAncestor"/> or descends
    /// from it along the <see cref="Parent"/> chain, guarded safely against ancestor cycles.
    /// </summary>
    public bool IsDescendantOf(MacTreeNode potentialAncestor)
    {
        if (potentialAncestor == null)
            return false;

        if (ReferenceEquals(this, potentialAncestor))
            return true;

        MacTreeNode? slow = Parent;
        MacTreeNode? fast = Parent?.Parent;

        while (slow != null)
        {
            if (ReferenceEquals(slow, potentialAncestor))
                return true;

            if (ReferenceEquals(fast, potentialAncestor) ||
                (fast != null && ReferenceEquals(fast.Parent, potentialAncestor)))
            {
                return true;
            }

            if (ReferenceEquals(slow, fast))
                return false;

            slow = slow.Parent;
            fast = fast?.Parent?.Parent;
        }

        return false;
    }

    /// <summary>
    /// Appends <paramref name="child"/> to this node's children, detaching it from any previous parent,
    /// and returns <paramref name="child"/> for fluent hierarchy construction.
    /// </summary>
    public MacTreeNode AddChild(MacTreeNode child)
    {
        if (child == null)
            throw new ArgumentNullException(nameof(child));
        ValidateChildCanBeAttached(child);

        if (child.Parent != null)
        {
            if (ReferenceEquals(child.Parent, this))
                return child;
            child.Parent.RemoveChild(child);
        }

        child.Parent = this;
        _children.Add(child);
        NotifyTreeChanged();
        return child;
    }

    /// <summary>
    /// Inserts <paramref name="child"/> into this node's direct children at <paramref name="index"/>,
    /// detaching it from any previous parent and keeping <see cref="Parent"/> synchronized.
    /// </summary>
    public void InsertChild(int index, MacTreeNode child)
    {
        if (child == null)
            throw new ArgumentNullException(nameof(child));
        if (index < 0 || index > _children.Count)
            throw new ArgumentOutOfRangeException(nameof(index));
        ValidateChildCanBeAttached(child);

        if (ReferenceEquals(child.Parent, this))
        {
            int currentIndex = _children.IndexOf(child);
            if (currentIndex >= 0)
            {
                int targetIndex = index > currentIndex ? index - 1 : index;
                if (targetIndex == currentIndex)
                    return;

                _children.RemoveAt(currentIndex);
                _children.Insert(targetIndex, child);
                NotifyTreeChanged();
                return;
            }
        }
        else if (child.Parent != null)
        {
            child.Parent.RemoveChild(child);
        }

        child.Parent = this;
        _children.Insert(index, child);
        NotifyTreeChanged();
    }

    /// <summary>
    /// Creates a new <see cref="MacTreeNode"/>, appends it as a child of this node,
    /// and returns the newly created child node.
    /// </summary>
    public MacTreeNode AddChild(
        string id,
        string label,
        MacIconGlyph icon = MacIconGlyph.None,
        string? subtitle = null)
    {
        var child = new MacTreeNode(id, label, icon, subtitle);
        return AddChild(child);
    }

    /// <summary>
    /// Removes <paramref name="child"/> from this node's direct children and clears its <see cref="Parent"/>.
    /// </summary>
    public bool RemoveChild(MacTreeNode child)
    {
        if (child == null)
            return false;

        if (!_children.Remove(child))
            return false;

        child.Parent = null;
        NotifyTreeChanged();
        return true;
    }

    /// <summary>
    /// Removes all direct children from this node and clears each child's <see cref="Parent"/>.
    /// </summary>
    public void ClearChildren()
    {
        if (_children.Count == 0)
            return;

        for (int i = 0; i < _children.Count; i++)
        {
            _children[i].Parent = null;
        }

        _children.Clear();
        NotifyTreeChanged();
    }

    /// <summary>
    /// Returns the column string mapped to <paramref name="key"/> in <see cref="ColumnValues"/>,
    /// or an empty string when not present.
    /// </summary>
    public string GetColumnValue(string key)
    {
        if (string.IsNullOrEmpty(key) || _columnValues == null)
            return string.Empty;

        return _columnValues.TryGetValue(key, out string? value) && value != null
            ? value
            : string.Empty;
    }

    /// <summary>
    /// Builds the full hierarchical display path from the root ancestor down to this node.
    /// </summary>
    public string GetFullPath(string separator = " / ")
    {
        string sep = separator ?? " / ";
        if (Parent == null)
            return _label;

        var segments = new List<string>();
        MacTreeNode? cursor = this;
        while (cursor != null)
        {
            segments.Add(cursor._label);
            cursor = cursor.Parent;
        }

        segments.Reverse();
        return string.Join(sep, segments);
    }

    internal void SetExpandedSilent(bool expanded)
    {
        _isExpanded = expanded;
    }

    internal void SetCheckStateSilent(MacCheckState state)
    {
        _checkState = state;
    }

    private void ValidateChildCanBeAttached(MacTreeNode child)
    {
        if (ReferenceEquals(child, this))
            throw new InvalidOperationException("Cannot add a tree node as a child of itself.");

        if (IsDescendantOf(child))
            throw new InvalidOperationException("Cannot add an ancestor tree node as a descendant.");
    }

    private void PopulateLoadedChildren(IReadOnlyList<MacTreeNode>? loadedChildren)
    {
        if (ReferenceEquals(loadedChildren, _children))
            return;

        if (loadedChildren != null)
        {
            for (int i = 0; i < loadedChildren.Count; i++)
            {
                MacTreeNode? candidate = loadedChildren[i];
                if (candidate == null)
                    continue;
                ValidateChildCanBeAttached(candidate);
            }
        }

        for (int i = 0; i < _children.Count; i++)
        {
            _children[i].Parent = null;
        }

        _children.Clear();

        if (loadedChildren == null || loadedChildren.Count == 0)
            return;

        for (int i = 0; i < loadedChildren.Count; i++)
        {
            MacTreeNode? child = loadedChildren[i];
            if (child == null)
                continue;

            if (ReferenceEquals(child.Parent, this))
                continue;

            if (child.Parent != null)
            {
                child.Parent.RemoveChild(child);
            }

            child.Parent = this;
            _children.Add(child);
        }
    }

    private void NotifyTreeChanged()
    {
        MacTreeNode? cursor = this;
        while (cursor != null)
        {
            cursor.TreeChanged?.Invoke();
            cursor = cursor.Parent;
        }
    }
}
