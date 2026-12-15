using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Compatibility;
using MacUI.Sharp.Core;
using MacUI.Sharp.Localization;
using MacUI.Sharp.Overlay;
using MacUI.Sharp.Primitives;
using MacUI.Sharp.Theme;

namespace MacUI.Sharp.Controls;

/// <summary>
/// Authentic Apple macOS hierarchical tree dropdown selector inspired by AntdUI <c>TreeSelect</c>.
/// Renders a recessed macOS dropdown pill displaying the selected node path/label and trailing chevron;
/// clicking opens a frosted <see cref="MacPopupLayer"/> popup hosting an embedded live search filter
/// (<see cref="MacSearchField"/>) and an interactive virtualized <see cref="MacTreeView"/>.
/// </summary>
public sealed class MacTreeSelect : MacElement
{
    private readonly List<MacTreeNode> _roots = new();
    private MacTreeNode? _selectedNode;
    private string? _placeholder;
    private string? _searchPlaceholder;
    private string _pathSeparator = " / ";
    private bool _isOpen;
    private bool _showSearch = true;
    private bool _showFullPath = true;
    private bool _allowClear = true;
    private float _maxDropDownHeight = 280f;
    private Theme.ControlSize _controlSize = Theme.ControlSize.Regular;

    private bool _pressedInside;
    private bool _isClearHovered;
    private bool _isClearPressed;

    private MacTreeSelectPopupPanel? _popupPanel;
    private MacPopupEntry? _popupEntry;
    private MacWindowRoot? _attachedRoot;
    private Action<MacElement?, MacElement?>? _focusChangedHandler;

    /// <summary>
    /// Raised when <see cref="SelectedNode"/> changes.
    /// </summary>
    public event Action<MacTreeNode?>? SelectionChanged;

    /// <summary>
    /// Raised when the dropdown popup opens or closes.
    /// </summary>
    public event Action<bool>? OpenChanged;

    public MacTreeSelect(
        string? placeholder = null,
        Theme.ControlSize controlSize = Theme.ControlSize.Regular)
    {
        _placeholder = placeholder;
        _controlSize = controlSize;
        IsFocusable = true;
        Cursor = MacCursorType.Hand;
    }

    /// <summary>
    /// Top-level root nodes available in the tree selector dropdown.
    /// </summary>
    public IReadOnlyList<MacTreeNode> Roots => _roots;

    /// <summary>
    /// Currently selected tree node, or <see langword="null"/> when empty.
    /// </summary>
    public MacTreeNode? SelectedNode
    {
        get => _selectedNode;
        set => SelectNode(value);
    }

    /// <summary>
    /// Placeholder text displayed when <see cref="SelectedNode"/> is <see langword="null"/>.
    /// Resolves dynamically from <see cref="MacLocalization.Current"/> unless explicitly overridden.
    /// </summary>
    public string Placeholder
    {
        get => _placeholder ?? MacLocalization.Current.Get("common.selectPlaceholder", "Select...");
        set
        {
            if (string.Equals(_placeholder, value, StringComparison.Ordinal))
                return;
            _placeholder = value;
            InvalidateMeasure();
            InvalidateVisual();
        }
    }

    /// <summary>
    /// Placeholder text displayed inside the dropdown's embedded search field.
    /// Resolves dynamically from <see cref="MacLocalization.Current"/> unless explicitly overridden.
    /// </summary>
    public string SearchPlaceholder
    {
        get => _searchPlaceholder ?? MacLocalization.Current.Get("common.searchPlaceholder", "Search...");
        set
        {
            if (string.Equals(_searchPlaceholder, value, StringComparison.Ordinal))
                return;
            _searchPlaceholder = value;
            if (_popupPanel != null)
                _popupPanel.SearchField.Placeholder = SearchPlaceholder;
        }
    }

