using System.Globalization;
using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Compatibility;
using MacUI.Sharp.Core;
using MacUI.Sharp.Primitives;
using MacUI.Sharp.Theme;

namespace MacUI.Sharp.Controls;

/// <summary>
/// Authentic Apple macOS pill pagination bar featuring rounded bezel <c>&lt;</c> / <c>&gt;</c> navigation buttons,
/// smart symmetric <c>"…"</c> ellipsis collapsing around <see cref="CurrentPage"/>, an OKLCH accent gradient
/// active page pill with crisp white numerals, compact mode, and subtle item range summary text.
/// </summary>
public sealed class MacPagination : MacElement
{
    private const float ButtonHeight = 28f;
    private const float MinButtonWidth = 28f;
    private const float ButtonSpacing = 4f;
    private const float SummaryGap = 12f;
    private const float ChevronBoxSize = 13f;
    private const string EllipsisGlyph = "\u2026";

    private readonly List<PaginationSlot> _slots = new();

    private int _totalItems;
    private int _pageSize = 10;
    private int _currentPage = 1;
    private int _maxVisibleButtons = 7;
    private bool _showTotalText = true;
    private bool _compactMode;
    private int _hoveredSlot = -1;
    private int _pressedSlot = -1;

    /// <summary>
    /// Raised whenever <see cref="CurrentPage"/> changes (1-based page number).
    /// </summary>
    public event Action<int>? PageChanged;

    public MacPagination()
    {
        Padding = new MacThickness(2f);
        IsFocusable = true;
    }

    public MacPagination(int totalItems, int pageSize = 10, int currentPage = 1)
        : this()
    {
        _totalItems = Math.Max(0, totalItems);
        _pageSize = Math.Max(1, pageSize);
        _currentPage = MathHelper.Clamp(currentPage, 1, TotalPages);
    }

    /// <summary>
    /// Total number of items across all pages.
    /// </summary>
    public int TotalItems
    {
        get => _totalItems;
        set
        {
            int clamped = Math.Max(0, value);
            if (_totalItems == clamped) return;
            _totalItems = clamped;
            if (_totalItems > 0 && _currentPage > TotalPages)
            {
                _currentPage = TotalPages;
            }
            else if (_totalItems == 0 && _currentPage > 1)
            {
                _currentPage = 1;
            }

            InvalidateMeasure();
            InvalidateVisual();
        }
    }

    /// <summary>
    /// Number of items displayed per page (minimum 1, default 10).
    /// </summary>
    public int PageSize
    {
        get => _pageSize;
        set
        {
            int clamped = Math.Max(1, value);
            if (_pageSize == clamped) return;
            _pageSize = clamped;
            if (_totalItems > 0 && _currentPage > TotalPages)
            {
                _currentPage = TotalPages;
            }

            InvalidateMeasure();
            InvalidateVisual();
        }
    }

    /// <summary>
    /// Active 1-based page index in <c>[1, TotalPages]</c>.
    /// </summary>
    public int CurrentPage
    {
        get => MathHelper.Clamp(_currentPage, 1, TotalPages);
        set
        {
            if (_totalItems <= 0)
            {
                int next = Math.Max(1, value);
                if (_currentPage == next) return;
                _currentPage = next;
                InvalidateMeasure();
                InvalidateVisual();
                return;
            }

            GoToPage(value);
        }
    }

    /// <summary>
    /// Total number of pages derived from <see cref="TotalItems"/> and <see cref="PageSize"/> (minimum 1).
    /// </summary>
    public int TotalPages => _totalItems <= 0 ? 1 : (_totalItems + _pageSize - 1) / _pageSize;

    /// <summary>
    /// Maximum number of page/ellipsis pill slots displayed between the previous and next buttons (default 7, minimum 3).
    /// </summary>
    public int MaxVisibleButtons
    {
        get => _maxVisibleButtons;
        set
        {
            int clamped = Math.Max(3, value);
            if (_maxVisibleButtons == clamped) return;
            _maxVisibleButtons = clamped;
            InvalidateMeasure();
            InvalidateVisual();
        }
    }

    /// <summary>
    /// When <see langword="true"/>, renders the subtle item range summary (e.g., <c>"1–10 of 128"</c>).
    /// </summary>
    public bool ShowTotalText
    {
        get => _showTotalText;
        set
        {
            if (_showTotalText == value) return;
            _showTotalText = value;
            InvalidateMeasure();
            InvalidateVisual();
        }
    }

