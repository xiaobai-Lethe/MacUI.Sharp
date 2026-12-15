using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Compatibility;
using MacUI.Sharp.Core;
using MacUI.Sharp.Primitives;
using MacUI.Sharp.Theme;

namespace MacUI.Sharp.Controls;

/// <summary>
/// Immutable path segment entry displayed inside a <see cref="MacBreadcrumb"/> navigation bar.
/// </summary>
public sealed record MacBreadcrumbItem(string Id, string Title, MacIconGlyph Icon = MacIconGlyph.None);

/// <summary>
/// Authentic Apple macOS Finder-style path bar breadcrumb control featuring subtle micro-chevron separators,
/// automatic middle overflow collapsing (<c>"…"</c>), optional SF-style segment icons, soft hover pills on
/// clickable ancestors, and bold primary leaf typography.
/// </summary>
public sealed class MacBreadcrumb : MacElement
{
    private const float RowHeight = 26f;
    private const float SegmentHorizontalPadding = 7f;
    private const float IconSize = 13.5f;
    private const float IconTextGap = 5f;
    private const float SeparatorWidth = 14f;
    private const float SeparatorChevronBox = 10f;
    private const string EllipsisGlyph = "\u2026";

    private readonly List<MacBreadcrumbItem> _items = new();
    private readonly List<SegmentLayout> _segments = new();

    private int _maxVisibleItems = 6;
    private bool _showRootIcon = true;
    private bool _showBackground;
    private bool _autoNavigateOnClick = true;
    private bool _overflowExpanded;
    private int _hoveredSegment = -1;
    private int _pressedSegment = -1;
    private int _focusedSegment = -1;

    /// <summary>
    /// Raised when a breadcrumb item is clicked or navigated to via <see cref="NavigateTo"/>.
    /// Passes the selected <see cref="MacBreadcrumbItem"/> and its zero-based index in <see cref="Items"/>.
    /// </summary>
    public event Action<MacBreadcrumbItem, int>? ItemClicked;

    public MacBreadcrumb()
    {
        Padding = new MacThickness(4f, 2f);
        IsFocusable = true;
    }

    public MacBreadcrumb(IEnumerable<MacBreadcrumbItem> items)
        : this()
    {
        SetItems(items);
    }

    /// <summary>
    /// Ordered breadcrumb path items from root (index 0) to current leaf (last index).
    /// </summary>
    public IReadOnlyList<MacBreadcrumbItem> Items => _items;

    /// <summary>
    /// Current active leaf item, or <see langword="null"/> when empty.
    /// </summary>
    public MacBreadcrumbItem? CurrentItem => _items.Count > 0 ? _items[_items.Count - 1] : null;

    /// <summary>
    /// Maximum number of visible path items before middle segments collapse into an interactive <c>"…"</c> overflow pill.
    /// Defaults to 6 (minimum 2).
    /// </summary>
    public int MaxVisibleItems
    {
        get => _maxVisibleItems;
        set
        {
            int clamped = Math.Max(2, value);
            if (_maxVisibleItems == clamped) return;
            _maxVisibleItems = clamped;
            _overflowExpanded = false;
            InvalidateMeasure();
            InvalidateVisual();
        }
    }

    /// <summary>
    /// When <see langword="true"/>, displays an icon on the root segment (defaulting to <see cref="MacIconGlyph.Folder"/>
    /// if the root item specifies <see cref="MacIconGlyph.None"/>).
    /// </summary>
    public bool ShowRootIcon
    {
        get => _showRootIcon;
        set
        {
            if (_showRootIcon == value) return;
            _showRootIcon = value;
            InvalidateMeasure();
            InvalidateVisual();
        }
    }

    /// <summary>
    /// When <see langword="true"/>, wraps the breadcrumb bar in a subtle macOS Finder recessed/Liquid Glass pill container.
    /// </summary>
    public bool ShowBackground
    {
        get => _showBackground;
        set
        {
            if (_showBackground == value) return;
            _showBackground = value;
            InvalidateVisual();
        }
    }

    /// <summary>
    /// When <see langword="true"/> (default), clicking an ancestor segment automatically calls <see cref="NavigateTo"/>
    /// to truncate descendant segments in addition to raising <see cref="ItemClicked"/>.
    /// </summary>
    public bool AutoNavigateOnClick
    {
        get => _autoNavigateOnClick;
        set => _autoNavigateOnClick = value;
    }

