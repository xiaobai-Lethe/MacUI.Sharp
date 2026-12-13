using MacUI.Sharp.Compatibility;
using MacUI.Sharp.Core;
using MacUI.Sharp.Primitives;

namespace MacUI.Sharp.Layout;

public enum MacGridUnitType
{
    Auto = 0,
    Pixel = 1,
    Star = 2
}

/// <summary>
/// Represents a column width or row height definition for <see cref="MacGrid"/>.
/// </summary>
public readonly record struct MacGridLength(float Value, MacGridUnitType UnitType)
{
    public static MacGridLength Auto => new(0f, MacGridUnitType.Auto);

    public static MacGridLength Pixels(float pixels) =>
        new(Math.Max(0f, pixels), MacGridUnitType.Pixel);

    public static MacGridLength Star(float weight = 1f) =>
        new(Math.Max(0.0001f, weight), MacGridUnitType.Star);

    public bool IsAuto => UnitType == MacGridUnitType.Auto;
    public bool IsPixel => UnitType == MacGridUnitType.Pixel;
    public bool IsStar => UnitType == MacGridUnitType.Star;
}

/// <summary>
/// Flexible two-dimensional row/column layout container supporting Pixels, Auto, and proportional Star tracks.
/// </summary>
public class MacGrid : MacElement
{
    private readonly record struct CellPlacement(int Row, int Column, int RowSpan, int ColumnSpan);

    private readonly Dictionary<MacElement, CellPlacement> _placements = new();
    private float _columnSpacing;
    private float _rowSpacing;

    public List<MacGridLength> Columns { get; } = new();
    public List<MacGridLength> Rows { get; } = new();

    public float ColumnSpacing
    {
        get => _columnSpacing;
        set
        {
            float clamped = Math.Max(0f, value);
            if (Math.Abs(_columnSpacing - clamped) < 0.001f) return;
            _columnSpacing = clamped;
            InvalidateMeasure();
            InvalidateVisual();
        }
    }

    public float RowSpacing
    {
        get => _rowSpacing;
        set
        {
            float clamped = Math.Max(0f, value);
            if (Math.Abs(_rowSpacing - clamped) < 0.001f) return;
            _rowSpacing = clamped;
            InvalidateMeasure();
            InvalidateVisual();
        }
    }

    /// <summary>
    /// Adds a child element positioned at the specified row, column, and span.
    /// </summary>
    public MacGrid Add(MacElement child, int row = 0, int col = 0, int rowSpan = 1, int colSpan = 1)
    {
        if (child == null)
            throw new ArgumentNullException(nameof(child));

        _placements[child] = new CellPlacement(
            Math.Max(0, row),
            Math.Max(0, col),
            Math.Max(1, rowSpan),
            Math.Max(1, colSpan));

        AddChild(child);
        return this;
    }

    protected override void OnChildRemoved(MacElement child)
    {
        _placements.Remove(child);
    }

    protected override void OnChildrenCleared()
    {
        _placements.Clear();
    }

