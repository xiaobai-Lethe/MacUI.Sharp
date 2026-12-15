using System.Text;
using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Binding;
using MacUI.Sharp.Compatibility;
using MacUI.Sharp.Core;
using MacUI.Sharp.Localization;
using MacUI.Sharp.Overlay;
using MacUI.Sharp.Primitives;
using MacUI.Sharp.Theme;

namespace MacUI.Sharp.Controls;

/// <summary>
/// Hierarchical option node used by <see cref="MacCascader"/> to represent multi-level cascading choices
/// (such as Country / Province / City or Category / Subcategory / Item).
/// </summary>
public sealed class MacCascaderNode
{
    private List<MacCascaderNode> _children = new();

    public MacCascaderNode()
    {
    }

    public MacCascaderNode(
        string id,
        string label,
        MacIconGlyph icon = MacIconGlyph.None,
        bool isEnabled = true,
        object? tag = null)
    {
        Id = id ?? string.Empty;
        Label = label ?? string.Empty;
        Icon = icon;
        IsEnabled = isEnabled;
        Tag = tag;
    }

    public string Id { get; set; } = string.Empty;

    public string Label { get; set; } = string.Empty;

    public MacIconGlyph Icon { get; set; } = MacIconGlyph.None;

    public bool IsEnabled { get; set; } = true;

    public object? Tag { get; set; }

    public List<MacCascaderNode> Children
    {
        get => _children;
        set => _children = value ?? new List<MacCascaderNode>();
    }

    public bool HasChildren => _children.Count > 0;

    public MacCascaderNode AddChild(MacCascaderNode child)
    {
        if (child == null)
            throw new ArgumentNullException(nameof(child));
        _children.Add(child);
        return this;
    }

    public MacCascaderNode AddChild(
        string id,
        string label,
        MacIconGlyph icon = MacIconGlyph.None,
        bool isEnabled = true,
        object? tag = null) =>
        AddChild(new MacCascaderNode(id, label, icon, isEnabled, tag));

    public MacCascaderNode AddChildren(IEnumerable<MacCascaderNode> children)
    {
        if (children == null)
            throw new ArgumentNullException(nameof(children));
        foreach (MacCascaderNode child in children)
        {
            if (child != null)
                _children.Add(child);
        }
        return this;
    }
}

/// <summary>
/// Authentic Apple macOS cascading multi-column selector control featuring a recessed Sequoia / Liquid Glass
/// trigger field displaying the selected breadcrumb path, an optional circular clear (<c>×</c>) button,
/// and a floating frosted <see cref="MacPopupLayer"/> popup with 2..N side-by-side cascading columns,
/// optional live search filtering, hover or click expansion, and complete keyboard navigation.
/// </summary>
public class MacCascader : MacElement, IMacValidatable
{
    private readonly List<MacCascaderNode> _options = new();
    private readonly List<MacCascaderNode> _selectedPath = new();
    private readonly List<MacCascaderNode> _activeTrail = new();

    private string? _customPlaceholder;
    private string _separator = " / ";
    private bool _allowClear = true;
    private bool _isSearchable;
    private bool _expandOnHover;
    private bool _changeOnSelect;
    private Theme.ControlSize _controlSize = Theme.ControlSize.Regular;
    private float _columnWidth = 168f;
    private float _maxDropDownHeight = 260f;
    private string _searchText = string.Empty;

    private bool _isOpen;
    private int _activeColumnIndex;
    private bool _pressedBody;
    private bool _isClearHovered;
    private bool _isClearPressed;
    private MacValidationResult? _validation;

    private MacCascaderPopupPanel? _popupPanel;
    private MacPopupEntry? _popupEntry;
    private MacWindowRoot? _attachedRoot;
    private Action<MacElement?, MacElement?>? _focusChangedHandler;

    /// <summary>
    /// Raised whenever <see cref="SelectedPath"/> changes.
    /// </summary>
    public event Action<IReadOnlyList<MacCascaderNode>>? SelectionChanged;

    /// <summary>
    /// Raised immediately after the cascading dropdown popup opens.
    /// </summary>
    public event Action? PopupOpened;

    /// <summary>
    /// Raised immediately after the cascading dropdown popup closes.
    /// </summary>
    public event Action? PopupClosed;

    /// <summary>
    /// Raised whenever <see cref="ValidationState"/> changes.
    /// </summary>
    public event Action<MacValidationResult>? ValidationStateChanged;

    public MacCascader(
        string? placeholder = null,
        Theme.ControlSize controlSize = Theme.ControlSize.Regular)
    {
        _customPlaceholder = placeholder;
        _controlSize = controlSize;
        IsFocusable = true;
        Cursor = MacCursorType.Hand;
    }

    public IReadOnlyList<MacCascaderNode> Options
    {
        get => _options;
        set => SetOptions(value);
    }

    public IReadOnlyList<MacCascaderNode> SelectedPath
    {
        get => _selectedPath;
        set => SelectPath(value);
    }

    public IReadOnlyList<string> SelectedValuePath
    {
        get
        {
            if (_selectedPath.Count == 0)
                return Array.Empty<string>();

            var ids = new string[_selectedPath.Count];
            for (int i = 0; i < _selectedPath.Count; i++)
                ids[i] = _selectedPath[i].Id;
            return ids;
        }
        set => SelectByValues(value);
    }

    public string Placeholder
    {
        get => _customPlaceholder ?? MacLocalization.Current.Pick("请选择...", "Select...");
        set
        {
            if (string.Equals(_customPlaceholder, value, StringComparison.Ordinal))
                return;
            _customPlaceholder = value;
            InvalidateMeasure();
            InvalidateVisual();
        }
    }

    public string Separator
    {
        get => _separator;
        set
        {
            string next = value ?? " / ";
            if (string.Equals(_separator, next, StringComparison.Ordinal))
                return;
            _separator = next;
            InvalidateMeasure();
            InvalidateVisual();
            _popupPanel?.InvalidateVisual();
        }
    }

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

    public bool IsSearchable
    {
        get => _isSearchable;
        set
        {
            if (_isSearchable == value)
                return;
            _isSearchable = value;
            if (_popupPanel != null)
            {
                _popupPanel.IsSearchable = value;
                RepositionPopupIfOpen();
            }
        }
    }

    public bool ExpandOnHover
    {
        get => _expandOnHover;
        set
        {
            if (_expandOnHover == value)
                return;
            _expandOnHover = value;
            if (_popupPanel != null)
                _popupPanel.ExpandOnHover = value;
        }
    }

    public bool ChangeOnSelect
    {
        get => _changeOnSelect;
        set
        {
            if (_changeOnSelect == value)
                return;
            _changeOnSelect = value;
            if (_popupPanel != null)
                _popupPanel.ChangeOnSelect = value;
        }
    }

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

    public bool IsOpen
    {
        get => _isOpen;
        set
        {
            if (value)
                OpenPopup();
            else
                ClosePopup();
        }
    }

