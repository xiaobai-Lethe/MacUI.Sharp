using System.Globalization;
using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Core;
using MacUI.Sharp.Overlay;
using MacUI.Sharp.Primitives;
using MacUI.Sharp.Theme;

namespace MacUI.Sharp.Controls;

/// <summary>
/// Top-level menu group displayed inside a <see cref="MacMenuBar"/>.
/// </summary>
public sealed class MacMenuBarItem
{
    public MacMenuBarItem(
        string title,
        IEnumerable<MacMenuItem>? items = null,
        bool isAppMenu = false,
        bool isEnabled = true)
    {
        Title = title ?? string.Empty;
        IsAppMenu = isAppMenu;
        IsEnabled = isEnabled;
        if (items != null)
        {
            Items.AddRange(items);
        }
    }

    /// <summary>
    /// Top-level menu header title (for example <c>"File"</c>, <c>"Edit"</c>, <c>"View"</c>).
    /// </summary>
    public string Title { get; set; }

    /// <summary>
    /// Dropdown menu items shown when this top-level menu is opened.
    /// </summary>
    public List<MacMenuItem> Items { get; } = new();

    /// <summary>
    /// When <see langword="true"/>, renders the title in SemiBold weight like the macOS application menu.
    /// </summary>
    public bool IsAppMenu { get; set; }

    /// <summary>
    /// Controls whether this top-level menu can be hovered and opened.
    /// </summary>
    public bool IsEnabled { get; set; }
}

/// <summary>
/// Classic Apple macOS top menu bar (<c>28 DIP</c> tall) supporting click-to-open frosted
/// <see cref="MacContextMenu"/> dropdowns, native hover-while-open seamless menu switching,
/// horizontal <c>»</c> overflow folding, Alt/F10 keyboard access mode with mnemonic jump and
/// focus restoration, Left/Right keyboard menu traversal, and Sequoia &amp; Tahoe Liquid Glass translucency.
/// </summary>
public class MacMenuBar : MacElement
{
    public const float DefaultHeight = 28f;
    private const float ItemHorizontalPadding = 10f;
    private const float ItemGap = 2f;
    private const float PillVerticalInset = 3f;
    private const float OverflowButtonMinWidth = 26f;
    private const float OverflowButtonHorizontalPadding = 7f;
    private const string OverflowButtonGlyph = "\u00BB";

    private readonly List<MacMenuBarItem> _menus = new();
    private readonly List<MacRect> _menuRects = new();
    private readonly List<MacMenuBarItem> _overflowMenus = new();

    private int _visibleMenuCount;
    private MacRect _overflowButtonBounds = MacRect.Empty;
    private bool _menuLayoutDirty = true;
    private MacRect _lastLayoutBounds = MacRect.Empty;
    private MacThickness _lastLayoutPadding = MacThickness.Zero;
    private MacTheme? _lastLayoutTheme;

    private int _activeMenuIndex = -1;
    private int _hoveredIndex = -1;
    private bool _isOverflowHovered;
    private bool _isOverflowMenuOpen;
    private MacContextMenu? _activeMenu;
    private Action? _detachActiveMenu;

    private MacElement? _previousFocusElement;
    private bool _previousFocusWasKeyboard;
    private bool _suppressFocusLostDeactivate;

    /// <summary>
    /// Raised when any item inside a dropdown or overflow menu opened by this menu bar is invoked.
    /// </summary>
    public event Action<MacMenuItem>? ItemInvoked;

    /// <summary>
    /// Raised when <see cref="ActiveMenuIndex"/> changes (<c>-1</c> when all dropdowns close).
    /// </summary>
    public event Action<int>? ActiveMenuChanged;

    /// <summary>
    /// Raised whenever <see cref="IsMenuAccessActive"/> transitions between <see langword="true"/> and <see langword="false"/>.
    /// </summary>
    public event Action<bool>? MenuAccessModeChanged;

    public MacMenuBar()
    {
        Height = DefaultHeight;
        Padding = new MacThickness(8f, 0f);
        IsFocusable = true;
    }

    /// <summary>
    /// Ordered top-level menu entries displayed across the menu bar.
    /// </summary>
    public IReadOnlyList<MacMenuBarItem> Menus => _menus;

    /// <summary>
    /// Trailing top-level menu entries that did not fit within <see cref="MacElement.Bounds"/>
    /// and are currently folded into the <c>»</c> overflow menu.
    /// </summary>
    public IReadOnlyList<MacMenuBarItem> OverflowMenus
    {
        get
        {
            EnsureMenuLayout();
            return _overflowMenus;
        }
    }

    /// <summary>
    /// Number of leading top-level menus currently laid out visibly on the menu bar (excluding <see cref="OverflowMenus"/>).
    /// </summary>
    public int VisibleMenuCount
    {
        get
        {
            EnsureMenuLayout();
            return _visibleMenuCount;
        }
    }

    /// <summary>
    /// Indicates whether one or more top-level menus are currently folded into the <c>»</c> overflow trigger button.
    /// </summary>
    public bool IsOverflowVisible
    {
        get
        {
            EnsureMenuLayout();
            return _overflowMenus.Count > 0;
        }
    }

    /// <summary>
    /// Indicates whether the <c>»</c> overflow dropdown menu is currently open.
    /// </summary>
    public bool IsOverflowMenuOpen => _isOverflowMenuOpen;

    /// <summary>
    /// Arranged rectangle of the <c>»</c> overflow trigger button in window DIP coordinates,
    /// or <see cref="MacRect.Empty"/> when <see cref="IsOverflowVisible"/> is <see langword="false"/>.
    /// </summary>
    public MacRect OverflowButtonBounds
    {
        get
        {
            EnsureMenuLayout();
            return _overflowButtonBounds;
        }
    }

    /// <summary>
    /// Indicates whether keyboard menu-bar access mode (activated via Alt / F10 or <see cref="ActivateAccessMode"/>)
    /// is currently active.
    /// </summary>
    public bool IsMenuAccessActive { get; private set; }

    /// <summary>
    /// Index of the keyboard-focused top-level menu slot while <see cref="IsMenuAccessActive"/> is
    /// <see langword="true"/>, or <c>-1</c> when inactive. When <see cref="IsOverflowVisible"/> is
    /// <see langword="true"/>, the value equal to <see cref="VisibleMenuCount"/> addresses the <c>»</c> overflow button.
    /// </summary>
    public int FocusedMenuIndex { get; private set; } = -1;

    /// <summary>
    /// Optional explicit <see cref="MacPopupLayer"/> used to host dropdown menus.
    /// When <see langword="null"/>, automatically resolves via <see cref="MacWindowRoot.FindFor(MacElement?)"/>.
    /// </summary>
    public MacPopupLayer? PopupLayer { get; set; }

