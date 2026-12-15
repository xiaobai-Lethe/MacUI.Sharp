using System.Globalization;
using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Animation;
using MacUI.Sharp.Compatibility;
using MacUI.Sharp.Core;
using MacUI.Sharp.Layout;
using MacUI.Sharp.Primitives;
using MacUI.Sharp.Theme;

namespace MacUI.Sharp.Controls;

/// <summary>
/// Iconic Apple macOS / iOS translucent pill dot page indicator (<c>UIPageControl</c>-inspired)
/// where the active pip smoothly elongates via RK4 spring physics and supports interactive
/// direct-click and keyboard page navigation across horizontal and vertical orientations.
/// </summary>
public sealed class MacPipsPager : MacElement
{
    private const float InactivePipSize = 6.5f;
    private const float ActivePipLength = 18.5f;
    private const float PipGap = 6.5f;
    private const float PillPadMain = 10f;
    private const float PillPadCross = 7f;

    private readonly SpringAnimation _activeIndexSpring;
    private int _pageCount;
    private int _selectedIndex;
    private int _maxVisiblePips = 7;
    private MacOrientation _orientation = MacOrientation.Horizontal;
    private bool _showPillBackdrop = true;
    private int _hoveredPageIndex = -1;
    private int _pressedPageIndex = -1;

    public event Action<int>? SelectedIndexChanged;

    public MacPipsPager(
        int pageCount = 0,
        int selectedIndex = 0,
        MacOrientation orientation = MacOrientation.Horizontal)
    {
        _pageCount = Math.Max(0, pageCount);
        _selectedIndex = _pageCount > 0 ? MathHelper.Clamp(selectedIndex, 0, _pageCount - 1) : 0;
        _orientation = orientation;
        _activeIndexSpring = new SpringAnimation(MacSprings.Snappy, _selectedIndex);
        IsFocusable = true;
        Cursor = MacCursorType.Hand;
    }

    /// <summary>
    /// Total number of pages represented by the pager.
    /// </summary>
    public int PageCount
    {
        get => _pageCount;
        set
        {
            int clamped = Math.Max(0, value);
            if (_pageCount == clamped) return;
            _pageCount = clamped;

            if (_pageCount == 0)
            {
                _selectedIndex = 0;
                _activeIndexSpring.SnapTo(0.0);
            }
            else if (_selectedIndex >= _pageCount)
            {
                int next = _pageCount - 1;
                _selectedIndex = next;
                _activeIndexSpring.SetTarget(next);
                SelectedIndexChanged?.Invoke(_selectedIndex);
            }

            InvalidateMeasure();
            InvalidateVisual();
        }
    }

    /// <summary>
    /// Currently active zero-based page index.
    /// </summary>
    public int SelectedIndex
    {
        get => _selectedIndex;
        set
        {
            int clamped = _pageCount > 0 ? MathHelper.Clamp(value, 0, _pageCount - 1) : 0;
            if (_selectedIndex == clamped) return;
            _selectedIndex = clamped;
            _activeIndexSpring.SetTarget(_selectedIndex);
            InvalidateVisual();
            SelectedIndexChanged?.Invoke(_selectedIndex);
        }
    }

    /// <summary>
    /// Maximum number of pips rendered simultaneously before edge windowing activates (defaults to 7).
    /// </summary>
    public int MaxVisiblePips
    {
        get => _maxVisiblePips;
        set
        {
            int clamped = Math.Max(1, value);
            if (_maxVisiblePips == clamped) return;
            _maxVisiblePips = clamped;
            InvalidateMeasure();
            InvalidateVisual();
        }
    }

    /// <summary>
    /// Axis along which pips are laid out (Horizontal or Vertical).
    /// </summary>
    public MacOrientation Orientation
    {
        get => _orientation;
        set
        {
            if (_orientation == value) return;
            _orientation = value;
            InvalidateMeasure();
            InvalidateVisual();
        }
    }

    /// <summary>
    /// When true, draws the translucent frosted macOS/iOS capsule pill behind the pips.
    /// </summary>
    public bool ShowPillBackdrop
    {
        get => _showPillBackdrop;
        set
        {
            if (_showPillBackdrop == value) return;
            _showPillBackdrop = value;
            InvalidateVisual();
        }
    }

    /// <summary>
    /// Current RK4 spring-interpolated page index value driving smooth pip elongation.
    /// </summary>
    public double ActiveProgress => _activeIndexSpring.Value;

    /// <summary>
    /// Immediately snaps the active pip spring animation to <see cref="SelectedIndex"/>.
    /// </summary>
    public void SnapAnimation()
    {
        _activeIndexSpring.SnapTo(_selectedIndex);
        InvalidateVisual();
    }