    protected override MacSize MeasureOverride(MacSize availableSize)
    {
        MacSize inner = availableSize.Deflate(Padding);
        int colCount = Math.Max(1, Columns.Count);
        int rowCount = Math.Max(1, Rows.Count);

        MacGridLength[] colDefs = ResolveDefinitions(Columns, colCount);
        MacGridLength[] rowDefs = ResolveDefinitions(Rows, rowCount);

        float[] colSizes = new float[colCount];
        float[] rowSizes = new float[rowCount];

        for (int c = 0; c < colCount; c++)
        {
            if (colDefs[c].IsPixel)
                colSizes[c] = colDefs[c].Value;
        }

        for (int r = 0; r < rowCount; r++)
        {
            if (rowDefs[r].IsPixel)
                rowSizes[r] = rowDefs[r].Value;
        }

        // Pass 1: Measure children in Pixel/Auto tracks to determine Auto sizes
        for (int i = 0; i < Children.Count; i++)
        {
            MacElement child = Children[i];
            if (!child.IsVisible) continue;

            CellPlacement cell = GetClampedPlacement(child, rowCount, colCount);
            bool hasStarCol = SpansUnitType(colDefs, cell.Column, cell.ColumnSpan, MacGridUnitType.Star);
            bool hasStarRow = SpansUnitType(rowDefs, cell.Row, cell.RowSpan, MacGridUnitType.Star);

            float availW = hasStarCol ? inner.Width : ComputeFixedOrAutoConstraint(colDefs, colSizes, cell.Column, cell.ColumnSpan, ColumnSpacing);
            float availH = hasStarRow ? inner.Height : ComputeFixedOrAutoConstraint(rowDefs, rowSizes, cell.Row, cell.RowSpan, RowSpacing);

            MacSize measured = child.Measure(new MacSize(availW, availH));

            if (cell.ColumnSpan == 1 && colDefs[cell.Column].IsAuto)
                colSizes[cell.Column] = Math.Max(colSizes[cell.Column], measured.Width);
            if (cell.RowSpan == 1 && rowDefs[cell.Row].IsAuto)
                rowSizes[cell.Row] = Math.Max(rowSizes[cell.Row], measured.Height);
        }

        // Distribute Star columns & rows
        DistributeStarTracks(colDefs, colSizes, inner.Width, ColumnSpacing, true, rowCount, colCount);
        DistributeStarTracks(rowDefs, rowSizes, inner.Height, RowSpacing, false, rowCount, colCount);

        // Pass 2: Re-measure children with resolved track dimensions so wrapping/Auto rows adjust accurately
        for (int i = 0; i < Children.Count; i++)
        {
            MacElement child = Children[i];
            if (!child.IsVisible) continue;

            CellPlacement cell = GetClampedPlacement(child, rowCount, colCount);
            float cellW = SumSpan(colSizes, cell.Column, cell.ColumnSpan, ColumnSpacing);
            bool isAutoRow = cell.RowSpan == 1 && rowDefs[cell.Row].IsAuto;
            float cellH = isAutoRow ? float.PositiveInfinity : SumSpan(rowSizes, cell.Row, cell.RowSpan, RowSpacing);

            MacSize measured = child.Measure(new MacSize(cellW, cellH));
            if (isAutoRow)
                rowSizes[cell.Row] = Math.Max(rowSizes[cell.Row], measured.Height);
        }

        float totalW = SumAll(colSizes, ColumnSpacing) + Padding.Horizontal;
        float totalH = SumAll(rowSizes, RowSpacing) + Padding.Vertical;
        return new MacSize(totalW, totalH);
    }

    protected override void ArrangeOverride(MacRect bounds)
    {
        MacRect inner = bounds.Deflate(Padding);
        int colCount = Math.Max(1, Columns.Count);
        int rowCount = Math.Max(1, Rows.Count);

        MacGridLength[] colDefs = ResolveDefinitions(Columns, colCount);
        MacGridLength[] rowDefs = ResolveDefinitions(Rows, rowCount);

        float[] colSizes = new float[colCount];
        float[] rowSizes = new float[rowCount];

        for (int c = 0; c < colCount; c++)
            if (colDefs[c].IsPixel) colSizes[c] = colDefs[c].Value;
        for (int r = 0; r < rowCount; r++)
            if (rowDefs[r].IsPixel) rowSizes[r] = rowDefs[r].Value;

        for (int i = 0; i < Children.Count; i++)
        {
            MacElement child = Children[i];
            if (!child.IsVisible) continue;

            CellPlacement cell = GetClampedPlacement(child, rowCount, colCount);
            if (cell.ColumnSpan == 1 && colDefs[cell.Column].IsAuto)
                colSizes[cell.Column] = Math.Max(colSizes[cell.Column], child.DesiredSize.Width);
            if (cell.RowSpan == 1 && rowDefs[cell.Row].IsAuto)
                rowSizes[cell.Row] = Math.Max(rowSizes[cell.Row], child.DesiredSize.Height);
        }

        DistributeStarTracks(colDefs, colSizes, inner.Width, ColumnSpacing, true, rowCount, colCount);
        DistributeStarTracks(rowDefs, rowSizes, inner.Height, RowSpacing, false, rowCount, colCount);

        // Compute prefix offsets
        float[] colOffsets = BuildOffsets(colSizes, inner.X, ColumnSpacing);
        float[] rowOffsets = BuildOffsets(rowSizes, inner.Y, RowSpacing);

        for (int i = 0; i < Children.Count; i++)
        {
            MacElement child = Children[i];
            if (!child.IsVisible) continue;

            CellPlacement cell = GetClampedPlacement(child, rowCount, colCount);
            float x = colOffsets[cell.Column];
            float y = rowOffsets[cell.Row];
            float w = SumSpan(colSizes, cell.Column, cell.ColumnSpan, ColumnSpacing);
            float h = SumSpan(rowSizes, cell.Row, cell.RowSpan, RowSpacing);

            child.Arrange(new MacRect(x, y, w, h));
        }
    }