    /// <summary>
    /// Index of the currently open top-level menu, or <c>-1</c> when closed.
    /// Setting a valid index opens that menu; setting a negative value closes the active menu.
    /// </summary>
    public int ActiveMenuIndex
    {
        get => _activeMenuIndex;
        set
        {
            if (value < 0)
            {
                CloseActiveMenu();
            }
            else
            {
                OpenMenu(value);
            }
        }
    }

    /// <summary>
    /// Index of the currently hovered top-level menu header, or <c>-1</c> if none.
    /// </summary>
    public int HoveredMenuIndex => _hoveredIndex;

    /// <summary>
    /// Currently open dropdown <see cref="MacContextMenu"/> (top-level menu or overflow menu), or <see langword="null"/> when closed.
    /// </summary>
    public MacContextMenu? ActiveContextMenu => _activeMenu;

    /// <summary>
    /// Adds a top-level menu with the given <paramref name="title"/> and dropdown <paramref name="items"/>.
    /// </summary>
    public MacMenuBarItem AddMenu(string title, IReadOnlyList<MacMenuItem> items)
    {
        if (items == null)
            throw new ArgumentNullException(nameof(items));

        return AddMenu(new MacMenuBarItem(title, items));
    }

    /// <summary>
    /// Adds a preconfigured <see cref="MacMenuBarItem"/> to this menu bar.
    /// </summary>
    public MacMenuBarItem AddMenu(MacMenuBarItem menu)
    {
        if (menu == null)
            throw new ArgumentNullException(nameof(menu));

        _menus.Add(menu);
        _menuRects.Clear();
        _overflowMenus.Clear();
        _visibleMenuCount = 0;
        _overflowButtonBounds = MacRect.Empty;
        _menuLayoutDirty = true;
        InvalidateMeasure();
        InvalidateVisual();
        return menu;
    }

    /// <summary>
    /// Closes any active dropdown, resets access mode, and removes all top-level menus from the bar.
    /// </summary>
    public void ClearMenus()
    {
        if (IsMenuAccessActive)
        {
            DeactivateAccessMode(restoreFocus: false);
        }
        else
        {
            CloseActiveMenu();
        }

        _menus.Clear();
        _menuRects.Clear();
        _overflowMenus.Clear();
        _visibleMenuCount = 0;
        _overflowButtonBounds = MacRect.Empty;
        _menuLayoutDirty = true;
        _hoveredIndex = -1;
        _isOverflowHovered = false;
        InvalidateMeasure();
        InvalidateVisual();
    }

    /// <summary>
    /// Builds a fresh <see cref="MacContextMenu"/> containing submenu entries for every menu currently in
    /// <see cref="OverflowMenus"/>.
    /// </summary>
    public MacContextMenu BuildOverflowMenu()
    {
        EnsureMenuLayout();

        var menu = new MacContextMenu
        {
            LocalTheme = LocalTheme
        };

        for (int i = 0; i < _overflowMenus.Count; i++)
        {
            MacMenuBarItem entry = _overflowMenus[i];
            MacMenuItem overflowEntry = MacMenuItem.Submenu(
                title: entry.Title,
                subItems: entry.Items,
                isEnabled: entry.IsEnabled);
            overflowEntry.Tag = entry;
            menu.AddItem(overflowEntry);
        }

        return menu;
    }

    /// <summary>
    /// Opens the <c>»</c> overflow dropdown <see cref="MacContextMenu"/> when <see cref="IsOverflowVisible"/> is <see langword="true"/>.
    /// </summary>
    public void OpenOverflowMenu()
    {
        EnsureMenuLayout();
        if (_overflowMenus.Count == 0)
            return;

        if (_isOverflowMenuOpen && _activeMenu != null)
            return;

        bool hadActiveMenuIndex = _activeMenuIndex >= 0;

        _suppressFocusLostDeactivate = true;
        try
        {
            DetachAndCloseActiveDropdown();
            _activeMenuIndex = -1;
            _isOverflowMenuOpen = true;

            if (IsMenuAccessActive)
            {
                FocusedMenuIndex = _visibleMenuCount;
            }

            MacContextMenu dropdown = BuildOverflowMenu();
            dropdown.OwnerMenuBar = this;
            dropdown.OnBoundaryNavigateLeft = () => NavigateAdjacentSlot(-1, openDropdown: true);
            dropdown.OnBoundaryNavigateRight = () => NavigateAdjacentSlot(+1, openDropdown: true);

            bool itemInvoked = false;
            Action<MacMenuItem> onInvoked = item =>
            {
                itemInvoked = true;
                ItemInvoked?.Invoke(item);
            };
            Action onClosed = () =>
            {
                if (!ReferenceEquals(_activeMenu, dropdown))
                    return;

                _detachActiveMenu?.Invoke();
                _detachActiveMenu = null;
                _activeMenu = null;

                if (_isOverflowMenuOpen)
                {
                    _isOverflowMenuOpen = false;
                    InvalidateVisual();
                }

                if (itemInvoked && IsMenuAccessActive)
                {
                    MacWindowRoot? root = MacWindowRoot.FindFor(this);
                    bool stillFocusedOnBar = root == null || ReferenceEquals(root.FocusManager.FocusedElement, this);
                    DeactivateAccessMode(restoreFocus: stillFocusedOnBar);
                }
            };

            dropdown.ItemInvoked += onInvoked;
            dropdown.Closed += onClosed;
            _detachActiveMenu = () =>
            {
                dropdown.ItemInvoked -= onInvoked;
                dropdown.Closed -= onClosed;
                dropdown.OwnerMenuBar = null;
                dropdown.OnBoundaryNavigateLeft = null;
                dropdown.OnBoundaryNavigateRight = null;
            };

            _activeMenu = dropdown;

            MacPopupLayer? layer = ResolvePopupLayer();
            if (layer != null)
            {
                MacRect anchor = GetOverflowAnchorRect();
                dropdown.Show(layer, anchor, MacPopupPlacement.BottomEnd, offset: 2f);
            }
        }
        finally
        {
            _suppressFocusLostDeactivate = false;
        }

        InvalidateVisual();
        if (hadActiveMenuIndex)
        {
            ActiveMenuChanged?.Invoke(-1);
        }
    }

    /// <summary>
    /// Closes the <c>»</c> overflow dropdown menu if it is currently open.
    /// </summary>
    public void CloseOverflowMenu()
    {
        if (!_isOverflowMenuOpen)
            return;

        DetachAndCloseActiveDropdown();
        _isOverflowMenuOpen = false;
        InvalidateVisual();
    }

