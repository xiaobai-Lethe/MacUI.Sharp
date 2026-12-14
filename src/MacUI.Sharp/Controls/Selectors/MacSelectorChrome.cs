using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Compatibility;
using MacUI.Sharp.Core;
using MacUI.Sharp.Primitives;
using MacUI.Sharp.Theme;

namespace MacUI.Sharp.Controls;

internal enum MacDropdownItemMode
{
    SingleCheckmark = 0,
    MultiCheckBox = 1,
    AutoComplete = 2
}

internal readonly struct MacDropdownEntryRow
{
    public MacDropdownEntryRow(bool isGroupHeader, string? groupTitle, int optionIndex, MacSelectOption? option, bool showDividerAbove)
    {
        IsGroupHeader = isGroupHeader;
        GroupTitle = groupTitle;
        OptionIndex = optionIndex;
        Option = option;
        ShowDividerAbove = showDividerAbove;
    }

    public bool IsGroupHeader { get; }
    public string? GroupTitle { get; }
    public int OptionIndex { get; }
    public MacSelectOption? Option { get; }
    public bool ShowDividerAbove { get; }
}

/// <summary>
/// Shared internal Apple macOS Sequoia &amp; Liquid Glass chrome, checkbox, tag chip,
/// and frosted dropdown menu utilities for the selector control family.
/// </summary>
internal static class MacSelectorChrome
{
    public static float GetSelectorHeight(Theme.ControlSize size) =>
        size switch
        {
            Theme.ControlSize.Mini => 20f,
            Theme.ControlSize.Small => 24f,
            Theme.ControlSize.Regular => 28f,
            Theme.ControlSize.Large => 34f,
            _ => 28f
        };

    public static bool ContainsIgnoreCase(string? source, string? query)
    {
        if (string.IsNullOrEmpty(query))
            return true;
        if (string.IsNullOrEmpty(source))
            return false;

        return source!.IndexOf(query!, StringComparison.OrdinalIgnoreCase) >= 0;
    }

    public static bool StartsWithIgnoreCase(string? source, string? prefix)
    {
        if (string.IsNullOrEmpty(prefix))
            return true;
        if (string.IsNullOrEmpty(source))
            return false;

        return source!.StartsWith(prefix!, StringComparison.OrdinalIgnoreCase);
    }

    public static void DrawInputWell(
        IMacCanvas canvas,
        MacRect bounds,
        float radius,
        MacTheme theme,
        bool isFocused,
        bool isEnabled,
        Func<MacColor, MacColor> applyOpacity,
        bool isHovered = false)
    {
        if (bounds.IsEmpty)
            return;

        MacCornerRadius corner = new(radius);

        if (isFocused && isEnabled)
        {
            MacButtonChrome.DrawFocusRing(
                canvas,
                bounds,
                radius,
                applyOpacity(theme.FocusRingColor),
                squircle: true);
        }

        MacColor borderColor = isFocused && isEnabled
            ? theme.AccentColor.WithOpacity(0.84)
            : isHovered && isEnabled
                ? theme.BorderHigh
                : theme.BorderMid;

        canvas.DrawRoundRect(
            bounds,
            corner,
            new MacSolidBrush(applyOpacity(theme.InputBackground)),
            stroke: applyOpacity(borderColor),
            strokeWidth: isFocused && isEnabled ? 1.15f : 0.9f,
            squircle: true);

        canvas.DrawShadow(bounds, corner, theme.ControlRecessedShadow, squircle: true);
    }

    /// <summary>
    /// Draws the iconic Apple macOS NSPopUpButton stacked up/down double chevrons.
    /// </summary>
    public static void DrawDoubleChevron(
        IMacCanvas canvas,
        MacRect rect,
        MacColor color,
        float strokeWidth = 1.45f)
    {
        if (rect.IsEmpty)
            return;

        float size = Math.Min(rect.Width, rect.Height);
        float cx = rect.CenterX;
        float cy = rect.CenterY;
        float halfW = size * 0.24f;
        float chevH = size * 0.145f;
        float sep = size * 0.12f;

        var path = new MacVectorPath();

        // Top upward chevron
        float upBaseY = cy - sep;
        path.MoveTo(cx - halfW, upBaseY);
        path.LineTo(cx, upBaseY - chevH);
        path.LineTo(cx + halfW, upBaseY);

        // Bottom downward chevron
        float downBaseY = cy + sep;
        path.MoveTo(cx - halfW, downBaseY);
        path.LineTo(cx, downBaseY + chevH);
        path.LineTo(cx + halfW, downBaseY);

        canvas.DrawPath(path, fill: null, stroke: color, strokeWidth: strokeWidth, roundCap: true);
    }

