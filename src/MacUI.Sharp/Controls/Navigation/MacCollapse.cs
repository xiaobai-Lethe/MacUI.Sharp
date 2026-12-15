using System.Globalization;
using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Animation;
using MacUI.Sharp.Compatibility;
using MacUI.Sharp.Core;
using MacUI.Sharp.Primitives;
using MacUI.Sharp.Theme;

namespace MacUI.Sharp.Controls;

/// <summary>
/// Individual collapsible section hosted inside a <see cref="MacCollapse"/> grouped container.
/// Owns an RK4 <see cref="SpringAnimation"/> driving its chevron rotation and clipped content reveal.
/// </summary>
public sealed class MacCollapseItem
{
    private string _title;
    private string? _subtitle;
    private bool _isExpanded;
    private MacIconGlyph _icon;

    internal MacCollapse? Owner { get; set; }
    internal MacRect HeaderRect { get; set; } = MacRect.Empty;
    internal MacRect BodyClipRect { get; set; } = MacRect.Empty;
    internal float FullContentHeight { get; set; }
    internal float AnimatedBodyHeight { get; set; }

    public MacCollapseItem(
        string id,
        string title,
        MacElement content,
        string? subtitle = null,
        bool isExpanded = false,
        MacIconGlyph icon = MacIconGlyph.None)
    {
        if (id == null)
            throw new ArgumentNullException(nameof(id));
        if (content == null)
            throw new ArgumentNullException(nameof(content));

        Id = id;
        _title = title ?? string.Empty;
        _subtitle = subtitle;
        Content = content;
        _isExpanded = isExpanded;
        _icon = icon;
        ExpandSpring = new SpringAnimation(MacSprings.Snappy, isExpanded ? 1.0 : 0.0);
    }

    public string Id { get; }

    public string Title
    {
        get => _title;
        set
        {
            string next = value ?? string.Empty;
            if (string.Equals(_title, next, StringComparison.Ordinal)) return;
            _title = next;
            Owner?.NotifyItemChanged();
        }
    }

    public string? Subtitle
    {
        get => _subtitle;
        set
        {
            if (string.Equals(_subtitle, value, StringComparison.Ordinal)) return;
            _subtitle = value;
            Owner?.NotifyItemChanged();
        }
    }

    public MacElement Content { get; }

    public bool IsExpanded
    {
        get => _isExpanded;
        set
        {
            if (Owner != null)
            {
                Owner.SetItemExpanded(this, value);
                return;
            }

            if (_isExpanded == value) return;
            _isExpanded = value;
            ExpandSpring.SetTarget(_isExpanded ? 1.0 : 0.0);
        }
    }

    public MacIconGlyph Icon
    {
        get => _icon;
        set
        {
            if (_icon == value) return;
            _icon = value;
            Owner?.NotifyItemChanged();
        }
    }

    /// <summary>
    /// RK4 spring physics animation driving disclosure chevron rotation and body reveal height in <c>[0, 1]</c>.
    /// </summary>
    public SpringAnimation ExpandSpring { get; }

    internal void SetExpandedDirect(bool expanded)
    {
        _isExpanded = expanded;
        ExpandSpring.SetTarget(expanded ? 1.0 : 0.0);
    }
}

/// <summary>
/// Authentic Apple macOS grouped Settings collapse / accordion control inspired by AntdUI <c>Collapse</c>
/// and macOS Sequoia / Liquid Glass grouped disclosure cards. Supports multi-expand or strict
/// <see cref="Accordion"/> mode, optional card borders, hairline row dividers, RK4 spring-animated
/// rotating chevrons, and smoothly clipped content height reveals.
/// </summary>
public sealed class MacCollapse : MacElement
{
    private const float HeaderHorizontalPadding = 14f;
    private const float HeaderHeightSingleLine = 42f;
    private const float HeaderHeightWithSubtitle = 54f;
    private const float LeadingIconSize = 15f;
    private const float LeadingIconGap = 9f;
    private const float ChevronBoxSize = 14f;
    private const float ChevronGap = 8f;

    private readonly List<MacCollapseItem> _items = new();