    /// <summary>
    /// When <see langword="true"/>, renders a compact macOS bezel cluster (<c>&lt;  1 / 13  &gt;</c>)
    /// instead of individual page number pills.
    /// </summary>
    public bool CompactMode
    {
        get => _compactMode;
        set
        {
            if (_compactMode == value) return;
            _compactMode = value;
            InvalidateMeasure();
            InvalidateVisual();
        }
    }

    /// <summary>
    /// Formatted item range summary string (for example, <c>"1–10 of 128"</c> or <c>"0 items"</c>).
    /// </summary>
    public string SummaryText
    {
        get
        {
            if (_totalItems <= 0)
                return "0 items";

            int effectivePage = MathHelper.Clamp(_currentPage, 1, TotalPages);
            int start = ((effectivePage - 1) * _pageSize) + 1;
            int end = Math.Min(_totalItems, effectivePage * _pageSize);
            return string.Format(
                CultureInfo.InvariantCulture,
                "{0}\u2013{1} of {2}",
                start,
                end,
                _totalItems);
        }
    }

    /// <summary>
    /// Navigates to the specified 1-based page number, clamping to <c>[1, TotalPages]</c>,
    /// and raises <see cref="PageChanged"/> when the page changes.
    /// </summary>
    public void GoToPage(int page)
    {
        int clamped = MathHelper.Clamp(page, 1, TotalPages);
        if (_currentPage == clamped)
            return;

        _currentPage = clamped;
        _hoveredSlot = -1;
        _pressedSlot = -1;
        InvalidateMeasure();
        InvalidateVisual();
        PageChanged?.Invoke(_currentPage);
    }

    /// <summary>
    /// Advances to the next page when not already on the last page.
    /// </summary>
    public void NextPage()
    {
        if (_currentPage < TotalPages)
            GoToPage(_currentPage + 1);
    }

    /// <summary>
    /// Navigates to the previous page when not already on the first page.
    /// </summary>
    public void PreviousPage()
    {
        if (_currentPage > 1)
            GoToPage(_currentPage - 1);
    }

    private List<PageToken> ComputeVisibleTokens()
    {
        int total = TotalPages;
        int current = MathHelper.Clamp(_currentPage, 1, total);
        int max = Math.Max(3, _maxVisibleButtons);
        var tokens = new List<PageToken>(Math.Min(total, max));

        if (total <= max)
        {
            for (int p = 1; p <= total; p++)
                tokens.Add(new PageToken(SlotKind.Page, p));
            return tokens;
        }

        if (max == 3)
        {
            if (current <= 1 || current >= total)
            {
                tokens.Add(new PageToken(SlotKind.Page, 1));
                tokens.Add(new PageToken(SlotKind.Ellipsis, MathHelper.Clamp((1 + total) / 2, 1, total)));
                tokens.Add(new PageToken(SlotKind.Page, total));
            }
            else
            {
                tokens.Add(new PageToken(SlotKind.Page, 1));
                tokens.Add(new PageToken(SlotKind.Page, current));
                tokens.Add(new PageToken(SlotKind.Page, total));
            }

            return tokens;
        }

        if (max == 4)
        {
            if (current <= 2)
            {
                tokens.Add(new PageToken(SlotKind.Page, 1));
                tokens.Add(new PageToken(SlotKind.Page, 2));
                tokens.Add(new PageToken(SlotKind.Ellipsis, Math.Min(total, current + 2)));
                tokens.Add(new PageToken(SlotKind.Page, total));
            }
            else if (current >= total - 1)
            {
                tokens.Add(new PageToken(SlotKind.Page, 1));
                tokens.Add(new PageToken(SlotKind.Ellipsis, Math.Max(1, current - 2)));
                tokens.Add(new PageToken(SlotKind.Page, total - 1));
                tokens.Add(new PageToken(SlotKind.Page, total));
            }
            else
            {
                tokens.Add(new PageToken(SlotKind.Page, 1));
                tokens.Add(new PageToken(SlotKind.Ellipsis, Math.Max(1, current - 2)));
                tokens.Add(new PageToken(SlotKind.Page, current));
                tokens.Add(new PageToken(SlotKind.Page, total));
            }

            return tokens;
        }

        // General smart symmetric ellipsis window (max >= 5)
        int jumpStep = Math.Max(2, max - 3);
        int nearStartThreshold = max - 3;
        int nearEndThreshold = total - (max - 4);

        if (current <= nearStartThreshold)
        {
            int leadingCount = max - 2;
            for (int p = 1; p <= leadingCount; p++)
                tokens.Add(new PageToken(SlotKind.Page, p));

            tokens.Add(new PageToken(SlotKind.Ellipsis, Math.Min(total, current + jumpStep)));
            tokens.Add(new PageToken(SlotKind.Page, total));
        }
        else if (current >= nearEndThreshold)
        {
            tokens.Add(new PageToken(SlotKind.Page, 1));
            tokens.Add(new PageToken(SlotKind.Ellipsis, Math.Max(1, current - jumpStep)));

            int trailingStart = total - (max - 3);
            for (int p = trailingStart; p <= total; p++)
                tokens.Add(new PageToken(SlotKind.Page, p));
        }
        else
        {
            int middleCount = max - 4;
            int leftOffset = (middleCount - 1) / 2;
            int start = current - leftOffset;
            int end = start + middleCount - 1;

            tokens.Add(new PageToken(SlotKind.Page, 1));
            tokens.Add(new PageToken(SlotKind.Ellipsis, Math.Max(1, current - jumpStep)));

            for (int p = start; p <= end; p++)
                tokens.Add(new PageToken(SlotKind.Page, p));

            tokens.Add(new PageToken(SlotKind.Ellipsis, Math.Min(total, current + jumpStep)));
            tokens.Add(new PageToken(SlotKind.Page, total));
        }

        return tokens;
    }

