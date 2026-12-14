using System.Globalization;
using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Compatibility;
using MacUI.Sharp.Core;
using MacUI.Sharp.Localization;
using MacUI.Sharp.Primitives;
using MacUI.Sharp.Theme;

namespace MacUI.Sharp.Controls;

/// <summary>
/// Editor presentation kind for a single <see cref="MacPropertyItem"/> row inside <see cref="MacPropertyGrid"/>.
/// </summary>
public enum MacPropertyKind
{
    Text = 0,
    Number = 1,
    Toggle = 2,
    Choice = 3,
    Color = 4,
    Slider = 5,
    ReadOnly = 6
}

/// <summary>
/// Descriptor and mutable value model for an inspectable attribute displayed in <see cref="MacPropertyGrid"/>.
/// </summary>
public sealed class MacPropertyItem
{
    public MacPropertyItem()
    {
    }

    public MacPropertyItem(
        string key,
        string displayName,
        string category,
        MacPropertyKind kind,
        object? value = null,
        string description = "",
        IReadOnlyList<string>? choices = null,
        float minValue = 0f,
        float maxValue = 100f,
        float step = 1f,
        bool isReadOnly = false,
        string? unit = null)
    {
        Key = key ?? string.Empty;
        DisplayName = displayName ?? string.Empty;
        Category = category ?? string.Empty;
        Description = description ?? string.Empty;
        Kind = kind;
        Value = value;
        Choices = choices;
        MinValue = minValue;
        MaxValue = maxValue;
        Step = step;
        IsReadOnly = isReadOnly;
        Unit = unit;
    }

    public string Key { get; set; } = string.Empty;
    public string DisplayName { get; set; } = string.Empty;
    public string Category { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public MacPropertyKind Kind { get; set; } = MacPropertyKind.Text;
    public object? Value { get; set; }
    public IReadOnlyList<string>? Choices { get; set; }
    public float MinValue { get; set; } = 0f;
    public float MaxValue { get; set; } = 100f;
    public float Step { get; set; } = 1f;
    public bool IsReadOnly { get; set; }
    public string? Unit { get; set; }
}

/// <summary>
/// Authentic Apple Xcode Inspector-style property grid featuring an optional top filter search bar,
/// collapsible category sections with disclosure chevrons, two-column in-row editors
/// (Toggle, Slider, Number stepper, Choice pill, Color swatch well, inline Text input, ReadOnly readout),
/// overlay scrolling, keyboard navigation, and an optional bottom description inspector footer.
/// </summary>
public class MacPropertyGrid : MacElement
{
    private const float SearchBarHeight = 40f;
    private const float FooterHeight = 58f;
    private const float CategoryHeaderHeight = 26f;
    private const float PropertyRowHeight = 32f;
    private const float ScrollWheelStep = 38f;
    private const float ScrollBarWidth = 10f;
    private const float StepperButtonWidth = 20f;
    private const float SliderReadoutWidth = 48f;
    private const float ToggleWidth = 34f;
    private const float ToggleHeight = 19f;

    private static readonly MacColor[] DefaultApplePalette =
    {
        MacColor.FromHex("#007AFF"), // Blue
        MacColor.FromHex("#AF52DE"), // Purple
        MacColor.FromHex("#FF2D55"), // Pink
        MacColor.FromHex("#FF3B30"), // Red
        MacColor.FromHex("#FF9500"), // Orange
        MacColor.FromHex("#FFCC00"), // Yellow
        MacColor.FromHex("#34C759"), // Green
        MacColor.FromHex("#5AC8FA"), // Teal
        MacColor.FromHex("#5856D6"), // Indigo
        MacColor.FromHex("#8E8E93")  // Graphite
    };

    private readonly List<MacPropertyItem> _items = new();
    private readonly HashSet<string> _collapsedCategories = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<DisplayRow> _rows = new();

    private readonly MacSearchField _searchField;
    private readonly MacScrollBar _scrollBar;

    private bool _showSearchBox = true;
    private bool _showDescriptionFooter = true;
    private float _labelColumnRatio = 0.42f;
    private string _searchQuery = string.Empty;
    private string? _searchPlaceholder;
    private MacPropertyItem? _selectedProperty;
    private IReadOnlyList<MacColor> _colorPalette = DefaultApplePalette;

    private float _scrollOffsetY;
    private float _contentExtentHeight;
    private bool _syncingScrollBar;
    private bool _syncingSearchText;
    private bool _rowsDirty = true;
    private bool _suppressChildLayoutInvalidation;

    private MacRect _searchBarRect = MacRect.Empty;
    private MacRect _listViewportRect = MacRect.Empty;
    private MacRect _footerRect = MacRect.Empty;

    // Interactive state
    private int _hoveredRowIndex = -1;
    private MacPropertyItem? _draggingSliderItem;
    private MacRect _draggingSliderTrackRect = MacRect.Empty;
    private MacPropertyItem? _editingTextItem;
    private int _inlineCaretIndex;
    private double _caretTimer;
    private bool _caretVisible = true;

    public event Action<MacPropertyItem, object?>? PropertyValueChanged;
    public event Action<MacPropertyItem?>? SelectedPropertyChanged;
    public event Action<MacPropertyItem, MacColor>? ColorEditRequested;

    public MacPropertyGrid()
    {
        IsFocusable = true;
        ClipToBounds = true;

        _searchField = new MacSearchField(ResolveSearchPlaceholder())
        {
            Size = ControlSize.Small
        };
        _searchField.TextChanged += OnSearchFieldTextChanged;
        AddChild(_searchField);

        _scrollBar = new MacScrollBar
        {
            AutoHide = true,
            IsHitTestVisible = false
        };
        _scrollBar.OffsetChanged += OnScrollBarOffsetChanged;
        AddChild(_scrollBar);
    }

    public IReadOnlyList<MacPropertyItem> Items => _items;

    public bool ShowSearchBox
    {
        get => _showSearchBox;
        set
        {
            if (_showSearchBox == value)
                return;
            _showSearchBox = value;
            _searchField.IsVisible = value;
            InvalidateMeasure();
            InvalidateVisual();
        }
    }

    public bool ShowDescriptionFooter
    {
        get => _showDescriptionFooter;
        set
        {
            if (_showDescriptionFooter == value)
                return;
            _showDescriptionFooter = value;
            InvalidateMeasure();
            InvalidateVisual();
        }
    }

    public float LabelColumnRatio
    {
        get => _labelColumnRatio;
        set
        {
            float clamped = MathHelper.Clamp(value, 0.25f, 0.65f);
            if (MathHelper.Approximately(_labelColumnRatio, clamped))
                return;
            _labelColumnRatio = clamped;
            InvalidateVisual();
        }
    }

    public string SearchQuery
    {
        get => _searchQuery;
        set
        {
            string next = value ?? string.Empty;
            if (string.Equals(_searchQuery, next, StringComparison.Ordinal))
                return;

            _searchQuery = next;
            if (!_syncingSearchText)
            {
                _syncingSearchText = true;
                try
                {
                    _searchField.Text = _searchQuery;
                }
                finally
                {
                    _syncingSearchText = false;
                }
            }

            _rowsDirty = true;
            _scrollOffsetY = 0f;
            RebuildRowsIfNeeded();
            SyncScrollMetrics();
            InvalidateVisual();
        }
    }

    public string? SearchPlaceholder
    {
        get => _searchPlaceholder;
        set
        {
            if (string.Equals(_searchPlaceholder, value, StringComparison.Ordinal))
                return;
            _searchPlaceholder = value;
            _searchField.Placeholder = ResolveSearchPlaceholder();
            InvalidateVisual();
        }
    }

    public MacPropertyItem? SelectedProperty
    {
        get => _selectedProperty;
        set
        {
            if (ReferenceEquals(_selectedProperty, value))
                return;

            if (_editingTextItem != null && !ReferenceEquals(_editingTextItem, value))
                EndTextEdit();

            _selectedProperty = value;
            InvalidateVisual();
            SelectedPropertyChanged?.Invoke(_selectedProperty);
        }
    }

    public IReadOnlyList<MacColor> ColorPalette
    {
        get => _colorPalette;
        set
        {
            if (value == null || value.Count == 0)
                return;
            _colorPalette = value;
            InvalidateVisual();
        }
    }

    public float ScrollOffsetY
    {
        get => _scrollOffsetY;
        set
        {
            RebuildRowsIfNeeded();
            float clamped = MathHelper.Clamp(value, 0f, ComputeMaxScrollOffsetY());
            if (MathHelper.Approximately(_scrollOffsetY, clamped))
                return;

            _scrollOffsetY = clamped;
            if (!_syncingScrollBar)
            {
                _syncingScrollBar = true;
                try
                {
                    _scrollBar.Offset = _scrollOffsetY;
                }
                finally
                {
                    _syncingScrollBar = false;
                }
            }
            InvalidateVisual();
        }
    }

    public MacScrollBar ScrollBar => _scrollBar;

    public bool IsEditingText => _editingTextItem != null;

    public override bool IsAcceptingTextInput => IsEnabled && IsEditingText;

    public MacPropertyGrid AddItem(MacPropertyItem item)
    {
        if (item == null)
            throw new ArgumentNullException(nameof(item));

        _items.Add(item);
        _rowsDirty = true;
        InvalidateMeasure();
        InvalidateVisual();
        return this;
    }

