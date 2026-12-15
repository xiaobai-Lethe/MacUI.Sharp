using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Compatibility;
using MacUI.Sharp.Core;
using MacUI.Sharp.Localization;
using MacUI.Sharp.Overlay;
using MacUI.Sharp.Primitives;
using MacUI.Sharp.Theme;

namespace MacUI.Sharp.Controls;

/// <summary>
/// Cancelable event payload raised right before a tab is removed from a <see cref="MacTabStrip"/>.
/// Set <see cref="Cancel"/> to <see langword="true"/> to prevent the tab from closing (for example, to prompt for unsaved edits).
/// </summary>
public sealed class MacTabClosingEventArgs
{
    public MacTabClosingEventArgs(MacTabStripItem item, int index)
    {
        Item = item ?? throw new ArgumentNullException(nameof(item));
        Index = index;
    }

    /// <summary>
    /// Tab item that is about to close.
    /// </summary>
    public MacTabStripItem Item { get; }

    /// <summary>
    /// Current zero-based index of <see cref="Item"/> within the owning <see cref="MacTabStrip"/>.
    /// </summary>
    public int Index { get; }

    /// <summary>
    /// Gets or sets whether the close operation should be canceled.
    /// </summary>
    public bool Cancel { get; set; }
}

/// <summary>
/// Declarative tab item model displayed inside a <see cref="MacTabStrip"/> with support for
/// optional icon glyphs, pinned compact presentation, dirty indicator dots, capsule badges,
/// custom tooltips, associated content elements, and change notifications.
/// </summary>
public sealed class MacTabStripItem
{
    private string _id;
    private string _title;
    private MacIconGlyph? _icon;
    private bool _isClosable = true;
    private bool _isPinned;
    private bool _isDirty;
    private string? _badgeText;
    private string? _tooltip;
    private object? _tag;
    private MacElement? _content;
    private bool _isEnabled = true;

    /// <summary>
    /// Raised whenever any observable property of this tab item changes, notifying the owning <see cref="MacTabStrip"/>.
    /// </summary>
    public event Action? Changed;

    public MacTabStripItem()
    {
        _id = Guid.NewGuid().ToString("N");
        _title = string.Empty;
    }

    public MacTabStripItem(
        string title,
        MacIconGlyph? icon = null,
        bool isClosable = true,
        bool isPinned = false,
        object? tag = null,
        string? id = null)
    {
        _id = string.IsNullOrEmpty(id) ? Guid.NewGuid().ToString("N") : id!;
        _title = title ?? string.Empty;
        _icon = icon;
        _isClosable = isClosable;
        _isPinned = isPinned;
        _tag = tag;
    }

    /// <summary>
    /// Stable logical identifier for this tab item.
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
            NotifyChanged();
        }
    }

    /// <summary>
    /// Visible title label rendered inside the tab pill and overflow menu.
    /// </summary>
    public string Title
    {
        get => _title;
        set
        {
            string next = value ?? string.Empty;
            if (string.Equals(_title, next, StringComparison.Ordinal))
                return;
            _title = next;
            NotifyChanged();
        }
    }

    /// <summary>
    /// Optional SF Symbols-inspired leading icon glyph (or centered icon when <see cref="IsPinned"/> is <see langword="true"/>).
    /// </summary>
    public MacIconGlyph? Icon
    {
        get => _icon;
        set
        {
            if (_icon == value)
                return;
            _icon = value;
            NotifyChanged();
        }
    }

    /// <summary>
    /// Gets or sets whether this tab can be closed via its close button, middle-click, or <c>Ctrl+W</c>. Defaults to <see langword="true"/>.
    /// </summary>
    public bool IsClosable
    {
        get => _isClosable;
        set
        {
            if (_isClosable == value)
                return;
            _isClosable = value;
            NotifyChanged();
        }
    }

    /// <summary>
    /// Gets or sets whether this tab is pinned as a compact icon-only pill grouped at the leading edge of the strip.
    /// </summary>
    public bool IsPinned
    {
        get => _isPinned;
        set
        {
            if (_isPinned == value)
                return;
            _isPinned = value;
            NotifyChanged();
        }
    }

    /// <summary>
    /// Gets or sets whether this tab displays an unsaved-changes dirty indicator dot.
    /// </summary>
    public bool IsDirty
    {
        get => _isDirty;
        set
        {
            if (_isDirty == value)
                return;
            _isDirty = value;
            NotifyChanged();
        }
    }

    /// <summary>
    /// Optional short capsule badge text rendered near the trailing edge of the tab (for example <c>"3"</c> or <c>"Beta"</c>).
    /// </summary>
    public string? BadgeText
    {
        get => _badgeText;
        set
        {
            if (string.Equals(_badgeText, value, StringComparison.Ordinal))
                return;
            _badgeText = value;
            NotifyChanged();
        }
    }

    /// <summary>
    /// Optional custom hover tooltip text. When <see langword="null"/> or empty, <see cref="MacTabStrip"/> falls back to <see cref="Title"/>.
    /// </summary>
    public string? Tooltip
    {
        get => _tooltip;
        set
        {
            if (string.Equals(_tooltip, value, StringComparison.Ordinal))
                return;
            _tooltip = value;
            NotifyChanged();
        }
    }

    /// <summary>
    /// Optional arbitrary caller-defined payload associated with this tab.
    /// </summary>
    public object? Tag
    {
        get => _tag;
        set
        {
            if (Equals(_tag, value))
                return;
            _tag = value;
            NotifyChanged();
        }
    }

    /// <summary>
    /// Optional associated content <see cref="MacElement"/> for custom document hosts pairing with <see cref="MacTabStrip"/>.
    /// </summary>
    public MacElement? Content
    {
        get => _content;
        set
        {
            if (ReferenceEquals(_content, value))
                return;
            _content = value;
            NotifyChanged();
        }
    }

    /// <summary>
    /// Gets or sets whether this tab can be selected, dragged, or closed via user input. Defaults to <see langword="true"/>.
    /// </summary>
    public bool IsEnabled
    {
        get => _isEnabled;
        set
        {
            if (_isEnabled == value)
                return;
            _isEnabled = value;
            NotifyChanged();
        }
    }

    private void NotifyChanged() => Changed?.Invoke();
}

/// <summary>
/// Authentic Apple macOS Safari &amp; Xcode standalone tab strip control supporting Liquid Glass and Classic Sequoia
/// elevated active tab pills, pinned compact icon tabs, dirty indicator dots, capsule badges, trailing <c>+</c> add
/// and <c>»</c> overflow menu buttons, horizontal drag-reorder with ghost tab and accent insertion bar,
/// vertical tear-off detection, middle-click close, keyboard navigation, and hover tooltips.
/// </summary>
public class MacTabStrip : MacElement
{
    private const float ClassicStripHeight = 34f;
    private const float GlassStripHeight = 36f;
    private const float StripHorizontalPadding = 6f;
    private const float TabVerticalInset = 4f;
    private const float CloseButtonSize = 16f;
    private const float CloseButtonRightInset = 7f;
    private const float UtilityGap = 4f;
    private const float DragReorderThreshold = 6f;
    private const float MinValidMinTabWidth = 32f;
    private const float MinValidPinnedTabWidth = 28f;
    private const float MinValidTearOffThreshold = 4f;

    private readonly struct TabLayoutSlot
    {
        public TabLayoutSlot(int itemIndex, MacRect tabBounds, MacRect closeBounds)
        {
            ItemIndex = itemIndex;
            TabBounds = tabBounds;
            CloseBounds = closeBounds;
        }

        public int ItemIndex { get; }
        public MacRect TabBounds { get; }
        public MacRect CloseBounds { get; }
    }

    private readonly List<MacTabStripItem> _items = new();
    private readonly List<TabLayoutSlot> _visibleSlots = new();
    private readonly List<MacTabStripItem> _overflowItems = new();

    private int _selectedIndex = -1;
    private bool _showAddButton = true;
    private bool _allowTabReorder = true;
    private bool _allowTearOff = true;
    private float _tearOffThreshold = 42f;
    private float _minTabWidth = 96f;
    private float _maxTabWidth = 220f;
    private float _pinnedTabWidth = 42f;

    private bool _layoutDirty = true;
    private bool _lastLayoutIsLiquidGlass;
    private bool _isOverflowVisible;
    private bool _ensureSelectedVisiblePending = true;
    private int _scrollStartUnpinnedIndex;
    private int _lastVisibleUnpinnedCount;
    private MacRect _addButtonBounds = MacRect.Empty;
    private MacRect _overflowButtonBounds = MacRect.Empty;
    private MacRect _tabsViewportRect = MacRect.Empty;

    // Hover & press state
    private int _hoveredTabIndex = -1;
    private int _hoveredCloseIndex = -1;
    private bool _hoveredAddButton;
    private bool _hoveredOverflowButton;
    private int _pressedTabIndex = -1;
    private int _pressedCloseIndex = -1;
    private bool _pressedAddButton;
    private bool _pressedOverflowButton;
    private int _middlePressedTabIndex = -1;

    // Drag-reorder & vertical tear-off state
    private bool _pointerDownOnTab;
    private int _dragSourceIndex = -1;
    private MacPoint _dragStartPoint;
    private MacPoint _dragCurrentPoint;
    private float _dragGrabOffsetX;
    private bool _isDraggingTab;
    private bool _isTearOffCandidate;
    private int _dragInsertionIndex = -1;

    // Overflow popup menu
    private MacContextMenu? _activeOverflowMenu;

    /// <summary>
    /// Raised whenever <see cref="SelectedIndex"/> changes.
    /// </summary>
    public event Action<int>? SelectionChanged;

    /// <summary>
    /// Raised whenever <see cref="SelectedItem"/> changes.
    /// </summary>
    public event Action<MacTabStripItem?>? SelectedItemChanged;

    /// <summary>
    /// Raised immediately before a tab is removed. Set <see cref="MacTabClosingEventArgs.Cancel"/> to <see langword="true"/> to abort removal.
    /// </summary>
    public event Action<MacTabClosingEventArgs>? TabClosing;

    /// <summary>
    /// Raised immediately after a tab has been removed from the strip.
    /// </summary>
    public event Action<MacTabStripItem>? TabClosed;

    /// <summary>
    /// Raised when the user clicks the trailing <c>+</c> button or presses <c>Ctrl+T</c>.
    /// </summary>
    public event Action? AddTabRequested;

    /// <summary>
    /// Raised after a tab is reordered via <see cref="MoveTab"/> or horizontal pointer drag, providing <c>(item, oldIndex, newIndex)</c>.
    /// </summary>
    public event Action<MacTabStripItem, int, int>? TabReordered;

    /// <summary>
    /// Raised when <see cref="AllowTearOff"/> is <see langword="true"/> and a tab is dragged vertically past
    /// <see cref="TearOffThreshold"/> and released, providing <c>(item, releasePosition)</c>.
    /// </summary>
    public event Action<MacTabStripItem, MacPoint>? TabTearOffRequested;

    public MacTabStrip()
    {
        IsFocusable = true;
        Cursor = MacCursorType.Arrow;
    }

    /// <summary>
    /// Ordered collection of all tabs currently hosted in this strip (pinned tabs grouped first).
    /// </summary>
    public IReadOnlyList<MacTabStripItem> Items => _items;