    /// <summary>
    /// Draws a photorealistic native Apple macOS Squircle checkbox (checked, indeterminate, or unchecked).
    /// </summary>
    public static void DrawNativeCheckBox(
        IMacCanvas canvas,
        MacRect boxRect,
        MacTheme theme,
        bool isChecked,
        bool isIndeterminate,
        bool isHovered,
        bool isPressed,
        Func<MacColor, MacColor> applyOpacity)
    {
        if (boxRect.IsEmpty)
            return;

        float boxSize = Math.Min(boxRect.Width, boxRect.Height);
        float radius = boxSize * (4.5f / 16f);
        MacCornerRadius corner = new(radius);
        bool active = isChecked || isIndeterminate;

        if (active)
        {
            MacColor top = isPressed ? theme.AccentDark : theme.AccentLight;
            MacColor bottom = isPressed ? theme.AccentDark2 : theme.AccentColor;

            canvas.DrawRoundRect(
                boxRect,
                corner,
                MacLinearGradientBrush.Vertical(applyOpacity(top), applyOpacity(bottom)),
                stroke: applyOpacity(theme.AccentDark2.WithOpacity(0.50)),
                strokeWidth: 0.75f,
                squircle: true);

            MacRect inset = boxRect.Deflate(0.75f);
            if (!inset.IsEmpty)
            {
                canvas.DrawRoundRect(
                    inset,
                    new MacCornerRadius(Math.Max(1f, radius - 0.75f)),
                    fill: null,
                    stroke: applyOpacity(MacColor.FromRgba(255, 255, 255, 0.24)),
                    strokeWidth: 0.75f,
                    squircle: true);
            }

            MacColor glyphColor = applyOpacity(MacColor.White);
            if (isIndeterminate)
            {
                float cy = boxRect.CenterY;
                float insetX = boxSize * 0.24f;
                canvas.DrawLine(
                    new MacPoint(boxRect.Left + insetX, cy),
                    new MacPoint(boxRect.Right - insetX, cy),
                    glyphColor,
                    Math.Max(1.6f, boxSize * 0.125f),
                    roundCap: true);
            }
            else
            {
                var check = new MacVectorPath()
                    .MoveTo(boxRect.X + boxSize * 0.22f, boxRect.Y + boxSize * 0.53f)
                    .LineTo(boxRect.X + boxSize * 0.42f, boxRect.Y + boxSize * 0.74f)
                    .LineTo(boxRect.X + boxSize * 0.79f, boxRect.Y + boxSize * 0.28f);

                canvas.DrawPath(
                    check,
                    fill: null,
                    stroke: glyphColor,
                    strokeWidth: Math.Max(1.7f, boxSize * 0.13f),
                    roundCap: true);
            }
        }
        else
        {
            MacColor fill = isPressed
                ? theme.ControlPressedBackground
                : isHovered
                    ? theme.ControlHoverBackground
                    : theme.InputBackground;

            canvas.DrawRoundRect(
                boxRect,
                corner,
                new MacSolidBrush(applyOpacity(fill)),
                stroke: applyOpacity(theme.BorderHigh),
                strokeWidth: 1f,
                squircle: true);

            canvas.DrawShadow(boxRect, corner, theme.ControlRecessedShadow, squircle: true);
        }
    }

    public static (MacColor Hue, bool IsNeutral) ResolveTagHue(MacTagColor tagColor, MacTheme theme) =>
        tagColor switch
        {
            MacTagColor.Accent => (theme.AccentColor, false),
            MacTagColor.Blue => (MacSystemColors.SystemBlue.Resolve(theme.IsDark), false),
            MacTagColor.Green => (MacSystemColors.SystemGreen.Resolve(theme.IsDark), false),
            MacTagColor.Orange => (MacSystemColors.SystemOrange.Resolve(theme.IsDark), false),
            MacTagColor.Red => (MacSystemColors.SystemRed.Resolve(theme.IsDark), false),
            MacTagColor.Purple => (MacSystemColors.SystemPurple.Resolve(theme.IsDark), false),
            MacTagColor.Pink => (MacSystemColors.SystemPink.Resolve(theme.IsDark), false),
            _ => (MacSystemColors.SystemGray.Resolve(theme.IsDark), true)
        };

    public static MacTextStyle CreateChipTextStyle(MacTheme theme, MacColor color, float fontSize = 11.5f) =>
        theme.Typography.Callout with
        {
            FontSize = fontSize,
            Weight = MacFontWeight.Medium,
            Color = color,
            Alignment = MacTextAlignment.Start,
            VerticalAlignment = MacVerticalAlignment.Center,
            Trimming = MacTextTrimming.CharacterEllipsis
        };

    public static float MeasureTagChipWidth(
        string text,
        MacIconGlyph icon,
        bool isClosable,
        MacTheme theme,
        float fontSize = 11.5f)
    {
        const float iconSize = 11f;
        const float closeSize = 13f;

        bool hasIcon = icon != MacIconGlyph.None;
        bool hasText = !string.IsNullOrEmpty(text);

        float leftPad = hasIcon ? 6.5f : 8.5f;
        float rightPad = isClosable ? 4.5f : 8.5f;
        float contentW = 0f;

        if (hasIcon)
            contentW += iconSize;

        if (hasText)
        {
            if (hasIcon) contentW += 4f;
            MacTextStyle style = CreateChipTextStyle(theme, theme.LabelColor, fontSize);
            contentW += (float)Math.Ceiling(MacTextMetrics.MeasureSingleLineWidth(text, style));
        }

        if (isClosable)
        {
            if (contentW > 0f) contentW += 4f;
            contentW += closeSize;
        }

        return Math.Max(22f, leftPad + contentW + rightPad);
    }