    /// <summary>
    /// Gets or sets whether the frosted tree dropdown popup is currently open.
    /// </summary>
    public bool IsOpen
    {
        get => _isOpen;
        set
        {
            if (value)
                OpenDropDown();
            else
                CloseDropDown();
        }
    }

    /// <summary>
    /// Displays an embedded live search filter input at the top of the popup when <see langword="true"/>.
    /// </summary>
    public bool ShowSearch
    {
        get => _showSearch;
        set
        {
            if (_showSearch == value)
                return;
            _showSearch = value;
            if (_popupPanel != null)
                _popupPanel.ShowSearch = value;
        }
    }

    /// <summary>
    /// When <see langword="true"/>, displays the full ancestor path (e.g. <c>"Root / Sub / Leaf"</c>);
    /// otherwise displays only <see cref="MacTreeNode.Label"/>.
    /// </summary>
    public bool ShowFullPath
    {
        get => _showFullPath;
        set
        {
            if (_showFullPath == value)
                return;
            _showFullPath = value;
            InvalidateMeasure();
            InvalidateVisual();
        }
    }

    /// <summary>
    /// Separator inserted between path segments when <see cref="ShowFullPath"/> is enabled.
    /// </summary>
    public string PathSeparator
    {
        get => _pathSeparator;
        set
        {
            string next = value ?? " / ";
            if (string.Equals(_pathSeparator, next, StringComparison.Ordinal))
                return;
            _pathSeparator = next;
            InvalidateVisual();
        }
    }

    /// <summary>
    /// Displays a circular clear (<c>×</c>) pill when a node is selected and the control is hovered or open.
    /// </summary>
    public bool AllowClear
    {
        get => _allowClear;
        set
        {
            if (_allowClear == value)
                return;
            _allowClear = value;
            InvalidateVisual();
        }
    }

    /// <summary>
    /// Maximum height in DIP of the frosted dropdown popup.
    /// </summary>
    public float MaxDropDownHeight
    {
        get => _maxDropDownHeight;
        set
        {
            float clamped = Math.Max(100f, value);
            if (MathHelper.Approximately(_maxDropDownHeight, clamped))
                return;
            _maxDropDownHeight = clamped;
            if (_popupPanel != null)
                _popupPanel.MaxPanelHeight = clamped;
        }
    }

    /// <summary>
    /// Apple HIG control size metric governing height, corner radius, and font size.
    /// </summary>
    public Theme.ControlSize ControlSize
    {
        get => _controlSize;
        set
        {
            if (_controlSize == value)
                return;
            _controlSize = value;
            InvalidateMeasure();
            InvalidateVisual();
        }
    }

    /// <summary>
    /// Adds a root node to the selectable tree hierarchy.
    /// </summary>
    public MacTreeSelect AddRoot(MacTreeNode root)
    {
        if (root == null)
            throw new ArgumentNullException(nameof(root));

        if (!_roots.Contains(root))
            _roots.Add(root);

        SyncPopupTreeRoots();
        InvalidateVisual();
        return this;
    }

    /// <summary>
    /// Replaces all root nodes in the selectable tree hierarchy.
    /// </summary>
    public void SetRoots(IEnumerable<MacTreeNode> roots)
    {
        if (roots == null)
            throw new ArgumentNullException(nameof(roots));

        _roots.Clear();
        foreach (MacTreeNode root in roots)
        {
            if (root != null && !_roots.Contains(root))
                _roots.Add(root);
        }

        if (_selectedNode != null && !ContainsNodeInRoots(_selectedNode))
        {
            _selectedNode = null;
            SelectionChanged?.Invoke(null);
        }

        SyncPopupTreeRoots();
        InvalidateVisual();
    }

    /// <summary>
    /// Removes all root nodes and clears selection.
    /// </summary>
    public void ClearRoots()
    {
        bool hadSelection = _selectedNode != null;
        _roots.Clear();
        _selectedNode = null;
        SyncPopupTreeRoots();
        CloseDropDown();
        InvalidateVisual();

        if (hadSelection)
            SelectionChanged?.Invoke(null);
    }

