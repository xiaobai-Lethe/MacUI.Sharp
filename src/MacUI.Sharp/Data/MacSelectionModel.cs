using System.Collections;

namespace MacUI.Sharp.Data;

/// <summary>
/// Selection cardinality modes supported by macOS lists, tables, trees, and grids.
/// </summary>
public enum MacSelectionMode
{
    Single = 0,
    Multiple = 1,
    None = 2
}

/// <summary>
/// Manages single, multi, toggle, and range index selection with anchor/primary tracking
/// for lists, data grids, trees, and collection views.
/// </summary>
public sealed class MacSelectionModel
{
    private readonly SortedSet<int> _selected = new();
    private readonly ReadOnlyIndexCollection _readOnlySelected;
    private MacSelectionMode _selectionMode;

    /// <summary>
    /// Raised whenever the set of selected indices or primary/anchor state changes.
    /// </summary>
    public event Action? SelectionChanged;

    /// <summary>
    /// Initializes a new selection model using the specified <paramref name="selectionMode"/>.
    /// </summary>
    public MacSelectionModel(MacSelectionMode selectionMode = MacSelectionMode.Single)
    {
        _selectionMode = selectionMode;
        _readOnlySelected = new ReadOnlyIndexCollection(_selected);
    }

    /// <summary>
    /// Active selection mode. Switching to <see cref="MacSelectionMode.None"/> clears all selections;
    /// switching to <see cref="MacSelectionMode.Single"/> trims multi-selection down to a single item.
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
                Clear();
            }
            else if (_selectionMode == MacSelectionMode.Single && _selected.Count > 1)
            {
                int keep = PrimaryIndex >= 0 && _selected.Contains(PrimaryIndex)
                    ? PrimaryIndex
                    : _selected.Min;
                _selected.Clear();
                _selected.Add(keep);
                PrimaryIndex = keep;
                AnchorIndex = keep;
                SelectionChanged?.Invoke();
            }
        }
    }

    /// <summary>
    /// Read-only sorted view of all currently selected item indices.
    /// </summary>
    public IReadOnlyCollection<int> SelectedIndices => _readOnlySelected;

    /// <summary>
    /// Most recently focused or active selected index, or <c>-1</c> when nothing is selected.
    /// </summary>
    public int PrimaryIndex { get; private set; } = -1;

    /// <summary>
    /// Pivot index used as the origin for Shift+Click / keyboard range selections, or <c>-1</c> when unset.
    /// </summary>
    public int AnchorIndex { get; private set; } = -1;

    /// <summary>
    /// Returns <see langword="true"/> if at least one index is selected.
    /// </summary>
    public bool HasSelection => _selected.Count > 0;

    /// <summary>
    /// Number of currently selected indices.
    /// </summary>
    public int SelectedCount => _selected.Count;

    /// <summary>
    /// Returns <see langword="true"/> if <paramref name="index"/> is currently selected.
    /// </summary>
    public bool IsSelected(int index) => index >= 0 && _selected.Contains(index);

    /// <summary>
    /// Exclusively selects <paramref name="index"/> and updates both <see cref="PrimaryIndex"/> and <see cref="AnchorIndex"/>.
    /// Passing a negative index clears the selection.
    /// </summary>
    public void Select(int index)
    {
        if (_selectionMode == MacSelectionMode.None)
            return;

        if (index < 0)
        {
            Clear();
            return;
        }

        if (_selected.Count == 1 && _selected.Contains(index) && PrimaryIndex == index && AnchorIndex == index)
            return;

        _selected.Clear();
        _selected.Add(index);
        PrimaryIndex = index;
        AnchorIndex = index;
        SelectionChanged?.Invoke();
    }

    /// <summary>
    /// Toggles selection state for <paramref name="index"/>.
    /// In <see cref="MacSelectionMode.Multiple"/>, adds or removes <paramref name="index"/> without clearing other items.
    /// In <see cref="MacSelectionMode.Single"/>, deselects <paramref name="index"/> if selected or exclusively selects it otherwise.
    /// </summary>
    public void Toggle(int index)
    {
        if (_selectionMode == MacSelectionMode.None || index < 0)
            return;

        if (_selectionMode == MacSelectionMode.Single)
        {
            if (_selected.Contains(index))
            {
                _selected.Clear();
                PrimaryIndex = -1;
                AnchorIndex = -1;
            }
            else
            {
                _selected.Clear();
                _selected.Add(index);
                PrimaryIndex = index;
                AnchorIndex = index;
            }

            SelectionChanged?.Invoke();
            return;
        }

        if (_selected.Remove(index))
        {
            if (PrimaryIndex == index)
                PrimaryIndex = _selected.Count > 0 ? _selected.Max : -1;

            if (_selected.Count == 0)
                AnchorIndex = -1;
        }
        else
        {
            _selected.Add(index);
            PrimaryIndex = index;
            AnchorIndex = index;
        }

        SelectionChanged?.Invoke();
    }

    /// <summary>
    /// Selects all indices inclusively between <paramref name="fromIndex"/> and <paramref name="toIndex"/>
    /// (supporting both ascending and descending ranges).
    /// In <see cref="MacSelectionMode.Single"/>, selects only the target endpoint.
    /// </summary>
    public void SelectRange(int fromIndex, int toIndex)
    {
        if (_selectionMode == MacSelectionMode.None)
            return;

        if (fromIndex < 0 && toIndex < 0)
            return;

        int safeFrom = Math.Max(0, fromIndex);
        int safeTo = Math.Max(0, toIndex);

        if (_selectionMode == MacSelectionMode.Single)
        {
            Select(safeTo);
            return;
        }

        int start = Math.Min(safeFrom, safeTo);
        int end = Math.Max(safeFrom, safeTo);
        int expectedCount = end - start + 1;

        if (_selected.Count == expectedCount &&
            _selected.Min == start &&
            _selected.Max == end &&
            AnchorIndex == safeFrom &&
            PrimaryIndex == safeTo)
        {
            return;
        }

        _selected.Clear();
        for (int i = start; i <= end; i++)
        {
            _selected.Add(i);
        }

        AnchorIndex = safeFrom;
        PrimaryIndex = safeTo;
        SelectionChanged?.Invoke();
    }

    /// <summary>
    /// Selects all indices in <c>[0, totalCount - 1]</c> when in <see cref="MacSelectionMode.Multiple"/>.
    /// In <see cref="MacSelectionMode.Single"/>, selects index <c>0</c>.
    /// </summary>
    public void SelectAll(int totalCount)
    {
        if (_selectionMode == MacSelectionMode.None || totalCount <= 0)
            return;

        if (_selectionMode == MacSelectionMode.Single)
        {
            Select(0);
            return;
        }

        if (_selected.Count == totalCount && _selected.Min == 0 && _selected.Max == totalCount - 1)
            return;

        _selected.Clear();
        for (int i = 0; i < totalCount; i++)
        {
            _selected.Add(i);
        }

        if (AnchorIndex < 0 || AnchorIndex >= totalCount)
            AnchorIndex = 0;

        PrimaryIndex = totalCount - 1;
        SelectionChanged?.Invoke();
    }

    /// <summary>
    /// Clears all selected indices and resets <see cref="PrimaryIndex"/> and <see cref="AnchorIndex"/> to <c>-1</c>.
    /// </summary>
    public void Clear()
    {
        if (_selected.Count == 0 && PrimaryIndex == -1 && AnchorIndex == -1)
            return;

        _selected.Clear();
        PrimaryIndex = -1;
        AnchorIndex = -1;
        SelectionChanged?.Invoke();
    }

    /// <summary>
    /// Prunes any selected indices outside <c>[0, totalCount - 1]</c> after a data source shrinks.
    /// </summary>
    public void ClampToCount(int totalCount)
    {
        if (totalCount <= 0)
        {
            Clear();
            return;
        }

        int removed = _selected.RemoveWhere(i => i >= totalCount);
        bool metaChanged = false;

        if (PrimaryIndex >= totalCount)
        {
            PrimaryIndex = _selected.Count > 0 ? _selected.Max : -1;
            metaChanged = true;
        }

        if (AnchorIndex >= totalCount)
        {
            AnchorIndex = _selected.Count > 0 ? _selected.Min : -1;
            metaChanged = true;
        }

        if (removed > 0 || metaChanged)
        {
            SelectionChanged?.Invoke();
        }
    }

    private sealed class ReadOnlyIndexCollection : IReadOnlyCollection<int>
    {
        private readonly SortedSet<int> _source;

        public ReadOnlyIndexCollection(SortedSet<int> source)
        {
            _source = source;
        }

        public int Count => _source.Count;

        public IEnumerator<int> GetEnumerator() => _source.GetEnumerator();

        IEnumerator IEnumerable.GetEnumerator() => _source.GetEnumerator();
    }
}
