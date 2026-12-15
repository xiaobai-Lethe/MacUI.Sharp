using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Compatibility;
using MacUI.Sharp.Core;
using MacUI.Sharp.Primitives;
using MacUI.Sharp.Theme;

namespace MacUI.Sharp.Controls;

/// <summary>
/// Immutable option descriptor for <see cref="MacToggleButtonGroup"/>.
/// </summary>
public sealed record MacToggleButtonOption(string Id, string Label, MacIconGlyph Icon = MacIconGlyph.None);

/// <summary>
/// Connected Apple macOS toggle button pill group (inspired by Devolutions <c>ToggleButtonGroup</c>
/// and macOS inspector button strips) supporting single or multiple active selections,
/// seamless outer Squircle/Liquid Glass framing, hairline inter-button seams, and keyboard navigation.
/// </summary>
public class MacToggleButtonGroup : MacElement
{
    private readonly List<MacToggleButtonOption> _items = new();
    private readonly HashSet<string> _selectedSet = new(StringComparer.Ordinal);
    private bool _allowMultipleSelection;
    private bool _allowEmptySelection;
    private Theme.ControlSize _controlSize = Theme.ControlSize.Regular;
    private int _hoveredIndex = -1;
    private int _pressedIndex = -1;
    private int _focusedIndex = -1;

    public event Action<IReadOnlyList<string>>? SelectionChanged;

    public MacToggleButtonGroup(
        bool allowMultipleSelection = false,
        Theme.ControlSize controlSize = Theme.ControlSize.Regular)
    {
        _allowMultipleSelection = allowMultipleSelection;
        _controlSize = controlSize;
        IsFocusable = true;
        Cursor = MacCursorType.Hand;
    }

    public IReadOnlyList<MacToggleButtonOption> Items => _items;

    public bool AllowMultipleSelection
    {
        get => _allowMultipleSelection;
        set
        {
            if (_allowMultipleSelection == value) return;
            _allowMultipleSelection = value;

            if (!_allowMultipleSelection && _selectedSet.Count > 1)
            {
                List<string> ordered = GetOrderedSelectedIds();
                string? first = ordered.Count > 0 ? ordered[0] : null;
                _selectedSet.Clear();
                if (first != null)
                    _selectedSet.Add(first);
                InvalidateVisual();
                RaiseSelectionChanged();
            }
        }
    }

