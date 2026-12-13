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
    /// Appends <paramref name="child"/> to this node's children, detaching it from any previous parent,
    /// and returns <paramref name="child"/> for fluent hierarchy construction.
    /// </summary>
    public MacTreeNode AddChild(MacTreeNode child)
    {
        if (child == null)
            throw new ArgumentNullException(nameof(child));
        if (ReferenceEquals(child, this))
            throw new InvalidOperationException("Cannot add a tree node as a child of itself.");

        // Guard against cycles by verifying child is not an ancestor of this node.
        MacTreeNode? ancestor = Parent;
        while (ancestor != null)
        {
            if (ReferenceEquals(ancestor, child))
                throw new InvalidOperationException("Cannot add an ancestor tree node as a descendant.");
            ancestor = ancestor.Parent;
        }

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