    /// <summary>
    /// Selects <paramref name="node"/> (or clears selection when <see langword="null"/>) and raises
    /// <see cref="SelectionChanged"/> when changed.
    /// </summary>
    public void SelectNode(MacTreeNode? node)
    {
        if (node != null && !node.IsEnabled)
            return;

        if (ReferenceEquals(_selectedNode, node))
            return;

        _selectedNode = node;
        if (_popupPanel != null)
            _popupPanel.TreeView.SelectNode(_selectedNode);

        InvalidateVisual();
        SelectionChanged?.Invoke(_selectedNode);
    }

    /// <summary>
    /// Opens the frosted tree selector popup anchored to this control.
    /// </summary>
    public void OpenDropDown()
    {
        if (!IsEnabled || _isOpen)
            return;

        _isOpen = true;
        EnsurePopupPanel();
        PreparePopupBeforeOpen();
        AttachPopupToLayerIfReady();

        InvalidateVisual();
        OpenChanged?.Invoke(true);
    }

    /// <summary>
    /// Closes the tree selector popup if currently open.
    /// </summary>
    public void CloseDropDown()
    {
        if (!_isOpen)
            return;

        _isOpen = false;
        DetachFocusHook();

        MacPopupEntry? entry = _popupEntry;
        MacWindowRoot? root = _attachedRoot ?? MacWindowRoot.FindFor(this);
        _popupEntry = null;
        _attachedRoot = null;

        if (entry != null && root != null && entry.IsOpen)
        {
            root.PopupLayer.Close(entry);
        }

        InvalidateVisual();
        OpenChanged?.Invoke(false);
    }

    private void EnsurePopupPanel()
    {
        if (_popupPanel != null)
            return;

        _popupPanel = new MacTreeSelectPopupPanel(() => SearchPlaceholder)
        {
            ShowSearch = _showSearch,
            MaxPanelHeight = _maxDropDownHeight
        };

        _popupPanel.NodeChosen += node =>
        {
            SelectNode(node);
            CloseDropDown();
            MacWindowRoot.FindFor(this)?.FocusManager.SetFocus(this);
        };

        _popupPanel.CancelRequested += () =>
        {
            CloseDropDown();
            MacWindowRoot.FindFor(this)?.FocusManager.SetFocus(this);
        };

        SyncPopupTreeRoots();
    }

    private void PreparePopupBeforeOpen()
    {
        if (_popupPanel == null)
            return;

        _popupPanel.ShowSearch = _showSearch;
        _popupPanel.MaxPanelHeight = _maxDropDownHeight;
        _popupPanel.MinPanelWidth = Math.Max(220f, Bounds.Width);
        _popupPanel.SearchField.Placeholder = SearchPlaceholder;
        _popupPanel.SearchField.Text = string.Empty;
        _popupPanel.TreeView.FilterText = string.Empty;
        _popupPanel.TreeView.SetRoots(_roots);

        if (_selectedNode != null)
        {
            // Expand ancestor path so the current selection is immediately visible in the dropdown tree
            MacTreeNode? ancestor = _selectedNode.Parent;
            while (ancestor != null)
            {
                if (!ancestor.IsExpanded)
                    _popupPanel.TreeView.Expand(ancestor);
                ancestor = ancestor.Parent;
            }

            _popupPanel.TreeView.SelectNode(_selectedNode);
            _popupPanel.TreeView.EnsureNodeVisible(_selectedNode);
        }
        else
        {
            _popupPanel.TreeView.SelectNode(null);
        }
    }

    private void SyncPopupTreeRoots()
    {
        if (_popupPanel == null)
            return;

        _popupPanel.TreeView.SetRoots(_roots);
        _popupPanel.TreeView.SelectNode(_selectedNode);
    }

