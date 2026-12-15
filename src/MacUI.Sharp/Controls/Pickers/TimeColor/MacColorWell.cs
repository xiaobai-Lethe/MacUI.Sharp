using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Binding;
using MacUI.Sharp.Compatibility;
using MacUI.Sharp.Core;
using MacUI.Sharp.Primitives;
using MacUI.Sharp.Theme;

namespace MacUI.Sharp.Controls;

/// <summary>
/// Authentic Apple macOS color well button (<c>NSColorWell</c> / <c>macos_ui</c> <c>ColorWell</c>)
/// rendering a crisp macOS beveled frame around a recessed color swatch with alpha checkerboard
/// support, top specular bevel highlight, optional Hex label, and an attached frosted
/// <see cref="MacColorPicker"/> popover hosted via <see cref="MacUI.Sharp.Overlay.MacPopupLayer"/>.
/// </summary>
public sealed class MacColorWell : MacElement, IMacValidatable
{
    private MacColor _color;
    private bool _showAlphaCheckerboard = true;
    private bool _showHexLabel;
    private bool _isPickerOpen;
    private Theme.ControlSize _controlSize = Theme.ControlSize.Regular;

    private bool _showAlphaSlider = true;
    private bool _showOklchReadout = true;
    private bool _showApplePresets = true;

    private bool _pressedInside;
    private bool _syncingColor;
    private MacValidationResult? _validation;
    private MacPopover? _popover;
    private MacColorPicker? _colorPicker;

    /// <summary>
    /// Raised whenever <see cref="Color"/> changes programmatically or via the attached <see cref="MacColorPicker"/>.
    /// </summary>
    public event Action<MacColor>? ColorChanged;

    /// <summary>
    /// Raised when the user activates this color well via pointer click or keyboard.
    /// </summary>
    public event Action? Clicked;

    /// <summary>
    /// Raised whenever the attached color picker popover opens or closes.
    /// </summary>
    public event Action<bool>? PickerOpenChanged;

    /// <summary>
    /// Raised whenever <see cref="ValidationState"/> changes.
    /// </summary>
    public event Action<MacValidationResult>? ValidationStateChanged;

    public MacColorWell()
        : this(MacSystemColors.SystemBlue.Light)
    {
    }

    public MacColorWell(
        MacColor initialColor,
        Theme.ControlSize controlSize = Theme.ControlSize.Regular)
    {
        _color = initialColor;
        _controlSize = controlSize;
        IsFocusable = true;
        Cursor = MacCursorType.Hand;
    }

    /// <summary>
    /// Currently selected color displayed inside the recessed swatch well.
    /// </summary>
    public MacColor Color
    {
        get => _color;
        set
        {
            if (_color == value)
                return;

            bool alphaModeChanged = (_color.A == 255) != (value.A == 255);
            _color = value;
            if (!_syncingColor && _colorPicker != null)
            {
                _syncingColor = true;
                try
                {
                    _colorPicker.SetColor(_color);
                }
                finally
                {
                    _syncingColor = false;
                }
            }

            if (_showHexLabel && alphaModeChanged)
                InvalidateMeasure();
            InvalidateVisual();
            ColorChanged?.Invoke(_color);
        }
    }

    /// <summary>
    /// When <see langword="true"/>, renders a transparency checkerboard behind translucent colors.
    /// Defaults to <see langword="true"/>.
    /// </summary>
    public bool ShowAlphaCheckerboard
    {
        get => _showAlphaCheckerboard;
        set
        {
            if (_showAlphaCheckerboard == value)
                return;

            _showAlphaCheckerboard = value;
            InvalidateVisual();
        }
    }

    /// <summary>
    /// When <see langword="true"/>, expands the color well to display the formatted Hex label beside the swatch.
    /// Defaults to <see langword="false"/>.
    /// </summary>
    public bool ShowHexLabel
    {
        get => _showHexLabel;
        set
        {
            if (_showHexLabel == value)
                return;

            _showHexLabel = value;
            InvalidateMeasure();
            InvalidateVisual();
        }
    }