    private bool _accordion;
    private bool _bordered = true;
    private MacThickness _contentPadding = new(14f, 10f, 14f, 14f);
    private int _hoveredIndex = -1;
    private int _pressedIndex = -1;
    private int _focusedIndex = -1;

    /// <summary>
    /// Raised whenever an item's expanded state changes, supplying the item's <see cref="MacCollapseItem.Id"/>
    /// and its new <see cref="MacCollapseItem.IsExpanded"/> value.
    /// </summary>
    public event Action<string, bool>? ItemExpandedChanged;

    public MacCollapse()
    {
        IsFocusable = true;
    }

    public MacCollapse(bool accordion, bool bordered = true)
        : this()
    {
        _accordion = accordion;
        _bordered = bordered;
    }

    /// <summary>
    /// Ordered collapsible sections contained in this group.
    /// </summary>
    public IReadOnlyList<MacCollapseItem> Items => _items;

    /// <summary>
    /// When <see langword="true"/>, expanding one item smoothly collapses any currently expanded sibling items.
    /// </summary>
    public bool Accordion
    {
        get => _accordion;
        set
        {
            if (_accordion == value) return;
            _accordion = value;
            if (_accordion)
            {
                EnforceAccordionSingleExpanded();
            }
        }
    }

    /// <summary>
    /// When <see langword="true"/> (default), renders the items inside an elevated macOS Squircle card
    /// (or Liquid Glass surface). When <see langword="false"/>, renders a clean borderless grouped list.
    /// </summary>
    public bool Bordered
    {
        get => _bordered;
        set
        {
            if (_bordered == value) return;
            _bordered = value;
            InvalidateVisual();
        }
    }

    /// <summary>
    /// Inner padding applied around each section's revealed <see cref="MacCollapseItem.Content"/>.
    /// </summary>
    public MacThickness ContentPadding
    {
        get => _contentPadding;
        set
        {
            if (_contentPadding == value) return;
            _contentPadding = value;
            InvalidateMeasure();
            InvalidateVisual();
        }
    }

    /// <summary>
    /// Creates and appends a new collapsible item to the group.
    /// </summary>
    public MacCollapse AddItem(
        string id,
        string title,
        MacElement content,
        string? subtitle = null,
        bool expanded = false,
        MacIconGlyph icon = MacIconGlyph.None)
    {
        var item = new MacCollapseItem(id, title, content, subtitle, expanded, icon);
        return AddItem(item);
    }

    /// <summary>
    /// Appends an existing <see cref="MacCollapseItem"/> to the group.
    /// </summary>
    public MacCollapse AddItem(MacCollapseItem item)
    {
        if (item == null)
            throw new ArgumentNullException(nameof(item));

        if (_accordion && item.IsExpanded)
        {
            for (int i = 0; i < _items.Count; i++)
            {
                if (_items[i].IsExpanded)
                {
                    _items[i].SetExpandedDirect(false);
                }
            }
        }

        item.Owner = this;
        _items.Add(item);
        AddChild(item.Content);
        InvalidateMeasure();
        InvalidateVisual();
        return this;
    }

    /// <summary>
    /// Removes the item matching <paramref name="id"/> from the group.
    /// </summary>
    public bool RemoveItem(string id)
    {
        MacCollapseItem? item = FindItem(id);
        if (item == null)
            return false;

        _items.Remove(item);
        item.Owner = null;
        RemoveChild(item.Content);
        _hoveredIndex = -1;
        _pressedIndex = -1;
        if (_focusedIndex >= _items.Count)
            _focusedIndex = _items.Count - 1;

        InvalidateMeasure();
        InvalidateVisual();
        return true;
    }

    /// <summary>
    /// Removes all items and their content children from the group.
    /// </summary>
    public void ClearItems()
    {
        if (_items.Count == 0)
            return;

        for (int i = 0; i < _items.Count; i++)
        {
            _items[i].Owner = null;
            RemoveChild(_items[i].Content);
        }

        _items.Clear();
        _hoveredIndex = -1;
        _pressedIndex = -1;
        _focusedIndex = -1;
        InvalidateMeasure();
        InvalidateVisual();
    }

