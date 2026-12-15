using System.Collections;
using MacUI.Sharp.Compatibility;
using MacUI.Sharp.Core;
using MacUI.Sharp.Primitives;

namespace MacUI.Sharp.Layout;

/// <summary>
/// Specifies how a <see cref="MacGridLength"/> value is interpreted for a <see cref="MacGrid"/> row or column track.
/// </summary>
public enum MacGridUnitType
{
    /// <summary>
    /// Sizes the track automatically to fit the desired size of its child elements.
    /// </summary>
    Auto = 0,

    /// <summary>
    /// Sizes the track to a fixed length measured in device-independent pixels (DIPs).
    /// </summary>
    Pixel = 1,

    /// <summary>
    /// Sizes the track as a weighted proportion of the remaining available space.
    /// </summary>
    Star = 2
}

/// <summary>
/// Represents a column width or row height definition for <see cref="MacGrid"/>.
/// </summary>
/// <param name="Value">The numeric track magnitude (DIPs for <see cref="MacGridUnitType.Pixel"/>, proportional weight for <see cref="MacGridUnitType.Star"/>, or <c>0</c> for <see cref="MacGridUnitType.Auto"/>).</param>
/// <param name="UnitType">The track sizing unit controlling how <paramref name="Value"/> is interpreted.</param>
public readonly record struct MacGridLength(float Value, MacGridUnitType UnitType)
{
    /// <summary>
    /// Gets an automatic track length sized to fit its child content.
    /// </summary>
    public static MacGridLength Auto => new(0f, MacGridUnitType.Auto);

    /// <summary>
    /// Creates a fixed pixel-sized track length in DIPs.
    /// </summary>
    /// <param name="pixels">The desired fixed track size in DIPs; negative, <see cref="float.NaN"/>, or infinite values are clamped to <c>0</c>.</param>
    /// <returns>A <see cref="MacGridLength"/> with <see cref="MacGridUnitType.Pixel"/> units.</returns>
    public static MacGridLength Pixels(float pixels) =>
        new((float.IsNaN(pixels) || float.IsInfinity(pixels)) ? 0f : Math.Max(0f, pixels), MacGridUnitType.Pixel);

    /// <summary>
    /// Creates a proportional star-weighted track length.
    /// </summary>
    /// <param name="weight">The relative star weight (default <c>1</c>); <see cref="float.NaN"/> or infinite values default to <c>1</c>, and smaller values are clamped to <c>0.0001</c>.</param>
    /// <returns>A <see cref="MacGridLength"/> with <see cref="MacGridUnitType.Star"/> units.</returns>
    public static MacGridLength Star(float weight = 1f) =>
        new((float.IsNaN(weight) || float.IsInfinity(weight)) ? 1f : Math.Max(0.0001f, weight), MacGridUnitType.Star);

    /// <summary>
    /// Gets a value indicating whether <see cref="UnitType"/> is <see cref="MacGridUnitType.Auto"/>.
    /// </summary>
    public bool IsAuto => UnitType == MacGridUnitType.Auto;

    /// <summary>
    /// Gets a value indicating whether <see cref="UnitType"/> is <see cref="MacGridUnitType.Pixel"/>.
    /// </summary>
    public bool IsPixel => UnitType == MacGridUnitType.Pixel;

    /// <summary>
    /// Gets a value indicating whether <see cref="UnitType"/> is <see cref="MacGridUnitType.Star"/>.
    /// </summary>
    public bool IsStar => UnitType == MacGridUnitType.Star;
}

/// <summary>
/// Base observable track definition for a row or column in <see cref="MacGrid"/>.
/// Raises <see cref="Changed"/> whenever <see cref="Length"/>, <see cref="MinLength"/>, or <see cref="MaxLength"/> changes.
/// </summary>
public abstract class MacGridTrackDefinition
{
    private MacGridLength _length;
    private float _minLength;
    private float _maxLength;
    private float _actualLength;

    /// <summary>
    /// Raised whenever <see cref="Length"/>, <see cref="MinLength"/>, or <see cref="MaxLength"/> changes.
    /// </summary>
    public event Action? Changed;

    /// <summary>
    /// Initializes a new track definition with a default proportional length of <c>1*</c>.
    /// </summary>
    protected MacGridTrackDefinition()
        : this(MacGridLength.Star(1f))
    {
    }

    /// <summary>
    /// Initializes a new track definition with the specified sizing rule and optional minimum and maximum constraints.
    /// </summary>
    /// <param name="length">The desired track sizing rule.</param>
    /// <param name="minLength">The minimum track length in DIPs (default <c>0</c>).</param>
    /// <param name="maxLength">The maximum track length in DIPs (default <see cref="float.PositiveInfinity"/>).</param>
    protected MacGridTrackDefinition(
        MacGridLength length,
        float minLength = 0f,
        float maxLength = float.PositiveInfinity)
    {
        _length = SanitizeLength(length);
        _minLength = SanitizeMinLength(minLength);
        _maxLength = SanitizeMaxLength(maxLength);
    }

    /// <summary>
    /// Desired track sizing rule (<see cref="MacGridUnitType.Auto"/>, <see cref="MacGridUnitType.Pixel"/>, or <see cref="MacGridUnitType.Star"/>).
    /// </summary>
    public MacGridLength Length
    {
        get => _length;
        set
        {
            MacGridLength sanitized = SanitizeLength(value);
            if (_length.UnitType == sanitized.UnitType && ApproximatelyEqual(_length.Value, sanitized.Value))
                return;

            _length = sanitized;
            NotifyChanged();
        }
    }

    /// <summary>
    /// Minimum track length in DIPs (default <c>0</c>).
    /// </summary>
    public float MinLength
    {
        get => _minLength;
        set
        {
            float sanitized = SanitizeMinLength(value);
            if (ApproximatelyEqual(_minLength, sanitized))
                return;

            _minLength = sanitized;
            NotifyChanged();
        }
    }

    /// <summary>
    /// Maximum track length in DIPs (default <see cref="float.PositiveInfinity"/>).
    /// </summary>
    public float MaxLength
    {
        get => _maxLength;
        set
        {
            float sanitized = SanitizeMaxLength(value);
            if (ApproximatelyEqual(_maxLength, sanitized))
                return;

            _maxLength = sanitized;
            NotifyChanged();
        }
    }

    /// <summary>
    /// Actual arranged pixel length in DIPs from the most recent <see cref="MacGrid"/> arrange pass.
    /// </summary>
    public float ActualLength => _actualLength;

    /// <summary>
    /// Raises the <see cref="Changed"/> event to notify listeners that this track definition has been modified.
    /// </summary>
    protected void NotifyChanged() => Changed?.Invoke();

    internal void SetActualLength(float value)
    {
        if (float.IsNaN(value) || float.IsInfinity(value) || value < 0f)
            _actualLength = 0f;
        else
            _actualLength = value;
    }

    internal static MacGridLength SanitizeLength(MacGridLength length)
    {
        return length.UnitType switch
        {
            MacGridUnitType.Auto => MacGridLength.Auto,
            MacGridUnitType.Pixel => float.IsNaN(length.Value) || float.IsInfinity(length.Value) || length.Value < 0f
                ? MacGridLength.Pixels(0f)
                : MacGridLength.Pixels(length.Value),
            MacGridUnitType.Star => float.IsNaN(length.Value) || float.IsInfinity(length.Value)
                ? MacGridLength.Star(1f)
                : MacGridLength.Star(length.Value),
            _ => MacGridLength.Star(1f)
        };
    }

    internal static float SanitizeMinLength(float value)
    {
        if (float.IsNaN(value) || float.IsInfinity(value) || value < 0f)
            return 0f;
        return value;
    }

    internal static float SanitizeMaxLength(float value)
    {
        if (float.IsNaN(value) || float.IsPositiveInfinity(value))
            return float.PositiveInfinity;
        if (float.IsNegativeInfinity(value) || value < 0f)
            return 0f;
        return value;
    }