    private static MacTextStyle CreateNumberTextStyle(MacTheme theme, bool isActive, MacColor color) =>
        theme.Typography.Body with
        {
            FontSize = 12.5f,
            Weight = isActive ? MacFontWeight.SemiBold : MacFontWeight.Medium,
            Color = color,
            Alignment = MacTextAlignment.Center,
            VerticalAlignment = MacVerticalAlignment.Center,
            Trimming = MacTextTrimming.None
        };

    private static MacTextStyle CreateSummaryTextStyle(MacTheme theme, MacColor color) =>
        theme.Typography.Subheadline with
        {
            FontSize = 12f,
            Weight = MacFontWeight.Regular,
            Color = color,
            Alignment = MacTextAlignment.Start,
            VerticalAlignment = MacVerticalAlignment.Center,
            Trimming = MacTextTrimming.CharacterEllipsis
        };

    private float MeasurePagePillWidth(int pageNumber, MacTheme theme)
    {
        string text = pageNumber.ToString(CultureInfo.InvariantCulture);
        MacTextStyle style = CreateNumberTextStyle(theme, isActive: true, theme.LabelColor);
        float textW = (float)Math.Ceiling(MacTextMetrics.MeasureSingleLineWidth(text, style));
        return Math.Max(MinButtonWidth, textW + 14f);
    }

    private string GetCompactIndicatorText()
    {
        int effectivePage = MathHelper.Clamp(_currentPage, 1, TotalPages);
        return string.Format(CultureInfo.InvariantCulture, "{0} / {1}", effectivePage, TotalPages);
    }

    private void RebuildLayout(MacRect bounds, MacTheme theme, out MacRect compactIndicatorRect, out MacRect summaryRect)
    {
        _slots.Clear();
        compactIndicatorRect = MacRect.Empty;
        summaryRect = MacRect.Empty;

        if (bounds.IsEmpty)
            return;

        MacRect inner = bounds.Deflate(Padding);
        if (inner.IsEmpty)
            return;

        int total = TotalPages;
        int current = MathHelper.Clamp(_currentPage, 1, total);
        float pillH = Math.Min(ButtonHeight, inner.Height);
        float pillY = inner.Y + (inner.Height - pillH) * 0.5f;
        float cursorX = inner.X;

        // Previous '<' bezel button
        _slots.Add(new PaginationSlot(
            Kind: SlotKind.Previous,
            TargetPage: Math.Max(1, current - 1),
            IsEnabled: current > 1,
            IsActive: false,
            Bounds: new MacRect(cursorX, pillY, MinButtonWidth, pillH)));
        cursorX += MinButtonWidth + ButtonSpacing;

        if (_compactMode)
        {
            string compactText = GetCompactIndicatorText();
            MacTextStyle compactStyle = CreateNumberTextStyle(theme, isActive: false, theme.LabelColor);
            float compactW = Math.Max(46f, (float)Math.Ceiling(MacTextMetrics.MeasureSingleLineWidth(compactText, compactStyle)) + 16f);
            compactIndicatorRect = new MacRect(cursorX, pillY, compactW, pillH);
            cursorX += compactW + ButtonSpacing;
        }
        else
        {
            List<PageToken> tokens = ComputeVisibleTokens();
            for (int i = 0; i < tokens.Count; i++)
            {
                PageToken token = tokens[i];
                float w = token.Kind == SlotKind.Ellipsis
                    ? MinButtonWidth
                    : MeasurePagePillWidth(token.TargetPage, theme);

                bool isActive = token.Kind == SlotKind.Page && token.TargetPage == current;
                _slots.Add(new PaginationSlot(
                    Kind: token.Kind,
                    TargetPage: token.TargetPage,
                    IsEnabled: true,
                    IsActive: isActive,
                    Bounds: new MacRect(cursorX, pillY, w, pillH)));
                cursorX += w + ButtonSpacing;
            }
        }

        // Next '>' bezel button
        _slots.Add(new PaginationSlot(
            Kind: SlotKind.Next,
            TargetPage: Math.Min(total, current + 1),
            IsEnabled: current < total,
            IsActive: false,
            Bounds: new MacRect(cursorX, pillY, MinButtonWidth, pillH)));
        cursorX += MinButtonWidth;

        if (_showTotalText)
        {
            float summaryX = cursorX + SummaryGap;
            float summaryW = Math.Max(0f, inner.Right - summaryX);
            if (summaryW > 4f)
            {
                summaryRect = new MacRect(summaryX, pillY, summaryW, pillH);
            }
        }
    }

