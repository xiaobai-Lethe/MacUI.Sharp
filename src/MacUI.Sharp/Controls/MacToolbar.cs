using System.Text;
using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Core;
using MacUI.Sharp.Overlay;
using MacUI.Sharp.Primitives;
using MacUI.Sharp.Theme;

namespace MacUI.Sharp.Controls;

/// <summary>
/// Horizontal Apple macOS toolbar supporting action controls, flexible spacers, vertical hairline dividers,
/// and automatic trailing overflow (<c>»</c>) menu collapsing when items exceed available width.
/// Empty areas pass hit-testing through so unified titlebars remain draggable.
/// </summary>
public class MacToolbar : MacElement
{
    private const float OverflowButtonWidth = 26f;
    private const float OverflowButtonHeight = 24f;

    private sealed class ToolbarSpacer : MacElement
    {
        public ToolbarSpacer()
        {
            IsHitTestVisible = false;
        }

        protected override MacSize MeasureOverride(MacSize availableSize) => new(8f, 1f);

        public override MacAccessibilityRole GetAccessibilityRole() => MacAccessibilityRole.Pane;

        public override string GetAccessibilityName() => "Toolbar Spacer";
    }

    private sealed class ToolbarDivider : MacElement
    {
        public ToolbarDivider()
        {
            Width = 9f;
            Height = 18f;
            IsHitTestVisible = false;
        }

        protected override MacSize MeasureOverride(MacSize availableSize) => new(9f, 18f);

        public override MacAccessibilityRole GetAccessibilityRole() => MacAccessibilityRole.Pane;

        public override string GetAccessibilityName() => "Toolbar Divider";

        protected override void OnRender(IMacCanvas canvas)
        {
            MacTheme theme = EffectiveTheme;
            float cx = Bounds.CenterX;
            canvas.DrawLine(
                new MacPoint(cx, Bounds.Top + 1f),
                new MacPoint(cx, Bounds.Bottom - 1f),
                ApplyElementOpacity(theme.SeparatorColor),
                1f,
                roundCap: true);
        }
    }

    private readonly List<MacElement> _overflowItems = new();
    private readonly HashSet<MacElement> _overflowedChildren = new();

    private float _spacing = 6f;
    private bool _enableOverflowMenu = true;
    private MacRect _overflowButtonBounds = MacRect.Empty;
    private bool _overflowHovered;
    private bool _overflowPressed;
    private bool _isOverflowOpen;
    private MacContextMenu? _activeOverflowMenu;
    private Action? _detachActiveOverflowMenu;

    public MacToolbar()
    {
        Height = 32f;
        IsFocusable = true;
    }

    public float Spacing
    {
        get => _spacing;
        set
        {
            float clamped = Math.Max(0f, value);
            if (Math.Abs(_spacing - clamped) < 0.001f) return;
            _spacing = clamped;
            InvalidateMeasure();
            InvalidateVisual();
        }
    }

    /// <summary>
    /// Gets or sets whether trailing items that do not fit within the toolbar width automatically collapse
    /// into a macOS <c>»</c> overflow menu button (defaults to <see langword="true"/>).
    /// </summary>
    public bool EnableOverflowMenu
    {
        get => _enableOverflowMenu;
        set
        {
            if (_enableOverflowMenu == value)
                return;

            _enableOverflowMenu = value;
            if (!_enableOverflowMenu)
            {
                CloseOverflowMenu();
                _overflowItems.Clear();
                _overflowedChildren.Clear();
                _overflowButtonBounds = MacRect.Empty;
                _overflowHovered = false;
                _overflowPressed = false;
            }

            InvalidateMeasure();
            InvalidateVisual();
        }
    }

    /// <summary>
    /// Ordered list of trailing non-spacer toolbar items currently collapsed into the overflow menu
    /// during the most recent layout pass.
    /// </summary>
    public IReadOnlyList<MacElement> OverflowItems => _overflowItems;

    /// <summary>
    /// Gets a value indicating whether the trailing overflow <c>»</c> button is currently visible.
    /// </summary>
    public bool IsOverflowVisible => _enableOverflowMenu && _overflowItems.Count > 0 && !_overflowButtonBounds.IsEmpty;

    /// <summary>
    /// Gets the arranged bounding rectangle of the trailing overflow <c>»</c> button in DIP coordinates,
    /// or <see cref="MacRect.Empty"/> when no items are overflowing.
    /// </summary>
    public MacRect OverflowButtonBounds => _overflowButtonBounds;

    /// <summary>
    /// Gets a value indicating whether the overflow popup menu is currently open.
    /// </summary>
    public bool IsOverflowOpen => _isOverflowOpen;

    public MacToolbar AddItem(MacElement item)
    {
        AddChild(item);
        return this;
    }

    public MacToolbar AddSpacer()
    {
        AddChild(new ToolbarSpacer());
        return this;
    }

    public MacToolbar AddDivider()
    {
        AddChild(new ToolbarDivider());
        return this;
    }

