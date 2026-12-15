using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Binding;
using MacUI.Sharp.Compatibility;
using MacUI.Sharp.Core;
using MacUI.Sharp.Overlay;
using MacUI.Sharp.Primitives;
using MacUI.Sharp.Theme;

namespace MacUI.Sharp.Controls;

/// <summary>
/// Authentic Apple macOS multi-selection combo box inspired by Devolutions <c>MultiComboBox</c>
/// and AntdUI <c>SelectMultiple</c>: recessed macOS field displaying selected options as closable
/// colored macOS tag chips (<c>×</c> to remove) with an overflow <c>+N</c> pill and a frosted
/// <see cref="MacPopupLayer"/> checkbox dropdown list.
/// </summary>
public class MacMultiSelect : MacElement, IMacValidatable
{
    private const float ChipHeight = 21f;
    private const float ChipGapX = 5f;
    private const float ChipGapY = 4f;
    private const float FieldPadX = 6f;
    private const float FieldPadY = 4f;

    private readonly List<MacSelectOption> _items = new();
    private readonly List<string> _selectedValues = new();
    private readonly List<MacRect> _chipCloseRects = new();
    private readonly List<string> _chipValues = new();

    private string _placeholder = "Select options...";
    private int _maxVisibleTags = 4;
    private bool _isOpen;
    private int _highlightedIndex = -1;
    private Theme.ControlSize _controlSize = Theme.ControlSize.Regular;
    private MacTagColor _tagColor = MacTagColor.Accent;
    private bool _showClearButton = true;
    private float _maxDropDownHeight = 260f;
    private MacValidationResult? _validation;

    private int _hoveredCloseIndex = -1;
    private int _pressedCloseIndex = -1;
    private bool _isClearHovered;
    private bool _isClearPressed;
    private bool _pressedBody;

    private MacSelectorDropdownPanel? _popupPanel;
    private MacPopupEntry? _popupEntry;
    private MacWindowRoot? _attachedRoot;
    private Action<MacElement?, MacElement?>? _focusChangedHandler;

    public event Action<IReadOnlyList<string>>? SelectionChanged;
    public event Action<bool>? OpenChanged;

    /// <summary>
    /// Raised whenever <see cref="ValidationState"/> changes.
    /// </summary>
    public event Action<MacValidationResult>? ValidationStateChanged;

    public MacMultiSelect(
        string placeholder = "Select options...",
        Theme.ControlSize controlSize = Theme.ControlSize.Regular)
    {
        _placeholder = placeholder ?? string.Empty;
        _controlSize = controlSize;
        IsFocusable = true;
        Cursor = MacCursorType.Hand;
    }

    public IReadOnlyList<MacSelectOption> Items
    {
        get => _items;
        set => SetItems(value);
    }

    public IReadOnlyList<string> SelectedValues
    {
        get => _selectedValues;
        set => SetSelectedValues(value);
    }

    public IReadOnlyList<MacSelectOption> SelectedOptions
    {
        get
        {
            var result = new List<MacSelectOption>(_selectedValues.Count);
            for (int i = 0; i < _selectedValues.Count; i++)
            {
                MacSelectOption? opt = FindOption(_selectedValues[i]);
                if (opt != null)
                    result.Add(opt);
            }
            return result;
        }
    }

    public string Placeholder
    {
        get => _placeholder;
        set
        {
            string next = value ?? string.Empty;
            if (string.Equals(_placeholder, next, StringComparison.Ordinal)) return;
            _placeholder = next;
            InvalidateVisual();
        }
    }

    public int MaxVisibleTags
    {
        get => _maxVisibleTags;
        set
        {
            int clamped = Math.Max(1, value);
            if (_maxVisibleTags == clamped) return;
            _maxVisibleTags = clamped;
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
                OpenDropDown();
            else
                CloseDropDown();
        }
    }

    public Theme.ControlSize ControlSize
    {
        get => _controlSize;
        set
        {
            if (_controlSize == value) return;
            _controlSize = value;
            InvalidateMeasure();
            InvalidateVisual();
        }
    }

    public MacTagColor TagColor
    {
        get => _tagColor;
        set
        {
            if (_tagColor == value) return;
            _tagColor = value;
            InvalidateVisual();
        }
    }

    public Func<MacSelectOption, MacTagColor>? TagColorSelector { get; set; }