    public static void DrawTagChip(
        IMacCanvas canvas,
        MacRect chipRect,
        string text,
        MacIconGlyph icon,
        MacTagColor tagColor,
        MacTheme theme,
        bool isClosable,
        bool isCloseHovered,
        bool isClosePressed,
        Func<MacColor, MacColor> applyOpacity,
        out MacRect closeButtonRect,
        float fontSize = 11.5f)
    {
        closeButtonRect = MacRect.Empty;
        if (chipRect.IsEmpty)
            return;

        const float iconSize = 11f;
        const float closeSize = 13f;

        float radiusVal = chipRect.Height * 0.5f;
        MacCornerRadius radius = new(radiusVal);
        (MacColor hue, bool isNeutral) = ResolveTagHue(tagColor, theme);

        MacColor foreground;
        if (isNeutral)
        {
            double bgAlpha = theme.IsDark ? 0.14 : 0.075;
            MacColor fill = theme.IsDark
                ? MacColor.FromRgba(255, 255, 255, bgAlpha)
                : MacColor.FromRgba(0, 0, 0, bgAlpha);

            canvas.DrawRoundRect(
                chipRect,
                radius,
                new MacSolidBrush(applyOpacity(fill)),
                stroke: applyOpacity(theme.BorderLow),
                strokeWidth: 0.8f,
                squircle: false);

            foreground = theme.LabelColor;
        }
        else
        {
            double bgAlpha = theme.IsDark ? 0.24 : 0.135;
            double borderAlpha = theme.IsDark ? 0.42 : 0.28;

            canvas.DrawRoundRect(
                chipRect,
                radius,
                new MacSolidBrush(applyOpacity(hue.WithOpacity(bgAlpha))),
                stroke: applyOpacity(hue.WithOpacity(borderAlpha)),
                strokeWidth: 0.8f,
                squircle: false);

            if (theme.IsLiquidGlass)
            {
                float glintInset = Math.Min(radiusVal, chipRect.Width * 0.25f);
                canvas.DrawLine(
                    new MacPoint(chipRect.Left + glintInset, chipRect.Top + 0.7f),
                    new MacPoint(chipRect.Right - glintInset, chipRect.Top + 0.7f),
                    applyOpacity(MacColor.FromRgba(255, 255, 255, theme.IsDark ? 0.22 : 0.65)),
                    0.75f,
                    roundCap: true);
            }

            foreground = theme.IsDark ? hue.Lighten(26) : hue.Darken(22);
        }

        if (isClosable)
        {
            float cx = chipRect.Right - 4.5f - closeSize;
            float cy = chipRect.Y + (chipRect.Height - closeSize) * 0.5f;
            closeButtonRect = new MacRect(cx, cy, closeSize, closeSize);
        }

        bool hasIcon = icon != MacIconGlyph.None;
        bool hasText = !string.IsNullOrEmpty(text);

        float x = chipRect.X + (hasIcon ? 6.5f : 8.5f);
        float rightBound = chipRect.Right - (isClosable ? 4.5f + closeSize + 3.5f : 8.5f);

        if (hasIcon && rightBound > x + iconSize)
        {
            MacRect iconRect = new(x, chipRect.Y + (chipRect.Height - iconSize) * 0.5f, iconSize, iconSize);
            MacGlyphPaths.DrawGlyph(canvas, icon, iconRect, applyOpacity(foreground), 1.45f);
            x = iconRect.Right + 4f;
        }

        if (hasText && rightBound > x)
        {
            MacRect textRect = new(x, chipRect.Y, rightBound - x, chipRect.Height);
            MacTextStyle textStyle = CreateChipTextStyle(theme, applyOpacity(foreground), fontSize);
            canvas.DrawText(text, textRect, textStyle);
        }

        if (isClosable && !closeButtonRect.IsEmpty)
        {
            if (isCloseHovered || isClosePressed)
            {
                MacColor circleBg = foreground.WithOpacity(isClosePressed ? 0.28 : 0.16);
                canvas.DrawEllipse(closeButtonRect, new MacSolidBrush(applyOpacity(circleBg)));
            }

            MacRect crossRect = closeButtonRect.Deflate(3.2f);
            MacColor crossColor = isCloseHovered || isClosePressed
                ? foreground
                : foreground.WithOpacity(0.75);
            MacGlyphPaths.DrawGlyph(canvas, MacIconGlyph.Close, crossRect, applyOpacity(crossColor), 1.4f);
        }
    }

