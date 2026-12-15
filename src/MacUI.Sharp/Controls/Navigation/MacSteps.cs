using System.Globalization;
using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Compatibility;
using MacUI.Sharp.Core;
using MacUI.Sharp.Layout;
using MacUI.Sharp.Primitives;
using MacUI.Sharp.Theme;

namespace MacUI.Sharp.Controls;

/// <summary>
/// Visual progression status for an individual step in <see cref="MacSteps"/>.
/// </summary>
public enum MacStepStatus
{
    Waiting = 0,
    Active = 1,
    Completed = 2,
    Error = 3
}

/// <summary>
/// Step entry model displayed within a <see cref="MacSteps"/> horizontal or vertical stepper.
/// </summary>
public sealed class MacStepItem
{
    public MacStepItem(
        string title,
        string? description = null,
        MacStepStatus status = MacStepStatus.Waiting,
        MacIconGlyph icon = MacIconGlyph.None)
    {
        Title = title ?? string.Empty;
        Description = description;
        Status = status;
        Icon = icon;
    }

    public string Title { get; set; }
    public string? Description { get; set; }
    public MacStepStatus Status { get; set; }
    public MacIconGlyph Icon { get; set; }
}

/// <summary>
/// Authentic Apple macOS multi-step progress indicator supporting horizontal and vertical layouts,
/// circular status medallions (accent checkmark completed, luminous glowing accent active ring,
/// Apple System Red error badge, recessed neutral waiting circle), connecting progress hairline rails,
/// and optional interactive step selection.
/// </summary>
public sealed class MacSteps : MacElement
{
    private const float MedallionSize = 28f;
    private const float HaloPadding = 4f;
    private const float ConnectorGap = 8f;
    private const float ConnectorThickness = 2f;
    private const float MinHorizontalStepWidth = 96f;
    private const float HorizontalTitleTopGap = 8f;
    private const float DescriptionTopGap = 2f;
    private const float VerticalMedallionTextGap = 12f;
    private const float VerticalStepSpacing = 18f;

    private readonly List<MacStepItem> _items = new();
    private readonly List<StepLayout> _layouts = new();

    private int _currentIndex = -1;
    private MacOrientation _orientation = MacOrientation.Horizontal;
    private bool _clickable;
    private int _hoveredIndex = -1;
    private int _pressedIndex = -1;

    /// <summary>
    /// Raised when a step is clicked while <see cref="Clickable"/> is <see langword="true"/>.
    /// </summary>
    public event Action<int>? StepClicked;

    /// <summary>
    /// Raised whenever <see cref="CurrentIndex"/> changes.
    /// </summary>
    public event Action<int>? CurrentChanged;

    public MacSteps()
    {
        Padding = new MacThickness(4f);
        IsFocusable = true;
    }

    public MacSteps(MacOrientation orientation, bool clickable = false)
        : this()
    {
        _orientation = orientation;
        _clickable = clickable;
    }

    /// <summary>
    /// Ordered step items rendered by this stepper.
    /// </summary>
    public IReadOnlyList<MacStepItem> Items => _items;

    /// <summary>
    /// Zero-based index of the current active step, or <c>-1</c> when no steps exist.
    /// </summary>
    public int CurrentIndex
    {
        get => _currentIndex;
        set => SetCurrent(value);
    }

    /// <summary>
    /// Layout orientation of the step sequence (defaults to <see cref="MacOrientation.Horizontal"/>).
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
    /// When <see langword="true"/>, users can click any step to navigate directly to it and raise <see cref="StepClicked"/>.
    /// </summary>
    public bool Clickable
    {
        get => _clickable;
        set
        {
            if (_clickable == value) return;
            _clickable = value;
            if (!_clickable)
            {
                _hoveredIndex = -1;
                _pressedIndex = -1;
                Cursor = MacCursorType.Arrow;
            }
            InvalidateVisual();
        }
    }

    /// <summary>
    /// Appends a new step to the stepper. The first added step automatically becomes active at index 0.
    /// </summary>
    public MacSteps AddStep(string title, string? description = null, MacIconGlyph icon = MacIconGlyph.None)
    {
        bool isFirst = _items.Count == 0;
        var item = new MacStepItem(
            title ?? string.Empty,
            description,
            isFirst ? MacStepStatus.Active : MacStepStatus.Waiting,
            icon);

        _items.Add(item);
        if (isFirst)
        {
            _currentIndex = 0;
        }

        InvalidateMeasure();
        InvalidateVisual();
        return this;
    }