    public MacPropertyGrid AddItems(IEnumerable<MacPropertyItem> items)
    {
        if (items == null)
            throw new ArgumentNullException(nameof(items));

        foreach (MacPropertyItem item in items)
        {
            if (item != null)
                _items.Add(item);
        }

        _rowsDirty = true;
        InvalidateMeasure();
        InvalidateVisual();
        return this;
    }

    public void SetItems(IEnumerable<MacPropertyItem> items)
    {
        if (items == null)
            throw new ArgumentNullException(nameof(items));

        _items.Clear();
        _editingTextItem = null;
        _draggingSliderItem = null;
        foreach (MacPropertyItem item in items)
        {
            if (item != null)
                _items.Add(item);
        }

        if (_selectedProperty != null && !_items.Contains(_selectedProperty))
            SelectedProperty = null;

        _rowsDirty = true;
        _scrollOffsetY = 0f;
        InvalidateMeasure();
        InvalidateVisual();
    }

    public void ClearItems()
    {
        _items.Clear();
        _editingTextItem = null;
        _draggingSliderItem = null;
        SelectedProperty = null;
        _rowsDirty = true;
        _scrollOffsetY = 0f;
        InvalidateMeasure();
        InvalidateVisual();
    }

    public MacPropertyItem? FindItem(string key)
    {
        if (string.IsNullOrEmpty(key))
            return null;

        for (int i = 0; i < _items.Count; i++)
        {
            if (string.Equals(_items[i].Key, key, StringComparison.Ordinal))
                return _items[i];
        }

        return null;
    }

    public bool IsCategoryCollapsed(string category)
    {
        string normalized = NormalizeCategory(category);
        return _collapsedCategories.Contains(normalized);
    }

    public void SetCategoryCollapsed(string category, bool collapsed)
    {
        string normalized = NormalizeCategory(category);
        bool changed = collapsed
            ? _collapsedCategories.Add(normalized)
            : _collapsedCategories.Remove(normalized);

        if (!changed)
            return;

        if (collapsed && _editingTextItem != null &&
            string.Equals(NormalizeCategory(_editingTextItem.Category), normalized, StringComparison.OrdinalIgnoreCase))
        {
            EndTextEdit();
        }

        _rowsDirty = true;
        RebuildRowsIfNeeded();
        SyncScrollMetrics();
        InvalidateVisual();
    }

    public bool ToggleCategory(string category)
    {
        bool nextCollapsed = !IsCategoryCollapsed(category);
        SetCategoryCollapsed(category, nextCollapsed);
        return nextCollapsed;
    }

    public IReadOnlyList<string> GetCategories()
    {
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var categories = new List<string>();
        for (int i = 0; i < _items.Count; i++)
        {
            string cat = NormalizeCategory(_items[i].Category);
            if (seen.Add(cat))
                categories.Add(cat);
        }
        return categories;
    }

    /// <summary>
    /// Returns all property items currently visible after applying <see cref="SearchQuery"/>
    /// and excluding collapsed categories.
    /// </summary>
    public IReadOnlyList<MacPropertyItem> GetVisibleItems()
    {
        RebuildRowsIfNeeded();
        var visible = new List<MacPropertyItem>();
        for (int i = 0; i < _rows.Count; i++)
        {
            if (!_rows[i].IsCategoryHeader && _rows[i].Item != null)
                visible.Add(_rows[i].Item!);
        }
        return visible;
    }

    public bool SetPropertyValue(string key, object? value)
    {
        MacPropertyItem? item = FindItem(key);
        if (item == null)
            return false;

        return ApplyPropertyValue(item, value);
    }

    public bool SetPropertyValue(MacPropertyItem item, object? value)
    {
        if (item == null)
            throw new ArgumentNullException(nameof(item));

        return ApplyPropertyValue(item, value);
    }

    public bool ToggleProperty(MacPropertyItem item)
    {
        if (item == null || IsEffectivelyReadOnly(item) || item.Kind != MacPropertyKind.Toggle)
            return false;

        bool current = ExtractBool(item.Value);
        return ApplyPropertyValue(item, !current);
    }

    public bool StepProperty(MacPropertyItem item, int direction)
    {
        if (item == null || IsEffectivelyReadOnly(item) || direction == 0)
            return false;
        if (item.Kind != MacPropertyKind.Number && item.Kind != MacPropertyKind.Slider)
            return false;

        float step = item.Step > 0f ? item.Step : 1f;
        float current = ExtractFloat(item.Value, item.MinValue);
        float next = MathHelper.Clamp(current + direction * step, item.MinValue, item.MaxValue);
        next = SnapNumericValue(next, item);
        return ApplyPropertyValue(item, BoxNumericLikeExisting(next, item));
    }

    public bool CycleChoice(MacPropertyItem item, int direction = 1)
    {
        if (item == null || IsEffectivelyReadOnly(item) || item.Kind != MacPropertyKind.Choice)
            return false;
        if (item.Choices == null || item.Choices.Count == 0)
            return false;

        string current = item.Value?.ToString() ?? string.Empty;
        int currentIndex = -1;
        for (int i = 0; i < item.Choices.Count; i++)
        {
            if (string.Equals(item.Choices[i], current, StringComparison.Ordinal))
            {
                currentIndex = i;
                break;
            }
        }

        int step = direction >= 0 ? 1 : -1;
        int nextIndex = currentIndex < 0
            ? 0
            : (currentIndex + step + item.Choices.Count) % item.Choices.Count;

        return ApplyPropertyValue(item, item.Choices[nextIndex]);
    }

    public bool CycleColor(MacPropertyItem item, int direction = 1)
    {
        if (item == null || IsEffectivelyReadOnly(item) || item.Kind != MacPropertyKind.Color)
            return false;
        if (_colorPalette.Count == 0)
            return false;

        MacColor current = ExtractColor(item.Value, EffectiveTheme.AccentColor);
        int idx = -1;
        for (int i = 0; i < _colorPalette.Count; i++)
        {
            if (_colorPalette[i] == current)
            {
                idx = i;
                break;
            }
        }

        int step = direction >= 0 ? 1 : -1;
        int nextIdx = idx < 0 ? 0 : (idx + step + _colorPalette.Count) % _colorPalette.Count;
        MacColor nextColor = _colorPalette[nextIdx];
        bool changed = ApplyPropertyValue(item, nextColor);
        ColorEditRequested?.Invoke(item, nextColor);
        return changed;
    }

    public void BeginTextEdit(MacPropertyItem item)
    {
        if (item == null || IsEffectivelyReadOnly(item) || item.Kind != MacPropertyKind.Text)
            return;

        SelectedProperty = item;
        _editingTextItem = item;
        string current = item.Value?.ToString() ?? string.Empty;
        _inlineCaretIndex = current.Length;
        _caretTimer = 0d;
        _caretVisible = true;
        InvalidateVisual();
    }

    public void EndTextEdit()
    {
        if (_editingTextItem == null)
            return;

        _editingTextItem = null;
        InvalidateVisual();
    }

    /// <summary>
    /// Computes the current arranged screen rectangle of a visible property row by <paramref name="key"/>.
    /// </summary>
    public bool TryGetRowRect(string key, out MacRect rect)
    {
        rect = MacRect.Empty;
        if (string.IsNullOrEmpty(key) || Bounds.IsEmpty)
            return false;

        ComputeLayoutRects();
        RebuildRowsIfNeeded();

        for (int i = 0; i < _rows.Count; i++)
        {
            DisplayRow row = _rows[i];
            if (!row.IsCategoryHeader && row.Item != null && string.Equals(row.Item.Key, key, StringComparison.Ordinal))
            {
                rect = GetRowScreenRect(row);
                return !rect.IsEmpty;
            }
        }

        return false;
    }

    /// <summary>
    /// Computes the current arranged screen rectangle of a visible property's right-hand interactive editor by <paramref name="key"/>.
    /// </summary>
    public bool TryGetEditorRect(string key, out MacRect rect)
    {
        rect = MacRect.Empty;
        if (!TryGetRowRect(key, out MacRect rowRect))
            return false;

        rect = GetEditorRect(rowRect);
        return !rect.IsEmpty;
    }

    /// <summary>
    /// Computes the current arranged screen rectangle of a visible category header by <paramref name="category"/>.
    /// </summary>
    public bool TryGetCategoryHeaderRect(string category, out MacRect rect)
    {
        rect = MacRect.Empty;
        if (Bounds.IsEmpty)
            return false;

        ComputeLayoutRects();
        RebuildRowsIfNeeded();
        string normalized = NormalizeCategory(category);

        for (int i = 0; i < _rows.Count; i++)
        {
            DisplayRow row = _rows[i];
            if (row.IsCategoryHeader && string.Equals(row.Category, normalized, StringComparison.OrdinalIgnoreCase))
            {
                rect = GetRowScreenRect(row);
                return !rect.IsEmpty;
            }
        }

        return false;
    }

