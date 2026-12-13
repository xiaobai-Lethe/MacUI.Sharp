using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Core;
using MacUI.Sharp.Overlay;
using MacUI.Sharp.Primitives;
using MacUI.Sharp.Theme;

namespace MacUI.Sharp.Controls;

/// <summary>
/// Authentic Apple macOS Sequoia &amp; Tahoe Liquid Glass frosted context menu featuring
/// Squircle vibrancy chrome, <see cref="MacTheme.PopupShadow"/> elevation, rounded accent selection pills
/// with crisp white foregrounds, checkmarks, SF-style icons, right-aligned shortcut hints,
/// cascading nested submenus via <see cref="MacPopupLayer"/>, and complete keyboard navigation.
/// </summary>
public class MacContextMenu : MacElement
{
    private const float ClassicRowHeight = 24f;
    private const float GlassRowHeight = 26f;
    private const float SeparatorRowHeight = 9f;
    private const float DefaultMinMenuWidth = 172f;
    private const float DefaultMaxMenuWidth = 360f;

    private readonly List<MacMenuItem> _items = new();
    private int _hoveredIndex = -1;
    private int _pressedIndex = -1;
    private int _openSubmenuIndex = -1;

    private MacContextMenu? _parentMenu;
    private MacContextMenu? _openSubmenu;
    private MacPopupLayer? _hostLayer;
    private MacPopupEntry? _activeEntry;
    private bool _isOpen;
    private bool _deferClosedEvent;
    private bool _pendingClosedEvent;

    /// <summary>
    /// Raised when an enabled leaf <see cref="MacMenuItem"/> in this menu or any nested submenu is activated.
    /// </summary>
    public event Action<MacMenuItem>? ItemInvoked;

    /// <summary>
    /// Raised immediately after this context menu closes.
    /// </summary>
    public event Action? Closed;

    /// <summary>
    /// Internal hook used by <see cref="MacMenuBar"/> so hover and click events over the menu bar
    /// pass through seamlessly while a dropdown menu is open.
    /// </summary>
    internal MacMenuBar? OwnerMenuBar { get; set; }

    /// <summary>
    /// Internal callback invoked when Left arrow is pressed at the root menu level.
    /// </summary>
    internal Action? OnBoundaryNavigateLeft { get; set; }

    /// <summary>
    /// Internal callback invoked when Right arrow is pressed on a non-submenu item at the root menu level.
    /// </summary>
    internal Action? OnBoundaryNavigateRight { get; set; }

    public MacContextMenu()
    {
        Padding = new MacThickness(5f, 5f);
        IsFocusable = true;
        MinWidth = DefaultMinMenuWidth;
    }

    public MacContextMenu(IEnumerable<MacMenuItem> items)
        : this()
    {
        if (items == null)
            throw new ArgumentNullException(nameof(items));

        _items.AddRange(items);
    }

    /// <summary>
    /// Mutable list of menu items displayed in this context menu.
    /// </summary>
    public List<MacMenuItem> Items => _items;

    /// <summary>
    /// Index of the currently hovered or keyboard-focused menu item, or <c>-1</c> if none.
    /// </summary>
    public int HoveredIndex
    {
        get => _hoveredIndex;
        set
        {
            int next = (value >= 0 && value < _items.Count && IsSelectable(_items[value])) ? value : -1;
            if (_hoveredIndex == next)
                return;

            _hoveredIndex = next;
            InvalidateVisual();
        }
    }

    /// <summary>
    /// Index of the item whose cascading child submenu is currently open, or <c>-1</c> if none.
    /// </summary>
    public int OpenSubmenuIndex => _openSubmenuIndex;

    /// <summary>
    /// Currently open cascading child submenu, or <see langword="null"/> if none is open.
    /// </summary>
    public MacContextMenu? OpenSubmenu => _openSubmenu;

    /// <summary>
    /// Indicates whether this context menu is currently open in a <see cref="MacPopupLayer"/>.
    /// </summary>
    public bool IsOpen => _isOpen;

    /// <summary>
    /// Appends an existing <see cref="MacMenuItem"/> to this menu.
    /// </summary>
    public MacMenuItem AddItem(MacMenuItem item)
    {
        if (item == null)
            throw new ArgumentNullException(nameof(item));

        _items.Add(item);
        InvalidateMeasure();
        InvalidateVisual();
        return item;
    }

