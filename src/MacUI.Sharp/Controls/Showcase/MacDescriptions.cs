using System.Globalization;
using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Compatibility;
using MacUI.Sharp.Core;
using MacUI.Sharp.Primitives;
using MacUI.Sharp.Theme;

namespace MacUI.Sharp.Controls;

/// <summary>
/// Key-value detail entry displayed within a <see cref="MacDescriptions"/> grouped specification table.
/// </summary>
public sealed record MacDescriptionItem(
    string Label,
    string Value,
    int ColumnSpan = 1,
    MacColor? ValueColor = null);

/// <summary>
/// Authentic Apple macOS System Information / System Settings grouped key-value detail grid.
/// Renders an inset-grouped Squircle container with crisp hairline dividers, muted secondary labels,
/// and high-contrast primary values adapting automatically to Classic Sequoia and Liquid Glass themes.
/// </summary>
public sealed class MacDescriptions : MacElement
{
    private const float TitleRowHeight = 20f;
    private const float TitleBottomGap = 8f;
    private const float BorderedCellPadX = 14f;
    private const float BorderedCellPadY = 10f;
    private const float BorderlessCellPadX = 10f;
    private const float BorderlessCellPadY = 9f;
    private const float LabelValueGap = 3f;
    private const float SingleColumnMinLabelWidth = 110f;

    private readonly List<MacDescriptionItem> _items = new();
    private string? _title;
    private int _columns = 2;
    private bool _bordered = true;

    public MacDescriptions(string? title = null, int columns = 2, bool bordered = true)
    {
        _title = title;
        _columns = Math.Max(1, columns);
        _bordered = bordered;
        IsHitTestVisible = false;
    }

    /// <summary>
    /// Optional section title displayed above the grouped key-value table.
    /// </summary>
    public string? Title
    {
        get => _title;
        set
        {
            if (string.Equals(_title, value, StringComparison.Ordinal)) return;
            _title = value;
            InvalidateMeasure();
            InvalidateVisual();
        }
    }

    /// <summary>
    /// Number of logical columns per row (defaults to 2).
    /// </summary>
    public int Columns
    {
        get => _columns;
        set
        {
            int clamped = Math.Max(1, value);
            if (_columns == clamped) return;
            _columns = clamped;
            InvalidateMeasure();
            InvalidateVisual();
        }
    }

    /// <summary>
    /// When true, renders the Apple inset-grouped Squircle card shell with cell borders and hairline dividers.
    /// When false, renders a clean frameless key-value grid separated only by subtle horizontal hairlines.
    /// </summary>
    public bool Bordered
    {
        get => _bordered;
        set
        {
            if (_bordered == value) return;
            _bordered = value;
            InvalidateMeasure();
            InvalidateVisual();
        }
    }

    /// <summary>
    /// Ordered description entries currently bound to the grid.
    /// </summary>
    public IReadOnlyList<MacDescriptionItem> Items => _items;

    public MacDescriptions AddItem(MacDescriptionItem item)
    {
        if (item == null) throw new ArgumentNullException(nameof(item));
        _items.Add(item);
        InvalidateMeasure();
        InvalidateVisual();
        return this;
    }

    public MacDescriptions AddItem(string label, string value, int colSpan = 1, MacColor? valueColor = null)
    {
        _items.Add(new MacDescriptionItem(label ?? string.Empty, value ?? string.Empty, Math.Max(1, colSpan), valueColor));
        InvalidateMeasure();
        InvalidateVisual();
        return this;
    }

    public MacDescriptions AddItems(IEnumerable<MacDescriptionItem> items)
    {
        if (items == null) throw new ArgumentNullException(nameof(items));
        foreach (MacDescriptionItem item in items)
        {
            if (item != null)
                _items.Add(item);
        }

        InvalidateMeasure();
        InvalidateVisual();
        return this;
    }

    public MacDescriptions ClearItems()
    {
        if (_items.Count == 0) return this;
        _items.Clear();
        InvalidateMeasure();
        InvalidateVisual();
        return this;
    }