    /// <summary>
    /// Smoothly expands the item with identifier <paramref name="id"/>.
    /// In <see cref="Accordion"/> mode, collapses any other currently expanded siblings.
    /// </summary>
    public void Expand(string id)
    {
        MacCollapseItem? item = FindItem(id);
        if (item != null)
            SetItemExpanded(item, true);
    }

    /// <summary>
    /// Smoothly collapses the item with identifier <paramref name="id"/>.
    /// </summary>
    public void Collapse(string id)
    {
        MacCollapseItem? item = FindItem(id);
        if (item != null)
            SetItemExpanded(item, false);
    }

    /// <summary>
    /// Toggles the expanded state of the item with identifier <paramref name="id"/>.
    /// </summary>
    public void Toggle(string id)
    {
        MacCollapseItem? item = FindItem(id);
        if (item != null)
            SetItemExpanded(item, !item.IsExpanded);
    }

    /// <summary>
    /// Expands all items (or the first item if <see cref="Accordion"/> mode is active and none is currently open).
    /// </summary>
    public void ExpandAll()
    {
        if (_items.Count == 0)
            return;

        if (_accordion)
        {
            for (int i = 0; i < _items.Count; i++)
            {
                if (_items[i].IsExpanded)
                    return;
            }

            SetItemExpanded(_items[0], true);
            return;
        }

        List<string>? changedIds = null;
        for (int i = 0; i < _items.Count; i++)
        {
            if (!_items[i].IsExpanded)
            {
                _items[i].SetExpandedDirect(true);
                changedIds ??= new List<string>();
                changedIds.Add(_items[i].Id);
            }
        }

        if (changedIds != null)
        {
            InvalidateMeasure();
            InvalidateVisual();
            for (int i = 0; i < changedIds.Count; i++)
                ItemExpandedChanged?.Invoke(changedIds[i], true);
        }
    }

    /// <summary>
    /// Collapses every currently expanded item smoothly.
    /// </summary>
    public void CollapseAll()
    {
        List<string>? changedIds = null;
        for (int i = 0; i < _items.Count; i++)
        {
            if (_items[i].IsExpanded)
            {
                _items[i].SetExpandedDirect(false);
                changedIds ??= new List<string>();
                changedIds.Add(_items[i].Id);
            }
        }

        if (changedIds != null)
        {
            InvalidateMeasure();
            InvalidateVisual();
            for (int i = 0; i < changedIds.Count; i++)
                ItemExpandedChanged?.Invoke(changedIds[i], false);
        }
    }

    /// <summary>
    /// Immediately snaps all item spring animations to their target expanded/collapsed positions.
    /// </summary>
    public void SnapAnimations()
    {
        for (int i = 0; i < _items.Count; i++)
        {
            _items[i].ExpandSpring.SnapTo(_items[i].IsExpanded ? 1.0 : 0.0);
        }

        InvalidateMeasure();
        InvalidateVisual();
    }

    internal void NotifyItemChanged()
    {
        InvalidateMeasure();
        InvalidateVisual();
    }

    internal void SetItemExpanded(MacCollapseItem target, bool expanded)
    {
        if (target.IsExpanded == expanded)
            return;

        List<string>? collapsedSiblings = null;
        if (expanded && _accordion)
        {
            for (int i = 0; i < _items.Count; i++)
            {
                MacCollapseItem sibling = _items[i];
                if (!ReferenceEquals(sibling, target) && sibling.IsExpanded)
                {
                    sibling.SetExpandedDirect(false);
                    collapsedSiblings ??= new List<string>();
                    collapsedSiblings.Add(sibling.Id);
                }
            }
        }

        target.SetExpandedDirect(expanded);
        InvalidateMeasure();
        InvalidateVisual();

        if (collapsedSiblings != null)
        {
            for (int i = 0; i < collapsedSiblings.Count; i++)
                ItemExpandedChanged?.Invoke(collapsedSiblings[i], false);
        }

        ItemExpandedChanged?.Invoke(target.Id, expanded);
    }