    /// <summary>
    /// Creates and appends a command <see cref="MacMenuItem"/> to this menu.
    /// </summary>
    public MacMenuItem AddItem(
        string title,
        Action? onClick = null,
        string? shortcutText = null,
        MacIconGlyph icon = MacIconGlyph.None,
        bool isDestructive = false,
        bool isChecked = false,
        bool isEnabled = true,
        string? id = null)
    {
        var item = MacMenuItem.Action(title, onClick, shortcutText, icon, isDestructive, isChecked, isEnabled, id);
        return AddItem(item);
    }

    /// <summary>
    /// Appends a horizontal macOS separator line to this menu.
    /// </summary>
    public MacMenuItem AddSeparator()
    {
        return AddItem(MacMenuItem.Separator());
    }

    /// <summary>
    /// Opens this context menu inside <paramref name="layer"/> at the specified window DIP <paramref name="position"/>.
    /// </summary>
    public void Show(MacPopupLayer layer, MacPoint position)
    {
        Show(layer, new MacRect(position.X, position.Y, 1f, 1f), MacPopupPlacement.BottomStart, offset: 0f);
    }

    /// <summary>
    /// Opens this context menu inside <paramref name="layer"/> anchored to <paramref name="anchor"/>.
    /// </summary>
    public void Show(
        MacPopupLayer layer,
        MacRect anchor,
        MacPopupPlacement placement = MacPopupPlacement.BottomStart,
        float offset = 2f)
    {
        if (layer == null)
            throw new ArgumentNullException(nameof(layer));

        if (_isOpen)
            Close();

        _hostLayer = layer;
        _isOpen = true;
        _pressedIndex = -1;

        _activeEntry = layer.Open(
            this,
            anchor,
            placement,
            offset,
            lightDismiss: true,
            closeOnEscape: true,
            onClosed: HandleEntryClosed);

        MacWindowRoot.FindFor(layer)?.FocusManager.SetFocus(this);
        InvalidateMeasure();
        InvalidateVisual();
    }

    /// <summary>
    /// Resolves the hosting <see cref="MacPopupLayer"/> via <see cref="MacWindowRoot.FindFor(MacElement?)"/>
    /// and shows this context menu at <paramref name="position"/>.
    /// Returns <see langword="true"/> if a hosting popup layer was found.
    /// </summary>
    public bool ShowFor(MacElement owner, MacPoint position)
    {
        if (owner == null)
            throw new ArgumentNullException(nameof(owner));

        MacPopupLayer? layer = MacWindowRoot.FindFor(owner)?.PopupLayer;
        if (layer == null)
            return false;

        Show(layer, position);
        return true;
    }

    /// <summary>
    /// Closes this context menu and any open cascading submenus.
    /// </summary>
    public void Close()
    {
        CloseSubmenu();

        if (!_isOpen)
            return;

        MacPopupLayer? layer = _hostLayer;
        MacPopupEntry? entry = _activeEntry;

        if (layer != null && entry != null && layer.Close(entry))
            return;

        HandleEntryClosed();
    }

    /// <summary>
    /// Closes only the currently open child submenu, if any.
    /// </summary>
    public void CloseSubmenu()
    {
        if (_openSubmenu == null)
        {
            _openSubmenuIndex = -1;
            return;
        }

        MacContextMenu sub = _openSubmenu;
        _openSubmenu = null;
        _openSubmenuIndex = -1;
        sub.Close();
        InvalidateVisual();
    }

    /// <summary>
    /// Programmatically invokes the menu item at <paramref name="index"/> if it is enabled and actionable.
    /// </summary>
    public bool InvokeItem(int index)
    {
        if (index < 0 || index >= _items.Count)
            return false;

        MacMenuItem item = _items[index];
        if (!IsSelectable(item))
            return false;

        if (item.HasSubItems)
        {
            OpenSubmenuFor(index, selectFirstItem: true);
            return true;
        }

        InvokeLeafItem(item);
        return true;
    }