    private static bool ApproximatelyEqual(float a, float b)
    {
        if (a == b)
            return true;
        if (float.IsNaN(a) || float.IsNaN(b) || float.IsInfinity(a) || float.IsInfinity(b))
            return false;
        return Math.Abs(a - b) <= 0.00001f;
    }
}

/// <summary>
/// Observable row track definition for <see cref="MacGrid.RowDefinitions"/>.
/// </summary>
public class MacRowDefinition : MacGridTrackDefinition
{
    /// <summary>
    /// Initializes a new <see cref="MacRowDefinition"/> with a default height of <c>1*</c>.
    /// </summary>
    public MacRowDefinition()
        : base(MacGridLength.Star(1f))
    {
    }

    /// <summary>
    /// Initializes a new <see cref="MacRowDefinition"/> with the specified height sizing rule and optional min/max bounds.
    /// </summary>
    /// <param name="height">The row height sizing rule.</param>
    /// <param name="minHeight">The minimum row height in DIPs (default <c>0</c>).</param>
    /// <param name="maxHeight">The maximum row height in DIPs (default <see cref="float.PositiveInfinity"/>).</param>
    public MacRowDefinition(
        MacGridLength height,
        float minHeight = 0f,
        float maxHeight = float.PositiveInfinity)
        : base(height, minHeight, maxHeight)
    {
    }

    /// <summary>
    /// Initializes a new fixed-height <see cref="MacRowDefinition"/> in DIPs with optional min/max bounds.
    /// </summary>
    /// <param name="pixels">The fixed row height in DIPs.</param>
    /// <param name="minHeight">The minimum row height in DIPs (default <c>0</c>).</param>
    /// <param name="maxHeight">The maximum row height in DIPs (default <see cref="float.PositiveInfinity"/>).</param>
    public MacRowDefinition(
        float pixels,
        float minHeight = 0f,
        float maxHeight = float.PositiveInfinity)
        : base(MacGridLength.Pixels(pixels), minHeight, maxHeight)
    {
    }

    /// <summary>
    /// Row height sizing definition. Setting this property raises <see cref="MacGridTrackDefinition.Changed"/>.
    /// </summary>
    public MacGridLength Height
    {
        get => Length;
        set => Length = value;
    }

    /// <summary>
    /// Minimum row height in DIPs (default <c>0</c>).
    /// </summary>
    public float MinHeight
    {
        get => MinLength;
        set => MinLength = value;
    }

    /// <summary>
    /// Maximum row height in DIPs (default <see cref="float.PositiveInfinity"/>).
    /// </summary>
    public float MaxHeight
    {
        get => MaxLength;
        set => MaxLength = value;
    }

    /// <summary>
    /// Actual arranged row height in DIPs from the most recent <see cref="MacGrid"/> arrange pass.
    /// </summary>
    public float ActualHeight => ActualLength;
}

/// <summary>
/// Observable column track definition for <see cref="MacGrid.ColumnDefinitions"/>.
/// </summary>
public class MacColumnDefinition : MacGridTrackDefinition
{
    /// <summary>
    /// Initializes a new <see cref="MacColumnDefinition"/> with a default width of <c>1*</c>.
    /// </summary>
    public MacColumnDefinition()
        : base(MacGridLength.Star(1f))
    {
    }

    /// <summary>
    /// Initializes a new <see cref="MacColumnDefinition"/> with the specified width sizing rule and optional min/max bounds.
    /// </summary>
    /// <param name="width">The column width sizing rule.</param>
    /// <param name="minWidth">The minimum column width in DIPs (default <c>0</c>).</param>
    /// <param name="maxWidth">The maximum column width in DIPs (default <see cref="float.PositiveInfinity"/>).</param>
    public MacColumnDefinition(
        MacGridLength width,
        float minWidth = 0f,
        float maxWidth = float.PositiveInfinity)
        : base(width, minWidth, maxWidth)
    {
    }

    /// <summary>
    /// Initializes a new fixed-width <see cref="MacColumnDefinition"/> in DIPs with optional min/max bounds.
    /// </summary>
    /// <param name="pixels">The fixed column width in DIPs.</param>
    /// <param name="minWidth">The minimum column width in DIPs (default <c>0</c>).</param>
    /// <param name="maxWidth">The maximum column width in DIPs (default <see cref="float.PositiveInfinity"/>).</param>
    public MacColumnDefinition(
        float pixels,
        float minWidth = 0f,
        float maxWidth = float.PositiveInfinity)
        : base(MacGridLength.Pixels(pixels), minWidth, maxWidth)
    {
    }

    /// <summary>
    /// Column width sizing definition. Setting this property raises <see cref="MacGridTrackDefinition.Changed"/>.
    /// </summary>
    public MacGridLength Width
    {
        get => Length;
        set => Length = value;
    }

    /// <summary>
    /// Minimum column width in DIPs (default <c>0</c>).
    /// </summary>
    public float MinWidth
    {
        get => MinLength;
        set => MinLength = value;
    }

    /// <summary>
    /// Maximum column width in DIPs (default <see cref="float.PositiveInfinity"/>).
    /// </summary>
    public float MaxWidth
    {
        get => MaxLength;
        set => MaxLength = value;
    }

    /// <summary>
    /// Actual arranged column width in DIPs from the most recent <see cref="MacGrid"/> arrange pass.
    /// </summary>
    public float ActualWidth => ActualLength;
}

internal interface IGridLengthTrackBacking
{
    event Action? Changed;
    int Count { get; }
    MacGridLength GetLength(int index);
    void SetLength(int index, MacGridLength value);
    void AddLength(MacGridLength value);
    void AddLengths(IEnumerable<MacGridLength> values);
    void InsertLength(int index, MacGridLength value);
    void RemoveAt(int index);
    void Clear();
}