    /// <summary>
    /// When <see cref="AllowMultipleSelection"/> is <see langword="false"/>, controls whether clicking the
    /// already selected option deselects it (leaving zero selected options).
    /// </summary>
    public bool AllowEmptySelection
    {
        get => _allowEmptySelection;
        set => _allowEmptySelection = value;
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

    public IReadOnlyList<string> SelectedIds
    {
        get => GetOrderedSelectedIds();
        set
        {
            var next = new HashSet<string>(StringComparer.Ordinal);
            if (value != null)
            {
                for (int i = 0; i < value.Count; i++)
                {
                    string candidate = value[i];
                    if (ContainsOptionId(candidate))
                    {
                        next.Add(candidate);
                        if (!_allowMultipleSelection)
                            break;
                    }
                }
            }

            if (SetEquals(_selectedSet, next))
                return;

            _selectedSet.Clear();
            foreach (string id in next)
                _selectedSet.Add(id);

            SyncFocusedIndex();
            InvalidateVisual();
            RaiseSelectionChanged();
        }
    }

    public string? SelectedId
    {
        get
        {
            for (int i = 0; i < _items.Count; i++)
            {
                if (_selectedSet.Contains(_items[i].Id))
                    return _items[i].Id;
            }

            return null;
        }
        set
        {
            if (string.IsNullOrEmpty(value))
            {
                if (_selectedSet.Count == 0)
                    return;

                _selectedSet.Clear();
                InvalidateVisual();
                RaiseSelectionChanged();
                return;
            }

            if (!ContainsOptionId(value!))
                return;

            if (_selectedSet.Count == 1 && _selectedSet.Contains(value!))
                return;

            _selectedSet.Clear();
            _selectedSet.Add(value!);
            SyncFocusedIndex();
            InvalidateVisual();
            RaiseSelectionChanged();
        }
    }

    /// <summary>
    /// Adds a toggle option to this connected pill group and returns this instance for fluent chaining.
    /// </summary>
    public MacToggleButtonGroup AddOption(string id, string label, MacIconGlyph icon = MacIconGlyph.None)
    {
        if (string.IsNullOrWhiteSpace(id))
            throw new ArgumentException("Option id cannot be null or whitespace.", nameof(id));

        var option = new MacToggleButtonOption(id, label ?? string.Empty, icon);
        int existingIndex = FindIndexById(id);
        if (existingIndex >= 0)
        {
            _items[existingIndex] = option;
        }
        else
        {
            _items.Add(option);
        }

        if (_focusedIndex < 0 && _items.Count > 0)
            _focusedIndex = 0;

        InvalidateMeasure();
        InvalidateVisual();
        return this;
    }

    /// <summary>
    /// Removes all options and clears active selection.
    /// </summary>
    public void ClearOptions()
    {
        bool hadSelection = _selectedSet.Count > 0;
        _items.Clear();
        _selectedSet.Clear();
        _hoveredIndex = -1;
        _pressedIndex = -1;
        _focusedIndex = -1;
        InvalidateMeasure();
        InvalidateVisual();
        if (hadSelection)
            RaiseSelectionChanged();
    }

    public bool IsSelected(string id) => !string.IsNullOrEmpty(id) && _selectedSet.Contains(id);

    /// <summary>
    /// Selects the option matching <paramref name="id"/>.
    /// </summary>
    public void Select(string id)
    {
        if (!ContainsOptionId(id))
            return;

        if (_allowMultipleSelection)
        {
            if (!_selectedSet.Add(id))
                return;
        }
        else
        {
            if (_selectedSet.Count == 1 && _selectedSet.Contains(id))
                return;

            _selectedSet.Clear();
            _selectedSet.Add(id);
        }

        SyncFocusedIndex();
        InvalidateVisual();
        RaiseSelectionChanged();
    }

    /// <summary>
    /// Deselects the option matching <paramref name="id"/>.
    /// </summary>
    public void Deselect(string id)
    {
        if (string.IsNullOrEmpty(id))
            return;

        if (!_selectedSet.Remove(id))
            return;

        InvalidateVisual();
        RaiseSelectionChanged();
    }

    /// <summary>
    /// Toggles the option matching <paramref name="id"/> according to <see cref="AllowMultipleSelection"/>.
    /// </summary>
    public void ToggleOption(string id)
    {
        if (!IsEnabled || !ContainsOptionId(id))
            return;

        bool changed = false;
        if (_allowMultipleSelection)
        {
            if (!_selectedSet.Remove(id))
                _selectedSet.Add(id);
            changed = true;
        }
        else
        {
            if (_selectedSet.Contains(id))
            {
                if (_allowEmptySelection || _selectedSet.Count > 1)
                {
                    _selectedSet.Clear();
                    changed = true;
                }
            }
            else
            {
                _selectedSet.Clear();
                _selectedSet.Add(id);
                changed = true;
            }
        }

        if (changed)
        {
            int idx = FindIndexById(id);
            if (idx >= 0) _focusedIndex = idx;
            InvalidateVisual();
            RaiseSelectionChanged();
        }
    }

    public override void OnPointerMoved(MacPointerEventArgs e)
    {
        int idx = HitTestOption(e.Position);
        if (_hoveredIndex != idx)
        {
            _hoveredIndex = idx;
            InvalidateVisual();
        }
    }

    public override void OnPointerExited(MacPointerEventArgs e)
    {
        if (_hoveredIndex != -1)
        {
            _hoveredIndex = -1;
            InvalidateVisual();
        }
    }

    public override void OnPointerPressed(MacPointerEventArgs e)
    {
        if (e.Button != MacPointerButton.Left || !IsEnabled || _items.Count == 0)
            return;

        int idx = HitTestOption(e.Position);
        if (idx < 0)
            return;

        _pressedIndex = idx;
        _focusedIndex = idx;
        e.Handled = true;
        InvalidateVisual();
    }

    public override void OnPointerReleased(MacPointerEventArgs e)
    {
        if (_pressedIndex < 0)
            return;

        int pressed = _pressedIndex;
        _pressedIndex = -1;
        e.Handled = true;
        InvalidateVisual();

        if (!IsEnabled || pressed >= _items.Count)
            return;

        int releaseIdx = HitTestOption(e.Position);
        if (releaseIdx == pressed)
            ToggleOption(_items[pressed].Id);
    }

    public override void OnKeyDown(MacKeyEventArgs e)
    {
        if (!IsEnabled || _items.Count == 0)
            return;

        if (_focusedIndex < 0 || _focusedIndex >= _items.Count)
            _focusedIndex = Math.Max(0, FindFirstSelectedIndex());

        switch (e.Key)
        {
            case MacKey.Left:
                _focusedIndex = MathHelper.Clamp(_focusedIndex - 1, 0, _items.Count - 1);
                if (!_allowMultipleSelection)
                    Select(_items[_focusedIndex].Id);
                else
                    InvalidateVisual();
                e.Handled = true;
                break;

            case MacKey.Right:
                _focusedIndex = MathHelper.Clamp(_focusedIndex + 1, 0, _items.Count - 1);
                if (!_allowMultipleSelection)
                    Select(_items[_focusedIndex].Id);
                else
                    InvalidateVisual();
                e.Handled = true;
                break;

            case MacKey.Home:
                _focusedIndex = 0;
                if (!_allowMultipleSelection)
                    Select(_items[0].Id);
                else
                    InvalidateVisual();
                e.Handled = true;
                break;

            case MacKey.End:
                _focusedIndex = _items.Count - 1;
                if (!_allowMultipleSelection)
                    Select(_items[_focusedIndex].Id);
                else
                    InvalidateVisual();
                e.Handled = true;
                break;

            case MacKey.Space:
            case MacKey.Enter:
                if (_focusedIndex >= 0 && _focusedIndex < _items.Count)
                {
                    ToggleOption(_items[_focusedIndex].Id);
                    e.Handled = true;
                }
                break;
        }
    }

    private float[] ComputeOptionWidths(float totalAvailableWidth)
    {
        int count = _items.Count;
        float[] widths = new float[count];
        if (count == 0)
            return widths;

        float fontSize = ControlSizeMetrics.GetFontSize(_controlSize);
        float iconSize = ControlSizeMetrics.GetIconSize(_controlSize);
        MacThickness pad = ControlSizeMetrics.GetPadding(_controlSize);
        MacTextStyle style = EffectiveTheme.Typography.Body with
        {
            FontSize = fontSize,
            Weight = MacFontWeight.SemiBold
        };

        float sum = 0f;
        for (int i = 0; i < count; i++)
        {
            MacToggleButtonOption opt = _items[i];
            bool hasIcon = opt.Icon != MacIconGlyph.None;
            bool hasLabel = !string.IsNullOrEmpty(opt.Label);

            float contentW = 0f;
            if (hasIcon) contentW += iconSize;
            if (hasLabel) contentW += MacTextMetrics.MeasureSingleLineWidth(opt.Label, style);
            if (hasIcon && hasLabel) contentW += 5.5f;

            float minW = hasLabel ? 48f : MacButtonChrome.GetButtonHeight(_controlSize) + 6f;
            float w = Math.Max(minW, contentW + pad.Horizontal + 4f);
            widths[i] = w;
            sum += w;
        }

        if (!float.IsInfinity(totalAvailableWidth) && totalAvailableWidth > 0f && sum > 0f)
        {
            float scale = totalAvailableWidth / sum;
            for (int i = 0; i < count; i++)
                widths[i] *= scale;
        }

        return widths;
    }

    private int HitTestOption(MacPoint point)
    {
        if (_items.Count == 0 || !Bounds.Contains(point))
            return -1;

        float[] widths = ComputeOptionWidths(Bounds.Width);
        float x = Bounds.X;
        for (int i = 0; i < _items.Count; i++)
        {
            float right = i == _items.Count - 1 ? Bounds.Right : x + widths[i];
            if (point.X >= x && point.X <= right)
                return i;
            x = right;
        }

        return -1;
    }

    protected override MacSize MeasureOverride(MacSize availableSize)
    {
        float height = MacButtonChrome.GetButtonHeight(_controlSize);
        if (_items.Count == 0)
            return new MacSize(64f + Padding.Horizontal, height + Padding.Vertical);

        float[] widths = ComputeOptionWidths(float.PositiveInfinity);
        float totalW = 0f;
        for (int i = 0; i < widths.Length; i++)
            totalW += widths[i];

        if (!float.IsInfinity(availableSize.Width))
            totalW = Math.Min(availableSize.Width, totalW);

        return new MacSize(totalW + Padding.Horizontal, height + Padding.Vertical);
    }

    protected override void OnRender(IMacCanvas canvas)
    {
        if (_items.Count == 0 || Bounds.IsEmpty)
            return;

        MacTheme theme = EffectiveTheme;
        float radius = theme.IsLiquidGlass
            ? Bounds.Height * 0.5f
            : MacButtonChrome.GetButtonCornerRadius(Bounds, _controlSize, isLiquidGlass: false);
        MacCornerRadius outerCorner = new(radius);
        bool useSquircle = !theme.IsLiquidGlass;

        // 1. Focus ring around the connected pill group
        if (IsFocused && IsEnabled)
        {
            MacButtonChrome.DrawFocusRing(
                canvas,
                Bounds,
                radius,
                ApplyElementOpacity(theme.FocusRingColor),
                squircle: useSquircle);
        }

        // 2. Unified subtle outer elevation shadow
        canvas.DrawShadow(Bounds, outerCorner, theme.ButtonShadow, squircle: useSquircle);

        // 3. Base glass backdrop when in Liquid Glass mode
        if (theme.IsLiquidGlass)
        {
            MacBackdropBlurStyle baseGlass = new(
                BlurRadius: 16f,
                TintColor: ApplyElementOpacity(theme.ControlBackground),
                SpecularBorderColor: ApplyElementOpacity(theme.IsDark
                    ? MacColor.FromRgba(255, 255, 255, 0.22)
                    : MacColor.FromRgba(255, 255, 255, 0.88)),
                BorderThickness: 1f,
                NoiseOpacity: 0.015f,
                TopSpecularHighlight: ApplyElementOpacity(MacColor.FromRgba(255, 255, 255, theme.IsDark ? 0.30 : 0.94)));

            canvas.DrawBackdropBlur(Bounds, outerCorner, baseGlass, squircle: false);
        }

        float[] widths = ComputeOptionWidths(Bounds.Width);
        float fontSize = ControlSizeMetrics.GetFontSize(_controlSize);
        float iconSize = ControlSizeMetrics.GetIconSize(_controlSize);

        // 4. Render each connected option segment
        float x = Bounds.X;
        for (int i = 0; i < _items.Count; i++)
        {
            float segW = i == _items.Count - 1 ? Math.Max(0f, Bounds.Right - x) : widths[i];
            MacRect segRect = new(x, Bounds.Y, segW, Bounds.Height);

            MacCornerRadius segCorner = _items.Count == 1
                ? outerCorner
                : i == 0
                    ? new MacCornerRadius(radius, 0f, 0f, radius)
                    : i == _items.Count - 1
                        ? new MacCornerRadius(0f, radius, radius, 0f)
                        : MacCornerRadius.Zero;

            bool selected = _selectedSet.Contains(_items[i].Id);
            bool hovered = i == _hoveredIndex && IsEnabled;
            bool pressed = i == _pressedIndex && IsEnabled;

            MacColor fg;
            if (selected)
            {
                MacColor top = pressed
                    ? theme.AccentDark
                    : hovered
                        ? theme.AccentLight.Lighten(4)
                        : theme.AccentLight;
                MacColor bottom = pressed
                    ? theme.AccentDark2
                    : hovered
                        ? theme.AccentColor.Lighten(3)
                        : theme.AccentColor;

                if (theme.IsLiquidGlass)
                {
                    top = top.WithOpacity(theme.IsDark ? 0.86 : 0.92);
                    bottom = bottom.WithOpacity(theme.IsDark ? 0.86 : 0.92);
                }

                canvas.DrawRoundRect(
                    segRect,
                    segCorner,
                    MacLinearGradientBrush.Vertical(ApplyElementOpacity(top), ApplyElementOpacity(bottom)),
                    stroke: null,
                    strokeWidth: 0f,
                    squircle: useSquircle);

                // Crisp inner top highlight for active segment
                MacButtonChrome.DrawInnerSpecularRim(
                    canvas,
                    segRect,
                    segCorner,
                    ApplyElementOpacity(MacColor.FromRgba(255, 255, 255, pressed ? 0.14 : 0.26)),
                    strokeWidth: 0.75f,
                    squircle: useSquircle,
                    insetAmount: 0.85f);

                fg = theme.AccentForegroundColor;
            }
            else
            {
                if (theme.IsLiquidGlass)
                {
                    if (pressed || hovered)
                    {
                        MacColor overlay = pressed
                            ? theme.ControlPressedBackground
                            : theme.ControlHoverBackground;
                        canvas.DrawRoundRect(
                            segRect,
                            segCorner,
                            new MacSolidBrush(ApplyElementOpacity(overlay)),
                            squircle: false);
                    }
                }
                else
                {
                    MacColor baseFill = pressed
                        ? theme.ControlPressedBackground
                        : hovered
                            ? theme.ControlHoverBackground
                            : theme.ControlBackground;
                    MacColor top = theme.IsDark ? baseFill.Lighten(6) : baseFill;
                    MacColor bottom = theme.IsDark ? baseFill : baseFill.Darken(2);

                    canvas.DrawRoundRect(
                        segRect,
                        segCorner,
                        MacLinearGradientBrush.Vertical(ApplyElementOpacity(top), ApplyElementOpacity(bottom)),
                        stroke: null,
                        strokeWidth: 0f,
                        squircle: useSquircle);
                }

                fg = hovered ? theme.LabelColor : theme.LabelColor.MultiplyOpacity(0.88);
            }

            // Keyboard focus indicator on active sub-item in multi-select mode
            if (IsFocused && IsEnabled && _allowMultipleSelection && i == _focusedIndex)
            {
                MacRect innerFocus = segRect.Deflate(1.5f);
                if (!innerFocus.IsEmpty)
                {
                    canvas.DrawRoundRect(
                        innerFocus,
                        new MacCornerRadius(
                            segCorner.TopLeft > 0f ? Math.Max(0.5f, segCorner.TopLeft - 1.5f) : 0f,
                            segCorner.TopRight > 0f ? Math.Max(0.5f, segCorner.TopRight - 1.5f) : 0f,
                            segCorner.BottomRight > 0f ? Math.Max(0.5f, segCorner.BottomRight - 1.5f) : 0f,
                            segCorner.BottomLeft > 0f ? Math.Max(0.5f, segCorner.BottomLeft - 1.5f) : 0f),
                        fill: null,
                        stroke: ApplyElementOpacity(selected ? MacColor.FromRgba(255, 255, 255, 0.72) : theme.FocusRingColor),
                        strokeWidth: 1.5f,
                        squircle: useSquircle);
                }
            }

            MacColor effectiveFg = ApplyElementOpacity(fg);
            MacTextStyle textStyle = theme.Typography.Body with
            {
                FontSize = fontSize,
                Weight = selected ? MacFontWeight.SemiBold : MacFontWeight.Medium,
                Color = effectiveFg,
                Alignment = MacTextAlignment.Center,
                VerticalAlignment = MacVerticalAlignment.Center
            };

            MacButtonChrome.DrawCenteredIconAndText(
                canvas,
                segRect,
                _items[i].Icon,
                _items[i].Label,
                iconSize,
                gap: 5.5f,
                textStyle,
                effectiveFg,
                iconStrokeWidth: selected ? 1.75f : 1.55f,
                horizontalPadding: 5f);

            x += segW;
        }

        // 5. Hairline vertical dividers between connected options
        float divX = Bounds.X;
        for (int i = 0; i < _items.Count - 1; i++)
        {
            divX += widths[i];
            bool leftSelected = _selectedSet.Contains(_items[i].Id);
            bool rightSelected = _selectedSet.Contains(_items[i + 1].Id);

            MacColor dividerColor = leftSelected && rightSelected
                ? MacColor.FromRgba(255, 255, 255, 0.30)
                : leftSelected || rightSelected
                    ? theme.AccentDark2.WithOpacity(0.42)
                    : theme.BorderMid;

            canvas.DrawLine(
                new MacPoint(divX, Bounds.Top + 1f),
                new MacPoint(divX, Bounds.Bottom - 1f),
                ApplyElementOpacity(dividerColor),
                strokeWidth: 0.85f,
                roundCap: false);
        }

        // 6. Crisp unified outer hairline border
        canvas.DrawRoundRect(
            Bounds,
            outerCorner,
            fill: null,
            stroke: ApplyElementOpacity(theme.BorderMid),
            strokeWidth: 0.85f,
            squircle: useSquircle);
    }

    private List<string> GetOrderedSelectedIds()
    {
        var list = new List<string>(_selectedSet.Count);
        for (int i = 0; i < _items.Count; i++)
        {
            if (_selectedSet.Contains(_items[i].Id))
                list.Add(_items[i].Id);
        }

        return list;
    }

    private bool ContainsOptionId(string id) => FindIndexById(id) >= 0;

    private int FindIndexById(string id)
    {
        if (string.IsNullOrEmpty(id))
            return -1;

        for (int i = 0; i < _items.Count; i++)
        {
            if (string.Equals(_items[i].Id, id, StringComparison.Ordinal))
                return i;
        }

        return -1;
    }

    private int FindFirstSelectedIndex()
    {
        for (int i = 0; i < _items.Count; i++)
        {
            if (_selectedSet.Contains(_items[i].Id))
                return i;
        }

        return -1;
    }

    private void SyncFocusedIndex()
    {
        int first = FindFirstSelectedIndex();
        if (first >= 0)
            _focusedIndex = first;
    }

    private void RaiseSelectionChanged()
    {
        SelectionChanged?.Invoke(GetOrderedSelectedIds());
    }

    private static bool SetEquals(HashSet<string> a, HashSet<string> b)
    {
        if (a.Count != b.Count)
            return false;

        foreach (string item in a)
        {
            if (!b.Contains(item))
                return false;
        }

        return true;
    }

    /// <inheritdoc />
    public override MacAccessibilityRole GetAccessibilityRole() => MacAccessibilityRole.Group;

    /// <inheritdoc />
    public override string GetAccessibilityName()
    {
        if (!string.IsNullOrWhiteSpace(AccessibilityName))
            return AccessibilityName!;
        if (!string.IsNullOrWhiteSpace(Tooltip))
            return Tooltip!;
        if (!string.IsNullOrWhiteSpace(Name))
            return Name!;
        return "Toggle Group";
    }

    /// <inheritdoc />
    public override string? GetAccessibilityValue()
    {
        if (_selectedSet.Count == 0)
            return null;

        List<string>? labels = null;
        for (int i = 0; i < _items.Count; i++)
        {
            MacToggleButtonOption opt = _items[i];
            if (_selectedSet.Contains(opt.Id))
            {
                labels ??= new List<string>(_selectedSet.Count);
                labels.Add(!string.IsNullOrWhiteSpace(opt.Label) ? opt.Label : opt.Id);
            }
        }

        return labels != null && labels.Count > 0 ? string.Join(", ", labels) : null;
    }
}