    public static void DrawDropdownShell(
        IMacCanvas canvas,
        MacRect bounds,
        MacTheme theme,
        Func<MacColor, MacColor> applyOpacity)
    {
        if (bounds.IsEmpty)
            return;

        float radius = theme.IsLiquidGlass ? 12f : 8f;
        MacCornerRadius corner = new(radius);

        // Multi-layer macOS menu shadow (ambient contact + soft elevation)
        MacBoxShadow contactShadow = new(
            0f,
            1.5f,
            4f,
            0f,
            MacColor.FromRgba(0, 0, 0, theme.IsDark ? 0.36 : 0.10));

        canvas.DrawShadow(bounds, corner, theme.PopupShadow, squircle: true);
        canvas.DrawShadow(bounds, corner, contactShadow, squircle: true);

        // Frosted vibrancy / Liquid Glass backdrop surface
        canvas.DrawBackdropBlur(bounds, corner, theme.OverlayGlass, squircle: true);

        // Crisp outer hairline border + specular glass rim
        MacColor outerStroke = theme.IsDark
            ? theme.OverlayGlass.SpecularBorderColor
            : MacColor.FromRgba(0, 0, 0, 0.13);

        canvas.DrawRoundRect(
            bounds,
            corner,
            fill: null,
            stroke: applyOpacity(outerStroke),
            strokeWidth: 0.9f,
            squircle: true);

        if (theme.IsLiquidGlass)
        {
            MacRect inset = bounds.Deflate(0.85f);
            if (!inset.IsEmpty)
            {
                canvas.DrawRoundRect(
                    inset,
                    new MacCornerRadius(Math.Max(1f, radius - 0.85f)),
                    fill: null,
                    stroke: applyOpacity(theme.OverlayGlass.SpecularBorderColor),
                    strokeWidth: 0.75f,
                    squircle: true);
            }

            MacColor topGlint = theme.OverlayGlass.TopSpecularHighlight
                ?? MacColor.FromRgba(255, 255, 255, theme.IsDark ? 0.34 : 0.92);
            float glintInset = Math.Min(radius, bounds.Width * 0.2f);
            canvas.DrawLine(
                new MacPoint(bounds.Left + glintInset, bounds.Top + 0.85f),
                new MacPoint(bounds.Right - glintInset, bounds.Top + 0.85f),
                applyOpacity(topGlint),
                1f,
                roundCap: true);
        }
    }

    public static void DrawMenuSelectionPill(
        IMacCanvas canvas,
        MacRect rowRect,
        MacTheme theme,
        Func<MacColor, MacColor> applyOpacity)
    {
        float radius = theme.IsLiquidGlass ? 7f : 5f;
        MacCornerRadius corner = new(radius);

        canvas.DrawRoundRect(
            rowRect,
            corner,
            MacLinearGradientBrush.Vertical(
                applyOpacity(theme.AccentLight),
                applyOpacity(theme.AccentColor)),
            squircle: true);
    }

    public static void DrawClearPill(
        IMacCanvas canvas,
        MacRect clearRect,
        MacTheme theme,
        bool isHovered,
        Func<MacColor, MacColor> applyOpacity)
    {
        if (clearRect.IsEmpty)
            return;

        MacColor pillBg = isHovered ? theme.SecondaryLabelColor : theme.TertiaryLabelColor;
        canvas.DrawEllipse(clearRect, new MacSolidBrush(applyOpacity(pillBg)));

        MacColor xColor = theme.IsDark ? MacColor.FromHex("#1C1C1E") : MacColor.White;
        float cx = clearRect.CenterX;
        float cy = clearRect.CenterY;
        float d = Math.Min(clearRect.Width, clearRect.Height) * 0.19f;
        canvas.DrawLine(
            new MacPoint(cx - d, cy - d),
            new MacPoint(cx + d, cy + d),
            applyOpacity(xColor),
            1.35f,
            roundCap: true);
        canvas.DrawLine(
            new MacPoint(cx + d, cy - d),
            new MacPoint(cx - d, cy + d),
            applyOpacity(xColor),
            1.35f,
            roundCap: true);
    }
}

/// <summary>
/// Internal frosted macOS dropdown menu panel hosted inside <see cref="Overlay.MacPopupLayer"/>
/// supporting group headers, checkmarks, checkboxes, icons, scrolling, and keyboard highlighting.
/// </summary>
internal sealed class MacSelectorDropdownPanel : MacElement
{
    private const float VerticalPadding = 5f;
    private const float HorizontalPadding = 5f;
    private const float GroupHeaderHeight = 22f;
    private const float DividerHeight = 7f;

    private readonly List<MacSelectOption> _options = new();
    private readonly List<MacDropdownEntryRow> _rows = new();
    private readonly List<float> _rowTops = new();
    private readonly List<float> _rowHeights = new();
    private readonly MacScrollBar _scrollBar;

    private MacDropdownItemMode _mode = MacDropdownItemMode.SingleCheckmark;
    private int _highlightedOptionIndex = -1;
    private int _selectedOptionIndex = -1;
    private Func<string, bool>? _isCheckedPredicate;
    private float _minWidth = 140f;
    private float _maxHeight = 260f;
    private float _itemRowHeight = 26f;
    private float _contentHeight;
    private float _scrollOffset;
    private string _emptyText = "No items";
    private bool _suppressChildLayoutInvalidation;