    protected override MacElement? HitTestCore(MacPoint localPoint)
    {
        if (!IsVisible || !IsHitTestVisible || Bounds.IsEmpty || !Bounds.Contains(localPoint))
            return null;

        if (_showSearchBox && _searchField.IsVisible)
        {
            MacElement? searchHit = _searchField.HitTest(localPoint);
            if (searchHit != null)
                return searchHit;
        }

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

        if (_draggingSliderItem != null)
        {
            UpdateSliderFromPointer(_draggingSliderItem, _draggingSliderTrackRect, e.Position.X);
            e.Handled = true;
            return;
        }

        ComputeLayoutRects();
        RebuildRowsIfNeeded();
        int nextHover = HitTestRowIndex(e.Position);
        if (nextHover != _hoveredRowIndex)
        {
            _hoveredRowIndex = nextHover;
            InvalidateVisual();
        }

        if (nextHover >= 0 && nextHover < _rows.Count)
        {
            DisplayRow row = _rows[nextHover];
            if (row.IsCategoryHeader)
            {
                Cursor = MacCursorType.Hand;
            }
            else if (row.Item != null && !IsEffectivelyReadOnly(row.Item))
            {
                MacRect editorRect = GetEditorRect(GetRowScreenRect(row));
                if (editorRect.Contains(e.Position))
                {
                    Cursor = row.Item.Kind == MacPropertyKind.Text ? MacCursorType.IBeam : MacCursorType.Hand;
                }
                else
                {
                    Cursor = MacCursorType.Arrow;
                }
            }
            else
            {
                Cursor = MacCursorType.Arrow;
            }
        }
        else
        {
            Cursor = MacCursorType.Arrow;
        }
    }

    public override void OnPointerExited(MacPointerEventArgs e)
    {
        if (_hoveredRowIndex != -1)
        {
            _hoveredRowIndex = -1;
            InvalidateVisual();
        }
        Cursor = MacCursorType.Arrow;
    }

    public override void OnPointerPressed(MacPointerEventArgs e)
    {
        if (e.Button != MacPointerButton.Left || !IsEnabled)
            return;

        ComputeLayoutRects();
        RebuildRowsIfNeeded();

        int rowIdx = HitTestRowIndex(e.Position);
        if (rowIdx < 0 || rowIdx >= _rows.Count)
        {
            EndTextEdit();
            return;
        }

        DisplayRow row = _rows[rowIdx];
        if (row.IsCategoryHeader)
        {
            EndTextEdit();
            ToggleCategory(row.Category);
            e.Handled = true;
            return;
        }

        MacPropertyItem? item = row.Item;
        if (item == null)
            return;

        SelectedProperty = item;
        MacRect rowRect = GetRowScreenRect(row);
        MacRect editorRect = GetEditorRect(rowRect);

        if (IsEffectivelyReadOnly(item))
        {
            EndTextEdit();
            e.Handled = true;
            return;
        }

        switch (item.Kind)
        {
            case MacPropertyKind.Toggle:
                EndTextEdit();
                if (editorRect.Contains(e.Position))
                    ToggleProperty(item);
                e.Handled = true;
                break;

            case MacPropertyKind.Slider:
                EndTextEdit();
                if (editorRect.Contains(e.Position))
                {
                    MacRect trackRect = GetSliderTrackRect(editorRect);
                    _draggingSliderItem = item;
                    _draggingSliderTrackRect = trackRect;
                    UpdateSliderFromPointer(item, trackRect, e.Position.X);
                }
                e.Handled = true;
                break;

            case MacPropertyKind.Number:
                EndTextEdit();
                GetNumberEditorRects(editorRect, out _, out MacRect minusRect, out MacRect plusRect);
                if (minusRect.Contains(e.Position))
                    StepProperty(item, -1);
                else if (plusRect.Contains(e.Position))
                    StepProperty(item, +1);
                e.Handled = true;
                break;

            case MacPropertyKind.Choice:
                EndTextEdit();
                if (editorRect.Contains(e.Position))
                    CycleChoice(item, +1);
                e.Handled = true;
                break;

            case MacPropertyKind.Color:
                EndTextEdit();
                if (editorRect.Contains(e.Position))
                    CycleColor(item, +1);
                e.Handled = true;
                break;

            case MacPropertyKind.Text:
                if (editorRect.Contains(e.Position))
                {
                    BeginTextEdit(item);
                }
                else
                {
                    EndTextEdit();
                }
                e.Handled = true;
                break;

            default:
                EndTextEdit();
                e.Handled = true;
                break;
        }
    }

    public override void OnPointerReleased(MacPointerEventArgs e)
    {
        if (_draggingSliderItem != null)
        {
            _draggingSliderItem = null;
            _draggingSliderTrackRect = MacRect.Empty;
            e.Handled = true;
            InvalidateVisual();
        }
    }

    public override void OnPointerCaptureLost()
    {
        if (_draggingSliderItem != null)
        {
            _draggingSliderItem = null;
            _draggingSliderTrackRect = MacRect.Empty;
            InvalidateVisual();
        }
    }

    public override void OnScrollWheel(MacScrollEventArgs e)
    {
        if (!IsEnabled || Math.Abs(e.DeltaY) < 0.001f)
            return;

        RebuildRowsIfNeeded();
        float maxScroll = ComputeMaxScrollOffsetY();
        if (maxScroll <= 0.5f)
            return;

        float before = _scrollOffsetY;
        ScrollOffsetY = _scrollOffsetY - e.DeltaY * ScrollWheelStep;
        if (!MathHelper.Approximately(before, _scrollOffsetY))
        {
            _scrollBar.WakeOverlay();
            e.Handled = true;
        }
    }

    public override void OnTextInput(MacTextInputEventArgs e)
    {
        if (!IsEnabled || _editingTextItem == null || string.IsNullOrEmpty(e.Text))
            return;

        string sanitized = MacInputHelpers.SanitizeSingleLineText(e.Text);
        if (sanitized.Length == 0)
            return;

        string current = _editingTextItem.Value?.ToString() ?? string.Empty;
        int pos = MathHelper.Clamp(_inlineCaretIndex, 0, current.Length);
        string next = current.Insert(pos, sanitized);
        _inlineCaretIndex = pos + sanitized.Length;
        _caretTimer = 0d;
        _caretVisible = true;
        ApplyPropertyValue(_editingTextItem, next);
        e.Handled = true;
    }

    public override void OnKeyDown(MacKeyEventArgs e)
    {
        if (!IsEnabled)
            return;

        // Inline Text property editing mode
        if (_editingTextItem != null)
        {
            string current = _editingTextItem.Value?.ToString() ?? string.Empty;
            int pos = MathHelper.Clamp(_inlineCaretIndex, 0, current.Length);

            switch (e.Key)
            {
                case MacKey.Backspace:
                    if (pos > 0)
                    {
                        int removeAt = MacInputHelpers.StepPreviousCodePoint(current, pos);
                        int removeLen = pos - removeAt;
                        if (removeLen > 0)
                        {
                            _inlineCaretIndex = removeAt;
                            ApplyPropertyValue(_editingTextItem, current.Remove(removeAt, removeLen));
                        }
                    }
                    e.Handled = true;
                    return;

                case MacKey.Delete:
                    if (pos < current.Length)
                    {
                        int nextIndex = MacInputHelpers.StepNextCodePoint(current, pos);
                        int removeLen = nextIndex - pos;
                        if (removeLen > 0)
                            ApplyPropertyValue(_editingTextItem, current.Remove(pos, removeLen));
                    }
                    e.Handled = true;
                    return;

                case MacKey.Left:
                    _inlineCaretIndex = MacInputHelpers.StepPreviousCodePoint(current, pos);
                    _caretTimer = 0d;
                    _caretVisible = true;
                    InvalidateVisual();
                    e.Handled = true;
                    return;

                case MacKey.Right:
                    _inlineCaretIndex = MacInputHelpers.StepNextCodePoint(current, pos);
                    _caretTimer = 0d;
                    _caretVisible = true;
                    InvalidateVisual();
                    e.Handled = true;
                    return;

                case MacKey.Home:
                    _inlineCaretIndex = 0;
                    InvalidateVisual();
                    e.Handled = true;
                    return;

                case MacKey.End:
                    _inlineCaretIndex = current.Length;
                    InvalidateVisual();
                    e.Handled = true;
                    return;

                case MacKey.Enter:
                case MacKey.Escape:
                    EndTextEdit();
                    e.Handled = true;
                    return;
            }
        }

        // Inspector row keyboard navigation & value activation
        switch (e.Key)
        {
            case MacKey.Up:
                MoveSelection(-1);
                e.Handled = true;
                break;

            case MacKey.Down:
                MoveSelection(+1);
                e.Handled = true;
                break;

            case MacKey.Left:
                if (_selectedProperty != null && !IsEffectivelyReadOnly(_selectedProperty))
                {
                    if (_selectedProperty.Kind == MacPropertyKind.Number || _selectedProperty.Kind == MacPropertyKind.Slider)
                        StepProperty(_selectedProperty, -1);
                    else if (_selectedProperty.Kind == MacPropertyKind.Choice)
                        CycleChoice(_selectedProperty, -1);
                    else if (_selectedProperty.Kind == MacPropertyKind.Color)
                        CycleColor(_selectedProperty, -1);
                    e.Handled = true;
                }
                break;

            case MacKey.Right:
                if (_selectedProperty != null && !IsEffectivelyReadOnly(_selectedProperty))
                {
                    if (_selectedProperty.Kind == MacPropertyKind.Number || _selectedProperty.Kind == MacPropertyKind.Slider)
                        StepProperty(_selectedProperty, +1);
                    else if (_selectedProperty.Kind == MacPropertyKind.Choice)
                        CycleChoice(_selectedProperty, +1);
                    else if (_selectedProperty.Kind == MacPropertyKind.Color)
                        CycleColor(_selectedProperty, +1);
                    e.Handled = true;
                }
                break;

            case MacKey.Space:
            case MacKey.Enter:
                if (_selectedProperty != null && !IsEffectivelyReadOnly(_selectedProperty))
                {
                    switch (_selectedProperty.Kind)
                    {
                        case MacPropertyKind.Toggle:
                            ToggleProperty(_selectedProperty);
                            break;
                        case MacPropertyKind.Choice:
                            CycleChoice(_selectedProperty, +1);
                            break;
                        case MacPropertyKind.Color:
                            CycleColor(_selectedProperty, +1);
                            break;
                        case MacPropertyKind.Text:
                            BeginTextEdit(_selectedProperty);
                            break;
                    }
                    e.Handled = true;
                }
                break;
        }
    }