    /// <summary>
    /// Indicates whether the attached frosted <see cref="MacColorPicker"/> popover is currently open.
    /// </summary>
    public bool IsPickerOpen
    {
        get => _isPickerOpen;
        set
        {
            if (value)
                OpenPicker();
            else
                ClosePicker();
        }
    }

    /// <summary>
    /// Apple HIG sizing scale for this color well.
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
    /// Controls whether the attached <see cref="MacColorPicker"/> displays its Alpha slider.
    /// </summary>
    public bool ShowAlphaSlider
    {
        get => _showAlphaSlider;
        set
        {
            if (_showAlphaSlider == value)
                return;

            _showAlphaSlider = value;
            if (_colorPicker != null)
                _colorPicker.ShowAlphaSlider = value;
        }
    }

    /// <summary>
    /// Controls whether the attached <see cref="MacColorPicker"/> displays its OKLCH readout.
    /// </summary>
    public bool ShowOklchReadout
    {
        get => _showOklchReadout;
        set
        {
            if (_showOklchReadout == value)
                return;

            _showOklchReadout = value;
            if (_colorPicker != null)
                _colorPicker.ShowOklchReadout = value;
        }
    }

    /// <summary>
    /// Controls whether the attached <see cref="MacColorPicker"/> displays the Apple preset swatch row.
    /// </summary>
    public bool ShowApplePresets
    {
        get => _showApplePresets;
        set
        {
            if (_showApplePresets == value)
                return;

            _showApplePresets = value;
            if (_colorPicker != null)
                _colorPicker.ShowApplePresets = value;
        }
    }

    /// <summary>
    /// Attached <see cref="MacColorPicker"/> instance hosted inside the popover, once created.
    /// </summary>
    public MacColorPicker? ActiveColorPicker => _colorPicker;

    /// <summary>
    /// Optional synchronous validation delegate evaluated by <see cref="Validate"/> against <see cref="Color"/>.
    /// </summary>
    public Func<MacColor, MacValidationResult>? Validator { get; set; }