    private void EnforceAccordionSingleExpanded()
    {
        bool seenExpanded = false;
        List<string>? collapsedIds = null;

        for (int i = 0; i < _items.Count; i++)
        {
            if (!_items[i].IsExpanded)
                continue;

            if (!seenExpanded)
            {
                seenExpanded = true;
            }
            else
            {
                _items[i].SetExpandedDirect(false);
                collapsedIds ??= new List<string>();
                collapsedIds.Add(_items[i].Id);
            }
        }

        if (collapsedIds != null)
        {
            InvalidateMeasure();
            InvalidateVisual();
            for (int i = 0; i < collapsedIds.Count; i++)
                ItemExpandedChanged?.Invoke(collapsedIds[i], false);
        }
    }

    private MacCollapseItem? FindItem(string id)
    {
        if (id == null)
            return null;

        for (int i = 0; i < _items.Count; i++)
        {
            if (string.Equals(_items[i].Id, id, StringComparison.Ordinal))
                return _items[i];
        }

        return null;
    }

    private static float ComputeHeaderHeight(MacCollapseItem item) =>
        string.IsNullOrWhiteSpace(item.Subtitle) ? HeaderHeightSingleLine : HeaderHeightWithSubtitle;

    private int HitTestHeader(MacPoint point)
    {
        for (int i = 0; i < _items.Count; i++)
        {
            if (_items[i].HeaderRect.Contains(point))
                return i;
        }

        return -1;
    }

    protected override MacElement? HitTestCore(MacPoint localPoint)
    {
        if (!IsVisible || !IsHitTestVisible || Bounds.IsEmpty || !Bounds.Contains(localPoint))
            return null;

        for (int i = 0; i < _items.Count; i++)
        {
            MacCollapseItem item = _items[i];
            if (item.HeaderRect.Contains(localPoint))
                return this;

            if (item.Content.IsVisible && item.ExpandSpring.Value > 0.02 && item.BodyClipRect.Contains(localPoint))
            {
                MacElement? hit = item.Content.HitTest(localPoint);
                if (hit != null)
                    return hit;
            }
        }

        return this;
    }

    public override void OnPointerMoved(MacPointerEventArgs e)
    {
        int hit = HitTestHeader(e.Position);
        bool overHeader = hit >= 0 && IsEnabled;
        Cursor = overHeader ? MacCursorType.Hand : MacCursorType.Arrow;

        int nextHover = overHeader ? hit : -1;
        if (_hoveredIndex != nextHover)
        {
            _hoveredIndex = nextHover;
            InvalidateVisual();
        }
    }

    public override void OnPointerExited(MacPointerEventArgs e)
    {
        Cursor = MacCursorType.Arrow;
        if (_hoveredIndex != -1 || _pressedIndex != -1)
        {
            _hoveredIndex = -1;
            _pressedIndex = -1;
            InvalidateVisual();
        }
    }

    public override void OnPointerPressed(MacPointerEventArgs e)
    {
        if (e.Button != MacPointerButton.Left || !IsEnabled)
            return;

        int hit = HitTestHeader(e.Position);
        if (hit >= 0)
        {
            _pressedIndex = hit;
            _focusedIndex = hit;
            e.Handled = true;
            InvalidateVisual();
        }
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

        int released = HitTestHeader(e.Position);
        if (released == pressed)
        {
            Toggle(_items[pressed].Id);
        }
    }

    public override void OnKeyDown(MacKeyEventArgs e)
    {
        if (!IsEnabled || _items.Count == 0)
            return;

        int current = _focusedIndex >= 0 && _focusedIndex < _items.Count ? _focusedIndex : 0;

        switch (e.Key)
        {
            case MacKey.Down:
                _focusedIndex = (current + 1) % _items.Count;
                e.Handled = true;
                InvalidateVisual();
                break;

            case MacKey.Up:
                _focusedIndex = (current - 1 + _items.Count) % _items.Count;
                e.Handled = true;
                InvalidateVisual();
                break;

            case MacKey.Home:
                _focusedIndex = 0;
                e.Handled = true;
                InvalidateVisual();
                break;

            case MacKey.End:
                _focusedIndex = _items.Count - 1;
                e.Handled = true;
                InvalidateVisual();
                break;

            case MacKey.Space:
            case MacKey.Enter:
                _focusedIndex = current;
                Toggle(_items[current].Id);
                e.Handled = true;
                break;

            case MacKey.Right:
                _focusedIndex = current;
                Expand(_items[current].Id);
                e.Handled = true;
                break;

            case MacKey.Left:
                _focusedIndex = current;
                Collapse(_items[current].Id);
                e.Handled = true;
                break;
        }
    }