    private void DistributeStarTracks(
        MacGridLength[] defs,
        float[] sizes,
        float availableLength,
        float spacing,
        bool isColumn,
        int rowCount,
        int colCount)
    {
        float totalStars = 0f;
        float usedFixed = Math.Max(0, defs.Length - 1) * spacing;

        for (int i = 0; i < defs.Length; i++)
        {
            if (defs[i].IsStar)
                totalStars += defs[i].Value;
            else
                usedFixed += sizes[i];
        }

        if (totalStars <= 0f)
            return;

        if (!float.IsInfinity(availableLength))
        {
            float remaining = Math.Max(0f, availableLength - usedFixed);
            for (int i = 0; i < defs.Length; i++)
            {
                if (defs[i].IsStar)
                    sizes[i] = remaining * (defs[i].Value / totalStars);
            }
            return;
        }

        // Unconstrained measure: derive unit star size from children's desired sizes
        float maxPerStarUnit = 0f;
        for (int i = 0; i < Children.Count; i++)
        {
            MacElement child = Children[i];
            if (!child.IsVisible) continue;

            CellPlacement cell = GetClampedPlacement(child, rowCount, colCount);
            int idx = isColumn ? cell.Column : cell.Row;
            int span = isColumn ? cell.ColumnSpan : cell.RowSpan;
            if (span == 1 && defs[idx].IsStar)
            {
                float desired = isColumn ? child.DesiredSize.Width : child.DesiredSize.Height;
                float unit = desired / defs[idx].Value;
                if (unit > maxPerStarUnit)
                    maxPerStarUnit = unit;
            }
        }

        for (int i = 0; i < defs.Length; i++)
        {
            if (defs[i].IsStar)
                sizes[i] = maxPerStarUnit * defs[i].Value;
        }
    }

    private CellPlacement GetClampedPlacement(MacElement child, int rowCount, int colCount)
    {
        if (!_placements.TryGetValue(child, out CellPlacement raw))
            raw = new CellPlacement(0, 0, 1, 1);

        int row = MathHelper.Clamp(raw.Row, 0, rowCount - 1);
        int col = MathHelper.Clamp(raw.Column, 0, colCount - 1);
        int rowSpan = MathHelper.Clamp(raw.RowSpan, 1, rowCount - row);
        int colSpan = MathHelper.Clamp(raw.ColumnSpan, 1, colCount - col);
        return new CellPlacement(row, col, rowSpan, colSpan);
    }

    private static MacGridLength[] ResolveDefinitions(List<MacGridLength> list, int count)
    {
        var arr = new MacGridLength[count];
        for (int i = 0; i < count; i++)
            arr[i] = i < list.Count ? list[i] : MacGridLength.Star(1f);
        return arr;
    }

    private static bool SpansUnitType(MacGridLength[] defs, int start, int span, MacGridUnitType unit)
    {
        for (int i = start; i < start + span; i++)
            if (defs[i].UnitType == unit) return true;
        return false;
    }

    private static float ComputeFixedOrAutoConstraint(MacGridLength[] defs, float[] sizes, int start, int span, float spacing)
    {
        float sum = Math.Max(0, span - 1) * spacing;
        for (int i = start; i < start + span; i++)
        {
            if (defs[i].IsAuto)
                return float.PositiveInfinity;
            sum += sizes[i];
        }
        return sum;
    }

    private static float SumSpan(float[] sizes, int start, int span, float spacing)
    {
        float sum = Math.Max(0, span - 1) * spacing;
        for (int i = start; i < start + span; i++)
            sum += sizes[i];
        return sum;
    }

    private static float SumAll(float[] sizes, float spacing)
    {
        if (sizes.Length == 0) return 0f;
        float sum = (sizes.Length - 1) * spacing;
        for (int i = 0; i < sizes.Length; i++)
            sum += sizes[i];
        return sum;
    }

    private static float[] BuildOffsets(float[] sizes, float origin, float spacing)
    {
        var offsets = new float[sizes.Length];
        float cursor = origin;
        for (int i = 0; i < sizes.Length; i++)
        {
            offsets[i] = cursor;
            cursor += sizes[i] + spacing;
        }
        return offsets;
    }
}