    public override void OnPointerMoved(MacPointerEventArgs e)
    {
        if (!IsEnabled || _pageCount <= 0)
            return;

        int hit = HitTestPip(e.Position);
        Cursor = hit >= 0 ? MacCursorType.Hand : MacCursorType.Arrow;
        if (_hoveredPageIndex != hit)
        {
            _hoveredPageIndex = hit;
            InvalidateVisual();
        }
    }

    public override void OnPointerExited(MacPointerEventArgs e)
    {
        Cursor = MacCursorType.Arrow;
        if (_hoveredPageIndex != -1)
        {
            _hoveredPageIndex = -1;
            InvalidateVisual();
        }
    }

    public override void OnPointerPressed(MacPointerEventArgs e)
    {
        if (e.Button != MacPointerButton.Left || !IsEnabled || _pageCount <= 0)
            return;

        int hit = HitTestPip(e.Position);
        if (hit >= 0)
        {
            _pressedPageIndex = hit;
            e.Handled = true;
            InvalidateVisual();
        }
    }

    public override void OnPointerReleased(MacPointerEventArgs e)
    {
        if (_pressedPageIndex < 0)
            return;

        int target = HitTestPip(e.Position);
        int pressed = _pressedPageIndex;
        _pressedPageIndex = -1;
        e.Handled = true;
        InvalidateVisual();

        if (IsEnabled && _pageCount > 0)
        {
            int nextIndex = target >= 0 ? target : pressed;
            if (nextIndex >= 0 && nextIndex < _pageCount)
            {
                SelectedIndex = nextIndex;
            }
        }
    }

    public override void OnKeyDown(MacKeyEventArgs e)
    {
        if (!IsEnabled || _pageCount <= 1)
            return;

        bool isHorizontal = _orientation == MacOrientation.Horizontal;
        switch (e.Key)
        {
            case MacKey.Left when isHorizontal:
            case MacKey.Up when !isHorizontal:
                if (_selectedIndex > 0)
                {
                    SelectedIndex = _selectedIndex - 1;
                    e.Handled = true;
                }
                break;

            case MacKey.Right when isHorizontal:
            case MacKey.Down when !isHorizontal:
                if (_selectedIndex < _pageCount - 1)
                {
                    SelectedIndex = _selectedIndex + 1;
                    e.Handled = true;
                }
                break;

            case MacKey.Home:
                SelectedIndex = 0;
                e.Handled = true;
                break;

            case MacKey.End:
                SelectedIndex = _pageCount - 1;
                e.Handled = true;
                break;
        }
    }

    public override bool HasActiveAnimation => !_activeIndexSpring.IsSettled || base.HasActiveAnimation;

    public override void OnAnimationTick(double deltaTime)
    {
        if (!_activeIndexSpring.IsSettled)
        {
            _activeIndexSpring.Step(deltaTime);
            InvalidateVisual();
        }
    }

    protected override MacSize MeasureOverride(MacSize availableSize)
    {
        if (_pageCount <= 0)
            return new MacSize(Padding.Horizontal, Padding.Vertical);

        int visibleCount = Math.Min(_pageCount, _maxVisiblePips);
        float mainSpan = ComputeNominalMainAxisSpan(visibleCount);
        float crossSpan = InactivePipSize + PillPadCross * 2f;

        return _orientation == MacOrientation.Horizontal
            ? new MacSize(mainSpan + Padding.Horizontal, crossSpan + Padding.Vertical)
            : new MacSize(crossSpan + Padding.Horizontal, mainSpan + Padding.Vertical);
    }