    private void AttachPopupToLayerIfReady()
    {
        if (!_isOpen || _popupEntry != null)
            return;

        MacWindowRoot? root = MacWindowRoot.FindFor(this);
        if (root == null)
            return;

        EnsurePopupPanel();
        _popupPanel!.LocalTheme = LocalTheme;
        _popupPanel.MinPanelWidth = Math.Max(220f, Bounds.Width);

        _attachedRoot = root;
        _focusChangedHandler = (_, next) =>
        {
            if (next != null && !ReferenceEquals(next, this) && !IsElementInsidePopup(next))
            {
                CloseDropDown();
            }
        };
        root.FocusManager.FocusChanged += _focusChangedHandler;

        _popupEntry = root.PopupLayer.Open(
            _popupPanel,
            Bounds,
            MacPopupPlacement.BottomStart,
            offset: 4f,
            lightDismiss: true,
            closeOnEscape: true,
            onClosed: OnPopupClosedFromLayer);

        // Move focus into search field (or tree) so immediate typing / arrow navigation works effortlessly
        MacElement focusTarget = _showSearch ? (MacElement)_popupPanel.SearchField : _popupPanel.TreeView;
        root.FocusManager.SetFocus(focusTarget);
    }

    private void OnPopupClosedFromLayer()
    {
        if (!_isOpen)
            return;

        _isOpen = false;
        _popupEntry = null;
        DetachFocusHook();
        _attachedRoot = null;
        InvalidateVisual();
        OpenChanged?.Invoke(false);
    }

    private void DetachFocusHook()
    {
        if (_attachedRoot != null && _focusChangedHandler != null)
        {
            _attachedRoot.FocusManager.FocusChanged -= _focusChangedHandler;
        }
        _focusChangedHandler = null;
    }

    private bool IsElementInsidePopup(MacElement element)
    {
        if (_popupPanel == null)
            return false;

        MacElement? cursor = element;
        while (cursor != null)
        {
            if (ReferenceEquals(cursor, _popupPanel))
                return true;
            cursor = cursor.Parent;
        }
        return false;
    }

    private bool ContainsNodeInRoots(MacTreeNode target)
    {
        MacTreeNode cursor = target;
        while (cursor.Parent != null)
            cursor = cursor.Parent;
        return _roots.Contains(cursor);
    }

    private string GetDisplayText()
    {
        if (_selectedNode == null)
            return Placeholder;

        return _showFullPath
            ? _selectedNode.GetFullPath(_pathSeparator)
            : _selectedNode.Label;
    }

    private bool ShouldShowClearButton() =>
        _allowClear && IsEnabled && _selectedNode != null && (IsHovered || IsFocused || _isOpen);

    private MacRect GetChevronRect()
    {
        float size = 14f;
        float rightPad = _controlSize == Theme.ControlSize.Mini ? 6f : 9f;
        return new MacRect(
            Bounds.Right - rightPad - size,
            Bounds.Y + (Bounds.Height - size) * 0.5f,
            size,
            size);
    }

    private MacRect GetClearButtonRect()
    {
        MacRect chev = GetChevronRect();
        float size = 14f;
        return new MacRect(
            chev.Left - 5f - size,
            Bounds.Y + (Bounds.Height - size) * 0.5f,
            size,
            size);
    }

    public override void OnPointerMoved(MacPointerEventArgs e)
    {
        if (!IsEnabled)
            return;

        bool overClear = ShouldShowClearButton() && GetClearButtonRect().Inflate(2.5f, 2.5f).Contains(e.Position);
        Cursor = MacCursorType.Hand;

        if (_isClearHovered != overClear)
        {
            _isClearHovered = overClear;
            InvalidateVisual();
        }
    }

    public override void OnPointerExited(MacPointerEventArgs e)
    {
        if (_isClearHovered)
        {
            _isClearHovered = false;
            InvalidateVisual();
        }
    }