/// <summary>
/// Observable collection of <see cref="MacGridTrackDefinition"/> instances that automatically attaches and detaches
/// item <see cref="MacGridTrackDefinition.Changed"/> handlers and notifies its owning <see cref="MacGrid"/>
/// to invalidate layout on any structural or track sizing change.
/// </summary>
/// <typeparam name="T">Concrete track definition type (<see cref="MacRowDefinition"/> or <see cref="MacColumnDefinition"/>).</typeparam>
public sealed class MacGridDefinitionCollection<T> : IList<T>, IReadOnlyList<T>, IGridLengthTrackBacking
    where T : MacGridTrackDefinition
{
    private readonly List<T> _items = new();
    private readonly Action? _onChanged;
    private readonly Func<MacGridLength, T>? _lengthFactory;

    /// <summary>
    /// Raised whenever items are added, inserted, replaced, removed, cleared, or any contained track definition changes.
    /// </summary>
    public event Action? Changed;

    /// <summary>
    /// Initializes a new standalone empty <see cref="MacGridDefinitionCollection{T}"/>.
    /// </summary>
    public MacGridDefinitionCollection()
    {
    }

    internal MacGridDefinitionCollection(Action? onChanged, Func<MacGridLength, T>? lengthFactory = null)
    {
        _onChanged = onChanged;
        _lengthFactory = lengthFactory;
    }

    /// <summary>
    /// Gets the number of track definitions currently in this collection.
    /// </summary>
    public int Count => _items.Count;

    /// <summary>
    /// Gets a value indicating whether this collection is read-only (always <see langword="false"/>).
    /// </summary>
    public bool IsReadOnly => false;

    /// <summary>
    /// Gets or sets the track definition at the specified zero-based <paramref name="index"/>.
    /// </summary>
    /// <param name="index">The zero-based index of the track definition to get or replace.</param>
    /// <value>The track definition at <paramref name="index"/>.</value>
    public T this[int index]
    {
        get => _items[index];
        set
        {
            if (value == null)
                throw new ArgumentNullException(nameof(value));

            T oldItem = _items[index];
            if (ReferenceEquals(oldItem, value))
                return;

            bool alreadyHasNew = ContainsReference(value);
            _items[index] = value;

            if (!ContainsReference(oldItem))
            {
                oldItem.Changed -= OnItemChanged;
                oldItem.SetActualLength(0f);
            }

            if (!alreadyHasNew)
                value.Changed += OnItemChanged;

            NotifyChanged();
        }
    }

    /// <summary>
    /// Appends a track definition to the end of this collection and notifies layout listeners.
    /// </summary>
    /// <param name="item">The track definition to append.</param>
    public void Add(T item)
    {
        if (item == null)
            throw new ArgumentNullException(nameof(item));

        bool alreadyPresent = ContainsReference(item);
        _items.Add(item);
        if (!alreadyPresent)
            item.Changed += OnItemChanged;

        NotifyChanged();
    }

    /// <summary>
    /// Appends all track definitions in <paramref name="items"/> and raises a single layout invalidation.
    /// </summary>
    /// <param name="items">The sequence of non-null track definitions to append.</param>
    public void AddRange(IEnumerable<T> items)
    {
        if (items == null)
            throw new ArgumentNullException(nameof(items));

        var snapshot = new List<T>();
        foreach (T item in items)
        {
            if (item == null)
                throw new ArgumentNullException(nameof(items), "Track definition collection cannot contain null items.");
            snapshot.Add(item);
        }

        if (snapshot.Count == 0)
            return;

        for (int i = 0; i < snapshot.Count; i++)
        {
            T item = snapshot[i];
            bool alreadyPresent = ContainsReference(item);
            _items.Add(item);
            if (!alreadyPresent)
                item.Changed += OnItemChanged;
        }

        NotifyChanged();
    }

    /// <summary>
    /// Appends all specified track definitions and raises a single layout invalidation.
    /// </summary>
    /// <param name="items">The non-null track definitions to append.</param>
    public void AddRange(params T[] items)
    {
        if (items == null)
            throw new ArgumentNullException(nameof(items));

        AddRange((IEnumerable<T>)items);
    }

    /// <summary>
    /// Inserts a track definition at the specified zero-based <paramref name="index"/> and notifies layout listeners.
    /// </summary>
    /// <param name="index">The zero-based index at which <paramref name="item"/> should be inserted.</param>
    /// <param name="item">The track definition to insert.</param>
    public void Insert(int index, T item)
    {
        if (item == null)
            throw new ArgumentNullException(nameof(item));

        bool alreadyPresent = ContainsReference(item);
        _items.Insert(index, item);
        if (!alreadyPresent)
            item.Changed += OnItemChanged;

        NotifyChanged();
    }

    /// <summary>
    /// Removes the first occurrence of <paramref name="item"/> from this collection and notifies layout listeners.
    /// </summary>
    /// <param name="item">The track definition to remove.</param>
    /// <returns><see langword="true"/> if <paramref name="item"/> was found and removed; otherwise, <see langword="false"/>.</returns>
    public bool Remove(T item)
    {
        if (item == null)
            return false;

        int index = _items.IndexOf(item);
        if (index < 0)
            return false;

        RemoveAt(index);
        return true;
    }

    /// <summary>
    /// Removes the track definition at the specified zero-based <paramref name="index"/> and notifies layout listeners.
    /// </summary>
    /// <param name="index">The zero-based index of the track definition to remove.</param>
    public void RemoveAt(int index)
    {
        T removed = _items[index];
        _items.RemoveAt(index);
        if (!ContainsReference(removed))
        {
            removed.Changed -= OnItemChanged;
            removed.SetActualLength(0f);
        }

        NotifyChanged();
    }

    /// <summary>
    /// Removes all track definitions from this collection, detaching their change handlers and notifying layout listeners.
    /// </summary>
    public void Clear()
    {
        if (_items.Count == 0)
            return;

        for (int i = 0; i < _items.Count; i++)
        {
            _items[i].Changed -= OnItemChanged;
            _items[i].SetActualLength(0f);
        }

        _items.Clear();
        NotifyChanged();
    }

    /// <summary>
    /// Determines whether this collection contains the specified track definition.
    /// </summary>
    /// <param name="item">The track definition to locate.</param>
    /// <returns><see langword="true"/> if <paramref name="item"/> is found; otherwise, <see langword="false"/>.</returns>
    public bool Contains(T item) => _items.Contains(item);

    /// <summary>
    /// Returns the zero-based index of the first occurrence of <paramref name="item"/>, or <c>-1</c> if not found.
    /// </summary>
    /// <param name="item">The track definition to locate.</param>
    /// <returns>The zero-based index of <paramref name="item"/> if found; otherwise, <c>-1</c>.</returns>
    public int IndexOf(T item) => _items.IndexOf(item);

    /// <summary>
    /// Copies the elements of this collection to <paramref name="array"/> starting at <paramref name="arrayIndex"/>.
    /// </summary>
    /// <param name="array">The destination array.</param>
    /// <param name="arrayIndex">The zero-based index in <paramref name="array"/> at which copying begins.</param>
    public void CopyTo(T[] array, int arrayIndex) => _items.CopyTo(array, arrayIndex);

    /// <summary>
    /// Returns an enumerator that iterates through the track definitions in this collection.
    /// </summary>
    /// <returns>An enumerator for this collection.</returns>
    public IEnumerator<T> GetEnumerator() => _items.GetEnumerator();

    /// <inheritdoc />
    IEnumerator IEnumerable.GetEnumerator() => _items.GetEnumerator();

    MacGridLength IGridLengthTrackBacking.GetLength(int index) => _items[index].Length;

    void IGridLengthTrackBacking.SetLength(int index, MacGridLength value) => _items[index].Length = value;

    void IGridLengthTrackBacking.AddLength(MacGridLength value)
    {
        if (_lengthFactory == null)
            throw new InvalidOperationException("Track length factory is not configured for this collection.");
        Add(_lengthFactory(value));
    }

    void IGridLengthTrackBacking.AddLengths(IEnumerable<MacGridLength> values)
    {
        if (values == null)
            throw new ArgumentNullException(nameof(values));
        if (_lengthFactory == null)
            throw new InvalidOperationException("Track length factory is not configured for this collection.");

        var snapshot = new List<T>();
        foreach (MacGridLength value in values)
            snapshot.Add(_lengthFactory(value));

        AddRange(snapshot);
    }

    void IGridLengthTrackBacking.InsertLength(int index, MacGridLength value)
    {
        if (_lengthFactory == null)
            throw new InvalidOperationException("Track length factory is not configured for this collection.");
        Insert(index, _lengthFactory(value));
    }

    private bool ContainsReference(T target)
    {
        for (int i = 0; i < _items.Count; i++)
        {
            if (ReferenceEquals(_items[i], target))
                return true;
        }

        return false;
    }

    private void OnItemChanged() => NotifyChanged();

    private void NotifyChanged()
    {
        _onChanged?.Invoke();
        Changed?.Invoke();
    }
}

/// <summary>
/// Observable <see cref="MacGridLength"/> collection synchronized with a <see cref="MacGrid"/>'s
/// <see cref="MacGrid.ColumnDefinitions"/> or <see cref="MacGrid.RowDefinitions"/>.
/// </summary>
public sealed class MacGridLengthCollection : IList<MacGridLength>, IReadOnlyList<MacGridLength>
{
    private readonly IGridLengthTrackBacking _backing;

    internal MacGridLengthCollection(IGridLengthTrackBacking backing)
    {
        _backing = backing ?? throw new ArgumentNullException(nameof(backing));
    }

    /// <summary>
    /// Raised whenever track lengths or definitions in this collection change.
    /// </summary>
    public event Action? Changed
    {
        add => _backing.Changed += value;
        remove => _backing.Changed -= value;
    }