    public override MacRect? GetImeCaretRect()
    {
        if (!IsFocused || !IsEnabled || _editingTextItem == null || Bounds.IsEmpty)
            return null;

        ComputeLayoutRects();
        RebuildRowsIfNeeded();
        if (_listViewportRect.IsEmpty)
            return null;

        DisplayRow? activeRow = null;
        for (int i = 0; i < _rows.Count; i++)
        {
            DisplayRow row = _rows[i];
            if (!row.IsCategoryHeader && ReferenceEquals(row.Item, _editingTextItem))
            {
                activeRow = row;
                break;
            }
        }

        if (!activeRow.HasValue)
            return null;

        MacRect rowRect = GetRowScreenRect(activeRow.Value);
        MacRect editorRect = GetEditorRect(rowRect);
        MacRect textRect = editorRect.Deflate(new MacThickness(7f, 0f));
        if (textRect.IsEmpty)
            return null;

        MacTheme theme = EffectiveTheme;
        MacTextStyle style = theme.Typography.GetStyle(
            MacTypographyRole.Callout,
            ApplyElementOpacity(theme.LabelColor),
            MacTextAlignment.Start) with
        {
            VerticalAlignment = MacVerticalAlignment.Center,
            Trimming = MacTextTrimming.None
        };

        string text = _editingTextItem.Value?.ToString() ?? string.Empty;
        int pos = MathHelper.Clamp(_inlineCaretIndex, 0, text.Length);
        float prefixW = pos > 0 ? MacTextMetrics.MeasurePrefixWidth(text, pos, style) : 0f;
        float caretX = MathHelper.Clamp(textRect.X + prefixW, textRect.Left, textRect.Right);
        float caretH = Math.Max(1f, editorRect.Height - 8f);
        float caretTop = editorRect.Y + 4f;
        float clampedY = MathHelper.Clamp(
            caretTop,
            _listViewportRect.Top,
            Math.Max(_listViewportRect.Top, _listViewportRect.Bottom - caretH));
        return new MacRect(caretX, clampedY, 1.5f, caretH);
    }

    public override void OnFocusChanged(bool isFocused)
    {
        if (!isFocused)
            EndTextEdit();
        InvalidateVisual();
    }

    public override bool HasActiveAnimation => _editingTextItem != null || base.HasActiveAnimation;

    public override double? GetNextAnimationWakeDelaySeconds() =>
        _editingTextItem != null ? ComputePeriodicWakeDelay(_caretTimer, 0.53) : (double?)null;

    public override void OnAnimationTick(double deltaTime)
    {
        if (_editingTextItem == null || double.IsNaN(deltaTime) || double.IsInfinity(deltaTime) || deltaTime <= 0.0)
            return;

        bool prevVisible = _caretVisible;
        _caretTimer += deltaTime;
        if (_caretTimer >= 0.53)
        {
            _caretTimer %= 0.53;
            _caretVisible = !_caretVisible;
        }

        if (prevVisible != _caretVisible)
            InvalidateCaretVisual();
    }

    protected override MacSize MeasureOverride(MacSize availableSize)
    {
        RebuildRowsIfNeeded();
        float w = float.IsInfinity(availableSize.Width) ? 340f : availableSize.Width;
        float desiredH = _contentExtentHeight +
                         (_showSearchBox ? SearchBarHeight : 0f) +
                         (_showDescriptionFooter ? FooterHeight : 0f) + 8f;
        float h = float.IsInfinity(availableSize.Height)
            ? MathHelper.Clamp(desiredH, 160f, 520f)
            : availableSize.Height;

        if (_showSearchBox)
            _searchField.Measure(new MacSize(Math.Max(0f, w - 16f), 26f));

        _scrollBar.Measure(new MacSize(ScrollBarWidth, Math.Max(0f, h - 12f)));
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
        ComputeLayoutRects();
        RebuildRowsIfNeeded();

        _suppressChildLayoutInvalidation = true;
        try
        {
            if (_showSearchBox)
            {
                _searchField.IsVisible = true;
                _searchField.Placeholder = ResolveSearchPlaceholder();
                float sfH = 26f;
                float sfY = _searchBarRect.Y + (_searchBarRect.Height - sfH) * 0.5f;
                MacRect searchRect = new(_searchBarRect.X + 8f, sfY, Math.Max(0f, _searchBarRect.Width - 16f), sfH);
                if (_searchField.IsMeasureDirty)
                    _searchField.Measure(searchRect.Size);
                _searchField.Arrange(searchRect);
            }
            else
            {
                _searchField.IsVisible = false;
                _searchField.Arrange(MacRect.Empty);
            }

            MacRect barRect = new(
                Bounds.Right - ScrollBarWidth - 2f,
                _listViewportRect.Y + 2f,
                ScrollBarWidth,
                Math.Max(0f, _listViewportRect.Height - 4f));
            if (_scrollBar.IsVisible && _scrollBar.IsMeasureDirty)
                _scrollBar.Measure(barRect.Size);
            _scrollBar.Arrange(barRect);

            SyncScrollMetrics();
        }
        finally
        {
            _suppressChildLayoutInvalidation = false;
        }
    }

    protected override void OnRender(IMacCanvas canvas)
    {
        if (Bounds.IsEmpty)
            return;

        ComputeLayoutRects();
        RebuildRowsIfNeeded();

        _suppressChildLayoutInvalidation = true;
        try
        {
            SyncScrollMetrics();

            if (_showSearchBox && _searchPlaceholder == null)
            {
                _searchField.Placeholder = ResolveSearchPlaceholder();
            }
        }
        finally
        {
            _suppressChildLayoutInvalidation = false;
        }

        MacTheme theme = EffectiveTheme;
        float radius = theme.IsLiquidGlass ? 12f : 8f;
        MacCornerRadius corner = new(radius);

        // 1. Inspector outer surface (Classic or Liquid Glass)
        if (theme.IsLiquidGlass)
        {
            canvas.DrawBackdropBlur(Bounds, corner, theme.CardGlass, squircle: true);
            canvas.DrawRoundRect(
                Bounds,
                corner,
                new MacSolidBrush(ApplyElementOpacity(theme.CardBackground)),
                stroke: ApplyElementOpacity(theme.CardGlass.SpecularBorderColor),
                strokeWidth: 1f,
                squircle: true);
        }
        else
        {
            canvas.DrawRoundRect(
                Bounds,
                corner,
                new MacSolidBrush(ApplyElementOpacity(theme.CardBackground)),
                stroke: ApplyElementOpacity(theme.BorderMid),
                strokeWidth: 1f,
                squircle: true);
        }

        canvas.Save();
        try
        {
            canvas.ClipRoundRect(Bounds.Deflate(0.5f), new MacCornerRadius(Math.Max(0f, radius - 0.5f)), squircle: true);

            // 2. Top search bar chrome & bottom separator
            if (_showSearchBox && !_searchBarRect.IsEmpty)
            {
                MacColor headerTint = theme.IsDark
                    ? MacColor.FromRgba(255, 255, 255, 0.03)
                    : MacColor.FromRgba(0, 0, 0, 0.02);
                canvas.DrawRect(_searchBarRect, new MacSolidBrush(ApplyElementOpacity(headerTint)));
                canvas.DrawLine(
                    new MacPoint(_searchBarRect.Left, _searchBarRect.Bottom),
                    new MacPoint(_searchBarRect.Right, _searchBarRect.Bottom),
                    ApplyElementOpacity(theme.SeparatorColor),
                    1f,
                    roundCap: false);
            }

            // 3. Scrollable rows viewport
            if (!_listViewportRect.IsEmpty)
            {
                canvas.Save();
                try
                {
                    canvas.ClipRect(_listViewportRect);

                    if (_rows.Count == 0)
                    {
                        string emptyMsg = MacLocalization.Current.Pick("无匹配属性", "No Matching Properties");
                        MacTextStyle emptyStyle = theme.Typography.GetStyle(
                            MacTypographyRole.Callout,
                            ApplyElementOpacity(theme.TertiaryLabelColor),
                            MacTextAlignment.Center) with
                        {
                            VerticalAlignment = MacVerticalAlignment.Center
                        };
                        canvas.DrawText(emptyMsg, _listViewportRect, emptyStyle);
                    }
                    else
                    {
                        for (int i = 0; i < _rows.Count; i++)
                        {
                            DisplayRow row = _rows[i];
                            MacRect rowRect = GetRowScreenRect(row);
                            if (rowRect.Bottom < _listViewportRect.Top || rowRect.Top > _listViewportRect.Bottom)
                                continue;

                            if (row.IsCategoryHeader)
                            {
                                DrawCategoryHeader(canvas, row, rowRect, isHovered: i == _hoveredRowIndex, theme);
                            }
                            else if (row.Item != null)
                            {
                                DrawPropertyRow(canvas, row.Item, rowRect, isHovered: i == _hoveredRowIndex, theme);
                            }
                        }
                    }
                }
                finally
                {
                    canvas.Restore();
                }
            }

            // 4. Bottom description inspector footer
            if (_showDescriptionFooter && !_footerRect.IsEmpty)
            {
                DrawDescriptionFooter(canvas, _footerRect, theme);
            }
        }
        finally
        {
            canvas.Restore();
        }
    }