    /// <summary>
    /// Appends an existing <see cref="MacStepItem"/> to the stepper.
    /// </summary>
    public MacSteps AddStep(MacStepItem item)
    {
        if (item == null)
            throw new ArgumentNullException(nameof(item));

        bool isFirst = _items.Count == 0;
        _items.Add(item);
        if (isFirst && _currentIndex < 0)
        {
            _currentIndex = 0;
            if (item.Status == MacStepStatus.Waiting)
                item.Status = MacStepStatus.Active;
        }

        InvalidateMeasure();
        InvalidateVisual();
        return this;
    }

    /// <summary>
    /// Removes all steps from the stepper.
    /// </summary>
    public void ClearSteps()
    {
        if (_items.Count == 0)
            return;

        _items.Clear();
        _layouts.Clear();
        _currentIndex = -1;
        _hoveredIndex = -1;
        _pressedIndex = -1;
        InvalidateMeasure();
        InvalidateVisual();
    }

    /// <summary>
    /// Sets the active step index (clamped to valid bounds), updating preceding steps to
    /// <see cref="MacStepStatus.Completed"/>, the active step to <see cref="MacStepStatus.Active"/>,
    /// and trailing steps to <see cref="MacStepStatus.Waiting"/>.
    /// </summary>
    public void SetCurrent(int index)
    {
        if (_items.Count == 0)
            return;

        int clamped = MathHelper.Clamp(index, 0, _items.Count - 1);
        bool indexChanged = _currentIndex != clamped;
        _currentIndex = clamped;

        for (int i = 0; i < _items.Count; i++)
        {
            _items[i].Status = i < clamped
                ? MacStepStatus.Completed
                : i == clamped
                    ? MacStepStatus.Active
                    : MacStepStatus.Waiting;
        }

        InvalidateMeasure();
        InvalidateVisual();

        if (indexChanged)
        {
            CurrentChanged?.Invoke(_currentIndex);
        }
    }

    /// <summary>
    /// Advances to the next step when not already on the final step.
    /// </summary>
    public void Next()
    {
        if (_items.Count == 0)
            return;

        if (_currentIndex < _items.Count - 1)
            SetCurrent(_currentIndex + 1);
    }

    /// <summary>
    /// Returns to the previous step when not already on the first step.
    /// </summary>
    public void Previous()
    {
        if (_items.Count == 0)
            return;

        if (_currentIndex > 0)
            SetCurrent(_currentIndex - 1);
    }

    /// <summary>
    /// Marks the step at <paramref name="index"/> with <see cref="MacStepStatus.Error"/>.
    /// </summary>
    public void MarkError(int index)
    {
        if (index < 0 || index >= _items.Count)
            return;

        if (_items[index].Status == MacStepStatus.Error)
            return;

        _items[index].Status = MacStepStatus.Error;
        InvalidateVisual();
    }

    private static MacTextStyle CreateTitleStyle(MacTheme theme, MacStepStatus status, MacColor color, MacTextAlignment alignment) =>
        theme.Typography.Body with
        {
            FontSize = 13f,
            Weight = status == MacStepStatus.Waiting ? MacFontWeight.Medium : MacFontWeight.SemiBold,
            Color = color,
            Alignment = alignment,
            VerticalAlignment = MacVerticalAlignment.Top,
            Trimming = MacTextTrimming.CharacterEllipsis
        };

    private static MacTextStyle CreateDescriptionStyle(MacTheme theme, MacColor color, MacTextAlignment alignment) =>
        theme.Typography.Subheadline with
        {
            FontSize = 11.5f,
            LineHeight = 15f,
            Weight = MacFontWeight.Regular,
            Color = color,
            Alignment = alignment,
            VerticalAlignment = MacVerticalAlignment.Top,
            Trimming = MacTextTrimming.CharacterEllipsis,
            WordWrap = true
        };

    private static MacTextStyle CreateMedallionNumberStyle(MacTheme theme, MacColor color) =>
        theme.Typography.Body with
        {
            FontSize = 12.5f,
            Weight = MacFontWeight.SemiBold,
            Color = color,
            Alignment = MacTextAlignment.Center,
            VerticalAlignment = MacVerticalAlignment.Center,
            Trimming = MacTextTrimming.None
        };