    /// <summary>
    /// Gets the number of track lengths in this synchronized collection.
    /// </summary>
    public int Count => _backing.Count;

    /// <summary>
    /// Gets a value indicating whether this collection is read-only (always <see langword="false"/>).
    /// </summary>
    public bool IsReadOnly => false;

    /// <summary>
    /// Gets or sets the <see cref="MacGridLength"/> of the backing track definition at <paramref name="index"/>.
    /// </summary>
    /// <param name="index">The zero-based index of the track length to get or update.</param>
    /// <value>The <see cref="MacGridLength"/> at <paramref name="index"/>.</value>
    public MacGridLength this[int index]
    {
        get => _backing.GetLength(index);
        set => _backing.SetLength(index, value);
    }

    /// <summary>
    /// Appends a new track definition with the specified <paramref name="item"/> length.
    /// </summary>
    /// <param name="item">The track length to append.</param>
    public void Add(MacGridLength item) => _backing.AddLength(item);

    /// <summary>
    /// Appends all specified track lengths in a single layout invalidation.
    /// </summary>
    /// <param name="items">The sequence of track lengths to append.</param>
    public void AddRange(IEnumerable<MacGridLength> items)
    {
        if (items == null)
            throw new ArgumentNullException(nameof(items));

        _backing.AddLengths(items);
    }

    /// <summary>
    /// Appends all specified track lengths in a single layout invalidation.
    /// </summary>
    /// <param name="items">The track lengths to append.</param>
    public void AddRange(params MacGridLength[] items)
    {
        if (items == null)
            throw new ArgumentNullException(nameof(items));

        _backing.AddLengths(items);
    }

    /// <summary>
    /// Inserts a new track definition with length <paramref name="item"/> at the specified zero-based <paramref name="index"/>.
    /// </summary>
    /// <param name="index">The zero-based index at which to insert the track.</param>
    /// <param name="item">The track length to insert.</param>
    public void Insert(int index, MacGridLength item) => _backing.InsertLength(index, item);

    /// <summary>
    /// Removes the first track whose length matches <paramref name="item"/>.
    /// </summary>
    /// <param name="item">The track length to remove.</param>
    /// <returns><see langword="true"/> if a matching track was removed; otherwise, <see langword="false"/>.</returns>
    public bool Remove(MacGridLength item)
    {
        int index = IndexOf(item);
        if (index < 0)
            return false;

        _backing.RemoveAt(index);
        return true;
    }

    /// <summary>
    /// Removes the track definition at the specified zero-based <paramref name="index"/>.
    /// </summary>
    /// <param name="index">The zero-based index of the track to remove.</param>
    public void RemoveAt(int index) => _backing.RemoveAt(index);

    /// <summary>
    /// Removes all backing track definitions from this collection.
    /// </summary>
    public void Clear() => _backing.Clear();

    /// <summary>
    /// Determines whether any backing track definition has a length equal to <paramref name="item"/>.
    /// </summary>
    /// <param name="item">The track length to search for.</param>
    /// <returns><see langword="true"/> if a matching track length exists; otherwise, <see langword="false"/>.</returns>
    public bool Contains(MacGridLength item) => IndexOf(item) >= 0;

    /// <summary>
    /// Returns the zero-based index of the first track whose length matches <paramref name="item"/>, or <c>-1</c> if not found.
    /// </summary>
    /// <param name="item">The track length to locate.</param>
    /// <returns>The zero-based index of the matching track, or <c>-1</c> if none matches.</returns>
    public int IndexOf(MacGridLength item)
    {
        MacGridLength sanitized = MacGridTrackDefinition.SanitizeLength(item);
        int count = _backing.Count;
        for (int i = 0; i < count; i++)
        {
            if (_backing.GetLength(i) == sanitized)
                return i;
        }

        return -1;
    }

    /// <summary>
    /// Copies all track lengths to <paramref name="array"/> starting at <paramref name="arrayIndex"/>.
    /// </summary>
    /// <param name="array">The destination array.</param>
    /// <param name="arrayIndex">The zero-based index in <paramref name="array"/> at which copying begins.</param>
    public void CopyTo(MacGridLength[] array, int arrayIndex)
    {
        if (array == null)
            throw new ArgumentNullException(nameof(array));
        if (arrayIndex < 0)
            throw new ArgumentOutOfRangeException(nameof(arrayIndex));

        int count = _backing.Count;
        if (array.Length - arrayIndex < count)
            throw new ArgumentException("Destination array is not long enough.", nameof(array));

        for (int i = 0; i < count; i++)
            array[arrayIndex + i] = _backing.GetLength(i);
    }

    /// <summary>
    /// Returns an enumerator that iterates through the track lengths in this collection.
    /// </summary>
    /// <returns>An enumerator for the track lengths.</returns>
    public IEnumerator<MacGridLength> GetEnumerator()
    {
        int count = _backing.Count;
        for (int i = 0; i < count; i++)
            yield return _backing.GetLength(i);
    }

    /// <inheritdoc />
    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
}

/// <summary>
/// Flexible two-dimensional row/column layout container supporting Pixels, Auto, and proportional Star tracks
/// with observable track definitions and min/max length constraints.
/// </summary>
public class MacGrid : MacElement
{
    private readonly record struct CellPlacement(int Row, int Column, int RowSpan, int ColumnSpan);

    private readonly record struct ResolvedTrack(MacGridLength Length, float MinLength, float MaxLength)
    {
        public bool IsAuto => Length.IsAuto;
        public bool IsPixel => Length.IsPixel;
        public bool IsStar => Length.IsStar;
        public float Value => Length.Value;
        public float EffectiveMaxLength => Math.Max(MinLength, MaxLength);

        public float Clamp(float size)
        {
            float clamped = Math.Max(MinLength, size);
            float max = EffectiveMaxLength;
            if (!float.IsPositiveInfinity(max) && clamped > max)
                clamped = max;
            return Math.Max(0f, clamped);
        }
    }

    private readonly Dictionary<MacElement, CellPlacement> _placements = new();
    private readonly MacGridDefinitionCollection<MacColumnDefinition> _columnDefinitions;
    private readonly MacGridDefinitionCollection<MacRowDefinition> _rowDefinitions;
    private readonly MacGridLengthCollection _columns;
    private readonly MacGridLengthCollection _rows;

    private float[] _actualColumnWidths = Array.Empty<float>();
    private float[] _actualRowHeights = Array.Empty<float>();
    private float _columnSpacing;
    private float _rowSpacing;

    /// <summary>
    /// Initializes a new empty <see cref="MacGrid"/> container with observable row and column definition collections.
    /// </summary>
    public MacGrid()
    {
        _columnDefinitions = new MacGridDefinitionCollection<MacColumnDefinition>(
            OnTrackDefinitionsChanged,
            static length => new MacColumnDefinition(length));
        _rowDefinitions = new MacGridDefinitionCollection<MacRowDefinition>(
            OnTrackDefinitionsChanged,
            static length => new MacRowDefinition(length));
        _columns = new MacGridLengthCollection(_columnDefinitions);
        _rows = new MacGridLengthCollection(_rowDefinitions);
    }

    /// <summary>
    /// Observable collection of column track definitions. Mutating this collection or any definition's
    /// <see cref="MacColumnDefinition.Width"/>, <see cref="MacColumnDefinition.MinWidth"/>, or
    /// <see cref="MacColumnDefinition.MaxWidth"/> automatically invalidates layout.
    /// </summary>
    public MacGridDefinitionCollection<MacColumnDefinition> ColumnDefinitions => _columnDefinitions;

    /// <summary>
    /// Observable collection of row track definitions. Mutating this collection or any definition's
    /// <see cref="MacRowDefinition.Height"/>, <see cref="MacRowDefinition.MinHeight"/>, or
    /// <see cref="MacRowDefinition.MaxHeight"/> automatically invalidates layout.
    /// </summary>
    public MacGridDefinitionCollection<MacRowDefinition> RowDefinitions => _rowDefinitions;