    /// <summary>
    /// Indicates whether intermediate segments are currently collapsed behind an overflow ellipsis pill.
    /// </summary>
    public bool HasOverflow => !_overflowExpanded && _items.Count > _maxVisibleItems;

    /// <summary>
    /// Appends a breadcrumb item to the end of the path.
    /// </summary>
    public MacBreadcrumb AddItem(MacBreadcrumbItem item)
    {
        if (item == null)
            throw new ArgumentNullException(nameof(item));

        _items.Add(item);
        _overflowExpanded = false;
        ResetInteractionIndices();
        InvalidateMeasure();
        InvalidateVisual();
        return this;
    }

    /// <summary>
    /// Appends a breadcrumb item with explicit identifier, title, and optional icon.
    /// </summary>
    public MacBreadcrumb AddItem(string id, string title, MacIconGlyph icon = MacIconGlyph.None)
    {
        if (id == null)
            throw new ArgumentNullException(nameof(id));

        return AddItem(new MacBreadcrumbItem(id, title ?? string.Empty, icon));
    }

    /// <summary>
    /// Appends a breadcrumb item using <paramref name="title"/> as both identifier and display label.
    /// </summary>
    public MacBreadcrumb AddItem(string title, MacIconGlyph icon = MacIconGlyph.None)
    {
        string safeTitle = title ?? string.Empty;
        return AddItem(new MacBreadcrumbItem(safeTitle, safeTitle, icon));
    }

    /// <summary>
    /// Replaces all breadcrumb items with the supplied sequence.
    /// </summary>
    public MacBreadcrumb SetItems(IEnumerable<MacBreadcrumbItem> items)
    {
        if (items == null)
            throw new ArgumentNullException(nameof(items));

        _items.Clear();
        foreach (MacBreadcrumbItem item in items)
        {
            if (item != null)
                _items.Add(item);
        }

        _overflowExpanded = false;
        ResetInteractionIndices();
        InvalidateMeasure();
        InvalidateVisual();
        return this;
    }

    /// <summary>
    /// Removes all items from the breadcrumb path.
    /// </summary>
    public void ClearItems()
    {
        if (_items.Count == 0)
            return;

        _items.Clear();
        _overflowExpanded = false;
        ResetInteractionIndices();
        InvalidateMeasure();
        InvalidateVisual();
    }

    /// <summary>
    /// Navigates to the segment at <paramref name="index"/>, truncating any trailing descendant items
    /// and raising <see cref="ItemClicked"/>.
    /// </summary>
    public void NavigateTo(int index)
    {
        if (index < 0 || index >= _items.Count)
            return;

        MacBreadcrumbItem target = _items[index];
        bool truncated = index < _items.Count - 1;
        if (truncated)
        {
            _items.RemoveRange(index + 1, _items.Count - (index + 1));
        }

        _overflowExpanded = false;
        ResetInteractionIndices();
        InvalidateMeasure();
        InvalidateVisual();

        if (truncated)
        {
            ItemClicked?.Invoke(target, index);
        }
    }

    /// <summary>
    /// Expands collapsed overflow segments so all items in <see cref="Items"/> become visible.
    /// </summary>
    public void ExpandOverflow()
    {
        if (_overflowExpanded || _items.Count <= _maxVisibleItems)
            return;

        _overflowExpanded = true;
        ResetInteractionIndices();
        InvalidateMeasure();
        InvalidateVisual();
    }

    private void ResetInteractionIndices()
    {
        _hoveredSegment = -1;
        _pressedSegment = -1;
        _focusedSegment = -1;
    }

    private MacIconGlyph ResolveIcon(int itemIndex, MacBreadcrumbItem item)
    {
        if (itemIndex == 0)
        {
            if (!_showRootIcon)
                return MacIconGlyph.None;

            return item.Icon != MacIconGlyph.None ? item.Icon : MacIconGlyph.Folder;
        }

        return item.Icon;
    }