    public event Action<int>? ItemActivated;

    public MacSelectorDropdownPanel(MacDropdownItemMode mode = MacDropdownItemMode.SingleCheckmark)
    {
        _mode = mode;
        IsFocusable = false;
        ClipToBounds = false;

        _scrollBar = new MacScrollBar();
        _scrollBar.OffsetChanged += offset =>
        {
            _scrollOffset = offset;
            InvalidateVisual();
        };
        AddChild(_scrollBar);
    }

    public MacDropdownItemMode Mode
    {
        get => _mode;
        set
        {
            if (_mode == value) return;
            _mode = value;
            InvalidateVisual();
        }
    }

    public float MinPanelWidth
    {
        get => _minWidth;
        set
        {
            float clamped = Math.Max(80f, value);
            if (MathHelper.Approximately(_minWidth, clamped)) return;
            _minWidth = clamped;
            InvalidateMeasure();
        }
    }

    public float MaxPanelHeight
    {
        get => _maxHeight;
        set
        {
            float clamped = Math.Max(60f, value);
            if (MathHelper.Approximately(_maxHeight, clamped)) return;
            _maxHeight = clamped;
            InvalidateMeasure();
        }
    }

    public float ItemRowHeight
    {
        get => _itemRowHeight;
        set
        {
            float clamped = Math.Max(22f, value);
            if (MathHelper.Approximately(_itemRowHeight, clamped)) return;
            _itemRowHeight = clamped;
            RebuildRows();
            InvalidateMeasure();
            InvalidateVisual();
        }
    }

    public string EmptyText
    {
        get => _emptyText;
        set
        {
            string next = value ?? string.Empty;
            if (string.Equals(_emptyText, next, StringComparison.Ordinal)) return;
            _emptyText = next;
            InvalidateVisual();
        }
    }

    public int HighlightedOptionIndex
    {
        get => _highlightedOptionIndex;
        set
        {
            int clamped = _options.Count == 0 ? -1 : MathHelper.Clamp(value, -1, _options.Count - 1);
            if (_highlightedOptionIndex == clamped) return;
            _highlightedOptionIndex = clamped;
            EnsureHighlightedVisible();
            InvalidateVisual();
        }
    }

    public int SelectedOptionIndex
    {
        get => _selectedOptionIndex;
        set
        {
            if (_selectedOptionIndex == value) return;
            _selectedOptionIndex = value;
            InvalidateVisual();
        }
    }

    public Func<string, bool>? IsCheckedPredicate
    {
        get => _isCheckedPredicate;
        set
        {
            _isCheckedPredicate = value;
            InvalidateVisual();
        }
    }

    public void SetOptions(IReadOnlyList<MacSelectOption> options)
    {
        _options.Clear();
        if (options != null)
        {
            for (int i = 0; i < options.Count; i++)
            {
                if (options[i] != null)
                    _options.Add(options[i]);
            }
        }

        if (_highlightedOptionIndex >= _options.Count)
            _highlightedOptionIndex = -1;

        RebuildRows();
        ClampScroll();
        InvalidateMeasure();
        InvalidateVisual();
    }

    public void EnsureHighlightedVisible()
    {
        if (_highlightedOptionIndex < 0 || _highlightedOptionIndex >= _options.Count)
            return;

        float viewportH = GetViewportHeight();
        if (viewportH <= 0f)
            return;

        for (int i = 0; i < _rows.Count; i++)
        {
            if (!_rows[i].IsGroupHeader && _rows[i].OptionIndex == _highlightedOptionIndex)
            {
                float rowTop = _rowTops[i];
                float rowBottom = rowTop + _rowHeights[i];

                if (rowTop < _scrollOffset)
                    SetScrollOffset(rowTop);
                else if (rowBottom > _scrollOffset + viewportH)
                    SetScrollOffset(rowBottom - viewportH);
                break;
            }
        }
    }

    private void RebuildRows()
    {
        _rows.Clear();
        _rowTops.Clear();
        _rowHeights.Clear();

        string? lastGroup = null;
        float y = 0f;

        for (int i = 0; i < _options.Count; i++)
        {
            MacSelectOption opt = _options[i];
            if (!string.IsNullOrWhiteSpace(opt.Group) &&
                !string.Equals(opt.Group, lastGroup, StringComparison.Ordinal))
            {
                bool showDivider = _rows.Count > 0;
                float h = GroupHeaderHeight + (showDivider ? DividerHeight : 0f);
                _rows.Add(new MacDropdownEntryRow(true, opt.Group, -1, null, showDivider));
                _rowTops.Add(y);
                _rowHeights.Add(h);
                y += h;
                lastGroup = opt.Group;
            }

            _rows.Add(new MacDropdownEntryRow(false, null, i, opt, false));
            _rowTops.Add(y);
            _rowHeights.Add(_itemRowHeight);
            y += _itemRowHeight;
        }

        _contentHeight = _rows.Count > 0 ? y : _itemRowHeight;
    }