    /// <summary>
    /// Synchronized observable view of column <see cref="MacGridLength"/> values backed by <see cref="ColumnDefinitions"/>.
    /// </summary>
    public MacGridLengthCollection Columns => _columns;

    /// <summary>
    /// Synchronized observable view of row <see cref="MacGridLength"/> values backed by <see cref="RowDefinitions"/>.
    /// </summary>
    public MacGridLengthCollection Rows => _rows;

    /// <summary>
    /// Horizontal spacing in DIPs inserted between adjacent columns (clamped to <c>&gt;= 0</c>; non-finite values clamp to <c>0</c>).
    /// </summary>
    public float ColumnSpacing
    {
        get => _columnSpacing;
        set
        {
            float clamped = (float.IsNaN(value) || float.IsInfinity(value)) ? 0f : Math.Max(0f, value);
            if (Math.Abs(_columnSpacing - clamped) < 0.001f) return;
            _columnSpacing = clamped;
            InvalidateMeasure();
            InvalidateVisual();
        }
    }

    /// <summary>
    /// Vertical spacing in DIPs inserted between adjacent rows (clamped to <c>&gt;= 0</c>; non-finite values clamp to <c>0</c>).
    /// </summary>
    public float RowSpacing
    {
        get => _rowSpacing;
        set
        {
            float clamped = (float.IsNaN(value) || float.IsInfinity(value)) ? 0f : Math.Max(0f, value);
            if (Math.Abs(_rowSpacing - clamped) < 0.001f) return;
            _rowSpacing = clamped;
            InvalidateMeasure();
            InvalidateVisual();
        }
    }

    /// <summary>
    /// Appends a column definition to <see cref="ColumnDefinitions"/>.
    /// </summary>
    /// <param name="width">The column width sizing rule.</param>
    /// <param name="minWidth">The minimum column width in DIPs (default <c>0</c>).</param>
    /// <param name="maxWidth">The maximum column width in DIPs (default <see cref="float.PositiveInfinity"/>).</param>
    /// <returns>This <see cref="MacGrid"/> instance for fluent chaining.</returns>
    public MacGrid AddColumn(MacGridLength width, float minWidth = 0f, float maxWidth = float.PositiveInfinity)
    {
        _columnDefinitions.Add(new MacColumnDefinition(width, minWidth, maxWidth));
        return this;
    }

    /// <summary>
    /// Appends an existing <see cref="MacColumnDefinition"/> to <see cref="ColumnDefinitions"/>.
    /// </summary>
    /// <param name="definition">The column definition to append.</param>
    /// <returns>This <see cref="MacGrid"/> instance for fluent chaining.</returns>
    public MacGrid AddColumn(MacColumnDefinition definition)
    {
        if (definition == null)
            throw new ArgumentNullException(nameof(definition));

        _columnDefinitions.Add(definition);
        return this;
    }

    /// <summary>
    /// Appends a row definition to <see cref="RowDefinitions"/>.
    /// </summary>
    /// <param name="height">The row height sizing rule.</param>
    /// <param name="minHeight">The minimum row height in DIPs (default <c>0</c>).</param>
    /// <param name="maxHeight">The maximum row height in DIPs (default <see cref="float.PositiveInfinity"/>).</param>
    /// <returns>This <see cref="MacGrid"/> instance for fluent chaining.</returns>
    public MacGrid AddRow(MacGridLength height, float minHeight = 0f, float maxHeight = float.PositiveInfinity)
    {
        _rowDefinitions.Add(new MacRowDefinition(height, minHeight, maxHeight));
        return this;
    }

    /// <summary>
    /// Appends an existing <see cref="MacRowDefinition"/> to <see cref="RowDefinitions"/>.
    /// </summary>
    /// <param name="definition">The row definition to append.</param>
    /// <returns>This <see cref="MacGrid"/> instance for fluent chaining.</returns>
    public MacGrid AddRow(MacRowDefinition definition)
    {
        if (definition == null)
            throw new ArgumentNullException(nameof(definition));

        _rowDefinitions.Add(definition);
        return this;
    }

    /// <summary>
    /// Removes the row definition at <paramref name="index"/> if within bounds, detaching its change subscription
    /// and invalidating layout.
    /// </summary>
    /// <param name="index">The zero-based row index to remove.</param>
    /// <returns><see langword="true"/> if the row was within bounds and removed; otherwise, <see langword="false"/>.</returns>
    public bool RemoveRow(int index)
    {
        if (index < 0 || index >= _rowDefinitions.Count)
            return false;

        _rowDefinitions.RemoveAt(index);
        return true;
    }

    /// <summary>
    /// Removes the column definition at <paramref name="index"/> if within bounds, detaching its change subscription
    /// and invalidating layout.
    /// </summary>
    /// <param name="index">The zero-based column index to remove.</param>
    /// <returns><see langword="true"/> if the column was within bounds and removed; otherwise, <see langword="false"/>.</returns>
    public bool RemoveColumn(int index)
    {
        if (index < 0 || index >= _columnDefinitions.Count)
            return false;

        _columnDefinitions.RemoveAt(index);
        return true;
    }

    /// <summary>
    /// Clears all row definitions from <see cref="RowDefinitions"/> and invalidates layout.
    /// </summary>
    public void ClearRows() => _rowDefinitions.Clear();

    /// <summary>
    /// Clears all column definitions from <see cref="ColumnDefinitions"/> and invalidates layout.
    /// </summary>
    public void ClearColumns() => _columnDefinitions.Clear();

    /// <summary>
    /// Returns the actual arranged pixel width in DIPs of the column at <paramref name="columnIndex"/>
    /// from the most recent <see cref="ArrangeOverride"/> pass, or <c>0</c> if not yet arranged or out of range.
    /// </summary>
    /// <param name="columnIndex">The zero-based column index to query.</param>
    /// <returns>The arranged column width in DIPs, or <c>0</c> if out of range or not yet arranged.</returns>
    public float GetActualColumnWidth(int columnIndex)
    {
        if (columnIndex < 0 || columnIndex >= _actualColumnWidths.Length)
            return 0f;

        return _actualColumnWidths[columnIndex];
    }

    /// <summary>
    /// Returns the actual arranged pixel height in DIPs of the row at <paramref name="rowIndex"/>
    /// from the most recent <see cref="ArrangeOverride"/> pass, or <c>0</c> if not yet arranged or out of range.
    /// </summary>
    /// <param name="rowIndex">The zero-based row index to query.</param>
    /// <returns>The arranged row height in DIPs, or <c>0</c> if out of range or not yet arranged.</returns>
    public float GetActualRowHeight(int rowIndex)
    {
        if (rowIndex < 0 || rowIndex >= _actualRowHeights.Length)
            return 0f;

        return _actualRowHeights[rowIndex];
    }

    /// <summary>
    /// Adds a child element positioned at the specified row, column, and span.
    /// </summary>
    /// <param name="child">The child element to add.</param>
    /// <param name="row">The zero-based starting row index (clamped to <c>&gt;= 0</c>).</param>
    /// <param name="col">The zero-based starting column index (clamped to <c>&gt;= 0</c>).</param>
    /// <param name="rowSpan">The number of rows spanned (clamped to <c>&gt;= 1</c>).</param>
    /// <param name="colSpan">The number of columns spanned (clamped to <c>&gt;= 1</c>).</param>
    /// <returns>This <see cref="MacGrid"/> instance for fluent chaining.</returns>
    public MacGrid Add(MacElement child, int row = 0, int col = 0, int rowSpan = 1, int colSpan = 1)
    {
        if (child == null)
            throw new ArgumentNullException(nameof(child));

        AddChild(child);
        _placements[child] = new CellPlacement(
            Math.Max(0, row),
            Math.Max(0, col),
            Math.Max(1, rowSpan),
            Math.Max(1, colSpan));
        return this;
    }