    /// <summary>
    /// Gets or sets the zero-based index of the active tab, or <c>-1</c> when no tab is selected.
    /// </summary>
    public int SelectedIndex
    {
        get => _selectedIndex;
        set
        {
            if (_items.Count == 0 || value < 0)
            {
                if (_selectedIndex == -1)
                    return;

                _selectedIndex = -1;
                _layoutDirty = true;
                RelayoutIfArranged();
                InvalidateVisual();
                SelectionChanged?.Invoke(-1);
                SelectedItemChanged?.Invoke(null);
                return;
            }

            int clamped = MathHelper.Clamp(value, 0, _items.Count - 1);
            SelectTabCore(clamped, ensureVisible: true);
        }
    }

    /// <summary>
    /// Gets or sets the currently active <see cref="MacTabStripItem"/>, or <see langword="null"/> when none is selected.
    /// </summary>
    public MacTabStripItem? SelectedItem
    {
        get => _selectedIndex >= 0 && _selectedIndex < _items.Count ? _items[_selectedIndex] : null;
        set
        {
            if (value == null)
            {
                SelectedIndex = -1;
                return;
            }

            int index = _items.IndexOf(value);
            if (index >= 0)
                SelectedIndex = index;
        }
    }

    /// <summary>
    /// Gets or sets whether the trailing <c>+</c> new-tab button is shown. Defaults to <see langword="true"/>.
    /// </summary>
    public bool ShowAddButton
    {
        get => _showAddButton;
        set
        {
            if (_showAddButton == value)
                return;
            _showAddButton = value;
            if (!_showAddButton)
            {
                _hoveredAddButton = false;
                _pressedAddButton = false;
            }
            _layoutDirty = true;
            RelayoutIfArranged();
            InvalidateMeasure();
            InvalidateVisual();
        }
    }

    /// <summary>
    /// Gets or sets whether tabs can be reordered horizontally by pointer dragging. Defaults to <see langword="true"/>.
    /// </summary>
    public bool AllowTabReorder
    {
        get => _allowTabReorder;
        set => _allowTabReorder = value;
    }

    /// <summary>
    /// Gets or sets whether dragging a tab vertically beyond <see cref="TearOffThreshold"/> raises <see cref="TabTearOffRequested"/> on release.
    /// Defaults to <see langword="true"/>.
    /// </summary>
    public bool AllowTearOff
    {
        get => _allowTearOff;
        set => _allowTearOff = value;
    }

    /// <summary>
    /// Vertical pointer displacement in DIPs required to trigger a tab tear-off gesture. Defaults to <c>42</c>.
    /// </summary>
    public float TearOffThreshold
    {
        get => _tearOffThreshold;
        set
        {
            float safe = float.IsNaN(value) || float.IsInfinity(value)
                ? 42f
                : Math.Max(MinValidTearOffThreshold, value);
            _tearOffThreshold = safe;
        }
    }

    /// <summary>
    /// Minimum width in DIPs for regular unpinned tabs before overflow activates. Defaults to <c>96</c>.
    /// </summary>
    public float MinTabWidth
    {
        get => _minTabWidth;
        set
        {
            float safe = float.IsNaN(value) || float.IsInfinity(value)
                ? 96f
                : Math.Max(MinValidMinTabWidth, value);
            if (MathHelper.Approximately(_minTabWidth, safe))
                return;
            _minTabWidth = safe;
            if (_maxTabWidth < _minTabWidth)
                _maxTabWidth = _minTabWidth;
            _layoutDirty = true;
            RelayoutIfArranged();
            InvalidateMeasure();
            InvalidateVisual();
        }
    }

    /// <summary>
    /// Maximum width in DIPs for regular unpinned tabs. Defaults to <c>220</c>.
    /// </summary>
    public float MaxTabWidth
    {
        get => _maxTabWidth;
        set
        {
            float safe = float.IsNaN(value) || float.IsInfinity(value)
                ? 220f
                : Math.Max(_minTabWidth, value);
            if (MathHelper.Approximately(_maxTabWidth, safe))
                return;
            _maxTabWidth = safe;
            _layoutDirty = true;
            RelayoutIfArranged();
            InvalidateMeasure();
            InvalidateVisual();
        }
    }

    /// <summary>
    /// Fixed compact width in DIPs for pinned icon-only tabs. Defaults to <c>42</c>.
    /// </summary>
    public float PinnedTabWidth
    {
        get => _pinnedTabWidth;
        set
        {
            float safe = float.IsNaN(value) || float.IsInfinity(value)
                ? 42f
                : Math.Max(MinValidPinnedTabWidth, value);
            if (MathHelper.Approximately(_pinnedTabWidth, safe))
                return;
            _pinnedTabWidth = safe;
            _layoutDirty = true;
            RelayoutIfArranged();
            InvalidateMeasure();
            InvalidateVisual();
        }
    }

    /// <summary>
    /// Gets a value indicating whether one or more tabs are currently overflowed and the <c>»</c> overflow button is visible.
    /// </summary>
    public bool IsOverflowVisible
    {
        get
        {
            EnsureLayoutUpToDate();
            return _isOverflowVisible;
        }
    }

    /// <summary>
    /// Ordered collection of tabs currently hidden in overflow outside the visible strip viewport.
    /// </summary>
    public IReadOnlyList<MacTabStripItem> OverflowItems
    {
        get
        {
            EnsureLayoutUpToDate();
            return _overflowItems;
        }
    }

    /// <summary>
    /// Arranged rectangle of the trailing <c>+</c> add button in local coordinates, or <see cref="MacRect.Empty"/> when hidden.
    /// </summary>
    public MacRect AddButtonBounds
    {
        get
        {
            EnsureLayoutUpToDate();
            return _addButtonBounds;
        }
    }

    /// <summary>
    /// Arranged rectangle of the trailing <c>»</c> overflow menu button in local coordinates, or <see cref="MacRect.Empty"/> when no tabs overflow.
    /// </summary>
    public MacRect OverflowButtonBounds
    {
        get
        {
            EnsureLayoutUpToDate();
            return _overflowButtonBounds;
        }
    }

    /// <summary>
    /// Creates and appends a new <see cref="MacTabStripItem"/> to the strip (pinned tabs are grouped at the start).
    /// </summary>
    public MacTabStrip AddTab(
        string title,
        MacIconGlyph? icon = null,
        bool isClosable = true,
        bool isPinned = false,
        object? tag = null)
    {
        var item = new MacTabStripItem(title, icon, isClosable, isPinned, tag);
        return AddTab(item);
    }

    /// <summary>
    /// Appends <paramref name="item"/> to the strip, placing pinned tabs at the end of the leading pinned group.
    /// </summary>
    public MacTabStrip AddTab(MacTabStripItem item)
    {
        if (item == null)
            throw new ArgumentNullException(nameof(item));

        int insertIndex = item.IsPinned ? CountPinnedTabs() : _items.Count;
        return InsertTab(insertIndex, item);
    }

    /// <summary>
    /// Inserts <paramref name="item"/> at <paramref name="index"/> while preserving the leading pinned-tab grouping invariant.
    /// </summary>
    public MacTabStrip InsertTab(int index, MacTabStripItem item)
    {
        if (item == null)
            throw new ArgumentNullException(nameof(item));

        if (_items.Contains(item))
            return this;

        int pinnedCount = CountPinnedTabs();
        int clamped = item.IsPinned
            ? MathHelper.Clamp(index, 0, pinnedCount)
            : MathHelper.Clamp(index, pinnedCount, _items.Count);

        _items.Insert(clamped, item);
        item.Changed += OnItemChanged;

        if (_items.Count == 1)
        {
            _selectedIndex = 0;
            _ensureSelectedVisiblePending = true;
        }
        else if (_selectedIndex >= clamped)
        {
            _selectedIndex++;
        }

        _layoutDirty = true;
        RelayoutIfArranged();
        InvalidateMeasure();
        InvalidateVisual();
        return this;
    }

    /// <summary>
    /// Attempts to close and remove the tab at <paramref name="index"/> after raising the cancelable <see cref="TabClosing"/> event.
    /// Adjusts <see cref="SelectedIndex"/> cleanly and raises <see cref="TabClosed"/> and selection events when not canceled.
    /// </summary>
    public bool RemoveTab(int index)
    {
        if (index < 0 || index >= _items.Count)
            return false;

        MacTabStripItem item = _items[index];
        var closingArgs = new MacTabClosingEventArgs(item, index);
        TabClosing?.Invoke(closingArgs);
        if (closingArgs.Cancel)
            return false;

        int currentIndex = _items.IndexOf(item);
        if (currentIndex < 0)
            return false;

        int previousSelectedIndex = _selectedIndex;
        MacTabStripItem? previousSelectedItem = SelectedItem;

        item.Changed -= OnItemChanged;
        _items.RemoveAt(currentIndex);

        // Clear interactive drag/hover/press indices safely
        CancelDragState(invalidate: false);
        _hoveredTabIndex = -1;
        _hoveredCloseIndex = -1;
        _pressedTabIndex = -1;
        _pressedCloseIndex = -1;
        _middlePressedTabIndex = -1;

        if (_items.Count == 0)
        {
            _selectedIndex = -1;
            _scrollStartUnpinnedIndex = 0;
        }
        else if (currentIndex < _selectedIndex)
        {
            _selectedIndex--;
        }
        else if (currentIndex == _selectedIndex)
        {
            int fallback = Math.Min(currentIndex, _items.Count - 1);
            if (!_items[fallback].IsEnabled)
            {
                int enabledFallback = FindNearestEnabledTab(fallback);
                if (enabledFallback >= 0)
                    fallback = enabledFallback;
            }
            _selectedIndex = fallback;
            _ensureSelectedVisiblePending = true;
        }

        _layoutDirty = true;
        RelayoutIfArranged();
        InvalidateMeasure();
        InvalidateVisual();

        TabClosed?.Invoke(item);

        MacTabStripItem? nextSelectedItem = SelectedItem;
        bool indexChanged = _selectedIndex != previousSelectedIndex;
        bool itemChanged = !ReferenceEquals(nextSelectedItem, previousSelectedItem);
        if (indexChanged || itemChanged)
        {
            SelectionChanged?.Invoke(_selectedIndex);
            if (itemChanged)
                SelectedItemChanged?.Invoke(nextSelectedItem);
        }

        return true;
    }

    /// <summary>
    /// Attempts to close and remove <paramref name="item"/> via <see cref="RemoveTab(int)"/>.
    /// </summary>
    public bool RemoveTab(MacTabStripItem item)
    {
        if (item == null)
            return false;

        int index = _items.IndexOf(item);
        return index >= 0 && RemoveTab(index);
    }

    /// <summary>
    /// Removes all tabs immediately, resets selection and scroll state, and closes any active overflow menu.
    /// </summary>
    public void ClearTabs()
    {
        if (_items.Count == 0)
            return;

        bool hadSelection = _selectedIndex >= 0;

        CloseOverflowMenu();
        CancelDragState(invalidate: false);

        for (int i = 0; i < _items.Count; i++)
            _items[i].Changed -= OnItemChanged;

        _items.Clear();
        _visibleSlots.Clear();
        _overflowItems.Clear();
        _selectedIndex = -1;
        _scrollStartUnpinnedIndex = 0;
        _lastVisibleUnpinnedCount = 0;
        _isOverflowVisible = false;
        _hoveredTabIndex = -1;
        _hoveredCloseIndex = -1;
        _pressedTabIndex = -1;
        _pressedCloseIndex = -1;
        _middlePressedTabIndex = -1;
        _layoutDirty = true;

        RelayoutIfArranged();
        InvalidateMeasure();
        InvalidateVisual();

        if (hadSelection)
        {
            SelectionChanged?.Invoke(-1);
            SelectedItemChanged?.Invoke(null);
        }
    }

