using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Core;
using MacUI.Sharp.Primitives;
using MacUI.Sharp.Theme;

namespace MacUI.Sharp.Controls;

/// <summary>
/// Authentic Apple macOS dual-zone split button featuring an independent primary action segment,
/// a crisp vertical hairline divider, and a secondary dropdown chevron trigger zone with separate
/// hover and pressed states across all <see cref="MacButtonVariant"/> styles.
/// </summary>
public class MacSplitButton : MacElement
{
    private enum SplitZone
    {
        None = 0,
        Primary = 1,
        DropDown = 2
    }

    private string _text;
    private MacIconGlyph _icon;
    private MacButtonVariant _variant = MacButtonVariant.Secondary;
    private Theme.ControlSize _controlSize = Theme.ControlSize.Regular;
    private bool _isDropDownOpen;
    private SplitZone _hoveredZone = SplitZone.None;
    private SplitZone _pressedZone = SplitZone.None;

    public event Action? PrimaryClicked;
    public event Action? DropDownClicked;

    public MacSplitButton(
        string text = "",
        MacIconGlyph icon = MacIconGlyph.None,
        MacButtonVariant variant = MacButtonVariant.Secondary,
        Theme.ControlSize controlSize = Theme.ControlSize.Regular)
    {
        _text = text ?? string.Empty;
        _icon = icon;
        _variant = variant;
        _controlSize = controlSize;
        IsFocusable = true;
        Cursor = MacCursorType.Hand;
    }

    public string Text
    {
        get => _text;
        set
        {
            string next = value ?? string.Empty;
            if (string.Equals(_text, next, StringComparison.Ordinal)) return;
            _text = next;
            InvalidateMeasure();
            InvalidateVisual();
        }
    }

    public MacIconGlyph Icon
    {
        get => _icon;
        set
        {
            if (_icon == value) return;
            _icon = value;
            InvalidateMeasure();
            InvalidateVisual();
        }
    }