    /// <summary>
    /// Explicit validation outcome attached to this color well, or <see langword="null"/> when unset.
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
        Func<MacColor, MacValidationResult>? validator = Validator;
        if (validator != null)
        {
            ValidationState = validator(_color) ?? MacValidationResult.Success;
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

    /// <summary>
    /// Opens the attached frosted <see cref="MacColorPicker"/> popover via <see cref="MacUI.Sharp.Overlay.MacPopupLayer"/>.
    /// </summary>
    public void OpenPicker()
    {
        if (!IsEnabled || _isPickerOpen)
            return;

        _isPickerOpen = true;
        EnsurePickerPopover();
        SyncPickerSettings();
        AttachPopoverIfReady();

        InvalidateVisual();
        PickerOpenChanged?.Invoke(true);
    }

    /// <summary>
    /// Closes the attached frosted <see cref="MacColorPicker"/> popover if open.
    /// </summary>
    public void ClosePicker()
    {
        if (!_isPickerOpen)
            return;

        _isPickerOpen = false;
        if (_popover != null && _popover.IsOpen)
        {
            _popover.Close();
        }

        InvalidateVisual();
        PickerOpenChanged?.Invoke(false);
    }

    /// <inheritdoc />
    protected override void OnDetachedFromVisualTree()
    {
        ClosePicker();
        base.OnDetachedFromVisualTree();
    }

    /// <summary>
    /// Toggles the attached frosted <see cref="MacColorPicker"/> popover open or closed.
    /// </summary>
    public void TogglePicker()
    {
        if (_isPickerOpen)
            ClosePicker();
        else
            OpenPicker();
    }

    /// <inheritdoc />
    public override void OnPointerPressed(MacPointerEventArgs e)
    {
        if (e.Button != MacPointerButton.Left || !IsEnabled)
            return;

        if (!Bounds.Contains(e.Position))
            return;

        _pressedInside = true;
        e.Handled = true;
        InvalidateVisual();
    }

    /// <inheritdoc />
    public override void OnPointerReleased(MacPointerEventArgs e)
    {
        if (!_pressedInside)
            return;

        _pressedInside = false;
        bool activate = IsEnabled && Bounds.Contains(e.Position);
        InvalidateVisual();

        if (activate)
        {
            e.Handled = true;
            Clicked?.Invoke();
            TogglePicker();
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

    /// <inheritdoc />
    public override void OnKeyDown(MacKeyEventArgs e)
    {
        if (!IsEnabled)
            return;

        if (e.Key == MacKey.Space || e.Key == MacKey.Enter)
        {
            e.Handled = true;
            Clicked?.Invoke();
            TogglePicker();
        }
        else if (e.Key == MacKey.Down && !_isPickerOpen)
        {
            e.Handled = true;
            OpenPicker();
        }
        else if (e.Key == MacKey.Escape && _isPickerOpen)
        {
            e.Handled = true;
            ClosePicker();
        }
    }

    /// <inheritdoc />
    protected override MacSize MeasureOverride(MacSize availableSize)
    {
        (float baseW, float baseH) = GetWellBaseSize();
        float totalW = baseW;

        if (_showHexLabel)
        {
            MacTheme theme = EffectiveTheme;
            MacTextStyle style = BuildHexLabelStyle(theme, theme.LabelColor);
            string sample = _color.A < 255 && _showAlphaCheckerboard ? "#80007AFF" : "#007AFF";
            float labelW = MacTextMetrics.MeasureSingleLineWidth(sample, style);
            totalW = GetSwatchWidthWithLabel() + 7f + labelW + 10f;
        }

        return new MacSize(totalW + Padding.Horizontal, baseH + Padding.Vertical);
    }

    /// <inheritdoc />
    protected override void ArrangeOverride(MacRect bounds)
    {
        if (_isPickerOpen)
        {
            if (_popover != null && _popover.IsOpen)
            {
                _popover.Anchor = bounds;
            }
            else
            {
                AttachPopoverIfReady();
            }
        }
    }

    /// <inheritdoc />
    protected override void OnRender(IMacCanvas canvas)
    {
        if (Bounds.IsEmpty)
            return;

        MacTheme theme = EffectiveTheme;
        float radius = ControlSizeMetrics.GetCornerRadius(_controlSize, theme.IsLiquidGlass);
        MacCornerRadius outerCorner = new(radius);
        bool activeVisual = IsPressed || _pressedInside || _isPickerOpen;
        bool hasValidationAccent = TryGetValidationAccentColor(theme, out MacColor validationColor);

        // 1. Focus ring halo
        if ((IsFocused || _isPickerOpen) && IsEnabled && ShowFocusRing)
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

        // 2. Outer Apple macOS raised bezel button chrome
        MacButtonChrome.DrawButtonSurface(
            canvas,
            Bounds,
            outerCorner,
            theme,
            MacButtonVariant.Secondary,
            isHovered: IsHovered && IsEnabled,
            isPressed: IsPressed || _pressedInside,
            ApplyElementOpacity,
            squircle: true,
            drawOuterShadow: !activeVisual);

        // Validation border or active accent border glow when picker popover is open
        if (hasValidationAccent)
        {
            canvas.DrawRoundRect(
                Bounds,
                outerCorner,
                fill: null,
                stroke: ApplyElementOpacity(validationColor.WithOpacity(IsFocused || _isPickerOpen ? 0.95 : 0.85)),
                strokeWidth: IsFocused || _isPickerOpen ? 1.25f : 1.15f,
                squircle: true);
        }
        else if (_isPickerOpen && IsEnabled)
        {
            canvas.DrawRoundRect(
                Bounds,
                outerCorner,
                fill: null,
                stroke: ApplyElementOpacity(theme.AccentColor.WithOpacity(0.86)),
                strokeWidth: 1.15f,
                squircle: true);
        }

        // 3. Recessed color swatch well
        float inset = GetSwatchInset();
        MacRect innerBounds = Bounds.Deflate(inset);
        if (innerBounds.IsEmpty)
            return;

        MacRect swatchRect;
        if (_showHexLabel)
        {
            float swatchW = Math.Min(GetSwatchWidthWithLabel() - inset, Math.Max(14f, innerBounds.Width * 0.42f));
            swatchRect = new MacRect(innerBounds.X, innerBounds.Y, swatchW, innerBounds.Height);
        }
        else
        {
            swatchRect = innerBounds;
        }

        float swatchRadius = Math.Max(2.2f, radius - inset * 0.8f);
        MacCornerRadius swatchCorner = new(swatchRadius);

        canvas.Save();
        try
        {
            canvas.ClipRoundRect(swatchRect, swatchCorner, squircle: true);

            // Alpha transparency checkerboard behind translucent colors
            if (_showAlphaCheckerboard && _color.A < 255)
            {
                float cellSize = _controlSize == Theme.ControlSize.Mini ? 3.5f : 4.5f;
                MacColorSpaceMath.DrawCheckerboard(canvas, swatchRect, cellSize, theme.IsDark, EffectiveOpacity);
            }

            // Selected color fill
            canvas.DrawRect(swatchRect, new MacSolidBrush(ApplyElementOpacity(_color)));

            // Subtle top specular bevel gloss across upper edge of the swatch
            float glossH = Math.Max(2f, swatchRect.Height * 0.24f);
            MacRect glossRect = new(swatchRect.X, swatchRect.Y, swatchRect.Width, glossH);
            canvas.DrawRect(
                glossRect,
                MacLinearGradientBrush.Vertical(
                    ApplyElementOpacity(MacColor.FromRgba(255, 255, 255, theme.IsDark ? 0.16 : 0.28)),
                    MacColor.FromArgb(0, 255, 255, 255)));
        }
        finally
        {
            canvas.Restore();
        }

        // Recessed inner shadow & hairline framing border
        canvas.DrawShadow(swatchRect, swatchCorner, theme.ControlRecessedShadow, squircle: true);
        canvas.DrawRoundRect(
            swatchRect,
            swatchCorner,
            fill: null,
            stroke: ApplyElementOpacity(theme.IsDark
                ? MacColor.FromRgba(255, 255, 255, 0.18)
                : MacColor.FromRgba(0, 0, 0, 0.22)),
            strokeWidth: 0.8f,
            squircle: true);

        // 4. Optional Hex label beside the swatch
        if (_showHexLabel)
        {
            float labelX = swatchRect.Right + 6.5f;
            float labelW = Math.Max(0f, Bounds.Right - labelX - 6f);
            if (labelW > 6f)
            {
                string hexText = _color.A < 255 && _showAlphaCheckerboard
                    ? _color.ToHex(includeAlpha: true)
                    : _color.ToHex(includeAlpha: false);

                MacTextStyle style = BuildHexLabelStyle(theme, ApplyElementOpacity(theme.LabelColor));
                canvas.DrawText(hexText, new MacRect(labelX, Bounds.Y, labelW, Bounds.Height), style);
            }
        }
    }

    private void EnsurePickerPopover()
    {
        if (_popover != null && _colorPicker != null)
            return;

        _colorPicker = new MacColorPicker(_color)
        {
            ShowContainerChrome = false,
            Padding = new MacThickness(2f),
            ShowAlphaSlider = _showAlphaSlider,
            ShowOklchReadout = _showOklchReadout,
            ShowApplePresets = _showApplePresets
        };
        _colorPicker.ColorChanged += OnPickerColorChanged;

        _popover = new MacPopover(title: null, content: _colorPicker)
        {
            Placement = MacPopupPlacement.BottomCenter,
            ShowArrow = true,
            Padding = new MacThickness(10f),
            Offset = 5f,
            LightDismiss = true,
            CloseOnEscape = true
        };
        _popover.Closed += OnPopoverClosedFromLayer;
    }

    private void SyncPickerSettings()
    {
        if (_colorPicker == null)
            return;

        _colorPicker.ShowAlphaSlider = _showAlphaSlider;
        _colorPicker.ShowOklchReadout = _showOklchReadout;
        _colorPicker.ShowApplePresets = _showApplePresets;

        _syncingColor = true;
        try
        {
            _colorPicker.SetColor(_color);
        }
        finally
        {
            _syncingColor = false;
        }
    }

    private void AttachPopoverIfReady()
    {
        if (!_isPickerOpen || _popover == null || _popover.IsOpen)
            return;

        MacWindowRoot? root = MacWindowRoot.FindFor(this);
        if (root == null)
            return;

        _popover.LocalTheme = LocalTheme;
        _popover.Open(root.PopupLayer, Bounds);
    }

    private void OnPickerColorChanged(MacColor nextColor)
    {
        if (_syncingColor)
            return;

        _syncingColor = true;
        try
        {
            if (_color != nextColor)
            {
                _color = nextColor;
                InvalidateVisual();
                ColorChanged?.Invoke(_color);
            }
        }
        finally
        {
            _syncingColor = false;
        }
    }

    private void OnPopoverClosedFromLayer()
    {
        if (!_isPickerOpen)
            return;

        _isPickerOpen = false;
        InvalidateVisual();
        PickerOpenChanged?.Invoke(false);
    }

    private (float Width, float Height) GetWellBaseSize() =>
        _controlSize switch
        {
            Theme.ControlSize.Mini => (34f, 18f),
            Theme.ControlSize.Small => (40f, 22f),
            Theme.ControlSize.Regular => (46f, 26f),
            Theme.ControlSize.Large => (56f, 32f),
            _ => (46f, 26f)
        };

    private float GetSwatchWidthWithLabel() =>
        _controlSize switch
        {
            Theme.ControlSize.Mini => 20f,
            Theme.ControlSize.Small => 24f,
            Theme.ControlSize.Regular => 28f,
            Theme.ControlSize.Large => 34f,
            _ => 28f
        };

    private float GetSwatchInset() =>
        _controlSize switch
        {
            Theme.ControlSize.Mini => 2.5f,
            Theme.ControlSize.Small => 3f,
            Theme.ControlSize.Regular => 3f,
            Theme.ControlSize.Large => 3.5f,
            _ => 3f
        };

    private MacTextStyle BuildHexLabelStyle(MacTheme theme, MacColor color) =>
        theme.Typography.Subheadline with
        {
            FontSize = Math.Max(9.5f, ControlSizeMetrics.GetFontSize(_controlSize) - 1.5f),
            Weight = MacFontWeight.Medium,
            Color = color,
            Alignment = MacTextAlignment.Start,
            VerticalAlignment = MacVerticalAlignment.Center,
            Trimming = MacTextTrimming.None
        };

    /// <inheritdoc />
    public override MacAccessibilityRole GetAccessibilityRole() => MacAccessibilityRole.Button;

    /// <inheritdoc />
    public override string GetAccessibilityName()
    {
        if (!string.IsNullOrWhiteSpace(AccessibilityName))
            return AccessibilityName!;
        if (!string.IsNullOrWhiteSpace(Name))
            return Name!;
        return "Color Well";
    }

    /// <inheritdoc />
    public override string? GetAccessibilityValue() =>
        _color.A < 255 && _showAlphaCheckerboard
            ? _color.ToHex(includeAlpha: true)
            : _color.ToHex(includeAlpha: false);

    /// <inheritdoc />
    public override bool? GetAccessibilityExpandedState() => _isPickerOpen;
}