    /// <summary>
    /// Moves the tab at <paramref name="fromIndex"/> to <paramref name="toIndex"/> while keeping pinned tabs grouped
    /// at the start of the strip. Raises <see cref="TabReordered"/> when the tab's effective position changes.
    /// </summary>
    public bool MoveTab(int fromIndex, int toIndex)
    {
        if (fromIndex < 0 || fromIndex >= _items.Count || toIndex < 0 || toIndex >= _items.Count)
            return false;

        MacTabStripItem item = _items[fromIndex];
        int pinnedCount = CountPinnedTabs();

        int clampedTo = item.IsPinned
            ? MathHelper.Clamp(toIndex, 0, Math.Max(0, pinnedCount - 1))
            : MathHelper.Clamp(toIndex, pinnedCount, _items.Count - 1);

        if (clampedTo == fromIndex)
            return false;

        _items.RemoveAt(fromIndex);
        _items.Insert(clampedTo, item);

        if (_selectedIndex == fromIndex)
        {
            _selectedIndex = clampedTo;
        }
        else if (fromIndex < _selectedIndex && _selectedIndex <= clampedTo)
        {
            _selectedIndex--;
        }
        else if (clampedTo <= _selectedIndex && _selectedIndex < fromIndex)
        {
            _selectedIndex++;
        }

        _ensureSelectedVisiblePending = true;
        _layoutDirty = true;
        RelayoutIfArranged();
        InvalidateVisual();

        TabReordered?.Invoke(item, fromIndex, clampedTo);
        return true;
    }

    /// <summary>
    /// Returns the arranged bounding rectangle of the visible tab at <paramref name="index"/>,
    /// or <see cref="MacRect.Empty"/> when the index is invalid or currently hidden in overflow.
    /// </summary>
    public MacRect GetTabBounds(int index)
    {
        EnsureLayoutUpToDate();
        return GetTabBoundsInternal(index);
    }

    /// <summary>
    /// Returns the close <c>×</c> button bounding rectangle of the visible tab at <paramref name="index"/>,
    /// or <see cref="MacRect.Empty"/> when the tab is pinned, non-closable, or hidden in overflow.
    /// </summary>
    public MacRect GetCloseButtonBounds(int index)
    {
        EnsureLayoutUpToDate();
        return GetCloseButtonBoundsInternal(index);
    }

    /// <summary>
    /// Builds a checkmarked <see cref="MacContextMenu"/> listing every currently overflowed/hidden tab.
    /// Activating any menu item selects that tab and brings it into view.
    /// </summary>
    public MacContextMenu BuildOverflowMenu()
    {
        EnsureLayoutUpToDate();

        var menu = new MacContextMenu
        {
            LocalTheme = LocalTheme
        };

        MacTabStripItem? activeItem = SelectedItem;
        for (int i = 0; i < _overflowItems.Count; i++)
        {
            MacTabStripItem tab = _overflowItems[i];
            MacTabStripItem capturedTab = tab;
            string? trailingHint = !string.IsNullOrWhiteSpace(tab.BadgeText)
                ? tab.BadgeText
                : (tab.IsDirty ? "\u2022" : null);

            MacMenuItem menuItem = menu.AddItem(
                title: tab.Title,
                onClick: () => SelectAndRevealTab(capturedTab),
                shortcutText: trailingHint,
                icon: tab.Icon ?? MacIconGlyph.None,
                isDestructive: false,
                isChecked: ReferenceEquals(tab, activeItem),
                isEnabled: tab.IsEnabled,
                id: tab.Id);
            menuItem.Tag = tab;
        }

        return menu;
    }

    /// <inheritdoc />
    public override string? ResolveTooltipText(MacPoint windowPoint, out string? shortcut)
    {
        MacPoint localPoint = PointFromWindow(windowPoint);
        EnsureLayoutUpToDate();

        int tabIndex = HitTestTab(localPoint);
        if (tabIndex >= 0 && tabIndex < _items.Count)
        {
            shortcut = null;
            MacTabStripItem tab = _items[tabIndex];
            if (!string.IsNullOrWhiteSpace(tab.Tooltip))
                return tab.Tooltip;
            return !string.IsNullOrWhiteSpace(tab.Title) ? tab.Title : null;
        }

        if (_showAddButton && !_addButtonBounds.IsEmpty && _addButtonBounds.Contains(localPoint))
        {
            shortcut = "Ctrl+T";
            return MacLocalization.Current.Pick("新建标签页", "New Tab");
        }

        if (_isOverflowVisible && !_overflowButtonBounds.IsEmpty && _overflowButtonBounds.Contains(localPoint))
        {
            shortcut = null;
            return MacLocalization.Current.Pick("更多标签页", "More Tabs");
        }

        return base.ResolveTooltipText(windowPoint, out shortcut);
    }

    /// <inheritdoc />
    public override MacAccessibilityRole GetAccessibilityRole() => MacAccessibilityRole.Tab;

    /// <inheritdoc />
    public override string GetAccessibilityName() =>
        !string.IsNullOrEmpty(AccessibilityName)
            ? AccessibilityName!
            : (!string.IsNullOrEmpty(Name) ? Name! : "Tab Strip");

    /// <inheritdoc />
    public override string? GetAccessibilityValue() => SelectedItem?.Title;

    /// <inheritdoc />
    public override void OnPointerMoved(MacPointerEventArgs e)
    {
        if (e == null || !IsEnabled)
            return;

        EnsureLayoutUpToDate();

        if (_pointerDownOnTab && _dragSourceIndex >= 0 && _dragSourceIndex < _items.Count)
        {
            _dragCurrentPoint = e.Position;
            float dx = e.Position.X - _dragStartPoint.X;
            float dy = e.Position.Y - _dragStartPoint.Y;
            bool tearOffNow = _allowTearOff && Math.Abs(dy) >= _tearOffThreshold;

            if (!_isDraggingTab && ((_allowTabReorder && Math.Abs(dx) > DragReorderThreshold) || tearOffNow))
            {
                _isDraggingTab = true;
            }

            if (_isDraggingTab)
            {
                _isTearOffCandidate = tearOffNow;
                if (_isTearOffCandidate)
                {
                    _dragInsertionIndex = -1;
                    Cursor = MacCursorType.Move;
                }
                else if (_allowTabReorder)
                {
                    _dragInsertionIndex = ComputeInsertionSlot(e.Position.X, _dragSourceIndex);
                    Cursor = MacCursorType.Grabbing;
                }
                else
                {
                    _dragInsertionIndex = -1;
                    Cursor = MacCursorType.Grabbing;
                }

                e.Handled = true;
                InvalidateVisual();
                return;
            }
        }

        bool overAdd = _showAddButton && !_addButtonBounds.IsEmpty && _addButtonBounds.Contains(e.Position);
        bool overOverflow = _isOverflowVisible && !_overflowButtonBounds.IsEmpty && _overflowButtonBounds.Contains(e.Position);
        int closeIdx = (!overAdd && !overOverflow) ? HitTestCloseButton(e.Position) : -1;
        int tabIdx = (!overAdd && !overOverflow) ? HitTestTab(e.Position) : -1;

        bool interactive = overAdd ||
                           overOverflow ||
                           (closeIdx >= 0 && _items[closeIdx].IsEnabled) ||
                           (tabIdx >= 0 && _items[tabIdx].IsEnabled);
        Cursor = interactive ? MacCursorType.Hand : MacCursorType.Arrow;

        if (_hoveredAddButton != overAdd ||
            _hoveredOverflowButton != overOverflow ||
            _hoveredCloseIndex != closeIdx ||
            _hoveredTabIndex != tabIdx)
        {
            _hoveredAddButton = overAdd;
            _hoveredOverflowButton = overOverflow;
            _hoveredCloseIndex = closeIdx;
            _hoveredTabIndex = tabIdx;
            InvalidateVisual();
        }
    }

    /// <inheritdoc />
    public override void OnPointerExited(MacPointerEventArgs e)
    {
        if (_pointerDownOnTab || _isDraggingTab)
            return;

        bool changed = _hoveredTabIndex != -1 ||
                       _hoveredCloseIndex != -1 ||
                       _hoveredAddButton ||
                       _hoveredOverflowButton;

        _hoveredTabIndex = -1;
        _hoveredCloseIndex = -1;
        _hoveredAddButton = false;
        _hoveredOverflowButton = false;
        Cursor = MacCursorType.Arrow;

        if (changed)
            InvalidateVisual();
    }

    /// <inheritdoc />
    public override void OnPointerPressed(MacPointerEventArgs e)
    {
        if (e == null || !IsEnabled)
            return;

        EnsureLayoutUpToDate();

        if (e.Button == MacPointerButton.Middle)
        {
            int middleIdx = HitTestTab(e.Position);
            if (middleIdx >= 0 && middleIdx < _items.Count && _items[middleIdx].IsEnabled && _items[middleIdx].IsClosable)
            {
                _middlePressedTabIndex = middleIdx;
                e.Handled = true;
                RemoveTab(middleIdx);
            }
            return;
        }

        if (e.Button != MacPointerButton.Left)
            return;

        if (_showAddButton && !_addButtonBounds.IsEmpty && _addButtonBounds.Contains(e.Position))
        {
            _pressedAddButton = true;
            e.Handled = true;
            InvalidateVisual();
            return;
        }

        if (_isOverflowVisible && !_overflowButtonBounds.IsEmpty && _overflowButtonBounds.Contains(e.Position))
        {
            _pressedOverflowButton = true;
            e.Handled = true;
            InvalidateVisual();
            return;
        }

        int closeIdx = HitTestCloseButton(e.Position);
        if (closeIdx >= 0 && closeIdx < _items.Count && _items[closeIdx].IsEnabled && _items[closeIdx].IsClosable)
        {
            _pressedCloseIndex = closeIdx;
            e.Handled = true;
            InvalidateVisual();
            return;
        }

        int tabIdx = HitTestTab(e.Position);
        if (tabIdx >= 0 && tabIdx < _items.Count && _items[tabIdx].IsEnabled)
        {
            SelectTabCore(tabIdx, ensureVisible: true);

            _pressedTabIndex = tabIdx;
            _pointerDownOnTab = true;
            _dragSourceIndex = tabIdx;
            _dragStartPoint = e.Position;
            _dragCurrentPoint = e.Position;

            MacRect tabBounds = GetTabBoundsInternal(tabIdx);
            _dragGrabOffsetX = !tabBounds.IsEmpty ? e.Position.X - tabBounds.Left : 0f;
            _isDraggingTab = false;
            _isTearOffCandidate = false;
            _dragInsertionIndex = -1;

            e.Handled = true;
            InvalidateVisual();
        }
    }