    public override void OnPointerPressed(MacPointerEventArgs e)
    {
        if (e.Button != MacPointerButton.Left || !IsEnabled)
            return;

        if (ShouldShowClearButton() && GetClearButtonRect().Inflate(2.5f, 2.5f).Contains(e.Position))
        {
            _isClearPressed = true;
            e.Handled = true;
            InvalidateVisual();
            return;
        }

        _pressedInside = true;
        e.Handled = true;
        InvalidateVisual();
    }

    public override void OnPointerReleased(MacPointerEventArgs e)
    {
        if (_isClearPressed)
        {
            _isClearPressed = false;
            e.Handled = true;
            if (IsEnabled && GetClearButtonRect().Inflate(3f, 3f).Contains(e.Position))
            {
                SelectNode(null);
            }
            InvalidateVisual();
            return;
        }

        if (!_pressedInside)
            return;

        _pressedInside = false;
        e.Handled = true;
        InvalidateVisual();

        if (IsEnabled && Bounds.Contains(e.Position))
        {
            if (_isOpen)
                CloseDropDown();
            else
                OpenDropDown();
        }
    }

    public override void OnKeyDown(MacKeyEventArgs e)
    {
        if (!IsEnabled)
            return;

        if (!_isOpen)
        {
            switch (e.Key)
            {
                case MacKey.Space:
                case MacKey.Enter:
                case MacKey.Down:
                case MacKey.Up:
                    OpenDropDown();
                    e.Handled = true;
                    break;

                case MacKey.Backspace:
                case MacKey.Delete:
                    if (_allowClear && _selectedNode != null)
                    {
                        SelectNode(null);
                        e.Handled = true;
                    }
                    break;
            }
            return;
        }

        if (e.Key == MacKey.Escape)
        {
            CloseDropDown();
            e.Handled = true;
            return;
        }

        _popupPanel?.TreeView.OnKeyDown(e);
    }

    protected override MacSize MeasureOverride(MacSize availableSize)
    {
        MacTheme theme = EffectiveTheme;
        float height = MacSelectorChrome.GetSelectorHeight(_controlSize);
        float fontSize = ControlSizeMetrics.GetFontSize(_controlSize);
        MacTextStyle style = theme.Typography.Body with
        {
            FontSize = fontSize,
            Weight = _selectedNode != null ? MacFontWeight.Medium : MacFontWeight.Regular
        };

        string display = GetDisplayText();
        float textW = MacTextMetrics.MeasureSingleLineWidth(display, style);
        float desiredW = 10f + 20f + textW + 44f;

        float finalW = float.IsInfinity(availableSize.Width)
            ? Math.Max(200f, desiredW)
            : Math.Min(availableSize.Width, Math.Max(140f, desiredW));

        return new MacSize(finalW + Padding.Horizontal, height + Padding.Vertical);
    }

    protected override void ArrangeOverride(MacRect bounds)
    {
        base.ArrangeOverride(bounds);

        if (_isOpen)
        {
            if (_popupEntry == null)
            {
                AttachPopupToLayerIfReady();
            }
            else
            {
                _popupEntry.Anchor = bounds;
                if (_popupPanel != null)
                    _popupPanel.MinPanelWidth = Math.Max(220f, bounds.Width);
                _attachedRoot?.PopupLayer.RepositionAll();
            }
        }
    }

