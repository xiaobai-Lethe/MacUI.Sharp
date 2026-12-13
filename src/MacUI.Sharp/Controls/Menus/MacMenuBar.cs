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
/// Left/Right keyboard menu traversal, and Sequoia &amp; Tahoe Liquid Glass translucency.
/// </summary>
public class MacMenuBar : MacElement
{
    public const float DefaultHeight = 28f;
    private const float ItemHorizontalPadding = 10f;
    private const float ItemGap = 2f;
    private const float PillVerticalInset = 3f;

    private readonly List<MacMenuBarItem> _menus = new();
    private readonly List<MacRect> _menuRects = new();

    private int _activeMenuIndex = -1;
    private int _hoveredIndex = -1;
    private MacContextMenu? _activeMenu;
    private Action? _detachActiveMenu;

    /// <summary>
    /// Raised when any item inside a dropdown menu opened by this menu bar is invoked.
    /// </summary>
    public event Action<MacMenuItem>? ItemInvoked;

    /// <summary>
    /// Raised when <see cref="ActiveMenuIndex"/> changes (<c>-1</c> when all dropdowns close).
    /// </summary>
    public event Action<int>? ActiveMenuChanged;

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
    /// Currently open dropdown <see cref="MacContextMenu"/>, or <see langword="null"/> when closed.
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
        InvalidateMeasure();
        InvalidateVisual();
        return menu;
    }

    /// <summary>
    /// Closes any active dropdown and removes all top-level menus from the bar.
    /// </summary>
    public void ClearMenus()
    {
        CloseActiveMenu();
        _menus.Clear();
        _menuRects.Clear();
        _hoveredIndex = -1;
        InvalidateMeasure();
        InvalidateVisual();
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

        if (_activeMenuIndex == index && _activeMenu != null)
            return;

        DetachAndCloseActiveDropdown();

        _activeMenuIndex = index;

        var dropdown = new MacContextMenu(entry.Items)
        {
            LocalTheme = LocalTheme,
            OwnerMenuBar = this,
            OnBoundaryNavigateLeft = () => SwitchAdjacentMenu(-1),
            OnBoundaryNavigateRight = () => SwitchAdjacentMenu(+1)
        };

        Action<MacMenuItem> onInvoked = item => ItemInvoked?.Invoke(item);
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

        InvalidateVisual();
        ActiveMenuChanged?.Invoke(_activeMenuIndex);
    }

    /// <summary>
    /// Closes the currently open dropdown menu, if any.
    /// </summary>
    public void CloseActiveMenu()
    {
        if (_activeMenuIndex < 0 && _activeMenu == null)
            return;

        DetachAndCloseActiveDropdown();
        _activeMenuIndex = -1;
        InvalidateVisual();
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

    private void SwitchAdjacentMenu(int delta)
    {
        if (_menus.Count <= 1 || _activeMenuIndex < 0)
            return;

        for (int step = 1; step <= _menus.Count; step++)
        {
            int next = ((_activeMenuIndex + delta * step) % _menus.Count + _menus.Count) % _menus.Count;
            if (_menus[next].IsEnabled)
            {
                OpenMenu(next);
                return;
            }
        }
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

    private void RebuildMenuRects(MacRect bounds)
    {
        _menuRects.Clear();
        if (_menus.Count == 0)
            return;

        MacTheme theme = EffectiveTheme;
        float x = bounds.Left + Padding.Left;
        float pillTop = bounds.Top + PillVerticalInset;
        float pillH = Math.Max(0f, bounds.Height - PillVerticalInset * 2f);

        for (int i = 0; i < _menus.Count; i++)
        {
            MacMenuBarItem menu = _menus[i];
            MacTextStyle style = BuildHeaderStyle(theme, menu, theme.LabelColor);
            float textW = MacTextMetrics.MeasureSingleLineWidth(menu.Title, style);
            float pillW = Math.Max(28f, textW + ItemHorizontalPadding * 2f);
            _menuRects.Add(new MacRect(x, pillTop, pillW, pillH));
            x += pillW + ItemGap;
        }
    }

    private MacRect GetMenuAnchorRect(int index)
    {
        if (_menuRects.Count != _menus.Count)
            RebuildMenuRects(Bounds);

        if (index >= 0 && index < _menuRects.Count)
        {
            MacRect pill = _menuRects[index];
            float bottom = Bounds.IsEmpty ? pill.Bottom : Bounds.Bottom;
            return new MacRect(pill.Left, pill.Top, pill.Width, Math.Max(pill.Height, bottom - pill.Top));
        }

        return Bounds;
    }

    private int HitTestMenu(MacPoint point)
    {
        if (_menuRects.Count != _menus.Count)
            RebuildMenuRects(Bounds);

        for (int i = 0; i < _menuRects.Count; i++)
        {
            MacRect hitRect = new(_menuRects[i].Left, Bounds.Top, _menuRects[i].Width, Bounds.Height);
            if (hitRect.Contains(point))
                return i;
        }

        return -1;
    }

    public override void OnPointerMoved(MacPointerEventArgs e)
    {
        if (e == null || !IsEnabled)
            return;

        int idx = HitTestMenu(e.Position);
        bool enabledHit = idx >= 0 && _menus[idx].IsEnabled;
        Cursor = enabledHit ? MacCursorType.Hand : MacCursorType.Arrow;

        if (_hoveredIndex != idx)
        {
            _hoveredIndex = idx;
            InvalidateVisual();
        }

        // Native macOS behavior: hovering another top-level menu while a menu is already open switches immediately.
        if (_activeMenuIndex >= 0 && enabledHit && idx != _activeMenuIndex)
        {
            OpenMenu(idx);
        }
    }

    public override void OnPointerExited(MacPointerEventArgs e)
    {
        Cursor = MacCursorType.Arrow;
        if (_hoveredIndex != -1)
        {
            _hoveredIndex = -1;
            InvalidateVisual();
        }
    }

    public override void OnPointerPressed(MacPointerEventArgs e)
    {
        if (e == null || e.Button != MacPointerButton.Left || !IsEnabled)
            return;

        int idx = HitTestMenu(e.Position);
        if (idx >= 0 && _menus[idx].IsEnabled)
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

        if (_activeMenuIndex >= 0)
        {
            e.Handled = true;
            CloseActiveMenu();
        }
    }

    public override void OnKeyDown(MacKeyEventArgs e)
    {
        if (e == null || e.Handled || !IsEnabled || _menus.Count == 0)
            return;

        switch (e.Key)
        {
            case MacKey.Escape:
                if (_activeMenuIndex >= 0)
                {
                    CloseActiveMenu();
                    e.Handled = true;
                }
                break;

            case MacKey.Right:
                if (_activeMenuIndex >= 0)
                {
                    SwitchAdjacentMenu(+1);
                    e.Handled = true;
                }
                break;

            case MacKey.Left:
                if (_activeMenuIndex >= 0)
                {
                    SwitchAdjacentMenu(-1);
                    e.Handled = true;
                }
                break;

            case MacKey.Down:
            case MacKey.Enter:
            case MacKey.Space:
                if (_activeMenuIndex < 0)
                {
                    int target = _hoveredIndex >= 0 && _menus[_hoveredIndex].IsEnabled ? _hoveredIndex : 0;
                    if (target < _menus.Count && _menus[target].IsEnabled)
                    {
                        OpenMenu(target);
                        e.Handled = true;
                    }
                }
                break;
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

    protected override void OnRender(IMacCanvas canvas)
    {
        if (Bounds.IsEmpty)
            return;

        if (_menuRects.Count != _menus.Count)
            RebuildMenuRects(Bounds);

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

        // 2. Top-level menu pills & labels
        float pillRadius = theme.IsLiquidGlass ? 6.5f : 4.5f;
        MacCornerRadius pillCorner = new(pillRadius);

        for (int i = 0; i < _menus.Count && i < _menuRects.Count; i++)
        {
            MacMenuBarItem menu = _menus[i];
            MacRect rect = _menuRects[i];
            if (rect.Left > Bounds.Right)
                break;

            bool isActive = i == _activeMenuIndex;
            bool isHovered = i == _hoveredIndex && _activeMenuIndex < 0 && menu.IsEnabled;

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

            MacColor fg = !menu.IsEnabled
                ? theme.TertiaryLabelColor
                : isActive
                    ? theme.AccentForegroundColor
                    : theme.LabelColor;

            MacTextStyle textStyle = BuildHeaderStyle(theme, menu, fg);
            canvas.DrawText(menu.Title, rect, textStyle);
        }
    }
}