    private float GetViewportHeight()
    {
        if (Bounds.IsEmpty)
            return Math.Min(_maxHeight, _contentHeight + VerticalPadding * 2f) - VerticalPadding * 2f;
        return Math.Max(0f, Bounds.Height - VerticalPadding * 2f);
    }

    private void SetScrollOffset(float value)
    {
        float maxScroll = Math.Max(0f, _contentHeight - GetViewportHeight());
        float clamped = MathHelper.Clamp(value, 0f, maxScroll);
        if (MathHelper.Approximately(_scrollOffset, clamped))
            return;

        _scrollOffset = clamped;
        _scrollBar.Offset = _scrollOffset;
        InvalidateVisual();
    }

    private void ClampScroll()
    {
        float viewportH = GetViewportHeight();
        float maxScroll = Math.Max(0f, _contentHeight - viewportH);
        _scrollOffset = MathHelper.Clamp(_scrollOffset, 0f, maxScroll);
        _scrollBar.ViewportSize = viewportH;
        _scrollBar.ExtentSize = _contentHeight;
        _scrollBar.Offset = _scrollOffset;
    }

    private int HitTestOptionIndex(MacPoint point)
    {
        MacRect inner = GetContentRect();
        if (!inner.Contains(point) || _rows.Count == 0)
            return -1;

        float contentY = point.Y - inner.Y + _scrollOffset;
        for (int i = 0; i < _rows.Count; i++)
        {
            float top = _rowTops[i];
            float bottom = top + _rowHeights[i];
            if (contentY >= top && contentY < bottom)
            {
                MacDropdownEntryRow row = _rows[i];
                if (!row.IsGroupHeader && row.Option != null && row.Option.IsEnabled)
                    return row.OptionIndex;
                return -1;
            }
        }

        return -1;
    }

    private MacRect GetContentRect()
    {
        float rightInset = _scrollBar.CanScroll ? HorizontalPadding + 10f : HorizontalPadding;
        return new MacRect(
            Bounds.X + HorizontalPadding,
            Bounds.Y + VerticalPadding,
            Math.Max(0f, Bounds.Width - HorizontalPadding - rightInset),
            Math.Max(0f, Bounds.Height - VerticalPadding * 2f));
    }

    public override void OnPointerMoved(MacPointerEventArgs e)
    {
        int idx = HitTestOptionIndex(e.Position);
        Cursor = idx >= 0 ? MacCursorType.Hand : MacCursorType.Arrow;
        if (_highlightedOptionIndex != idx)
        {
            _highlightedOptionIndex = idx;
            InvalidateVisual();
        }
    }

    public override void OnPointerExited(MacPointerEventArgs e)
    {
        Cursor = MacCursorType.Arrow;
    }

    public override void OnPointerPressed(MacPointerEventArgs e)
    {
        if (e.Button != MacPointerButton.Left || !IsEnabled)
            return;

        int idx = HitTestOptionIndex(e.Position);
        e.Handled = true;
        if (idx >= 0 && idx < _options.Count && _options[idx].IsEnabled)
        {
            _highlightedOptionIndex = idx;
            ItemActivated?.Invoke(idx);
        }
    }

    public override void OnScrollWheel(MacScrollEventArgs e)
    {
        if (!IsEnabled || !_scrollBar.CanScroll)
            return;

        float before = _scrollOffset;
        SetScrollOffset(_scrollOffset - e.DeltaY * 26f);
        if (!MathHelper.Approximately(before, _scrollOffset))
        {
            _scrollBar.WakeOverlay();
            e.Handled = true;
        }
    }