    private void RebuildLayout(MacRect bounds, MacTheme theme)
    {
        _layouts.Clear();
        if (bounds.IsEmpty || _items.Count == 0)
            return;

        MacRect inner = bounds.Deflate(Padding);
        if (inner.IsEmpty)
            return;

        int count = _items.Count;

        if (_orientation == MacOrientation.Horizontal)
        {
            float colW = inner.Width / count;
            float medallionY = inner.Y + HaloPadding;
            float titleY = medallionY + MedallionSize + HorizontalTitleTopGap;
            float titleH = 18f;
            float descY = titleY + titleH + DescriptionTopGap;
            float descH = Math.Max(0f, inner.Bottom - descY);

            for (int i = 0; i < count; i++)
            {
                float colX = inner.X + (i * colW);
                float centerX = colX + (colW * 0.5f);
                MacRect medallionRect = new(
                    centerX - MedallionSize * 0.5f,
                    medallionY,
                    MedallionSize,
                    MedallionSize);

                float textPad = 6f;
                float textW = Math.Max(0f, colW - textPad * 2f);
                MacRect titleRect = new(colX + textPad, titleY, textW, titleH);
                MacRect descRect = !string.IsNullOrWhiteSpace(_items[i].Description) && descH > 0f
                    ? new MacRect(colX + textPad, descY, textW, descH)
                    : MacRect.Empty;

                MacRect hitRect = new(colX, inner.Y, colW, inner.Height);
                _layouts.Add(new StepLayout(medallionRect, titleRect, descRect, hitRect));
            }
        }
        else
        {
            float cursorY = inner.Y + HaloPadding;
            float medallionX = inner.X + HaloPadding;
            float textX = medallionX + MedallionSize + VerticalMedallionTextGap;
            float textW = Math.Max(0f, inner.Right - textX);

            for (int i = 0; i < count; i++)
            {
                MacStepItem item = _items[i];
                bool hasDesc = !string.IsNullOrWhiteSpace(item.Description);
                float titleH = 18f;
                float descH = 0f;

                if (hasDesc)
                {
                    MacTextStyle descStyle = CreateDescriptionStyle(theme, theme.SecondaryLabelColor, MacTextAlignment.Start);
                    MacSize measuredDesc = MacTextMetrics.Measure(item.Description, descStyle, Math.Max(60f, textW));
                    descH = measuredDesc.Height;
                }

                float textBlockH = hasDesc ? titleH + DescriptionTopGap + descH : titleH;
                float rowH = Math.Max(MedallionSize, textBlockH);

                MacRect medallionRect = new(medallionX, cursorY, MedallionSize, MedallionSize);
                float titleY = hasDesc
                    ? cursorY + 2f
                    : cursorY + (MedallionSize - titleH) * 0.5f;

                MacRect titleRect = new(textX, titleY, textW, titleH);
                MacRect descRect = hasDesc
                    ? new MacRect(textX, titleRect.Bottom + DescriptionTopGap, textW, descH)
                    : MacRect.Empty;

                MacRect hitRect = new(
                    inner.X,
                    cursorY - HaloPadding,
                    inner.Width,
                    rowH + (HaloPadding * 2f));

                _layouts.Add(new StepLayout(medallionRect, titleRect, descRect, hitRect));
                cursorY += rowH + VerticalStepSpacing;
            }
        }
    }

    private int HitTestStep(MacPoint point)
    {
        for (int i = 0; i < _layouts.Count; i++)
        {
            if (_layouts[i].HitBounds.Contains(point))
                return i;
        }

        return -1;
    }