    private void DrawCategoryHeader(IMacCanvas canvas, DisplayRow row, MacRect rect, bool isHovered, MacTheme theme)
    {
        bool collapsed = IsCategoryCollapsed(row.Category);

        MacColor fill = theme.IsDark
            ? MacColor.FromRgba(255, 255, 255, isHovered ? 0.075 : 0.045)
            : MacColor.FromRgba(0, 0, 0, isHovered ? 0.055 : 0.032);
        canvas.DrawRect(rect, new MacSolidBrush(ApplyElementOpacity(fill)));

        canvas.DrawLine(
            new MacPoint(rect.Left, rect.Bottom),
            new MacPoint(rect.Right, rect.Bottom),
            ApplyElementOpacity(theme.SeparatorColor),
            0.75f,
            roundCap: false);

        // Disclosure chevron vector path (▼ expanded, ▶ collapsed)
        float cx = rect.X + 14f;
        float cy = rect.CenterY;
        var chevron = new MacVectorPath();
        if (collapsed)
        {
            chevron.MoveTo(cx - 2f, cy - 3.5f)
                .LineTo(cx + 2.5f, cy)
                .LineTo(cx - 2f, cy + 3.5f);
        }
        else
        {
            chevron.MoveTo(cx - 3.5f, cy - 1.8f)
                .LineTo(cx, cy + 2.2f)
                .LineTo(cx + 3.5f, cy - 1.8f);
        }

        canvas.DrawPath(chevron, fill: null, stroke: ApplyElementOpacity(theme.SecondaryLabelColor), strokeWidth: 1.5f, roundCap: true);

        MacTextStyle headerStyle = theme.Typography.GetStyle(
            MacTypographyRole.Subheadline,
            ApplyElementOpacity(theme.LabelColor),
            MacTextAlignment.Start) with
        {
            Weight = MacFontWeight.SemiBold,
            VerticalAlignment = MacVerticalAlignment.Center,
            Trimming = MacTextTrimming.CharacterEllipsis
        };

        MacRect titleRect = new(rect.X + 24f, rect.Y, Math.Max(0f, rect.Width - 60f), rect.Height);
        canvas.DrawText(row.Category, titleRect, headerStyle);

        MacTextStyle countStyle = theme.Typography.GetStyle(
            MacTypographyRole.Caption1,
            ApplyElementOpacity(theme.TertiaryLabelColor),
            MacTextAlignment.End) with
        {
            VerticalAlignment = MacVerticalAlignment.Center
        };
        MacRect countRect = new(rect.Right - 42f, rect.Y, 30f, rect.Height);
        canvas.DrawText(row.CategoryItemCount.ToString(CultureInfo.InvariantCulture), countRect, countStyle);
    }

    private void DrawPropertyRow(IMacCanvas canvas, MacPropertyItem item, MacRect rowRect, bool isHovered, MacTheme theme)
    {
        bool isSelected = ReferenceEquals(_selectedProperty, item);
        bool readOnly = IsEffectivelyReadOnly(item);

        if (isSelected)
        {
            MacColor selFill = theme.AccentColor.WithOpacity(theme.IsDark ? 0.16 : 0.10);
            canvas.DrawRect(rowRect, new MacSolidBrush(ApplyElementOpacity(selFill)));
            canvas.DrawRect(
                new MacRect(rowRect.X, rowRect.Y + 2f, 2.5f, Math.Max(0f, rowRect.Height - 4f)),
                new MacSolidBrush(ApplyElementOpacity(theme.AccentColor)));
        }
        else if (isHovered)
        {
            MacColor hoverFill = theme.IsDark
                ? MacColor.FromRgba(255, 255, 255, 0.03)
                : MacColor.FromRgba(0, 0, 0, 0.022);
            canvas.DrawRect(rowRect, new MacSolidBrush(ApplyElementOpacity(hoverFill)));
        }

        // Hairline bottom divider
        canvas.DrawLine(
            new MacPoint(rowRect.X + 10f, rowRect.Bottom),
            new MacPoint(rowRect.Right - 10f, rowRect.Bottom),
            ApplyElementOpacity(theme.SeparatorColor.WithOpacity(0.55)),
            0.5f,
            roundCap: false);

        // Left inspector label (right-aligned classic Xcode Inspector style)
        MacRect labelRect = GetLabelRect(rowRect);
        MacColor labelColor = readOnly ? theme.SecondaryLabelColor : theme.LabelColor;
        MacTextStyle labelStyle = theme.Typography.GetStyle(
            MacTypographyRole.Callout,
            ApplyElementOpacity(labelColor),
            MacTextAlignment.End) with
        {
            VerticalAlignment = MacVerticalAlignment.Center,
            Trimming = MacTextTrimming.CharacterEllipsis
        };

        string labelText = string.IsNullOrEmpty(item.DisplayName) ? item.Key : item.DisplayName;
        canvas.DrawText(labelText, labelRect, labelStyle);

        // Right interactive editor column
        MacRect editorRect = GetEditorRect(rowRect);
        switch (item.Kind)
        {
            case MacPropertyKind.Toggle:
                DrawToggleEditor(canvas, item, editorRect, readOnly, theme);
                break;

            case MacPropertyKind.Slider:
                DrawSliderEditor(canvas, item, editorRect, readOnly, theme);
                break;

            case MacPropertyKind.Number:
                DrawNumberEditor(canvas, item, editorRect, readOnly, theme);
                break;

            case MacPropertyKind.Choice:
                DrawChoiceEditor(canvas, item, editorRect, readOnly, theme);
                break;

            case MacPropertyKind.Color:
                DrawColorEditor(canvas, item, editorRect, readOnly, theme);
                break;

            case MacPropertyKind.Text:
                DrawTextEditor(canvas, item, editorRect, readOnly, theme);
                break;

            default:
                DrawReadOnlyEditor(canvas, item, editorRect, theme);
                break;
        }
    }

    private void DrawToggleEditor(IMacCanvas canvas, MacPropertyItem item, MacRect editorRect, bool readOnly, MacTheme theme)
    {
        bool isOn = ExtractBool(item.Value);
        float trackY = editorRect.Y + (editorRect.Height - ToggleHeight) * 0.5f;
        MacRect trackRect = new(editorRect.X, trackY, ToggleWidth, ToggleHeight);
        MacCornerRadius trackRadius = new(ToggleHeight * 0.5f);

        MacColor offFill = theme.IsDark
            ? MacColor.FromRgba(255, 255, 255, 0.16)
            : MacColor.FromRgba(0, 0, 0, 0.12);
        MacColor trackFill = isOn ? theme.AccentColor : offFill;
        if (readOnly)
            trackFill = trackFill.MultiplyOpacity(0.55);

        canvas.DrawRoundRect(
            trackRect,
            trackRadius,
            new MacSolidBrush(ApplyElementOpacity(trackFill)),
            stroke: ApplyElementOpacity(isOn ? theme.AccentDark.WithOpacity(0.55) : theme.BorderLow),
            strokeWidth: 0.75f,
            squircle: false);

        float inset = 2f;
        float knobD = ToggleHeight - inset * 2f;
        float knobX = isOn ? trackRect.Right - inset - knobD : trackRect.Left + inset;
        MacRect knobRect = new(knobX, trackRect.Top + inset, knobD, knobD);
        canvas.DrawEllipse(
            knobRect,
            new MacSolidBrush(ApplyElementOpacity(MacColor.White)),
            stroke: ApplyElementOpacity(MacColor.FromRgba(0, 0, 0, 0.12)),
            strokeWidth: 0.5f);

        string stateText = isOn
            ? MacLocalization.Current.Pick("开启", "On")
            : MacLocalization.Current.Pick("关闭", "Off");
        MacTextStyle stateStyle = theme.Typography.GetStyle(
            MacTypographyRole.Caption1,
            ApplyElementOpacity(theme.SecondaryLabelColor),
            MacTextAlignment.Start) with
        {
            VerticalAlignment = MacVerticalAlignment.Center
        };
        canvas.DrawText(
            stateText,
            new MacRect(trackRect.Right + 8f, editorRect.Y, Math.Max(0f, editorRect.Right - trackRect.Right - 8f), editorRect.Height),
            stateStyle);
    }