    /// <summary>
    /// Builds a <see cref="MacContextMenu"/> containing actionable menu items for every control in
    /// <see cref="OverflowItems"/>, preserving icons, checked state, submenus, and click/toggle invocation.
    /// </summary>
    public MacContextMenu BuildOverflowMenu()
    {
        var menu = new MacContextMenu
        {
            LocalTheme = LocalTheme
        };

        for (int i = 0; i < _overflowItems.Count; i++)
        {
            menu.AddItem(CreateOverflowMenuItem(_overflowItems[i]));
        }

        return menu;
    }

    /// <summary>
    /// Opens the overflow <see cref="MacContextMenu"/> anchored to <see cref="OverflowButtonBounds"/>
    /// when overflow items are present.
    /// </summary>
    public void OpenOverflowMenu()
    {
        if (!IsEnabled || !_enableOverflowMenu || _overflowItems.Count == 0)
            return;

        if (_isOverflowOpen)
            return;

        MacContextMenu menu = BuildOverflowMenu();
        if (menu.Items.Count == 0)
            return;

        Action onClosed = () =>
        {
            if (!ReferenceEquals(_activeOverflowMenu, menu))
                return;

            _detachActiveOverflowMenu?.Invoke();
            _detachActiveOverflowMenu = null;
            _activeOverflowMenu = null;
            _isOverflowOpen = false;
            InvalidateVisual();
        };

        menu.Closed += onClosed;
        _detachActiveOverflowMenu = () => menu.Closed -= onClosed;
        _activeOverflowMenu = menu;
        _isOverflowOpen = true;

        MacPopupLayer? layer = MacWindowRoot.FindFor(this)?.PopupLayer;
        if (layer != null)
        {
            MacRect localAnchor = !_overflowButtonBounds.IsEmpty ? _overflowButtonBounds : Bounds;
            MacRect windowAnchor = TransformRectToWindow(localAnchor);
            menu.Show(layer, windowAnchor, MacPopupPlacement.BottomEnd, offset: 4f);
        }

        InvalidateVisual();
    }

    /// <summary>
    /// Closes the overflow <see cref="MacContextMenu"/> if currently open.
    /// </summary>
    public void CloseOverflowMenu()
    {
        if (!_isOverflowOpen && _activeOverflowMenu == null)
            return;

        _isOverflowOpen = false;
        _detachActiveOverflowMenu?.Invoke();
        _detachActiveOverflowMenu = null;

        MacContextMenu? menu = _activeOverflowMenu;
        _activeOverflowMenu = null;
        if (menu != null && menu.IsOpen)
            menu.Close();

        InvalidateVisual();
    }

