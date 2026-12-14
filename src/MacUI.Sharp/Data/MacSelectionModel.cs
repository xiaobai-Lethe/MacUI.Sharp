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
/// for lists, data grids, trees, and collection views. Uses an O(1) inverted range representation
/// for <see cref="SelectAll"/> and <see cref="SelectRange"/> so million-row virtualized tables
/// stay O(1) in time and memory.
/// </summary>
public sealed class MacSelectionModel
{
    private readonly SortedSet<int> _selected = new();
    private readonly SortedSet<int> _excluded = new();
    private readonly ReadOnlyIndexCollection _readOnlySelected;
    private MacSelectionMode _selectionMode;
    private bool _hasInvertedRange;
    private int _rangeStart;
    private int _rangeEnd = -1;
    private int _version;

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
        _readOnlySelected = new ReadOnlyIndexCollection(this);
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
            else if (_selectionMode == MacSelectionMode.Single && SelectedCountLong > 1)
            {
                int keep = PrimaryIndex >= 0 && IsSelected(PrimaryIndex)
                    ? PrimaryIndex
                    : GetMinSelected();
                ClearStorage();
                _selected.Add(keep);
                PrimaryIndex = keep;
                AnchorIndex = keep;
                _version++;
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
    public bool HasSelection => _hasInvertedRange || _selected.Count > 0;

    /// <summary>
    /// Number of currently selected indices.
    /// </summary>
    public int SelectedCount
    {
        get
        {
            long count = SelectedCountLong;
            return count >= int.MaxValue ? int.MaxValue : (int)count;
        }
    }

    private long SelectedCountLong => _hasInvertedRange
        ? ((long)_rangeEnd - _rangeStart + 1L) - _excluded.Count + _selected.Count
        : _selected.Count;

    /// <summary>
    /// Returns <see langword="true"/> if <paramref name="index"/> is currently selected.
    /// </summary>
    public bool IsSelected(int index)
    {
        if (index < 0)
            return false;

        if (_hasInvertedRange && index >= _rangeStart && index <= _rangeEnd)
            return !_excluded.Contains(index);

        return _selected.Contains(index);
    }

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

        if (SelectedCountLong == 1 && IsSelected(index) && PrimaryIndex == index && AnchorIndex == index)
            return;

        ClearStorage();
        _selected.Add(index);
        PrimaryIndex = index;
        AnchorIndex = index;
        _version++;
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
            if (IsSelected(index))
            {
                ClearStorage();
                PrimaryIndex = -1;
                AnchorIndex = -1;
            }
            else
            {
                ClearStorage();
                _selected.Add(index);
                PrimaryIndex = index;
                AnchorIndex = index;
            }

            _version++;
            SelectionChanged?.Invoke();
            return;
        }

        bool removed;
        if (_hasInvertedRange && index >= _rangeStart && index <= _rangeEnd)
        {
            if (_excluded.Remove(index))
            {
                removed = false;
            }
            else
            {
                _excluded.Add(index);
                removed = true;
                NormalizeInvertedRange();
            }
        }
        else if (_selected.Remove(index))
        {
            removed = true;
        }
        else
        {
            _selected.Add(index);
            removed = false;
        }

        if (removed)
        {
            if (PrimaryIndex == index)
                PrimaryIndex = HasSelection ? GetMaxSelected() : -1;

            if (!HasSelection)
                AnchorIndex = -1;
        }
        else
        {
            PrimaryIndex = index;
            AnchorIndex = index;
        }