    /// <summary>
    /// Enters keyboard menu-bar access mode, capturing the previously focused element so it can be restored
    /// on <see cref="DeactivateAccessMode"/>, focusing the menu bar, and highlighting the resolved slot for
    /// <paramref name="initialIndex"/>.
    /// </summary>
    public void ActivateAccessMode(int initialIndex = 0)
    {
        if (!IsEnabled || !IsVisible)
            return;

        EnsureMenuLayout();
        int targetSlot = ResolveInitialSlot(initialIndex);
        if (targetSlot < 0)
            return;

        MacWindowRoot? root = MacWindowRoot.FindFor(this);
        bool wasActive = IsMenuAccessActive;

        if (!wasActive)
        {
            MacElement? currentFocused = root?.FocusManager.FocusedElement;
            if (currentFocused != null && !ReferenceEquals(currentFocused, this) && !IsOwnedContextMenu(currentFocused))
            {
                _previousFocusElement = currentFocused;
                _previousFocusWasKeyboard = root?.FocusManager.IsKeyboardFocusActive ?? true;
            }
            else
            {
                _previousFocusElement = null;
                _previousFocusWasKeyboard = true;
            }
        }

        IsMenuAccessActive = true;
        FocusedMenuIndex = targetSlot;

        // If an unrelated menu dropdown was open, close it so highlight and open state remain consistent.
        if ((_activeMenuIndex >= 0 && _activeMenuIndex != targetSlot) ||
            (_isOverflowMenuOpen && !IsOverflowSlot(targetSlot)))
        {
            CloseActiveMenu();
        }

        _suppressFocusLostDeactivate = true;
        try
        {
            if (root != null)
            {
                root.FocusManager.SetFocus(this, fromPointer: false);
            }
            else if (!IsFocused)
            {
                IsFocused = true;
                IsFocusVisible = true;
                OnFocusChanged(true);
            }
        }
        finally
        {
            _suppressFocusLostDeactivate = false;
        }

        InvalidateVisual();
        if (!wasActive)
        {
            MenuAccessModeChanged?.Invoke(true);
        }
    }

    /// <summary>
    /// Exits keyboard menu-bar access mode, dismisses any open top-level or overflow dropdown menu,
    /// and optionally restores keyboard focus to the element that was focused prior to activation.
    /// </summary>
    public void DeactivateAccessMode(bool restoreFocus = true)
    {
        bool wasActive = IsMenuAccessActive;
        bool hadFocused = FocusedMenuIndex != -1;
        bool hadOpenMenu = _activeMenuIndex >= 0 || _isOverflowMenuOpen || _activeMenu != null;
        MacElement? previousFocus = _previousFocusElement;
        bool previousWasKeyboard = _previousFocusWasKeyboard;

        _previousFocusElement = null;
        _previousFocusWasKeyboard = false;

        if (!wasActive && !hadFocused && !hadOpenMenu)
            return;

        IsMenuAccessActive = false;
        FocusedMenuIndex = -1;

        _suppressFocusLostDeactivate = true;
        try
        {
            CloseActiveMenu();

            MacWindowRoot? root = MacWindowRoot.FindFor(this);
            if (root != null)
            {
                if (restoreFocus && CanRestoreFocusTo(previousFocus, root))
                {
                    root.FocusManager.SetFocus(previousFocus!, fromPointer: !previousWasKeyboard);
                }
                else if (ReferenceEquals(root.FocusManager.FocusedElement, this))
                {
                    root.FocusManager.ClearFocus();
                }
            }
            else if (IsFocused)
            {
                IsFocused = false;
                IsFocusVisible = false;
                OnFocusChanged(false);
            }
        }
        finally
        {
            _suppressFocusLostDeactivate = false;
        }

        InvalidateVisual();
        if (wasActive)
        {
            MenuAccessModeChanged?.Invoke(false);
        }
    }

    /// <summary>
    /// Toggles keyboard menu-bar access mode in response to an Alt / F10 activation gesture.
    /// Returns <see langword="true"/> when the activation state was toggled cleanly.
    /// </summary>
    public bool HandleAltKeyActivation()
    {
        if (!IsEnabled || !IsVisible)
            return false;

        if (IsMenuAccessActive)
        {
            DeactivateAccessMode(restoreFocus: true);
            return true;
        }

        EnsureMenuLayout();
        if (FindFirstNavigableSlot() < 0)
            return false;

        ActivateAccessMode(0);
        return IsMenuAccessActive;
    }

    /// <summary>
    /// Opens the dropdown <see cref="MacContextMenu"/> for the top-level menu at <paramref name="index"/>.
    /// </summary>
    public void OpenMenu(int index)
    {
        if (index < 0 || index >= _menus.Count)
            return;

        MacMenuBarItem entry = _menus[index];
        if (!entry.IsEnabled)
            return;

        EnsureMenuLayout();

        if (_activeMenuIndex == index && _activeMenu != null && !_isOverflowMenuOpen)
            return;

        _suppressFocusLostDeactivate = true;
        try
        {
            DetachAndCloseActiveDropdown();
            _isOverflowMenuOpen = false;
            _activeMenuIndex = index;

            if (IsMenuAccessActive)
            {
                FocusedMenuIndex = index < _visibleMenuCount
                    ? index
                    : (_overflowMenus.Count > 0 ? _visibleMenuCount : index);
            }

            var dropdown = new MacContextMenu(entry.Items)
            {
                LocalTheme = LocalTheme,
                OwnerMenuBar = this,
                OnBoundaryNavigateLeft = () => NavigateAdjacentSlot(-1, openDropdown: true),
                OnBoundaryNavigateRight = () => NavigateAdjacentSlot(+1, openDropdown: true)
            };

            bool itemInvoked = false;
            Action<MacMenuItem> onInvoked = item =>
            {
                itemInvoked = true;
                ItemInvoked?.Invoke(item);
            };
            Action onClosed = () =>
            {
                if (!ReferenceEquals(_activeMenu, dropdown))
                    return;

                _detachActiveMenu?.Invoke();
                _detachActiveMenu = null;
                _activeMenu = null;

                if (_activeMenuIndex != -1)
                {
                    _activeMenuIndex = -1;
                    InvalidateVisual();
                    ActiveMenuChanged?.Invoke(-1);
                }

                if (itemInvoked && IsMenuAccessActive)
                {
                    MacWindowRoot? root = MacWindowRoot.FindFor(this);
                    bool stillFocusedOnBar = root == null || ReferenceEquals(root.FocusManager.FocusedElement, this);
                    DeactivateAccessMode(restoreFocus: stillFocusedOnBar);
                }
            };

            dropdown.ItemInvoked += onInvoked;
            dropdown.Closed += onClosed;
            _detachActiveMenu = () =>
            {
                dropdown.ItemInvoked -= onInvoked;
                dropdown.Closed -= onClosed;
                dropdown.OwnerMenuBar = null;
                dropdown.OnBoundaryNavigateLeft = null;
                dropdown.OnBoundaryNavigateRight = null;
            };

            _activeMenu = dropdown;

            MacPopupLayer? layer = ResolvePopupLayer();
            if (layer != null)
            {
                MacRect anchor = GetMenuAnchorRect(index);
                dropdown.Show(layer, anchor, MacPopupPlacement.BottomStart, offset: 2f);
            }
        }
        finally
        {
            _suppressFocusLostDeactivate = false;
        }

        InvalidateVisual();
        ActiveMenuChanged?.Invoke(_activeMenuIndex);
    }

