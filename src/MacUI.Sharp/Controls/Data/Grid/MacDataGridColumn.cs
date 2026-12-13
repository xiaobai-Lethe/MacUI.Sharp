using System.Collections.ObjectModel;
using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Compatibility;
using MacUI.Sharp.Primitives;
using MacUI.Sharp.Theme;

namespace MacUI.Sharp.Controls;

/// <summary>
/// Sort direction state for a <see cref="MacDataGrid"/> column.
/// </summary>
public enum MacSortDirection
{
    None = 0,
    Ascending = 1,
    Descending = 2
}

/// <summary>
/// Declarative column definition for <see cref="MacDataGrid"/> and <see cref="MacTableView"/>,
/// supporting custom value projection, inline editing, resizing constraints, summary aggregation,
/// and custom macOS cell rendering.
/// </summary>
public sealed class MacDataGridColumn
{
    private string _key = string.Empty;
    private string _header = string.Empty;
    private float _width = 140f;
    private float _minWidth = 48f;
    private float _maxWidth = 800f;
    private bool _isSortable = true;
    private bool _isEditable;
    private bool _isResizable = true;
    private MacTextAlignment _alignment = MacTextAlignment.Start;

    internal event Action? Changed;

    /// <summary>
    /// Initializes an empty column definition suitable for object-initializer syntax.
    /// </summary>
    public MacDataGridColumn()
    {
    }

    /// <summary>
    /// Initializes a column definition with the specified <paramref name="key"/>, <paramref name="header"/>,
    /// <paramref name="width"/>, and <paramref name="alignment"/>.
    /// </summary>
    public MacDataGridColumn(
        string key,
        string header,
        float width = 140f,
        MacTextAlignment alignment = MacTextAlignment.Start)
    {
        _key = key ?? string.Empty;
        _header = header ?? string.Empty;
        _width = SanitizeDimension(width, 140f);
        _alignment = alignment;
    }

    /// <summary>
    /// Unique identifier matching a <see cref="MacDataGridRow"/> cell key or POCO property name.
    /// </summary>
    public string Key
    {
        get => _key;
        set
        {
            string next = value ?? string.Empty;
            if (string.Equals(_key, next, StringComparison.Ordinal))
                return;
            _key = next;
            Changed?.Invoke();
        }
    }

    /// <summary>
    /// Header title rendered inside the sticky frosted column header bar.
    /// </summary>
    public string Header
    {
        get => _header;
        set
        {
            string next = value ?? string.Empty;
            if (string.Equals(_header, next, StringComparison.Ordinal))
                return;
            _header = next;
            Changed?.Invoke();
        }
    }

    /// <summary>
    /// Desired width of the column in DIP (default <c>140</c>).
    /// </summary>
    public float Width
    {
        get => _width;
        set
        {
            float sanitized = SanitizeDimension(value, _width);
            if (MathHelper.Approximately(_width, sanitized))
                return;
            _width = sanitized;
            Changed?.Invoke();
        }
    }

    /// <summary>
    /// Minimum column width enforced during layout and interactive resize dragging (default <c>48</c>).
    /// </summary>
    public float MinWidth
    {
        get => _minWidth;
        set
        {
            float sanitized = SanitizeDimension(value, 48f);
            if (MathHelper.Approximately(_minWidth, sanitized))
                return;
            _minWidth = sanitized;
            Changed?.Invoke();
        }
    }

    /// <summary>
    /// Maximum column width enforced during layout and interactive resize dragging (default <c>800</c>).
    /// </summary>
    public float MaxWidth
    {
        get => _maxWidth;
        set
        {
            float sanitized = SanitizeDimension(value, 800f);
            if (MathHelper.Approximately(_maxWidth, sanitized))
                return;
            _maxWidth = sanitized;
            Changed?.Invoke();
        }
    }

    /// <summary>
    /// Enables clicking the header cell to cycle sort order (default <see langword="true"/>).
    /// </summary>
    public bool IsSortable
    {
        get => _isSortable;
        set
        {
            if (_isSortable == value)
                return;
            _isSortable = value;
            Changed?.Invoke();
        }
    }