    private MacMenuItem CreateOverflowMenuItem(MacElement item)
    {
        bool enabled = IsEnabled && item.IsEnabled;

        switch (item)
        {
            case MacPushButton pushButton:
            {
                string title = FirstNonEmpty(
                    pushButton.Text,
                    pushButton.AccessibilityName,
                    pushButton.Tooltip,
                    pushButton.Name,
                    FormatGlyphName(pushButton.Icon),
                    "Action");
                var menuItem = MacMenuItem.Action(
                    title: title,
                    onClick: () => pushButton.Click(),
                    shortcutText: pushButton.TooltipShortcut,
                    icon: pushButton.Icon,
                    isDestructive: pushButton.Variant == MacButtonVariant.Destructive,
                    isChecked: false,
                    isEnabled: enabled,
                    id: pushButton.Name);
                menuItem.Tag = pushButton;
                return menuItem;
            }

            case MacIconButton iconButton:
            {
                string title = FirstNonEmpty(
                    iconButton.AccessibilityName,
                    iconButton.TooltipText,
                    iconButton.Tooltip,
                    iconButton.Name,
                    FormatGlyphName(iconButton.Icon),
                    "Action");
                var menuItem = MacMenuItem.Action(
                    title: title,
                    onClick: () => iconButton.Click(),
                    shortcutText: iconButton.TooltipShortcut,
                    icon: iconButton.Icon,
                    isDestructive: false,
                    isChecked: false,
                    isEnabled: enabled,
                    id: iconButton.Name);
                menuItem.Tag = iconButton;
                return menuItem;
            }

            case MacToggleButton toggleButton:
            {
                string title = FirstNonEmpty(
                    toggleButton.Text,
                    toggleButton.AccessibilityName,
                    toggleButton.Tooltip,
                    toggleButton.Name,
                    FormatGlyphName(toggleButton.Icon),
                    "Toggle");
                var menuItem = MacMenuItem.Action(
                    title: title,
                    onClick: () => toggleButton.Toggle(),
                    shortcutText: toggleButton.TooltipShortcut,
                    icon: toggleButton.Icon,
                    isDestructive: false,
                    isChecked: toggleButton.IsChecked,
                    isEnabled: enabled,
                    id: toggleButton.Name);
                menuItem.Tag = toggleButton;
                return menuItem;
            }

            case MacPopUpButton popUpButton:
            {
                string title = FirstNonEmpty(
                    popUpButton.AccessibilityName,
                    popUpButton.Tooltip,
                    popUpButton.Name,
                    popUpButton.SelectedOption?.Label,
                    popUpButton.Placeholder,
                    "Options");
                MacIconGlyph icon = popUpButton.SelectedOption?.Icon ?? MacIconGlyph.None;

                if (popUpButton.Items.Count > 0)
                {
                    var subItems = new List<MacMenuItem>(popUpButton.Items.Count);
                    for (int i = 0; i < popUpButton.Items.Count; i++)
                    {
                        int optionIndex = i;
                        MacSelectOption option = popUpButton.Items[i];
                        string optionTitle = FirstNonEmpty(option.Label, option.Value, $"Option {i + 1}");
                        subItems.Add(MacMenuItem.Action(
                            title: optionTitle,
                            onClick: () => popUpButton.Select(optionIndex),
                            icon: option.Icon,
                            isChecked: optionIndex == popUpButton.SelectedIndex,
                            isEnabled: enabled && option.IsEnabled,
                            id: option.Value));
                    }

                    MacMenuItem submenu = MacMenuItem.Submenu(title, subItems, icon: icon, isEnabled: enabled, id: popUpButton.Name);
                    submenu.Tag = popUpButton;
                    return submenu;
                }

                var leafPopUp = MacMenuItem.Action(
                    title: title,
                    onClick: () => popUpButton.OpenDropDown(),
                    shortcutText: popUpButton.TooltipShortcut,
                    icon: icon,
                    isEnabled: enabled,
                    id: popUpButton.Name);
                leafPopUp.Tag = popUpButton;
                return leafPopUp;
            }

            case MacSegmentedControl segmented:
            {
                string? selectedLabel = segmented.SelectedIndex >= 0 && segmented.SelectedIndex < segmented.Segments.Count
                    ? segmented.Segments[segmented.SelectedIndex]
                    : null;
                string title = FirstNonEmpty(
                    segmented.AccessibilityName,
                    segmented.Tooltip,
                    segmented.Name,
                    selectedLabel,
                    "Options");

                if (segmented.Segments.Count > 0)
                {
                    var subItems = new List<MacMenuItem>(segmented.Segments.Count);
                    for (int i = 0; i < segmented.Segments.Count; i++)
                    {
                        int segmentIndex = i;
                        string segTitle = FirstNonEmpty(segmented.Segments[i], $"Segment {i + 1}");
                        subItems.Add(MacMenuItem.Action(
                            title: segTitle,
                            onClick: () => segmented.Select(segmentIndex),
                            isChecked: segmentIndex == segmented.SelectedIndex,
                            isEnabled: enabled,
                            id: segTitle));
                    }

                    MacMenuItem submenu = MacMenuItem.Submenu(title, subItems, isEnabled: enabled, id: segmented.Name);
                    submenu.Tag = segmented;
                    return submenu;
                }

                var emptySeg = MacMenuItem.Action(
                    title: title,
                    onClick: null,
                    isEnabled: false,
                    id: segmented.Name);
                emptySeg.Tag = segmented;
                return emptySeg;
            }

            case MacDropDownButton dropDown:
            {
                string title = FirstNonEmpty(
                    dropDown.Text,
                    dropDown.AccessibilityName,
                    dropDown.Tooltip,
                    dropDown.Name,
                    FormatGlyphName(dropDown.Icon),
                    "Menu");
                var menuItem = MacMenuItem.Action(
                    title: title,
                    onClick: () => dropDown.Click(),
                    shortcutText: dropDown.TooltipShortcut,
                    icon: dropDown.Icon,
                    isDestructive: dropDown.Variant == MacButtonVariant.Destructive,
                    isEnabled: enabled,
                    id: dropDown.Name);
                menuItem.Tag = dropDown;
                return menuItem;
            }

            case MacSplitButton splitButton:
            {
                string title = FirstNonEmpty(
                    splitButton.Text,
                    splitButton.AccessibilityName,
                    splitButton.Tooltip,
                    splitButton.Name,
                    FormatGlyphName(splitButton.Icon),
                    "Action");
                var menuItem = MacMenuItem.Action(
                    title: title,
                    onClick: () => splitButton.ClickPrimary(),
                    shortcutText: splitButton.TooltipShortcut,
                    icon: splitButton.Icon,
                    isDestructive: splitButton.Variant == MacButtonVariant.Destructive,
                    isEnabled: enabled,
                    id: splitButton.Name);
                menuItem.Tag = splitButton;
                return menuItem;
            }

            case MacBackButton backButton:
            {
                string title = FirstNonEmpty(
                    backButton.Label,
                    backButton.AccessibilityName,
                    backButton.Tooltip,
                    backButton.Name,
                    "Back");
                var menuItem = MacMenuItem.Action(
                    title: title,
                    onClick: () => backButton.Click(),
                    shortcutText: backButton.TooltipShortcut,
                    icon: MacIconGlyph.ChevronLeft,
                    isEnabled: enabled,
                    id: backButton.Name);
                menuItem.Tag = backButton;
                return menuItem;
            }

            case MacHelpButton helpButton:
            {
                string title = FirstNonEmpty(
                    helpButton.AccessibilityName,
                    helpButton.Tooltip,
                    helpButton.Name,
                    "Help");
                var menuItem = MacMenuItem.Action(
                    title: title,
                    onClick: () => helpButton.Click(),
                    shortcutText: helpButton.TooltipShortcut,
                    icon: MacIconGlyph.Info,
                    isEnabled: enabled,
                    id: helpButton.Name);
                menuItem.Tag = helpButton;
                return menuItem;
            }

            case MacHyperlinkButton linkButton:
            {
                string title = FirstNonEmpty(
                    linkButton.Text,
                    linkButton.Uri,
                    linkButton.AccessibilityName,
                    linkButton.Tooltip,
                    linkButton.Name,
                    "Link");
                var menuItem = MacMenuItem.Action(
                    title: title,
                    onClick: () => linkButton.Click(),
                    shortcutText: linkButton.TooltipShortcut,
                    isEnabled: enabled,
                    id: linkButton.Name);
                menuItem.Tag = linkButton;
                return menuItem;
            }

            case MacRepeatButton repeatButton:
            {
                string title = FirstNonEmpty(
                    repeatButton.Text,
                    repeatButton.AccessibilityName,
                    repeatButton.Tooltip,
                    repeatButton.Name,
                    FormatGlyphName(repeatButton.Icon),
                    "Action");
                var menuItem = MacMenuItem.Action(
                    title: title,
                    onClick: () => repeatButton.Click(),
                    shortcutText: repeatButton.TooltipShortcut,
                    icon: repeatButton.Icon,
                    isDestructive: repeatButton.Variant == MacButtonVariant.Destructive,
                    isEnabled: enabled,
                    id: repeatButton.Name);
                menuItem.Tag = repeatButton;
                return menuItem;
            }

            case MacFloatButton floatButton:
            {
                string title = FirstNonEmpty(
                    floatButton.Label,
                    floatButton.AccessibilityName,
                    floatButton.Tooltip,
                    floatButton.Name,
                    FormatGlyphName(floatButton.Icon),
                    "Action");
                var menuItem = MacMenuItem.Action(
                    title: title,
                    onClick: () => floatButton.Click(),
                    shortcutText: floatButton.TooltipShortcut,
                    icon: floatButton.Icon,
                    isEnabled: enabled,
                    id: floatButton.Name);
                menuItem.Tag = floatButton;
                return menuItem;
            }

            case MacDisclosureButton disclosureButton:
            {
                string title = FirstNonEmpty(
                    disclosureButton.AccessibilityName,
                    disclosureButton.Tooltip,
                    disclosureButton.Name,
                    "Details");
                var menuItem = MacMenuItem.Action(
                    title: title,
                    onClick: () => disclosureButton.Toggle(),
                    shortcutText: disclosureButton.TooltipShortcut,
                    isChecked: disclosureButton.IsExpanded,
                    isEnabled: enabled,
                    id: disclosureButton.Name);
                menuItem.Tag = disclosureButton;
                return menuItem;
            }

            case MacCheckBox checkBox:
            {
                string title = FirstNonEmpty(
                    checkBox.Label,
                    checkBox.AccessibilityName,
                    checkBox.Tooltip,
                    checkBox.Name,
                    "Option");
                var menuItem = MacMenuItem.Action(
                    title: title,
                    onClick: () => checkBox.Toggle(),
                    shortcutText: checkBox.TooltipShortcut,
                    isChecked: checkBox.IsChecked,
                    isEnabled: enabled,
                    id: checkBox.Name);
                menuItem.Tag = checkBox;
                return menuItem;
            }

            case MacSwitch toggleSwitch:
            {
                string title = FirstNonEmpty(
                    toggleSwitch.Label,
                    toggleSwitch.AccessibilityName,
                    toggleSwitch.Tooltip,
                    toggleSwitch.Name,
                    "Switch");
                var menuItem = MacMenuItem.Action(
                    title: title,
                    onClick: () => toggleSwitch.Toggle(),
                    shortcutText: toggleSwitch.TooltipShortcut,
                    isChecked: toggleSwitch.IsOn,
                    isEnabled: enabled,
                    id: toggleSwitch.Name);
                menuItem.Tag = toggleSwitch;
                return menuItem;
            }

            default:
            {
                string title = FirstNonEmpty(
                    item.GetAccessibilityName(),
                    item.Tooltip,
                    item.Name,
                    item.GetType().Name);
                var menuItem = MacMenuItem.Action(
                    title: title,
                    onClick: () => InvokeGenericElement(item),
                    shortcutText: item.TooltipShortcut,
                    isChecked: item.GetAccessibilityCheckedState() == true,
                    isEnabled: enabled,
                    id: item.Name);
                menuItem.Tag = item;
                return menuItem;
            }
        }
    }