    /// <summary>
    /// Closes the currently open top-level or overflow dropdown menu, if any.
    /// </summary>
    public void CloseActiveMenu()
    {
        bool hadActiveIndex = _activeMenuIndex >= 0;
        bool hadOverflow = _isOverflowMenuOpen;
        if (!hadActiveIndex && !hadOverflow && _activeMenu == null)
            return;

        DetachAndCloseActiveDropdown();
        _activeMenuIndex = -1;
        _isOverflowMenuOpen = false;
        InvalidateVisual();
        if (hadActiveIndex)
            ActiveMenuChanged?.Invoke(-1);
    }

    private void DetachAndCloseActiveDropdown()
    {
        _detachActiveMenu?.Invoke();
        _detachActiveMenu = null;

        MacContextMenu? existing = _activeMenu;
        _activeMenu = null;
        existing?.Close();
    }

    private bool IsOwnedContextMenu(MacElement element) =>
        element is MacContextMenu ctx && ReferenceEquals(ctx.OwnerMenuBar, this);

    private bool IsOverflowSlot(int slotIndex) =>
        _overflowMenus.Count > 0 && slotIndex == _visibleMenuCount;

    private int GetTotalSlotCount() =>
        _visibleMenuCount + (_overflowMenus.Count > 0 ? 1 : 0);

    private bool IsNavigableSlot(int slotIndex)
    {
        if (slotIndex < 0)
            return false;

        if (IsOverflowSlot(slotIndex))
            return true;

        return slotIndex < _visibleMenuCount && slotIndex < _menus.Count && _menus[slotIndex].IsEnabled;
    }

    private int FindFirstNavigableSlot()
    {
        int total = GetTotalSlotCount();
        for (int i = 0; i < total; i++)
        {
            if (IsNavigableSlot(i))
                return i;
        }

        return -1;
    }

    private int FindLastNavigableSlot()
    {
        int total = GetTotalSlotCount();
        for (int i = total - 1; i >= 0; i--)
        {
            if (IsNavigableSlot(i))
                return i;
        }

        return -1;
    }

    private int ResolveInitialSlot(int initialIndex)
    {
        int total = GetTotalSlotCount();
        if (total <= 0)
            return -1;

        if (IsNavigableSlot(initialIndex))
            return initialIndex;

        if (initialIndex >= _visibleMenuCount && _overflowMenus.Count > 0)
            return _visibleMenuCount;

        int start = initialIndex < 0 ? 0 : (initialIndex % total);
        for (int step = 0; step < total; step++)
        {
            int candidate = (start + step) % total;
            if (IsNavigableSlot(candidate))
                return candidate;
        }

        return -1;
    }

    private void NavigateAdjacentSlot(int delta, bool openDropdown)
    {
        EnsureMenuLayout();
        int total = GetTotalSlotCount();
        if (total <= 0)
            return;

        int currentSlot;
        if (_isOverflowMenuOpen && _overflowMenus.Count > 0)
        {
            currentSlot = _visibleMenuCount;
        }
        else if (_activeMenuIndex >= 0)
        {
            currentSlot = _activeMenuIndex < _visibleMenuCount
                ? _activeMenuIndex
                : (_overflowMenus.Count > 0 ? _visibleMenuCount : Math.Max(0, _visibleMenuCount - 1));
        }
        else if (IsMenuAccessActive && FocusedMenuIndex >= 0)
        {
            currentSlot = FocusedMenuIndex < total ? FocusedMenuIndex : (total - 1);
        }
        else
        {
            currentSlot = delta > 0 ? -1 : total;
        }

        int targetSlot = -1;
        for (int step = 1; step <= total; step++)
        {
            int candidate = currentSlot < 0
                ? (step - 1)
                : currentSlot >= total
                    ? (total - step)
                    : ((currentSlot + delta * step) % total + total) % total;

            if (IsNavigableSlot(candidate))
            {
                targetSlot = candidate;
                break;
            }
        }

        if (targetSlot < 0)
            return;

        ApplySlotNavigation(targetSlot, openDropdown);
    }

    private void ApplySlotNavigation(int targetSlot, bool openDropdown)
    {
        if (!IsNavigableSlot(targetSlot))
            return;

        if (IsMenuAccessActive)
        {
            FocusedMenuIndex = targetSlot;
        }

        if (openDropdown)
        {
            if (IsOverflowSlot(targetSlot))
            {
                OpenOverflowMenu();
            }
            else
            {
                OpenMenu(targetSlot);
            }
        }
        else
        {
            InvalidateVisual();
        }
    }

    private bool CanRestoreFocusTo(MacElement? element, MacWindowRoot root)
    {
        if (element == null || ReferenceEquals(element, this))
            return false;

        if (root.IsAttachedToVisualTree && !element.IsAttachedToVisualTree)
            return false;

        if (!element.IsFocusable || !element.IsEffectivelyVisible || !element.IsEffectivelyEnabled)
            return false;

        MacElement? current = element;
        while (current != null)
        {
            if (ReferenceEquals(current, root))
                return true;
            current = current.Parent;
        }

        return false;
    }

    private MacPopupLayer? ResolvePopupLayer()
    {
        return PopupLayer ?? MacWindowRoot.FindFor(this)?.PopupLayer;
    }

    private MacTextStyle BuildHeaderStyle(MacTheme theme, MacMenuBarItem item, MacColor color)
    {
        return theme.Typography.Body with
        {
            FontSize = 13f,
            Weight = item.IsAppMenu ? MacFontWeight.SemiBold : MacFontWeight.Medium,
            Color = ApplyElementOpacity(color),
            Alignment = MacTextAlignment.Center,
            VerticalAlignment = MacVerticalAlignment.Center,
            Trimming = MacTextTrimming.None
        };
    }