    /// <summary>
    /// Updates the row, column, and span placement of a child element and invalidates layout if changed.
    /// </summary>
    /// <param name="child">The child element whose grid placement to update.</param>
    /// <param name="row">The zero-based starting row index (clamped to <c>&gt;= 0</c>).</param>
    /// <param name="col">The zero-based starting column index (clamped to <c>&gt;= 0</c>).</param>
    /// <param name="rowSpan">The number of rows spanned (clamped to <c>&gt;= 1</c>).</param>
    /// <param name="colSpan">The number of columns spanned (clamped to <c>&gt;= 1</c>).</param>
    public void SetPosition(MacElement child, int row, int col, int rowSpan = 1, int colSpan = 1)
    {
        if (child == null)
            throw new ArgumentNullException(nameof(child));

        var next = new CellPlacement(
            Math.Max(0, row),
            Math.Max(0, col),
            Math.Max(1, rowSpan),
            Math.Max(1, colSpan));

        if (_placements.TryGetValue(child, out CellPlacement current) && current == next)
            return;

        _placements[child] = next;
        InvalidateMeasure();
        InvalidateVisual();
    }

    /// <summary>
    /// Returns the assigned row index of <paramref name="child"/> (default <c>0</c>).
    /// </summary>
    /// <param name="child">The child element to query.</param>
    /// <returns>The zero-based assigned row index, or <c>0</c> if no explicit placement was recorded.</returns>
    public int GetRow(MacElement child)
    {
        if (child == null)
            throw new ArgumentNullException(nameof(child));

        return _placements.TryGetValue(child, out CellPlacement placement) ? placement.Row : 0;
    }

    /// <summary>
    /// Returns the assigned column index of <paramref name="child"/> (default <c>0</c>).
    /// </summary>
    /// <param name="child">The child element to query.</param>
    /// <returns>The zero-based assigned column index, or <c>0</c> if no explicit placement was recorded.</returns>
    public int GetColumn(MacElement child)
    {
        if (child == null)
            throw new ArgumentNullException(nameof(child));

        return _placements.TryGetValue(child, out CellPlacement placement) ? placement.Column : 0;
    }

    /// <summary>
    /// Returns the assigned row span of <paramref name="child"/> (default <c>1</c>).
    /// </summary>
    /// <param name="child">The child element to query.</param>
    /// <returns>The assigned row span, or <c>1</c> if no explicit placement was recorded.</returns>
    public int GetRowSpan(MacElement child)
    {
        if (child == null)
            throw new ArgumentNullException(nameof(child));

        return _placements.TryGetValue(child, out CellPlacement placement) ? placement.RowSpan : 1;
    }

    /// <summary>
    /// Returns the assigned column span of <paramref name="child"/> (default <c>1</c>).
    /// </summary>
    /// <param name="child">The child element to query.</param>
    /// <returns>The assigned column span, or <c>1</c> if no explicit placement was recorded.</returns>
    public int GetColumnSpan(MacElement child)
    {
        if (child == null)
            throw new ArgumentNullException(nameof(child));

        return _placements.TryGetValue(child, out CellPlacement placement) ? placement.ColumnSpan : 1;
    }

    /// <summary>
    /// Retrieves the assigned row, column, row span, and column span of <paramref name="child"/>.
    /// </summary>
    /// <param name="child">The child element to query.</param>
    /// <param name="row">When this method returns, contains the zero-based assigned row index (or <c>0</c> if unassigned).</param>
    /// <param name="column">When this method returns, contains the zero-based assigned column index (or <c>0</c> if unassigned).</param>
    /// <param name="rowSpan">When this method returns, contains the assigned row span (or <c>1</c> if unassigned).</param>
    /// <param name="columnSpan">When this method returns, contains the assigned column span (or <c>1</c> if unassigned).</param>
    /// <returns><see langword="true"/> if an explicit placement entry exists for <paramref name="child"/>; otherwise, <see langword="false"/>.</returns>
    public bool TryGetCellPlacement(
        MacElement child,
        out int row,
        out int column,
        out int rowSpan,
        out int columnSpan)
    {
        if (child == null)
            throw new ArgumentNullException(nameof(child));

        if (_placements.TryGetValue(child, out CellPlacement placement))
        {
            row = placement.Row;
            column = placement.Column;
            rowSpan = placement.RowSpan;
            columnSpan = placement.ColumnSpan;
            return true;
        }

        row = 0;
        column = 0;
        rowSpan = 1;
        columnSpan = 1;
        return false;
    }

    /// <inheritdoc />
    protected override void OnChildRemoved(MacElement child)
    {
        if (child != null)
            _placements.Remove(child);
    }

    /// <inheritdoc />
    protected override void OnChildrenCleared()
    {
        _placements.Clear();
    }

    private void OnTrackDefinitionsChanged()
    {
        InvalidateMeasure();
        InvalidateVisual();
    }

    /// <summary>
    /// Resolves Pixel, Auto, and proportional Star row and column tracks and measures all visible child elements.
    /// </summary>
    /// <param name="availableSize">The available size allocated by the parent layout container.</param>
    /// <returns>The total desired size of this grid including padding and inter-track spacing.</returns>
    protected override MacSize MeasureOverride(MacSize availableSize)
    {
        MacSize inner = availableSize.Deflate(Padding);
        int colCount = Math.Max(1, _columnDefinitions.Count);
        int rowCount = Math.Max(1, _rowDefinitions.Count);

        ResolvedTrack[] colDefs = ResolveDefinitions(_columnDefinitions, colCount);
        ResolvedTrack[] rowDefs = ResolveDefinitions(_rowDefinitions, rowCount);

        float[] colSizes = new float[colCount];
        float[] rowSizes = new float[rowCount];

        InitializeTrackSizes(colDefs, colSizes);
        InitializeTrackSizes(rowDefs, rowSizes);

        // Pass 1: Measure children to determine Auto and unconstrained Star column widths
        for (int i = 0; i < Children.Count; i++)
        {
            MacElement child = Children[i];
            if (!child.IsVisible) continue;

            CellPlacement cell = GetClampedPlacement(child, rowCount, colCount);
            bool hasStarCol = SpansUnitType(colDefs, cell.Column, cell.ColumnSpan, MacGridUnitType.Star);
            bool hasStarRow = SpansUnitType(rowDefs, cell.Row, cell.RowSpan, MacGridUnitType.Star);

            float availW = hasStarCol ? inner.Width : ComputeFixedOrAutoConstraint(colDefs, colSizes, cell.Column, cell.ColumnSpan, ColumnSpacing);
            float availH = hasStarRow ? inner.Height : ComputeFixedOrAutoConstraint(rowDefs, rowSizes, cell.Row, cell.RowSpan, RowSpacing);

            child.Measure(new MacSize(availW, availH));
        }

        // Resolve Auto columns (single-span and multi-span non-Star) and distribute Star columns
        ApplyAutoTrackSizing(colDefs, colSizes, ColumnSpacing, isColumn: true, rowCount, colCount);
        DistributeStarTracks(colDefs, colSizes, inner.Width, ColumnSpacing, isColumn: true, rowCount, colCount);

        // Pass 2: Re-measure Auto-row children (and unconstrained Star-row children) at resolved column widths
        // so wrapping content settles before Auto row sizing and Star row distribution
        bool unconstrainedHeight = float.IsInfinity(inner.Height) || float.IsNaN(inner.Height);
        for (int i = 0; i < Children.Count; i++)
        {
            MacElement child = Children[i];
            if (!child.IsVisible) continue;

            CellPlacement cell = GetClampedPlacement(child, rowCount, colCount);
            bool hasStarRow = SpansUnitType(rowDefs, cell.Row, cell.RowSpan, MacGridUnitType.Star);
            bool hasAutoRow = SpansUnitType(rowDefs, cell.Row, cell.RowSpan, MacGridUnitType.Auto);

            if ((!hasStarRow && hasAutoRow) || (hasStarRow && unconstrainedHeight))
            {
                float cellW = SumSpan(colSizes, cell.Column, cell.ColumnSpan, ColumnSpacing);
                float availH = hasStarRow
                    ? float.PositiveInfinity
                    : ComputeFixedOrAutoConstraint(rowDefs, rowSizes, cell.Row, cell.RowSpan, RowSpacing);
                child.Measure(new MacSize(cellW, availH));
            }
        }

        // Resolve Auto rows (single-span and multi-span non-Star) and distribute Star rows with final Auto heights
        ApplyAutoTrackSizing(rowDefs, rowSizes, RowSpacing, isColumn: false, rowCount, colCount);
        DistributeStarTracks(rowDefs, rowSizes, inner.Height, RowSpacing, isColumn: false, rowCount, colCount);

        // Pass 3: Re-measure Pixel-only and Star-spanning row children with final track dimensions
        for (int i = 0; i < Children.Count; i++)
        {
            MacElement child = Children[i];
            if (!child.IsVisible) continue;

            CellPlacement cell = GetClampedPlacement(child, rowCount, colCount);
            bool hasStarRow = SpansUnitType(rowDefs, cell.Row, cell.RowSpan, MacGridUnitType.Star);
            bool hasAutoRow = SpansUnitType(rowDefs, cell.Row, cell.RowSpan, MacGridUnitType.Auto);

            if (!hasStarRow && hasAutoRow)
                continue;

            float cellW = SumSpan(colSizes, cell.Column, cell.ColumnSpan, ColumnSpacing);
            float cellH = SumSpan(rowSizes, cell.Row, cell.RowSpan, RowSpacing);
            child.Measure(new MacSize(cellW, cellH));
        }

        float totalW = SumAll(colSizes, ColumnSpacing) + Padding.Horizontal;
        float totalH = SumAll(rowSizes, RowSpacing) + Padding.Vertical;
        return new MacSize(totalW, totalH);
    }