    private static void InvokeGenericElement(MacElement element)
    {
        if (!element.IsEnabled)
            return;

        var enterArgs = new MacKeyEventArgs(MacKey.Enter);
        element.OnKeyDown(enterArgs);
        if (!enterArgs.Handled)
        {
            var spaceArgs = new MacKeyEventArgs(MacKey.Space);
            element.OnKeyDown(spaceArgs);
        }
    }

    private static string FirstNonEmpty(params string?[] candidates)
    {
        for (int i = 0; i < candidates.Length; i++)
        {
            string? value = candidates[i];
            if (!string.IsNullOrWhiteSpace(value))
                return value!.Trim();
        }

        return "Item";
    }

    private static string? FormatGlyphName(MacIconGlyph glyph)
    {
        if (glyph == MacIconGlyph.None)
            return null;

        string raw = glyph.ToString();
        if (string.IsNullOrEmpty(raw))
            return null;

        var sb = new StringBuilder(raw.Length + 4);
        for (int i = 0; i < raw.Length; i++)
        {
            char c = raw[i];
            if (i > 0 && char.IsUpper(c) && !char.IsUpper(raw[i - 1]))
                sb.Append(' ');
            sb.Append(c);
        }

        return sb.ToString();
    }

    public override string? ResolveTooltipText(MacPoint windowPoint, out string? shortcut)
    {
        if (IsOverflowVisible && !_overflowButtonBounds.IsEmpty)
        {
            MacPoint localPoint = PointFromWindow(windowPoint);
            if (_overflowButtonBounds.Contains(localPoint))
            {
                shortcut = null;
                return !string.IsNullOrWhiteSpace(Tooltip) ? Tooltip : "More Items";
            }
        }

        return base.ResolveTooltipText(windowPoint, out shortcut);
    }