    protected override void OnRender(IMacCanvas canvas)
    {
        if (Bounds.IsEmpty)
            return;

        MacTheme theme = EffectiveTheme;
        float radius = ControlSizeMetrics.GetCornerRadius(_controlSize, theme.IsLiquidGlass);
        bool showFocus = (IsFocused || _isOpen) && IsEnabled;

        // Recessed macOS dropdown input pill
        MacSelectorChrome.DrawInputWell(
            canvas,
            Bounds,
            radius,
            theme,
            isFocused: showFocus,
            isEnabled: IsEnabled,
            applyOpacity: ApplyElementOpacity,
            isHovered: IsHovered || _pressedInside);

        // Trailing chevron
        MacRect chevronRect = GetChevronRect();
        MacColor chevColor = _isOpen
            ? theme.AccentColor
            : IsHovered
                ? theme.LabelColor
                : theme.SecondaryLabelColor;
        MacButtonChrome.DrawChevron(
            canvas,
            chevronRect,
            _isOpen ? MacChevronDirection.Up : MacChevronDirection.Down,
            ApplyElementOpacity(chevColor),
            _controlSize == Theme.ControlSize.Mini ? 1.35f : 1.55f);

        float textRight = chevronRect.Left - 6f;

        // Optional clear pill
        if (ShouldShowClearButton())
        {
            MacRect clearRect = GetClearButtonRect();
            MacSelectorChrome.DrawClearPill(
                canvas,
                clearRect,
                theme,
                isHovered: _isClearHovered || _isClearPressed,
                applyOpacity: ApplyElementOpacity);
            textRight = clearRect.Left - 6f;
        }

        // Leading node icon + selected path/label (or placeholder)
        float fontSize = ControlSizeMetrics.GetFontSize(_controlSize);
        float iconSize = ControlSizeMetrics.GetIconSize(_controlSize);
        float textLeft = Bounds.X + (_controlSize == Theme.ControlSize.Mini ? 7f : 10f);

        bool hasSelection = _selectedNode != null;
        if (hasSelection && _selectedNode!.Icon != MacIconGlyph.None && textRight - textLeft > iconSize + 6f)
        {
            MacRect iconRect = new(
                textLeft,
                Bounds.Y + (Bounds.Height - iconSize) * 0.5f,
                iconSize,
                iconSize);

            MacColor iconColor = _selectedNode.Icon == MacIconGlyph.Folder
                ? theme.AccentColor
                : theme.SecondaryLabelColor;

            MacGlyphPaths.DrawGlyph(canvas, _selectedNode.Icon, iconRect, ApplyElementOpacity(iconColor), 1.55f);
            textLeft = iconRect.Right + 6f;
        }

        string displayText = GetDisplayText();
        if (!string.IsNullOrEmpty(displayText) && textRight > textLeft)
        {
            MacColor fg = hasSelection ? theme.LabelColor : theme.TertiaryLabelColor;
            MacTextStyle style = theme.Typography.GetStyle(
                MacTypographyRole.Body,
                ApplyElementOpacity(fg),
                MacTextAlignment.Start) with
            {
                FontSize = fontSize,
                Weight = hasSelection ? MacFontWeight.Medium : MacFontWeight.Regular,
                VerticalAlignment = MacVerticalAlignment.Center,
                Trimming = MacTextTrimming.CharacterEllipsis
            };

            canvas.DrawText(displayText, new MacRect(textLeft, Bounds.Y, textRight - textLeft, Bounds.Height), style);
        }
    }

    /// <inheritdoc />
    public override MacAccessibilityRole GetAccessibilityRole() => MacAccessibilityRole.ComboBox;

    /// <inheritdoc />
    public override string GetAccessibilityName()
    {
        if (!string.IsNullOrEmpty(AccessibilityName))
            return AccessibilityName!;
        if (!string.IsNullOrEmpty(_placeholder))
            return _placeholder!;
        if (!string.IsNullOrEmpty(Name))
            return Name!;
        return "Tree Select";
    }

    /// <inheritdoc />
    public override string? GetAccessibilityValue()
    {
        if (_selectedNode == null)
            return null;

        return _showFullPath
            ? _selectedNode.GetFullPath(_pathSeparator)
            : _selectedNode.Label;
    }

    /// <inheritdoc />
    public override bool? GetAccessibilityExpandedState() => IsOpen;