    private MacTextStyle BuildOverflowButtonStyle(MacTheme theme, MacColor color)
    {
        return theme.Typography.Body with
        {
            FontSize = 13f,
            Weight = MacFontWeight.SemiBold,
            Color = ApplyElementOpacity(color),
            Alignment = MacTextAlignment.Center,
            VerticalAlignment = MacVerticalAlignment.Center,
            Trimming = MacTextTrimming.None
        };
    }

    private float MeasureOverflowButtonWidth(MacTheme theme)
    {
        MacTextStyle style = BuildOverflowButtonStyle(theme, theme.LabelColor);
        float glyphWidth = MacTextMetrics.MeasureSingleLineWidth(OverflowButtonGlyph, style);
        return Math.Max(OverflowButtonMinWidth, glyphWidth + OverflowButtonHorizontalPadding * 2f);
    }

    private void EnsureMenuLayout()
    {
        MacTheme theme = EffectiveTheme;
        if (!_menuLayoutDirty &&
            _lastLayoutBounds == Bounds &&
            _lastLayoutPadding == Padding &&
            ReferenceEquals(_lastLayoutTheme, theme))
        {
            return;
        }

        RebuildMenuRects(Bounds);
    }

    private void RebuildMenuRects(MacRect bounds)
    {
        MacTheme theme = EffectiveTheme;
        _menuRects.Clear();
        _overflowMenus.Clear();
        _visibleMenuCount = 0;
        _overflowButtonBounds = MacRect.Empty;

        _menuLayoutDirty = false;
        _lastLayoutBounds = bounds;
        _lastLayoutPadding = Padding;
        _lastLayoutTheme = theme;

        if (_menus.Count == 0)
        {
            if (_isOverflowMenuOpen)
                CloseOverflowMenu();
            return;
        }

        float leftEdge = bounds.Left + Padding.Left;
        float pillTop = bounds.Top + PillVerticalInset;
        float pillH = Math.Max(0f, bounds.Height - PillVerticalInset * 2f);

        var pillWidths = new float[_menus.Count];
        float totalWidth = 0f;
        for (int i = 0; i < _menus.Count; i++)
        {
            MacMenuBarItem menu = _menus[i];
            MacTextStyle style = BuildHeaderStyle(theme, menu, theme.LabelColor);
            float textW = MacTextMetrics.MeasureSingleLineWidth(menu.Title, style);
            float pillW = Math.Max(28f, textW + ItemHorizontalPadding * 2f);
            pillWidths[i] = pillW;
            totalWidth += pillW;
            if (i > 0)
                totalWidth += ItemGap;
        }

        // Before Arrange runs (Bounds is empty), lay out sequentially unconstrained so OpenMenu(i) works headless.
        if (bounds.IsEmpty)
        {
            float x = leftEdge;
            for (int i = 0; i < _menus.Count; i++)
            {
                float w = pillWidths[i];
                _menuRects.Add(new MacRect(x, pillTop, w, pillH));
                x += w + ItemGap;
            }
            _visibleMenuCount = _menus.Count;
            return;
        }

        float rightLimit = Math.Max(leftEdge, bounds.Right - Padding.Right);
        float availableWidth = Math.Max(0f, rightLimit - leftEdge);

        if (totalWidth <= availableWidth + 0.01f)
        {
            float x = leftEdge;
            for (int i = 0; i < _menus.Count; i++)
            {
                float w = pillWidths[i];
                _menuRects.Add(new MacRect(x, pillTop, w, pillH));
                x += w + ItemGap;
            }
            _visibleMenuCount = _menus.Count;
        }
        else
        {
            float overflowWidth = MeasureOverflowButtonWidth(theme);
            float x = leftEdge;
            int visible = 0;

            for (int i = 0; i < _menus.Count; i++)
            {
                float w = pillWidths[i];
                if (x + w + ItemGap + overflowWidth <= rightLimit + 0.01f)
                {
                    _menuRects.Add(new MacRect(x, pillTop, w, pillH));
                    x += w + ItemGap;
                    visible++;
                }
                else
                {
                    break;
                }
            }

            _visibleMenuCount = visible;
            for (int i = visible; i < _menus.Count; i++)
            {
                _overflowMenus.Add(_menus[i]);
            }

            float btnX;
            float btnW;
            if (visible > 0)
            {
                btnW = Math.Min(overflowWidth, Math.Max(0f, rightLimit - x));
                btnX = x;
            }
            else
            {
                float innerW = rightLimit - leftEdge;
                if (innerW >= overflowWidth)
                {
                    btnX = leftEdge;
                    btnW = overflowWidth;
                }
                else
                {
                    btnW = Math.Min(overflowWidth, Math.Max(0f, bounds.Width));
                    btnX = bounds.Left + Math.Max(0f, (bounds.Width - btnW) * 0.5f);
                }
            }

            _overflowButtonBounds = btnW > 0f ? new MacRect(btnX, pillTop, btnW, pillH) : MacRect.Empty;
        }

        if (_hoveredIndex >= _visibleMenuCount)
            _hoveredIndex = -1;

        if (_overflowMenus.Count == 0)
        {
            _isOverflowHovered = false;
            if (_isOverflowMenuOpen)
                CloseOverflowMenu();
        }

        if (_activeMenuIndex >= _visibleMenuCount)
        {
            CloseActiveMenu();
        }

        if (IsMenuAccessActive)
        {
            int maxSlot = _overflowMenus.Count > 0 ? _visibleMenuCount : (_visibleMenuCount - 1);
            if (maxSlot < 0)
            {
                DeactivateAccessMode(restoreFocus: false);
            }
            else
            {
                if (FocusedMenuIndex < 0 || FocusedMenuIndex > maxSlot)
                    FocusedMenuIndex = maxSlot;

                if (FocusedMenuIndex < _visibleMenuCount && !_menus[FocusedMenuIndex].IsEnabled)
                {
                    int fallback = ResolveInitialSlot(FocusedMenuIndex);
                    if (fallback >= 0)
                        FocusedMenuIndex = fallback;
                    else
                        DeactivateAccessMode(restoreFocus: false);
                }
            }
        }
    }

    private MacRect GetMenuAnchorRect(int index)
    {
        EnsureMenuLayout();

        if (index >= 0 && index < _menuRects.Count)
        {
            MacRect pill = _menuRects[index];
            float bottom = Bounds.IsEmpty ? pill.Bottom : Bounds.Bottom;
            return new MacRect(pill.Left, pill.Top, pill.Width, Math.Max(pill.Height, bottom - pill.Top));
        }

        if (_overflowMenus.Count > 0 && !_overflowButtonBounds.IsEmpty)
            return GetOverflowAnchorRect();

        return Bounds;
    }