    protected override void OnDetachedFromVisualTree()
    {
        CloseOverflowMenu();
        _overflowHovered = false;
        _overflowPressed = false;
        base.OnDetachedFromVisualTree();
    }

    protected override void OnVisibilityChanged(bool isVisible)
    {
        base.OnVisibilityChanged(isVisible);
        if (!isVisible)
        {
            CloseOverflowMenu();
            _overflowHovered = false;
            _overflowPressed = false;
        }
    }

    protected override void OnChildRemoved(MacElement child)
    {
        base.OnChildRemoved(child);
        _overflowedChildren.Remove(child);
        if (_overflowItems.Remove(child))
        {
            CloseOverflowMenu();
        }
    }

    protected override void OnChildrenCleared()
    {
        base.OnChildrenCleared();
        CloseOverflowMenu();
        _overflowItems.Clear();
        _overflowedChildren.Clear();
        _overflowButtonBounds = MacRect.Empty;
        _overflowHovered = false;
        _overflowPressed = false;
    }

    protected override bool HitTestSelf(MacPoint point) =>
        IsOverflowVisible && _overflowButtonBounds.Contains(point);

    protected override MacElement? HitTestCore(MacPoint localPoint)
    {
        if (ClipToBounds && (Bounds.IsEmpty || !Bounds.Contains(localPoint)))
            return null;

        if (IsOverflowVisible && _overflowButtonBounds.Contains(localPoint))
            return this;

        if (Children.Count > 0)
        {
            if (!HasNonZeroChildZIndex())
            {
                for (int i = Children.Count - 1; i >= 0; i--)
                {
                    MacElement child = Children[i];
                    if (_overflowedChildren.Contains(child))
                        continue;

                    MacElement? hit = child.HitTest(localPoint);
                    if (hit != null)
                        return hit;
                }
            }
            else
            {
                MacElement[] ordered = GetZOrderedChildrenSnapshot();
                for (int i = ordered.Length - 1; i >= 0; i--)
                {
                    MacElement child = ordered[i];
                    if (_overflowedChildren.Contains(child))
                        continue;

                    MacElement? hit = child.HitTest(localPoint);
                    if (hit != null)
                        return hit;
                }
            }
        }

        return !Bounds.IsEmpty && Bounds.Contains(localPoint) && HitTestSelf(localPoint) ? this : null;
    }

    public override void OnPointerMoved(MacPointerEventArgs e)
    {
        if (e == null)
            return;

        bool overOverflow = IsEnabled && IsOverflowVisible && _overflowButtonBounds.Contains(e.Position);
        Cursor = overOverflow ? MacCursorType.Hand : MacCursorType.Arrow;
        if (_overflowHovered != overOverflow)
        {
            _overflowHovered = overOverflow;
            InvalidateVisual();
        }
    }

    public override void OnPointerExited(MacPointerEventArgs e)
    {
        Cursor = MacCursorType.Arrow;
        if (_overflowHovered)
        {
            _overflowHovered = false;
            InvalidateVisual();
        }
    }

    public override void OnPointerPressed(MacPointerEventArgs e)
    {
        if (e == null || e.Button != MacPointerButton.Left || !IsEnabled)
            return;

        if (IsOverflowVisible && _overflowButtonBounds.Contains(e.Position))
        {
            _overflowPressed = true;
            e.Handled = true;
            InvalidateVisual();
        }
    }

    public override void OnPointerReleased(MacPointerEventArgs e)
    {
        if (!_overflowPressed)
            return;

        _overflowPressed = false;
        if (e != null)
            e.Handled = true;
        InvalidateVisual();

        if (e != null && IsEnabled && IsOverflowVisible && _overflowButtonBounds.Contains(e.Position))
        {
            if (_isOverflowOpen)
                CloseOverflowMenu();
            else
                OpenOverflowMenu();
        }
    }

    public override void OnPointerCaptureLost()
    {
        base.OnPointerCaptureLost();
        if (_overflowPressed || _overflowHovered)
        {
            _overflowPressed = false;
            _overflowHovered = false;
            Cursor = MacCursorType.Arrow;
            InvalidateVisual();
        }
    }