    private List<SegmentSpec> BuildVisibleSpecs()
    {
        var specs = new List<SegmentSpec>();
        int count = _items.Count;
        if (count == 0)
            return specs;

        if (!HasOverflow)
        {
            for (int i = 0; i < count; i++)
            {
                bool isLeaf = i == count - 1;
                specs.Add(new SegmentSpec(
                    ItemIndex: i,
                    Item: _items[i],
                    IsEllipsis: false,
                    IsLeaf: isLeaf,
                    Icon: ResolveIcon(i, _items[i])));
            }

            return specs;
        }

        // Root segment
        specs.Add(new SegmentSpec(
            ItemIndex: 0,
            Item: _items[0],
            IsEllipsis: false,
            IsLeaf: false,
            Icon: ResolveIcon(0, _items[0])));

        // Interactive overflow ellipsis collapsing intermediate segments
        specs.Add(new SegmentSpec(
            ItemIndex: -1,
            Item: null,
            IsEllipsis: true,
            IsLeaf: false,
            Icon: MacIconGlyph.None));

        // Trailing segments (MaxVisibleItems - 1 items ending at leaf)
        int tailCount = Math.Max(1, _maxVisibleItems - 1);
        int startIndex = Math.Max(1, count - tailCount);
        for (int i = startIndex; i < count; i++)
        {
            bool isLeaf = i == count - 1;
            specs.Add(new SegmentSpec(
                ItemIndex: i,
                Item: _items[i],
                IsEllipsis: false,
                IsLeaf: isLeaf,
                Icon: ResolveIcon(i, _items[i])));
        }

        return specs;
    }

    private static MacTextStyle CreateSegmentTextStyle(MacTheme theme, bool isLeaf, MacColor color) =>
        theme.Typography.Body with
        {
            FontSize = 12.5f,
            Weight = isLeaf ? MacFontWeight.SemiBold : MacFontWeight.Regular,
            Color = color,
            Alignment = MacTextAlignment.Start,
            VerticalAlignment = MacVerticalAlignment.Center,
            Trimming = MacTextTrimming.CharacterEllipsis
        };

    private float MeasureNaturalSegmentWidth(SegmentSpec spec, MacTheme theme)
    {
        if (spec.IsEllipsis)
            return 24f;

        MacTextStyle style = CreateSegmentTextStyle(theme, spec.IsLeaf, theme.LabelColor);
        string title = spec.Item?.Title ?? string.Empty;
        float textW = (float)Math.Ceiling(MacTextMetrics.MeasureSingleLineWidth(title, style));
        float iconW = spec.Icon != MacIconGlyph.None ? IconSize + (textW > 0f ? IconTextGap : 0f) : 0f;
        return Math.Max(22f, (SegmentHorizontalPadding * 2f) + iconW + textW + 2f);
    }

    private void RebuildLayout(MacRect bounds, MacTheme theme)
    {
        _segments.Clear();
        if (bounds.IsEmpty || _items.Count == 0)
            return;

        List<SegmentSpec> specs = BuildVisibleSpecs();
        if (specs.Count == 0)
            return;

        MacRect inner = bounds.Deflate(Padding);
        if (inner.IsEmpty)
            return;

        float[] widths = new float[specs.Count];
        float totalNaturalW = 0f;
        for (int i = 0; i < specs.Count; i++)
        {
            widths[i] = MeasureNaturalSegmentWidth(specs[i], theme);
            totalNaturalW += widths[i];
            if (i > 0)
                totalNaturalW += SeparatorWidth;
        }

        // Proportionally compress non-ellipsis segments if constrained horizontally
        if (totalNaturalW > inner.Width && inner.Width > 0f)
        {
            float separatorTotal = Math.Max(0, specs.Count - 1) * SeparatorWidth;
            float fixedEllipsisW = 0f;
            float shrinkableW = 0f;

            for (int i = 0; i < specs.Count; i++)
            {
                if (specs[i].IsEllipsis)
                    fixedEllipsisW += widths[i];
                else
                    shrinkableW += widths[i];
            }

            float availForShrinkable = Math.Max(0f, inner.Width - separatorTotal - fixedEllipsisW);
            if (shrinkableW > 0.01f && availForShrinkable < shrinkableW)
            {
                float ratio = availForShrinkable / shrinkableW;
                for (int i = 0; i < specs.Count; i++)
                {
                    if (specs[i].IsEllipsis)
                        continue;

                    widths[i] *= ratio;
                }
            }
        }

        float segHeight = Math.Min(RowHeight, inner.Height);
        float segY = inner.Y + (inner.Height - segHeight) * 0.5f;
        float cursorX = inner.X;

        for (int i = 0; i < specs.Count; i++)
        {
            MacRect sepRect = MacRect.Empty;
            if (i > 0)
            {
                sepRect = new MacRect(cursorX, segY, SeparatorWidth, segHeight);
                cursorX += SeparatorWidth;
            }

            float remaining = Math.Max(0f, inner.Right - cursorX);
            float w = Math.Min(widths[i], remaining);
            MacRect segRect = new MacRect(cursorX, segY, w, segHeight);
            cursorX += w;

            _segments.Add(new SegmentLayout(specs[i], segRect, sepRect));
        }
    }