    private MacRect GetOverflowAnchorRect()
    {
        EnsureMenuLayout();

        if (!_overflowButtonBounds.IsEmpty)
        {
            float bottom = Bounds.IsEmpty ? _overflowButtonBounds.Bottom : Bounds.Bottom;
            return new MacRect(
                _overflowButtonBounds.Left,
                _overflowButtonBounds.Top,
                _overflowButtonBounds.Width,
                Math.Max(_overflowButtonBounds.Height, bottom - _overflowButtonBounds.Top));
        }

        return Bounds;
    }

    private int HitTestMenu(MacPoint point)
    {
        EnsureMenuLayout();

        for (int i = 0; i < _visibleMenuCount && i < _menuRects.Count; i++)
        {
            MacRect hitRect = new(_menuRects[i].Left, Bounds.Top, _menuRects[i].Width, Bounds.Height);
            if (hitRect.Contains(point))
                return i;
        }

        return -1;
    }

    private bool HitTestOverflowButton(MacPoint point)
    {
        EnsureMenuLayout();

        if (_overflowMenus.Count == 0 || _overflowButtonBounds.IsEmpty)
            return false;

        MacRect hitRect = new(_overflowButtonBounds.Left, Bounds.Top, _overflowButtonBounds.Width, Bounds.Height);
        return hitRect.Contains(point);
    }

    private static bool IsAltAccessToggleKey(MacKeyEventArgs e)
    {
        // Win32, Linux X11, and Linux Wayland emit bare Alt key presses as MacKey.Unknown with MacKeyModifiers.Alt.
        if (e.Key == MacKey.Unknown && e.Modifiers == MacKeyModifiers.Alt)
            return true;

        // F10 without modifiers is the standard desktop menu-bar access toggle key.
        if (e.Key == MacKey.F10 && e.Modifiers == MacKeyModifiers.None)
            return true;

        return false;
    }

    private static bool TryGetMnemonicChar(MacKey key, out char ch)
    {
        if (key >= MacKey.A && key <= MacKey.Z)
        {
            ch = (char)('A' + ((int)key - (int)MacKey.A));
            return true;
        }

        if (key >= MacKey.D0 && key <= MacKey.D9)
        {
            ch = (char)('0' + ((int)key - (int)MacKey.D0));
            return true;
        }

        ch = '\0';
        return false;
    }

    private static bool MatchesMnemonic(string? title, char targetUpper)
    {
        if (string.IsNullOrEmpty(title))
            return false;

        string s = title!;
        // Honor explicit '&' mnemonic markers (e.g. "&File", "F&ormat") while skipping escaped "&&".
        for (int i = 0; i < s.Length - 1; i++)
        {
            if (s[i] == '&')
            {
                if (s[i + 1] == '&')
                {
                    i++;
                    continue;
                }

                if (char.IsLetterOrDigit(s[i + 1]))
                    return char.ToUpperInvariant(s[i + 1]) == targetUpper;
            }
        }

        for (int i = 0; i < s.Length; i++)
        {
            if (char.IsLetterOrDigit(s[i]))
                return char.ToUpperInvariant(s[i]) == targetUpper;
        }

        return false;
    }

    private bool TryJumpByMnemonic(char targetUpper, bool activateIfNeeded)
    {
        EnsureMenuLayout();

        if (_visibleMenuCount > 0)
        {
            int start = IsMenuAccessActive && FocusedMenuIndex >= 0 && FocusedMenuIndex < _visibleMenuCount
                ? (FocusedMenuIndex + 1) % _visibleMenuCount
                : 0;

            for (int step = 0; step < _visibleMenuCount; step++)
            {
                int idx = (start + step) % _visibleMenuCount;
                if (idx < _menus.Count && _menus[idx].IsEnabled && MatchesMnemonic(_menus[idx].Title, targetUpper))
                {
                    if (!IsMenuAccessActive)
                    {
                        if (!activateIfNeeded)
                            return false;
                        ActivateAccessMode(idx);
                    }
                    else
                    {
                        FocusedMenuIndex = idx;
                    }

                    OpenMenu(idx);
                    return true;
                }
            }
        }

        for (int j = 0; j < _overflowMenus.Count; j++)
        {
            if (_overflowMenus[j].IsEnabled && MatchesMnemonic(_overflowMenus[j].Title, targetUpper))
            {
                if (!IsMenuAccessActive)
                {
                    if (!activateIfNeeded)
                        return false;
                    ActivateAccessMode(_visibleMenuCount);
                }
                else
                {
                    FocusedMenuIndex = _visibleMenuCount;
                }

                OpenOverflowMenu();
                if (_activeMenu != null && j < _activeMenu.Items.Count)
                {
                    _activeMenu.HoveredIndex = j;
                }

                return true;
            }
        }

        return false;
    }

    public override void OnPointerMoved(MacPointerEventArgs e)
    {
        if (e == null || !IsEnabled)
            return;

        EnsureMenuLayout();

        int idx = HitTestMenu(e.Position);
        bool overflowHit = idx < 0 && HitTestOverflowButton(e.Position);
        bool enabledHit = (idx >= 0 && idx < _menus.Count && _menus[idx].IsEnabled) || overflowHit;
        Cursor = enabledHit ? MacCursorType.Hand : MacCursorType.Arrow;

        if (_hoveredIndex != idx || _isOverflowHovered != overflowHit)
        {
            _hoveredIndex = idx;
            _isOverflowHovered = overflowHit;
            InvalidateVisual();
        }

        // Native macOS behavior: hovering another top-level menu or overflow button while a menu is already open switches immediately.
        if (_activeMenuIndex >= 0 || _isOverflowMenuOpen)
        {
            if (overflowHit)
            {
                if (!_isOverflowMenuOpen)
                    OpenOverflowMenu();
            }
            else if (idx >= 0 && idx < _menus.Count && _menus[idx].IsEnabled && idx != _activeMenuIndex)
            {
                OpenMenu(idx);
            }
        }
    }

    public override void OnPointerExited(MacPointerEventArgs e)
    {
        Cursor = MacCursorType.Arrow;
        if (_hoveredIndex != -1 || _isOverflowHovered)
        {
            _hoveredIndex = -1;
            _isOverflowHovered = false;
            InvalidateVisual();
        }
    }