    protected override MacSize MeasureOverride(MacSize availableSize)
    {
        MacTheme theme = EffectiveTheme;
        MacSize innerAvail = availableSize.Deflate(Padding);

        float titleAreaH = ComputeTitleAreaHeight();
        float availW = float.IsInfinity(innerAvail.Width) ? Math.Max(320f, _columns * 190f) : Math.Max(120f, innerAvail.Width);

        List<RowLayout> rows = BuildRows(theme, availW);
        float tableH = 0f;
        for (int i = 0; i < rows.Count; i++)
        {
            tableH += rows[i].Height;
        }

        if (rows.Count == 0 && _bordered)
        {
            tableH = 44f;
        }

        return new MacSize(availW + Padding.Horizontal, titleAreaH + tableH + Padding.Vertical);
    }

    protected override void OnRender(IMacCanvas canvas)
    {
        if (Bounds.IsEmpty)
            return;

        MacTheme theme = EffectiveTheme;
        MacRect inner = Bounds.Deflate(Padding);
        if (inner.IsEmpty)
            return;

        float titleAreaH = ComputeTitleAreaHeight();

        // Optional macOS section title above the grouped detail card
        if (!string.IsNullOrWhiteSpace(_title))
        {
            MacTextStyle titleStyle = CreateTitleStyle(theme);
            MacRect titleRect = new(inner.X + 4f, inner.Y, Math.Max(0f, inner.Width - 8f), TitleRowHeight);
            canvas.DrawText(_title!, titleRect, titleStyle);
        }

        MacRect tableRect = new(
            inner.X,
            inner.Y + titleAreaH,
            inner.Width,
            Math.Max(0f, inner.Height - titleAreaH));
        if (tableRect.IsEmpty)
            return;

        float cornerValue = theme.IsLiquidGlass ? 14f : 10f;
        MacCornerRadius corner = new(cornerValue);

        if (_bordered)
        {
            DrawBorderedContainer(canvas, theme, tableRect, corner);
        }

        List<RowLayout> rows = BuildRows(theme, tableRect.Width);
        if (rows.Count == 0)
            return;

        canvas.Save();
        try
        {
            if (_bordered)
            {
                canvas.ClipRoundRect(tableRect, corner, squircle: true);
            }

            float colWidth = tableRect.Width / _columns;
            float y = tableRect.Y;
            MacColor dividerColor = ApplyElementOpacity(theme.SeparatorColor);
            MacColor altRowTint = ApplyElementOpacity(
                theme.IsDark
                    ? MacColor.FromRgba(255, 255, 255, 0.022)
                    : MacColor.FromRgba(0, 0, 0, 0.018));

            for (int r = 0; r < rows.Count; r++)
            {
                RowLayout row = rows[r];
                float rowH = row.Height;

                // Subtle alternating surface sheen inside bordered tables for scannable rows
                if (_bordered && (r % 2 == 1))
                {
                    canvas.DrawRect(
                        new MacRect(tableRect.X, y, tableRect.Width, rowH),
                        new MacSolidBrush(altRowTint));
                }

                // Horizontal hairline divider between rows
                if (r > 0)
                {
                    float inset = _bordered ? 0f : BorderlessCellPadX;
                    canvas.DrawLine(
                        new MacPoint(tableRect.Left + inset, y),
                        new MacPoint(tableRect.Right - inset, y),
                        dividerColor,
                        1f,
                        roundCap: false);
                }

                for (int c = 0; c < row.Cells.Count; c++)
                {
                    CellLayout cell = row.Cells[c];
                    float cellX = tableRect.X + cell.ColumnStart * colWidth;
                    float cellW = cell.ColumnSpan * colWidth;
                    MacRect cellRect = new(cellX, y, cellW, rowH);

                    // Vertical hairline divider between adjacent columns in bordered tables
                    if (_bordered && c > 0)
                    {
                        canvas.DrawLine(
                            new MacPoint(cellX, y),
                            new MacPoint(cellX, y + rowH),
                            dividerColor,
                            1f,
                            roundCap: false);
                    }

                    DrawCell(canvas, theme, cellRect, cell.Item);
                }

                y += rowH;
            }
        }
        finally
        {
            canvas.Restore();
        }

        // Crisp outer hairline stroke drawn above clipped interior lines so perimeter stays clean
        if (_bordered)
        {
            MacColor borderStroke = theme.IsLiquidGlass
                ? (theme.IsDark ? MacColor.FromRgba(255, 255, 255, 0.16) : theme.BorderLow)
                : (theme.IsDark ? MacColor.FromRgba(255, 255, 255, 0.09) : theme.BorderLow);

            canvas.DrawRoundRect(
                tableRect,
                corner,
                fill: null,
                stroke: ApplyElementOpacity(borderStroke),
                strokeWidth: 1f,
                squircle: true);

            // Top specular highlight rim
            if (theme.IsLiquidGlass && theme.CardGlass.TopSpecularHighlight.HasValue)
            {
                float inset = Math.Min(cornerValue, tableRect.Width * 0.22f);
                canvas.DrawLine(
                    new MacPoint(tableRect.Left + inset, tableRect.Top + 0.8f),
                    new MacPoint(tableRect.Right - inset, tableRect.Top + 0.8f),
                    ApplyElementOpacity(theme.CardGlass.TopSpecularHighlight.Value),
                    0.95f,
                    roundCap: true);
            }
            else if (theme.IsDark)
            {
                float inset = Math.Min(cornerValue, tableRect.Width * 0.20f);
                canvas.DrawLine(
                    new MacPoint(tableRect.Left + inset, tableRect.Top + 0.75f),
                    new MacPoint(tableRect.Right - inset, tableRect.Top + 0.75f),
                    ApplyElementOpacity(MacColor.FromRgba(255, 255, 255, 0.10)),
                    0.85f,
                    roundCap: true);
            }
        }
    }