    /// <inheritdoc />
    public override void OnPointerReleased(MacPointerEventArgs e)
    {
        if (e == null || !IsEnabled)
            return;

        EnsureLayoutUpToDate();

        if (e.Button == MacPointerButton.Middle)
        {
            if (_middlePressedTabIndex != -1)
            {
                _middlePressedTabIndex = -1;
                e.Handled = true;
            }
            return;
        }

        if (e.Button != MacPointerButton.Left)
            return;

        if (_pressedAddButton)
        {
            _pressedAddButton = false;
            e.Handled = true;
            InvalidateVisual();

            if (_showAddButton && !_addButtonBounds.IsEmpty && _addButtonBounds.Contains(e.Position))
                AddTabRequested?.Invoke();
            return;
        }

        if (_pressedOverflowButton)
        {
            _pressedOverflowButton = false;
            e.Handled = true;
            InvalidateVisual();

            if (_isOverflowVisible && !_overflowButtonBounds.IsEmpty && _overflowButtonBounds.Contains(e.Position))
                OpenOverflowMenu();
            return;
        }

        if (_pressedCloseIndex >= 0)
        {
            int closeIdx = _pressedCloseIndex;
            _pressedCloseIndex = -1;
            e.Handled = true;
            InvalidateVisual();

            if (closeIdx < _items.Count && HitTestCloseButton(e.Position) == closeIdx)
                RemoveTab(closeIdx);
            return;
        }

        if (_pointerDownOnTab)
        {
            int sourceIndex = _dragSourceIndex;
            bool wasDragging = _isDraggingTab;
            MacPoint dragStart = _dragStartPoint;
            int lastInsertSlot = _dragInsertionIndex;

            float dy = e.Position.Y - dragStart.Y;
            bool shouldTearOff = _allowTearOff && Math.Abs(dy) >= _tearOffThreshold;

            CancelDragState(invalidate: false);
            e.Handled = true;
            InvalidateVisual();

            if (sourceIndex >= 0 && sourceIndex < _items.Count)
            {
                if (shouldTearOff)
                {
                    TabTearOffRequested?.Invoke(_items[sourceIndex], e.Position);
                }
                else if (wasDragging && _allowTabReorder)
                {
                    int insertSlot = ComputeInsertionSlot(e.Position.X, sourceIndex);
                    if (insertSlot < 0)
                        insertSlot = lastInsertSlot;

                    if (insertSlot >= 0)
                    {
                        int targetIndex = ResolveMoveTargetIndex(sourceIndex, insertSlot);
                        if (targetIndex != sourceIndex)
                            MoveTab(sourceIndex, targetIndex);
                    }
                }
            }
        }
    }

    /// <inheritdoc />
    public override void OnPointerCaptureLost()
    {
        base.OnPointerCaptureLost();

        bool changed =
            _pressedTabIndex != -1 ||
            _pressedCloseIndex != -1 ||
            _pressedAddButton ||
            _pressedOverflowButton ||
            _middlePressedTabIndex != -1 ||
            _pointerDownOnTab ||
            _isDraggingTab ||
            _isTearOffCandidate ||
            _dragSourceIndex != -1 ||
            _dragInsertionIndex != -1;

        _pressedTabIndex = -1;
        _pressedCloseIndex = -1;
        _pressedAddButton = false;
        _pressedOverflowButton = false;
        _middlePressedTabIndex = -1;
        _pointerDownOnTab = false;
        _isDraggingTab = false;
        _isTearOffCandidate = false;
        _dragSourceIndex = -1;
        _dragInsertionIndex = -1;
        Cursor = MacCursorType.Arrow;

        if (changed)
            InvalidateVisual();
    }

    /// <inheritdoc />
    public override void OnScrollWheel(MacScrollEventArgs e)
    {
        if (e == null || e.Handled || !IsEnabled)
            return;

        EnsureLayoutUpToDate();
        if (!_isOverflowVisible)
            return;

        int pinnedCount = CountPinnedTabs();
        int unpinnedCount = _items.Count - pinnedCount;
        int maxStart = Math.Max(0, unpinnedCount - Math.Max(1, _lastVisibleUnpinnedCount));
        if (maxStart <= 0)
            return;

        float primaryDelta = Math.Abs(e.DeltaX) > 0.001f ? e.DeltaX : e.DeltaY;
        if (Math.Abs(primaryDelta) < 0.001f)
            return;

        int step = primaryDelta > 0f ? -1 : 1;
        int nextStart = MathHelper.Clamp(_scrollStartUnpinnedIndex + step, 0, maxStart);
        if (nextStart != _scrollStartUnpinnedIndex)
        {
            _scrollStartUnpinnedIndex = nextStart;
            _ensureSelectedVisiblePending = false;
            _layoutDirty = true;
            RelayoutIfArranged();
            InvalidateVisual();
        }

        e.Handled = true;
    }

    /// <inheritdoc />
    public override void OnKeyDown(MacKeyEventArgs e)
    {
        if (e == null || e.Handled || !IsEnabled)
            return;

        if (e.Key == MacKey.Escape)
        {
            if (_pointerDownOnTab || _isDraggingTab)
            {
                CancelDragState(invalidate: true);
                e.Handled = true;
                return;
            }

            if (_activeOverflowMenu != null && _activeOverflowMenu.IsOpen)
            {
                CloseOverflowMenu();
                e.Handled = true;
                return;
            }
        }

        bool hasPrimaryMod = (e.Modifiers & (MacKeyModifiers.Control | MacKeyModifiers.Meta)) != 0;
        bool noAlt = (e.Modifiers & MacKeyModifiers.Alt) == 0;

        if (hasPrimaryMod && noAlt)
        {
            if (e.Key == MacKey.W)
            {
                if (_selectedIndex >= 0 &&
                    _selectedIndex < _items.Count &&
                    _items[_selectedIndex].IsEnabled &&
                    _items[_selectedIndex].IsClosable)
                {
                    RemoveTab(_selectedIndex);
                    e.Handled = true;
                }
                return;
            }

            if (e.Key == MacKey.T)
            {
                AddTabRequested?.Invoke();
                e.Handled = true;
                return;
            }
        }

        if (_items.Count == 0)
            return;

        switch (e.Key)
        {
            case MacKey.Left:
            {
                int target = FindAdjacentEnabledTab(_selectedIndex < 0 ? _items.Count : _selectedIndex, -1);
                if (target >= 0)
                    SelectTabCore(target, ensureVisible: true);
                e.Handled = true;
                break;
            }

            case MacKey.Right:
            {
                int target = FindAdjacentEnabledTab(_selectedIndex, +1);
                if (target >= 0)
                    SelectTabCore(target, ensureVisible: true);
                e.Handled = true;
                break;
            }

            case MacKey.Home:
            {
                int target = FindAdjacentEnabledTab(-1, +1);
                if (target >= 0)
                    SelectTabCore(target, ensureVisible: true);
                e.Handled = true;
                break;
            }

            case MacKey.End:
            {
                int target = FindAdjacentEnabledTab(_items.Count, -1);
                if (target >= 0)
                    SelectTabCore(target, ensureVisible: true);
                e.Handled = true;
                break;
            }
        }
    }

    /// <inheritdoc />
    protected override void OnDetachedFromVisualTree()
    {
        CloseOverflowMenu();
        CancelDragState(invalidate: false);
        _hoveredTabIndex = -1;
        _hoveredCloseIndex = -1;
        _hoveredAddButton = false;
        _hoveredOverflowButton = false;
        _pressedTabIndex = -1;
        _pressedCloseIndex = -1;
        _pressedAddButton = false;
        _pressedOverflowButton = false;
        _middlePressedTabIndex = -1;
        Cursor = MacCursorType.Arrow;
        base.OnDetachedFromVisualTree();
    }

    /// <inheritdoc />
    protected override MacSize MeasureOverride(MacSize availableSize)
    {
        MacTheme theme = EffectiveTheme;
        float defaultHeight = theme.IsLiquidGlass ? GlassStripHeight : ClassicStripHeight;
        float tabGap = theme.IsLiquidGlass ? 4f : 2f;
        float utilitySize = Math.Min(26f, Math.Max(20f, defaultHeight - 8f));

        int pinnedCount = CountPinnedTabs();
        int unpinnedCount = _items.Count - pinnedCount;

        float desiredTabsW = 0f;
        if (pinnedCount > 0)
            desiredTabsW += pinnedCount * _pinnedTabWidth + (pinnedCount - 1) * tabGap;

        if (pinnedCount > 0 && unpinnedCount > 0)
            desiredTabsW += tabGap + 4f;

        if (unpinnedCount > 0)
        {
            MacTextStyle titleStyle = theme.Typography.Body with
            {
                FontSize = 12.2f,
                Weight = MacFontWeight.SemiBold
            };

            for (int i = pinnedCount; i < _items.Count; i++)
            {
                if (i > pinnedCount)
                    desiredTabsW += tabGap;

                MacTabStripItem tab = _items[i];
                float textW = MacTextMetrics.MeasureSingleLineWidth(tab.Title, titleStyle);
                float extras = 20f; // horizontal padding inside tab pill
                if (tab.Icon.HasValue && tab.Icon.Value != MacIconGlyph.None)
                    extras += 19.5f;
                if (tab.IsClosable)
                    extras += CloseButtonSize + 6f;
                else if (tab.IsDirty)
                    extras += 12f;
                if (!string.IsNullOrWhiteSpace(tab.BadgeText))
                    extras += 26f;

                float tabW = MathHelper.Clamp(textW + extras, _minTabWidth, _maxTabWidth);
                desiredTabsW += tabW;
            }
        }

        float utilityW = _showAddButton ? (utilitySize + UtilityGap) : 0f;
        float desiredW = StripHorizontalPadding * 2f + desiredTabsW + utilityW + Padding.Horizontal;
        desiredW = Math.Max(desiredW, StripHorizontalPadding * 2f + utilitySize + Padding.Horizontal);

        if (!float.IsInfinity(availableSize.Width) && !float.IsNaN(availableSize.Width))
            desiredW = Math.Min(availableSize.Width, desiredW);

        float desiredH = defaultHeight + Padding.Vertical;
        return new MacSize(desiredW, desiredH);
    }

    /// <inheritdoc />
    protected override void ArrangeOverride(MacRect bounds)
    {
        base.ArrangeOverride(bounds);
        ComputeLayout(bounds);
    }

    /// <inheritdoc />
    protected override void OnRender(IMacCanvas canvas)
    {
        if (Bounds.IsEmpty)
            return;

        EnsureLayoutUpToDate();
        MacTheme theme = EffectiveTheme;

        // 1. Strip track background & bottom hairline border
        RenderStripChrome(canvas, theme);

        // 2. Focus ring when keyboard focused
        if (IsFocused && IsEnabled)
        {
            DrawFocusRing(canvas, Bounds.Deflate(1f), theme.IsLiquidGlass ? 8f : 5f);
        }

        // 3. Tabs & hairline separators clipped cleanly inside the strip
        MacRect clipBounds = Bounds.Deflate(Padding);
        if (!clipBounds.IsEmpty)
        {
            canvas.Save();
            try
            {
                canvas.ClipRect(clipBounds);
                RenderVisibleTabs(canvas, theme);
            }
            finally
            {
                canvas.Restore();
            }
        }

        // 4. Trailing overflow (») and add (+) utility buttons
        if (_isOverflowVisible && !_overflowButtonBounds.IsEmpty)
        {
            RenderUtilityButton(
                canvas,
                theme,
                _overflowButtonBounds,
                MacIconGlyph.ChevronsRight,
                _hoveredOverflowButton,
                _pressedOverflowButton || (_activeOverflowMenu != null && _activeOverflowMenu.IsOpen));
        }

        if (_showAddButton && !_addButtonBounds.IsEmpty)
        {
            RenderUtilityButton(
                canvas,
                theme,
                _addButtonBounds,
                MacIconGlyph.Plus,
                _hoveredAddButton,
                _pressedAddButton);
        }

        // 5. Drag-reorder accent insertion bar & floating ghost tab (rendered topmost)
        if (_isDraggingTab && _dragSourceIndex >= 0 && _dragSourceIndex < _items.Count)
        {
            RenderDragOverlay(canvas, theme);
        }
    }