    public override void OnPointerPressed(MacPointerEventArgs e)
    {
        if (e == null || e.Button != MacPointerButton.Left || !IsEnabled)
            return;

        EnsureMenuLayout();

        if (HitTestOverflowButton(e.Position))
        {
            e.Handled = true;
            if (_isOverflowMenuOpen)
            {
                CloseOverflowMenu();
            }
            else
            {
                OpenOverflowMenu();
            }
            return;
        }

        int idx = HitTestMenu(e.Position);
        if (idx >= 0 && idx < _menus.Count && _menus[idx].IsEnabled)
        {
            e.Handled = true;
            if (_activeMenuIndex == idx)
            {
                CloseActiveMenu();
            }
            else
            {
                OpenMenu(idx);
            }
            return;
        }

        if (_activeMenuIndex >= 0 || _isOverflowMenuOpen || IsMenuAccessActive)
        {
            e.Handled = true;
            if (IsMenuAccessActive)
            {
                DeactivateAccessMode(restoreFocus: true);
            }
            else
            {
                CloseActiveMenu();
            }
        }
    }

    public override void OnPointerCaptureLost()
    {
        base.OnPointerCaptureLost();
        Cursor = MacCursorType.Arrow;
        _hoveredIndex = -1;
        _isOverflowHovered = false;

        if (IsMenuAccessActive)
        {
            DeactivateAccessMode(restoreFocus: false);
        }
        else
        {
            CloseActiveMenu();
        }

        InvalidateVisual();
    }

    protected override void OnDetachedFromVisualTree()
    {
        base.OnDetachedFromVisualTree();
        Cursor = MacCursorType.Arrow;
        _hoveredIndex = -1;
        _isOverflowHovered = false;

        if (IsMenuAccessActive)
        {
            DeactivateAccessMode(restoreFocus: false);
        }
        else
        {
            CloseActiveMenu();
        }

        _previousFocusElement = null;
        _previousFocusWasKeyboard = false;
    }

    public override void OnFocusChanged(bool isFocused)
    {
        base.OnFocusChanged(isFocused);
        if (!isFocused && IsMenuAccessActive && !_suppressFocusLostDeactivate)
        {
            DeactivateAccessMode(restoreFocus: false);
        }

        InvalidateVisual();
    }

    public override void OnKeyDown(MacKeyEventArgs e)
    {
        if (e == null || e.Handled || !IsEnabled)
            return;

        if (IsAltAccessToggleKey(e))
        {
            if (e.IsRepeat)
            {
                if (IsMenuAccessActive)
                    e.Handled = true;
                return;
            }

            if (HandleAltKeyActivation())
                e.Handled = true;
            return;
        }

        bool hasOpenDropdown = _activeMenuIndex >= 0 || _isOverflowMenuOpen || _activeMenu != null;

        switch (e.Key)
        {
            case MacKey.Escape:
                if (hasOpenDropdown)
                {
                    CloseActiveMenu();
                    if (IsMenuAccessActive)
                    {
                        MacWindowRoot? root = MacWindowRoot.FindFor(this);
                        if (root != null && !ReferenceEquals(root.FocusManager.FocusedElement, this))
                        {
                            _suppressFocusLostDeactivate = true;
                            try
                            {
                                root.FocusManager.SetFocus(this, fromPointer: false);
                            }
                            finally
                            {
                                _suppressFocusLostDeactivate = false;
                            }
                        }
                    }
                    e.Handled = true;
                }
                else if (IsMenuAccessActive)
                {
                    DeactivateAccessMode(restoreFocus: true);
                    e.Handled = true;
                }
                return;

            case MacKey.Right:
                if (hasOpenDropdown || IsMenuAccessActive)
                {
                    NavigateAdjacentSlot(+1, openDropdown: hasOpenDropdown);
                    e.Handled = true;
                }
                return;

            case MacKey.Left:
                if (hasOpenDropdown || IsMenuAccessActive)
                {
                    NavigateAdjacentSlot(-1, openDropdown: hasOpenDropdown);
                    e.Handled = true;
                }
                return;

            case MacKey.Home:
                if (hasOpenDropdown || IsMenuAccessActive)
                {
                    EnsureMenuLayout();
                    int first = FindFirstNavigableSlot();
                    if (first >= 0)
                    {
                        ApplySlotNavigation(first, openDropdown: hasOpenDropdown);
                        e.Handled = true;
                    }
                }
                return;

            case MacKey.End:
                if (hasOpenDropdown || IsMenuAccessActive)
                {
                    EnsureMenuLayout();
                    int last = FindLastNavigableSlot();
                    if (last >= 0)
                    {
                        ApplySlotNavigation(last, openDropdown: hasOpenDropdown);
                        e.Handled = true;
                    }
                }
                return;

            case MacKey.Down:
            case MacKey.Enter:
            case MacKey.Space:
                if (!hasOpenDropdown)
                {
                    EnsureMenuLayout();
                    int targetSlot = -1;
                    if (IsMenuAccessActive && IsNavigableSlot(FocusedMenuIndex))
                    {
                        targetSlot = FocusedMenuIndex;
                    }
                    else if (_isOverflowHovered && _overflowMenus.Count > 0)
                    {
                        targetSlot = _visibleMenuCount;
                    }
                    else if (_hoveredIndex >= 0 && _hoveredIndex < _visibleMenuCount && _menus[_hoveredIndex].IsEnabled)
                    {
                        targetSlot = _hoveredIndex;
                    }
                    else
                    {
                        targetSlot = FindFirstNavigableSlot();
                    }

                    if (targetSlot >= 0)
                    {
                        if (IsOverflowSlot(targetSlot))
                        {
                            OpenOverflowMenu();
                            e.Handled = true;
                        }
                        else if (targetSlot < _menus.Count && _menus[targetSlot].IsEnabled)
                        {
                            OpenMenu(targetSlot);
                            e.Handled = true;
                        }
                    }
                }
                return;
        }

        if (_menus.Count == 0)
            return;

        // Mnemonic / first-letter jump while access mode is active (or via direct Alt+<Letter>).
        bool allowMnemonic =
            (IsMenuAccessActive && (e.Modifiers & (MacKeyModifiers.Control | MacKeyModifiers.Meta)) == 0) ||
            e.Modifiers == MacKeyModifiers.Alt;

        if (allowMnemonic && TryGetMnemonicChar(e.Key, out char mnemonic))
        {
            if (TryJumpByMnemonic(mnemonic, activateIfNeeded: e.Modifiers == MacKeyModifiers.Alt))
            {
                e.Handled = true;
            }
        }
    }

    protected override MacSize MeasureOverride(MacSize availableSize)
    {
        MacTheme theme = EffectiveTheme;
        float h = Height ?? DefaultHeight;
        float contentW = Padding.Horizontal;

        for (int i = 0; i < _menus.Count; i++)
        {
            MacMenuBarItem menu = _menus[i];
            MacTextStyle style = BuildHeaderStyle(theme, menu, theme.LabelColor);
            float pillW = Math.Max(28f, MacTextMetrics.MeasureSingleLineWidth(menu.Title, style) + ItemHorizontalPadding * 2f);
            contentW += pillW;
            if (i > 0) contentW += ItemGap;
        }

        float w = float.IsInfinity(availableSize.Width) ? Math.Max(320f, contentW) : availableSize.Width;
        return new MacSize(w, h);
    }