    private int HitTestSlot(MacPoint point)
    {
        for (int i = 0; i < _slots.Count; i++)
        {
            if (_slots[i].Bounds.Contains(point))
                return i;
        }

        return -1;
    }

    private bool IsSlotInteractive(int index)
    {
        if (index < 0 || index >= _slots.Count)
            return false;

        PaginationSlot slot = _slots[index];
        return IsEnabled && slot.IsEnabled && !slot.IsActive;
    }

    private void ActivateSlot(int index)
    {
        if (!IsSlotInteractive(index))
            return;

        PaginationSlot slot = _slots[index];
        switch (slot.Kind)
        {
            case SlotKind.Previous:
                PreviousPage();
                break;

            case SlotKind.Next:
                NextPage();
                break;

            case SlotKind.Page:
            case SlotKind.Ellipsis:
                GoToPage(slot.TargetPage);
                break;
        }
    }

    public override void OnPointerMoved(MacPointerEventArgs e)
    {
        if (_slots.Count == 0 && !Bounds.IsEmpty)
            RebuildLayout(Bounds, EffectiveTheme, out _, out _);

        int hit = HitTestSlot(e.Position);
        bool interactive = IsSlotInteractive(hit);
        Cursor = interactive ? MacCursorType.Hand : MacCursorType.Arrow;

        int nextHover = interactive ? hit : -1;
        if (_hoveredSlot != nextHover)
        {
            _hoveredSlot = nextHover;
            InvalidateVisual();
        }
    }

    public override void OnPointerExited(MacPointerEventArgs e)
    {
        Cursor = MacCursorType.Arrow;
        if (_hoveredSlot != -1 || _pressedSlot != -1)
        {
            _hoveredSlot = -1;
            _pressedSlot = -1;
            InvalidateVisual();
        }
    }

    public override void OnPointerPressed(MacPointerEventArgs e)
    {
        if (e.Button != MacPointerButton.Left || !IsEnabled)
            return;

        if (_slots.Count == 0 && !Bounds.IsEmpty)
            RebuildLayout(Bounds, EffectiveTheme, out _, out _);

        int hit = HitTestSlot(e.Position);
        if (IsSlotInteractive(hit))
        {
            _pressedSlot = hit;
            e.Handled = true;
            InvalidateVisual();
        }
    }

    public override void OnPointerReleased(MacPointerEventArgs e)
    {
        if (_pressedSlot < 0)
            return;

        int pressed = _pressedSlot;
        _pressedSlot = -1;
        e.Handled = true;
        InvalidateVisual();

        int released = HitTestSlot(e.Position);
        if (released == pressed && IsSlotInteractive(pressed))
        {
            ActivateSlot(pressed);
        }
    }

    public override void OnKeyDown(MacKeyEventArgs e)
    {
        if (!IsEnabled)
            return;

        switch (e.Key)
        {
            case MacKey.Left:
                PreviousPage();
                e.Handled = true;
                break;

            case MacKey.Right:
                NextPage();
                e.Handled = true;
                break;

            case MacKey.Home:
                GoToPage(1);
                e.Handled = true;
                break;

            case MacKey.End:
                GoToPage(TotalPages);
                e.Handled = true;
                break;
        }
    }