    /// <summary>
    /// Enables double-click or keyboard inline editing for cells in this column (default <see langword="false"/>).
    /// </summary>
    public bool IsEditable
    {
        get => _isEditable;
        set
        {
            if (_isEditable == value)
                return;
            _isEditable = value;
            Changed?.Invoke();
        }
    }

    /// <summary>
    /// Enables interactive horizontal drag resizing via the column header divider handle (default <see langword="true"/>).
    /// </summary>
    public bool IsResizable
    {
        get => _isResizable;
        set
        {
            if (_isResizable == value)
                return;
            _isResizable = value;
            Changed?.Invoke();
        }
    }

    /// <summary>
    /// Horizontal text alignment for header, cell, and summary values (default <see cref="MacTextAlignment.Start"/>).
    /// </summary>
    public MacTextAlignment Alignment
    {
        get => _alignment;
        set
        {
            if (_alignment == value)
                return;
            _alignment = value;
            Changed?.Invoke();
        }
    }

    /// <summary>
    /// Optional projection extracting a formatted display string from any row or POCO item.
    /// </summary>
    public Func<object, string?>? ValueSelector { get; set; }

    /// <summary>
    /// Optional writer invoked when an inline cell edit is committed for a row or POCO item.
    /// </summary>
    public Action<object, string>? ValueSetter { get; set; }

    /// <summary>
    /// Optional aggregator computing a pinned summary footer label over the active <see cref="MacDataGrid.ViewItems"/>.
    /// </summary>
    public Func<IReadOnlyList<object>, string>? SummarySelector { get; set; }

    /// <summary>
    /// Optional custom cell draw delegate receiving <c>(canvas, cellBounds, item, isSelected, theme)</c>.
    /// </summary>
    public Action<IMacCanvas, MacRect, object, bool, MacTheme>? CustomCellRenderer { get; set; }

    internal float ResolveWidth() => ClampWidth(_width);

    internal float ClampWidth(float candidate)
    {
        float min = Math.Max(1f, _minWidth);
        float max = Math.Max(min, _maxWidth);
        float safe = float.IsNaN(candidate) || float.IsInfinity(candidate) ? min : candidate;
        return MathHelper.Clamp(safe, min, max);
    }

    private static float SanitizeDimension(float value, float fallback)
    {
        if (float.IsNaN(value) || float.IsInfinity(value))
            return fallback;
        return Math.Max(1f, value);
    }
}

/// <summary>
/// Flexible dictionary-backed row model for <see cref="MacDataGrid"/> and <see cref="MacTableView"/>,
/// supporting arbitrary cell payloads, optional <see cref="Tag"/> metadata, and fast text formatting.
/// </summary>
public sealed class MacDataGridRow
{
    private readonly Dictionary<string, object?> _cells;
    private readonly ReadOnlyDictionary<string, object?> _readOnlyCells;

    /// <summary>
    /// Initializes an empty row.
    /// </summary>
    public MacDataGridRow()
    {
        _cells = new Dictionary<string, object?>(StringComparer.Ordinal);
        _readOnlyCells = new ReadOnlyDictionary<string, object?>(_cells);
    }

    /// <summary>
    /// Initializes a row populated from an existing dictionary of cell values.
    /// </summary>
    public MacDataGridRow(IDictionary<string, object?> cells, object? tag = null)
    {
        if (cells == null)
            throw new ArgumentNullException(nameof(cells));

        _cells = new Dictionary<string, object?>(cells.Count, StringComparer.Ordinal);
        foreach (KeyValuePair<string, object?> pair in cells)
        {
            if (pair.Key != null)
                _cells[pair.Key] = pair.Value;
        }

        _readOnlyCells = new ReadOnlyDictionary<string, object?>(_cells);
        Tag = tag;
    }

    /// <summary>
    /// Initializes a row populated from key/value cell pairs.
    /// </summary>
    public MacDataGridRow(IEnumerable<KeyValuePair<string, object?>> cells, object? tag = null)
    {
        if (cells == null)
            throw new ArgumentNullException(nameof(cells));

        _cells = new Dictionary<string, object?>(StringComparer.Ordinal);
        foreach (KeyValuePair<string, object?> pair in cells)
        {
            if (pair.Key != null)
                _cells[pair.Key] = pair.Value;
        }

        _readOnlyCells = new ReadOnlyDictionary<string, object?>(_cells);
        Tag = tag;
    }