    private void RenderStripChrome(IMacCanvas canvas, MacTheme theme)
    {
        if (theme.IsLiquidGlass)
        {
            canvas.DrawBackdropBlur(Bounds, MacCornerRadius.Zero, theme.SidebarGlass, squircle: false);

            MacColor subtleTint = theme.IsDark
                ? MacColor.FromRgba(255, 255, 255, 0.03)
                : MacColor.FromRgba(0, 0, 0, 0.02);
            canvas.DrawRect(Bounds, new MacSolidBrush(ApplyElementOpacity(subtleTint)));
        }
        else
        {
            MacColor stripBg = theme.IsDark
                ? MacColor.FromHex("#242426")
                : MacColor.FromHex("#E8E8ED");
            canvas.DrawRect(Bounds, new MacSolidBrush(ApplyElementOpacity(stripBg)));
        }

        canvas.DrawLine(
            new MacPoint(Bounds.Left, Bounds.Bottom - 0.5f),
            new MacPoint(Bounds.Right, Bounds.Bottom - 0.5f),
            ApplyElementOpacity(theme.SeparatorColor),
            1f,
            roundCap: false);
    }

    private void RenderVisibleTabs(IMacCanvas canvas, MacTheme theme)
    {
        int pinnedCount = CountPinnedTabs();

        // First pass: crisp vertical hairline dividers between adjacent inactive tabs and between pinned/unpinned groups
        for (int s = 1; s < _visibleSlots.Count; s++)
        {
            TabLayoutSlot prev = _visibleSlots[s - 1];
            TabLayoutSlot curr = _visibleSlots[s];

            bool isPinnedBoundary = prev.ItemIndex < pinnedCount && curr.ItemIndex >= pinnedCount;

            if (isPinnedBoundary)
            {
                float dividerX = (prev.TabBounds.Right + curr.TabBounds.Left) * 0.5f;
                canvas.DrawLine(
                    new MacPoint(dividerX, curr.TabBounds.Top + 4f),
                    new MacPoint(dividerX, curr.TabBounds.Bottom - 4f),
                    ApplyElementOpacity(theme.BorderMid),
                    1f,
                    roundCap: true);
                continue;
            }

            bool prevElevated = prev.ItemIndex == _selectedIndex ||
                                prev.ItemIndex == _hoveredTabIndex ||
                                (_isDraggingTab && prev.ItemIndex == _dragSourceIndex);
            bool currElevated = curr.ItemIndex == _selectedIndex ||
                                curr.ItemIndex == _hoveredTabIndex ||
                                (_isDraggingTab && curr.ItemIndex == _dragSourceIndex);

            if (!prevElevated && !currElevated)
            {
                float sepX = (prev.TabBounds.Right + curr.TabBounds.Left) * 0.5f;
                canvas.DrawLine(
                    new MacPoint(sepX, curr.TabBounds.Top + 6f),
                    new MacPoint(sepX, curr.TabBounds.Bottom - 6f),
                    ApplyElementOpacity(theme.SeparatorColor),
                    1f,
                    roundCap: true);
            }
        }

        // Second pass: tab pills and interior content
        for (int s = 0; s < _visibleSlots.Count; s++)
        {
            TabLayoutSlot slot = _visibleSlots[s];
            int idx = slot.ItemIndex;
            if (idx < 0 || idx >= _items.Count)
                continue;

            MacTabStripItem item = _items[idx];
            MacRect tabRect = slot.TabBounds;
            if (tabRect.IsEmpty)
                continue;

            if (_isDraggingTab && idx == _dragSourceIndex)
            {
                // Recessed slot placeholder while ghost tab floats above
                float phRadius = GetTabCornerRadius(theme, tabRect);
                MacColor placeholderBg = theme.IsDark
                    ? MacColor.FromRgba(255, 255, 255, 0.05)
                    : MacColor.FromRgba(0, 0, 0, 0.04);
                MacColor placeholderStroke = theme.IsDark
                    ? MacColor.FromRgba(255, 255, 255, 0.12)
                    : MacColor.FromRgba(0, 0, 0, 0.10);

                canvas.DrawRoundRect(
                    tabRect,
                    new MacCornerRadius(phRadius),
                    new MacSolidBrush(ApplyElementOpacity(placeholderBg)),
                    stroke: ApplyElementOpacity(placeholderStroke),
                    strokeWidth: 0.75f,
                    squircle: true);
                continue;
            }

            bool isActive = idx == _selectedIndex;
            bool isHovered = idx == _hoveredTabIndex && item.IsEnabled;
            bool isPressed = idx == _pressedTabIndex && item.IsEnabled;
            bool isCloseHovered = idx == _hoveredCloseIndex && item.IsEnabled;
            bool isClosePressed = idx == _pressedCloseIndex && item.IsEnabled;

            RenderTabSurfaceAndContent(
                canvas,
                theme,
                item,
                tabRect,
                slot.CloseBounds,
                isActive,
                isHovered,
                isPressed,
                isCloseHovered,
                isClosePressed,
                isGhost: false,
                isTearOffGhost: false);
        }
    }

    private void RenderTabSurfaceAndContent(
        IMacCanvas canvas,
        MacTheme theme,
        MacTabStripItem item,
        MacRect tabRect,
        MacRect closeRect,
        bool isActive,
        bool isHovered,
        bool isPressed,
        bool isCloseHovered,
        bool isClosePressed,
        bool isGhost,
        bool isTearOffGhost)
    {
        float radius = GetTabCornerRadius(theme, tabRect);
        MacCornerRadius corner = new(radius);
        float itemOpacity = item.IsEnabled ? 1f : 0.45f;

        if (isActive || isGhost)
        {
            MacBoxShadow shadow = isGhost
                ? new MacBoxShadow(0f, isTearOffGhost ? 6f : 3f, isTearOffGhost ? 16f : 8f, 0f, MacColor.FromRgba(0, 0, 0, theme.IsDark ? 0.50 : 0.22))
                : new MacBoxShadow(0f, 1f, 3.5f, 0f, MacColor.FromRgba(0, 0, 0, theme.IsDark ? 0.36 : 0.11));
            canvas.DrawShadow(tabRect, corner, shadow, squircle: true);

            if (theme.IsLiquidGlass)
            {
                MacColor glassFill = theme.IsDark
                    ? MacColor.FromRgba(255, 255, 255, isGhost ? 0.24 : 0.19)
                    : MacColor.FromRgba(255, 255, 255, isGhost ? 0.94 : 0.90);
                MacColor glassBorder = isTearOffGhost
                    ? theme.AccentColor.WithOpacity(0.85)
                    : theme.IsDark
                        ? MacColor.FromRgba(255, 255, 255, 0.28)
                        : MacColor.FromRgba(255, 255, 255, 0.96);

                canvas.DrawRoundRect(
                    tabRect,
                    corner,
                    new MacSolidBrush(ApplyItemOpacity(glassFill, itemOpacity)),
                    stroke: ApplyItemOpacity(glassBorder, itemOpacity),
                    strokeWidth: isTearOffGhost ? 1.25f : 0.85f,
                    squircle: true);

                if (tabRect.Width > radius * 2f)
                {
                    float rimInset = Math.Min(radius, tabRect.Width * 0.25f);
                    MacColor topRim = theme.IsDark
                        ? MacColor.FromRgba(255, 255, 255, 0.26)
                        : MacColor.FromRgba(255, 255, 255, 0.98);
                    canvas.DrawLine(
                        new MacPoint(tabRect.Left + rimInset, tabRect.Top + 0.8f),
                        new MacPoint(tabRect.Right - rimInset, tabRect.Top + 0.8f),
                        ApplyItemOpacity(topRim, itemOpacity),
                        0.9f,
                        roundCap: true);
                }
            }
            else
            {
                MacColor topFill = theme.IsDark ? MacColor.FromHex("#3C3C40") : MacColor.White;
                MacColor bottomFill = theme.IsDark ? MacColor.FromHex("#333336") : MacColor.FromHex("#FAFAFC");
                MacColor border = isTearOffGhost
                    ? theme.AccentColor.WithOpacity(0.85)
                    : theme.IsDark
                        ? MacColor.FromRgba(255, 255, 255, 0.14)
                        : MacColor.FromRgba(0, 0, 0, 0.09);

                canvas.DrawRoundRect(
                    tabRect,
                    corner,
                    MacLinearGradientBrush.Vertical(
                        ApplyItemOpacity(topFill, itemOpacity),
                        ApplyItemOpacity(bottomFill, itemOpacity)),
                    stroke: ApplyItemOpacity(border, itemOpacity),
                    strokeWidth: isTearOffGhost ? 1.25f : 0.85f,
                    squircle: true);

                if (theme.IsDark && tabRect.Width > radius * 2f)
                {
                    float rimInset = Math.Min(radius, tabRect.Width * 0.25f);
                    canvas.DrawLine(
                        new MacPoint(tabRect.Left + rimInset, tabRect.Top + 0.8f),
                        new MacPoint(tabRect.Right - rimInset, tabRect.Top + 0.8f),
                        ApplyItemOpacity(MacColor.FromRgba(255, 255, 255, 0.14), itemOpacity),
                        0.85f,
                        roundCap: true);
                }
            }
        }
        else if (isHovered || isPressed)
        {
            MacColor hoverBg;
            if (theme.IsLiquidGlass)
            {
                hoverBg = theme.IsDark
                    ? MacColor.FromRgba(255, 255, 255, isPressed ? 0.14 : 0.085)
                    : MacColor.FromRgba(0, 0, 0, isPressed ? 0.095 : 0.05);
            }
            else
            {
                hoverBg = theme.IsDark
                    ? MacColor.FromRgba(255, 255, 255, isPressed ? 0.12 : 0.065)
                    : MacColor.FromRgba(0, 0, 0, isPressed ? 0.085 : 0.045);
            }

            canvas.DrawRoundRect(
                tabRect,
                corner,
                new MacSolidBrush(ApplyItemOpacity(hoverBg, itemOpacity)),
                squircle: true);
        }

        if (item.IsPinned)
        {
            RenderPinnedTabContent(canvas, theme, item, tabRect, isActive || isGhost, isHovered, itemOpacity);
            return;
        }

        RenderRegularTabContent(
            canvas,
            theme,
            item,
            tabRect,
            closeRect,
            isActive || isGhost,
            isHovered,
            isCloseHovered,
            isClosePressed,
            itemOpacity);
    }