    public MacButtonVariant Variant
    {
        get => _variant;
        set
        {
            if (_variant == value) return;
            _variant = value;
            InvalidateVisual();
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

    public bool IsDropDownOpen
    {
        get => _isDropDownOpen;
        set
        {
            if (_isDropDownOpen == value) return;
            _isDropDownOpen = value;
            InvalidateVisual();
        }
    }

    /// <summary>
    /// Programmatically triggers the primary action zone and raises <see cref="PrimaryClicked"/> when enabled.
    /// </summary>
    public void ClickPrimary()
    {
        if (!IsEnabled)
            return;
        PrimaryClicked?.Invoke();
    }

    /// <summary>
    /// Programmatically triggers the dropdown chevron zone, toggles <see cref="IsDropDownOpen"/>,
    /// and raises <see cref="DropDownClicked"/> when enabled.
    /// </summary>
    public void ClickDropDown()
    {
        if (!IsEnabled)
            return;

        IsDropDownOpen = !_isDropDownOpen;
        DropDownClicked?.Invoke();
    }

    public float GetDropDownTriggerWidth() =>
        _controlSize switch
        {
            Theme.ControlSize.Mini => 18f,
            Theme.ControlSize.Small => 22f,
            Theme.ControlSize.Regular => 26f,
            Theme.ControlSize.Large => 30f,
            _ => 26f
        };

    public MacRect GetPrimaryZoneBounds()
    {
        if (Bounds.IsEmpty) return MacRect.Empty;
        float dropW = Math.Min(GetDropDownTriggerWidth(), Bounds.Width * 0.45f);
        return new MacRect(Bounds.X, Bounds.Y, Math.Max(0f, Bounds.Width - dropW), Bounds.Height);
    }

    public MacRect GetDropDownZoneBounds()
    {
        if (Bounds.IsEmpty) return MacRect.Empty;
        float dropW = Math.Min(GetDropDownTriggerWidth(), Bounds.Width * 0.45f);
        return new MacRect(Bounds.Right - dropW, Bounds.Y, dropW, Bounds.Height);
    }

    private SplitZone HitTestZone(MacPoint point)
    {
        if (!Bounds.Contains(point))
            return SplitZone.None;

        return GetDropDownZoneBounds().Contains(point) ? SplitZone.DropDown : SplitZone.Primary;
    }

    public override void OnPointerMoved(MacPointerEventArgs e)
    {
        SplitZone zone = HitTestZone(e.Position);
        if (_hoveredZone != zone)
        {
            _hoveredZone = zone;
            InvalidateVisual();
        }
    }

    public override void OnPointerExited(MacPointerEventArgs e)
    {
        if (_hoveredZone != SplitZone.None)
        {
            _hoveredZone = SplitZone.None;
            InvalidateVisual();
        }
    }

    public override void OnPointerPressed(MacPointerEventArgs e)
    {
        if (e.Button != MacPointerButton.Left || !IsEnabled)
            return;

        SplitZone zone = HitTestZone(e.Position);
        if (zone == SplitZone.None)
            return;

        _pressedZone = zone;
        e.Handled = true;
        InvalidateVisual();
    }

    public override void OnPointerReleased(MacPointerEventArgs e)
    {
        if (_pressedZone == SplitZone.None)
            return;

        SplitZone pressed = _pressedZone;
        _pressedZone = SplitZone.None;
        e.Handled = true;
        InvalidateVisual();

        if (!IsEnabled)
            return;

        SplitZone released = HitTestZone(e.Position);
        if (pressed == SplitZone.Primary && released == SplitZone.Primary)
            ClickPrimary();
        else if (pressed == SplitZone.DropDown && released == SplitZone.DropDown)
            ClickDropDown();
    }

    public override void OnKeyDown(MacKeyEventArgs e)
    {
        if (!IsEnabled)
            return;

        switch (e.Key)
        {
            case MacKey.Space:
            case MacKey.Enter:
                e.Handled = true;
                ClickPrimary();
                break;

            case MacKey.Down:
                e.Handled = true;
                ClickDropDown();
                break;

            case MacKey.Escape:
                if (_isDropDownOpen)
                {
                    e.Handled = true;
                    IsDropDownOpen = false;
                }
                break;
        }
    }

    protected override MacSize MeasureOverride(MacSize availableSize)
    {
        MacTheme theme = EffectiveTheme;
        float height = MacButtonChrome.GetButtonHeight(_controlSize);
        MacThickness pad = ControlSizeMetrics.GetPadding(_controlSize);
        float fontSize = ControlSizeMetrics.GetFontSize(_controlSize);
        float iconSize = ControlSizeMetrics.GetIconSize(_controlSize);
        float dropW = GetDropDownTriggerWidth();

        MacTextStyle style = theme.Typography.Body with
        {
            FontSize = fontSize,
            Weight = _variant == MacButtonVariant.Primary || _variant == MacButtonVariant.Destructive
                ? MacFontWeight.SemiBold
                : MacFontWeight.Medium
        };

        bool hasIcon = _icon != MacIconGlyph.None;
        bool hasText = !string.IsNullOrEmpty(_text);

        float contentW = 0f;
        if (hasIcon) contentW += iconSize;
        if (hasText) contentW += MacTextMetrics.MeasureSingleLineWidth(_text, style);
        if (hasIcon && hasText) contentW += 6f;

        float primaryW = hasText
            ? Math.Max(height + 12f, contentW + pad.Horizontal + 4f)
            : Math.Max(height, contentW + 12f);

        return new MacSize(primaryW + dropW + Padding.Horizontal, height + Padding.Vertical);
    }

    protected override void OnRender(IMacCanvas canvas)
    {
        if (Bounds.IsEmpty)
            return;

        MacTheme theme = EffectiveTheme;
        float radius = MacButtonChrome.GetButtonCornerRadius(
            Bounds,
            _controlSize,
            _variant == MacButtonVariant.Glass || theme.IsLiquidGlass);
        MacCornerRadius outerCorner = new(radius);

        MacRect primaryRect = GetPrimaryZoneBounds();
        MacRect dropRect = GetDropDownZoneBounds();
        MacCornerRadius leftCorner = new(radius, 0f, 0f, radius);
        MacCornerRadius rightCorner = new(0f, radius, radius, 0f);

        bool primaryHovered = _hoveredZone == SplitZone.Primary && IsEnabled;
        bool dropHovered = _hoveredZone == SplitZone.DropDown && IsEnabled;
        bool primaryPressed = _pressedZone == SplitZone.Primary && IsEnabled;
        bool dropPressed = (_pressedZone == SplitZone.DropDown || _isDropDownOpen) && IsEnabled;
        bool anyPressed = primaryPressed || dropPressed;

        // 1. Focus ring around the unified split control
        if (IsFocused && IsEnabled)
        {
            MacButtonChrome.DrawFocusRing(
                canvas,
                Bounds,
                radius,
                ApplyElementOpacity(theme.FocusRingColor),
                squircle: true);
        }

        // 2. Unified base surface
        MacColor foreground = MacButtonChrome.DrawButtonSurface(
            canvas,
            Bounds,
            outerCorner,
            theme,
            _variant,
            isHovered: false,
            isPressed: false,
            ApplyElementOpacity,
            squircle: true,
            drawOuterShadow: !anyPressed);

        // 3. Independent zone hover/pressed tactile overlays
        DrawZoneInteractionOverlay(canvas, primaryRect, leftCorner, theme, primaryHovered, primaryPressed);
        DrawZoneInteractionOverlay(canvas, dropRect, rightCorner, theme, dropHovered, dropPressed);

        // 4. Re-apply crisp outer hairline border on solid/glass variants so zone overlays sit seamlessly inside
        if (_variant != MacButtonVariant.Borderless)
        {
            MacColor outerBorder = _variant switch
            {
                MacButtonVariant.Primary => theme.AccentDark2.WithOpacity(0.55),
                MacButtonVariant.Destructive => theme.DestructiveColor.Darken(22).WithOpacity(0.65),
                MacButtonVariant.Glass => theme.BorderLow,
                _ => theme.BorderMid
            };

            canvas.DrawRoundRect(
                Bounds,
                outerCorner,
                fill: null,
                stroke: ApplyElementOpacity(outerBorder),
                strokeWidth: 0.8f,
                squircle: true);
        }

        // 5. Hairline vertical divider separating primary action and dropdown trigger
        float divX = dropRect.Left;
        bool showDivider = _variant != MacButtonVariant.Borderless || IsHovered || _isDropDownOpen || anyPressed;
        if (showDivider)
        {
            MacColor dividerColor = _variant == MacButtonVariant.Primary || _variant == MacButtonVariant.Destructive
                ? MacColor.FromRgba(255, 255, 255, 0.30)
                : theme.IsDark
                    ? MacColor.FromRgba(255, 255, 255, 0.16)
                    : MacColor.FromRgba(0, 0, 0, 0.14);

            float vInset = _variant == MacButtonVariant.Borderless ? 5f : 3f;
            canvas.DrawLine(
                new MacPoint(divX, Bounds.Top + vInset),
                new MacPoint(divX, Bounds.Bottom - vInset),
                ApplyElementOpacity(dividerColor),
                strokeWidth: 0.9f,
                roundCap: true);
        }

        // 6. Optically centered primary icon + label via canvas.MeasureText
        float fontSize = ControlSizeMetrics.GetFontSize(_controlSize);
        float iconSize = ControlSizeMetrics.GetIconSize(_controlSize);
        MacColor effectiveFg = ApplyElementOpacity(foreground);

        MacTextStyle textStyle = theme.Typography.Body with
        {
            FontSize = fontSize,
            Weight = _variant == MacButtonVariant.Primary || _variant == MacButtonVariant.Destructive
                ? MacFontWeight.SemiBold
                : MacFontWeight.Medium,
            Color = effectiveFg,
            Alignment = MacTextAlignment.Center,
            VerticalAlignment = MacVerticalAlignment.Center
        };

        MacButtonChrome.DrawCenteredIconAndText(
            canvas,
            primaryRect,
            _icon,
            _text,
            iconSize,
            gap: 6f,
            textStyle,
            effectiveFg);

        // 7. Crisp dropdown chevron centered in right trigger zone
        float chevronBox = _controlSize switch
        {
            Theme.ControlSize.Mini => 9.5f,
            Theme.ControlSize.Small => 11f,
            Theme.ControlSize.Regular => 12.5f,
            Theme.ControlSize.Large => 14f,
            _ => 12.5f
        };

        MacRect chevronRect = new(
            dropRect.X + (dropRect.Width - chevronBox) * 0.5f,
            dropRect.Y + (dropRect.Height - chevronBox) * 0.5f + (_isDropDownOpen ? -0.25f : 0.35f),
            chevronBox,
            chevronBox);

        MacChevronDirection chevronDir = _isDropDownOpen ? MacChevronDirection.Up : MacChevronDirection.Down;
        MacButtonChrome.DrawChevron(
            canvas,
            chevronRect,
            chevronDir,
            ApplyElementOpacity(foreground.MultiplyOpacity(_isDropDownOpen ? 1.0 : 0.88)),
            strokeWidth: _controlSize == Theme.ControlSize.Mini ? 1.4f : 1.6f);
    }

    private void DrawZoneInteractionOverlay(
        IMacCanvas canvas,
        MacRect zoneRect,
        MacCornerRadius zoneCorner,
        MacTheme theme,
        bool isHovered,
        bool isPressed)
    {
        if (!isHovered && !isPressed || zoneRect.IsEmpty)
            return;

        MacColor overlay;
        if (_variant == MacButtonVariant.Primary || _variant == MacButtonVariant.Destructive)
        {
            overlay = isPressed
                ? MacColor.FromRgba(0, 0, 0, 0.22)
                : MacColor.FromRgba(255, 255, 255, 0.12);
        }
        else
        {
            overlay = theme.IsDark
                ? MacColor.FromRgba(255, 255, 255, isPressed ? 0.16 : 0.08)
                : MacColor.FromRgba(0, 0, 0, isPressed ? 0.10 : 0.045);
        }

        canvas.DrawRoundRect(
            zoneRect,
            zoneCorner,
            new MacSolidBrush(ApplyElementOpacity(overlay)),
            squircle: true);
    }

    /// <inheritdoc />
    public override MacAccessibilityRole GetAccessibilityRole() => MacAccessibilityRole.Button;

    /// <inheritdoc />
    public override string GetAccessibilityName()
    {
        if (!string.IsNullOrWhiteSpace(AccessibilityName))
            return AccessibilityName!;
        if (!string.IsNullOrWhiteSpace(_text))
            return _text;
        if (!string.IsNullOrWhiteSpace(Tooltip))
            return Tooltip!;
        if (!string.IsNullOrWhiteSpace(Name))
            return Name!;
        return "Split Button";
    }

    /// <inheritdoc />
    public override string? GetAccessibilityValue() => _isDropDownOpen ? "Expanded" : "Collapsed";

    /// <inheritdoc />
    public override bool? GetAccessibilityExpandedState() => _isDropDownOpen;
}