    private void DrawSliderEditor(IMacCanvas canvas, MacPropertyItem item, MacRect editorRect, bool readOnly, MacTheme theme)
    {
        float val = MathHelper.Clamp(ExtractFloat(item.Value, item.MinValue), item.MinValue, item.MaxValue);
        float range = Math.Max(0.0001f, item.MaxValue - item.MinValue);
        float norm = MathHelper.Clamp((val - item.MinValue) / range, 0f, 1f);

        MacRect trackArea = GetSliderTrackRect(editorRect);
        float thumbD = 13f;
        float halfThumb = thumbD * 0.5f;
        float trackH = 4f;
        float trackX = trackArea.X + halfThumb;
        float trackW = Math.Max(1f, trackArea.Width - thumbD);
        float cy = trackArea.CenterY;

        MacRect trackRect = new(trackX, cy - trackH * 0.5f, trackW, trackH);
        MacCornerRadius trackRadius = new(trackH * 0.5f);

        MacColor trackBg = theme.IsDark
            ? MacColor.FromRgba(255, 255, 255, 0.16)
            : MacColor.FromRgba(0, 0, 0, 0.12);
        canvas.DrawRoundRect(trackRect, trackRadius, new MacSolidBrush(ApplyElementOpacity(trackBg)), squircle: false);

        float activeW = trackW * norm;
        if (activeW > 0.5f)
        {
            MacColor fillTop = readOnly ? theme.SecondaryLabelColor : theme.AccentLight;
            MacColor fillBot = readOnly ? theme.SecondaryLabelColor : theme.AccentColor;
            canvas.DrawRoundRect(
                new MacRect(trackRect.X, trackRect.Y, activeW, trackH),
                trackRadius,
                MacLinearGradientBrush.Vertical(ApplyElementOpacity(fillTop), ApplyElementOpacity(fillBot)),
                squircle: false);
        }

        MacRect thumbRect = new(trackX + activeW - halfThumb, cy - halfThumb, thumbD, thumbD);
        canvas.DrawEllipse(
            thumbRect,
            new MacSolidBrush(ApplyElementOpacity(MacColor.White)),
            stroke: ApplyElementOpacity(MacColor.FromRgba(0, 0, 0, theme.IsDark ? 0.35 : 0.18)),
            strokeWidth: 0.75f);

        // Right-aligned tabular numeric readout
        string readout = FormatNumericValue(val, item.Unit);
        MacTextStyle readoutStyle = new(
            MacCodeEditor.DefaultMonospaceFontFamily,
            11f,
            MacFontWeight.Medium,
            Color: ApplyElementOpacity(theme.SecondaryLabelColor),
            Alignment: MacTextAlignment.End,
            VerticalAlignment: MacVerticalAlignment.Center,
            Trimming: MacTextTrimming.None);
        MacRect readoutRect = new(trackArea.Right + 4f, editorRect.Y, Math.Max(0f, editorRect.Right - trackArea.Right - 4f), editorRect.Height);
        canvas.DrawText(readout, readoutRect, readoutStyle);
    }

    private void DrawNumberEditor(IMacCanvas canvas, MacPropertyItem item, MacRect editorRect, bool readOnly, MacTheme theme)
    {
        GetNumberEditorRects(editorRect, out MacRect valueRect, out MacRect minusRect, out MacRect plusRect);
        float radius = theme.IsLiquidGlass ? 7f : 5f;
        MacCornerRadius corner = new(radius);

        // Recessed numeric value pill
        canvas.DrawRoundRect(
            valueRect,
            corner,
            new MacSolidBrush(ApplyElementOpacity(theme.InputBackground)),
            stroke: ApplyElementOpacity(theme.BorderMid),
            strokeWidth: 0.85f,
            squircle: true);

        float val = ExtractFloat(item.Value, item.MinValue);
        string text = FormatNumericValue(val, item.Unit);
        MacTextStyle numStyle = new(
            MacCodeEditor.DefaultMonospaceFontFamily,
            11.5f,
            MacFontWeight.Regular,
            Color: ApplyElementOpacity(readOnly ? theme.SecondaryLabelColor : theme.LabelColor),
            Alignment: MacTextAlignment.Start,
            VerticalAlignment: MacVerticalAlignment.Center,
            Trimming: MacTextTrimming.CharacterEllipsis);

        canvas.DrawText(text, valueRect.Deflate(new MacThickness(7f, 0f)), numStyle);

        // Inline − / + stepper buttons
        DrawStepperMiniButton(canvas, minusRect, "−", readOnly, theme);
        DrawStepperMiniButton(canvas, plusRect, "+", readOnly, theme);
    }

    private void DrawStepperMiniButton(IMacCanvas canvas, MacRect rect, string symbol, bool disabled, MacTheme theme)
    {
        float radius = theme.IsLiquidGlass ? 6f : 4.5f;
        canvas.DrawRoundRect(
            rect,
            new MacCornerRadius(radius),
            new MacSolidBrush(ApplyElementOpacity(theme.ControlBackground)),
            stroke: ApplyElementOpacity(theme.BorderMid),
            strokeWidth: 0.8f,
            squircle: true);

        MacColor fg = disabled ? theme.TertiaryLabelColor : theme.LabelColor;
        MacTextStyle symStyle = theme.Typography.GetStyle(
            MacTypographyRole.Callout,
            ApplyElementOpacity(fg),
            MacTextAlignment.Center) with
        {
            Weight = MacFontWeight.SemiBold,
            VerticalAlignment = MacVerticalAlignment.Center
        };
        canvas.DrawText(symbol, rect, symStyle);
    }

    private void DrawChoiceEditor(IMacCanvas canvas, MacPropertyItem item, MacRect editorRect, bool readOnly, MacTheme theme)
    {
        float radius = theme.IsLiquidGlass ? 7f : 5f;
        canvas.DrawRoundRect(
            editorRect,
            new MacCornerRadius(radius),
            new MacSolidBrush(ApplyElementOpacity(theme.ControlBackground)),
            stroke: ApplyElementOpacity(theme.BorderMid),
            strokeWidth: 0.85f,
            squircle: true);

        string display = item.Value?.ToString() ??
                         (item.Choices != null && item.Choices.Count > 0 ? item.Choices[0] : string.Empty);

        MacTextStyle textStyle = theme.Typography.GetStyle(
            MacTypographyRole.Callout,
            ApplyElementOpacity(readOnly ? theme.SecondaryLabelColor : theme.LabelColor),
            MacTextAlignment.Start) with
        {
            VerticalAlignment = MacVerticalAlignment.Center,
            Trimming = MacTextTrimming.CharacterEllipsis
        };

        canvas.DrawText(
            display,
            new MacRect(editorRect.X + 8f, editorRect.Y, Math.Max(0f, editorRect.Width - 26f), editorRect.Height),
            textStyle);

        // Authentic macOS pop-up up/down double chevrons
        float cx = editorRect.Right - 10f;
        float cy = editorRect.CenterY;
        var arrows = new MacVectorPath();
        arrows.MoveTo(cx - 2.6f, cy - 1.6f).LineTo(cx, cy - 4.2f).LineTo(cx + 2.6f, cy - 1.6f);
        arrows.MoveTo(cx - 2.6f, cy + 1.6f).LineTo(cx, cy + 4.2f).LineTo(cx + 2.6f, cy + 1.6f);
        canvas.DrawPath(
            arrows,
            fill: null,
            stroke: ApplyElementOpacity(readOnly ? theme.TertiaryLabelColor : theme.SecondaryLabelColor),
            strokeWidth: 1.3f,
            roundCap: true);
    }

    private void DrawColorEditor(IMacCanvas canvas, MacPropertyItem item, MacRect editorRect, bool readOnly, MacTheme theme)
    {
        MacColor swatchColor = ExtractColor(item.Value, theme.AccentColor);
        float radius = theme.IsLiquidGlass ? 7f : 5f;

        canvas.DrawRoundRect(
            editorRect,
            new MacCornerRadius(radius),
            new MacSolidBrush(ApplyElementOpacity(theme.ControlBackground)),
            stroke: ApplyElementOpacity(theme.BorderMid),
            strokeWidth: 0.85f,
            squircle: true);

        MacRect swatchRect = new(editorRect.X + 4f, editorRect.Y + 3f, 22f, Math.Max(10f, editorRect.Height - 6f));
        MacCornerRadius swatchRadius = new(Math.Max(3f, radius - 2f));
        canvas.DrawRoundRect(
            swatchRect,
            swatchRadius,
            new MacSolidBrush(ApplyElementOpacity(swatchColor)),
            stroke: ApplyElementOpacity(MacColor.FromRgba(0, 0, 0, theme.IsDark ? 0.45 : 0.20)),
            strokeWidth: 0.75f,
            squircle: true);

        string hex = swatchColor.ToHex(includeAlpha: swatchColor.A < 255);
        MacTextStyle hexStyle = new(
            MacCodeEditor.DefaultMonospaceFontFamily,
            11f,
            MacFontWeight.Medium,
            Color: ApplyElementOpacity(readOnly ? theme.SecondaryLabelColor : theme.LabelColor),
            Alignment: MacTextAlignment.Start,
            VerticalAlignment: MacVerticalAlignment.Center,
            Trimming: MacTextTrimming.CharacterEllipsis);

        canvas.DrawText(
            hex,
            new MacRect(swatchRect.Right + 8f, editorRect.Y, Math.Max(0f, editorRect.Right - swatchRect.Right - 12f), editorRect.Height),
            hexStyle);
    }