    private void RenderPinnedTabContent(
        IMacCanvas canvas,
        MacTheme theme,
        MacTabStripItem item,
        MacRect tabRect,
        bool isActive,
        bool isHovered,
        float itemOpacity)
    {
        MacColor fg = isActive
            ? theme.AccentColor
            : isHovered
                ? theme.LabelColor
                : theme.SecondaryLabelColor;

        if (item.Icon.HasValue && item.Icon.Value != MacIconGlyph.None)
        {
            const float iconSize = 14f;
            MacRect iconRect = new(
                tabRect.CenterX - iconSize * 0.5f,
                tabRect.CenterY - iconSize * 0.5f,
                iconSize,
                iconSize);
            MacGlyphPaths.DrawGlyph(canvas, item.Icon.Value, iconRect, ApplyItemOpacity(fg, itemOpacity), 1.6f);
        }
        else if (!string.IsNullOrWhiteSpace(item.Title))
        {
            string monogram = item.Title.Trim().Substring(0, 1).ToUpperInvariant();
            MacTextStyle monoStyle = theme.Typography.Body with
            {
                FontSize = 12f,
                Weight = isActive ? MacFontWeight.SemiBold : MacFontWeight.Medium,
                Color = ApplyItemOpacity(isActive ? theme.LabelColor : fg, itemOpacity),
                Alignment = MacTextAlignment.Center,
                VerticalAlignment = MacVerticalAlignment.Center,
                Trimming = MacTextTrimming.None
            };
            canvas.DrawText(monogram, tabRect, monoStyle);
        }
        else
        {
            const float pinSize = 13f;
            MacRect pinRect = new(
                tabRect.CenterX - pinSize * 0.5f,
                tabRect.CenterY - pinSize * 0.5f,
                pinSize,
                pinSize);
            MacGlyphPaths.DrawGlyph(canvas, MacIconGlyph.Pin, pinRect, ApplyItemOpacity(fg, itemOpacity), 1.55f);
        }

        if (item.IsDirty || !string.IsNullOrWhiteSpace(item.BadgeText))
        {
            const float dotSize = 5.5f;
            MacRect dotRect = new(
                tabRect.Right - dotSize - 4f,
                tabRect.Top + 4f,
                dotSize,
                dotSize);
            canvas.DrawEllipse(dotRect, new MacSolidBrush(ApplyItemOpacity(theme.AccentColor, itemOpacity)));
        }
    }

    private void RenderRegularTabContent(
        IMacCanvas canvas,
        MacTheme theme,
        MacTabStripItem item,
        MacRect tabRect,
        MacRect closeRect,
        bool isActive,
        bool isHovered,
        bool isCloseHovered,
        bool isClosePressed,
        float itemOpacity)
    {
        float contentLeft = tabRect.Left + 9f;
        float contentRight = tabRect.Right - 8f;

        bool hasCloseSlot = !closeRect.IsEmpty && item.IsClosable;
        bool showCloseGlyph = hasCloseSlot && item.IsEnabled && (isActive || isHovered || isCloseHovered);
        bool showDirtyInCloseSlot = item.IsDirty && hasCloseSlot && !showCloseGlyph;
        bool showStandaloneDirtyRight = item.IsDirty && !hasCloseSlot;

        if (showCloseGlyph || showDirtyInCloseSlot)
        {
            contentRight = Math.Min(contentRight, closeRect.Left - 4f);
        }
        else if (showStandaloneDirtyRight && tabRect.Width >= 28f)
        {
            const float dotSize = 6f;
            MacRect dotRect = new(
                contentRight - dotSize,
                tabRect.CenterY - dotSize * 0.5f,
                dotSize,
                dotSize);
            MacColor dotColor = isActive ? theme.AccentColor : theme.AccentColor.MultiplyOpacity(0.80);
            canvas.DrawEllipse(dotRect, new MacSolidBrush(ApplyItemOpacity(dotColor, itemOpacity)));
            contentRight = dotRect.Left - 5f;
        }

        // Optional compact capsule badge before close/dirty slot
        if (!string.IsNullOrWhiteSpace(item.BadgeText) && contentRight - contentLeft > 36f)
        {
            string badge = item.BadgeText!.Trim();
            MacTextStyle badgeStyle = theme.Typography.Caption2 with
            {
                FontSize = 10f,
                Weight = MacFontWeight.SemiBold,
                Color = ApplyItemOpacity(isActive ? theme.AccentColor : theme.SecondaryLabelColor, itemOpacity),
                Alignment = MacTextAlignment.Center,
                VerticalAlignment = MacVerticalAlignment.Center,
                Trimming = MacTextTrimming.CharacterEllipsis
            };

            float textW = MacTextMetrics.MeasureSingleLineWidth(badge, badgeStyle);
            float badgeW = MathHelper.Clamp(textW + 10f, 16f, Math.Min(46f, (contentRight - contentLeft) * 0.42f));
            const float badgeH = 15f;
            MacRect badgeRect = new(
                contentRight - badgeW,
                tabRect.CenterY - badgeH * 0.5f,
                badgeW,
                badgeH);

            MacColor badgeBg = isActive
                ? theme.AccentColor.WithOpacity(theme.IsDark ? 0.26 : 0.14)
                : theme.IsDark
                    ? MacColor.FromRgba(255, 255, 255, 0.11)
                    : MacColor.FromRgba(0, 0, 0, 0.075);

            canvas.DrawRoundRect(
                badgeRect,
                new MacCornerRadius(badgeH * 0.5f),
                new MacSolidBrush(ApplyItemOpacity(badgeBg, itemOpacity)),
                squircle: false);
            canvas.DrawText(badge, badgeRect.Deflate(new MacThickness(3f, 0f)), badgeStyle);
            contentRight = badgeRect.Left - 5f;
        }

        // Optional leading icon glyph
        if (item.Icon.HasValue && item.Icon.Value != MacIconGlyph.None && contentLeft + 13.5f <= contentRight)
        {
            const float iconSize = 13.5f;
            MacRect iconRect = new(
                contentLeft,
                tabRect.CenterY - iconSize * 0.5f,
                iconSize,
                iconSize);
            MacColor iconColor = isActive
                ? theme.AccentColor
                : isHovered
                    ? theme.LabelColor
                    : theme.SecondaryLabelColor;
            MacGlyphPaths.DrawGlyph(canvas, item.Icon.Value, iconRect, ApplyItemOpacity(iconColor, itemOpacity), 1.55f);
            contentLeft = iconRect.Right + 6f;
        }

        // Keep dirty indicator visible inline when the close slot displays × on hover/active
        if (item.IsDirty && showCloseGlyph && contentLeft + 10f <= contentRight)
        {
            const float dotSize = 5.5f;
            MacRect dotRect = new(
                contentLeft,
                tabRect.CenterY - dotSize * 0.5f,
                dotSize,
                dotSize);
            canvas.DrawEllipse(dotRect, new MacSolidBrush(ApplyItemOpacity(theme.AccentColor, itemOpacity)));
            contentLeft = dotRect.Right + 5f;
        }

        // Tab title
        float titleWidth = Math.Max(0f, contentRight - contentLeft);
        if (titleWidth > 4f && !string.IsNullOrEmpty(item.Title))
        {
            MacColor titleColor = (isActive || isHovered)
                ? theme.LabelColor
                : theme.SecondaryLabelColor;

            MacTextStyle titleStyle = theme.Typography.Body with
            {
                FontSize = 12.2f,
                Weight = isActive ? MacFontWeight.SemiBold : MacFontWeight.Regular,
                Color = ApplyItemOpacity(titleColor, itemOpacity),
                Alignment = MacTextAlignment.Start,
                VerticalAlignment = MacVerticalAlignment.Center,
                Trimming = MacTextTrimming.CharacterEllipsis
            };

            canvas.DrawText(item.Title, new MacRect(contentLeft, tabRect.Y, titleWidth, tabRect.Height), titleStyle);
        }

        // Close × button or dirty dot inside close slot
        if (showCloseGlyph)
        {
            if (isCloseHovered || isClosePressed)
            {
                MacColor pillBg = theme.IsDark
                    ? MacColor.FromRgba(255, 255, 255, isClosePressed ? 0.25 : 0.15)
                    : MacColor.FromRgba(0, 0, 0, isClosePressed ? 0.17 : 0.095);
                canvas.DrawEllipse(closeRect, new MacSolidBrush(ApplyItemOpacity(pillBg, itemOpacity)));
            }

            MacColor xColor = (isCloseHovered || isClosePressed)
                ? theme.LabelColor
                : theme.SecondaryLabelColor;

            float cx = closeRect.CenterX;
            float cy = closeRect.CenterY;
            const float d = 3.1f;
            MacColor effX = ApplyItemOpacity(xColor, itemOpacity);
            canvas.DrawLine(new MacPoint(cx - d, cy - d), new MacPoint(cx + d, cy + d), effX, 1.35f, roundCap: true);
            canvas.DrawLine(new MacPoint(cx + d, cy - d), new MacPoint(cx - d, cy + d), effX, 1.35f, roundCap: true);
        }
        else if (showDirtyInCloseSlot)
        {
            const float dotSize = 6.5f;
            MacRect dotRect = new(
                closeRect.CenterX - dotSize * 0.5f,
                closeRect.CenterY - dotSize * 0.5f,
                dotSize,
                dotSize);
            MacColor dotColor = isActive ? theme.AccentColor : theme.AccentColor.MultiplyOpacity(0.80);
            canvas.DrawEllipse(dotRect, new MacSolidBrush(ApplyItemOpacity(dotColor, itemOpacity)));
        }
    }

    private void RenderUtilityButton(
        IMacCanvas canvas,
        MacTheme theme,
        MacRect rect,
        MacIconGlyph icon,
        bool isHovered,
        bool isPressed)
    {
        float radius = theme.IsLiquidGlass ? rect.Height * 0.5f : 6f;
        MacCornerRadius corner = new(radius);
        MacButtonChrome.DrawSoftHoverPill(
            canvas,
            rect,
            corner,
            theme,
            isHovered,
            isPressed,
            ApplyElementOpacity,
            squircle: !theme.IsLiquidGlass);

        float iconSize = Math.Min(13.5f, Math.Max(8f, rect.Height - 10f));
        MacRect iconRect = new(
            rect.CenterX - iconSize * 0.5f,
            rect.CenterY - iconSize * 0.5f,
            iconSize,
            iconSize);

        MacColor fg = (isHovered || isPressed)
            ? theme.LabelColor
            : theme.SecondaryLabelColor;
        MacGlyphPaths.DrawGlyph(canvas, icon, iconRect, ApplyElementOpacity(fg), 1.6f);
    }