    private int HitTestSegment(MacPoint point)
    {
        for (int i = 0; i < _segments.Count; i++)
        {
            if (_segments[i].Bounds.Contains(point))
                return i;
        }

        return -1;
    }

    private bool IsSegmentClickable(int segmentIndex)
    {
        if (segmentIndex < 0 || segmentIndex >= _segments.Count)
            return false;

        SegmentSpec spec = _segments[segmentIndex].Spec;
        return spec.IsEllipsis || !spec.IsLeaf;
    }

    private void ActivateSegment(int segmentIndex)
    {
        if (!IsEnabled || !IsSegmentClickable(segmentIndex))
            return;

        SegmentSpec spec = _segments[segmentIndex].Spec;
        if (spec.IsEllipsis)
        {
            ExpandOverflow();
            return;
        }

        if (spec.ItemIndex >= 0 && spec.ItemIndex < _items.Count)
        {
            MacBreadcrumbItem item = _items[spec.ItemIndex];
            if (_autoNavigateOnClick)
            {
                NavigateTo(spec.ItemIndex);
            }
            else
            {
                ItemClicked?.Invoke(item, spec.ItemIndex);
            }
        }
    }

    public override void OnPointerMoved(MacPointerEventArgs e)
    {
        if (_segments.Count == 0 && !Bounds.IsEmpty)
            RebuildLayout(Bounds, EffectiveTheme);

        int hit = HitTestSegment(e.Position);
        bool clickable = IsEnabled && IsSegmentClickable(hit);
        Cursor = clickable ? MacCursorType.Hand : MacCursorType.Arrow;

        int nextHovered = clickable ? hit : -1;
        if (_hoveredSegment != nextHovered)
        {
            _hoveredSegment = nextHovered;
            InvalidateVisual();
        }
    }

    public override void OnPointerExited(MacPointerEventArgs e)
    {
        Cursor = MacCursorType.Arrow;
        if (_hoveredSegment != -1 || _pressedSegment != -1)
        {
            _hoveredSegment = -1;
            _pressedSegment = -1;
            InvalidateVisual();
        }
    }

    public override void OnPointerPressed(MacPointerEventArgs e)
    {
        if (e.Button != MacPointerButton.Left || !IsEnabled)
            return;

        if (_segments.Count == 0 && !Bounds.IsEmpty)
            RebuildLayout(Bounds, EffectiveTheme);

        int hit = HitTestSegment(e.Position);
        if (IsSegmentClickable(hit))
        {
            _pressedSegment = hit;
            _focusedSegment = hit;
            e.Handled = true;
            InvalidateVisual();
        }
    }

    public override void OnPointerReleased(MacPointerEventArgs e)
    {
        if (_pressedSegment < 0)
            return;

        int pressed = _pressedSegment;
        _pressedSegment = -1;
        e.Handled = true;
        InvalidateVisual();

        if (!IsEnabled)
            return;

        int released = HitTestSegment(e.Position);
        if (released == pressed && IsSegmentClickable(pressed))
        {
            ActivateSegment(pressed);
        }
    }

    public override void OnKeyDown(MacKeyEventArgs e)
    {
        if (!IsEnabled || _segments.Count == 0)
            return;

        int clickableCount = 0;
        for (int i = 0; i < _segments.Count; i++)
        {
            if (IsSegmentClickable(i))
                clickableCount++;
        }

        if (clickableCount == 0)
            return;

        switch (e.Key)
        {
            case MacKey.Left:
            {
                int next = _focusedSegment <= 0 ? _segments.Count - 1 : _focusedSegment - 1;
                while (next >= 0 && !IsSegmentClickable(next))
                    next--;
                if (next < 0)
                {
                    for (int i = _segments.Count - 1; i >= 0; i--)
                    {
                        if (IsSegmentClickable(i))
                        {
                            next = i;
                            break;
                        }
                    }
                }
                _focusedSegment = next;
                e.Handled = true;
                InvalidateVisual();
                break;
            }

            case MacKey.Right:
            {
                int next = _focusedSegment < 0 ? 0 : _focusedSegment + 1;
                while (next < _segments.Count && !IsSegmentClickable(next))
                    next++;
                if (next >= _segments.Count)
                {
                    for (int i = 0; i < _segments.Count; i++)
                    {
                        if (IsSegmentClickable(i))
                        {
                            next = i;
                            break;
                        }
                    }
                }
                _focusedSegment = next;
                e.Handled = true;
                InvalidateVisual();
                break;
            }

            case MacKey.Enter:
            case MacKey.Space:
            {
                int target = IsSegmentClickable(_focusedSegment) ? _focusedSegment : 0;
                if (IsSegmentClickable(target))
                {
                    e.Handled = true;
                    ActivateSegment(target);
                }
                break;
            }
        }
    }