    private void DrawTextEditor(IMacCanvas canvas, MacPropertyItem item, MacRect editorRect, bool readOnly, MacTheme theme)
    {
        bool isEditing = ReferenceEquals(_editingTextItem, item);
        float radius = theme.IsLiquidGlass ? 7f : 5f;
        MacCornerRadius corner = new(radius);

        if (isEditing && IsEnabled)
        {
            canvas.DrawRoundRect(
                editorRect.Inflate(2f, 2f),
                new MacCornerRadius(radius + 2f),
                fill: null,
                stroke: ApplyElementOpacity(theme.FocusRingColor),
                strokeWidth: 2.5f,
                squircle: true);
        }

        MacColor border = isEditing ? theme.AccentColor.WithOpacity(0.88) : theme.BorderMid;
        canvas.DrawRoundRect(
            editorRect,
            corner,
            new MacSolidBrush(ApplyElementOpacity(theme.InputBackground)),
            stroke: ApplyElementOpacity(border),
            strokeWidth: isEditing ? 1.15f : 0.85f,
            squircle: true);

        string text = item.Value?.ToString() ?? string.Empty;
        MacTextStyle style = theme.Typography.GetStyle(
            MacTypographyRole.Callout,
            ApplyElementOpacity(readOnly ? theme.SecondaryLabelColor : theme.LabelColor),
            MacTextAlignment.Start) with
        {
            VerticalAlignment = MacVerticalAlignment.Center,
            Trimming = isEditing ? MacTextTrimming.None : MacTextTrimming.CharacterEllipsis
        };

        MacRect textRect = editorRect.Deflate(new MacThickness(7f, 0f));
        if (text.Length > 0)
        {
            canvas.DrawText(text, textRect, style);
        }

        if (isEditing && _caretVisible)
        {
            int pos = MathHelper.Clamp(_inlineCaretIndex, 0, text.Length);
            float prefixW = pos > 0 ? canvas.MeasureText(text.Substring(0, pos), style).Width : 0f;
            float caretX = Math.Min(textRect.Right, textRect.X + prefixW);
            float caretTop = editorRect.Y + 4f;
            float caretBot = editorRect.Bottom - 4f;
            canvas.DrawLine(
                new MacPoint(caretX, caretTop),
                new MacPoint(caretX, caretBot),
                ApplyElementOpacity(theme.AccentColor),
                1.5f,
                roundCap: true);
        }
    }

    private void DrawReadOnlyEditor(IMacCanvas canvas, MacPropertyItem item, MacRect editorRect, MacTheme theme)
    {
        string text = item.Value?.ToString() ?? string.Empty;
        if (!string.IsNullOrEmpty(item.Unit) && text.Length > 0)
            text = text + " " + item.Unit;

        MacTextStyle style = new(
            MacCodeEditor.DefaultMonospaceFontFamily,
            11.5f,
            MacFontWeight.Regular,
            Color: ApplyElementOpacity(theme.SecondaryLabelColor),
            Alignment: MacTextAlignment.Start,
            VerticalAlignment: MacVerticalAlignment.Center,
            Trimming: MacTextTrimming.CharacterEllipsis);

        canvas.DrawText(text, editorRect.Deflate(new MacThickness(4f, 0f)), style);
    }

    private void DrawDescriptionFooter(IMacCanvas canvas, MacRect rect, MacTheme theme)
    {
        MacColor bg = theme.IsDark
            ? MacColor.FromRgba(255, 255, 255, 0.03)
            : MacColor.FromRgba(0, 0, 0, 0.025);
        canvas.DrawRect(rect, new MacSolidBrush(ApplyElementOpacity(bg)));
        canvas.DrawLine(
            new MacPoint(rect.Left, rect.Top),
            new MacPoint(rect.Right, rect.Top),
            ApplyElementOpacity(theme.SeparatorColor),
            1f,
            roundCap: false);

        MacRect inner = rect.Deflate(new MacThickness(12f, 8f));
        if (_selectedProperty == null)
        {
            string hint = MacLocalization.Current.Pick("选择一个属性以查看详细说明", "Select a property to inspect its details");
            MacTextStyle hintStyle = theme.Typography.GetStyle(
                MacTypographyRole.Caption1,
                ApplyElementOpacity(theme.TertiaryLabelColor),
                MacTextAlignment.Start) with
            {
                VerticalAlignment = MacVerticalAlignment.Center
            };
            canvas.DrawText(hint, inner, hintStyle);
            return;
        }

        string name = string.IsNullOrEmpty(_selectedProperty.DisplayName) ? _selectedProperty.Key : _selectedProperty.DisplayName;
        MacTextStyle titleStyle = theme.Typography.GetStyle(
            MacTypographyRole.Subheadline,
            ApplyElementOpacity(theme.LabelColor),
            MacTextAlignment.Start) with
        {
            Weight = MacFontWeight.SemiBold,
            VerticalAlignment = MacVerticalAlignment.Top,
            Trimming = MacTextTrimming.CharacterEllipsis
        };

        canvas.DrawText(name, new MacRect(inner.X, inner.Y, inner.Width, 16f), titleStyle);

        string desc = string.IsNullOrWhiteSpace(_selectedProperty.Description)
            ? MacLocalization.Current.Pick("无属性说明", "No description available")
            : _selectedProperty.Description;

        MacTextStyle descStyle = theme.Typography.GetStyle(
            MacTypographyRole.Caption1,
            ApplyElementOpacity(theme.SecondaryLabelColor),
            MacTextAlignment.Start) with
        {
            VerticalAlignment = MacVerticalAlignment.Top,
            WordWrap = true,
            Trimming = MacTextTrimming.CharacterEllipsis
        };
        canvas.DrawText(desc, new MacRect(inner.X, inner.Y + 18f, inner.Width, Math.Max(0f, inner.Height - 18f)), descStyle);
    }

    private void RebuildRowsIfNeeded()
    {
        if (!_rowsDirty)
            return;

        _rows.Clear();
        string query = _searchQuery.Trim();
        bool hasFilter = query.Length > 0;

        // Preserve category insertion order while grouping items by category
        var categoryOrder = new List<string>();
        var grouped = new Dictionary<string, List<MacPropertyItem>>(StringComparer.OrdinalIgnoreCase);

        for (int i = 0; i < _items.Count; i++)
        {
            MacPropertyItem item = _items[i];
            if (hasFilter && !MatchesFilter(item, query))
                continue;

            string cat = NormalizeCategory(item.Category);
            if (!grouped.TryGetValue(cat, out List<MacPropertyItem>? bucket))
            {
                bucket = new List<MacPropertyItem>();
                grouped[cat] = bucket;
                categoryOrder.Add(cat);
            }
            bucket.Add(item);
        }

        float y = 0f;
        for (int c = 0; c < categoryOrder.Count; c++)
        {
            string cat = categoryOrder[c];
            List<MacPropertyItem> bucket = grouped[cat];

            _rows.Add(new DisplayRow(true, cat, bucket.Count, null, y, CategoryHeaderHeight));
            y += CategoryHeaderHeight;

            if (!IsCategoryCollapsed(cat))
            {
                for (int j = 0; j < bucket.Count; j++)
                {
                    _rows.Add(new DisplayRow(false, cat, 0, bucket[j], y, PropertyRowHeight));
                    y += PropertyRowHeight;
                }
            }
        }

        _contentExtentHeight = y;
        _rowsDirty = false;
    }

    private static bool MatchesFilter(MacPropertyItem item, string query) =>
        ContainsIgnoreCase(item.DisplayName, query) ||
        ContainsIgnoreCase(item.Key, query) ||
        ContainsIgnoreCase(item.Category, query) ||
        ContainsIgnoreCase(item.Description, query);

    private static bool ContainsIgnoreCase(string? source, string query) =>
        !string.IsNullOrEmpty(source) &&
        source!.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0;

    private bool ApplyPropertyValue(MacPropertyItem item, object? value)
    {
        if (IsEffectivelyReadOnly(item))
            return false;

        object? normalized = value;
        if (item.Kind == MacPropertyKind.Number || item.Kind == MacPropertyKind.Slider)
        {
            float num = MathHelper.Clamp(ExtractFloat(value, item.MinValue), item.MinValue, item.MaxValue);
            normalized = BoxNumericLikeExisting(num, item);
        }
        else if (item.Kind == MacPropertyKind.Toggle)
        {
            normalized = ExtractBool(value);
        }
        else if (item.Kind == MacPropertyKind.Color)
        {
            normalized = ExtractColor(value, EffectiveTheme.AccentColor);
        }

        if (Equals(item.Value, normalized))
            return false;

        item.Value = normalized;
        InvalidateVisual();
        PropertyValueChanged?.Invoke(item, item.Value);
        return true;
    }

    private void UpdateSliderFromPointer(MacPropertyItem item, MacRect trackArea, float pointerX)
    {
        float thumbD = 13f;
        float halfThumb = thumbD * 0.5f;
        float trackStart = trackArea.X + halfThumb;
        float trackWidth = Math.Max(1f, trackArea.Width - thumbD);
        float ratio = MathHelper.Clamp((pointerX - trackStart) / trackWidth, 0f, 1f);
        float raw = item.MinValue + ratio * (item.MaxValue - item.MinValue);
        float snapped = MathHelper.Clamp(SnapNumericValue(raw, item), item.MinValue, item.MaxValue);
        ApplyPropertyValue(item, BoxNumericLikeExisting(snapped, item));
    }