    public float ColumnWidth
    {
        get => _columnWidth;
        set
        {
            float clamped = Math.Max(110f, value);
            if (MathHelper.Approximately(_columnWidth, clamped))
                return;
            _columnWidth = clamped;
            if (_popupPanel != null)
            {
                _popupPanel.ColumnWidth = clamped;
                RepositionPopupIfOpen();
            }
        }
    }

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
            {
                _popupPanel.MaxPanelHeight = clamped;
                RepositionPopupIfOpen();
            }
        }
    }

    public string SearchText
    {
        get => _searchText;
        set
        {
            string next = value ?? string.Empty;
            if (string.Equals(_searchText, next, StringComparison.Ordinal))
                return;
            _searchText = next;
            if (_popupPanel != null)
            {
                _popupPanel.SetSearchText(next);
                RepositionPopupIfOpen();
            }
        }
    }

    public string DisplayText => FormatPath(_selectedPath, _separator);

    /// <summary>
    /// Optional synchronous validation delegate evaluated by <see cref="Validate"/> against <see cref="SelectedPath"/>.
    /// </summary>
    public Func<IReadOnlyList<MacCascaderNode>, MacValidationResult>? Validator { get; set; }

    /// <summary>
    /// Explicit validation outcome attached to this cascader, or <see langword="null"/> when unset.
    /// </summary>
    public MacValidationResult? Validation
    {
        get => _validation;
        set
        {
            if (Equals(_validation, value))
                return;

            MacValidationResult previousState = ValidationState;
            _validation = value;
            InvalidateVisual();

            MacValidationResult nextState = ValidationState;
            if (!Equals(previousState, nextState))
                ValidationStateChanged?.Invoke(nextState);
        }
    }

    /// <inheritdoc />
    public MacValidationResult ValidationState
    {
        get => _validation ?? MacValidationResult.Success;
        set => Validation = value ?? MacValidationResult.Success;
    }

    /// <summary>
    /// Optional validation message associated with <see cref="ValidationState"/>.
    /// </summary>
    public string? ValidationMessage => _validation?.Message;

    /// <inheritdoc />
    public MacValidationResult Validate()
    {
        Func<IReadOnlyList<MacCascaderNode>, MacValidationResult>? validator = Validator;
        if (validator != null)
        {
            ValidationState = validator(_selectedPath) ?? MacValidationResult.Success;
        }
        return ValidationState;
    }

    /// <summary>
    /// Clears any active validation state back to <see cref="MacValidationResult.Success"/>.
    /// </summary>
    public void ClearValidation()
    {
        Validation = null;
    }

    /// <summary>
    /// Applies a validation outcome built from <paramref name="severity"/> and an optional <paramref name="message"/>.
    /// </summary>
    public void SetValidation(MacValidationSeverity severity, string? message = null)
    {
        Validation = severity switch
        {
            MacValidationSeverity.None => MacValidationResult.Success,
            MacValidationSeverity.Info => new MacValidationResult(true, MacValidationSeverity.Info, message),
            MacValidationSeverity.Warning => new MacValidationResult(true, MacValidationSeverity.Warning, message),
            MacValidationSeverity.Error => new MacValidationResult(false, MacValidationSeverity.Error, message),
            _ => MacValidationResult.Success
        };
    }

    private bool TryGetValidationAccentColor(MacTheme theme, out MacColor color)
    {
        if (_validation != null)
        {
            if (!_validation.IsValid || _validation.Severity == MacValidationSeverity.Error)
            {
                color = MacInputHelpers.ResolveValidationErrorColor(theme);
                return true;
            }

            if (_validation.Severity == MacValidationSeverity.Warning)
            {
                color = MacSystemColors.SystemOrange.Resolve(theme.IsDark);
                return true;
            }
        }

        color = default;
        return false;
    }

    public MacCascader AddOption(MacCascaderNode node)
    {
        if (node == null)
            throw new ArgumentNullException(nameof(node));
        _options.Add(node);
        SyncPopupPanelState();
        InvalidateMeasure();
        InvalidateVisual();
        return this;
    }

    public MacCascader AddOptions(IEnumerable<MacCascaderNode> nodes)
    {
        if (nodes == null)
            throw new ArgumentNullException(nameof(nodes));
        foreach (MacCascaderNode node in nodes)
        {
            if (node != null)
                _options.Add(node);
        }
        SyncPopupPanelState();
        InvalidateMeasure();
        InvalidateVisual();
        return this;
    }

    public void SetOptions(IEnumerable<MacCascaderNode>? nodes)
    {
        _options.Clear();
        if (nodes != null)
        {
            foreach (MacCascaderNode node in nodes)
            {
                if (node != null)
                    _options.Add(node);
            }
        }

        bool hadSelection = _selectedPath.Count > 0;
        if (hadSelection && !ValidatePathInOptions(_selectedPath))
        {
            _selectedPath.Clear();
            _activeTrail.Clear();
            _activeColumnIndex = 0;
            SyncPopupPanelState();
            InvalidateMeasure();
            InvalidateVisual();
            SelectionChanged?.Invoke(Array.Empty<MacCascaderNode>());
            return;
        }

        SyncPopupPanelState();
        InvalidateMeasure();
        InvalidateVisual();
    }

    public void ClearOptions()
    {
        bool hadSelection = _selectedPath.Count > 0;
        _options.Clear();
        _selectedPath.Clear();
        _activeTrail.Clear();
        _activeColumnIndex = 0;
        ClosePopup();
        InvalidateMeasure();
        InvalidateVisual();

        if (hadSelection)
            SelectionChanged?.Invoke(Array.Empty<MacCascaderNode>());
    }

    public void SelectPath(IEnumerable<MacCascaderNode>? path)
    {
        var next = new List<MacCascaderNode>();
        if (path != null)
        {
            foreach (MacCascaderNode node in path)
            {
                if (node == null || !node.IsEnabled)
                    return;
                next.Add(node);
            }
        }

        if (next.Count > 0 && !ValidatePathInOptions(next))
            return;

        if (PathsEqual(_selectedPath, next))
            return;

        _selectedPath.Clear();
        _selectedPath.AddRange(next);

        _activeTrail.Clear();
        _activeTrail.AddRange(next);
        _activeColumnIndex = Math.Max(0, _activeTrail.Count - 1);

        SyncPopupPanelState();
        InvalidateMeasure();
        InvalidateVisual();
        SelectionChanged?.Invoke(_selectedPath.ToArray());
    }

    public void SelectByValues(IEnumerable<string>? valuePath)
    {
        if (valuePath == null)
        {
            ClearSelection();
            return;
        }

        var resolved = new List<MacCascaderNode>();
        IReadOnlyList<MacCascaderNode> level = _options;

        foreach (string id in valuePath)
        {
            MacCascaderNode? match = null;
            for (int i = 0; i < level.Count; i++)
            {
                if (string.Equals(level[i].Id, id, StringComparison.Ordinal))
                {
                    match = level[i];
                    break;
                }
            }

            if (match == null || !match.IsEnabled)
                return;

            resolved.Add(match);
            level = match.Children;
        }

        SelectPath(resolved);
    }

    public void ClearSelection()
    {
        if (_selectedPath.Count == 0)
            return;

        _selectedPath.Clear();
        _activeTrail.Clear();
        _activeColumnIndex = 0;
        _isClearHovered = false;
        _isClearPressed = false;
        SyncPopupPanelState();
        InvalidateMeasure();
        InvalidateVisual();
        SelectionChanged?.Invoke(Array.Empty<MacCascaderNode>());
    }

    public void OpenPopup()
    {
        if (!IsEnabled || _isOpen)
            return;

        _isOpen = true;
        _searchText = string.Empty;

        _activeTrail.Clear();
        if (_selectedPath.Count > 0)
        {
            _activeTrail.AddRange(_selectedPath);
            _activeColumnIndex = _activeTrail.Count - 1;
        }
        else
        {
            MacCascaderNode? first = FindFirstEnabled(_options);
            if (first != null)
                _activeTrail.Add(first);
            _activeColumnIndex = 0;
        }

        AttachPopupToLayerIfReady();
        InvalidateVisual();
        PopupOpened?.Invoke();
    }

    public void ClosePopup()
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
        PopupClosed?.Invoke();
    }

    /// <inheritdoc />
    protected override void OnDetachedFromVisualTree()
    {
        ClosePopup();
        base.OnDetachedFromVisualTree();
    }

    internal static string FormatPath(IReadOnlyList<MacCascaderNode> path, string separator)
    {
        if (path == null || path.Count == 0)
            return string.Empty;

        var sb = new StringBuilder();
        for (int i = 0; i < path.Count; i++)
        {
            if (i > 0)
                sb.Append(separator);
            sb.Append(path[i].Label);
        }
        return sb.ToString();
    }

    private void AttachPopupToLayerIfReady()
    {
        if (!_isOpen || _popupEntry != null)
            return;

        MacWindowRoot? root = MacWindowRoot.FindFor(this);
        if (root == null)
            return;

        EnsurePopupPanel();
        SyncPopupPanelState();
        _popupPanel!.LocalTheme = LocalTheme;

        _attachedRoot = root;
        _focusChangedHandler = (_, next) =>
        {
            if (next != null && !ReferenceEquals(next, this) && !IsElementInsidePopup(next))
                ClosePopup();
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

        if (_isSearchable)
        {
            root.FocusManager.SetFocus(_popupPanel.SearchField);
        }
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
        PopupClosed?.Invoke();
    }

    private void DetachFocusHook()
    {
        if (_attachedRoot != null && _focusChangedHandler != null)
            _attachedRoot.FocusManager.FocusChanged -= _focusChangedHandler;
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

    private void EnsurePopupPanel()
    {
        if (_popupPanel != null)
            return;

        _popupPanel = new MacCascaderPopupPanel(this);
    }

    private void SyncPopupPanelState()
    {
        if (_popupPanel == null)
            return;

        _popupPanel.ColumnWidth = _columnWidth;
        _popupPanel.MaxPanelHeight = _maxDropDownHeight;
        _popupPanel.IsSearchable = _isSearchable;
        _popupPanel.ExpandOnHover = _expandOnHover;
        _popupPanel.ChangeOnSelect = _changeOnSelect;
        _popupPanel.MinPanelWidth = Math.Max(_columnWidth, Bounds.Width);
        _popupPanel.SetSearchText(_searchText);
        _popupPanel.SyncState(_options, _activeTrail, _selectedPath, _activeColumnIndex);
    }

    private void RepositionPopupIfOpen()
    {
        if (!_isOpen || _popupEntry == null)
            return;

        _popupPanel?.InvalidateMeasure();
        _popupEntry.Anchor = Bounds;
        _attachedRoot?.PopupLayer.RepositionAll();
    }

    internal void HandleColumnNodeActivated(int columnIndex, MacCascaderNode node, bool fromHover)
    {
        if (node == null || !node.IsEnabled)
            return;

        TrimTrailTo(columnIndex);
        _activeTrail.Add(node);
        _activeColumnIndex = columnIndex;

        if (!fromHover)
        {
            if (!node.HasChildren)
            {
                CommitActiveTrail(closePopup: true);
                return;
            }

            if (_changeOnSelect)
            {
                CommitActiveTrail(closePopup: false);
            }
        }

        SyncPopupPanelState();
        RepositionPopupIfOpen();
    }

    internal void HandleSearchPathChosen(IReadOnlyList<MacCascaderNode> path)
    {
        if (path == null || path.Count == 0)
            return;

        SelectPath(path);
        ClosePopup();
        MacWindowRoot.FindFor(this)?.FocusManager.SetFocus(this);
    }

    internal void HandlePopupSearchTextChanged(string text)
    {
        _searchText = text ?? string.Empty;
        RepositionPopupIfOpen();
    }

    internal void HandlePopupKeyNavigation(MacKeyEventArgs e)
    {
        OnKeyDown(e);
    }

    private void CommitActiveTrail(bool closePopup)
    {
        if (_activeTrail.Count == 0)
            return;

        bool changed = !PathsEqual(_selectedPath, _activeTrail);
        if (changed)
        {
            _selectedPath.Clear();
            _selectedPath.AddRange(_activeTrail);
            InvalidateMeasure();
            InvalidateVisual();
            SelectionChanged?.Invoke(_selectedPath.ToArray());
        }

        if (closePopup)
        {
            ClosePopup();
            MacWindowRoot.FindFor(this)?.FocusManager.SetFocus(this);
        }
        else
        {
            SyncPopupPanelState();
        }
    }

    private void TrimTrailTo(int length)
    {
        int target = Math.Max(0, length);
        while (_activeTrail.Count > target)
            _activeTrail.RemoveAt(_activeTrail.Count - 1);
    }

    private IReadOnlyList<MacCascaderNode> GetColumnItems(int columnIndex)
    {
        if (columnIndex <= 0)
            return _options;

        int parentIdx = columnIndex - 1;
        if (parentIdx < _activeTrail.Count)
            return _activeTrail[parentIdx].Children;

        return Array.Empty<MacCascaderNode>();
    }

    private static MacCascaderNode? FindFirstEnabled(IReadOnlyList<MacCascaderNode> nodes)
    {
        for (int i = 0; i < nodes.Count; i++)
        {
            if (nodes[i].IsEnabled)
                return nodes[i];
        }
        return null;
    }

    private static int FindNextEnabledIndex(IReadOnlyList<MacCascaderNode> nodes, int currentIndex, int step)
    {
        if (nodes.Count == 0)
            return -1;

        int cursor = currentIndex < 0
            ? (step > 0 ? 0 : nodes.Count - 1)
            : currentIndex + step;

        while (cursor >= 0 && cursor < nodes.Count)
        {
            if (nodes[cursor].IsEnabled)
                return cursor;
            cursor += step;
        }

        return currentIndex >= 0 && currentIndex < nodes.Count && nodes[currentIndex].IsEnabled ? currentIndex : -1;
    }

    private bool ValidatePathInOptions(IReadOnlyList<MacCascaderNode> path)
    {
        IReadOnlyList<MacCascaderNode> level = _options;
        for (int i = 0; i < path.Count; i++)
        {
            bool found = false;
            for (int j = 0; j < level.Count; j++)
            {
                if (ReferenceEquals(level[j], path[i]))
                {
                    found = true;
                    level = level[j].Children;
                    break;
                }
            }
            if (!found)
                return false;
        }
        return true;
    }

    private static bool PathsEqual(IReadOnlyList<MacCascaderNode> a, IReadOnlyList<MacCascaderNode> b)
    {
        if (a.Count != b.Count)
            return false;
        for (int i = 0; i < a.Count; i++)
        {
            if (!ReferenceEquals(a[i], b[i]))
                return false;
        }
        return true;
    }

    private bool ShouldShowClearButton() =>
        _allowClear && IsEnabled && _selectedPath.Count > 0;

    private MacRect GetChevronRect()
    {
        float size = 12f;
        float rightPad = _controlSize == Theme.ControlSize.Mini ? 6f : 9f;
        return new MacRect(
            Bounds.Right - rightPad - size,
            Bounds.Y + (Bounds.Height - size) * 0.5f,
            size,
            size);
    }

    private MacRect GetClearButtonRect()
    {
        if (!ShouldShowClearButton())
            return MacRect.Empty;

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
        MacRect clearRect = GetClearButtonRect();
        bool overClear = !clearRect.IsEmpty && clearRect.Inflate(2.5f, 2.5f).Contains(e.Position);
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

        MacRect clearRect = GetClearButtonRect();
        if (!clearRect.IsEmpty && clearRect.Inflate(2.5f, 2.5f).Contains(e.Position))
        {
            _isClearPressed = true;
            _pressedBody = false;
            e.Handled = true;
            InvalidateVisual();
            return;
        }

        _pressedBody = true;
        _isClearPressed = false;
        e.Handled = true;
        InvalidateVisual();
    }

    public override void OnPointerReleased(MacPointerEventArgs e)
    {
        if (_isClearPressed)
        {
            _isClearPressed = false;
            e.Handled = true;
            InvalidateVisual();

            MacRect clearRect = GetClearButtonRect();
            if (IsEnabled && !clearRect.IsEmpty && clearRect.Inflate(3f, 3f).Contains(e.Position))
            {
                ClearSelection();
            }
            return;
        }

        if (!_pressedBody)
            return;

        _pressedBody = false;
        e.Handled = true;
        InvalidateVisual();

        if (IsEnabled && Bounds.Contains(e.Position))
        {
            if (_isOpen)
                ClosePopup();
            else
                OpenPopup();
        }
    }

    /// <inheritdoc />
    public override void OnPointerCaptureLost()
    {
        base.OnPointerCaptureLost();
        if (_pressedBody || _isClearPressed)
        {
            _pressedBody = false;
            _isClearPressed = false;
            InvalidateVisual();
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
                    OpenPopup();
                    e.Handled = true;
                    break;

                case MacKey.Backspace:
                case MacKey.Delete:
                    if (_allowClear && _selectedPath.Count > 0)
                    {
                        ClearSelection();
                        e.Handled = true;
                    }
                    break;
            }
            return;
        }

        // If actively filtering via search in popup, let popup panel handle Up/Down/Enter
        if (_isSearchable && !string.IsNullOrWhiteSpace(_searchText) && _popupPanel != null)
        {
            if (_popupPanel.HandleSearchModeKeyDown(e))
                return;
        }

        switch (e.Key)
        {
            case MacKey.Escape:
                ClosePopup();
                MacWindowRoot.FindFor(this)?.FocusManager.SetFocus(this);
                e.Handled = true;
                break;

            case MacKey.Down:
                MoveActiveSelectionInColumn(+1);
                e.Handled = true;
                break;

            case MacKey.Up:
                MoveActiveSelectionInColumn(-1);
                e.Handled = true;
                break;

            case MacKey.Right:
                StepIntoChildColumn();
                e.Handled = true;
                break;

            case MacKey.Left:
                StepToParentColumn();
                e.Handled = true;
                break;

            case MacKey.Enter:
            case MacKey.Space:
                if (_activeColumnIndex >= 0 && _activeColumnIndex < _activeTrail.Count)
                {
                    MacCascaderNode current = _activeTrail[_activeColumnIndex];
                    if (current.IsEnabled)
                    {
                        if (!current.HasChildren)
                        {
                            CommitActiveTrail(closePopup: true);
                        }
                        else if (_changeOnSelect)
                        {
                            CommitActiveTrail(closePopup: false);
                            StepIntoChildColumn();
                        }
                        else
                        {
                            StepIntoChildColumn();
                        }
                    }
                }
                e.Handled = true;
                break;
        }
    }

    private void MoveActiveSelectionInColumn(int step)
    {
        IReadOnlyList<MacCascaderNode> items = GetColumnItems(_activeColumnIndex);
        if (items.Count == 0)
            return;

        int currentIdx = -1;
        if (_activeColumnIndex < _activeTrail.Count)
        {
            MacCascaderNode activeNode = _activeTrail[_activeColumnIndex];
            for (int i = 0; i < items.Count; i++)
            {
                if (ReferenceEquals(items[i], activeNode))
                {
                    currentIdx = i;
                    break;
                }
            }
        }

        int nextIdx = FindNextEnabledIndex(items, currentIdx, step);
        if (nextIdx < 0)
            return;

        TrimTrailTo(_activeColumnIndex);
        _activeTrail.Add(items[nextIdx]);
        SyncPopupPanelState();
        RepositionPopupIfOpen();
    }

    private void StepIntoChildColumn()
    {
        if (_activeColumnIndex >= _activeTrail.Count)
            return;

        MacCascaderNode current = _activeTrail[_activeColumnIndex];
        if (!current.HasChildren)
            return;

        MacCascaderNode? firstChild = FindFirstEnabled(current.Children);
        if (firstChild == null)
            return;

        int childCol = _activeColumnIndex + 1;
        TrimTrailTo(childCol);
        _activeTrail.Add(firstChild);
        _activeColumnIndex = childCol;
        SyncPopupPanelState();
        RepositionPopupIfOpen();
    }

    private void StepToParentColumn()
    {
        if (_activeColumnIndex <= 0)
            return;

        TrimTrailTo(_activeColumnIndex);
        _activeColumnIndex--;
        SyncPopupPanelState();
        RepositionPopupIfOpen();
    }

    protected override MacSize MeasureOverride(MacSize availableSize)
    {
        MacTheme theme = EffectiveTheme;
        float height = MacSelectorChrome.GetSelectorHeight(_controlSize);
        float fontSize = ControlSizeMetrics.GetFontSize(_controlSize);
        MacTextStyle style = theme.Typography.Body with
        {
            FontSize = fontSize,
            Weight = _selectedPath.Count > 0 ? MacFontWeight.Medium : MacFontWeight.Regular
        };

        string display = _selectedPath.Count > 0 ? DisplayText : Placeholder;
        float textW = MacTextMetrics.MeasureSingleLineWidth(display, style);
        float trailingReserve = ShouldShowClearButton() ? 46f : 28f;
        float desiredW = Math.Max(180f, 12f + textW + trailingReserve);

        float finalW = float.IsInfinity(availableSize.Width)
            ? desiredW
            : Math.Min(availableSize.Width, Math.Max(120f, desiredW));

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
                    _popupPanel.MinPanelWidth = Math.Max(_columnWidth, bounds.Width);
                _attachedRoot?.PopupLayer.RepositionAll();
            }
        }
    }

    protected override void OnRender(IMacCanvas canvas)
    {
        if (Bounds.IsEmpty)
            return;

        MacTheme theme = EffectiveTheme;
        bool pressed = IsPressed || _pressedBody || _isOpen;
        float radius = MacButtonChrome.GetButtonCornerRadius(Bounds, _controlSize, theme.IsLiquidGlass);
        MacCornerRadius corner = new(radius);
        bool focusedOrOpen = IsFocused || _isOpen;
        bool hasValidationAccent = TryGetValidationAccentColor(theme, out MacColor validationColor);

        if (focusedOrOpen && IsEnabled && ShowFocusRing)
        {
            MacColor focusColor = hasValidationAccent
                ? validationColor.WithOpacity(theme.IsDark ? 0.42 : 0.32)
                : theme.FocusRingColor;
            MacButtonChrome.DrawFocusRing(
                canvas,
                Bounds,
                radius,
                ApplyElementOpacity(focusColor),
                squircle: true);
        }

        if (theme.IsLiquidGlass)
        {
            MacButtonChrome.DrawButtonSurface(
                canvas,
                Bounds,
                corner,
                theme,
                MacButtonVariant.Secondary,
                IsHovered,
                pressed,
                ApplyElementOpacity,
                squircle: true);
        }
        else
        {
            MacSelectorChrome.DrawInputWell(
                canvas,
                Bounds,
                radius,
                theme,
                focusedOrOpen && !hasValidationAccent,
                IsEnabled,
                ApplyElementOpacity,
                IsHovered);
        }

        if (hasValidationAccent)
        {
            canvas.DrawRoundRect(
                Bounds,
                corner,
                fill: null,
                stroke: ApplyElementOpacity(validationColor.WithOpacity(focusedOrOpen ? 0.95 : 0.85)),
                strokeWidth: focusedOrOpen ? 1.25f : 1.15f,
                squircle: true);
        }

        MacRect chevronRect = GetChevronRect();
        MacRect clearRect = GetClearButtonRect();

        float leftPad = _controlSize == Theme.ControlSize.Mini ? 7f : 10f;
        float textLeft = Bounds.X + leftPad;
        float textRight = (!clearRect.IsEmpty ? clearRect.Left : chevronRect.Left) - 6f;

        bool hasSelection = _selectedPath.Count > 0;
        if (hasSelection)
        {
            MacCascaderNode leaf = _selectedPath[_selectedPath.Count - 1];
            float iconSize = ControlSizeMetrics.GetIconSize(_controlSize);
            if (leaf.Icon != MacIconGlyph.None && textRight - textLeft > iconSize + 6f)
            {
                MacRect iconRect = new(
                    textLeft,
                    Bounds.Y + (Bounds.Height - iconSize) * 0.5f,
                    iconSize,
                    iconSize);
                MacGlyphPaths.DrawGlyph(canvas, leaf.Icon, iconRect, ApplyElementOpacity(theme.AccentColor), 1.55f);
                textLeft = iconRect.Right + 6f;
            }
        }

        string text = hasSelection ? DisplayText : Placeholder;
        if (!string.IsNullOrEmpty(text) && textRight > textLeft)
        {
            float fontSize = ControlSizeMetrics.GetFontSize(_controlSize);
            MacColor textColor = hasSelection ? theme.LabelColor : theme.TertiaryLabelColor;
            MacTextStyle style = theme.Typography.GetStyle(
                MacTypographyRole.Body,
                ApplyElementOpacity(textColor),
                MacTextAlignment.Start) with
            {
                FontSize = fontSize,
                Weight = hasSelection ? MacFontWeight.Medium : MacFontWeight.Regular,
                VerticalAlignment = MacVerticalAlignment.Center,
                Trimming = MacTextTrimming.CharacterEllipsis
            };

            canvas.DrawText(text, new MacRect(textLeft, Bounds.Y, textRight - textLeft, Bounds.Height), style);
        }

        if (!clearRect.IsEmpty)
        {
            MacSelectorChrome.DrawClearPill(
                canvas,
                clearRect,
                theme,
                _isClearHovered || _isClearPressed,
                ApplyElementOpacity);
        }

        MacColor chevColor = _isOpen
            ? ApplyElementOpacity(theme.AccentColor)
            : ApplyElementOpacity(theme.SecondaryLabelColor);

        MacButtonChrome.DrawChevron(
            canvas,
            chevronRect,
            _isOpen ? MacChevronDirection.Up : MacChevronDirection.Down,
            chevColor,
            _controlSize == Theme.ControlSize.Mini ? 1.35f : 1.55f);
    }

    /// <inheritdoc />
    public override MacAccessibilityRole GetAccessibilityRole() => MacAccessibilityRole.ComboBox;

    /// <inheritdoc />
    public override string GetAccessibilityName()
    {
        if (!string.IsNullOrWhiteSpace(AccessibilityName))
            return AccessibilityName!;
        if (!string.IsNullOrWhiteSpace(_customPlaceholder))
            return _customPlaceholder!;
        if (!string.IsNullOrWhiteSpace(Name))
            return Name!;
        return "Cascader";
    }

    /// <inheritdoc />
    public override string? GetAccessibilityValue() =>
        _selectedPath.Count > 0 ? DisplayText : null;

    /// <inheritdoc />
    public override bool? GetAccessibilityExpandedState() => _isOpen;

    // =========================================================================
    // Internal Floating Multi-Column Cascader Popup Panel
    // =========================================================================

    private sealed class MacCascaderPopupPanel : MacElement
    {
        private const float OuterPadding = 5f;
        private const float SearchBarHeight = 30f;
        private const float SearchAreaBottomGap = 6f;
        private const float RowHeight = 27f;

        private sealed class CascaderSearchField : MacSearchField
        {
            private readonly MacCascader _owner;

            public CascaderSearchField(MacCascader owner)
                : base(MacLocalization.Current.Pick("搜索...", "Search..."))
            {
                _owner = owner;
            }

            public override void OnKeyDown(MacKeyEventArgs e)
            {
                if (e.Key == MacKey.Down || e.Key == MacKey.Up || e.Key == MacKey.Enter || e.Key == MacKey.Escape)
                {
                    _owner.HandlePopupKeyNavigation(e);
                    if (e.Handled)
                        return;
                }
                base.OnKeyDown(e);
            }
        }

        private readonly MacCascader _owner;
        private readonly CascaderSearchField _searchField;
        private readonly List<IReadOnlyList<MacCascaderNode>> _columns = new();
        private readonly List<float> _columnScrollOffsets = new();
        private readonly List<MacCascaderNode> _activeTrail = new();
        private readonly List<MacCascaderNode> _selectedPath = new();
        private readonly List<List<MacCascaderNode>> _searchMatches = new();

        private float _columnWidth = 168f;
        private float _minPanelWidth = 168f;
        private float _maxPanelHeight = 260f;
        private bool _isSearchable;
        private bool _expandOnHover;
        private bool _changeOnSelect;
        private int _activeColumnIndex;

        private int _hoveredColumn = -1;
        private int _hoveredRow = -1;
        private int _searchHighlightIndex = -1;
        private float _searchScrollOffset;
        private bool _suppressSearchFeedback;
        private bool _suppressChildLayoutInvalidation;

        public MacCascaderPopupPanel(MacCascader owner)
        {
            _owner = owner;
            IsFocusable = false;
            ClipToBounds = false;

            _searchField = new CascaderSearchField(owner);
            _searchField.TextChanged += text =>
            {
                if (_suppressSearchFeedback)
                    return;
                RebuildSearchMatches(text);
                _owner.HandlePopupSearchTextChanged(text);
                InvalidateMeasure();
                InvalidateVisual();
            };
            AddChild(_searchField);
        }

        public MacSearchField SearchField => _searchField;

        public float ColumnWidth
        {
            get => _columnWidth;
            set
            {
                _columnWidth = Math.Max(110f, value);
                InvalidateMeasure();
            }
        }

        public float MinPanelWidth
        {
            get => _minPanelWidth;
            set
            {
                _minPanelWidth = Math.Max(110f, value);
                InvalidateMeasure();
            }
        }

        public float MaxPanelHeight
        {
            get => _maxPanelHeight;
            set
            {
                _maxPanelHeight = Math.Max(100f, value);
                InvalidateMeasure();
            }
        }

        public bool IsSearchable
        {
            get => _isSearchable;
            set
            {
                _isSearchable = value;
                _searchField.IsVisible = value;
                InvalidateMeasure();
                InvalidateVisual();
            }
        }

        public bool ExpandOnHover
        {
            get => _expandOnHover;
            set => _expandOnHover = value;
        }

        public bool ChangeOnSelect
        {
            get => _changeOnSelect;
            set => _changeOnSelect = value;
        }

        public void SetSearchText(string text)
        {
            _suppressSearchFeedback = true;
            _searchField.Placeholder = MacLocalization.Current.Pick("搜索...", "Search...");
            _searchField.Text = text ?? string.Empty;
            _suppressSearchFeedback = false;
            RebuildSearchMatches(_searchField.Text);
        }

        public void SyncState(
            IReadOnlyList<MacCascaderNode> roots,
            IReadOnlyList<MacCascaderNode> activeTrail,
            IReadOnlyList<MacCascaderNode> selectedPath,
            int activeColumnIndex)
        {
            _activeTrail.Clear();
            for (int i = 0; i < activeTrail.Count; i++)
                _activeTrail.Add(activeTrail[i]);

            _selectedPath.Clear();
            for (int i = 0; i < selectedPath.Count; i++)
                _selectedPath.Add(selectedPath[i]);

            _activeColumnIndex = activeColumnIndex;

            _columns.Clear();
            _columns.Add(roots);
            for (int i = 0; i < _activeTrail.Count; i++)
            {
                if (_activeTrail[i].HasChildren)
                    _columns.Add(_activeTrail[i].Children);
                else
                    break;
            }

            while (_columnScrollOffsets.Count < _columns.Count)
                _columnScrollOffsets.Add(0f);
            while (_columnScrollOffsets.Count > _columns.Count)
                _columnScrollOffsets.RemoveAt(_columnScrollOffsets.Count - 1);

            if (_isSearchable && !string.IsNullOrWhiteSpace(_searchField.Text))
                RebuildSearchMatches(_searchField.Text);

            InvalidateMeasure();
            InvalidateVisual();
        }

        public bool HandleSearchModeKeyDown(MacKeyEventArgs e)
        {
            switch (e.Key)
            {
                case MacKey.Down:
                    if (_searchMatches.Count > 0)
                    {
                        _searchHighlightIndex = (_searchHighlightIndex + 1) % _searchMatches.Count;
                        InvalidateVisual();
                    }
                    e.Handled = true;
                    return true;

                case MacKey.Up:
                    if (_searchMatches.Count > 0)
                    {
                        _searchHighlightIndex = _searchHighlightIndex <= 0
                            ? _searchMatches.Count - 1
                            : _searchHighlightIndex - 1;
                        InvalidateVisual();
                    }
                    e.Handled = true;
                    return true;

                case MacKey.Enter:
                    if (_searchHighlightIndex >= 0 && _searchHighlightIndex < _searchMatches.Count)
                    {
                        _owner.HandleSearchPathChosen(_searchMatches[_searchHighlightIndex]);
                    }
                    e.Handled = true;
                    return true;

                case MacKey.Escape:
                    _owner.ClosePopup();
                    e.Handled = true;
                    return true;
            }

            return false;
        }

        private bool IsInSearchMode() =>
            _isSearchable && !string.IsNullOrWhiteSpace(_searchField.Text);

        private void RebuildSearchMatches(string query)
        {
            _searchMatches.Clear();
            _searchScrollOffset = 0f;

            if (string.IsNullOrWhiteSpace(query))
            {
                _searchHighlightIndex = -1;
                return;
            }

            var pathStack = new List<MacCascaderNode>();
            CollectSearchMatches(_owner._options, query.Trim(), pathStack);
            _searchHighlightIndex = _searchMatches.Count > 0 ? 0 : -1;
        }

        private void CollectSearchMatches(
            IReadOnlyList<MacCascaderNode> nodes,
            string query,
            List<MacCascaderNode> prefix)
        {
            for (int i = 0; i < nodes.Count; i++)
            {
                MacCascaderNode node = nodes[i];
                if (!node.IsEnabled)
                    continue;

                prefix.Add(node);
                if (!node.HasChildren || _changeOnSelect)
                {
                    string formatted = FormatPath(prefix, _owner._separator);
                    if (MacSelectorChrome.ContainsIgnoreCase(formatted, query))
                    {
                        _searchMatches.Add(new List<MacCascaderNode>(prefix));
                    }
                }

                if (node.HasChildren)
                    CollectSearchMatches(node.Children, query, prefix);

                prefix.RemoveAt(prefix.Count - 1);
            }
        }

        private MacRect GetBodyRect()
        {
            float top = Bounds.Y + OuterPadding + (_isSearchable ? SearchBarHeight + SearchAreaBottomGap : 0f);
            return new MacRect(
                Bounds.X + OuterPadding,
                top,
                Math.Max(0f, Bounds.Width - OuterPadding * 2f),
                Math.Max(0f, Bounds.Bottom - OuterPadding - top));
        }

        private float GetEffectiveColumnWidth(float bodyWidth)
        {
            if (_columns.Count <= 0)
                return _columnWidth;
            float totalDividers = Math.Max(0, _columns.Count - 1);
            return Math.Max(_columnWidth, (bodyWidth - totalDividers) / _columns.Count);
        }

        public override void OnPointerMoved(MacPointerEventArgs e)
        {
            MacRect body = GetBodyRect();
            if (!body.Contains(e.Position))
            {
                if (_hoveredColumn != -1 || _hoveredRow != -1)
                {
                    _hoveredColumn = -1;
                    _hoveredRow = -1;
                    InvalidateVisual();
                }
                return;
            }

            if (IsInSearchMode())
            {
                int idx = (int)Math.Floor((e.Position.Y - body.Y + _searchScrollOffset) / RowHeight);
                int nextIdx = idx >= 0 && idx < _searchMatches.Count ? idx : -1;
                if (_searchHighlightIndex != nextIdx)
                {
                    _searchHighlightIndex = nextIdx;
                    InvalidateVisual();
                }
                return;
            }

            if (HitTestColumnItem(e.Position, body, out int colIdx, out int rowIdx))
            {
                bool changed = _hoveredColumn != colIdx || _hoveredRow != rowIdx;
                _hoveredColumn = colIdx;
                _hoveredRow = rowIdx;

                if (_expandOnHover && changed && colIdx >= 0 && colIdx < _columns.Count && rowIdx >= 0 && rowIdx < _columns[colIdx].Count)
                {
                    MacCascaderNode hoveredNode = _columns[colIdx][rowIdx];
                    if (hoveredNode.IsEnabled && hoveredNode.HasChildren)
                    {
                        _owner.HandleColumnNodeActivated(colIdx, hoveredNode, fromHover: true);
                    }
                }

                if (changed)
                    InvalidateVisual();
            }
            else if (_hoveredColumn != -1 || _hoveredRow != -1)
            {
                _hoveredColumn = -1;
                _hoveredRow = -1;
                InvalidateVisual();
            }
        }

        public override void OnPointerExited(MacPointerEventArgs e)
        {
            if (_hoveredColumn != -1 || _hoveredRow != -1)
            {
                _hoveredColumn = -1;
                _hoveredRow = -1;
                InvalidateVisual();
            }
        }

        public override void OnPointerPressed(MacPointerEventArgs e)
        {
            if (e.Button != MacPointerButton.Left)
                return;

            MacRect body = GetBodyRect();
            if (!body.Contains(e.Position))
            {
                e.Handled = true;
                return;
            }

            if (IsInSearchMode())
            {
                int idx = (int)Math.Floor((e.Position.Y - body.Y + _searchScrollOffset) / RowHeight);
                if (idx >= 0 && idx < _searchMatches.Count)
                {
                    _owner.HandleSearchPathChosen(_searchMatches[idx]);
                }
                e.Handled = true;
                return;
            }

            if (HitTestColumnItem(e.Position, body, out int colIdx, out int rowIdx))
            {
                MacCascaderNode node = _columns[colIdx][rowIdx];
                if (node.IsEnabled)
                    _owner.HandleColumnNodeActivated(colIdx, node, fromHover: false);
            }

            e.Handled = true;
        }

        public override void OnScrollWheel(MacScrollEventArgs e)
        {
            if (!IsEnabled)
                return;

            MacRect body = GetBodyRect();
            if (!body.Contains(e.Position))
                return;

            if (IsInSearchMode())
            {
                float maxScroll = Math.Max(0f, _searchMatches.Count * RowHeight - body.Height);
                float next = MathHelper.Clamp(_searchScrollOffset - e.DeltaY * 28f, 0f, maxScroll);
                if (!MathHelper.Approximately(_searchScrollOffset, next))
                {
                    _searchScrollOffset = next;
                    InvalidateVisual();
                    e.Handled = true;
                }
                return;
            }

            float colW = GetEffectiveColumnWidth(body.Width);
            int colIdx = (int)Math.Floor((e.Position.X - body.X) / (colW + 1f));
            if (colIdx >= 0 && colIdx < _columns.Count)
            {
                float maxScroll = Math.Max(0f, _columns[colIdx].Count * RowHeight - body.Height);
                float before = _columnScrollOffsets[colIdx];
                float next = MathHelper.Clamp(before - e.DeltaY * 28f, 0f, maxScroll);
                if (!MathHelper.Approximately(before, next))
                {
                    _columnScrollOffsets[colIdx] = next;
                    InvalidateVisual();
                    e.Handled = true;
                }
            }
        }

        private bool HitTestColumnItem(MacPoint point, MacRect body, out int columnIndex, out int rowIndex)
        {
            columnIndex = -1;
            rowIndex = -1;
            if (_columns.Count == 0 || body.IsEmpty)
                return false;

            float colW = GetEffectiveColumnWidth(body.Width);
            float localX = point.X - body.X;
            int col = (int)Math.Floor(localX / (colW + 1f));
            if (col < 0 || col >= _columns.Count)
                return false;

            IReadOnlyList<MacCascaderNode> items = _columns[col];
            float scrollY = col < _columnScrollOffsets.Count ? _columnScrollOffsets[col] : 0f;
            int row = (int)Math.Floor((point.Y - body.Y + scrollY) / RowHeight);
            if (row < 0 || row >= items.Count)
                return false;

            columnIndex = col;
            rowIndex = row;
            return true;
        }

        protected override MacSize MeasureOverride(MacSize availableSize)
        {
            float searchExtraH = _isSearchable ? SearchBarHeight + SearchAreaBottomGap : 0f;
            float desiredW;
            float contentH;

            if (IsInSearchMode())
            {
                desiredW = Math.Max(_minPanelWidth, 260f);
                contentH = Math.Max(RowHeight, _searchMatches.Count * RowHeight);
            }
            else
            {
                int colCount = Math.Max(1, _columns.Count);
                desiredW = Math.Max(_minPanelWidth, colCount * _columnWidth + Math.Max(0, colCount - 1) + OuterPadding * 2f);

                int maxRows = 1;
                for (int c = 0; c < _columns.Count; c++)
                {
                    if (_columns[c].Count > maxRows)
                        maxRows = _columns[c].Count;
                }
                contentH = Math.Max(RowHeight * 2f, maxRows * RowHeight);
            }

            float desiredH = Math.Min(_maxPanelHeight, OuterPadding * 2f + searchExtraH + contentH);

            if (!float.IsInfinity(availableSize.Width))
                desiredW = Math.Min(desiredW, availableSize.Width);
            if (!float.IsInfinity(availableSize.Height))
                desiredH = Math.Min(desiredH, availableSize.Height);

            if (_isSearchable)
                _searchField.Measure(new MacSize(Math.Max(60f, desiredW - OuterPadding * 2f), SearchBarHeight));

            return new MacSize(desiredW, desiredH);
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
            _suppressChildLayoutInvalidation = true;
            try
            {
                if (_isSearchable)
                {
                    MacRect searchRect = new(
                        bounds.X + OuterPadding + 2f,
                        bounds.Y + OuterPadding + 1f,
                        Math.Max(0f, bounds.Width - OuterPadding * 2f - 4f),
                        SearchBarHeight - 2f);
                    _searchField.IsVisible = true;
                    if (_searchField.IsMeasureDirty)
                        _searchField.Measure(searchRect.Size);
                    _searchField.Arrange(searchRect);
                }
                else
                {
                    _searchField.IsVisible = false;
                    _searchField.Arrange(MacRect.Empty);
                }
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

            MacTheme theme = EffectiveTheme;
            MacSelectorChrome.DrawDropdownShell(canvas, Bounds, theme, ApplyElementOpacity);

            if (_isSearchable)
            {
                float sepY = Bounds.Y + OuterPadding + SearchBarHeight + SearchAreaBottomGap * 0.5f;
                canvas.DrawLine(
                    new MacPoint(Bounds.Left + OuterPadding, sepY),
                    new MacPoint(Bounds.Right - OuterPadding, sepY),
                    ApplyElementOpacity(theme.SeparatorColor),
                    1f,
                    roundCap: false);
            }

            MacRect body = GetBodyRect();
            if (body.IsEmpty)
                return;

            if (IsInSearchMode())
            {
                RenderSearchMatches(canvas, body, theme);
            }
            else
            {
                RenderCascadingColumns(canvas, body, theme);
            }
        }

        private void RenderSearchMatches(IMacCanvas canvas, MacRect body, MacTheme theme)
        {
            canvas.Save();
            canvas.ClipRect(body);

            if (_searchMatches.Count == 0)
            {
                string noResults = MacLocalization.Current.Get(
                    "common.noResults",
                    MacLocalization.Current.Pick("无匹配结果", "No Matching Results"));

                MacTextStyle emptyStyle = theme.Typography.GetStyle(
                    MacTypographyRole.Callout,
                    ApplyElementOpacity(theme.SecondaryLabelColor),
                    MacTextAlignment.Center) with
                {
                    VerticalAlignment = MacVerticalAlignment.Center
                };
                canvas.DrawText(noResults, body, emptyStyle);
                canvas.Restore();
                return;
            }

            for (int i = 0; i < _searchMatches.Count; i++)
            {
                float y = body.Y + i * RowHeight - _searchScrollOffset;
                if (y + RowHeight < body.Top || y > body.Bottom)
                    continue;

                MacRect rowRect = new(body.X + 2f, y + 1f, Math.Max(0f, body.Width - 4f), RowHeight - 2f);
                bool highlighted = i == _searchHighlightIndex;

                if (highlighted)
                {
                    MacSelectorChrome.DrawMenuSelectionPill(canvas, rowRect, theme, ApplyElementOpacity);
                }

                string pathLabel = FormatPath(_searchMatches[i], _owner._separator);
                MacColor textColor = highlighted ? theme.AccentForegroundColor : theme.LabelColor;
                MacTextStyle style = theme.Typography.GetStyle(
                    MacTypographyRole.Body,
                    ApplyElementOpacity(textColor),
                    MacTextAlignment.Start) with
                {
                    FontSize = 12.5f,
                    Weight = highlighted ? MacFontWeight.Medium : MacFontWeight.Regular,
                    VerticalAlignment = MacVerticalAlignment.Center,
                    Trimming = MacTextTrimming.CharacterEllipsis
                };

                canvas.DrawText(pathLabel, new MacRect(rowRect.X + 8f, rowRect.Y, Math.Max(0f, rowRect.Width - 16f), rowRect.Height), style);
            }

            canvas.Restore();
        }

        private void RenderCascadingColumns(IMacCanvas canvas, MacRect body, MacTheme theme)
        {
            if (_columns.Count == 0 || (_columns.Count == 1 && _columns[0].Count == 0))
            {
                string emptyLabel = MacLocalization.Current.Pick("暂无选项", "No Options");
                MacTextStyle emptyStyle = theme.Typography.GetStyle(
                    MacTypographyRole.Callout,
                    ApplyElementOpacity(theme.SecondaryLabelColor),
                    MacTextAlignment.Center) with
                {
                    VerticalAlignment = MacVerticalAlignment.Center
                };
                canvas.DrawText(emptyLabel, body, emptyStyle);
                return;
            }

            float colW = GetEffectiveColumnWidth(body.Width);

            for (int c = 0; c < _columns.Count; c++)
            {
                float colX = body.X + c * (colW + 1f);
                MacRect colRect = new(colX, body.Y, colW, body.Height);

                if (c > 0)
                {
                    float sepX = colX - 0.5f;
                    canvas.DrawLine(
                        new MacPoint(sepX, body.Top + 2f),
                        new MacPoint(sepX, body.Bottom - 2f),
                        ApplyElementOpacity(theme.SeparatorColor),
                        1f,
                        roundCap: false);
                }

                IReadOnlyList<MacCascaderNode> items = _columns[c];
                float scrollY = c < _columnScrollOffsets.Count ? _columnScrollOffsets[c] : 0f;
                MacCascaderNode? activeInCol = c < _activeTrail.Count ? _activeTrail[c] : null;
                MacCascaderNode? selectedInCol = c < _selectedPath.Count ? _selectedPath[c] : null;
                bool isFocusedCol = c == _activeColumnIndex;

                canvas.Save();
                canvas.ClipRect(colRect);

                for (int r = 0; r < items.Count; r++)
                {
                    float y = colRect.Y + r * RowHeight - scrollY;
                    if (y + RowHeight < colRect.Top || y > colRect.Bottom)
                        continue;

                    MacCascaderNode node = items[r];
                    MacRect rowRect = new(colRect.X + 2f, y + 1f, Math.Max(0f, colRect.Width - 4f), RowHeight - 2f);

                    bool isActiveNode = ReferenceEquals(node, activeInCol);
                    bool isCommittedNode = ReferenceEquals(node, selectedInCol);
                    bool isHoveredRow = _hoveredColumn == c && _hoveredRow == r && node.IsEnabled;

                    bool useAccentPill = isActiveNode && isFocusedCol && node.IsEnabled;
                    bool useTrailTint = (isActiveNode || isCommittedNode) && !useAccentPill && node.IsEnabled;

                    if (useAccentPill)
                    {
                        MacSelectorChrome.DrawMenuSelectionPill(canvas, rowRect, theme, ApplyElementOpacity);
                    }
                    else if (useTrailTint)
                    {
                        float pillRadius = theme.IsLiquidGlass ? 7f : 5f;
                        MacColor trailBg = theme.IsDark
                            ? MacColor.FromRgba(255, 255, 255, 0.12)
                            : MacColor.FromRgba(0, 0, 0, 0.08);
                        canvas.DrawRoundRect(
                            rowRect,
                            new MacCornerRadius(pillRadius),
                            new MacSolidBrush(ApplyElementOpacity(trailBg)),
                            squircle: true);
                    }
                    else if (isHoveredRow)
                    {
                        float pillRadius = theme.IsLiquidGlass ? 7f : 5f;
                        MacButtonChrome.DrawSoftHoverPill(
                            canvas,
                            rowRect,
                            new MacCornerRadius(pillRadius),
                            theme,
                            isHovered: true,
                            isPressed: false,
                            ApplyElementOpacity,
                            squircle: true);
                    }

                    MacColor fgColor = useAccentPill
                        ? theme.AccentForegroundColor
                        : node.IsEnabled
                            ? theme.LabelColor
                            : theme.TertiaryLabelColor;

                    float textLeft = rowRect.X + 8f;
                    float textRight = rowRect.Right - (node.HasChildren ? 22f : (isCommittedNode ? 22f : 8f));

                    if (node.Icon != MacIconGlyph.None && textRight - textLeft > 18f)
                    {
                        MacRect iconRect = new(textLeft, rowRect.Y + (rowRect.Height - 13f) * 0.5f, 13f, 13f);
                        MacColor iconCol = useAccentPill
                            ? theme.AccentForegroundColor
                            : node.IsEnabled
                                ? theme.SecondaryLabelColor
                                : theme.TertiaryLabelColor;
                        MacGlyphPaths.DrawGlyph(canvas, node.Icon, iconRect, ApplyElementOpacity(iconCol), 1.5f);
                        textLeft = iconRect.Right + 6f;
                    }

                    if (textRight > textLeft)
                    {
                        MacTextStyle itemStyle = theme.Typography.GetStyle(
                            MacTypographyRole.Body,
                            ApplyElementOpacity(fgColor),
                            MacTextAlignment.Start) with
                        {
                            FontSize = 12.5f,
                            Weight = (useAccentPill || isCommittedNode) ? MacFontWeight.Medium : MacFontWeight.Regular,
                            VerticalAlignment = MacVerticalAlignment.Center,
                            Trimming = MacTextTrimming.CharacterEllipsis
                        };

                        canvas.DrawText(node.Label, new MacRect(textLeft, rowRect.Y, textRight - textLeft, rowRect.Height), itemStyle);
                    }

                    if (node.HasChildren)
                    {
                        MacRect chevRect = new(
                            rowRect.Right - 16f,
                            rowRect.Y + (rowRect.Height - 11f) * 0.5f,
                            11f,
                            11f);
                        MacColor chevColor = useAccentPill
                            ? theme.AccentForegroundColor
                            : node.IsEnabled
                                ? theme.SecondaryLabelColor
                                : theme.TertiaryLabelColor;
                        MacButtonChrome.DrawChevron(canvas, chevRect, MacChevronDirection.Right, ApplyElementOpacity(chevColor), 1.45f);
                    }
                    else if (isCommittedNode)
                    {
                        MacRect checkRect = new(
                            rowRect.Right - 17f,
                            rowRect.Y + (rowRect.Height - 11f) * 0.5f,
                            11f,
                            11f);
                        MacColor checkColor = useAccentPill ? theme.AccentForegroundColor : theme.AccentColor;
                        MacGlyphPaths.DrawGlyph(canvas, MacIconGlyph.Check, checkRect, ApplyElementOpacity(checkColor), 1.6f);
                    }
                }

                // Subtle vertical overlay thumb if column overflows
                float totalColH = items.Count * RowHeight;
                if (totalColH > colRect.Height + 1f && colRect.Height > 16f)
                {
                    float ratio = MathHelper.Clamp(colRect.Height / totalColH, 0.12f, 1f);
                    float thumbH = Math.Max(20f, (colRect.Height - 6f) * ratio);
                    float maxScroll = Math.Max(1f, totalColH - colRect.Height);
                    float t = MathHelper.Clamp(scrollY / maxScroll, 0f, 1f);
                    float thumbY = colRect.Top + 3f + (colRect.Height - 6f - thumbH) * t;
                    MacRect thumbRect = new(colRect.Right - 5f, thumbY, 3.5f, thumbH);
                    MacColor thumbCol = theme.IsDark
                        ? MacColor.FromRgba(255, 255, 255, 0.28)
                        : MacColor.FromRgba(0, 0, 0, 0.22);
                    canvas.DrawRoundRect(thumbRect, new MacCornerRadius(1.75f), new MacSolidBrush(ApplyElementOpacity(thumbCol)), squircle: false);
                }

                canvas.Restore();
            }
        }

        /// <inheritdoc />
        public override MacAccessibilityRole GetAccessibilityRole() => MacAccessibilityRole.Pane;

        /// <inheritdoc />
        public override string GetAccessibilityName() =>
            !string.IsNullOrWhiteSpace(AccessibilityName)
                ? AccessibilityName!
                : (!string.IsNullOrWhiteSpace(Name) ? Name! : "Cascader Popup");
    }
}