    public override bool HasActiveAnimation
    {
        get
        {
            for (int i = 0; i < _items.Count; i++)
            {
                if (!_items[i].ExpandSpring.IsSettled)
                    return true;
            }
            return base.HasActiveAnimation;
        }
    }

    public override void OnAnimationTick(double deltaTime)
    {
        bool anyStepped = false;
        for (int i = 0; i < _items.Count; i++)
        {
            if (!_items[i].ExpandSpring.IsSettled)
            {
                _items[i].ExpandSpring.Step(deltaTime);
                anyStepped = true;
            }
        }

        if (anyStepped)
        {
            InvalidateMeasure();
            InvalidateVisual();
        }
    }

    protected override MacSize MeasureOverride(MacSize availableSize)
    {
        MacTheme theme = EffectiveTheme;
        MacSize innerAvail = availableSize.Deflate(Padding);

        if (_items.Count == 0)
            return new MacSize(Padding.Horizontal, Padding.Vertical);

        float maxDesiredW = 0f;
        float totalH = 0f;

        MacTextStyle titleStyle = theme.Typography.Headline with
        {
            FontSize = 13.5f,
            Weight = MacFontWeight.SemiBold
        };
        MacTextStyle subStyle = theme.Typography.Subheadline with
        {
            FontSize = 11.5f
        };

        float contentAvailW = float.IsInfinity(innerAvail.Width)
            ? float.PositiveInfinity
            : Math.Max(0f, innerAvail.Width - _contentPadding.Horizontal);

        for (int i = 0; i < _items.Count; i++)
        {
            MacCollapseItem item = _items[i];
            float headerH = ComputeHeaderHeight(item);

            float textW = MacTextMetrics.MeasureSingleLineWidth(item.Title, titleStyle);
            if (!string.IsNullOrWhiteSpace(item.Subtitle))
            {
                float subW = MacTextMetrics.MeasureSingleLineWidth(item.Subtitle!, subStyle);
                if (subW > textW)
                    textW = subW;
            }

            float iconAllowance = item.Icon != MacIconGlyph.None ? LeadingIconSize + LeadingIconGap : 0f;
            float headerMinW = (HeaderHorizontalPadding * 2f) + iconAllowance + textW + ChevronGap + ChevronBoxSize;
            if (headerMinW > maxDesiredW)
                maxDesiredW = headerMinW;

            float fullBodyH = 0f;
            if (item.Content.IsVisible)
            {
                MacSize measured = item.Content.Measure(new MacSize(contentAvailW, float.PositiveInfinity));
                float contentW = measured.Width + _contentPadding.Horizontal;
                if (contentW > maxDesiredW)
                    maxDesiredW = contentW;

                fullBodyH = measured.Height + _contentPadding.Vertical;
            }

            item.FullContentHeight = fullBodyH;
            float progress = (float)MathHelper.Clamp(item.ExpandSpring.Value, 0.0, 1.0);
            item.AnimatedBodyHeight = fullBodyH * progress;

            totalH += headerH + item.AnimatedBodyHeight;
        }

        if (!float.IsInfinity(innerAvail.Width) && innerAvail.Width > maxDesiredW)
            maxDesiredW = innerAvail.Width;

        return new MacSize(maxDesiredW + Padding.Horizontal, totalH + Padding.Vertical);
    }

