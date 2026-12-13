using System.Collections;
using System.Collections.Specialized;
using System.ComponentModel;

namespace MacUI.Sharp.Binding;

/// <summary>
/// Observable dynamic list supporting full <see cref="IList{T}"/>, <see cref="IReadOnlyList{T}"/>,
/// <see cref="INotifyCollectionChanged"/>, <see cref="INotifyPropertyChanged"/>, and bulk operations
/// (<see cref="AddRange"/>, <see cref="Reset"/>, <see cref="Replace"/>, <see cref="Move"/>).
/// </summary>
/// <typeparam name="T">Element type stored in the list.</typeparam>
public sealed class MacObservableList<T> : IList<T>, IReadOnlyList<T>, INotifyCollectionChanged, INotifyPropertyChanged
{
    private static readonly PropertyChangedEventArgs CountPropertyChangedArgs = new(nameof(Count));
    private static readonly PropertyChangedEventArgs IndexerPropertyChangedArgs = new("Item[]");

    private readonly List<T> _items;

    /// <summary>
    /// Raised with granular collection change details whenever items are added, removed, replaced, moved, or reset.
    /// </summary>
    public event NotifyCollectionChangedEventHandler? CollectionChanged;

    /// <summary>
    /// Raised when <see cref="Count"/> or the indexer (<c>Item[]</c>) changes.
    /// </summary>
    public event PropertyChangedEventHandler? PropertyChanged;

    /// <summary>
    /// Convenience event raised after any mutation to the list.
    /// </summary>
    public event Action? Changed;

    /// <summary>
    /// Initializes an empty observable list.
    /// </summary>
    public MacObservableList()
    {
        _items = new List<T>();
    }

    /// <summary>
    /// Initializes an empty observable list with the specified initial capacity.
    /// </summary>
    public MacObservableList(int capacity)
    {
        _items = new List<T>(capacity);
    }

    /// <summary>
    /// Initializes an observable list populated with copies of <paramref name="items"/>.
    /// </summary>
    public MacObservableList(IEnumerable<T> items)
    {
        if (items == null)
            throw new ArgumentNullException(nameof(items));

        _items = new List<T>(items);
    }

    /// <inheritdoc cref="ICollection{T}.Count" />
    public int Count => _items.Count;

    /// <inheritdoc />
    public bool IsReadOnly => false;

    /// <inheritdoc cref="IList{T}.this[int]" />
    public T this[int index]
    {
        get => _items[index];
        set => Replace(index, value);
    }

    /// <inheritdoc />
    public void Add(T item)
    {
        int index = _items.Count;
        _items.Add(item);
        RaiseCountAndIndexerChanged();
        RaiseCollectionChanged(new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Add, item, index));
    }

    /// <summary>
    /// Appends all elements of <paramref name="items"/> in a single batched change notification.
    /// </summary>
    public void AddRange(IEnumerable<T> items)
    {
        if (items == null)
            throw new ArgumentNullException(nameof(items));

        var added = new List<T>(items);
        if (added.Count == 0)
            return;

        int startIndex = _items.Count;
        _items.AddRange(added);
        RaiseCountAndIndexerChanged();
        RaiseCollectionChanged(new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Add, (IList)added, startIndex));
    }

    /// <inheritdoc />
    public void Insert(int index, T item)
    {
        _items.Insert(index, item);
        RaiseCountAndIndexerChanged();
        RaiseCollectionChanged(new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Add, item, index));
    }

    /// <summary>
    /// Replaces the item at <paramref name="index"/> with <paramref name="item"/> and raises a
    /// <see cref="NotifyCollectionChangedAction.Replace"/> notification.
    /// </summary>
    public void Replace(int index, T item)
    {
        T oldItem = _items[index];
        _items[index] = item;
        PropertyChanged?.Invoke(this, IndexerPropertyChangedArgs);
        RaiseCollectionChanged(new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Replace, item, oldItem, index));
    }

    /// <summary>
    /// Moves the item at <paramref name="oldIndex"/> to <paramref name="newIndex"/>.
    /// </summary>
    public void Move(int oldIndex, int newIndex)
    {
        if (oldIndex < 0 || oldIndex >= _items.Count)
            throw new ArgumentOutOfRangeException(nameof(oldIndex));
        if (newIndex < 0 || newIndex >= _items.Count)
            throw new ArgumentOutOfRangeException(nameof(newIndex));

        if (oldIndex == newIndex)
            return;

        T item = _items[oldIndex];
        _items.RemoveAt(oldIndex);
        _items.Insert(newIndex, item);

        PropertyChanged?.Invoke(this, IndexerPropertyChangedArgs);
        RaiseCollectionChanged(new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Move, item, newIndex, oldIndex));
    }

    /// <inheritdoc />
    public bool Remove(T item)
    {
        int index = _items.IndexOf(item);
        if (index < 0)
            return false;

        RemoveAt(index);
        return true;
    }

    /// <inheritdoc />
    public void RemoveAt(int index)
    {
        T removed = _items[index];
        _items.RemoveAt(index);
        RaiseCountAndIndexerChanged();
        RaiseCollectionChanged(new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Remove, removed, index));
    }

    /// <summary>
    /// Removes all items matching <paramref name="predicate"/> and raises a single reset notification if any were removed.
    /// </summary>
    public int RemoveAll(Predicate<T> predicate)
    {
        if (predicate == null)
            throw new ArgumentNullException(nameof(predicate));

        int removed = _items.RemoveAll(predicate);
        if (removed > 0)
        {
            RaiseCountAndIndexerChanged();
            RaiseCollectionChanged(new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Reset));
        }

        return removed;
    }

    /// <inheritdoc />
    public void Clear()
    {
        if (_items.Count == 0)
            return;

        _items.Clear();
        RaiseCountAndIndexerChanged();
        RaiseCollectionChanged(new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Reset));
    }

    /// <summary>
    /// Replaces the entire contents of the list with <paramref name="items"/> and raises a single
    /// <see cref="NotifyCollectionChangedAction.Reset"/> notification.
    /// </summary>
    public void Reset(IEnumerable<T> items)
    {
        if (items == null)
            throw new ArgumentNullException(nameof(items));

        // Materialize first in case the enumerable reads from this list.
        var snapshot = new List<T>(items);
        _items.Clear();
        _items.AddRange(snapshot);

        RaiseCountAndIndexerChanged();
        RaiseCollectionChanged(new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Reset));
    }

    /// <inheritdoc />
    public bool Contains(T item) => _items.Contains(item);

    /// <inheritdoc />
    public int IndexOf(T item) => _items.IndexOf(item);

    /// <inheritdoc />
    public void CopyTo(T[] array, int arrayIndex) => _items.CopyTo(array, arrayIndex);

    /// <inheritdoc />
    public IEnumerator<T> GetEnumerator() => _items.GetEnumerator();

    /// <inheritdoc />
    IEnumerator IEnumerable.GetEnumerator() => _items.GetEnumerator();

    private void RaiseCountAndIndexerChanged()
    {
        PropertyChanged?.Invoke(this, CountPropertyChangedArgs);
        PropertyChanged?.Invoke(this, IndexerPropertyChangedArgs);
    }

    private void RaiseCollectionChanged(NotifyCollectionChangedEventArgs args)
    {
        CollectionChanged?.Invoke(this, args);
        Changed?.Invoke();
    }
}