    protected override void ArrangeOverride(MacRect bounds)
    {
        RebuildMenuRects(bounds);
    }

    private void DrawMenuPillBackground(
        IMacCanvas canvas,
        MacTheme theme,
        MacRect rect,
        MacCornerRadius pillCorner,
        bool isActive,
        bool isKeyboardFocused,
        bool isHovered)
    {
        if (isActive)
        {
            canvas.DrawRoundRect(
                rect,
                pillCorner,
                MacLinearGradientBrush.Vertical(
                    ApplyElementOpacity(theme.AccentLight),
                    ApplyElementOpacity(theme.AccentColor)),
                squircle: true);
        }
        else if (isKeyboardFocused)
        {
            MacColor focusFill = theme.IsDark
                ? theme.AccentColor.WithOpacity(0.28)
                : theme.AccentColor.WithOpacity(0.16);
            MacColor focusStroke = theme.IsDark
                ? theme.AccentLight.WithOpacity(0.68)
                : theme.AccentColor.WithOpacity(0.55);
            canvas.DrawRoundRect(
                rect,
                pillCorner,
                new MacSolidBrush(ApplyElementOpacity(focusFill)),
                stroke: ApplyElementOpacity(focusStroke),
                strokeWidth: 1.25f,
                squircle: true);
        }
        else if (isHovered)
        {
            MacColor hoverBg = theme.IsDark
                ? MacColor.FromRgba(255, 255, 255, 0.10)
                : MacColor.FromRgba(0, 0, 0, 0.065);
            canvas.DrawRoundRect(
                rect,
                pillCorner,
                new MacSolidBrush(ApplyElementOpacity(hoverBg)),
                squircle: true);
        }
    }

    protected override void OnRender(IMacCanvas canvas)
    {
        if (Bounds.IsEmpty)
            return;

        EnsureMenuLayout();

        MacTheme theme = EffectiveTheme;

        // 1. Authentic macOS translucent menu bar backdrop
        if (theme.IsLiquidGlass)
        {
            MacColor topTint = theme.IsDark
                ? MacColor.FromRgba(34, 37, 45, 0.78)
                : MacColor.FromRgba(252, 253, 255, 0.80);
            MacColor bottomTint = theme.IsDark
                ? MacColor.FromRgba(26, 29, 36, 0.72)
                : MacColor.FromRgba(244, 246, 250, 0.74);

            canvas.DrawRect(
                Bounds,
                MacLinearGradientBrush.Vertical(ApplyElementOpacity(topTint), ApplyElementOpacity(bottomTint)));

            MacColor glint = theme.IsDark
                ? MacColor.FromRgba(255, 255, 255, 0.14)
                : MacColor.FromRgba(255, 255, 255, 0.86);
            canvas.DrawLine(
                new MacPoint(Bounds.Left, Bounds.Top + 0.5f),
                new MacPoint(Bounds.Right, Bounds.Top + 0.5f),
                ApplyElementOpacity(glint),
                1f,
                roundCap: false);
        }
        else
        {
            MacColor topBg = theme.IsDark ? theme.TitleBarBackground.Lighten(3) : theme.TitleBarBackground.Lighten(2);
            canvas.DrawRect(
                Bounds,
                MacLinearGradientBrush.Vertical(ApplyElementOpacity(topBg), ApplyElementOpacity(theme.TitleBarBackground)));
        }

        // Bottom hairline divider
        canvas.DrawLine(
            new MacPoint(Bounds.Left, Bounds.Bottom - 0.5f),
            new MacPoint(Bounds.Right, Bounds.Bottom - 0.5f),
            ApplyElementOpacity(theme.SeparatorColor),
            1f,
            roundCap: false);

        // 2. Visible top-level menu pills & labels
        float pillRadius = theme.IsLiquidGlass ? 6.5f : 4.5f;
        MacCornerRadius pillCorner = new(pillRadius);

        for (int i = 0; i < _visibleMenuCount && i < _menus.Count && i < _menuRects.Count; i++)
        {
            MacMenuBarItem menu = _menus[i];
            MacRect rect = _menuRects[i];
            if (rect.Left > Bounds.Right)
                break;

            bool isActive = i == _activeMenuIndex;
            bool isKeyboardFocused = IsMenuAccessActive && i == FocusedMenuIndex && menu.IsEnabled;
            bool isHovered = i == _hoveredIndex && _activeMenuIndex < 0 && !_isOverflowMenuOpen && menu.IsEnabled;

            DrawMenuPillBackground(canvas, theme, rect, pillCorner, isActive, isKeyboardFocused, isHovered);

            MacColor fg = !menu.IsEnabled
                ? theme.TertiaryLabelColor
                : isActive
                    ? theme.AccentForegroundColor
                    : theme.LabelColor;

            MacTextStyle textStyle = BuildHeaderStyle(theme, menu, fg);
            canvas.DrawText(menu.Title, rect, textStyle);
        }

        // 3. Horizontal overflow "»" trigger button
        if (_overflowMenus.Count > 0 && !_overflowButtonBounds.IsEmpty)
        {
            bool isOverflowActive = _isOverflowMenuOpen;
            bool isOverflowFocused = IsMenuAccessActive && FocusedMenuIndex == _visibleMenuCount;
            bool isOverflowHovered = _isOverflowHovered && _activeMenuIndex < 0 && !_isOverflowMenuOpen;

            DrawMenuPillBackground(
                canvas,
                theme,
                _overflowButtonBounds,
                pillCorner,
                isOverflowActive,
                isOverflowFocused,
                isOverflowHovered);

            MacColor overflowFg = isOverflowActive ? theme.AccentForegroundColor : theme.LabelColor;
            MacTextStyle overflowStyle = BuildOverflowButtonStyle(theme, overflowFg);
            canvas.DrawText(OverflowButtonGlyph, _overflowButtonBounds, overflowStyle);
        }
    }

    public override MacAccessibilityRole GetAccessibilityRole() => MacAccessibilityRole.MenuBar;

    public override string GetAccessibilityName()
    {
        if (!string.IsNullOrWhiteSpace(AccessibilityName))
            return AccessibilityName!;
        if (!string.IsNullOrWhiteSpace(Name))
            return Name!;
        return "Menu Bar";
    }

    public override string? GetAccessibilityValue() =>
        _menus.Count == 1
            ? "1 menu"
            : string.Format(CultureInfo.InvariantCulture, "{0} menus", _menus.Count);
}