    protected override void ArrangeOverride(MacRect bounds)
    {
        MacRect inner = bounds.Deflate(Padding);
        float cursorY = inner.Y;
        float contentW = Math.Max(0f, inner.Width - _contentPadding.Horizontal);

        for (int i = 0; i < _items.Count; i++)
        {
            MacCollapseItem item = _items[i];
            float headerH = ComputeHeaderHeight(item);
            item.HeaderRect = new MacRect(inner.X, cursorY, inner.Width, headerH);
            cursorY += headerH;

            float fullBodyH = item.FullContentHeight;
            if (item.Content.IsVisible && fullBodyH <= 0.001f)
            {
                MacSize measured = item.Content.Measure(new MacSize(contentW, float.PositiveInfinity));
                fullBodyH = measured.Height + _contentPadding.Vertical;
                item.FullContentHeight = fullBodyH;
            }

            float progress = (float)MathHelper.Clamp(item.ExpandSpring.Value, 0.0, 1.0);
            float animatedBodyH = fullBodyH * progress;
            item.AnimatedBodyHeight = animatedBodyH;
            item.BodyClipRect = new MacRect(inner.X, cursorY, inner.Width, Math.Max(0f, animatedBodyH));

            if (item.Content.IsVisible)
            {
                float naturalContentH = Math.Max(0f, fullBodyH - _contentPadding.Vertical);
                item.Content.Arrange(new MacRect(
                    inner.X + _contentPadding.Left,
                    cursorY + _contentPadding.Top,
                    contentW,
                    naturalContentH));
            }

            cursorY += animatedBodyH;
        }
    }