    protected override MacSize MeasureOverride(MacSize availableSize)
    {
        MacTheme theme = EffectiveTheme;
        MacTextStyle labelStyle = theme.Typography.Body with { FontSize = 13f };
        MacTextStyle groupStyle = theme.Typography.Caption2 with { FontSize = 11f, Weight = MacFontWeight.SemiBold };

        float leftGutter = _mode switch
        {
            MacDropdownItemMode.SingleCheckmark => 22f,
            MacDropdownItemMode.MultiCheckBox => 26f,
            MacDropdownItemMode.AutoComplete => 24f,
            _ => 22f
        };

        float maxRowW = 0f;
        for (int i = 0; i < _rows.Count; i++)
        {
            MacDropdownEntryRow row = _rows[i];
            if (row.IsGroupHeader)
            {
                float gw = MacTextMetrics.MeasureSingleLineWidth(row.GroupTitle ?? string.Empty, groupStyle) + 20f;
                if (gw > maxRowW) maxRowW = gw;
            }
            else if (row.Option != null)
            {
                float iconExtra = row.Option.Icon != MacIconGlyph.None ? 20f : 0f;
                float lw = leftGutter + iconExtra + MacTextMetrics.MeasureSingleLineWidth(row.Option.Label, labelStyle) + 20f;
                if (lw > maxRowW) maxRowW = lw;
            }
        }

        if (_rows.Count == 0 && !string.IsNullOrEmpty(_emptyText))
        {
            maxRowW = MacTextMetrics.MeasureSingleLineWidth(_emptyText, labelStyle) + 24f;
        }

        float desiredW = Math.Max(_minWidth, maxRowW + HorizontalPadding * 2f);
        if (!float.IsInfinity(availableSize.Width))
            desiredW = Math.Min(desiredW, availableSize.Width);

        float desiredH = Math.Min(_maxHeight, _contentHeight + VerticalPadding * 2f);
        if (!float.IsInfinity(availableSize.Height))
            desiredH = Math.Min(desiredH, availableSize.Height);

        _scrollBar.Measure(new MacSize(10f, Math.Max(0f, desiredH - VerticalPadding * 2f)));
        return new MacSize(desiredW, Math.Max(_itemRowHeight + VerticalPadding * 2f, desiredH));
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
            float viewportH = Math.Max(0f, bounds.Height - VerticalPadding * 2f);
            _scrollBar.ViewportSize = viewportH;
            _scrollBar.ExtentSize = _contentHeight;
            ClampScroll();

            if (_scrollBar.CanScroll)
            {
                MacRect barRect = new(bounds.Right - 11f, bounds.Y + VerticalPadding, 10f, viewportH);
                _scrollBar.IsVisible = true;
                if (_scrollBar.IsMeasureDirty)
                    _scrollBar.Measure(barRect.Size);
                _scrollBar.Arrange(barRect);
            }
            else
            {
                _scrollBar.IsVisible = false;
                _scrollBar.Arrange(MacRect.Empty);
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

        MacRect contentRect = GetContentRect();
        if (contentRect.IsEmpty)
            return;

        canvas.Save();
        canvas.ClipRect(new MacRect(Bounds.X + 2f, Bounds.Y + VerticalPadding - 1f, Math.Max(0f, Bounds.Width - 4f), Math.Max(0f, Bounds.Height - VerticalPadding * 2f + 2f)));

        if (_rows.Count == 0)
        {
            MacTextStyle emptyStyle = theme.Typography.GetStyle(
                MacTypographyRole.Subheadline,
                ApplyElementOpacity(theme.TertiaryLabelColor),
                MacTextAlignment.Center) with
            {
                FontSize = 12f,
                VerticalAlignment = MacVerticalAlignment.Center
            };
            canvas.DrawText(_emptyText, contentRect, emptyStyle);
            canvas.Restore();
            return;
        }

        for (int i = 0; i < _rows.Count; i++)
        {
            float rowY = contentRect.Y + _rowTops[i] - _scrollOffset;
            float rowH = _rowHeights[i];
            if (rowY + rowH < contentRect.Top - 2f)
                continue;
            if (rowY > contentRect.Bottom + 2f)
                break;

            MacDropdownEntryRow row = _rows[i];
            if (row.IsGroupHeader)
            {
                float headerY = rowY;
                if (row.ShowDividerAbove)
                {
                    float divY = rowY + DividerHeight * 0.5f;
                    canvas.DrawLine(
                        new MacPoint(contentRect.X + 8f, divY),
                        new MacPoint(contentRect.Right - 8f, divY),
                        ApplyElementOpacity(theme.SeparatorColor),
                        1f,
                        roundCap: false);
                    headerY += DividerHeight;
                }

                MacTextStyle groupStyle = theme.Typography.GetStyle(
                    MacTypographyRole.Caption2,
                    ApplyElementOpacity(theme.SecondaryLabelColor),
                    MacTextAlignment.Start) with
                {
                    FontSize = 11f,
                    Weight = MacFontWeight.SemiBold,
                    VerticalAlignment = MacVerticalAlignment.Center,
                    Trimming = MacTextTrimming.CharacterEllipsis
                };
                canvas.DrawText(
                    row.GroupTitle ?? string.Empty,
                    new MacRect(contentRect.X + 10f, headerY, Math.Max(0f, contentRect.Width - 16f), GroupHeaderHeight),
                    groupStyle);
                continue;
            }

            MacSelectOption opt = row.Option!;
            MacRect rowRect = new(contentRect.X, rowY, contentRect.Width, rowH);
            bool highlighted = row.OptionIndex == _highlightedOptionIndex && opt.IsEnabled;
            float itemAlpha = opt.IsEnabled ? 1f : 0.42f;
            Func<MacColor, MacColor> rowOpacity = c => ApplyElementOpacity(itemAlpha < 0.999f ? c.MultiplyOpacity(itemAlpha) : c);

            if (_mode == MacDropdownItemMode.MultiCheckBox)
            {
                if (highlighted)
                {
                    float r = theme.IsLiquidGlass ? 7f : 5f;
                    canvas.DrawRoundRect(
                        rowRect,
                        new MacCornerRadius(r),
                        new MacSolidBrush(ApplyElementOpacity(theme.AccentSelection)),
                        squircle: true);
                }

                bool isChecked = _isCheckedPredicate != null && _isCheckedPredicate(opt.Value);
                float cbSize = 14.5f;
                MacRect cbRect = new(rowRect.X + 8f, rowRect.Y + (rowRect.Height - cbSize) * 0.5f, cbSize, cbSize);
                MacSelectorChrome.DrawNativeCheckBox(
                    canvas,
                    cbRect,
                    theme,
                    isChecked: isChecked,
                    isIndeterminate: false,
                    isHovered: highlighted,
                    isPressed: false,
                    applyOpacity: rowOpacity);

                float x = cbRect.Right + 8f;
                if (opt.Icon != MacIconGlyph.None)
                {
                    MacRect iconRect = new(x, rowRect.Y + (rowRect.Height - 13.5f) * 0.5f, 13.5f, 13.5f);
                    MacGlyphPaths.DrawGlyph(canvas, opt.Icon, iconRect, rowOpacity(theme.SecondaryLabelColor), 1.55f);
                    x = iconRect.Right + 6f;
                }

                MacTextStyle labelStyle = theme.Typography.GetStyle(
                    MacTypographyRole.Body,
                    rowOpacity(theme.LabelColor),
                    MacTextAlignment.Start) with
                {
                    FontSize = 13f,
                    Weight = isChecked ? MacFontWeight.Medium : MacFontWeight.Regular,
                    VerticalAlignment = MacVerticalAlignment.Center,
                    Trimming = MacTextTrimming.CharacterEllipsis
                };
                canvas.DrawText(opt.Label, new MacRect(x, rowRect.Y, Math.Max(0f, rowRect.Right - x - 8f), rowRect.Height), labelStyle);
            }
            else if (_mode == MacDropdownItemMode.AutoComplete)
            {
                if (highlighted)
                {
                    MacSelectorChrome.DrawMenuSelectionPill(canvas, rowRect, theme, ApplyElementOpacity);
                }

                MacColor fg = highlighted ? theme.AccentForegroundColor : theme.LabelColor;
                MacColor iconColor = highlighted ? theme.AccentForegroundColor.WithOpacity(0.92) : theme.SecondaryLabelColor;

                MacRect searchRect = new(rowRect.X + 9f, rowRect.Y + (rowRect.Height - 12.5f) * 0.5f, 12.5f, 12.5f);
                MacGlyphPaths.DrawGlyph(canvas, MacIconGlyph.Search, searchRect, rowOpacity(iconColor), 1.5f);

                float x = searchRect.Right + 7f;
                MacTextStyle labelStyle = theme.Typography.GetStyle(
                    MacTypographyRole.Body,
                    rowOpacity(fg),
                    MacTextAlignment.Start) with
                {
                    FontSize = 13f,
                    Weight = highlighted ? MacFontWeight.Medium : MacFontWeight.Regular,
                    VerticalAlignment = MacVerticalAlignment.Center,
                    Trimming = MacTextTrimming.CharacterEllipsis
                };
                canvas.DrawText(opt.Label, new MacRect(x, rowRect.Y, Math.Max(0f, rowRect.Right - x - 8f), rowRect.Height), labelStyle);
            }
            else // SingleCheckmark
            {
                if (highlighted)
                {
                    MacSelectorChrome.DrawMenuSelectionPill(canvas, rowRect, theme, ApplyElementOpacity);
                }

                bool isSelected = row.OptionIndex == _selectedOptionIndex;
                MacColor fg = highlighted ? theme.AccentForegroundColor : theme.LabelColor;
                MacColor iconColor = highlighted ? theme.AccentForegroundColor : theme.SecondaryLabelColor;

                if (isSelected)
                {
                    MacRect checkRect = new(rowRect.X + 7f, rowRect.Y + (rowRect.Height - 12f) * 0.5f, 12f, 12f);
                    MacGlyphPaths.DrawGlyph(canvas, MacIconGlyph.Check, checkRect, rowOpacity(fg), 1.85f);
                }

                float x = rowRect.X + 24f;
                if (opt.Icon != MacIconGlyph.None)
                {
                    MacRect iconRect = new(x, rowRect.Y + (rowRect.Height - 14f) * 0.5f, 14f, 14f);
                    MacGlyphPaths.DrawGlyph(canvas, opt.Icon, iconRect, rowOpacity(iconColor), 1.55f);
                    x = iconRect.Right + 6f;
                }

                MacTextStyle labelStyle = theme.Typography.GetStyle(
                    MacTypographyRole.Body,
                    rowOpacity(fg),
                    MacTextAlignment.Start) with
                {
                    FontSize = 13f,
                    Weight = highlighted || isSelected ? MacFontWeight.Medium : MacFontWeight.Regular,
                    VerticalAlignment = MacVerticalAlignment.Center,
                    Trimming = MacTextTrimming.CharacterEllipsis
                };
                canvas.DrawText(opt.Label, new MacRect(x, rowRect.Y, Math.Max(0f, rowRect.Right - x - 8f), rowRect.Height), labelStyle);
            }
        }

        canvas.Restore();
    }
}
