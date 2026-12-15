using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Binding;
using MacUI.Sharp.Compatibility;
using MacUI.Sharp.Core;
using MacUI.Sharp.Overlay;
using MacUI.Sharp.Primitives;
using MacUI.Sharp.Theme;

namespace MacUI.Sharp.Controls;

/// <summary>
/// Option item model used across MacUI.Sharp selectors, combo boxes, multi-selects, and transfer lists.
/// </summary>
public sealed record MacSelectOption(
    string Value,
    string Label,
    string? Group = null,
    MacIconGlyph Icon = MacIconGlyph.None,
    bool IsEnabled = true);

/// <summary>
/// Trailing indicator visual styling for <see cref="MacPopUpButton"/> and <see cref="MacComboBox"/>.
/// </summary>
public enum MacPopUpIndicatorStyle
{
    /// <summary>
    /// Iconic Apple macOS NSPopUpButton accent blue rounded up/down double-chevron capsule.
    /// </summary>
    DoubleChevronCapsule = 0,

    /// <summary>
    /// Classic macOS dropdown combo-box single downward chevron capsule.
    /// </summary>
    SingleChevronCapsule = 1,

    /// <summary>
    /// Minimal borderless trailing downward chevron.
    /// </summary>
    MinimalChevron = 2
}

/// <summary>
/// Authentic Apple macOS pop-up button (<c>NSPopUpButton</c> / <c>macos_ui</c> <c>MacosPopupButton</c>)
/// featuring Sequoia &amp; Liquid Glass chrome, the iconic Apple accent double-chevron capsule on the right,
/// frosted <see cref="MacPopupLayer"/> dropdown menu with checkmarks and optional group headers,
/// and complete keyboard navigation.
/// </summary>
public class MacPopUpButton : MacElement, IMacValidatable
{
    private readonly List<MacSelectOption> _items = new();
    private int _selectedIndex = -1;
    private int _highlightedIndex = -1;
    private string _placeholder = "Select...";
    private bool _isOpen;
    private Theme.ControlSize _controlSize = Theme.ControlSize.Regular;
    private MacPopUpIndicatorStyle _indicatorStyle = MacPopUpIndicatorStyle.DoubleChevronCapsule;
    private float _maxDropDownHeight = 260f;
    private bool _pressedInside;
    private MacValidationResult? _validation;

    private MacSelectorDropdownPanel? _popupPanel;
    private MacPopupEntry? _popupEntry;
    private MacWindowRoot? _attachedRoot;
    private Action<MacElement?, MacElement?>? _focusChangedHandler;

    public event Action<MacSelectOption?>? SelectionChanged;
    public event Action<bool>? OpenChanged;

    /// <summary>
    /// Raised whenever <see cref="ValidationState"/> changes.
    /// </summary>
    public event Action<MacValidationResult>? ValidationStateChanged;

    public MacPopUpButton(string placeholder = "Select...", Theme.ControlSize controlSize = Theme.ControlSize.Regular)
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

    public int SelectedIndex
    {
        get => _selectedIndex;
        set
        {
            int next = _items.Count == 0 ? -1 : MathHelper.Clamp(value, -1, _items.Count - 1);
            if (next >= 0 && !_items[next].IsEnabled)
                return;

            if (_selectedIndex == next)
                return;

            _selectedIndex = next;
            if (_popupPanel != null)
                _popupPanel.SelectedOptionIndex = _selectedIndex;

            InvalidateVisual();
            SelectionChanged?.Invoke(SelectedOption);
        }
    }

    public string? SelectedValue
    {
        get => SelectedOption?.Value;
        set
        {
            if (value == null)
            {
                SelectedIndex = -1;
                return;
            }

            for (int i = 0; i < _items.Count; i++)
            {
                if (string.Equals(_items[i].Value, value, StringComparison.Ordinal))
                {
                    if (_items[i].IsEnabled)
                        SelectedIndex = i;
                    return;
                }
            }

            SelectedIndex = -1;
        }
    }

    public MacSelectOption? SelectedOption =>
        _selectedIndex >= 0 && _selectedIndex < _items.Count ? _items[_selectedIndex] : null;