    private void DrawBorderedContainer(IMacCanvas canvas, MacTheme theme, MacRect rect, MacCornerRadius corner)
    {
        MacBoxShadow shadow = new(
            0f,
            theme.IsLiquidGlass ? 4f : 1.5f,
            theme.IsLiquidGlass ? 16f : 5f,
            0f,
            MacColor.FromRgba(0, 0, 0, theme.IsDark ? 0.28 : 0.06));
        canvas.DrawShadow(rect, corner, shadow, squircle: true);

        if (theme.IsLiquidGlass)
        {
            canvas.DrawBackdropBlur(rect, corner, theme.CardGlass, squircle: true);
        }
        else
        {
            canvas.DrawRoundRect(
                rect,
                corner,
                new MacSolidBrush(ApplyElementOpacity(theme.CardBackground)),
                stroke: null,
                strokeWidth: 0f,
                squircle: true);
        }
    }

    private void DrawCell(IMacCanvas canvas, MacTheme theme, MacRect cellRect, MacDescriptionItem item)
    {
        float padX = _bordered ? BorderedCellPadX : BorderlessCellPadX;
        float padY = _bordered ? BorderedCellPadY : BorderlessCellPadY;

        float contentX = cellRect.X + padX;
        float contentW = Math.Max(0f, cellRect.Width - padX * 2f);
        if (contentW <= 1f)
            return;

        MacTextStyle labelStyle = CreateLabelStyle(theme);
        MacColor valueColor = item.ValueColor ?? theme.LabelColor;
        MacTextStyle valueStyle = CreateValueStyle(theme, ApplyElementOpacity(valueColor));

        // Single-column System Settings row: key left, crisp value right-aligned
        if (_columns == 1 && contentW >= 200f)
        {
            float labelW = Math.Min(Math.Max(SingleColumnMinLabelWidth, contentW * 0.38f), contentW - 60f);
            float valueX = contentX + labelW + 12f;
            float valueW = Math.Max(24f, cellRect.Right - padX - valueX);

            MacTextStyle rowLabelStyle = labelStyle with
            {
                FontSize = 12.5f,
                VerticalAlignment = MacVerticalAlignment.Center,
                WordWrap = true
            };
            MacTextStyle rowValueStyle = valueStyle with
            {
                Alignment = MacTextAlignment.End,
                VerticalAlignment = MacVerticalAlignment.Center,
                WordWrap = true
            };

            canvas.DrawText(item.Label, new MacRect(contentX, cellRect.Y + padY, labelW, Math.Max(0f, cellRect.Height - padY * 2f)), rowLabelStyle);
            canvas.DrawText(item.Value, new MacRect(valueX, cellRect.Y + padY, valueW, Math.Max(0f, cellRect.Height - padY * 2f)), rowValueStyle);
            return;
        }

        // Multi-column macOS System Information stacked cell: secondary label over primary value
        float labelH = string.IsNullOrEmpty(item.Label)
            ? 0f
            : MacTextMetrics.Measure(item.Label, labelStyle, contentW).Height;
        float valueH = string.IsNullOrEmpty(item.Value)
            ? 0f
            : MacTextMetrics.Measure(item.Value, valueStyle, contentW).Height;

        float totalTextH = labelH + (labelH > 0f && valueH > 0f ? LabelValueGap : 0f) + valueH;
        float startY = cellRect.Y + Math.Max(padY, (cellRect.Height - totalTextH) * 0.5f);

        if (!string.IsNullOrEmpty(item.Label))
        {
            canvas.DrawText(item.Label, new MacRect(contentX, startY, contentW, labelH + 2f), labelStyle);
            startY += labelH + LabelValueGap;
        }

        if (!string.IsNullOrEmpty(item.Value))
        {
            canvas.DrawText(item.Value, new MacRect(contentX, startY, contentW, valueH + 2f), valueStyle);
        }
    }