    private sealed class MacTreeSelectPopupPanel : MacElement
    {
        private const float SearchPad = 7f;
        private const float SearchHeight = 26f;
        private const float DividerGap = 6f;

        private readonly Func<string> _resolveSearchPlaceholder;
        private bool _showSearch = true;
        private float _minPanelWidth = 220f;
        private float _maxPanelHeight = 280f;

        public event Action<MacTreeNode>? NodeChosen;
        public event Action? CancelRequested;

        public MacSearchField SearchField { get; }
        public MacTreeView TreeView { get; }

        public MacTreeSelectPopupPanel(Func<string> resolveSearchPlaceholder)
        {
            _resolveSearchPlaceholder = resolveSearchPlaceholder;
            IsFocusable = false;
            ClipToBounds = false;

            TreeView = new MacTreeView
            {
                ShowContainerChrome = false,
                ShowIndentGuides = true,
                RowHeight = 26f,
                Padding = new MacThickness(4f, 4f, 4f, 4f)
            };

            SearchField = new MacPopupSearchField(
                resolveSearchPlaceholder(),
                onNavigateToTree: keyArgs =>
                {
                    MacWindowRoot.FindFor(this)?.FocusManager.SetFocus(TreeView);
                    TreeView.OnKeyDown(keyArgs);
                },
                onEscape: () => CancelRequested?.Invoke())
            {
                Size = Theme.ControlSize.Small
            };

            SearchField.TextChanged += query =>
            {
                TreeView.FilterText = query;
                InvalidateVisual();
            };

            SearchField.Submitted += _ =>
            {
                if (TreeView.SelectedNode != null && TreeView.SelectedNode.IsEnabled)
                {
                    NodeChosen?.Invoke(TreeView.SelectedNode);
                    return;
                }

                IReadOnlyList<MacFlattenedTreeRow> rows = TreeView.VisibleRows;
                for (int i = 0; i < rows.Count; i++)
                {
                    if (rows[i].Node.IsEnabled)
                    {
                        NodeChosen?.Invoke(rows[i].Node);
                        return;
                    }
                }
            };

            TreeView.RowBodyClicked += node =>
            {
                if (node.IsEnabled)
                    NodeChosen?.Invoke(node);
            };

            TreeView.NodeActivated += node =>
            {
                if (node.IsEnabled)
                    NodeChosen?.Invoke(node);
            };

            AddChild(SearchField);
            AddChild(TreeView);
        }

        public bool ShowSearch
        {
            get => _showSearch;
            set
            {
                if (_showSearch == value)
                    return;
                _showSearch = value;
                SearchField.IsVisible = value;
                InvalidateMeasure();
                InvalidateVisual();
            }
        }

        public float MinPanelWidth
        {
            get => _minPanelWidth;
            set
            {
                float clamped = Math.Max(140f, value);
                if (MathHelper.Approximately(_minPanelWidth, clamped))
                    return;
                _minPanelWidth = clamped;
                InvalidateMeasure();
            }
        }

        public float MaxPanelHeight
        {
            get => _maxPanelHeight;
            set
            {
                float clamped = Math.Max(100f, value);
                if (MathHelper.Approximately(_maxPanelHeight, clamped))
                    return;
                _maxPanelHeight = clamped;
                InvalidateMeasure();
            }
        }

        public override void OnKeyDown(MacKeyEventArgs e)
        {
            if (e.Key == MacKey.Escape)
            {
                CancelRequested?.Invoke();
                e.Handled = true;
            }
        }