    private void InvokeLeafItem(MacMenuItem item)
    {
        MacContextMenu root = GetRootMenu();
        root._deferClosedEvent = true;
        try
        {
            root.Close();
        }
        finally
        {
            root._deferClosedEvent = false;
        }

        try
        {
            item.OnClick?.Invoke();
            NotifyItemInvokedUpward(item);
        }
        finally
        {
            if (root._pendingClosedEvent)
            {
                root._pendingClosedEvent = false;
                root.Closed?.Invoke();
            }
        }
    }

    private void NotifyItemInvokedUpward(MacMenuItem item)
    {
        ItemInvoked?.Invoke(item);
        _parentMenu?.NotifyItemInvokedUpward(item);
    }

    private MacContextMenu GetRootMenu()
    {
        MacContextMenu cursor = this;
        while (cursor._parentMenu != null)
            cursor = cursor._parentMenu;
        return cursor;
    }

    private void HandleEntryClosed()
    {
        CloseSubmenu();

        if (!_isOpen && _activeEntry == null && _hostLayer == null)
            return;

        MacPopupLayer? previousLayer = _hostLayer;
        _isOpen = false;
        _activeEntry = null;
        _hostLayer = null;
        _hoveredIndex = -1;
        _pressedIndex = -1;

        if (_parentMenu != null && ReferenceEquals(_parentMenu._openSubmenu, this))
        {
            _parentMenu._openSubmenu = null;
            _parentMenu._openSubmenuIndex = -1;
            _parentMenu.InvalidateVisual();

            if (_parentMenu._isOpen && previousLayer != null)
            {
                MacWindowRoot.FindFor(previousLayer)?.FocusManager.SetFocus(_parentMenu);
            }
        }

        InvalidateVisual();
        if (_deferClosedEvent)
        {
            _pendingClosedEvent = true;
        }
        else
        {
            Closed?.Invoke();
        }
    }

    private void OpenSubmenuFor(int index, bool selectFirstItem)
    {
        if (index < 0 || index >= _items.Count)
            return;

        MacMenuItem item = _items[index];
        if (!IsSelectable(item) || !item.HasSubItems)
            return;

        if (_openSubmenuIndex == index && _openSubmenu != null)
        {
            if (selectFirstItem)
            {
                _openSubmenu.SelectFirstSelectable();
                if (_hostLayer != null)
                    MacWindowRoot.FindFor(_hostLayer)?.FocusManager.SetFocus(_openSubmenu);
            }
            return;
        }

        CloseSubmenu();

        var submenu = new MacContextMenu(item.SubItems)
        {
            LocalTheme = LocalTheme,
            _parentMenu = this,
            OwnerMenuBar = OwnerMenuBar
        };

        _openSubmenu = submenu;
        _openSubmenuIndex = index;

        if (_hostLayer != null)
        {
            MacRect rowRect = GetItemRect(index);
            MacRect anchor = !rowRect.IsEmpty
                ? new MacRect(Bounds.Left, rowRect.Top - Padding.Top, Bounds.Width, rowRect.Height)
                : Bounds;

            submenu.Show(_hostLayer, anchor, MacPopupPlacement.RightStart, offset: -2f);
        }

        if (selectFirstItem)
        {
            submenu.SelectFirstSelectable();
        }

        InvalidateVisual();
    }

    private void SelectFirstSelectable()
    {
        for (int i = 0; i < _items.Count; i++)
        {
            if (IsSelectable(_items[i]))
            {
                HoveredIndex = i;
                return;
            }
        }
        HoveredIndex = -1;
    }

    private void MoveSelection(int direction)
    {
        int count = _items.Count;
        if (count == 0)
            return;

        int start = _hoveredIndex;
        for (int step = 1; step <= count; step++)
        {
            int candidate;
            if (start < 0)
            {
                candidate = direction > 0 ? (step - 1) : (count - step);
            }
            else
            {
                candidate = ((start + direction * step) % count + count) % count;
            }

            if (IsSelectable(_items[candidate]))
            {
                HoveredIndex = candidate;
                if (_openSubmenuIndex >= 0 && _openSubmenuIndex != candidate)
                    CloseSubmenu();
                return;
            }
        }
    }

    private static bool IsSelectable(MacMenuItem item) => !item.IsSeparator && item.IsEnabled;

    private float GetRowHeight(MacTheme theme) => theme.IsLiquidGlass ? GlassRowHeight : ClassicRowHeight;