    private List<RowLayout> BuildRows(MacTheme theme, float tableWidth)
    {
        var rows = new List<RowLayout>();
        if (_items.Count == 0)
            return rows;

        float colWidth = Math.Max(40f, tableWidth / _columns);
        float padX = _bordered ? BorderedCellPadX : BorderlessCellPadX;
        float padY = _bordered ? BorderedCellPadY : BorderlessCellPadY;

        MacTextStyle labelStyle = CreateLabelStyle(theme);
        MacTextStyle valueStyle = CreateValueStyle(theme, theme.LabelColor);

        var currentCells = new List<CellLayout>();
        int colCursor = 0;

        for (int i = 0; i < _items.Count; i++)
        {
            MacDescriptionItem item = _items[i];
            int span = MathHelper.Clamp(item.ColumnSpan, 1, _columns);

            if (colCursor + span > _columns && currentCells.Count > 0)
            {
                // Extend final cell in previous row cleanly to the right edge to avoid orphaned dead cells
                CellLayout last = currentCells[currentCells.Count - 1];
                currentCells[currentCells.Count - 1] = new CellLayout(
                    last.Item,
                    last.ColumnStart,
                    _columns - last.ColumnStart);

                rows.Add(FinalizeRow(currentCells, colWidth, padX, padY, labelStyle, valueStyle));
                currentCells = new List<CellLayout>();
                colCursor = 0;
            }

            currentCells.Add(new CellLayout(item, colCursor, span));
            colCursor += span;

            if (colCursor >= _columns)
            {
                rows.Add(FinalizeRow(currentCells, colWidth, padX, padY, labelStyle, valueStyle));
                currentCells = new List<CellLayout>();
                colCursor = 0;
            }
        }

        if (currentCells.Count > 0)
        {
            rows.Add(FinalizeRow(currentCells, colWidth, padX, padY, labelStyle, valueStyle));
        }

        return rows;
    }