        protected override MacSize MeasureOverride(MacSize availableSize)
        {
            float maxW = float.IsInfinity(availableSize.Width)
                ? Math.Max(_minPanelWidth, 260f)
                : availableSize.Width;
            float w = Math.Min(maxW, Math.Max(_minPanelWidth, 240f));

            float searchAreaH = _showSearch ? (SearchPad + SearchHeight + DividerGap + 1f) : 4f;
            if (_showSearch)
                SearchField.Measure(new MacSize(Math.Max(0f, w - SearchPad * 2f), SearchHeight));

            int rowCount = TreeView.VisibleRows.Count;
            float naturalTreeH = Math.Max(44f, rowCount * TreeView.RowHeight + 10f);
            if (_showSearch)
            {
                // Keep a calm minimum tree height when search is active so live filtering doesn't jump
                naturalTreeH = Math.Max(naturalTreeH, 132f);
            }

            float maxAvailH = float.IsInfinity(availableSize.Height)
                ? _maxPanelHeight
                : Math.Min(_maxPanelHeight, availableSize.Height);

            float totalH = Math.Min(maxAvailH, searchAreaH + naturalTreeH + 4f);
            float treeH = Math.Max(36f, totalH - searchAreaH - 4f);
            TreeView.Measure(new MacSize(w, treeH));

            return new MacSize(w, Math.Max(searchAreaH + 40f, totalH));
        }

        protected override void ArrangeOverride(MacRect bounds)
        {
            float treeTop = bounds.Y + 4f;
            if (_showSearch && SearchField.IsVisible)
            {
                SearchField.Arrange(new MacRect(
                    bounds.X + SearchPad,
                    bounds.Y + SearchPad,
                    Math.Max(0f, bounds.Width - SearchPad * 2f),
                    SearchHeight));
                treeTop = bounds.Y + SearchPad + SearchHeight + DividerGap + 1f;
            }

            float treeH = Math.Max(0f, bounds.Bottom - treeTop - 4f);
            TreeView.Arrange(new MacRect(bounds.X, treeTop, bounds.Width, treeH));
        }

        protected override void OnRender(IMacCanvas canvas)
        {
            if (Bounds.IsEmpty)
                return;

            string resolvedSearchPlaceholder = _resolveSearchPlaceholder();
            if (!string.Equals(SearchField.Placeholder, resolvedSearchPlaceholder, StringComparison.Ordinal))
                SearchField.Placeholder = resolvedSearchPlaceholder;

            MacTheme theme = EffectiveTheme;
            MacSelectorChrome.DrawDropdownShell(canvas, Bounds, theme, ApplyElementOpacity);

            if (_showSearch && SearchField.IsVisible)
            {
                float sepY = Bounds.Y + SearchPad + SearchHeight + DividerGap + 0.5f;
                canvas.DrawLine(
                    new MacPoint(Bounds.Left + 8f, sepY),
                    new MacPoint(Bounds.Right - 8f, sepY),
                    ApplyElementOpacity(theme.SeparatorColor),
                    1f,
                    roundCap: false);
            }
        }

        /// <inheritdoc />
        public override MacAccessibilityRole GetAccessibilityRole() => MacAccessibilityRole.Pane;

        /// <inheritdoc />
        public override string GetAccessibilityName() =>
            !string.IsNullOrEmpty(AccessibilityName)
                ? AccessibilityName!
                : (!string.IsNullOrEmpty(Name) ? Name! : "Tree Select Popup");
    }

    private sealed class MacPopupSearchField : MacSearchField
    {
        private readonly Action<MacKeyEventArgs> _onNavigateToTree;
        private readonly Action _onEscape;

        public MacPopupSearchField(
            string placeholder,
            Action<MacKeyEventArgs> onNavigateToTree,
            Action onEscape)
            : base(placeholder)
        {
            _onNavigateToTree = onNavigateToTree;
            _onEscape = onEscape;
        }

        public override void OnKeyDown(MacKeyEventArgs e)
        {
            if (e.Key == MacKey.Down || e.Key == MacKey.Up)
            {
                _onNavigateToTree(e);
                e.Handled = true;
                return;
            }

            if (e.Key == MacKey.Escape)
            {
                _onEscape();
                e.Handled = true;
                return;
            }

            base.OnKeyDown(e);
        }
    }
}