    private void RenderDragOverlay(IMacCanvas canvas, MacTheme theme)
    {
        // 1. Vertical accent insertion bar when reordering horizontally
        if (!_isTearOffCandidate && _allowTabReorder && _dragInsertionIndex >= 0)
        {
            int targetIndex = ResolveMoveTargetIndex(_dragSourceIndex, _dragInsertionIndex);
            if (targetIndex != _dragSourceIndex && TryGetInsertionBarX(_dragInsertionIndex, out float barX))
            {
                MacRect inner = Bounds.Deflate(Padding);
                float topY = inner.Top + 3f;
                float bottomY = inner.Bottom - 3f;
                MacColor accent = ApplyElementOpacity(theme.AccentColor);

                canvas.DrawLine(
                    new MacPoint(barX, topY + 2f),
                    new MacPoint(barX, bottomY - 2f),
                    accent,
                    2.25f,
                    roundCap: true);

                const float capSize = 4.5f;
                canvas.DrawEllipse(
                    new MacRect(barX - capSize * 0.5f, topY, capSize, capSize),
                    new MacSolidBrush(accent));
                canvas.DrawEllipse(
                    new MacRect(barX - capSize * 0.5f, bottomY - capSize, capSize, capSize),
                    new MacSolidBrush(accent));
            }
        }

        // 2. Floating ghost tab tracking the pointer
        MacRect srcRect = GetTabBoundsInternal(_dragSourceIndex);
        if (srcRect.IsEmpty)
            return;

        MacTabStripItem draggedItem = _items[_dragSourceIndex];
        float ghostX = _dragCurrentPoint.X - _dragGrabOffsetX;
        float ghostY;

        if (_isTearOffCandidate)
        {
            float dy = MathHelper.Clamp(_dragCurrentPoint.Y - _dragStartPoint.Y, -16f, 16f);
            ghostY = srcRect.Y + dy * 0.45f;
        }
        else
        {
            if (!_tabsViewportRect.IsEmpty)
            {
                float minX = _tabsViewportRect.Left - 4f;
                float maxX = Math.Max(minX, _tabsViewportRect.Right - srcRect.Width + 4f);
                ghostX = MathHelper.Clamp(ghostX, minX, maxX);
            }
            ghostY = srcRect.Y - 1f;
        }

        MacRect ghostRect = new(ghostX, ghostY, srcRect.Width, srcRect.Height);
        MacRect ghostCloseRect = ComputeCloseButtonRect(draggedItem, ghostRect);
        float ghostOpacity = _isTearOffCandidate ? 0.78f : 0.90f;

        canvas.SaveLayer(ghostOpacity, ghostRect.Inflate(20f, 20f));
        try
        {
            RenderTabSurfaceAndContent(
                canvas,
                theme,
                draggedItem,
                ghostRect,
                ghostCloseRect,
                isActive: true,
                isHovered: false,
                isPressed: false,
                isCloseHovered: false,
                isClosePressed: false,
                isGhost: true,
                isTearOffGhost: _isTearOffCandidate);
        }
        finally
        {
            canvas.Restore();
        }
    }

    private void ComputeLayout(MacRect bounds)
    {
        _layoutDirty = false;
        _visibleSlots.Clear();
        _overflowItems.Clear();
        _isOverflowVisible = false;
        _addButtonBounds = MacRect.Empty;
        _overflowButtonBounds = MacRect.Empty;
        _tabsViewportRect = MacRect.Empty;
        _lastVisibleUnpinnedCount = 0;

        MacRect inner = bounds.Deflate(Padding);
        if (inner.IsEmpty)
            return;

        MacTheme theme = EffectiveTheme;
        _lastLayoutIsLiquidGlass = theme.IsLiquidGlass;
        float tabGap = theme.IsLiquidGlass ? 4f : 2f;
        float stripLeft = inner.Left + StripHorizontalPadding;
        float stripRight = Math.Max(stripLeft, inner.Right - StripHorizontalPadding);
        float stripWidth = Math.Max(0f, stripRight - stripLeft);

        float tabTop = inner.Top + TabVerticalInset;
        float tabHeight = Math.Max(14f, inner.Height - TabVerticalInset * 2f);
        float utilitySize = Math.Min(26f, Math.Max(18f, tabHeight));
        float utilityY = inner.Top + (inner.Height - utilitySize) * 0.5f;

        float addReserve = _showAddButton ? (utilitySize + UtilityGap) : 0f;
        float overflowReserve = utilitySize + UtilityGap;

        int pinnedCount = CountPinnedTabs();
        int unpinnedCount = _items.Count - pinnedCount;

        if (_items.Count == 0)
        {
            _scrollStartUnpinnedIndex = 0;
            _tabsViewportRect = new MacRect(stripLeft, tabTop, Math.Max(0f, stripWidth - addReserve), tabHeight);
            if (_showAddButton && stripWidth >= utilitySize)
                _addButtonBounds = new MacRect(stripLeft, utilityY, utilitySize, utilitySize);
            return;
        }

        float pinnedWidthNeeded = pinnedCount > 0
            ? pinnedCount * _pinnedTabWidth + (pinnedCount - 1) * tabGap
            : 0f;
        float groupGap = (pinnedCount > 0 && unpinnedCount > 0) ? (tabGap + 4f) : 0f;
        float minUnpinnedWidthNeeded = unpinnedCount > 0
            ? unpinnedCount * _minTabWidth + (unpinnedCount - 1) * tabGap
            : 0f;

        float availNoOverflow = Math.Max(0f, stripWidth - addReserve);
        bool fitsAll = (pinnedWidthNeeded + groupGap + minUnpinnedWidthNeeded) <= availNoOverflow + 0.5f;

        // Also handle single-item narrow strip cleanly (no overflow menu needed for a single tab)
        if (!fitsAll && _items.Count == 1 && availNoOverflow >= 28f)
        {
            float singleW = Math.Min(_items[0].IsPinned ? _pinnedTabWidth : _maxTabWidth, availNoOverflow);
            MacRect rect = new(stripLeft, tabTop, singleW, tabHeight);
            _visibleSlots.Add(new TabLayoutSlot(0, rect, ComputeCloseButtonRect(_items[0], rect)));
            _lastVisibleUnpinnedCount = unpinnedCount;
            _scrollStartUnpinnedIndex = 0;
            _tabsViewportRect = new MacRect(stripLeft, tabTop, availNoOverflow, tabHeight);

            if (_showAddButton)
            {
                float addX = Math.Min(rect.Right + UtilityGap, Math.Max(stripLeft, stripRight - utilitySize));
                _addButtonBounds = new MacRect(addX, utilityY, utilitySize, utilitySize);
            }
            return;
        }

        if (fitsAll)
        {
            _scrollStartUnpinnedIndex = 0;
            _lastVisibleUnpinnedCount = unpinnedCount;
            _tabsViewportRect = new MacRect(stripLeft, tabTop, availNoOverflow, tabHeight);

            float x = stripLeft;

            for (int i = 0; i < pinnedCount; i++)
            {
                if (i > 0)
                    x += tabGap;
                MacRect rect = new(x, tabTop, _pinnedTabWidth, tabHeight);
                _visibleSlots.Add(new TabLayoutSlot(i, rect, MacRect.Empty));
                x = rect.Right;
            }

            if (unpinnedCount > 0)
            {
                if (pinnedCount > 0)
                    x += groupGap;

                float remW = Math.Max(0f, availNoOverflow - pinnedWidthNeeded - groupGap);
                float eachW = (remW - (unpinnedCount - 1) * tabGap) / unpinnedCount;
                eachW = MathHelper.Clamp(eachW, _minTabWidth, _maxTabWidth);

                for (int i = pinnedCount; i < _items.Count; i++)
                {
                    if (i > pinnedCount)
                        x += tabGap;
                    MacRect rect = new(x, tabTop, eachW, tabHeight);
                    _visibleSlots.Add(new TabLayoutSlot(i, rect, ComputeCloseButtonRect(_items[i], rect)));
                    x = rect.Right;
                }
            }

            if (_showAddButton)
            {
                float addX = Math.Min(x + UtilityGap, Math.Max(stripLeft, stripRight - utilitySize));
                _addButtonBounds = new MacRect(addX, utilityY, utilitySize, utilitySize);
            }

            return;
        }

        // Overflow path: reserve space for trailing overflow (») button and optional add (+) button
        float availWithOverflow = Math.Max(0f, stripWidth - addReserve - overflowReserve);
        _tabsViewportRect = new MacRect(stripLeft, tabTop, availWithOverflow, tabHeight);

        int visiblePinnedCount = 0;
        float usedByPinned = 0f;
        for (int i = 0; i < pinnedCount; i++)
        {
            float needed = (visiblePinnedCount > 0 ? tabGap : 0f) + _pinnedTabWidth;
            if (usedByPinned + needed <= availWithOverflow + 0.5f)
            {
                usedByPinned += needed;
                visiblePinnedCount++;
            }
            else
            {
                break;
            }
        }

        for (int i = visiblePinnedCount; i < pinnedCount; i++)
            _overflowItems.Add(_items[i]);

        float activeGroupGap = (visiblePinnedCount > 0 && unpinnedCount > 0) ? (tabGap + 4f) : 0f;
        float remForUnpinned = Math.Max(0f, availWithOverflow - usedByPinned - activeGroupGap);

        int maxVisibleUnpinned = 0;
        if (unpinnedCount > 0)
        {
            if (remForUnpinned >= _minTabWidth)
            {
                maxVisibleUnpinned = (int)Math.Floor((remForUnpinned + tabGap) / (_minTabWidth + tabGap));
                maxVisibleUnpinned = MathHelper.Clamp(maxVisibleUnpinned, 1, unpinnedCount);
            }
            else if (visiblePinnedCount == 0 && remForUnpinned >= 36f)
            {
                maxVisibleUnpinned = 1;
            }
        }

        _lastVisibleUnpinnedCount = maxVisibleUnpinned;

        int maxScrollStart = Math.Max(0, unpinnedCount - maxVisibleUnpinned);
        _scrollStartUnpinnedIndex = MathHelper.Clamp(_scrollStartUnpinnedIndex, 0, maxScrollStart);

        if (_ensureSelectedVisiblePending && _selectedIndex >= pinnedCount && maxVisibleUnpinned > 0)
        {
            int selectedUnpinned = _selectedIndex - pinnedCount;
            if (selectedUnpinned < _scrollStartUnpinnedIndex)
            {
                _scrollStartUnpinnedIndex = selectedUnpinned;
            }
            else if (selectedUnpinned >= _scrollStartUnpinnedIndex + maxVisibleUnpinned)
            {
                _scrollStartUnpinnedIndex = selectedUnpinned - maxVisibleUnpinned + 1;
            }

            _scrollStartUnpinnedIndex = MathHelper.Clamp(_scrollStartUnpinnedIndex, 0, maxScrollStart);
        }

        _ensureSelectedVisiblePending = false;

        // Place visible pinned tabs
        float cursorX = stripLeft;
        for (int i = 0; i < visiblePinnedCount; i++)
        {
            if (i > 0)
                cursorX += tabGap;
            MacRect rect = new(cursorX, tabTop, _pinnedTabWidth, tabHeight);
            _visibleSlots.Add(new TabLayoutSlot(i, rect, MacRect.Empty));
            cursorX = rect.Right;
        }

        // Place visible unpinned window and collect hidden unpinned tabs into _overflowItems
        if (unpinnedCount > 0)
        {
            int visibleStart = pinnedCount + _scrollStartUnpinnedIndex;
            int visibleEnd = visibleStart + maxVisibleUnpinned; // exclusive

            for (int i = pinnedCount; i < visibleStart; i++)
                _overflowItems.Add(_items[i]);

            if (maxVisibleUnpinned > 0)
            {
                if (visiblePinnedCount > 0)
                    cursorX += activeGroupGap;

                float eachW = (remForUnpinned - (maxVisibleUnpinned - 1) * tabGap) / maxVisibleUnpinned;
                float minEffective = Math.Min(_minTabWidth, remForUnpinned);
                eachW = MathHelper.Clamp(eachW, Math.Max(1f, minEffective), _maxTabWidth);

                for (int i = visibleStart; i < visibleEnd; i++)
                {
                    if (i > visibleStart)
                        cursorX += tabGap;
                    MacRect rect = new(cursorX, tabTop, eachW, tabHeight);
                    _visibleSlots.Add(new TabLayoutSlot(i, rect, ComputeCloseButtonRect(_items[i], rect)));
                    cursorX = rect.Right;
                }
            }

            for (int i = visibleEnd; i < _items.Count; i++)
                _overflowItems.Add(_items[i]);
        }

        _isOverflowVisible = _overflowItems.Count > 0;

        if (_showAddButton)
        {
            float addX = Math.Max(stripLeft, stripRight - utilitySize);
            _addButtonBounds = new MacRect(addX, utilityY, utilitySize, utilitySize);
            if (_isOverflowVisible)
            {
                float ovX = Math.Max(stripLeft, _addButtonBounds.Left - UtilityGap - utilitySize);
                _overflowButtonBounds = new MacRect(ovX, utilityY, utilitySize, utilitySize);
            }
        }
        else if (_isOverflowVisible)
        {
            float ovX = Math.Max(stripLeft, stripRight - utilitySize);
            _overflowButtonBounds = new MacRect(ovX, utilityY, utilitySize, utilitySize);
        }
    }