    public override void OnPointerMoved(MacPointerEventArgs e)
    {
        if (!_clickable || !IsEnabled)
        {
            Cursor = MacCursorType.Arrow;
            return;
        }

        if (_layouts.Count == 0 && !Bounds.IsEmpty)
            RebuildLayout(Bounds, EffectiveTheme);

        int hit = HitTestStep(e.Position);
        Cursor = hit >= 0 ? MacCursorType.Hand : MacCursorType.Arrow;
        if (_hoveredIndex != hit)
        {
            _hoveredIndex = hit;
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
        if (!_clickable || !IsEnabled || e.Button != MacPointerButton.Left)
            return;

        if (_layouts.Count == 0 && !Bounds.IsEmpty)
            RebuildLayout(Bounds, EffectiveTheme);

        int hit = HitTestStep(e.Position);
        if (hit >= 0)
        {
            _pressedIndex = hit;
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

        if (!_clickable || !IsEnabled)
            return;

        int released = HitTestStep(e.Position);
        if (released == pressed && pressed < _items.Count)
        {
            SetCurrent(pressed);
            StepClicked?.Invoke(pressed);
        }
    }

    public override void OnKeyDown(MacKeyEventArgs e)
    {
        if (!_clickable || !IsEnabled || _items.Count == 0)
            return;

        switch (e.Key)
        {
            case MacKey.Left:
            case MacKey.Up:
                Previous();
                e.Handled = true;
                break;

            case MacKey.Right:
            case MacKey.Down:
                Next();
                e.Handled = true;
                break;

            case MacKey.Home:
                SetCurrent(0);
                e.Handled = true;
                break;

            case MacKey.End:
                SetCurrent(_items.Count - 1);
                e.Handled = true;
                break;
        }
    }

    protected override MacSize MeasureOverride(MacSize availableSize)
    {
        MacTheme theme = EffectiveTheme;
        if (_items.Count == 0)
            return new MacSize(Padding.Horizontal, MedallionSize + (HaloPadding * 2f) + Padding.Vertical);

        MacSize innerAvail = availableSize.Deflate(Padding);

        if (_orientation == MacOrientation.Horizontal)
        {
            float maxStepW = MinHorizontalStepWidth;
            bool anyDesc = false;

            for (int i = 0; i < _items.Count; i++)
            {
                MacTextStyle titleStyle = CreateTitleStyle(theme, _items[i].Status, theme.LabelColor, MacTextAlignment.Center);
                float titleW = MacTextMetrics.MeasureSingleLineWidth(_items[i].Title, titleStyle) + 16f;
                if (titleW > maxStepW)
                    maxStepW = titleW;

                if (!string.IsNullOrWhiteSpace(_items[i].Description))
                    anyDesc = true;
            }

            float naturalW = maxStepW * _items.Count;
            float finalInnerW = float.IsInfinity(innerAvail.Width)
                ? naturalW
                : innerAvail.Width;

            float colW = Math.Max(60f, finalInnerW / _items.Count);
            float maxDescH = 0f;
            if (anyDesc)
            {
                MacTextStyle descStyle = CreateDescriptionStyle(theme, theme.SecondaryLabelColor, MacTextAlignment.Center);
                for (int i = 0; i < _items.Count; i++)
                {
                    if (!string.IsNullOrWhiteSpace(_items[i].Description))
                    {
                        float h = MacTextMetrics.Measure(_items[i].Description, descStyle, Math.Max(48f, colW - 12f)).Height;
                        if (h > maxDescH)
                            maxDescH = h;
                    }
                }
            }

            float totalH = HaloPadding + MedallionSize + HorizontalTitleTopGap + 18f +
                           (maxDescH > 0f ? DescriptionTopGap + maxDescH : 0f) + HaloPadding;
            return new MacSize(finalInnerW + Padding.Horizontal, totalH + Padding.Vertical);
        }
        else
        {
            float textAvailW = float.IsInfinity(innerAvail.Width)
                ? 240f
                : Math.Max(80f, innerAvail.Width - (HaloPadding + MedallionSize + VerticalMedallionTextGap));

            float maxTextW = 0f;
            float totalH = HaloPadding * 2f;

            for (int i = 0; i < _items.Count; i++)
            {
                MacStepItem item = _items[i];
                MacTextStyle titleStyle = CreateTitleStyle(theme, item.Status, theme.LabelColor, MacTextAlignment.Start);
                float titleW = MacTextMetrics.MeasureSingleLineWidth(item.Title, titleStyle);
                if (titleW > maxTextW)
                    maxTextW = titleW;

                float rowH = MedallionSize;
                if (!string.IsNullOrWhiteSpace(item.Description))
                {
                    MacTextStyle descStyle = CreateDescriptionStyle(theme, theme.SecondaryLabelColor, MacTextAlignment.Start);
                    MacSize descSize = MacTextMetrics.Measure(item.Description, descStyle, textAvailW);
                    if (descSize.Width > maxTextW)
                        maxTextW = descSize.Width;

                    float blockH = 18f + DescriptionTopGap + descSize.Height;
                    if (blockH > rowH)
                        rowH = blockH;
                }

                totalH += rowH;
                if (i < _items.Count - 1)
                    totalH += VerticalStepSpacing;
            }

            float desiredInnerW = HaloPadding + MedallionSize + VerticalMedallionTextGap + maxTextW + 4f;
            if (!float.IsInfinity(innerAvail.Width) && innerAvail.Width > desiredInnerW)
                desiredInnerW = innerAvail.Width;

            return new MacSize(desiredInnerW + Padding.Horizontal, totalH + Padding.Vertical);
        }
    }

    protected override void ArrangeOverride(MacRect bounds)
    {
        RebuildLayout(bounds, EffectiveTheme);
    }

    protected override void OnRender(IMacCanvas canvas)
    {
        if (Bounds.IsEmpty || _items.Count == 0)
            return;

        MacTheme theme = EffectiveTheme;
        RebuildLayout(Bounds, theme);
        if (_layouts.Count == 0)
            return;

        MacColor errorRed = MacSystemColors.SystemRed.Resolve(theme.IsDark);
        MacColor neutralRail = theme.IsDark
            ? MacColor.FromRgba(255, 255, 255, 0.14)
            : MacColor.FromRgba(0, 0, 0, 0.12);

        // 1. Connecting progress hairline rails between medallions
        for (int i = 0; i < _layouts.Count - 1; i++)
        {
            MacRect from = _layouts[i].MedallionBounds;
            MacRect to = _layouts[i + 1].MedallionBounds;
            MacStepStatus fromStatus = _items[i].Status;

            MacColor railColor = fromStatus switch
            {
                MacStepStatus.Completed => theme.AccentColor,
                MacStepStatus.Error => errorRed.WithOpacity(0.55),
                _ => neutralRail
            };

            if (_orientation == MacOrientation.Horizontal)
            {
                float x1 = from.Right + ConnectorGap;
                float x2 = to.Left - ConnectorGap;
                if (x2 > x1 + 1f)
                {
                    canvas.DrawLine(
                        new MacPoint(x1, from.CenterY),
                        new MacPoint(x2, from.CenterY),
                        ApplyElementOpacity(railColor),
                        ConnectorThickness,
                        roundCap: true);
                }
            }
            else
            {
                float y1 = from.Bottom + 6f;
                float y2 = to.Top - 6f;
                if (y2 > y1 + 1f)
                {
                    canvas.DrawLine(
                        new MacPoint(from.CenterX, y1),
                        new MacPoint(from.CenterX, y2),
                        ApplyElementOpacity(railColor),
                        ConnectorThickness,
                        roundCap: true);
                }
            }
        }

        // 2. Circular medallions + title/description hierarchy
        MacTextAlignment textAlign = _orientation == MacOrientation.Horizontal
            ? MacTextAlignment.Center
            : MacTextAlignment.Start;

        for (int i = 0; i < _layouts.Count; i++)
        {
            MacStepItem item = _items[i];
            StepLayout layout = _layouts[i];
            bool hovered = _clickable && IsEnabled && _hoveredIndex == i;
            bool pressed = _clickable && IsEnabled && _pressedIndex == i;

            DrawMedallion(canvas, theme, layout.MedallionBounds, i, item, errorRed, hovered, pressed);

            MacColor titleColor = item.Status switch
            {
                MacStepStatus.Error => errorRed,
                MacStepStatus.Active => theme.LabelColor,
                MacStepStatus.Completed => theme.LabelColor,
                _ => hovered || pressed ? theme.LabelColor : theme.SecondaryLabelColor
            };

            if (!layout.TitleBounds.IsEmpty && !string.IsNullOrEmpty(item.Title))
            {
                MacTextStyle titleStyle = CreateTitleStyle(theme, item.Status, ApplyElementOpacity(titleColor), textAlign);
                canvas.DrawText(item.Title, layout.TitleBounds, titleStyle);
            }

            if (!layout.DescriptionBounds.IsEmpty && !string.IsNullOrWhiteSpace(item.Description))
            {
                MacColor descColor = item.Status == MacStepStatus.Error
                    ? errorRed.MultiplyOpacity(0.82)
                    : item.Status == MacStepStatus.Waiting
                        ? theme.TertiaryLabelColor
                        : theme.SecondaryLabelColor;

                MacTextStyle descStyle = CreateDescriptionStyle(theme, ApplyElementOpacity(descColor), textAlign);
                canvas.DrawText(item.Description!, layout.DescriptionBounds, descStyle);
            }
        }
    }

    private void DrawMedallion(
        IMacCanvas canvas,
        MacTheme theme,
        MacRect rect,
        int index,
        MacStepItem item,
        MacColor errorRed,
        bool hovered,
        bool pressed)
    {
        MacCornerRadius circleRadius = new(rect.Height * 0.5f);
        float glyphSize = 13.5f;
        MacRect glyphRect = new(
            rect.CenterX - glyphSize * 0.5f,
            rect.CenterY - glyphSize * 0.5f,
            glyphSize,
            glyphSize);

        // Keyboard focus ring on current active medallion
        if (_clickable && IsFocused && IsEnabled && index == _currentIndex)
        {
            canvas.DrawEllipse(
                rect.Inflate(3.5f, 3.5f),
                fill: null,
                stroke: ApplyElementOpacity(theme.FocusRingColor),
                strokeWidth: 2.5f);
        }

        switch (item.Status)
        {
            case MacStepStatus.Completed:
            {
                MacColor top = pressed ? theme.AccentDark : hovered ? theme.AccentLight.Lighten(6) : theme.AccentLight;
                MacColor bottom = pressed ? theme.AccentDark2 : theme.AccentColor;

                if (!pressed)
                {
                    MacBoxShadow shadow = new(0f, 1.5f, 4f, 0f, theme.AccentColor.WithOpacity(theme.IsDark ? 0.34 : 0.24));
                    canvas.DrawShadow(rect, circleRadius, shadow, squircle: false);
                }

                canvas.DrawEllipse(
                    rect,
                    MacLinearGradientBrush.Vertical(ApplyElementOpacity(top), ApplyElementOpacity(bottom)),
                    stroke: ApplyElementOpacity(theme.AccentDark2.WithOpacity(0.50)),
                    strokeWidth: 0.85f);

                canvas.DrawEllipse(
                    rect.Deflate(1f),
                    fill: null,
                    stroke: ApplyElementOpacity(MacColor.FromRgba(255, 255, 255, 0.26)),
                    strokeWidth: 0.75f);

                MacGlyphPaths.DrawGlyph(
                    canvas,
                    MacIconGlyph.Check,
                    glyphRect,
                    ApplyElementOpacity(theme.AccentForegroundColor),
                    strokeWidth: 2.0f);
                break;
            }

            case MacStepStatus.Active:
            {
                // Soft luminous outer glowing accent ring
                canvas.DrawEllipse(
                    rect.Inflate(4f, 4f),
                    new MacSolidBrush(ApplyElementOpacity(theme.AccentColor.WithOpacity(theme.IsDark ? 0.24 : 0.16))));

                canvas.DrawEllipse(
                    rect.Inflate(2f, 2f),
                    fill: null,
                    stroke: ApplyElementOpacity(theme.AccentColor.WithOpacity(theme.IsDark ? 0.72 : 0.60)),
                    strokeWidth: 1.5f);

                MacColor top = pressed ? theme.AccentDark : theme.AccentLight;
                MacColor bottom = pressed ? theme.AccentDark2 : theme.AccentColor;

                canvas.DrawEllipse(
                    rect,
                    MacLinearGradientBrush.Vertical(ApplyElementOpacity(top), ApplyElementOpacity(bottom)),
                    stroke: ApplyElementOpacity(theme.AccentDark2.WithOpacity(0.45)),
                    strokeWidth: 0.85f);

                canvas.DrawEllipse(
                    rect.Deflate(1f),
                    fill: null,
                    stroke: ApplyElementOpacity(MacColor.FromRgba(255, 255, 255, 0.32)),
                    strokeWidth: 0.75f);

                MacColor fg = ApplyElementOpacity(theme.AccentForegroundColor);
                if (item.Icon != MacIconGlyph.None)
                {
                    MacGlyphPaths.DrawGlyph(canvas, item.Icon, glyphRect, fg, strokeWidth: 1.75f);
                }
                else
                {
                    string num = (index + 1).ToString(CultureInfo.InvariantCulture);
                    canvas.DrawText(num, rect, CreateMedallionNumberStyle(theme, fg));
                }
                break;
            }

            case MacStepStatus.Error:
            {
                canvas.DrawEllipse(
                    rect.Inflate(3.5f, 3.5f),
                    new MacSolidBrush(ApplyElementOpacity(errorRed.WithOpacity(theme.IsDark ? 0.24 : 0.16))));

                MacColor top = pressed ? errorRed.Darken(14) : errorRed.Lighten(8);
                MacColor bottom = pressed ? errorRed.Darken(20) : errorRed.Darken(5);

                canvas.DrawEllipse(
                    rect,
                    MacLinearGradientBrush.Vertical(ApplyElementOpacity(top), ApplyElementOpacity(bottom)),
                    stroke: ApplyElementOpacity(errorRed.Darken(20).WithOpacity(0.60)),
                    strokeWidth: 0.85f);

                canvas.DrawEllipse(
                    rect.Deflate(1f),
                    fill: null,
                    stroke: ApplyElementOpacity(MacColor.FromRgba(255, 255, 255, 0.26)),
                    strokeWidth: 0.75f);

                MacGlyphPaths.DrawGlyph(
                    canvas,
                    MacIconGlyph.Close,
                    glyphRect,
                    ApplyElementOpacity(MacColor.White),
                    strokeWidth: 2.0f);
                break;
            }

            default: // Waiting
            {
                MacColor fill = theme.IsDark
                    ? MacColor.FromRgba(255, 255, 255, pressed ? 0.14 : hovered ? 0.10 : 0.06)
                    : MacColor.FromRgba(0, 0, 0, pressed ? 0.095 : hovered ? 0.065 : 0.04);

                MacColor border = hovered || pressed ? theme.BorderHigh : theme.BorderMid;

                canvas.DrawEllipse(
                    rect,
                    new MacSolidBrush(ApplyElementOpacity(fill)),
                    stroke: ApplyElementOpacity(border),
                    strokeWidth: 1.15f);

                // Subtle recessed inner hairline
                canvas.DrawEllipse(
                    rect.Deflate(1.1f),
                    fill: null,
                    stroke: ApplyElementOpacity(theme.IsDark
                        ? MacColor.FromRgba(0, 0, 0, 0.28)
                        : MacColor.FromRgba(255, 255, 255, 0.55)),
                    strokeWidth: 0.7f);

                MacColor fg = ApplyElementOpacity(hovered || pressed ? theme.LabelColor : theme.SecondaryLabelColor);
                if (item.Icon != MacIconGlyph.None)
                {
                    MacGlyphPaths.DrawGlyph(canvas, item.Icon, glyphRect, fg, strokeWidth: 1.6f);
                }
                else
                {
                    string num = (index + 1).ToString(CultureInfo.InvariantCulture);
                    canvas.DrawText(num, rect, CreateMedallionNumberStyle(theme, fg));
                }
                break;
            }
        }
    }

    private readonly record struct StepLayout(
        MacRect MedallionBounds,
        MacRect TitleBounds,
        MacRect DescriptionBounds,
        MacRect HitBounds);

    public override MacAccessibilityRole GetAccessibilityRole() => MacAccessibilityRole.List;

    public override string GetAccessibilityName()
    {
        if (!string.IsNullOrWhiteSpace(AccessibilityName))
            return AccessibilityName!;
        if (!string.IsNullOrWhiteSpace(Name))
            return Name!;
        return "Steps";
    }

    public override string? GetAccessibilityValue()
    {
        if (_items.Count == 0)
            return "0 steps";

        if (_currentIndex >= 0 && _currentIndex < _items.Count)
        {
            string title = _items[_currentIndex].Title;
            return !string.IsNullOrWhiteSpace(title)
                ? string.Format(CultureInfo.InvariantCulture, "Step {0} of {1}: {2}", _currentIndex + 1, _items.Count, title)
                : string.Format(CultureInfo.InvariantCulture, "Step {0} of {1}", _currentIndex + 1, _items.Count);
        }

        return string.Format(CultureInfo.InvariantCulture, "{0} steps", _items.Count);
    }
}