    protected override void OnRender(IMacCanvas canvas)
    {
        if (Bounds.IsEmpty)
            return;

        MacTheme theme = EffectiveTheme;
        float cardRadius = theme.IsLiquidGlass ? 14f : 10f;
        MacCornerRadius cardCorner = new(cardRadius);

        // Grouped macOS Squircle card or Liquid Glass surface
        if (_bordered)
        {
            canvas.DrawShadow(Bounds, cardCorner, theme.CardShadow, squircle: true);

            if (theme.IsLiquidGlass)
            {
                canvas.DrawBackdropBlur(Bounds, cardCorner, theme.CardGlass, squircle: true);
                canvas.DrawRoundRect(
                    Bounds,
                    cardCorner,
                    fill: null,
                    stroke: ApplyElementOpacity(theme.IsDark ? MacColor.FromRgba(255, 255, 255, 0.16) : theme.BorderLow),
                    strokeWidth: 1f,
                    squircle: true);

                if (theme.CardGlass.TopSpecularHighlight.HasValue)
                {
                    float inset = Math.Min(cardRadius, Bounds.Width * 0.22f);
                    canvas.DrawLine(
                        new MacPoint(Bounds.Left + inset, Bounds.Top + 0.8f),
                        new MacPoint(Bounds.Right - inset, Bounds.Top + 0.8f),
                        ApplyElementOpacity(theme.CardGlass.TopSpecularHighlight.Value),
                        1f,
                        roundCap: true);
                }
            }
            else
            {
                canvas.DrawRoundRect(
                    Bounds,
                    cardCorner,
                    new MacSolidBrush(ApplyElementOpacity(theme.CardBackground)),
                    stroke: ApplyElementOpacity(theme.IsDark ? MacColor.FromRgba(255, 255, 255, 0.09) : theme.BorderLow),
                    strokeWidth: 1f,
                    squircle: true);
            }
        }

        if (_items.Count == 0)
            return;

        for (int i = 0; i < _items.Count; i++)
        {
            MacCollapseItem item = _items[i];
            MacRect headerRect = item.HeaderRect;
            if (headerRect.IsEmpty)
                continue;

            float progress = (float)MathHelper.Clamp(item.ExpandSpring.Value, 0.0, 1.0);
            bool hovered = _hoveredIndex == i && IsEnabled;
            bool pressed = _pressedIndex == i && IsEnabled;
            bool focused = IsFocused && IsEnabled && _focusedIndex == i;

            // Hairline row divider separating consecutive items
            if (i > 0)
            {
                float insetX = _bordered ? 1f : 0f;
                canvas.DrawLine(
                    new MacPoint(headerRect.Left + insetX, headerRect.Top),
                    new MacPoint(headerRect.Right - insetX, headerRect.Top),
                    ApplyElementOpacity(theme.SeparatorColor),
                    1f,
                    roundCap: false);
            }

            // Interactive header hover / press highlight
            if (hovered || pressed)
            {
                MacColor tint = pressed
                    ? (theme.IsDark ? MacColor.FromRgba(255, 255, 255, 0.09) : MacColor.FromRgba(0, 0, 0, 0.06))
                    : (theme.IsDark ? MacColor.FromRgba(255, 255, 255, 0.05) : MacColor.FromRgba(0, 0, 0, 0.032));

                if (_bordered)
                {
                    float topCorner = i == 0 ? Math.Max(0f, cardRadius - 1f) : 0f;
                    float bottomCorner = i == _items.Count - 1 && progress <= 0.05f ? Math.Max(0f, cardRadius - 1f) : 0f;
                    canvas.DrawRoundRect(
                        headerRect.Deflate(1f),
                        new MacCornerRadius(topCorner, topCorner, bottomCorner, bottomCorner),
                        new MacSolidBrush(ApplyElementOpacity(tint)),
                        squircle: true);
                }
                else
                {
                    canvas.DrawRoundRect(
                        headerRect.Deflate(2f),
                        new MacCornerRadius(8f),
                        new MacSolidBrush(ApplyElementOpacity(tint)),
                        squircle: true);
                }
            }

            // Keyboard focus ring around the active item header
            if (focused)
            {
                float topR = _bordered && i == 0 ? Math.Max(2f, cardRadius - 1.5f) : 6f;
                float botR = _bordered && i == _items.Count - 1 && progress <= 0.05f ? Math.Max(2f, cardRadius - 1.5f) : 6f;
                canvas.DrawRoundRect(
                    headerRect.Deflate(1.5f),
                    new MacCornerRadius(topR, topR, botR, botR),
                    fill: null,
                    stroke: ApplyElementOpacity(theme.FocusRingColor),
                    strokeWidth: 2f,
                    squircle: true);
            }

            float contentX = headerRect.X + HeaderHorizontalPadding;

            // Optional leading SF icon transitioning toward system accent as the item opens
            if (item.Icon != MacIconGlyph.None)
            {
                MacColor baseIconColor = hovered || pressed ? theme.LabelColor : theme.SecondaryLabelColor;
                MacColor iconColor = MacColor.Lerp(baseIconColor, theme.AccentColor, progress);
                MacRect iconRect = new(
                    contentX,
                    headerRect.CenterY - LeadingIconSize * 0.5f,
                    LeadingIconSize,
                    LeadingIconSize);
                MacGlyphPaths.DrawGlyph(canvas, item.Icon, iconRect, ApplyElementOpacity(iconColor), strokeWidth: 1.65f);
                contentX = iconRect.Right + LeadingIconGap;
            }

            // Right-aligned RK4 spring-animated disclosure chevron (0° right -> 90° down)
            float chevronX = headerRect.Right - HeaderHorizontalPadding - ChevronBoxSize;
            float chevronY = headerRect.CenterY - ChevronBoxSize * 0.5f;
            MacRect chevronRect = new(chevronX, chevronY, ChevronBoxSize, ChevronBoxSize);
            float rotationDegrees = (float)(MathHelper.Clamp(item.ExpandSpring.Value, -0.05, 1.05) * 90.0);

            MacColor chevronColor = ApplyElementOpacity(
                hovered || pressed || item.IsExpanded ? theme.LabelColor : theme.SecondaryLabelColor);

            canvas.Save();
            try
            {
                canvas.Rotate(rotationDegrees, chevronRect.CenterX, chevronRect.CenterY);
                MacGlyphPaths.DrawGlyph(canvas, MacIconGlyph.ChevronRight, chevronRect, chevronColor, strokeWidth: 1.75f);
            }
            finally
            {
                canvas.Restore();
            }

            // Title & optional subtitle
            float textW = Math.Max(0f, chevronRect.Left - ChevronGap - contentX);
            if (string.IsNullOrWhiteSpace(item.Subtitle))
            {
                MacTextStyle titleStyle = theme.Typography.GetStyle(
                    MacTypographyRole.Headline,
                    ApplyElementOpacity(theme.LabelColor),
                    MacTextAlignment.Start) with
                {
                    FontSize = 13.5f,
                    Weight = MacFontWeight.SemiBold,
                    VerticalAlignment = MacVerticalAlignment.Center
                };
                canvas.DrawText(item.Title, new MacRect(contentX, headerRect.Y, textW, headerRect.Height), titleStyle);
            }
            else
            {
                MacTextStyle titleStyle = theme.Typography.GetStyle(
                    MacTypographyRole.Headline,
                    ApplyElementOpacity(theme.LabelColor),
                    MacTextAlignment.Start) with
                {
                    FontSize = 13.5f,
                    Weight = MacFontWeight.SemiBold,
                    VerticalAlignment = MacVerticalAlignment.Top
                };
                MacTextStyle subStyle = theme.Typography.GetStyle(
                    MacTypographyRole.Subheadline,
                    ApplyElementOpacity(theme.SecondaryLabelColor),
                    MacTextAlignment.Start) with
                {
                    FontSize = 11.5f,
                    VerticalAlignment = MacVerticalAlignment.Top
                };

                float topOffset = headerRect.Y + 9f;
                canvas.DrawText(item.Title, new MacRect(contentX, topOffset, textW, 18f), titleStyle);
                canvas.DrawText(item.Subtitle!, new MacRect(contentX, topOffset + 19f, textW, 16f), subStyle);
            }

            // Hairline separator fading in cleanly between header and expanded body
            if (progress > 0.03f)
            {
                MacColor sepColor = ApplyElementOpacity(theme.SeparatorColor.MultiplyOpacity(progress * 0.85));
                float sepInset = _bordered ? HeaderHorizontalPadding : 0f;
                canvas.DrawLine(
                    new MacPoint(headerRect.Left + sepInset, headerRect.Bottom),
                    new MacPoint(headerRect.Right - sepInset, headerRect.Bottom),
                    sepColor,
                    1f,
                    roundCap: false);
            }
        }

        // Subtle closing bottom hairline in borderless mode
        if (!_bordered && _items.Count > 0)
        {
            canvas.DrawLine(
                new MacPoint(Bounds.Left, Bounds.Bottom - 0.5f),
                new MacPoint(Bounds.Right, Bounds.Bottom - 0.5f),
                ApplyElementOpacity(theme.SeparatorColor),
                1f,
                roundCap: false);
        }
    }