    public override void OnKeyDown(MacKeyEventArgs e)
    {
        if (e == null || e.Handled || !IsEnabled)
            return;

        MacWindowRoot? root = MacWindowRoot.FindFor(this);
        MacElement? currentFocused = root?.FocusManager.FocusedElement;
        if (currentFocused != null && currentFocused.IsAcceptingTextInput)
            return;

        if (e.Key == MacKey.Escape && _isOverflowOpen)
        {
            CloseOverflowMenu();
            e.Handled = true;
            return;
        }

        if (IsOverflowVisible &&
            (e.Key == MacKey.Enter || e.Key == MacKey.Space || e.Key == MacKey.Down))
        {
            bool selfOrNoChildFocused =
                ReferenceEquals(currentFocused, this) ||
                (currentFocused == null && !HasFocusedDescendant(this));

            if (selfOrNoChildFocused)
            {
                if (_isOverflowOpen && e.Key != MacKey.Down)
                    CloseOverflowMenu();
                else
                    OpenOverflowMenu();

                e.Handled = true;
                return;
            }
        }

        if (e.Key != MacKey.Left && e.Key != MacKey.Right && e.Key != MacKey.Home && e.Key != MacKey.End)
            return;

        var focusables = new List<MacElement>(Children.Count + 1);
        CollectFocusableToolbarItems(this, focusables);
        if (IsOverflowVisible)
            focusables.Add(this);

        if (focusables.Count == 0)
            return;

        if (currentFocused == null)
        {
            for (int i = 0; i < focusables.Count; i++)
            {
                if (focusables[i].IsFocused)
                {
                    currentFocused = focusables[i];
                    break;
                }
            }
        }

        if (currentFocused != null && currentFocused.IsAcceptingTextInput)
            return;

        int currentIndex = currentFocused != null ? focusables.IndexOf(currentFocused) : -1;
        int targetIndex = e.Key switch
        {
            MacKey.Right => currentIndex < 0 ? 0 : (currentIndex + 1) % focusables.Count,
            MacKey.Left => currentIndex < 0 ? focusables.Count - 1 : (currentIndex - 1 + focusables.Count) % focusables.Count,
            MacKey.Home => 0,
            MacKey.End => focusables.Count - 1,
            _ => -1
        };

        if (targetIndex < 0)
            return;

        MacElement target = focusables[targetIndex];
        if (root != null)
        {
            root.FocusManager.SetFocus(target, fromPointer: false);
        }
        else
        {
            if (currentFocused != null && !ReferenceEquals(currentFocused, target))
            {
                currentFocused.IsFocused = false;
                currentFocused.IsFocusVisible = false;
                currentFocused.OnFocusChanged(false);
                currentFocused.InvalidateVisual();
            }

            if (!target.IsFocused)
            {
                target.IsFocused = true;
                target.IsFocusVisible = true;
                target.OnFocusChanged(true);
                target.InvalidateVisual();
            }
        }

        e.Handled = true;
    }

    private bool HasFocusedDescendant(MacElement container)
    {
        IReadOnlyList<MacElement> children = container.Children;
        for (int i = 0; i < children.Count; i++)
        {
            MacElement child = children[i];
            if (!child.IsVisible || _overflowedChildren.Contains(child))
                continue;

            if (child.IsFocused || HasFocusedDescendant(child))
                return true;
        }

        return false;
    }

    private void CollectFocusableToolbarItems(MacElement container, List<MacElement> target)
    {
        IReadOnlyList<MacElement> children = container.Children;
        for (int i = 0; i < children.Count; i++)
        {
            MacElement child = children[i];
            if (!child.IsVisible || !child.IsEnabled)
                continue;

            if (ReferenceEquals(container, this) && _overflowedChildren.Contains(child))
                continue;

            if (child is ToolbarSpacer || child is ToolbarDivider)
                continue;

            if (child.IsFocusable)
            {
                target.Add(child);
            }
            else if (child.Children.Count > 0)
            {
                CollectFocusableToolbarItems(child, target);
            }
        }
    }

    protected override MacSize MeasureOverride(MacSize availableSize)
    {
        MacSize inner = availableSize.Deflate(Padding);
        float totalW = 0f;
        float maxH = 0f;
        int visibleCount = 0;

        for (int i = 0; i < Children.Count; i++)
        {
            MacElement child = Children[i];
            if (!child.IsVisible) continue;

            MacSize measured = child.Measure(new MacSize(float.PositiveInfinity, inner.Height));
            if (visibleCount > 0)
                totalW += _spacing;

            totalW += measured.Width;
            if (measured.Height > maxH) maxH = measured.Height;
            visibleCount++;
        }

        float desiredW = totalW + Padding.Horizontal;
        if (_enableOverflowMenu && !float.IsInfinity(availableSize.Width))
            desiredW = Math.Min(availableSize.Width, desiredW);
        float desiredH = Math.Max(28f, maxH + Padding.Vertical);
        return new MacSize(desiredW, desiredH);
    }