        _version++;
        SelectionChanged?.Invoke();
    }

    /// <summary>
    /// Selects all indices inclusively between <paramref name="fromIndex"/> and <paramref name="toIndex"/>
    /// (supporting both ascending and descending ranges) in O(1) time and O(1) memory.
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
        long expectedCount = (long)end - start + 1L;

        if (SelectedCountLong == expectedCount &&
            HasSelection &&
            GetMinSelected() == start &&
            GetMaxSelected() == end &&
            AnchorIndex == safeFrom &&
            PrimaryIndex == safeTo)
        {
            return;
        }

        ClearStorage();
        if (start == end)
        {
            _selected.Add(start);
        }
        else
        {
            _hasInvertedRange = true;
            _rangeStart = start;
            _rangeEnd = end;
        }

        AnchorIndex = safeFrom;
        PrimaryIndex = safeTo;
        _version++;
        SelectionChanged?.Invoke();
    }

    /// <summary>
    /// Selects all indices in <c>[0, totalCount - 1]</c> in O(1) time and O(1) memory
    /// when in <see cref="MacSelectionMode.Multiple"/>.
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

        if (SelectedCountLong == totalCount &&
            HasSelection &&
            GetMinSelected() == 0 &&
            GetMaxSelected() == totalCount - 1)
        {
            return;
        }

        ClearStorage();
        _hasInvertedRange = true;
        _rangeStart = 0;
        _rangeEnd = totalCount - 1;

        if (AnchorIndex < 0 || AnchorIndex >= totalCount)
            AnchorIndex = 0;

        PrimaryIndex = totalCount - 1;
        _version++;
        SelectionChanged?.Invoke();
    }

    /// <summary>
    /// Clears all selected indices and resets <see cref="PrimaryIndex"/> and <see cref="AnchorIndex"/> to <c>-1</c>.
    /// </summary>
    public void Clear()
    {
        if (!HasSelection && PrimaryIndex == -1 && AnchorIndex == -1)
            return;

        ClearStorage();
        PrimaryIndex = -1;
        AnchorIndex = -1;
        _version++;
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

        long previousCount = SelectedCountLong;
        _selected.RemoveWhere(i => i >= totalCount);

        if (_hasInvertedRange)
        {
            if (_rangeStart >= totalCount)
            {
                ClearInvertedRange();
            }
            else if (_rangeEnd >= totalCount)
            {
                _rangeEnd = totalCount - 1;
                _excluded.RemoveWhere(i => i >= totalCount);
                NormalizeInvertedRange();
            }
        }

        bool selectionChanged = SelectedCountLong != previousCount;
        bool metaChanged = false;

        if (PrimaryIndex >= totalCount)
        {
            PrimaryIndex = HasSelection ? GetMaxSelected() : -1;
            metaChanged = true;
        }

        if (AnchorIndex >= totalCount)
        {
            AnchorIndex = HasSelection ? GetMinSelected() : -1;
            metaChanged = true;
        }

        if (selectionChanged || metaChanged)
        {
            _version++;
            SelectionChanged?.Invoke();
        }
    }

    private void ClearStorage()
    {
        _selected.Clear();
        ClearInvertedRange();
    }

    private void ClearInvertedRange()
    {
        _hasInvertedRange = false;
        _rangeStart = 0;
        _rangeEnd = -1;
        if (_excluded.Count > 0)
            _excluded.Clear();
    }

    private void NormalizeInvertedRange()
    {
        if (!_hasInvertedRange)
            return;

        long rangeLength = (long)_rangeEnd - _rangeStart + 1L;
        if (_excluded.Count >= rangeLength)
        {
            ClearInvertedRange();
        }
    }

    private int GetMinSelected()
    {
        int min = int.MaxValue;
        if (_selected.Count > 0)
            min = _selected.Min;

        if (_hasInvertedRange && _rangeStart < min)
        {
            int candidate = _rangeStart;
            foreach (int ex in _excluded)
            {
                if (ex > candidate)
                    break;
                if (ex == candidate)
                    candidate++;
            }

            if (candidate <= _rangeEnd && candidate < min)
                min = candidate;
        }

        return min;
    }

    private int GetMaxSelected()
    {
        int max = -1;
        if (_selected.Count > 0)
            max = _selected.Max;

        if (_hasInvertedRange && _rangeEnd > max)
        {
            int candidate = _rangeEnd;
            foreach (int ex in _excluded.Reverse())
            {
                if (ex < candidate)
                    break;
                if (ex == candidate)
                    candidate--;
            }

            if (candidate >= _rangeStart && candidate > max)
                max = candidate;
        }

        return max;
    }

    private IEnumerator<int> GetSelectedEnumerator() =>
        _hasInvertedRange ? EnumerateInverted() : _selected.GetEnumerator();

    private IEnumerator<int> EnumerateInverted()
    {
        int version = _version;
        int rangeStart = _rangeStart;
        int rangeEnd = _rangeEnd;

        using SortedSet<int>.Enumerator extraEnum = _selected.GetEnumerator();
        bool hasExtra = extraEnum.MoveNext();

        while (hasExtra && extraEnum.Current < rangeStart)
        {
            yield return extraEnum.Current;
            if (version != _version)
                throw new InvalidOperationException("Collection was modified; enumeration operation may not execute.");
            hasExtra = extraEnum.MoveNext();
        }

        using SortedSet<int>.Enumerator excludedEnum = _excluded.GetEnumerator();
        bool hasExcluded = excludedEnum.MoveNext();

        for (int i = rangeStart; ; i++)
        {
            if (hasExcluded && excludedEnum.Current == i)
            {
                hasExcluded = excludedEnum.MoveNext();
            }
            else
            {
                yield return i;
                if (version != _version)
                    throw new InvalidOperationException("Collection was modified; enumeration operation may not execute.");
            }

            if (i == rangeEnd)
                break;
        }

        while (hasExtra)
        {
            if (extraEnum.Current > rangeEnd)
            {
                yield return extraEnum.Current;
                if (version != _version)
                    throw new InvalidOperationException("Collection was modified; enumeration operation may not execute.");
            }

            hasExtra = extraEnum.MoveNext();
        }
    }

    private sealed class ReadOnlyIndexCollection : IReadOnlyCollection<int>
    {
        private readonly MacSelectionModel _owner;

        public ReadOnlyIndexCollection(MacSelectionModel owner)
        {
            _owner = owner;
        }

        public int Count => _owner.SelectedCount;

        public IEnumerator<int> GetEnumerator() => _owner.GetSelectedEnumerator();

        IEnumerator IEnumerable.GetEnumerator() => _owner.GetSelectedEnumerator();
    }
}