    protected override void RenderChildren(IMacCanvas canvas)
    {
        if (_items.Count == 0 || Bounds.IsEmpty)
            return;

        MacTheme theme = EffectiveTheme;
        bool clipCard = _bordered;
        if (clipCard)
        {
            float cardRadius = theme.IsLiquidGlass ? 14f : 10f;
            canvas.Save();
            canvas.ClipRoundRect(Bounds, new MacCornerRadius(cardRadius), squircle: true);
        }

        try
        {
            for (int i = 0; i < _items.Count; i++)
            {
                MacCollapseItem item = _items[i];
                if (!item.Content.IsVisible)
                    continue;

                float progress = (float)MathHelper.Clamp(item.ExpandSpring.Value, 0.0, 1.0);
                if (progress <= 0.002f || item.BodyClipRect.IsEmpty)
                    continue;

                canvas.Save();
                try
                {
                    canvas.ClipRect(item.BodyClipRect);
                    item.Content.Render(canvas);
                }
                finally
                {
                    canvas.Restore();
                }
            }
        }
        finally
        {
            if (clipCard)
            {
                canvas.Restore();
            }
        }
    }

    public override MacAccessibilityRole GetAccessibilityRole() => MacAccessibilityRole.Group;

    public override string GetAccessibilityName()
    {
        if (!string.IsNullOrWhiteSpace(AccessibilityName))
            return AccessibilityName!;
        if (!string.IsNullOrWhiteSpace(Name))
            return Name!;
        return "Collapse";
    }

    public override string? GetAccessibilityValue()
    {
        int expandedCount = 0;
        for (int i = 0; i < _items.Count; i++)
        {
            if (_items[i].IsExpanded)
                expandedCount++;
        }

        return string.Format(CultureInfo.InvariantCulture, "{0} of {1} expanded", expandedCount, _items.Count);
    }

    public override bool? GetAccessibilityExpandedState()
    {
        if (_items.Count == 0)
            return null;

        for (int i = 0; i < _items.Count; i++)
        {
            if (_items[i].IsExpanded)
                return true;
        }

        return false;
    }
}