    private MacRect GetItemRect(int index)
    {
        if (Bounds.IsEmpty || index < 0 || index >= _items.Count)
            return MacRect.Empty;

        MacTheme theme = EffectiveTheme;
        float rowH = GetRowHeight(theme);
        MacRect inner = Bounds.Deflate(Padding);
        float y = inner.Top;

        for (int i = 0; i < _items.Count; i++)
        {
            float h = _items[i].IsSeparator ? SeparatorRowHeight : rowH;
            if (i == index)
                return new MacRect(inner.Left, y, inner.Width, h);
            y += h;
        }

        return MacRect.Empty;
    }

    private int HitTestItem(MacPoint point)
    {
        if (Bounds.IsEmpty)
            return -1;

        MacRect inner = Bounds.Deflate(Padding);
        if (!inner.Contains(point))
            return -1;

        MacTheme theme = EffectiveTheme;
        float rowH = GetRowHeight(theme);
        float y = inner.Top;

        for (int i = 0; i < _items.Count; i++)
        {
            float h = _items[i].IsSeparator ? SeparatorRowHeight : rowH;
            if (point.Y >= y && point.Y < y + h)
                return i;
            y += h;
        }

        return -1;
    }

    public override MacElement? HitTest(MacPoint point)
    {
        MacElement? hit = base.HitTest(point);
        if (hit != null)
            return hit;

        // Forward pointer hits inside an owning MacMenuBar so hover-while-open and toggle-close work seamlessly.
        if (OwnerMenuBar != null && OwnerMenuBar.IsVisible && !OwnerMenuBar.Bounds.IsEmpty && OwnerMenuBar.Bounds.Contains(point))
            return OwnerMenuBar;

        return null;
    }

    public override void OnPointerMoved(MacPointerEventArgs e)
    {
        if (e == null || !IsEnabled)
            return;

        int idx = HitTestItem(e.Position);
        if (idx >= 0 && IsSelectable(_items[idx]))
        {
            Cursor = MacCursorType.Hand;
            HoveredIndex = idx;

            if (_items[idx].HasSubItems)
            {
                OpenSubmenuFor(idx, selectFirstItem: false);
            }
            else if (_openSubmenu != null)
            {
                CloseSubmenu();
            }
        }
        else
        {
            Cursor = MacCursorType.Arrow;
            if (_openSubmenu == null)
                HoveredIndex = -1;
        }
    }

    public override void OnPointerExited(MacPointerEventArgs e)
    {
        Cursor = MacCursorType.Arrow;
        if (_openSubmenu != null && _openSubmenuIndex >= 0)
        {
            // Keep parent item visually anchored while pointer moves into child submenu.
            HoveredIndex = _openSubmenuIndex;
        }
        else
        {
            HoveredIndex = -1;
        }
    }

    public override void OnPointerPressed(MacPointerEventArgs e)
    {
        if (e == null || e.Button != MacPointerButton.Left || !IsEnabled)
            return;

        int idx = HitTestItem(e.Position);
        if (idx < 0 || !IsSelectable(_items[idx]))
        {
            e.Handled = true;
            return;
        }

        HoveredIndex = idx;
        e.Handled = true;

        if (_items[idx].HasSubItems)
        {
            _pressedIndex = -1;
            OpenSubmenuFor(idx, selectFirstItem: false);
            return;
        }

        if (_openSubmenu != null)
            CloseSubmenu();

        _pressedIndex = idx;
        InvalidateVisual();
    }

    public override void OnPointerReleased(MacPointerEventArgs e)
    {
        if (e == null || !IsEnabled)
            return;

        int pressed = _pressedIndex;
        _pressedIndex = -1;

        int idx = HitTestItem(e.Position);
        if (idx >= 0 && IsSelectable(_items[idx]) && !_items[idx].HasSubItems)
        {
            if (pressed < 0 || pressed == idx)
            {
                e.Handled = true;
                InvokeLeafItem(_items[idx]);
                return;
            }
        }

        InvalidateVisual();
    }