    protected override MacSize MeasureOverride(MacSize availableSize)
    {
        MacTheme theme = EffectiveTheme;
        float totalW = MinButtonWidth * 2f + ButtonSpacing; // Prev + gap + Next

        if (_compactMode)
        {
            string compactText = GetCompactIndicatorText();
            MacTextStyle compactStyle = CreateNumberTextStyle(theme, isActive: false, theme.LabelColor);
            float compactW = Math.Max(46f, (float)Math.Ceiling(MacTextMetrics.MeasureSingleLineWidth(compactText, compactStyle)) + 16f);
            totalW += compactW + ButtonSpacing;
        }
        else
        {
            List<PageToken> tokens = ComputeVisibleTokens();
            for (int i = 0; i < tokens.Count; i++)
            {
                float w = tokens[i].Kind == SlotKind.Ellipsis
                    ? MinButtonWidth
                    : MeasurePagePillWidth(tokens[i].TargetPage, theme);
                totalW += w + ButtonSpacing;
            }
        }

        if (_showTotalText)
        {
            MacTextStyle summaryStyle = CreateSummaryTextStyle(theme, theme.SecondaryLabelColor);
            float summaryW = (float)Math.Ceiling(MacTextMetrics.MeasureSingleLineWidth(SummaryText, summaryStyle)) + 2f;
            totalW += SummaryGap + summaryW;
        }

        return new MacSize(totalW + Padding.Horizontal, ButtonHeight + Padding.Vertical);
    }

    protected override void ArrangeOverride(MacRect bounds)
    {
        RebuildLayout(bounds, EffectiveTheme, out _, out _);
    }