    private void SelectTabCore(int newIndex, bool ensureVisible)
    {
        if (newIndex < 0 || newIndex >= _items.Count)
            return;

        bool changed = _selectedIndex != newIndex;
        _selectedIndex = newIndex;

        if (ensureVisible)
        {
            _ensureSelectedVisiblePending = true;
            _layoutDirty = true;
            RelayoutIfArranged();
        }

        if (!changed)
        {
            if (ensureVisible)
                InvalidateVisual();
            return;
        }

        InvalidateVisual();
        SelectionChanged?.Invoke(_selectedIndex);
        SelectedItemChanged?.Invoke(_items[_selectedIndex]);
    }

    private void SelectAndRevealTab(MacTabStripItem tab)
    {
        int index = _items.IndexOf(tab);
        if (index < 0 || !tab.IsEnabled)
            return;

        SelectTabCore(index, ensureVisible: true);
    }

    private void OnItemChanged()
    {
        NormalizePinnedOrder();
        _layoutDirty = true;
        RelayoutIfArranged();
        InvalidateMeasure();
        InvalidateVisual();
    }

    private void NormalizePinnedOrder()
    {
        bool seenUnpinned = false;
        bool needsNormalize = false;
        for (int i = 0; i < _items.Count; i++)
        {
            if (_items[i].IsPinned)
            {
                if (seenUnpinned)
                {
                    needsNormalize = true;
                    break;
                }
            }
            else
            {
                seenUnpinned = true;
            }
        }

        if (!needsNormalize)
            return;

        MacTabStripItem? currentSelected = SelectedItem;
        var reordered = new List<MacTabStripItem>(_items.Count);

        for (int i = 0; i < _items.Count; i++)
        {
            if (_items[i].IsPinned)
                reordered.Add(_items[i]);
        }

        for (int i = 0; i < _items.Count; i++)
        {
            if (!_items[i].IsPinned)
                reordered.Add(_items[i]);
        }

        _items.Clear();
        _items.AddRange(reordered);

        if (currentSelected != null)
            _selectedIndex = _items.IndexOf(currentSelected);
    }

    private void OpenOverflowMenu()
    {
        CloseOverflowMenu();
        EnsureLayoutUpToDate();

        if (_overflowItems.Count == 0)
            return;

        MacContextMenu menu = BuildOverflowMenu();
        _activeOverflowMenu = menu;
        menu.Closed += OnOverflowMenuClosed;

        MacPopupLayer? layer = MacWindowRoot.FindFor(this)?.PopupLayer;
        if (layer != null)
        {
            MacRect anchor = TransformRectToWindow(!_overflowButtonBounds.IsEmpty ? _overflowButtonBounds : Bounds);
            menu.Show(layer, anchor, MacPopupPlacement.BottomEnd, offset: 4f);
            InvalidateVisual();
        }
        else
        {
            menu.Closed -= OnOverflowMenuClosed;
            _activeOverflowMenu = null;
        }
    }

    private void CloseOverflowMenu()
    {
        MacContextMenu? menu = _activeOverflowMenu;
        if (menu == null)
            return;

        _activeOverflowMenu = null;
        menu.Closed -= OnOverflowMenuClosed;
        if (menu.IsOpen)
            menu.Close();
        InvalidateVisual();
    }

    private void OnOverflowMenuClosed()
    {
        MacContextMenu? menu = _activeOverflowMenu;
        if (menu != null)
        {
            menu.Closed -= OnOverflowMenuClosed;
            _activeOverflowMenu = null;
        }
        InvalidateVisual();
    }

    private void CancelDragState(bool invalidate)
    {
        bool hadState = _pointerDownOnTab ||
                        _isDraggingTab ||
                        _isTearOffCandidate ||
                        _dragSourceIndex != -1 ||
                        _dragInsertionIndex != -1 ||
                        _pressedTabIndex != -1;

        _pointerDownOnTab = false;
        _isDraggingTab = false;
        _isTearOffCandidate = false;
        _dragSourceIndex = -1;
        _dragInsertionIndex = -1;
        _pressedTabIndex = -1;
        Cursor = MacCursorType.Arrow;

        if (invalidate && hadState)
            InvalidateVisual();
    }

    private void EnsureLayoutUpToDate()
    {
        if (!Bounds.IsEmpty && (_layoutDirty || _lastLayoutIsLiquidGlass != EffectiveTheme.IsLiquidGlass))
            ComputeLayout(Bounds);
    }

    private void RelayoutIfArranged()
    {
        if (!Bounds.IsEmpty)
            ComputeLayout(Bounds);
    }

    private int CountPinnedTabs()
    {
        int count = 0;
        for (int i = 0; i < _items.Count; i++)
        {
            if (_items[i].IsPinned)
                count++;
        }
        return count;
    }

    private MacRect GetTabBoundsInternal(int index)
    {
        for (int s = 0; s < _visibleSlots.Count; s++)
        {
            if (_visibleSlots[s].ItemIndex == index)
                return _visibleSlots[s].TabBounds;
        }
        return MacRect.Empty;
    }

    private MacRect GetCloseButtonBoundsInternal(int index)
    {
        for (int s = 0; s < _visibleSlots.Count; s++)
        {
            if (_visibleSlots[s].ItemIndex == index)
                return _visibleSlots[s].CloseBounds;
        }
        return MacRect.Empty;
    }

    private int HitTestTab(MacPoint point)
    {
        for (int s = 0; s < _visibleSlots.Count; s++)
        {
            if (_visibleSlots[s].TabBounds.Contains(point))
                return _visibleSlots[s].ItemIndex;
        }
        return -1;
    }

    private int HitTestCloseButton(MacPoint point)
    {
        for (int s = 0; s < _visibleSlots.Count; s++)
        {
            MacRect closeRect = _visibleSlots[s].CloseBounds;
            if (!closeRect.IsEmpty && closeRect.Contains(point))
                return _visibleSlots[s].ItemIndex;
        }
        return -1;
    }

    private int ComputeInsertionSlot(float pointerX, int sourceIndex)
    {
        if (sourceIndex < 0 || sourceIndex >= _items.Count)
            return -1;

        bool sourcePinned = _items[sourceIndex].IsPinned;
        int pinnedCount = CountPinnedTabs();
        int partStart = sourcePinned ? 0 : pinnedCount;
        int partEnd = sourcePinned ? pinnedCount - 1 : _items.Count - 1;
        if (partStart > partEnd)
            return -1;

        int lastVisibleInPartition = -1;
        for (int s = 0; s < _visibleSlots.Count; s++)
        {
            TabLayoutSlot slot = _visibleSlots[s];
            if (slot.ItemIndex < partStart || slot.ItemIndex > partEnd)
                continue;

            lastVisibleInPartition = slot.ItemIndex;
            bool insertBefore = slot.ItemIndex < sourceIndex
                ? pointerX <= slot.TabBounds.CenterX
                : pointerX < slot.TabBounds.CenterX;
            if (insertBefore)
                return slot.ItemIndex;
        }

        return lastVisibleInPartition >= 0 ? lastVisibleInPartition + 1 : -1;
    }

    private int ResolveMoveTargetIndex(int sourceIndex, int insertSlot)
    {
        if (sourceIndex < 0 || sourceIndex >= _items.Count || insertSlot < 0)
            return sourceIndex;

        bool sourcePinned = _items[sourceIndex].IsPinned;
        int pinnedCount = CountPinnedTabs();
        int partStart = sourcePinned ? 0 : pinnedCount;
        int partEnd = sourcePinned ? Math.Max(0, pinnedCount - 1) : _items.Count - 1;

        int rawTarget = insertSlot > sourceIndex ? insertSlot - 1 : insertSlot;
        return MathHelper.Clamp(rawTarget, partStart, partEnd);
    }

    private bool TryGetInsertionBarX(int insertSlot, out float barX)
    {
        barX = 0f;
        if (_visibleSlots.Count == 0 || insertSlot < 0)
            return false;

        for (int s = 0; s < _visibleSlots.Count; s++)
        {
            if (_visibleSlots[s].ItemIndex == insertSlot)
            {
                if (s > 0 && _visibleSlots[s - 1].ItemIndex == insertSlot - 1)
                {
                    barX = (_visibleSlots[s - 1].TabBounds.Right + _visibleSlots[s].TabBounds.Left) * 0.5f;
                }
                else
                {
                    barX = _visibleSlots[s].TabBounds.Left - 1f;
                }
                return true;
            }
        }

        // Insert after the last visible tab in the partition
        for (int s = _visibleSlots.Count - 1; s >= 0; s--)
        {
            if (_visibleSlots[s].ItemIndex == insertSlot - 1)
            {
                barX = _visibleSlots[s].TabBounds.Right + 1f;
                return true;
            }
        }

        return false;
    }

    private int FindAdjacentEnabledTab(int startIndex, int direction)
    {
        if (_items.Count == 0 || direction == 0)
            return -1;

        int cursor = startIndex + direction;
        while (cursor >= 0 && cursor < _items.Count)
        {
            if (_items[cursor].IsEnabled)
                return cursor;
            cursor += direction;
        }

        return -1;
    }

    private int FindNearestEnabledTab(int preferredIndex)
    {
        if (_items.Count == 0)
            return -1;

        int clamped = MathHelper.Clamp(preferredIndex, 0, _items.Count - 1);
        if (_items[clamped].IsEnabled)
            return clamped;

        for (int offset = 1; offset < _items.Count; offset++)
        {
            int right = clamped + offset;
            if (right < _items.Count && _items[right].IsEnabled)
                return right;

            int left = clamped - offset;
            if (left >= 0 && _items[left].IsEnabled)
                return left;
        }

        return -1;
    }

    private static MacRect ComputeCloseButtonRect(MacTabStripItem item, MacRect tabRect)
    {
        if (item.IsPinned || !item.IsClosable || tabRect.IsEmpty || tabRect.Width < CloseButtonSize + 18f)
            return MacRect.Empty;

        float closeX = tabRect.Right - CloseButtonRightInset - CloseButtonSize;
        float closeY = tabRect.Y + (tabRect.Height - CloseButtonSize) * 0.5f;
        return new MacRect(closeX, closeY, CloseButtonSize, CloseButtonSize);
    }

    private static float GetTabCornerRadius(MacTheme theme, MacRect tabRect) =>
        theme.IsLiquidGlass
            ? Math.Min(9f, tabRect.Height * 0.42f)
            : 6.5f;

    private MacColor ApplyItemOpacity(MacColor color, float itemOpacity)
    {
        MacColor elementColor = ApplyElementOpacity(color);
        return itemOpacity >= 0.999f ? elementColor : elementColor.MultiplyOpacity(itemOpacity);
    }
}