    public string Placeholder
    {
        get => _placeholder;
        set
        {
            string next = value ?? string.Empty;
            if (string.Equals(_placeholder, next, StringComparison.Ordinal)) return;
            _placeholder = next;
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

    public MacPopUpIndicatorStyle IndicatorStyle
    {
        get => _indicatorStyle;
        set
        {
            if (_indicatorStyle == value) return;
            _indicatorStyle = value;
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
    /// Optional synchronous validation delegate evaluated by <see cref="Validate"/> against <see cref="SelectedOption"/>.
    /// </summary>
    public Func<MacSelectOption?, MacValidationResult>? Validator { get; set; }

    /// <summary>
    /// Explicit validation outcome attached to this pop-up button, or <see langword="null"/> when unset.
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
        Func<MacSelectOption?, MacValidationResult>? validator = Validator;
        if (validator != null)
        {
            ValidationState = validator(SelectedOption) ?? MacValidationResult.Success;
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

    public MacPopUpButton AddItem(MacSelectOption option)
    {
        if (option == null) throw new ArgumentNullException(nameof(option));
        _items.Add(option);
        SyncPopupItems();
        InvalidateMeasure();
        InvalidateVisual();
        return this;
    }

    public MacPopUpButton AddItem(
        string value,
        string label,
        string? group = null,
        MacIconGlyph icon = MacIconGlyph.None,
        bool isEnabled = true) =>
        AddItem(new MacSelectOption(value, label, group, icon, isEnabled));

    public MacPopUpButton AddItems(IEnumerable<MacSelectOption> options)
    {
        if (options == null) throw new ArgumentNullException(nameof(options));
        foreach (MacSelectOption option in options)
        {
            if (option != null)
                _items.Add(option);
        }
        SyncPopupItems();
        InvalidateMeasure();
        InvalidateVisual();
        return this;
    }

    public void SetItems(IEnumerable<MacSelectOption>? options)
    {
        string? prevValue = SelectedValue;
        _items.Clear();
        if (options != null)
        {
            foreach (MacSelectOption option in options)
            {
                if (option != null)
                    _items.Add(option);
            }
        }

        int restoredIndex = -1;
        if (prevValue != null)
        {
            for (int i = 0; i < _items.Count; i++)
            {
                if (string.Equals(_items[i].Value, prevValue, StringComparison.Ordinal) && _items[i].IsEnabled)
                {
                    restoredIndex = i;
                    break;
                }
            }
        }

        bool changed = restoredIndex != _selectedIndex;
        _selectedIndex = restoredIndex;
        if (_highlightedIndex >= _items.Count)
            _highlightedIndex = -1;

        SyncPopupItems();
        InvalidateMeasure();
        InvalidateVisual();

        if (changed)
            SelectionChanged?.Invoke(SelectedOption);
    }

    public void ClearItems()
    {
        bool hadSelection = _selectedIndex >= 0;
        _items.Clear();
        _selectedIndex = -1;
        _highlightedIndex = -1;
        CloseDropDown();
        InvalidateMeasure();
        InvalidateVisual();

        if (hadSelection)
            SelectionChanged?.Invoke(null);
    }

    /// <summary>
    /// Selects the option at <paramref name="index"/> (or clears selection when <c>-1</c>) and closes the dropdown.
    /// Disabled options are ignored.
    /// </summary>
    public void Select(int index)
    {
        if (index == -1)
        {
            SelectedIndex = -1;
            CloseDropDown();
            return;
        }

        if (index < 0 || index >= _items.Count || !_items[index].IsEnabled)
            return;

        SelectedIndex = index;
        CloseDropDown();
    }

    /// <summary>
    /// Opens the frosted macOS dropdown menu anchored to this button.
    /// </summary>
    public void OpenDropDown()
    {
        if (!IsEnabled || _isOpen)
            return;

        _isOpen = true;
        _highlightedIndex = _selectedIndex >= 0 && _selectedIndex < _items.Count && _items[_selectedIndex].IsEnabled
            ? _selectedIndex
            : FindFirstEnabledIndex();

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

    /// <summary>
    /// Closes the dropdown menu if open.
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

    /// <inheritdoc />
    protected override void OnDetachedFromVisualTree()
    {
        CloseDropDown();
        base.OnDetachedFromVisualTree();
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

        _popupPanel = new MacSelectorDropdownPanel(MacDropdownItemMode.SingleCheckmark);
        _popupPanel.ItemActivated += index =>
        {
            Select(index);
            MacWindowRoot.FindFor(this)?.FocusManager.SetFocus(this);
        };
    }

    private void SyncPopupItems()
    {
        if (_popupPanel == null)
            return;

        _popupPanel.SetOptions(_items);
        _popupPanel.SelectedOptionIndex = _selectedIndex;
        _popupPanel.HighlightedOptionIndex = _highlightedIndex;
    }

    private void SyncPopupPanelState()
    {
        if (_popupPanel == null)
            return;

        _popupPanel.MinPanelWidth = Math.Max(140f, Bounds.Width);
        _popupPanel.MaxPanelHeight = _maxDropDownHeight;
        _popupPanel.ItemRowHeight = EffectiveTheme.IsLiquidGlass ? 28f : 26f;
        _popupPanel.SetOptions(_items);
        _popupPanel.SelectedOptionIndex = _selectedIndex;
        _popupPanel.HighlightedOptionIndex = _highlightedIndex;
        _popupPanel.EnsureHighlightedVisible();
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

    public override void OnPointerPressed(MacPointerEventArgs e)
    {
        if (e.Button != MacPointerButton.Left || !IsEnabled)
            return;

        _pressedInside = true;
        e.Handled = true;
        InvalidateVisual();
    }

    public override void OnPointerReleased(MacPointerEventArgs e)
    {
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

    /// <inheritdoc />
    public override void OnPointerCaptureLost()
    {
        base.OnPointerCaptureLost();
        if (_pressedInside)
        {
            _pressedInside = false;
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
                case MacKey.Up:
                    OpenDropDown();
                    e.Handled = true;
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

            case MacKey.Enter:
            case MacKey.Space:
                if (_highlightedIndex >= 0 && _highlightedIndex < _items.Count && _items[_highlightedIndex].IsEnabled)
                    Select(_highlightedIndex);
                else
                    CloseDropDown();
                e.Handled = true;
                break;

            case MacKey.Escape:
                CloseDropDown();
                e.Handled = true;
                break;
        }
    }

    public override void OnTextInput(MacTextInputEventArgs e)
    {
        if (!IsEnabled || string.IsNullOrWhiteSpace(e.Text) || _items.Count == 0)
            return;

        string query = e.Text.Trim();
        int start = _isOpen
            ? (_highlightedIndex >= 0 ? (_highlightedIndex + 1) % _items.Count : 0)
            : (_selectedIndex >= 0 ? (_selectedIndex + 1) % _items.Count : 0);

        for (int offset = 0; offset < _items.Count; offset++)
        {
            int idx = (start + offset) % _items.Count;
            if (_items[idx].IsEnabled && MacSelectorChrome.StartsWithIgnoreCase(_items[idx].Label, query))
            {
                if (_isOpen)
                {
                    _highlightedIndex = idx;
                    if (_popupPanel != null)
                        _popupPanel.HighlightedOptionIndex = idx;
                    InvalidateVisual();
                }
                else
                {
                    SelectedIndex = idx;
                }
                e.Handled = true;
                return;
            }
        }
    }

    protected override MacSize MeasureOverride(MacSize availableSize)
    {
        MacTheme theme = EffectiveTheme;
        float height = MacSelectorChrome.GetSelectorHeight(_controlSize);
        float fontSize = ControlSizeMetrics.GetFontSize(_controlSize);
        float iconSize = ControlSizeMetrics.GetIconSize(_controlSize);
        MacTextStyle textStyle = theme.Typography.Body with
        {
            FontSize = fontSize,
            Weight = MacFontWeight.Medium
        };

        string display = SelectedOption?.Label ?? _placeholder;
        float labelW = MacTextMetrics.MeasureSingleLineWidth(display, textStyle);
        for (int i = 0; i < _items.Count; i++)
        {
            float w = MacTextMetrics.MeasureSingleLineWidth(_items[i].Label, textStyle);
            if (w > labelW) labelW = w;
        }

        bool anyIcon = SelectedOption != null && SelectedOption.Icon != MacIconGlyph.None;
        float indicatorReserve = GetCapsuleWidth(height) + 12f;
        float desiredW = 11f + (anyIcon ? iconSize + 6f : 0f) + labelW + indicatorReserve;

        float finalW = float.IsInfinity(availableSize.Width)
            ? Math.Max(140f, desiredW)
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
                    _popupPanel.MinPanelWidth = Math.Max(140f, bounds.Width);
                _attachedRoot?.PopupLayer.RepositionAll();
            }
        }
    }

    private float GetCapsuleWidth(float height) =>
        _indicatorStyle == MacPopUpIndicatorStyle.MinimalChevron
            ? 14f
            : Math.Max(16f, height - 8f);

    protected override void OnRender(IMacCanvas canvas)
    {
        if (Bounds.IsEmpty)
            return;

        MacTheme theme = EffectiveTheme;
        bool pressed = IsPressed || _pressedInside || _isOpen;
        float radius = MacButtonChrome.GetButtonCornerRadius(Bounds, _controlSize, theme.IsLiquidGlass);
        MacCornerRadius corner = new(radius);
        bool hasValidationAccent = TryGetValidationAccentColor(theme, out MacColor validationColor);

        // Focus ring halo
        if ((IsFocused || (hasValidationAccent && _isOpen)) && IsEnabled && ShowFocusRing)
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

        // Authentic Sequoia / Liquid Glass button surface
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

        if (hasValidationAccent)
        {
            canvas.DrawRoundRect(
                Bounds,
                corner,
                fill: null,
                stroke: ApplyElementOpacity(validationColor.WithOpacity(IsFocused || _isOpen ? 0.95 : 0.85)),
                strokeWidth: IsFocused || _isOpen ? 1.25f : 1.15f,
                squircle: true);
        }

        // Trailing Apple indicator capsule / chevron
        float capsuleInset = _controlSize == Theme.ControlSize.Mini ? 2f : 3f;
        float capsuleH = Math.Max(12f, Bounds.Height - capsuleInset * 2f);
        float capsuleW = GetCapsuleWidth(Bounds.Height);
        MacRect capsuleRect = new(
            Bounds.Right - capsuleInset - capsuleW,
            Bounds.Y + (Bounds.Height - capsuleH) * 0.5f,
            capsuleW,
            capsuleH);

        if (_indicatorStyle == MacPopUpIndicatorStyle.MinimalChevron)
        {
            MacColor chevColor = _isOpen
                ? ApplyElementOpacity(theme.AccentColor)
                : ApplyElementOpacity(theme.SecondaryLabelColor);
            MacButtonChrome.DrawChevron(
                canvas,
                capsuleRect,
                _isOpen ? MacChevronDirection.Up : MacChevronDirection.Down,
                chevColor,
                _controlSize == Theme.ControlSize.Mini ? 1.35f : 1.55f);
        }
        else
        {
            float capRadius = Math.Max(3.5f, Math.Min(capsuleH * 0.5f, radius - 1.5f));
            MacCornerRadius capCorner = new(capRadius);

            // Iconic Apple macOS blue/accent rounded indicator capsule
            MacColor fgIcon = MacButtonChrome.DrawIlluminatedAccentSurface(
                canvas,
                capsuleRect,
                capCorner,
                theme,
                isHovered: IsHovered,
                isPressed: pressed,
                applyOpacity: ApplyElementOpacity,
                squircle: true,
                drawOuterShadow: false);

            float strokeW = _controlSize == Theme.ControlSize.Mini ? 1.25f : 1.45f;
            if (_indicatorStyle == MacPopUpIndicatorStyle.DoubleChevronCapsule)
            {
                MacSelectorChrome.DrawDoubleChevron(canvas, capsuleRect, ApplyElementOpacity(fgIcon), strokeW);
            }
            else
            {
                MacButtonChrome.DrawChevron(
                    canvas,
                    capsuleRect.Deflate(1f),
                    _isOpen ? MacChevronDirection.Up : MacChevronDirection.Down,
                    ApplyElementOpacity(fgIcon),
                    strokeW);
            }
        }

        // Leading icon + selected option label (or placeholder)
        float fontSize = ControlSizeMetrics.GetFontSize(_controlSize);
        float iconSize = ControlSizeMetrics.GetIconSize(_controlSize);
        MacSelectOption? selected = SelectedOption;
        bool hasSelection = selected != null;

        float leftPad = _controlSize == Theme.ControlSize.Mini ? 7f : 10f;
        float textLeft = Bounds.X + leftPad;
        float textRight = Math.Max(textLeft, capsuleRect.Left - 7f);

        if (hasSelection && selected!.Icon != MacIconGlyph.None && textRight - textLeft > iconSize + 4f)
        {
            MacRect iconRect = new(textLeft, Bounds.Y + (Bounds.Height - iconSize) * 0.5f, iconSize, iconSize);
            MacGlyphPaths.DrawGlyph(canvas, selected.Icon, iconRect, ApplyElementOpacity(theme.LabelColor), 1.55f);
            textLeft = iconRect.Right + 6f;
        }

        string text = hasSelection ? selected!.Label : _placeholder;
        if (!string.IsNullOrEmpty(text) && textRight > textLeft)
        {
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
        return "Pop-Up Button";
    }

    /// <inheritdoc />
    public override string? GetAccessibilityValue() => SelectedOption?.Label;

    /// <inheritdoc />
    public override bool? GetAccessibilityExpandedState() => _isOpen;
}

/// <summary>
/// Clean ergonomic macOS combo-box selector extending <see cref="MacPopUpButton"/> with
/// classic macOS single downward chevron dropdown capsule styling by default.
/// </summary>
public class MacComboBox : MacPopUpButton
{
    public MacComboBox(
        string placeholder = "Select...",
        Theme.ControlSize controlSize = Theme.ControlSize.Regular,
        MacPopUpIndicatorStyle indicatorStyle = MacPopUpIndicatorStyle.SingleChevronCapsule)
        : base(placeholder, controlSize)
    {
        IndicatorStyle = indicatorStyle;
    }
}