    protected override void OnRender(IMacCanvas canvas)
    {
        if (Bounds.IsEmpty || _pageCount <= 0)
            return;

        MacTheme theme = EffectiveTheme;
        MacRect pillRect = ComputePillRect();
        if (pillRect.IsEmpty)
            return;

        float pillRadiusValue = Math.Min(pillRect.Width, pillRect.Height) * 0.5f;
        MacCornerRadius pillCorner = new(pillRadiusValue);

        // Focus halo
        if (IsFocused && IsEnabled)
        {
            canvas.DrawRoundRect(
                pillRect.Inflate(2.5f, 2.5f),
                new MacCornerRadius(pillRadiusValue + 2.5f),
                fill: null,
                stroke: ApplyElementOpacity(theme.FocusRingColor),
                strokeWidth: 2.5f,
                squircle: false);
        }

        // Translucent macOS/iOS frosted pill backdrop
        if (_showPillBackdrop)
        {
            if (theme.IsLiquidGlass)
            {
                MacBackdropBlurStyle pillGlass = new(
                    BlurRadius: 22f,
                    TintColor: ApplyElementOpacity(
                        theme.IsDark
                            ? MacColor.FromRgba(34, 38, 46, 0.58)
                            : MacColor.FromRgba(248, 249, 252, 0.68)),
                    SpecularBorderColor: ApplyElementOpacity(
                        theme.IsDark
                            ? MacColor.FromRgba(255, 255, 255, 0.22)
                            : MacColor.FromRgba(255, 255, 255, 0.80)),
                    BorderThickness: 0.9f,
                    NoiseOpacity: 0.02f,
                    TopSpecularHighlight: ApplyElementOpacity(
                        MacColor.FromRgba(255, 255, 255, theme.IsDark ? 0.24 : 0.85)));

                canvas.DrawShadow(
                    pillRect,
                    pillCorner,
                    new MacBoxShadow(0f, 2f, 8f, 0f, MacColor.FromRgba(0, 0, 0, theme.IsDark ? 0.30 : 0.10)),
                    squircle: false);
                canvas.DrawBackdropBlur(pillRect, pillCorner, pillGlass, squircle: false);
                canvas.DrawRoundRect(
                    pillRect,
                    pillCorner,
                    fill: null,
                    stroke: ApplyElementOpacity(
                        theme.IsDark
                            ? MacColor.FromRgba(255, 255, 255, 0.18)
                            : MacColor.FromRgba(0, 0, 0, 0.08)),
                    strokeWidth: 0.85f,
                    squircle: false);
            }
            else
            {
                MacColor fill = theme.IsDark
                    ? MacColor.FromRgba(255, 255, 255, 0.10)
                    : MacColor.FromRgba(0, 0, 0, 0.065);
                MacColor border = theme.IsDark
                    ? MacColor.FromRgba(255, 255, 255, 0.12)
                    : MacColor.FromRgba(0, 0, 0, 0.07);

                canvas.DrawRoundRect(
                    pillRect,
                    pillCorner,
                    new MacSolidBrush(ApplyElementOpacity(fill)),
                    stroke: ApplyElementOpacity(border),
                    strokeWidth: 0.75f,
                    squircle: false);
            }
        }

        // Render pips with smooth spring elongation
        List<PipSlot> slots = ComputePipSlots(pillRect);
        MacColor inactiveBase = theme.IsDark
            ? MacColor.FromRgba(255, 255, 255, 0.34)
            : MacColor.FromRgba(0, 0, 0, 0.24);
        MacColor hoverBase = theme.IsDark
            ? MacColor.FromRgba(255, 255, 255, 0.56)
            : MacColor.FromRgba(0, 0, 0, 0.44);
        MacColor activeColor = theme.AccentColor;

        for (int i = 0; i < slots.Count; i++)
        {
            PipSlot slot = slots[i];
            MacColor baseInactive = slot.PageIndex == _hoveredPageIndex ? hoverBase : inactiveBase;
            MacColor pipColor = MacColor.Lerp(baseInactive, activeColor, slot.ActiveWeight);

            if (slot.PageIndex == _pressedPageIndex)
            {
                pipColor = pipColor.Darken(12);
            }

            float radius = Math.Min(slot.DrawRect.Width, slot.DrawRect.Height) * 0.5f;
            if (slot.ActiveWeight > 0.35)
            {
                canvas.DrawShadow(
                    slot.DrawRect,
                    new MacCornerRadius(radius),
                    new MacBoxShadow(0f, 1f, 3f, 0f, activeColor.WithOpacity(0.32 * slot.ActiveWeight)),
                    squircle: false);
            }

            canvas.DrawRoundRect(
                slot.DrawRect,
                new MacCornerRadius(radius),
                new MacSolidBrush(ApplyElementOpacity(pipColor)),
                squircle: false);
        }
    }

    private MacRect ComputePillRect()
    {
        MacRect inner = Bounds.Deflate(Padding);
        if (inner.IsEmpty || _pageCount <= 0)
            return MacRect.Empty;

        int visibleCount = Math.Min(_pageCount, _maxVisiblePips);
        float mainSpan = ComputeNominalMainAxisSpan(visibleCount);
        float crossSpan = InactivePipSize + PillPadCross * 2f;

        float pillW = _orientation == MacOrientation.Horizontal
            ? Math.Min(inner.Width, mainSpan)
            : Math.Min(inner.Width, crossSpan);
        float pillH = _orientation == MacOrientation.Horizontal
            ? Math.Min(inner.Height, crossSpan)
            : Math.Min(inner.Height, mainSpan);

        return new MacRect(
            inner.X + (inner.Width - pillW) * 0.5f,
            inner.Y + (inner.Height - pillH) * 0.5f,
            pillW,
            pillH);
    }