    protected override void ArrangeOverride(MacRect bounds)
    {
        MacRect inner = bounds.Deflate(Padding);
        _overflowItems.Clear();
        _overflowedChildren.Clear();
        _overflowButtonBounds = MacRect.Empty;

        if (bounds.IsEmpty || inner.IsEmpty)
        {
            for (int i = 0; i < Children.Count; i++)
            {
                if (Children[i].IsVisible)
                    Children[i].Arrange(MacRect.Empty);
            }

            CloseOverflowMenu();
            _overflowHovered = false;
            _overflowPressed = false;
            return;
        }

        float fixedWidth = 0f;
        int spacerCount = 0;
        int visibleCount = 0;
        bool hasActionableItem = false;

        for (int i = 0; i < Children.Count; i++)
        {
            MacElement child = Children[i];
            if (!child.IsVisible) continue;

            if (child.IsMeasureDirty)
                child.Measure(new MacSize(float.PositiveInfinity, inner.Height));

            if (visibleCount > 0)
                fixedWidth += _spacing;

            if (child is ToolbarSpacer)
            {
                spacerCount++;
            }
            else
            {
                fixedWidth += child.DesiredSize.Width;
                if (child is not ToolbarDivider)
                    hasActionableItem = true;
            }

            visibleCount++;
        }

        if (visibleCount == 0)
        {
            CloseOverflowMenu();
            _overflowHovered = false;
            _overflowPressed = false;
            return;
        }

        bool needsOverflow = _enableOverflowMenu && hasActionableItem && fixedWidth > inner.Width + 0.5f;
        if (needsOverflow)
        {
            float overflowW = Math.Min(OverflowButtonWidth, inner.Width);
            float overflowH = Math.Min(inner.Height, OverflowButtonHeight);
            float overflowY = inner.Y + (inner.Height - overflowH) * 0.5f;
            float overflowX = inner.Right - overflowW;
            float availableForItems = Math.Max(0f, inner.Width - overflowW - _spacing);

            float usedW = 0f;
            int placedNonSpacer = 0;
            int cutoffIndex = Children.Count;

            for (int i = 0; i < Children.Count; i++)
            {
                MacElement child = Children[i];
                if (!child.IsVisible || child is ToolbarSpacer)
                    continue;

                float cw = child.DesiredSize.Width;
                float needed = (placedNonSpacer > 0 ? _spacing : 0f) + cw;
                if (usedW + needed <= availableForItems + 0.01f)
                {
                    usedW += needed;
                    placedNonSpacer++;
                }
                else
                {
                    cutoffIndex = i;
                    break;
                }
            }

            bool anyActionableOverflows = false;
            for (int i = cutoffIndex; i < Children.Count; i++)
            {
                MacElement child = Children[i];
                if (child.IsVisible && child is not ToolbarSpacer && child is not ToolbarDivider)
                {
                    anyActionableOverflows = true;
                    break;
                }
            }

            if (anyActionableOverflows)
            {
                int lastKeptActionableIndex = -1;
                for (int i = cutoffIndex - 1; i >= 0; i--)
                {
                    MacElement child = Children[i];
                    if (child.IsVisible && child is not ToolbarSpacer && child is not ToolbarDivider)
                    {
                        lastKeptActionableIndex = i;
                        break;
                    }
                }

                _overflowButtonBounds = new MacRect(overflowX, overflowY, overflowW, overflowH);

                float x = inner.X;
                int placed = 0;
                for (int i = 0; i < Children.Count; i++)
                {
                    MacElement child = Children[i];
                    if (!child.IsVisible)
                        continue;

                    if (i <= lastKeptActionableIndex && child is not ToolbarSpacer)
                    {
                        if (placed > 0)
                            x += _spacing;

                        float cw = child.DesiredSize.Width;
                        float ch = Math.Min(inner.Height, child.DesiredSize.Height);
                        float cy = inner.Y + (inner.Height - ch) * 0.5f;
                        child.Arrange(new MacRect(x, cy, cw, ch));
                        x += cw;
                        placed++;
                    }
                    else
                    {
                        child.Arrange(MacRect.Empty);
                        _overflowedChildren.Add(child);
                        if (child is not ToolbarSpacer && child is not ToolbarDivider)
                        {
                            _overflowItems.Add(child);
                        }
                    }
                }

                return;
            }
        }

        CloseOverflowMenu();
        _overflowHovered = false;
        _overflowPressed = false;

        float extraSpace = Math.Max(0f, inner.Width - fixedWidth);
        float spacerW = spacerCount > 0 ? extraSpace / spacerCount : 0f;

        float cursorX = inner.X;
        int placedStd = 0;
        for (int i = 0; i < Children.Count; i++)
        {
            MacElement child = Children[i];
            if (!child.IsVisible) continue;

            if (placedStd > 0)
                cursorX += _spacing;

            if (child is ToolbarSpacer)
            {
                child.Arrange(new MacRect(cursorX, inner.Y, spacerW, inner.Height));
                cursorX += spacerW;
            }
            else
            {
                float cw = child.DesiredSize.Width;
                float ch = Math.Min(inner.Height, child.DesiredSize.Height);
                float cy = inner.Y + (inner.Height - ch) * 0.5f;
                child.Arrange(new MacRect(cursorX, cy, cw, ch));
                cursorX += cw;
            }

            placedStd++;
        }
    }