    protected override void OnRender(IMacCanvas canvas)
    {
        if (Bounds.IsEmpty)
            return;

        MacTheme theme = EffectiveTheme;
        RebuildLayout(Bounds, theme, out MacRect compactIndicatorRect, out MacRect summaryRect);

        bool useSquircle = !theme.IsLiquidGlass;

        for (int i = 0; i < _slots.Count; i++)
        {
            PaginationSlot slot = _slots[i];
            if (slot.Bounds.IsEmpty)
                continue;

            float radius = theme.IsLiquidGlass ? slot.Bounds.Height * 0.5f : 7f;
            MacCornerRadius corner = new(radius);
            bool hovered = _hoveredSlot == i && IsSlotInteractive(i);
            bool pressed = _pressedSlot == i && IsSlotInteractive(i);

            switch (slot.Kind)
            {
                case SlotKind.Previous:
                case SlotKind.Next:
                {
                    Func<MacColor, MacColor> navOpacity = slot.IsEnabled
                        ? ApplyElementOpacity
                        : c => ApplyElementOpacity(c.MultiplyOpacity(0.42));

                    MacButtonVariant navVariant = theme.IsLiquidGlass ? MacButtonVariant.Glass : MacButtonVariant.Secondary;
                    MacButtonChrome.DrawButtonSurface(
                        canvas,
                        slot.Bounds,
                        corner,
                        theme,
                        navVariant,
                        hovered,
                        pressed,
                        navOpacity,
                        squircle: useSquircle,
                        drawOuterShadow: slot.IsEnabled);

                    MacColor chevronColor = navOpacity(hovered || pressed ? theme.LabelColor : theme.LabelColor.MultiplyOpacity(0.84));
                    float opticalNudge = slot.Kind == SlotKind.Previous ? -0.5f : 0.5f;
                    MacRect chevronRect = new(
                        slot.Bounds.CenterX - ChevronBoxSize * 0.5f + opticalNudge,
                        slot.Bounds.CenterY - ChevronBoxSize * 0.5f,
                        ChevronBoxSize,
                        ChevronBoxSize);

                    MacButtonChrome.DrawChevron(
                        canvas,
                        chevronRect,
                        slot.Kind == SlotKind.Previous ? MacChevronDirection.Left : MacChevronDirection.Right,
                        chevronColor,
                        strokeWidth: 1.65f);
                    break;
                }

                case SlotKind.Page:
                {
                    if (slot.IsActive)
                    {
                        if (IsFocused && IsEnabled)
                        {
                            MacButtonChrome.DrawFocusRing(
                                canvas,
                                slot.Bounds,
                                radius,
                                ApplyElementOpacity(theme.FocusRingColor),
                                squircle: useSquircle);
                        }

                        MacColor fg = MacButtonChrome.DrawIlluminatedAccentSurface(
                            canvas,
                            slot.Bounds,
                            corner,
                            theme,
                            isHovered: false,
                            isPressed: false,
                            ApplyElementOpacity,
                            squircle: useSquircle,
                            drawOuterShadow: true);

                        string pageText = slot.TargetPage.ToString(CultureInfo.InvariantCulture);
                        canvas.DrawText(
                            pageText,
                            slot.Bounds,
                            CreateNumberTextStyle(theme, isActive: true, ApplyElementOpacity(fg)));
                    }
                    else
                    {
                        if (hovered || pressed)
                        {
                            MacButtonChrome.DrawSoftHoverPill(
                                canvas,
                                slot.Bounds,
                                corner,
                                theme,
                                hovered,
                                pressed,
                                ApplyElementOpacity,
                                squircle: useSquircle);
                        }

                        MacColor fg = hovered || pressed ? theme.LabelColor : theme.LabelColor.MultiplyOpacity(0.84);
                        string pageText = slot.TargetPage.ToString(CultureInfo.InvariantCulture);
                        canvas.DrawText(
                            pageText,
                            slot.Bounds,
                            CreateNumberTextStyle(theme, isActive: false, ApplyElementOpacity(fg)));
                    }

                    break;
                }

                case SlotKind.Ellipsis:
                {
                    if (hovered || pressed)
                    {
                        MacButtonChrome.DrawSoftHoverPill(
                            canvas,
                            slot.Bounds,
                            corner,
                            theme,
                            hovered,
                            pressed,
                            ApplyElementOpacity,
                            squircle: useSquircle);
                    }

                    MacColor fg = hovered || pressed ? theme.LabelColor : theme.SecondaryLabelColor;
                    canvas.DrawText(
                        EllipsisGlyph,
                        slot.Bounds,
                        CreateNumberTextStyle(theme, isActive: false, ApplyElementOpacity(fg)));
                    break;
                }
            }
        }

        // Compact page fraction readout ("1 / 13")
        if (_compactMode && !compactIndicatorRect.IsEmpty)
        {
            float compactRadius = theme.IsLiquidGlass ? compactIndicatorRect.Height * 0.5f : 7f;
            MacCornerRadius compactCorner = new(compactRadius);
            MacColor pillBg = theme.IsDark
                ? MacColor.FromRgba(255, 255, 255, 0.06)
                : MacColor.FromRgba(0, 0, 0, 0.045);

            if (IsFocused && IsEnabled)
            {
                MacButtonChrome.DrawFocusRing(
                    canvas,
                    compactIndicatorRect,
                    compactRadius,
                    ApplyElementOpacity(theme.FocusRingColor),
                    squircle: useSquircle);
            }

            canvas.DrawRoundRect(
                compactIndicatorRect,
                compactCorner,
                new MacSolidBrush(ApplyElementOpacity(pillBg)),
                stroke: ApplyElementOpacity(theme.BorderLow),
                strokeWidth: 0.75f,
                squircle: useSquircle);

            canvas.DrawText(
                GetCompactIndicatorText(),
                compactIndicatorRect,
                CreateNumberTextStyle(theme, isActive: false, ApplyElementOpacity(theme.LabelColor)));
        }

        // Subtle "1–10 of 128" summary text
        if (_showTotalText && !summaryRect.IsEmpty)
        {
            canvas.DrawText(
                SummaryText,
                summaryRect,
                CreateSummaryTextStyle(theme, ApplyElementOpacity(theme.SecondaryLabelColor)));
        }
    }

    private enum SlotKind
    {
        Previous = 0,
        Page = 1,
        Ellipsis = 2,
        Next = 3
    }

    private readonly record struct PageToken(SlotKind Kind, int TargetPage);

    private readonly record struct PaginationSlot(
        SlotKind Kind,
        int TargetPage,
        bool IsEnabled,
        bool IsActive,
        MacRect Bounds);

    public override MacAccessibilityRole GetAccessibilityRole() => MacAccessibilityRole.Group;

    public override string GetAccessibilityName()
    {
        if (!string.IsNullOrWhiteSpace(AccessibilityName))
            return AccessibilityName!;
        if (!string.IsNullOrWhiteSpace(Name))
            return Name!;
        return "Pagination";
    }

    public override string? GetAccessibilityValue() =>
        string.Format(CultureInfo.InvariantCulture, "Page {0} of {1}", CurrentPage, TotalPages);
}