    private RowLayout FinalizeRow(
        List<CellLayout> cells,
        float colWidth,
        float padX,
        float padY,
        MacTextStyle labelStyle,
        MacTextStyle valueStyle)
    {
        float minRowH = _columns == 1 ? 38f : (_bordered ? 50f : 44f);
        float maxH = minRowH;

        for (int i = 0; i < cells.Count; i++)
        {
            CellLayout cell = cells[i];
            float cellW = cell.ColumnSpan * colWidth;
            float contentW = Math.Max(32f, cellW - padX * 2f);

            float cellH;
            if (_columns == 1 && contentW >= 200f)
            {
                float labelW = Math.Min(Math.Max(SingleColumnMinLabelWidth, contentW * 0.38f), contentW - 60f);
                float valueW = Math.Max(24f, contentW - labelW - 12f);
                float lh = MacTextMetrics.Measure(cell.Item.Label, labelStyle with { FontSize = 12.5f, WordWrap = true }, labelW).Height;
                float vh = MacTextMetrics.Measure(cell.Item.Value, valueStyle with { WordWrap = true }, valueW).Height;
                cellH = Math.Max(lh, vh) + padY * 2f;
            }
            else
            {
                float lh = string.IsNullOrEmpty(cell.Item.Label)
                    ? 0f
                    : MacTextMetrics.Measure(cell.Item.Label, labelStyle, contentW).Height;
                float vh = string.IsNullOrEmpty(cell.Item.Value)
                    ? 0f
                    : MacTextMetrics.Measure(cell.Item.Value, valueStyle, contentW).Height;
                cellH = lh + (lh > 0f && vh > 0f ? LabelValueGap : 0f) + vh + padY * 2f;
            }

            if (cellH > maxH) maxH = cellH;
        }

        return new RowLayout(cells, (float)Math.Ceiling(maxH));
    }

    private float ComputeTitleAreaHeight() =>
        string.IsNullOrWhiteSpace(_title) ? 0f : TitleRowHeight + TitleBottomGap;

    private MacTextStyle CreateTitleStyle(MacTheme theme) =>
        theme.Typography.GetStyle(
            MacTypographyRole.Headline,
            ApplyElementOpacity(theme.LabelColor),
            MacTextAlignment.Start) with
        {
            FontSize = 13.5f,
            Weight = MacFontWeight.SemiBold,
            LetterSpacing = -0.05f,
            VerticalAlignment = MacVerticalAlignment.Center
        };

    private MacTextStyle CreateLabelStyle(MacTheme theme) =>
        theme.Typography.Subheadline with
        {
            FontSize = 11f,
            Weight = MacFontWeight.Medium,
            LetterSpacing = 0.08f,
            LineHeight = 14.5f,
            Color = ApplyElementOpacity(theme.SecondaryLabelColor),
            Alignment = MacTextAlignment.Start,
            VerticalAlignment = MacVerticalAlignment.Top,
            WordWrap = true,
            Trimming = MacTextTrimming.None
        };

    private static MacTextStyle CreateValueStyle(MacTheme theme, MacColor color) =>
        theme.Typography.Body with
        {
            FontSize = 13f,
            Weight = MacFontWeight.Medium,
            LetterSpacing = -0.02f,
            LineHeight = 17.5f,
            Color = color,
            Alignment = MacTextAlignment.Start,
            VerticalAlignment = MacVerticalAlignment.Top,
            WordWrap = true,
            Trimming = MacTextTrimming.None
        };

    private readonly struct CellLayout
    {
        public CellLayout(MacDescriptionItem item, int columnStart, int columnSpan)
        {
            Item = item;
            ColumnStart = columnStart;
            ColumnSpan = columnSpan;
        }

        public MacDescriptionItem Item { get; }
        public int ColumnStart { get; }
        public int ColumnSpan { get; }
    }

    private sealed class RowLayout
    {
        public RowLayout(List<CellLayout> cells, float height)
        {
            Cells = cells;
            Height = height;
        }

        public List<CellLayout> Cells { get; }
        public float Height { get; }
    }

    public override MacAccessibilityRole GetAccessibilityRole() => MacAccessibilityRole.DataGrid;

    public override string GetAccessibilityName()
    {
        if (!string.IsNullOrWhiteSpace(AccessibilityName))
            return AccessibilityName!;
        if (!string.IsNullOrWhiteSpace(_title))
            return _title!;
        if (!string.IsNullOrWhiteSpace(Name))
            return Name!;
        return "Descriptions";
    }

    public override string? GetAccessibilityValue() =>
        _items.Count == 1
            ? "1 item"
            : string.Format(CultureInfo.InvariantCulture, "{0} items", _items.Count);
}