    protected override void OnRender(IMacCanvas canvas)
    {
        if (!IsOverflowVisible || _overflowButtonBounds.IsEmpty)
            return;

        MacTheme theme = EffectiveTheme;
        MacRect rect = _overflowButtonBounds;
        bool active = (_overflowPressed || _isOverflowOpen) && IsEffectivelyEnabled;
        bool hovered = _overflowHovered && IsEffectivelyEnabled;

        float radius = theme.IsLiquidGlass
            ? rect.Height * 0.5f
            : Math.Min(rect.Height * 0.5f, 6f);
        MacCornerRadius corner = new(radius);
        bool useSquircle = !theme.IsLiquidGlass;

        if (IsFocused && IsEffectivelyEnabled && ShowFocusRing && IsFocusable && IsFocusVisible)
        {
            MacButtonChrome.DrawFocusRing(
                canvas,
                rect,
                radius,
                ApplyElementOpacity(theme.FocusRingColor),
                squircle: useSquircle);
        }

        if (active || hovered)
        {
            MacButtonChrome.DrawSoftHoverPill(
                canvas,
                rect,
                corner,
                theme,
                isHovered: hovered || _isOverflowOpen,
                isPressed: active,
                ApplyElementOpacity,
                squircle: useSquircle);
        }
        else if (theme.IsLiquidGlass)
        {
            MacColor idleFill = theme.IsDark
                ? MacColor.FromRgba(255, 255, 255, 0.07)
                : MacColor.FromRgba(0, 0, 0, 0.04);
            MacColor idleRim = theme.IsDark
                ? MacColor.FromRgba(255, 255, 255, 0.14)
                : MacColor.FromRgba(255, 255, 255, 0.72);

            canvas.DrawRoundRect(
                rect,
                corner,
                new MacSolidBrush(ApplyElementOpacity(idleFill)),
                stroke: ApplyElementOpacity(idleRim),
                strokeWidth: 0.75f,
                squircle: false);
        }
        else
        {
            MacColor idleFill = theme.IsDark
                ? MacColor.FromRgba(255, 255, 255, 0.05)
                : MacColor.FromRgba(0, 0, 0, 0.035);

            canvas.DrawRoundRect(
                rect,
                corner,
                new MacSolidBrush(ApplyElementOpacity(idleFill)),
                squircle: true);
        }

        MacColor glyphColor = active
            ? theme.AccentColor
            : hovered
                ? theme.LabelColor
                : theme.LabelColor.MultiplyOpacity(0.82);

        float glyphSize = Math.Min(13f, Math.Max(8f, Math.Min(rect.Width, rect.Height) - 8f));
        MacRect glyphRect = new(
            rect.X + (rect.Width - glyphSize) * 0.5f,
            rect.Y + (rect.Height - glyphSize) * 0.5f,
            glyphSize,
            glyphSize);
        MacGlyphPaths.DrawGlyph(canvas, MacIconGlyph.ChevronsRight, glyphRect, ApplyElementOpacity(glyphColor), 1.65f);
    }

    protected override void RenderChildren(IMacCanvas canvas)
    {
        if (Children.Count == 0)
            return;

        if (!HasNonZeroChildZIndex())
        {
            for (int i = 0; i < Children.Count; i++)
            {
                MacElement child = Children[i];
                if (_overflowedChildren.Contains(child))
                    continue;

                child.Render(canvas);
            }
            return;
        }

        MacElement[] ordered = GetZOrderedChildrenSnapshot();
        for (int i = 0; i < ordered.Length; i++)
        {
            MacElement child = ordered[i];
            if (_overflowedChildren.Contains(child))
                continue;

            child.Render(canvas);
        }
    }

    private bool HasNonZeroChildZIndex()
    {
        for (int i = 0; i < Children.Count; i++)
        {
            if (Children[i].ZIndex != 0)
                return true;
        }

        return false;
    }

    private MacElement[] GetZOrderedChildrenSnapshot()
    {
        int count = Children.Count;
        var ordered = new MacElement[count];
        for (int i = 0; i < count; i++)
            ordered[i] = Children[i];

        for (int i = 1; i < count; i++)
        {
            MacElement key = ordered[i];
            int keyZ = key.ZIndex;
            int j = i - 1;
            while (j >= 0 && ordered[j].ZIndex > keyZ)
            {
                ordered[j + 1] = ordered[j];
                j--;
            }
            ordered[j + 1] = key;
        }

        return ordered;
    }

    /// <inheritdoc />
    public override MacAccessibilityRole GetAccessibilityRole() => MacAccessibilityRole.Toolbar;

    /// <inheritdoc />
    public override string GetAccessibilityName()
    {
        if (!string.IsNullOrWhiteSpace(AccessibilityName))
            return AccessibilityName!;
        if (!string.IsNullOrWhiteSpace(Tooltip))
            return Tooltip!;
        if (!string.IsNullOrWhiteSpace(Name))
            return Name!;
        return "Toolbar";
    }

    /// <inheritdoc />
    public override bool? GetAccessibilityExpandedState() =>
        IsOverflowVisible ? (bool?)_isOverflowOpen : null;
}