    public bool ShowClearButton
    {
        get => _showClearButton;
        set
        {
            if (_showClearButton == value) return;
            _showClearButton = value;
            InvalidateMeasure();
            InvalidateVisual();
        }
    }

    public float MaxDropDownHeight
    {
        get => _maxDropDownHeight;
        set
        {
            float clamped = Math.Max(60f, value);
            if (MathHelper.Approximately(_maxDropDownHeight, clamped)) return;
            _maxDropDownHeight = clamped;
            if (_popupPanel != null)
                _popupPanel.MaxPanelHeight = clamped;
        }
    }

    /// <summary>
    /// Optional synchronous validation delegate evaluated by <see cref="Validate"/> against <see cref="SelectedValues"/>.
    /// </summary>
    public Func<IReadOnlyList<string>, MacValidationResult>? Validator { get; set; }

    /// <summary>
    /// Explicit validation outcome attached to this multi-select, or <see langword="null"/> when unset.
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
        Func<IReadOnlyList<string>, MacValidationResult>? validator = Validator;
        if (validator != null)
        {
            ValidationState = validator(_selectedValues) ?? MacValidationResult.Success;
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

    public MacMultiSelect AddItem(MacSelectOption option)
    {
        if (option == null) throw new ArgumentNullException(nameof(option));
        _items.Add(option);
        SyncPopupPanelState();
        InvalidateMeasure();
        InvalidateVisual();
        return this;
    }

    public MacMultiSelect AddItem(
        string value,
        string label,
        string? group = null,
        MacIconGlyph icon = MacIconGlyph.None,
        bool isEnabled = true) =>
        AddItem(new MacSelectOption(value, label, group, icon, isEnabled));

    public MacMultiSelect AddItems(IEnumerable<MacSelectOption> options)
    {
        if (options == null) throw new ArgumentNullException(nameof(options));
        foreach (MacSelectOption option in options)
        {
            if (option != null)
                _items.Add(option);
        }
        SyncPopupPanelState();
        InvalidateMeasure();
        InvalidateVisual();
        return this;
    }

    public void SetItems(IEnumerable<MacSelectOption>? options)
    {
        _items.Clear();
        if (options != null)
        {
            foreach (MacSelectOption option in options)
            {
                if (option != null)
                    _items.Add(option);
            }
        }
        SyncPopupPanelState();
        InvalidateMeasure();
        InvalidateVisual();
    }

    public void ClearItems()
    {
        _items.Clear();
        bool hadSelected = _selectedValues.Count > 0;
        _selectedValues.Clear();
        CloseDropDown();
        InvalidateMeasure();
        InvalidateVisual();

        if (hadSelected)
            RaiseSelectionChanged();
    }

    public bool IsValueSelected(string value)
    {
        if (value == null)
            return false;

        for (int i = 0; i < _selectedValues.Count; i++)
        {
            if (string.Equals(_selectedValues[i], value, StringComparison.Ordinal))
                return true;
        }
        return false;
    }

    /// <summary>
    /// Toggles the selection state of <paramref name="value"/> and raises <see cref="SelectionChanged"/>.
    /// Disabled options cannot be newly selected.
    /// </summary>
    public void ToggleValue(string value)
    {
        if (string.IsNullOrEmpty(value))
            return;

        int existingIndex = IndexOfSelected(value);
        if (existingIndex >= 0)
        {
            _selectedValues.RemoveAt(existingIndex);
            _hoveredCloseIndex = -1;
            _pressedCloseIndex = -1;
            SyncPopupPanelVisuals();
            InvalidateMeasure();
            InvalidateVisual();
            RaiseSelectionChanged();
            return;
        }

        MacSelectOption? opt = FindOption(value);
        if (opt != null && !opt.IsEnabled)
            return;

        _selectedValues.Add(value);
        SyncPopupPanelVisuals();
        InvalidateMeasure();
        InvalidateVisual();
        RaiseSelectionChanged();
    }

    /// <summary>
    /// Clears all selected values and raises <see cref="SelectionChanged"/> if any values were selected.
    /// </summary>
    public void ClearSelection()
    {
        if (_selectedValues.Count == 0)
            return;

        _selectedValues.Clear();
        _hoveredCloseIndex = -1;
        _pressedCloseIndex = -1;
        SyncPopupPanelVisuals();
        InvalidateMeasure();
        InvalidateVisual();
        RaiseSelectionChanged();
    }

    public void OpenDropDown()
    {
        if (!IsEnabled || _isOpen)
            return;

        _isOpen = true;
        _highlightedIndex = FindFirstEnabledIndex();

        AttachPopupToLayerIfReady();

        InvalidateVisual();
        OpenChanged?.Invoke(true);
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
            if (next != null && !ReferenceEquals(next, this))
                CloseDropDown();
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
    }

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

    /// <inheritdoc />
    protected override void OnDetachedFromVisualTree()
    {
        CloseDropDown();
        base.OnDetachedFromVisualTree();
    }

    private void SetSelectedValues(IEnumerable<string>? values)
    {
        var next = new List<string>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        if (values != null)
        {
            foreach (string v in values)
            {
                if (string.IsNullOrEmpty(v) || !seen.Add(v))
                    continue;
                MacSelectOption? opt = FindOption(v);
                if (opt != null && !opt.IsEnabled)
                    continue;
                next.Add(v);
            }
        }

        if (next.Count == _selectedValues.Count)
        {
            bool identical = true;
            for (int i = 0; i < next.Count; i++)
            {
                if (!string.Equals(next[i], _selectedValues[i], StringComparison.Ordinal))
                {
                    identical = false;
                    break;
                }
            }
            if (identical)
                return;
        }

        _selectedValues.Clear();
        _selectedValues.AddRange(next);
        SyncPopupPanelVisuals();
        InvalidateMeasure();
        InvalidateVisual();
        RaiseSelectionChanged();
    }

    private void RaiseSelectionChanged()
    {
        SelectionChanged?.Invoke(_selectedValues.ToArray());
    }

    private int IndexOfSelected(string value)
    {
        for (int i = 0; i < _selectedValues.Count; i++)
        {
            if (string.Equals(_selectedValues[i], value, StringComparison.Ordinal))
                return i;
        }
        return -1;
    }

    private MacSelectOption? FindOption(string value)
    {
        for (int i = 0; i < _items.Count; i++)
        {
            if (string.Equals(_items[i].Value, value, StringComparison.Ordinal))
                return _items[i];
        }
        return null;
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

    private void EnsurePopupPanel()
    {
        if (_popupPanel != null)
            return;

        _popupPanel = new MacSelectorDropdownPanel(MacDropdownItemMode.MultiCheckBox)
        {
            IsCheckedPredicate = IsValueSelected
        };
        _popupPanel.ItemActivated += index =>
        {
            if (index >= 0 && index < _items.Count && _items[index].IsEnabled)
            {
                ToggleValue(_items[index].Value);
                MacWindowRoot.FindFor(this)?.FocusManager.SetFocus(this);
            }
        };
    }

    private void SyncPopupPanelState()
    {
        if (_popupPanel == null)
            return;

        _popupPanel.MinPanelWidth = Math.Max(180f, Bounds.Width);
        _popupPanel.MaxPanelHeight = _maxDropDownHeight;
        _popupPanel.ItemRowHeight = EffectiveTheme.IsLiquidGlass ? 28f : 26f;
        _popupPanel.SetOptions(_items);
        _popupPanel.HighlightedOptionIndex = _highlightedIndex;
        _popupPanel.InvalidateVisual();
    }

    private void SyncPopupPanelVisuals()
    {
        _popupPanel?.InvalidateVisual();
        if (_isOpen && _popupEntry != null)
        {
            _popupEntry.Anchor = Bounds;
            _attachedRoot?.PopupLayer.RepositionAll();
        }
    }

    private int FindFirstEnabledIndex()
    {
        for (int i = 0; i < _items.Count; i++)
        {
            if (_items[i].IsEnabled)
                return i;
        }
        return -1;
    }

    private int FindLastEnabledIndex()
    {
        for (int i = _items.Count - 1; i >= 0; i--)
        {
            if (_items[i].IsEnabled)
                return i;
        }
        return -1;
    }

    private int FindNextEnabledIndex(int from, int step)
    {
        if (_items.Count == 0)
            return -1;

        int cursor = from < 0
            ? (step > 0 ? 0 : _items.Count - 1)
            : from + step;

        while (cursor >= 0 && cursor < _items.Count)
        {
            if (_items[cursor].IsEnabled)
                return cursor;
            cursor += step;
        }

        return from >= 0 && from < _items.Count && _items[from].IsEnabled ? from : -1;
    }

    private float GetTrailingReserveWidth()
    {
        bool showClear = _showClearButton && _selectedValues.Count > 0;
        return showClear ? 44f : 26f;
    }

    private MacRect GetChevronRect()
    {
        float size = 12f;
        return new MacRect(
            Bounds.Right - 8f - size,
            Bounds.Y + (Bounds.Height - size) * 0.5f,
            size,
            size);
    }

    private MacRect GetClearButtonRect()
    {
        if (!_showClearButton || _selectedValues.Count == 0)
            return MacRect.Empty;

        float size = 14f;
        return new MacRect(
            Bounds.Right - 24f - size,
            Bounds.Y + (Bounds.Height - size) * 0.5f,
            size,
            size);
    }

    private int HitTestChipClose(MacPoint point)
    {
        for (int i = 0; i < _chipCloseRects.Count; i++)
        {
            if (!_chipCloseRects[i].IsEmpty && _chipCloseRects[i].Inflate(2.5f, 2.5f).Contains(point))
                return i;
        }
        return -1;
    }

    private MacTagColor ResolveChipColor(MacSelectOption? option)
    {
        if (TagColorSelector != null && option != null)
            return TagColorSelector(option);
        return _tagColor;
    }

    public override void OnPointerMoved(MacPointerEventArgs e)
    {
        int closeIdx = HitTestChipClose(e.Position);
        MacRect clearRect = GetClearButtonRect();
        bool overClear = !clearRect.IsEmpty && clearRect.Inflate(2.5f, 2.5f).Contains(e.Position);

        if (_hoveredCloseIndex != closeIdx || _isClearHovered != overClear)
        {
            _hoveredCloseIndex = closeIdx;
            _isClearHovered = overClear;
            InvalidateVisual();
        }
    }

    public override void OnPointerExited(MacPointerEventArgs e)
    {
        if (_hoveredCloseIndex != -1 || _isClearHovered)
        {
            _hoveredCloseIndex = -1;
            _isClearHovered = false;
            InvalidateVisual();
        }
    }

    public override void OnPointerPressed(MacPointerEventArgs e)
    {
        if (e.Button != MacPointerButton.Left || !IsEnabled)
            return;

        int closeIdx = HitTestChipClose(e.Position);
        if (closeIdx >= 0 && closeIdx < _chipValues.Count)
        {
            _pressedCloseIndex = closeIdx;
            _isClearPressed = false;
            _pressedBody = false;
            e.Handled = true;
            InvalidateVisual();
            return;
        }

        MacRect clearRect = GetClearButtonRect();
        if (!clearRect.IsEmpty && clearRect.Inflate(2.5f, 2.5f).Contains(e.Position))
        {
            _isClearPressed = true;
            _pressedCloseIndex = -1;
            _pressedBody = false;
            e.Handled = true;
            InvalidateVisual();
            return;
        }

        _pressedBody = true;
        _pressedCloseIndex = -1;
        _isClearPressed = false;
        e.Handled = true;
        InvalidateVisual();
    }

    public override void OnPointerReleased(MacPointerEventArgs e)
    {
        if (_pressedCloseIndex >= 0)
        {
            int idx = _pressedCloseIndex;
            _pressedCloseIndex = -1;
            e.Handled = true;
            InvalidateVisual();

            if (IsEnabled && idx < _chipCloseRects.Count && idx < _chipValues.Count &&
                _chipCloseRects[idx].Inflate(3f, 3f).Contains(e.Position))
            {
                ToggleValue(_chipValues[idx]);
            }
            return;
        }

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
                CloseDropDown();
            else
                OpenDropDown();
        }
    }

    /// <inheritdoc />
    public override void OnPointerCaptureLost()
    {
        base.OnPointerCaptureLost();
        bool changed = _pressedCloseIndex != -1 || _isClearPressed || _pressedBody;
        _pressedCloseIndex = -1;
        _isClearPressed = false;
        _pressedBody = false;
        if (changed)
            InvalidateVisual();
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
                    OpenDropDown();
                    e.Handled = true;
                    break;

                case MacKey.Backspace:
                    if (_selectedValues.Count > 0)
                    {
                        ToggleValue(_selectedValues[_selectedValues.Count - 1]);
                        e.Handled = true;
                    }
                    break;
            }
            return;
        }