    /// <summary>
    /// Initializes a row from aligned column key and value arrays.
    /// </summary>
    public MacDataGridRow(IReadOnlyList<string> keys, IReadOnlyList<object?> values, object? tag = null)
    {
        if (keys == null)
            throw new ArgumentNullException(nameof(keys));
        if (values == null)
            throw new ArgumentNullException(nameof(values));

        int count = Math.Min(keys.Count, values.Count);
        _cells = new Dictionary<string, object?>(count, StringComparer.Ordinal);
        for (int i = 0; i < count; i++)
        {
            string key = keys[i];
            if (!string.IsNullOrEmpty(key))
                _cells[key] = values[i];
        }

        _readOnlyCells = new ReadOnlyDictionary<string, object?>(_cells);
        Tag = tag;
    }

    /// <summary>
    /// Initializes a row from inline <c>(Key, Value)</c> tuple cells.
    /// </summary>
    public MacDataGridRow(params (string Key, object? Value)[] cells)
        : this(tag: null, cells: cells)
    {
    }

    /// <summary>
    /// Initializes a row with <paramref name="tag"/> metadata and inline <c>(Key, Value)</c> tuple cells.
    /// </summary>
    public MacDataGridRow(object? tag, params (string Key, object? Value)[] cells)
    {
        int capacity = cells != null ? cells.Length : 0;
        _cells = new Dictionary<string, object?>(capacity, StringComparer.Ordinal);
        if (cells != null)
        {
            for (int i = 0; i < cells.Length; i++)
            {
                string key = cells[i].Key;
                if (!string.IsNullOrEmpty(key))
                    _cells[key] = cells[i].Value;
            }
        }

        _readOnlyCells = new ReadOnlyDictionary<string, object?>(_cells);
        Tag = tag;
    }

    /// <summary>
    /// Optional user-defined object associated with this row.
    /// </summary>
    public object? Tag { get; set; }

    /// <summary>
    /// Read-only view of all key-value cells stored on this row.
    /// </summary>
    public IReadOnlyDictionary<string, object?> Cells => _readOnlyCells;

    /// <summary>
    /// Gets or sets the cell payload for <paramref name="key"/>.
    /// Returns <see langword="null"/> when <paramref name="key"/> is missing.
    /// </summary>
    public object? this[string key]
    {
        get
        {
            if (string.IsNullOrEmpty(key))
                return null;
            return _cells.TryGetValue(key, out object? value) ? value : null;
        }
        set
        {
            if (key == null)
                throw new ArgumentNullException(nameof(key));
            _cells[key] = value;
        }
    }

    /// <summary>
    /// Returns <see langword="true"/> if this row contains a cell entry for <paramref name="key"/>.
    /// </summary>
    public bool ContainsKey(string key) => !string.IsNullOrEmpty(key) && _cells.ContainsKey(key);

    /// <summary>
    /// Attempts to retrieve the raw cell payload associated with <paramref name="key"/>.
    /// </summary>
    public bool TryGetValue(string key, out object? value)
    {
        if (string.IsNullOrEmpty(key))
        {
            value = null;
            return false;
        }

        return _cells.TryGetValue(key, out value);
    }

    /// <summary>
    /// Fluent helper assigning <paramref name="value"/> to <paramref name="key"/> and returning this row.
    /// </summary>
    public MacDataGridRow Set(string key, object? value)
    {
        this[key] = value;
        return this;
    }

    /// <summary>
    /// Returns the display text for <paramref name="key"/>, or <see cref="string.Empty"/> when absent or null.
    /// </summary>
    public string GetText(string key)
    {
        if (string.IsNullOrEmpty(key) || !_cells.TryGetValue(key, out object? value) || value == null)
            return string.Empty;

        return value is string text ? text : value.ToString() ?? string.Empty;
    }
}
