using MacUI.Sharp.Core;
using MacUI.Sharp.Primitives;

namespace MacUI.Sharp.Layout;

/// <summary>
/// Grid layout panel that arranges all visible child elements into equal-sized cells.
/// Automatically infers missing <see cref="Columns"/> or <see cref="Rows"/> counts when set to <c>0</c>.
/// </summary>
public class MacUniformGrid : MacElement
{
    private int _columns;
    private int _rows;
    private float _spacing = 8f;

    public MacUniformGrid(int columns = 0, int rows = 0, float spacing = 8f)
    {
        _columns = Math.Max(0, columns);
        _rows = Math.Max(0, rows);
        _spacing = Math.Max(0f, spacing);
    }

    /// <summary>
    /// Number of columns, or <c>0</c> to auto-infer from the visible child count and <see cref="Rows"/>.
    /// </summary>
    public int Columns
    {
        get => _columns;
        set
        {
            int clamped = Math.Max(0, value);
            if (_columns == clamped) return;
            _columns = clamped;
            InvalidateMeasure();
            InvalidateVisual();
        }
    }

    /// <summary>
    /// Number of rows, or <c>0</c> to auto-infer from the visible child count and <see cref="Columns"/>.
    /// </summary>
    public int Rows
    {
        get => _rows;
        set
        {
            int clamped = Math.Max(0, value);
            if (_rows == clamped) return;
            _rows = clamped;
            InvalidateMeasure();
            InvalidateVisual();
        }
    }

    /// <summary>
    /// Uniform spacing between adjacent columns and rows in DIPs.
    /// </summary>
    public float Spacing
    {
        get => _spacing;
        set
        {
            float clamped = Math.Max(0f, value);
            if (Math.Abs(_spacing - clamped) < 0.001f) return;
            _spacing = clamped;
            InvalidateMeasure();
            InvalidateVisual();
        }
    }

    public MacUniformGrid Add(MacElement child)
    {
        AddChild(child);
        return this;
    }

    public MacUniformGrid AddRange(params MacElement[] children)
    {
        if (children == null)
            throw new ArgumentNullException(nameof(children));

        for (int i = 0; i < children.Length; i++)
        {
            AddChild(children[i]);
        }

        return this;
    }

    public MacUniformGrid AddRange(IEnumerable<MacElement> children)
    {
        if (children == null)
            throw new ArgumentNullException(nameof(children));

        foreach (MacElement child in children)
        {
            AddChild(child);
        }

        return this;
    }

    protected override MacSize MeasureOverride(MacSize availableSize)
    {
        MacSize inner = availableSize.Deflate(Padding);
        int visibleCount = CountVisibleChildren();
        if (visibleCount == 0)
        {
            return new MacSize(Padding.Horizontal, Padding.Vertical);
        }

        ResolveGridDimensions(visibleCount, out int cols, out int rows);

        float totalGapW = Math.Max(0, cols - 1) * _spacing;
        float totalGapH = Math.Max(0, rows - 1) * _spacing;

        float cellAvailW = float.IsInfinity(inner.Width)
            ? float.PositiveInfinity
            : Math.Max(0f, (inner.Width - totalGapW) / cols);

        float cellAvailH = float.IsInfinity(inner.Height)
            ? float.PositiveInfinity
            : Math.Max(0f, (inner.Height - totalGapH) / rows);

        MacSize cellConstraint = new(cellAvailW, cellAvailH);
        float maxChildW = 0f;
        float maxChildH = 0f;

        for (int i = 0; i < Children.Count; i++)
        {
            MacElement child = Children[i];
            if (!child.IsVisible)
                continue;

            MacSize measured = child.Measure(cellConstraint);
            if (measured.Width > maxChildW)
                maxChildW = measured.Width;
            if (measured.Height > maxChildH)
                maxChildH = measured.Height;
        }

        float desiredW = (maxChildW * cols) + totalGapW + Padding.Horizontal;
        float desiredH = (maxChildH * rows) + totalGapH + Padding.Vertical;
        return new MacSize(desiredW, desiredH);
    }

    protected override void ArrangeOverride(MacRect bounds)
    {
        MacRect inner = bounds.Deflate(Padding);
        int visibleCount = CountVisibleChildren();
        if (visibleCount == 0)
        {
            return;
        }

        ResolveGridDimensions(visibleCount, out int cols, out int rows);

        float totalGapW = Math.Max(0, cols - 1) * _spacing;
        float totalGapH = Math.Max(0, rows - 1) * _spacing;
        float cellW = Math.Max(0f, (inner.Width - totalGapW) / cols);
        float cellH = Math.Max(0f, (inner.Height - totalGapH) / rows);

        int cellIndex = 0;
        int maxCells = cols * rows;

        for (int i = 0; i < Children.Count; i++)
        {
            MacElement child = Children[i];
            if (!child.IsVisible)
                continue;

            if (cellIndex >= maxCells)
            {
                child.Arrange(MacRect.Empty);
                cellIndex++;
                continue;
            }

            int col = cellIndex % cols;
            int row = cellIndex / cols;
            float x = inner.X + (col * (cellW + _spacing));
            float y = inner.Y + (row * (cellH + _spacing));
            child.Arrange(new MacRect(x, y, cellW, cellH));
            cellIndex++;
        }
    }

    private int CountVisibleChildren()
    {
        int count = 0;
        for (int i = 0; i < Children.Count; i++)
        {
            if (Children[i].IsVisible)
                count++;
        }

        return count;
    }

    private void ResolveGridDimensions(int visibleCount, out int cols, out int rows)
    {
        if (_columns > 0 && _rows > 0)
        {
            cols = _columns;
            rows = _rows;
            return;
        }

        if (_columns > 0)
        {
            cols = _columns;
            rows = Math.Max(1, (visibleCount + cols - 1) / cols);
            return;
        }

        if (_rows > 0)
        {
            rows = _rows;
            cols = Math.Max(1, (visibleCount + rows - 1) / rows);
            return;
        }

        cols = Math.Max(1, (int)Math.Ceiling(Math.Sqrt(visibleCount)));
        rows = Math.Max(1, (visibleCount + cols - 1) / cols);
    }
}