        switch (e.Key)
        {
            case MacKey.Down:
                _highlightedIndex = FindNextEnabledIndex(_highlightedIndex, +1);
                if (_popupPanel != null)
                    _popupPanel.HighlightedOptionIndex = _highlightedIndex;
                InvalidateVisual();
                e.Handled = true;
                break;

            case MacKey.Up:
                _highlightedIndex = FindNextEnabledIndex(_highlightedIndex, -1);
                if (_popupPanel != null)
                    _popupPanel.HighlightedOptionIndex = _highlightedIndex;
                InvalidateVisual();
                e.Handled = true;
                break;

            case MacKey.Home:
                _highlightedIndex = FindFirstEnabledIndex();
                if (_popupPanel != null)
                    _popupPanel.HighlightedOptionIndex = _highlightedIndex;
                InvalidateVisual();
                e.Handled = true;
                break;

            case MacKey.End:
                _highlightedIndex = FindLastEnabledIndex();
                if (_popupPanel != null)
                    _popupPanel.HighlightedOptionIndex = _highlightedIndex;
                InvalidateVisual();
                e.Handled = true;
                break;

            case MacKey.Space:
            case MacKey.Enter:
                if (_highlightedIndex >= 0 && _highlightedIndex < _items.Count && _items[_highlightedIndex].IsEnabled)
                    ToggleValue(_items[_highlightedIndex].Value);
                e.Handled = true;
                break;

            case MacKey.Escape:
                CloseDropDown();
                e.Handled = true;
                break;
        }
    }

    protected override MacSize MeasureOverride(MacSize availableSize)
    {
        MacTheme theme = EffectiveTheme;
        float minH = Math.Max(30f, MacSelectorChrome.GetSelectorHeight(_controlSize) + 2f);
        float w = float.IsInfinity(availableSize.Width) ? 260f : availableSize.Width;

        if (_selectedValues.Count == 0)
            return new MacSize(Math.Max(140f, w), minH);

        float contentW = Math.Max(60f, w - FieldPadX * 2f - GetTrailingReserveWidth());
        float totalH = CalculateChipsHeight(contentW, theme);
        return new MacSize(Math.Max(140f, w), Math.Max(minH, totalH + FieldPadY * 2f));
    }

    private float CalculateChipsHeight(float contentW, MacTheme theme)
    {
        int visibleCount = Math.Min(_selectedValues.Count, _maxVisibleTags);
        int overflow = _selectedValues.Count - visibleCount;

        float x = 0f;
        float y = 0f;

        for (int i = 0; i < visibleCount; i++)
        {
            string val = _selectedValues[i];
            MacSelectOption? opt = FindOption(val);
            string label = opt?.Label ?? val;
            MacIconGlyph icon = opt?.Icon ?? MacIconGlyph.None;

            float chipW = Math.Min(contentW, MacSelectorChrome.MeasureTagChipWidth(label, icon, isClosable: true, theme));
            if (x > 0f && x + chipW > contentW)
            {
                x = 0f;
                y += ChipHeight + ChipGapY;
            }
            x += chipW + ChipGapX;
        }

        if (overflow > 0)
        {
            string overflowLabel = $"+{overflow}";
            float ovW = Math.Min(contentW, MacSelectorChrome.MeasureTagChipWidth(overflowLabel, MacIconGlyph.None, isClosable: false, theme));
            if (x > 0f && x + ovW > contentW)
            {
                y += ChipHeight + ChipGapY;
            }
        }

        return y + ChipHeight;
    }

    protected override void ArrangeOverride(MacRect bounds)
    {
        base.ArrangeOverride(bounds);
        UpdateChipHitRects(bounds);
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
                    _popupPanel.MinPanelWidth = Math.Max(180f, bounds.Width);
                _attachedRoot?.PopupLayer.RepositionAll();
            }
        }
    }

    private void UpdateChipHitRects(MacRect bounds)
    {
        _chipCloseRects.Clear();
        _chipValues.Clear();

        if (bounds.IsEmpty || _selectedValues.Count == 0)
            return;

        MacTheme theme = EffectiveTheme;
        float trailingW = GetTrailingReserveWidth();
        MacRect contentRect = new(
            bounds.X + FieldPadX,
            bounds.Y + FieldPadY,
            Math.Max(0f, bounds.Width - FieldPadX * 2f - trailingW),
            Math.Max(0f, bounds.Height - FieldPadY * 2f));

        if (contentRect.IsEmpty)
            return;

        int visibleCount = Math.Min(_selectedValues.Count, _maxVisibleTags);
        float chipsTotalH = CalculateChipsHeight(contentRect.Width, theme);
        float x = contentRect.X;
        float y = contentRect.Y + Math.Max(0f, (contentRect.Height - chipsTotalH) * 0.5f);

        const float closeSize = 13f;
        for (int i = 0; i < visibleCount; i++)
        {
            string val = _selectedValues[i];
            MacSelectOption? opt = FindOption(val);
            string label = opt?.Label ?? val;
            MacIconGlyph icon = opt?.Icon ?? MacIconGlyph.None;

            float chipW = Math.Min(contentRect.Width, MacSelectorChrome.MeasureTagChipWidth(label, icon, isClosable: true, theme));
            if (x > contentRect.X && x + chipW > contentRect.Right)
            {
                x = contentRect.X;
                y += ChipHeight + ChipGapY;
            }

            MacRect chipRect = new(x, y, chipW, ChipHeight);
            MacRect closeRect = new(
                chipRect.Right - 4.5f - closeSize,
                chipRect.Y + (chipRect.Height - closeSize) * 0.5f,
                closeSize,
                closeSize);

            _chipCloseRects.Add(closeRect);
            _chipValues.Add(val);
            x += chipW + ChipGapX;
        }
    }

    protected override void OnRender(IMacCanvas canvas)
    {
        if (Bounds.IsEmpty)
            return;

        MacTheme theme = EffectiveTheme;
        float radius = ControlSizeMetrics.GetCornerRadius(_controlSize, theme.IsLiquidGlass);
        bool focusedOrOpen = IsFocused || _isOpen;
        bool hasValidationAccent = TryGetValidationAccentColor(theme, out MacColor validationColor);

        if (hasValidationAccent && focusedOrOpen && IsEnabled && ShowFocusRing)
        {
            MacButtonChrome.DrawFocusRing(
                canvas,
                Bounds,
                radius,
                ApplyElementOpacity(validationColor.WithOpacity(theme.IsDark ? 0.42 : 0.32)),
                squircle: true);
        }

        MacSelectorChrome.DrawInputWell(
            canvas,
            Bounds,
            radius,
            theme,
            focusedOrOpen && !hasValidationAccent,
            IsEnabled,
            ApplyElementOpacity,
            IsHovered);

        if (hasValidationAccent)
        {
            canvas.DrawRoundRect(
                Bounds,
                new MacCornerRadius(radius),
                fill: null,
                stroke: ApplyElementOpacity(validationColor.WithOpacity(focusedOrOpen ? 0.95 : 0.85)),
                strokeWidth: focusedOrOpen ? 1.25f : 1.15f,
                squircle: true);
        }

        _chipCloseRects.Clear();
        _chipValues.Clear();

        float trailingW = GetTrailingReserveWidth();
        MacRect contentRect = new(
            Bounds.X + FieldPadX,
            Bounds.Y + FieldPadY,
            Math.Max(0f, Bounds.Width - FieldPadX * 2f - trailingW),
            Math.Max(0f, Bounds.Height - FieldPadY * 2f));

        if (_selectedValues.Count == 0)
        {
            if (!string.IsNullOrEmpty(_placeholder) && !contentRect.IsEmpty)
            {
                float fontSize = ControlSizeMetrics.GetFontSize(_controlSize);
                MacTextStyle phStyle = theme.Typography.GetStyle(
                    MacTypographyRole.Body,
                    ApplyElementOpacity(theme.TertiaryLabelColor),
                    MacTextAlignment.Start) with
                {
                    FontSize = fontSize,
                    VerticalAlignment = MacVerticalAlignment.Center,
                    Trimming = MacTextTrimming.CharacterEllipsis
                };
                canvas.DrawText(_placeholder, new MacRect(contentRect.X + 3f, Bounds.Y, Math.Max(0f, contentRect.Width - 3f), Bounds.Height), phStyle);
            }
        }
        else if (!contentRect.IsEmpty)
        {
            canvas.Save();
            canvas.ClipRect(contentRect.Inflate(1f, 1f));

            int visibleCount = Math.Min(_selectedValues.Count, _maxVisibleTags);
            int overflow = _selectedValues.Count - visibleCount;

            float chipsTotalH = CalculateChipsHeight(contentRect.Width, theme);
            float startY = contentRect.Y + Math.Max(0f, (contentRect.Height - chipsTotalH) * 0.5f);
            float x = contentRect.X;
            float y = startY;

            for (int i = 0; i < visibleCount; i++)
            {
                string val = _selectedValues[i];
                MacSelectOption? opt = FindOption(val);
                string label = opt?.Label ?? val;
                MacIconGlyph icon = opt?.Icon ?? MacIconGlyph.None;

                float chipW = Math.Min(contentRect.Width, MacSelectorChrome.MeasureTagChipWidth(label, icon, isClosable: true, theme));
                if (x > contentRect.X && x + chipW > contentRect.Right)
                {
                    x = contentRect.X;
                    y += ChipHeight + ChipGapY;
                }

                MacRect chipRect = new(x, y, chipW, ChipHeight);
                MacSelectorChrome.DrawTagChip(
                    canvas,
                    chipRect,
                    label,
                    icon,
                    ResolveChipColor(opt),
                    theme,
                    isClosable: true,
                    isCloseHovered: _hoveredCloseIndex == i,
                    isClosePressed: _pressedCloseIndex == i,
                    applyOpacity: ApplyElementOpacity,
                    out MacRect closeRect);

                _chipCloseRects.Add(closeRect);
                _chipValues.Add(val);

                x += chipW + ChipGapX;
            }

            if (overflow > 0)
            {
                string overflowText = $"+{overflow}";
                float ovW = Math.Min(contentRect.Width, MacSelectorChrome.MeasureTagChipWidth(overflowText, MacIconGlyph.None, isClosable: false, theme));
                if (x > contentRect.X && x + ovW > contentRect.Right)
                {
                    x = contentRect.X;
                    y += ChipHeight + ChipGapY;
                }

                MacRect ovRect = new(x, y, ovW, ChipHeight);
                MacSelectorChrome.DrawTagChip(
                    canvas,
                    ovRect,
                    overflowText,
                    MacIconGlyph.None,
                    MacTagColor.Neutral,
                    theme,
                    isClosable: false,
                    isCloseHovered: false,
                    isClosePressed: false,
                    applyOpacity: ApplyElementOpacity,
                    out _);
            }

            canvas.Restore();
        }

        // Trailing clear-all pill
        MacRect clearRect = GetClearButtonRect();
        if (!clearRect.IsEmpty)
        {
            MacSelectorChrome.DrawClearPill(
                canvas,
                clearRect,
                theme,
                _isClearHovered || _isClearPressed,
                ApplyElementOpacity);
        }

        // Trailing dropdown chevron
        MacRect chevRect = GetChevronRect();
        MacColor chevColor = _isOpen
            ? ApplyElementOpacity(theme.AccentColor)
            : ApplyElementOpacity(theme.SecondaryLabelColor);

        MacButtonChrome.DrawChevron(
            canvas,
            chevRect,
            _isOpen ? MacChevronDirection.Up : MacChevronDirection.Down,
            chevColor,
            1.55f);
    }

    /// <inheritdoc />
    public override MacAccessibilityRole GetAccessibilityRole() => MacAccessibilityRole.ComboBox;

    /// <inheritdoc />
    public override string GetAccessibilityName()
    {
        if (!string.IsNullOrWhiteSpace(AccessibilityName))
            return AccessibilityName!;
        if (!string.IsNullOrWhiteSpace(_placeholder))
            return _placeholder;
        if (!string.IsNullOrWhiteSpace(Name))
            return Name!;
        return "Multi-Select";
    }

    /// <inheritdoc />
    public override string? GetAccessibilityValue()
    {
        if (_selectedValues.Count == 0)
            return null;

        var labels = new string[_selectedValues.Count];
        for (int i = 0; i < _selectedValues.Count; i++)
        {
            string val = _selectedValues[i];
            MacSelectOption? opt = FindOption(val);
            labels[i] = opt != null && !string.IsNullOrEmpty(opt.Label) ? opt.Label : val;
        }

        return string.Join(", ", labels);
    }

    /// <inheritdoc />
    public override bool? GetAccessibilityExpandedState() => _isOpen;
}