    protected override MacSize MeasureOverride(MacSize availableSize)
    {
        MacTheme theme = EffectiveTheme;
        List<SegmentSpec> specs = BuildVisibleSpecs();

        float totalW = 0f;
        for (int i = 0; i < specs.Count; i++)
        {
            totalW += MeasureNaturalSegmentWidth(specs[i], theme);
            if (i > 0)
                totalW += SeparatorWidth;
        }

        float desiredW = totalW + Padding.Horizontal;
        if (!float.IsInfinity(availableSize.Width) && desiredW > availableSize.Width)
        {
            desiredW = availableSize.Width;
        }

        float desiredH = RowHeight + Padding.Vertical;
        return new MacSize(Math.Max(Padding.Horizontal, desiredW), desiredH);
    }

    protected override void ArrangeOverride(MacRect bounds)
    {
        RebuildLayout(bounds, EffectiveTheme);
    }

    protected override void OnRender(IMacCanvas canvas)
    {
        if (Bounds.IsEmpty)
            return;

        MacTheme theme = EffectiveTheme;
        RebuildLayout(Bounds, theme);

        // Optional Finder path bar recessed / Liquid Glass shell
        if (_showBackground)
        {
            float barRadius = theme.IsLiquidGlass ? Bounds.Height * 0.5f : 8f;
            MacCornerRadius barCorner = new(barRadius);

            if (theme.IsLiquidGlass)
            {
                MacBackdropBlurStyle pillGlass = new(
                    BlurRadius: 18f,
                    TintColor: ApplyElementOpacity(theme.IsDark
                        ? MacColor.FromRgba(255, 255, 255, 0.07)
                        : MacColor.FromRgba(255, 255, 255, 0.65)),
                    SpecularBorderColor: ApplyElementOpacity(theme.IsDark
                        ? MacColor.FromRgba(255, 255, 255, 0.20)
                        : MacColor.FromRgba(255, 255, 255, 0.85)),
                    BorderThickness: 0.9f,
                    NoiseOpacity: 0.015f,
                    TopSpecularHighlight: ApplyElementOpacity(MacColor.FromRgba(255, 255, 255, theme.IsDark ? 0.26 : 0.90)));
                canvas.DrawBackdropBlur(Bounds, barCorner, pillGlass, squircle: !theme.IsLiquidGlass);
                canvas.DrawRoundRect(
                    Bounds,
                    barCorner,
                    fill: null,
                    stroke: ApplyElementOpacity(theme.BorderLow),
                    strokeWidth: 0.85f,
                    squircle: !theme.IsLiquidGlass);
            }
            else
            {
                MacColor barBg = theme.IsDark
                    ? MacColor.FromRgba(255, 255, 255, 0.055)
                    : MacColor.FromRgba(0, 0, 0, 0.04);
                canvas.DrawRoundRect(
                    Bounds,
                    barCorner,
                    new MacSolidBrush(ApplyElementOpacity(barBg)),
                    stroke: ApplyElementOpacity(theme.BorderLow),
                    strokeWidth: 0.85f,
                    squircle: true);
            }
        }

        if (_segments.Count == 0)
            return;

        float pillRadius = theme.IsLiquidGlass ? 8f : 6f;
        MacCornerRadius pillCorner = new(pillRadius);
        MacColor sepColor = ApplyElementOpacity(theme.TertiaryLabelColor);

        for (int i = 0; i < _segments.Count; i++)
        {
            SegmentLayout seg = _segments[i];

            // Subtle micro-chevron '>' separator preceding this segment
            if (!seg.SeparatorBounds.IsEmpty)
            {
                MacRect chevronRect = new(
                    seg.SeparatorBounds.CenterX - SeparatorChevronBox * 0.5f,
                    seg.SeparatorBounds.CenterY - SeparatorChevronBox * 0.5f,
                    SeparatorChevronBox,
                    SeparatorChevronBox);
                MacButtonChrome.DrawChevron(canvas, chevronRect, MacChevronDirection.Right, sepColor, strokeWidth: 1.35f);
            }

            if (seg.Bounds.IsEmpty)
                continue;

            bool clickable = IsSegmentClickable(i);
            bool hovered = clickable && _hoveredSegment == i && IsEnabled;
            bool pressed = clickable && _pressedSegment == i && IsEnabled;
            bool focused = clickable && IsFocused && IsEnabled && _focusedSegment == i;

            if (focused)
            {
                MacButtonChrome.DrawFocusRing(
                    canvas,
                    seg.Bounds,
                    pillRadius,
                    ApplyElementOpacity(theme.FocusRingColor),
                    squircle: true);
            }

            if (hovered || pressed)
            {
                MacButtonChrome.DrawSoftHoverPill(
                    canvas,
                    seg.Bounds,
                    pillCorner,
                    theme,
                    hovered,
                    pressed,
                    ApplyElementOpacity,
                    squircle: true);
            }

            if (seg.Spec.IsEllipsis)
            {
                MacColor dotsColor = ApplyElementOpacity(hovered || pressed ? theme.LabelColor : theme.SecondaryLabelColor);
                MacTextStyle dotsStyle = theme.Typography.Body with
                {
                    FontSize = 13f,
                    Weight = MacFontWeight.SemiBold,
                    Color = dotsColor,
                    Alignment = MacTextAlignment.Center,
                    VerticalAlignment = MacVerticalAlignment.Center,
                    Trimming = MacTextTrimming.None
                };
                canvas.DrawText(EllipsisGlyph, seg.Bounds, dotsStyle);
                continue;
            }

            MacColor fgColor = seg.Spec.IsLeaf
                ? theme.LabelColor
                : hovered || pressed
                    ? theme.LabelColor
                    : theme.SecondaryLabelColor;

            MacColor effectiveFg = ApplyElementOpacity(fgColor);
            float contentX = seg.Bounds.X + SegmentHorizontalPadding;

            if (seg.Spec.Icon != MacIconGlyph.None && contentX + IconSize <= seg.Bounds.Right - 2f)
            {
                MacColor iconColor = seg.Spec.Icon == MacIconGlyph.Folder && seg.Spec.ItemIndex == 0
                    ? ApplyElementOpacity(hovered || pressed || seg.Spec.IsLeaf
                        ? theme.AccentColor
                        : theme.AccentColor.MultiplyOpacity(0.84))
                    : effectiveFg;

                MacRect iconRect = new(
                    contentX,
                    seg.Bounds.CenterY - IconSize * 0.5f,
                    IconSize,
                    IconSize);
                MacGlyphPaths.DrawGlyph(canvas, seg.Spec.Icon, iconRect, iconColor, strokeWidth: 1.55f);
                contentX = iconRect.Right + IconTextGap;
            }

            float textW = Math.Max(0f, seg.Bounds.Right - SegmentHorizontalPadding - contentX);
            if (textW > 0.5f && seg.Spec.Item != null && !string.IsNullOrEmpty(seg.Spec.Item.Title))
            {
                MacTextStyle style = CreateSegmentTextStyle(theme, seg.Spec.IsLeaf, effectiveFg);
                MacRect textRect = new(contentX, seg.Bounds.Y, textW, seg.Bounds.Height);
                canvas.DrawText(seg.Spec.Item.Title, textRect, style);
            }
        }
    }

    private readonly record struct SegmentSpec(
        int ItemIndex,
        MacBreadcrumbItem? Item,
        bool IsEllipsis,
        bool IsLeaf,
        MacIconGlyph Icon);

    private readonly record struct SegmentLayout(
        SegmentSpec Spec,
        MacRect Bounds,
        MacRect SeparatorBounds);

    public override MacAccessibilityRole GetAccessibilityRole() => MacAccessibilityRole.List;

    public override string GetAccessibilityName()
    {
        if (!string.IsNullOrWhiteSpace(AccessibilityName))
            return AccessibilityName!;
        if (!string.IsNullOrWhiteSpace(Name))
            return Name!;
        return "Breadcrumb";
    }

    public override string? GetAccessibilityValue()
    {
        if (_items.Count == 0)
            return null;

        var parts = new string[_items.Count];
        for (int i = 0; i < _items.Count; i++)
            parts[i] = _items[i].Title;

        return string.Join(" / ", parts);
    }
}