    public override void OnKeyDown(MacKeyEventArgs e)
    {
        if (e == null || e.Handled || !IsEnabled)
            return;

        if (_openSubmenu != null)
        {
            _openSubmenu.OnKeyDown(e);
            if (e.Handled)
                return;
        }

        switch (e.Key)
        {
            case MacKey.Down:
                MoveSelection(+1);
                e.Handled = true;
                break;

            case MacKey.Up:
                MoveSelection(-1);
                e.Handled = true;
                break;

            case MacKey.Home:
                SelectFirstSelectable();
                e.Handled = true;
                break;

            case MacKey.End:
                for (int i = _items.Count - 1; i >= 0; i--)
                {
                    if (IsSelectable(_items[i]))
                    {
                        HoveredIndex = i;
                        break;
                    }
                }
                e.Handled = true;
                break;

            case MacKey.Right:
                if (_hoveredIndex >= 0 && _hoveredIndex < _items.Count && _items[_hoveredIndex].HasSubItems)
                {
                    OpenSubmenuFor(_hoveredIndex, selectFirstItem: true);
                    e.Handled = true;
                }
                else if (_parentMenu == null && OnBoundaryNavigateRight != null)
                {
                    OnBoundaryNavigateRight.Invoke();
                    e.Handled = true;
                }
                break;

            case MacKey.Left:
                if (_parentMenu != null)
                {
                    Close();
                    e.Handled = true;
                }
                else if (OnBoundaryNavigateLeft != null)
                {
                    OnBoundaryNavigateLeft.Invoke();
                    e.Handled = true;
                }
                break;

            case MacKey.Enter:
            case MacKey.Space:
                if (_hoveredIndex >= 0 && _hoveredIndex < _items.Count)
                {
                    InvokeItem(_hoveredIndex);
                    e.Handled = true;
                }
                break;

            case MacKey.Escape:
                Close();
                e.Handled = true;
                break;
        }
    }

    private void InspectColumns(out bool anyChecked, out bool anyIcon, out bool anyShortcut, out bool anySubmenu)
    {
        anyChecked = false;
        anyIcon = false;
        anyShortcut = false;
        anySubmenu = false;

        for (int i = 0; i < _items.Count; i++)
        {
            MacMenuItem item = _items[i];
            if (item.IsSeparator)
                continue;

            if (item.IsChecked) anyChecked = true;
            if (item.Icon != MacIconGlyph.None) anyIcon = true;
            if (!string.IsNullOrWhiteSpace(item.ShortcutText)) anyShortcut = true;
            if (item.HasSubItems) anySubmenu = true;
        }
    }

    protected override MacSize MeasureOverride(MacSize availableSize)
    {
        MacTheme theme = EffectiveTheme;
        float rowH = GetRowHeight(theme);
        InspectColumns(out bool anyChecked, out bool anyIcon, out bool anyShortcut, out bool anySubmenu);

        MacTextStyle titleStyle = theme.Typography.Body with { FontSize = 13f, Weight = MacFontWeight.Regular };
        MacTextStyle shortcutStyle = theme.Typography.Body with { FontSize = 12f, Weight = MacFontWeight.Regular };

        float leftColsW = 9f; // pill left inset
        if (anyChecked) leftColsW += 16f;
        if (anyIcon) leftColsW += 21f;

        float rightColsW = 9f; // pill right inset
        if (anySubmenu) rightColsW += 16f;

        float maxRowContentW = 0f;
        float totalH = Padding.Vertical;

        for (int i = 0; i < _items.Count; i++)
        {
            MacMenuItem item = _items[i];
            if (item.IsSeparator)
            {
                totalH += SeparatorRowHeight;
                continue;
            }

            totalH += rowH;

            float titleW = MacTextMetrics.MeasureSingleLineWidth(item.Title, titleStyle);
            float shortcutW = !string.IsNullOrWhiteSpace(item.ShortcutText)
                ? 22f + MacTextMetrics.MeasureSingleLineWidth(item.ShortcutText!, shortcutStyle)
                : (anyShortcut ? 12f : 0f);

            float rowW = leftColsW + titleW + shortcutW + rightColsW;
            if (rowW > maxRowContentW)
                maxRowContentW = rowW;
        }

        float desiredW = Math.Max(MinWidth, maxRowContentW + Padding.Horizontal + 6f);
        float maxW = float.IsInfinity(availableSize.Width) ? DefaultMaxMenuWidth : Math.Min(DefaultMaxMenuWidth, availableSize.Width);
        if (maxW > 0f && desiredW > maxW)
            desiredW = maxW;

        return new MacSize(desiredW, Math.Max(rowH + Padding.Vertical, totalH));
    }