    private void MoveSelection(int delta)
    {
        IReadOnlyList<MacPropertyItem> visible = GetVisibleItems();
        if (visible.Count == 0)
            return;

        int currentIdx = -1;
        if (_selectedProperty != null)
        {
            for (int i = 0; i < visible.Count; i++)
            {
                if (ReferenceEquals(visible[i], _selectedProperty))
                {
                    currentIdx = i;
                    break;
                }
            }
        }

        int nextIdx = currentIdx < 0
            ? (delta > 0 ? 0 : visible.Count - 1)
            : MathHelper.Clamp(currentIdx + delta, 0, visible.Count - 1);

        SelectedProperty = visible[nextIdx];
        EnsureSelectedVisible();
    }

    private void EnsureSelectedVisible()
    {
        if (_selectedProperty == null || _listViewportRect.IsEmpty)
            return;

        RebuildRowsIfNeeded();
        for (int i = 0; i < _rows.Count; i++)
        {
            if (!_rows[i].IsCategoryHeader && ReferenceEquals(_rows[i].Item, _selectedProperty))
            {
                float top = _rows[i].Y;
                float bottom = top + _rows[i].Height;
                if (top < _scrollOffsetY)
                    ScrollOffsetY = top;
                else if (bottom > _scrollOffsetY + _listViewportRect.Height)
                    ScrollOffsetY = bottom - _listViewportRect.Height;
                return;
            }
        }
    }

    private void ComputeLayoutRects()
    {
        float top = Bounds.Y;
        float bottom = Bounds.Bottom;

        if (_showSearchBox && Bounds.Height > SearchBarHeight)
        {
            _searchBarRect = new MacRect(Bounds.X, top, Bounds.Width, SearchBarHeight);
            top += SearchBarHeight;
        }
        else
        {
            _searchBarRect = MacRect.Empty;
        }

        if (_showDescriptionFooter && bottom - top > FooterHeight + 24f)
        {
            _footerRect = new MacRect(Bounds.X, bottom - FooterHeight, Bounds.Width, FooterHeight);
            bottom -= FooterHeight;
        }
        else
        {
            _footerRect = MacRect.Empty;
        }

        float listH = Math.Max(0f, bottom - top);
        _listViewportRect = new MacRect(Bounds.X, top, Bounds.Width, listH);
    }

    private MacRect GetRowScreenRect(DisplayRow row)
    {
        float rightInset = _scrollBar.CanScroll ? ScrollBarWidth + 2f : 0f;
        return new MacRect(
            _listViewportRect.X,
            _listViewportRect.Y + row.Y - _scrollOffsetY,
            Math.Max(0f, _listViewportRect.Width - rightInset),
            row.Height);
    }

    private MacRect GetLabelRect(MacRect rowRect)
    {
        float splitX = ComputeSplitX(rowRect);
        return new MacRect(rowRect.X + 10f, rowRect.Y, Math.Max(0f, splitX - rowRect.X - 18f), rowRect.Height);
    }

    private MacRect GetEditorRect(MacRect rowRect)
    {
        float splitX = ComputeSplitX(rowRect);
        return new MacRect(
            splitX + 2f,
            rowRect.Y + 4f,
            Math.Max(48f, rowRect.Right - splitX - 14f),
            Math.Max(18f, rowRect.Height - 8f));
    }

    private float ComputeSplitX(MacRect rowRect)
    {
        float minLabel = Math.Min(88f, rowRect.Width * 0.35f);
        float maxLabel = Math.Max(minLabel, rowRect.Width - 110f);
        return rowRect.X + MathHelper.Clamp(rowRect.Width * _labelColumnRatio, minLabel, maxLabel);
    }

    private static MacRect GetSliderTrackRect(MacRect editorRect)
    {
        float trackW = Math.Max(40f, editorRect.Width - SliderReadoutWidth - 4f);
        return new MacRect(editorRect.X, editorRect.Y, trackW, editorRect.Height);
    }

    private static void GetNumberEditorRects(
        MacRect editorRect,
        out MacRect valueRect,
        out MacRect minusRect,
        out MacRect plusRect)
    {
        float buttonsTotal = StepperButtonWidth * 2f + 6f;
        float valW = Math.Max(36f, editorRect.Width - buttonsTotal);
        valueRect = new MacRect(editorRect.X, editorRect.Y, valW, editorRect.Height);
        minusRect = new MacRect(valueRect.Right + 4f, editorRect.Y, StepperButtonWidth, editorRect.Height);
        plusRect = new MacRect(minusRect.Right + 2f, editorRect.Y, StepperButtonWidth, editorRect.Height);
    }

    private int HitTestRowIndex(MacPoint point)
    {
        if (!_listViewportRect.Contains(point))
            return -1;

        float contentY = point.Y - _listViewportRect.Y + _scrollOffsetY;
        for (int i = 0; i < _rows.Count; i++)
        {
            DisplayRow row = _rows[i];
            if (contentY >= row.Y && contentY < row.Y + row.Height)
                return i;
        }

        return -1;
    }

    private float ComputeMaxScrollOffsetY()
    {
        float viewportH = !_listViewportRect.IsEmpty
            ? _listViewportRect.Height
            : Math.Max(60f, (Height ?? 260f) - (_showSearchBox ? SearchBarHeight : 0f) - (_showDescriptionFooter ? FooterHeight : 0f));
        return Math.Max(0f, _contentExtentHeight - viewportH);
    }

    private void SyncScrollMetrics()
    {
        float viewportH = !_listViewportRect.IsEmpty
            ? _listViewportRect.Height
            : Math.Max(60f, (Height ?? 260f) - (_showSearchBox ? SearchBarHeight : 0f) - (_showDescriptionFooter ? FooterHeight : 0f));

        float maxScroll = Math.Max(0f, _contentExtentHeight - viewportH);
        float clamped = MathHelper.Clamp(_scrollOffsetY, 0f, maxScroll);
        _scrollOffsetY = clamped;

        _syncingScrollBar = true;
        try
        {
            _scrollBar.ViewportSize = viewportH;
            _scrollBar.ExtentSize = Math.Max(viewportH, _contentExtentHeight);
            _scrollBar.Offset = clamped;
            _scrollBar.IsHitTestVisible = _scrollBar.CanScroll;
        }
        finally
        {
            _syncingScrollBar = false;
        }
    }

    private void OnSearchFieldTextChanged(string text)
    {
        if (_syncingSearchText)
            return;

        _syncingSearchText = true;
        try
        {
            SearchQuery = text;
        }
        finally
        {
            _syncingSearchText = false;
        }
    }

    private void OnScrollBarOffsetChanged(float offset)
    {
        if (_syncingScrollBar)
            return;

        _scrollOffsetY = MathHelper.Clamp(offset, 0f, ComputeMaxScrollOffsetY());
        InvalidateVisual();
    }

    private string ResolveSearchPlaceholder() =>
        _searchPlaceholder ?? MacLocalization.Current.Pick("过滤属性...", "Filter properties...");

    private static string NormalizeCategory(string? category) =>
        string.IsNullOrWhiteSpace(category)
            ? MacLocalization.Current.Pick("通用", "General")
            : category!.Trim();

    private static bool IsEffectivelyReadOnly(MacPropertyItem item) =>
        item.IsReadOnly || item.Kind == MacPropertyKind.ReadOnly;

    private static bool ExtractBool(object? value)
    {
        if (value is bool b)
            return b;
        if (value is string s && bool.TryParse(s, out bool parsed))
            return parsed;
        return false;
    }

    private static float ExtractFloat(object? value, float fallback)
    {
        if (value == null)
            return fallback;
        if (value is float f) return f;
        if (value is double d) return (float)d;
        if (value is int i) return i;
        if (value is long l) return l;
        if (value is decimal m) return (float)m;
        if (value is short sh) return sh;
        if (value is byte by) return by;
        if (value is string s && float.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out float parsed))
            return parsed;
        return fallback;
    }

    private static MacColor ExtractColor(object? value, MacColor fallback)
    {
        if (value is MacColor c)
            return c;
        if (value is string hex && !string.IsNullOrWhiteSpace(hex))
        {
            try
            {
                return MacColor.FromHex(hex);
            }
            catch (FormatException)
            {
                return fallback;
            }
            catch (ArgumentException)
            {
                return fallback;
            }
        }
        return fallback;
    }

    private static float SnapNumericValue(float value, MacPropertyItem item)
    {
        if (item.Step <= 0f)
            return value;

        double steps = Math.Round((value - item.MinValue) / item.Step);
        double snapped = item.MinValue + steps * item.Step;
        return (float)Math.Round(snapped, 4);
    }

    private static object BoxNumericLikeExisting(float value, MacPropertyItem item)
    {
        bool integralStep = item.Step > 0f && Math.Abs(item.Step - Math.Round(item.Step)) < 0.0001f;
        if (item.Value is int && integralStep)
            return (int)Math.Round(value);
        if (item.Value is double)
            return (double)value;
        return value;
    }

    private static string FormatNumericValue(float value, string? unit)
    {
        string formatted = Math.Abs(value - Math.Round(value)) < 0.001f
            ? ((int)Math.Round(value)).ToString(CultureInfo.InvariantCulture)
            : value.ToString("0.##", CultureInfo.InvariantCulture);

        return string.IsNullOrEmpty(unit) ? formatted : formatted + " " + unit;
    }

    private readonly record struct DisplayRow(
        bool IsCategoryHeader,
        string Category,
        int CategoryItemCount,
        MacPropertyItem? Item,
        float Y,
        float Height);
}