    private List<PipSlot> ComputePipSlots(MacRect pillRect)
    {
        var slots = new List<PipSlot>();
        if (_pageCount <= 0 || pillRect.IsEmpty)
            return slots;

        int visibleCount = Math.Min(_pageCount, _maxVisiblePips);
        int windowStart = ComputeWindowStart(visibleCount);
        bool hasLeadingOverflow = windowStart > 0;
        bool hasTrailingOverflow = windowStart + visibleCount < _pageCount;

        var lengths = new float[visibleCount];
        var thicknesses = new float[visibleCount];
        var weights = new double[visibleCount];
        float totalMain = 0f;

        for (int i = 0; i < visibleCount; i++)
        {
            int pageIdx = windowStart + i;
            double activeWeight = MathHelper.Clamp(1.0 - Math.Abs(_activeIndexSpring.Value - pageIdx), 0.0, 1.0);
            weights[i] = activeWeight;

            bool isOverflowEdge = (i == 0 && hasLeadingOverflow) || (i == visibleCount - 1 && hasTrailingOverflow);
            float scale = isOverflowEdge ? MathHelper.Lerp(0.72f, 1.0f, (float)activeWeight) : 1.0f;

            float thickness = InactivePipSize * scale;
            float length = MathHelper.Lerp(thickness, ActivePipLength, (float)activeWeight);

            thicknesses[i] = thickness;
            lengths[i] = length;
            totalMain += length;
            if (i < visibleCount - 1)
                totalMain += PipGap;
        }

        bool horizontal = _orientation == MacOrientation.Horizontal;
        float cursor = horizontal
            ? pillRect.CenterX - totalMain * 0.5f
            : pillRect.CenterY - totalMain * 0.5f;

        for (int i = 0; i < visibleCount; i++)
        {
            int pageIdx = windowStart + i;
            float len = lengths[i];
            float thick = thicknesses[i];

            MacRect drawRect;
            MacRect hitRect;
            if (horizontal)
            {
                drawRect = new MacRect(cursor, pillRect.CenterY - thick * 0.5f, len, thick);
                hitRect = new MacRect(cursor - PipGap * 0.5f, pillRect.Top, len + PipGap, pillRect.Height);
            }
            else
            {
                drawRect = new MacRect(pillRect.CenterX - thick * 0.5f, cursor, thick, len);
                hitRect = new MacRect(pillRect.Left, cursor - PipGap * 0.5f, pillRect.Width, len + PipGap);
            }

            slots.Add(new PipSlot(pageIdx, drawRect, hitRect, weights[i]));
            cursor += len + PipGap;
        }

        return slots;
    }

    private int HitTestPip(MacPoint point)
    {
        MacRect pillRect = ComputePillRect();
        if (pillRect.IsEmpty || !pillRect.Inflate(4f, 4f).Contains(point))
            return -1;

        List<PipSlot> slots = ComputePipSlots(pillRect);
        int nearest = -1;
        float nearestDist = float.MaxValue;

        for (int i = 0; i < slots.Count; i++)
        {
            if (slots[i].HitRect.Contains(point))
                return slots[i].PageIndex;

            float dx = point.X - slots[i].DrawRect.CenterX;
            float dy = point.Y - slots[i].DrawRect.CenterY;
            float d2 = dx * dx + dy * dy;
            if (d2 < nearestDist)
            {
                nearestDist = d2;
                nearest = slots[i].PageIndex;
            }
        }

        return nearest;
    }

    private int ComputeWindowStart(int visibleCount)
    {
        if (_pageCount <= visibleCount)
            return 0;

        int half = visibleCount / 2;
        return MathHelper.Clamp(_selectedIndex - half, 0, _pageCount - visibleCount);
    }

    private static float ComputeNominalMainAxisSpan(int visibleCount)
    {
        if (visibleCount <= 0)
            return 0f;

        float pipsSpan = ActivePipLength + Math.Max(0, visibleCount - 1) * (InactivePipSize + PipGap);
        return pipsSpan + PillPadMain * 2f;
    }

    private readonly struct PipSlot
    {
        public PipSlot(int pageIndex, MacRect drawRect, MacRect hitRect, double activeWeight)
        {
            PageIndex = pageIndex;
            DrawRect = drawRect;
            HitRect = hitRect;
            ActiveWeight = activeWeight;
        }

        public int PageIndex { get; }
        public MacRect DrawRect { get; }
        public MacRect HitRect { get; }
        public double ActiveWeight { get; }
    }

    public override MacAccessibilityRole GetAccessibilityRole() => MacAccessibilityRole.Group;

    public override string GetAccessibilityName()
    {
        if (!string.IsNullOrWhiteSpace(AccessibilityName))
            return AccessibilityName!;
        if (!string.IsNullOrWhiteSpace(Name))
            return Name!;
        return "Pips Pager";
    }

    public override string? GetAccessibilityValue() =>
        _pageCount <= 0
            ? "0 pages"
            : string.Format(CultureInfo.InvariantCulture, "Page {0} of {1}", _selectedIndex + 1, _pageCount);
}