    protected override void OnRender(IMacCanvas canvas)
    {
        if (Bounds.IsEmpty)
            return;

        MacTheme theme = EffectiveTheme;
        float radius = theme.IsLiquidGlass ? 13f : 8f;
        MacCornerRadius corner = new(radius);
        MacBackdropBlurStyle glass = theme.OverlayGlass;

        // 1. Elevated macOS menu shadow
        canvas.DrawShadow(Bounds, corner, theme.PopupShadow, squircle: true);

        // 2. Frosted vibrancy / Liquid Glass surface
        canvas.DrawBackdropBlur(Bounds, corner, glass, squircle: true);

        // 3. Outer contrast edge in Dark mode
        if (theme.IsDark)
        {
            canvas.DrawRoundRect(
                Bounds.Inflate(0.5f, 0.5f),
                new MacCornerRadius(radius + 0.5f),
                fill: null,
                stroke: ApplyElementOpacity(MacColor.FromRgba(0, 0, 0, 0.48)),
                strokeWidth: 0.8f,
                squircle: true);
        }

        // 4. Specular outer perimeter border
        canvas.DrawRoundRect(
            Bounds,
            corner,
            fill: null,
            stroke: ApplyElementOpacity(glass.SpecularBorderColor),
            strokeWidth: glass.BorderThickness,
            squircle: true);

        // 5. Top specular rim highlight
        if (glass.TopSpecularHighlight.HasValue && Bounds.Width > radius * 2f)
        {
            float rimInset = Math.Min(radius, Bounds.Width * 0.25f);
            canvas.DrawLine(
                new MacPoint(Bounds.Left + rimInset, Bounds.Top + 0.85f),
                new MacPoint(Bounds.Right - rimInset, Bounds.Top + 0.85f),
                ApplyElementOpacity(glass.TopSpecularHighlight.Value),
                1.0f,
                roundCap: true);
        }

        // 6. Menu items & separators
        InspectColumns(out bool anyChecked, out bool anyIcon, out _, out bool anySubmenu);

        MacRect inner = Bounds.Deflate(Padding);
        float rowH = GetRowHeight(theme);
        float pillRadius = theme.IsLiquidGlass ? 8f : 5f;
        MacCornerRadius pillCorner = new(pillRadius);
        float y = inner.Top;

        for (int i = 0; i < _items.Count; i++)
        {
            MacMenuItem item = _items[i];

            if (item.IsSeparator)
            {
                float sepY = y + SeparatorRowHeight * 0.5f;
                canvas.DrawLine(
                    new MacPoint(inner.Left + 9f, sepY),
                    new MacPoint(inner.Right - 9f, sepY),
                    ApplyElementOpacity(theme.SeparatorColor),
                    1f,
                    roundCap: false);
                y += SeparatorRowHeight;
                continue;
            }

            MacRect rowRect = new(inner.Left, y, inner.Width, rowH);
            y += rowH;

            if (rowRect.Top > Bounds.Bottom)
                break;

            bool selectable = IsSelectable(item);
            bool highlighted = selectable && (i == _hoveredIndex || i == _openSubmenuIndex);
            bool pressed = selectable && i == _pressedIndex;

            if (highlighted)
            {
                MacColor topFill;
                MacColor bottomFill;
                if (item.IsDestructive)
                {
                    MacColor red = theme.DestructiveColor;
                    topFill = pressed ? red.Darken(12) : red.Lighten(6);
                    bottomFill = pressed ? red.Darken(18) : red;
                }
                else
                {
                    topFill = pressed ? theme.AccentDark : theme.AccentLight;
                    bottomFill = pressed ? theme.AccentDark2 : theme.AccentColor;
                }

                canvas.DrawRoundRect(
                    rowRect,
                    pillCorner,
                    MacLinearGradientBrush.Vertical(ApplyElementOpacity(topFill), ApplyElementOpacity(bottomFill)),
                    squircle: true);
            }

            MacColor primaryFg;
            MacColor secondaryFg;
            if (!selectable)
            {
                primaryFg = theme.TertiaryLabelColor;
                secondaryFg = theme.QuaternaryLabelColor;
            }
            else if (highlighted)
            {
                primaryFg = theme.AccentForegroundColor;
                secondaryFg = MacColor.FromRgba(255, 255, 255, 0.84);
            }
            else if (item.IsDestructive)
            {
                primaryFg = theme.DestructiveColor;
                secondaryFg = theme.DestructiveColor.MultiplyOpacity(0.76);
            }
            else
            {
                primaryFg = theme.LabelColor;
                secondaryFg = theme.SecondaryLabelColor;
            }

            MacColor effPrimary = ApplyElementOpacity(primaryFg);
            MacColor effSecondary = ApplyElementOpacity(secondaryFg);

            float cursorX = rowRect.Left + 9f;

            // Checkmark column
            if (anyChecked)
            {
                if (item.IsChecked)
                {
                    const float checkSize = 11.5f;
                    MacRect checkRect = new(
                        cursorX,
                        rowRect.Top + (rowRect.Height - checkSize) * 0.5f,
                        checkSize,
                        checkSize);
                    MacGlyphPaths.DrawGlyph(canvas, MacIconGlyph.Check, checkRect, effPrimary, 1.85f);
                }
                cursorX += 16f;
            }

            // Icon column
            if (anyIcon)
            {
                if (item.Icon != MacIconGlyph.None)
                {
                    const float iconSize = 14f;
                    MacRect iconRect = new(
                        cursorX,
                        rowRect.Top + (rowRect.Height - iconSize) * 0.5f,
                        iconSize,
                        iconSize);
                    MacGlyphPaths.DrawGlyph(canvas, item.Icon, iconRect, effPrimary, 1.55f);
                }
                cursorX += 21f;
            }

            float rightEdge = rowRect.Right - 9f;

            // Submenu chevron column
            if (anySubmenu)
            {
                if (item.HasSubItems)
                {
                    const float chevSize = 11f;
                    MacRect chevRect = new(
                        rightEdge - chevSize,
                        rowRect.Top + (rowRect.Height - chevSize) * 0.5f,
                        chevSize,
                        chevSize);
                    MacGlyphPaths.DrawGlyph(canvas, MacIconGlyph.ChevronRight, chevRect, highlighted ? effPrimary : effSecondary, 1.65f);
                }
                rightEdge -= 16f;
            }

            // Trailing keyboard shortcut text
            if (!string.IsNullOrWhiteSpace(item.ShortcutText))
            {
                MacTextStyle keyStyle = theme.Typography.GetStyle(
                    MacTypographyRole.Callout,
                    effSecondary,
                    MacTextAlignment.End) with
                {
                    FontSize = 12f,
                    Weight = MacFontWeight.Regular,
                    VerticalAlignment = MacVerticalAlignment.Center,
                    Trimming = MacTextTrimming.None
                };

                float keyW = Math.Min(
                    Math.Max(0f, rightEdge - cursorX - 24f),
                    MacTextMetrics.MeasureSingleLineWidth(item.ShortcutText!, keyStyle) + 4f);

                if (keyW > 2f)
                {
                    MacRect keyRect = new(rightEdge - keyW, rowRect.Top, keyW, rowRect.Height);
                    canvas.DrawText(item.ShortcutText!, keyRect, keyStyle);
                    rightEdge = keyRect.Left - 14f;
                }
            }

            // Primary title text
            float titleAvailW = Math.Max(0f, rightEdge - cursorX);
            if (titleAvailW > 1f && !string.IsNullOrEmpty(item.Title))
            {
                MacTextStyle titleStyle = theme.Typography.GetStyle(
                    MacTypographyRole.Body,
                    effPrimary,
                    MacTextAlignment.Start) with
                {
                    FontSize = 13f,
                    Weight = highlighted ? MacFontWeight.Medium : MacFontWeight.Regular,
                    VerticalAlignment = MacVerticalAlignment.Center,
                    Trimming = MacTextTrimming.CharacterEllipsis
                };

                canvas.DrawText(item.Title, new MacRect(cursorX, rowRect.Top, titleAvailW, rowRect.Height), titleStyle);
            }
        }
    }
}