    /// <summary>
    /// Computes final track sizes, updates actual lengths on track definitions, and arranges each visible child into its spanned cell bounds.
    /// </summary>
    /// <param name="bounds">The final bounds allocated to this grid in DIPs.</param>
    protected override void ArrangeOverride(MacRect bounds)
    {
        MacRect inner = bounds.Deflate(Padding);
        int colCount = Math.Max(1, _columnDefinitions.Count);
        int rowCount = Math.Max(1, _rowDefinitions.Count);

        ResolvedTrack[] colDefs = ResolveDefinitions(_columnDefinitions, colCount);
        ResolvedTrack[] rowDefs = ResolveDefinitions(_rowDefinitions, rowCount);

        float[] colSizes = new float[colCount];
        float[] rowSizes = new float[rowCount];

        InitializeTrackSizes(colDefs, colSizes);
        InitializeTrackSizes(rowDefs, rowSizes);

        ApplyAutoTrackSizing(colDefs, colSizes, ColumnSpacing, isColumn: true, rowCount, colCount);
        ApplyAutoTrackSizing(rowDefs, rowSizes, RowSpacing, isColumn: false, rowCount, colCount);

        DistributeStarTracks(colDefs, colSizes, inner.Width, ColumnSpacing, isColumn: true, rowCount, colCount);
        DistributeStarTracks(rowDefs, rowSizes, inner.Height, RowSpacing, isColumn: false, rowCount, colCount);

        // Record actual arranged track sizes for GetActualColumnWidth / GetActualRowHeight and track definitions
        _actualColumnWidths = colSizes;
        _actualRowHeights = rowSizes;
        for (int c = 0; c < _columnDefinitions.Count; c++)
            _columnDefinitions[c].SetActualLength(c < colSizes.Length ? colSizes[c] : 0f);
        for (int r = 0; r < _rowDefinitions.Count; r++)
            _rowDefinitions[r].SetActualLength(r < rowSizes.Length ? rowSizes[r] : 0f);

        // Compute prefix offsets
        float[] colOffsets = BuildOffsets(colSizes, inner.X, ColumnSpacing);
        float[] rowOffsets = BuildOffsets(rowSizes, inner.Y, RowSpacing);

        for (int i = 0; i < Children.Count; i++)
        {
            MacElement child = Children[i];
            if (!child.IsVisible) continue;

            CellPlacement cell = GetClampedPlacement(child, rowCount, colCount);
            float x = colOffsets[cell.Column];
            float y = rowOffsets[cell.Row];
            float w = SumSpan(colSizes, cell.Column, cell.ColumnSpan, ColumnSpacing);
            float h = SumSpan(rowSizes, cell.Row, cell.RowSpan, RowSpacing);

            child.Arrange(new MacRect(x, y, w, h));
        }
    }

    private static void InitializeTrackSizes(ResolvedTrack[] defs, float[] sizes)
    {
        for (int i = 0; i < defs.Length; i++)
        {
            if (defs[i].IsPixel)
                sizes[i] = defs[i].Clamp(defs[i].Value);
            else if (defs[i].IsAuto)
                sizes[i] = defs[i].MinLength;
        }
    }

    private void ApplyAutoTrackSizing(
        ResolvedTrack[] defs,
        float[] sizes,
        float spacing,
        bool isColumn,
        int rowCount,
        int colCount)
    {
        int maxSpan = 1;

        // First apply single-span Auto contributions so multi-span excess calculations are minimal and exact
        for (int i = 0; i < Children.Count; i++)
        {
            MacElement child = Children[i];
            if (!child.IsVisible) continue;

            CellPlacement cell = GetClampedPlacement(child, rowCount, colCount);
            int idx = isColumn ? cell.Column : cell.Row;
            int span = isColumn ? cell.ColumnSpan : cell.RowSpan;

            if (span == 1)
            {
                if (defs[idx].IsAuto)
                {
                    float desired = defs[idx].Clamp(isColumn ? child.DesiredSize.Width : child.DesiredSize.Height);
                    if (desired > sizes[idx])
                        sizes[idx] = desired;
                }
            }
            else if (span > maxSpan)
            {
                maxSpan = span;
            }
        }

        if (maxSpan <= 1)
            return;

        // Distribute excess desired size across spanned Auto tracks (when no Star track is spanned) in ascending span order
        for (int targetSpan = 2; targetSpan <= maxSpan; targetSpan++)
        {
            for (int i = 0; i < Children.Count; i++)
            {
                MacElement child = Children[i];
                if (!child.IsVisible) continue;

                CellPlacement cell = GetClampedPlacement(child, rowCount, colCount);
                int idx = isColumn ? cell.Column : cell.Row;
                int span = isColumn ? cell.ColumnSpan : cell.RowSpan;
                if (span != targetSpan)
                    continue;

                int autoCount = 0;
                bool hasStar = false;
                for (int t = idx; t < idx + span; t++)
                {
                    if (defs[t].IsStar)
                    {
                        hasStar = true;
                        break;
                    }

                    if (defs[t].IsAuto)
                        autoCount++;
                }

                if (hasStar || autoCount == 0)
                    continue;

                float desired = isColumn ? child.DesiredSize.Width : child.DesiredSize.Height;
                float currentSpanSize = SumSpan(sizes, idx, span, spacing);
                float excess = desired - currentSpanSize;
                while (excess > 0.0001f)
                {
                    int growable = 0;
                    for (int t = idx; t < idx + span; t++)
                    {
                        if (defs[t].IsAuto && sizes[t] < defs[t].EffectiveMaxLength)
                            growable++;
                    }

                    if (growable == 0)
                        break;

                    float share = excess / growable;
                    bool cappedAny = false;
                    float distributed = 0f;

                    for (int t = idx; t < idx + span; t++)
                    {
                        if (!defs[t].IsAuto)
                            continue;

                        float max = defs[t].EffectiveMaxLength;
                        if (sizes[t] >= max)
                            continue;

                        if (!float.IsPositiveInfinity(max) && sizes[t] + share >= max)
                        {
                            distributed += max - sizes[t];
                            sizes[t] = max;
                            cappedAny = true;
                        }
                        else
                        {
                            sizes[t] += share;
                            distributed += share;
                        }
                    }

                    if (!cappedAny || distributed <= 0.0001f)
                        break;

                    excess -= distributed;
                }
            }
        }
    }

    private void DistributeStarTracks(
        ResolvedTrack[] defs,
        float[] sizes,
        float availableLength,
        float spacing,
        bool isColumn,
        int rowCount,
        int colCount)
    {
        float totalStars = 0f;
        float usedFixed = Math.Max(0, defs.Length - 1) * spacing;

        for (int i = 0; i < defs.Length; i++)
        {
            if (defs[i].IsStar)
                totalStars += defs[i].Value;
            else
                usedFixed += sizes[i];
        }

        if (totalStars <= 0f)
            return;

        if (!float.IsInfinity(availableLength) && !float.IsNaN(availableLength))
        {
            float remaining = Math.Max(0f, availableLength - usedFixed);
            bool[] locked = new bool[defs.Length];

            while (true)
            {
                float activeStars = 0f;
                for (int i = 0; i < defs.Length; i++)
                {
                    if (defs[i].IsStar && !locked[i])
                        activeStars += defs[i].Value;
                }

                if (activeStars <= 0f)
                    break;

                float minViolationSum = 0f;
                float maxViolationSum = 0f;
                bool anyMinViolation = false;
                bool anyMaxViolation = false;

                for (int i = 0; i < defs.Length; i++)
                {
                    if (!defs[i].IsStar || locked[i])
                        continue;

                    float raw = remaining * (defs[i].Value / activeStars);
                    float min = defs[i].MinLength;
                    float max = defs[i].EffectiveMaxLength;

                    if (raw < min)
                    {
                        anyMinViolation = true;
                        minViolationSum += min - raw;
                    }
                    else if (raw > max)
                    {
                        anyMaxViolation = true;
                        maxViolationSum += raw - max;
                    }
                }

                if (!anyMinViolation && !anyMaxViolation)
                {
                    for (int i = 0; i < defs.Length; i++)
                    {
                        if (defs[i].IsStar && !locked[i])
                            sizes[i] = remaining * (defs[i].Value / activeStars);
                    }
                    break;
                }

                bool lockMins = anyMinViolation && (!anyMaxViolation || minViolationSum >= maxViolationSum);
                float snapshotRemaining = remaining;
                float lockedConsumed = 0f;
                bool lockedAny = false;

                for (int i = 0; i < defs.Length; i++)
                {
                    if (!defs[i].IsStar || locked[i])
                        continue;

                    float raw = snapshotRemaining * (defs[i].Value / activeStars);
                    if (lockMins)
                    {
                        float min = defs[i].MinLength;
                        if (raw < min)
                        {
                            sizes[i] = min;
                            locked[i] = true;
                            lockedConsumed += min;
                            lockedAny = true;
                        }
                    }
                    else
                    {
                        float max = defs[i].EffectiveMaxLength;
                        if (raw > max)
                        {
                            sizes[i] = max;
                            locked[i] = true;
                            lockedConsumed += max;
                            lockedAny = true;
                        }
                    }
                }

                if (!lockedAny)
                {
                    for (int i = 0; i < defs.Length; i++)
                    {
                        if (defs[i].IsStar && !locked[i])
                            sizes[i] = defs[i].Clamp(snapshotRemaining * (defs[i].Value / activeStars));
                    }
                    break;
                }

                remaining = Math.Max(0f, remaining - lockedConsumed);
            }

            return;
        }

        // Unconstrained measure: derive unit star size from single-span and multi-span children covering Star tracks
        float maxPerStarUnit = 0f;
        for (int i = 0; i < Children.Count; i++)
        {
            MacElement child = Children[i];
            if (!child.IsVisible) continue;

            CellPlacement cell = GetClampedPlacement(child, rowCount, colCount);
            int idx = isColumn ? cell.Column : cell.Row;
            int span = isColumn ? cell.ColumnSpan : cell.RowSpan;

            float spannedStars = 0f;
            float spannedNonStar = Math.Max(0, span - 1) * spacing;
            for (int t = idx; t < idx + span; t++)
            {
                if (defs[t].IsStar)
                    spannedStars += defs[t].Value;
                else
                    spannedNonStar += sizes[t];
            }

            if (spannedStars <= 0f)
                continue;

            float desired = isColumn ? child.DesiredSize.Width : child.DesiredSize.Height;
            float neededForStars = Math.Max(0f, desired - spannedNonStar);
            float unit = neededForStars / spannedStars;
            if (unit > maxPerStarUnit)
                maxPerStarUnit = unit;
        }

        for (int i = 0; i < defs.Length; i++)
        {
            if (defs[i].IsStar)
                sizes[i] = defs[i].Clamp(maxPerStarUnit * defs[i].Value);
        }
    }

    private CellPlacement GetClampedPlacement(MacElement child, int rowCount, int colCount)
    {
        if (!_placements.TryGetValue(child, out CellPlacement raw))
            raw = new CellPlacement(0, 0, 1, 1);

        int row = MathHelper.Clamp(raw.Row, 0, rowCount - 1);
        int col = MathHelper.Clamp(raw.Column, 0, colCount - 1);
        int rowSpan = MathHelper.Clamp(raw.RowSpan, 1, rowCount - row);
        int colSpan = MathHelper.Clamp(raw.ColumnSpan, 1, colCount - col);
        return new CellPlacement(row, col, rowSpan, colSpan);
    }

    private static ResolvedTrack[] ResolveDefinitions<T>(MacGridDefinitionCollection<T> list, int count)
        where T : MacGridTrackDefinition
    {
        var arr = new ResolvedTrack[count];
        for (int i = 0; i < count; i++)
        {
            if (i < list.Count)
            {
                T def = list[i];
                arr[i] = new ResolvedTrack(def.Length, def.MinLength, def.MaxLength);
            }
            else
            {
                arr[i] = new ResolvedTrack(MacGridLength.Star(1f), 0f, float.PositiveInfinity);
            }
        }

        return arr;
    }

    private static bool SpansUnitType(ResolvedTrack[] defs, int start, int span, MacGridUnitType unit)
    {
        for (int i = start; i < start + span; i++)
            if (defs[i].Length.UnitType == unit) return true;
        return false;
    }

    private static float ComputeFixedOrAutoConstraint(ResolvedTrack[] defs, float[] sizes, int start, int span, float spacing)
    {
        float sum = Math.Max(0, span - 1) * spacing;
        for (int i = start; i < start + span; i++)
        {
            if (defs[i].IsAuto)
            {
                float max = defs[i].EffectiveMaxLength;
                if (float.IsPositiveInfinity(max))
                    return float.PositiveInfinity;
                sum += max;
            }
            else
            {
                sum += sizes[i];
            }
        }
        return sum;
    }

    private static float SumSpan(float[] sizes, int start, int span, float spacing)
    {
        float sum = Math.Max(0, span - 1) * spacing;
        for (int i = start; i < start + span; i++)
            sum += sizes[i];
        return sum;
    }

    private static float SumAll(float[] sizes, float spacing)
    {
        if (sizes.Length == 0) return 0f;
        float sum = (sizes.Length - 1) * spacing;
        for (int i = 0; i < sizes.Length; i++)
            sum += sizes[i];
        return sum;
    }

    private static float[] BuildOffsets(float[] sizes, float origin, float spacing)
    {
        var offsets = new float[sizes.Length];
        float cursor = origin;
        for (int i = 0; i < sizes.Length; i++)
        {
            offsets[i] = cursor;
            cursor += sizes[i] + spacing;
        }
        return offsets;
    }
}
