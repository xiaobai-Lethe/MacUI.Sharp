using MacUI.Sharp.Core;
using MacUI.Sharp.Primitives;

namespace MacUI.Sharp.Layout;

/// <summary>
/// Flow layout panel that positions child elements sequentially in rows (Horizontal) or columns (Vertical),
/// wrapping automatically onto the next line when the available space along the primary axis is exceeded.
/// </summary>
public class MacWrapPanel : MacElement
{
    private const float WrapEpsilon = 0.001f;

    private MacOrientation _orientation = MacOrientation.Horizontal;
    private float _itemSpacing = 8f;
    private float _lineSpacing = 8f;

    public MacWrapPanel(
        MacOrientation orientation = MacOrientation.Horizontal,
        float itemSpacing = 8f,
        float lineSpacing = 8f)
    {
        _orientation = orientation;
        _itemSpacing = Math.Max(0f, itemSpacing);
        _lineSpacing = Math.Max(0f, lineSpacing);
    }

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

    public float ItemSpacing
    {
        get => _itemSpacing;
        set
        {
            float clamped = Math.Max(0f, value);
            if (Math.Abs(_itemSpacing - clamped) < WrapEpsilon) return;
            _itemSpacing = clamped;
            InvalidateMeasure();
            InvalidateVisual();
        }
    }

    public float LineSpacing
    {
        get => _lineSpacing;
        set
        {
            float clamped = Math.Max(0f, value);
            if (Math.Abs(_lineSpacing - clamped) < WrapEpsilon) return;
            _lineSpacing = clamped;
            InvalidateMeasure();
            InvalidateVisual();
        }
    }

    public MacWrapPanel Add(MacElement child)
    {
        AddChild(child);
        return this;
    }

    public MacWrapPanel AddRange(params MacElement[] children)
    {
        if (children == null)
            throw new ArgumentNullException(nameof(children));

        for (int i = 0; i < children.Length; i++)
        {
            AddChild(children[i]);
        }

        return this;
    }

    public MacWrapPanel AddRange(IEnumerable<MacElement> children)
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
        bool horizontal = _orientation == MacOrientation.Horizontal;

        float primaryLimit = horizontal ? inner.Width : inner.Height;
        bool hasLimit = !float.IsInfinity(primaryLimit) && !float.IsNaN(primaryLimit);

        MacSize childConstraint = horizontal
            ? new MacSize(inner.Width, float.PositiveInfinity)
            : new MacSize(float.PositiveInfinity, inner.Height);

        float maxPrimary = 0f;
        float totalCross = 0f;
        float linePrimary = 0f;
        float lineCross = 0f;
        int lineItemCount = 0;
        int lineCount = 0;

        for (int i = 0; i < Children.Count; i++)
        {
            MacElement child = Children[i];
            if (!child.IsVisible)
                continue;

            MacSize measured = child.Measure(childConstraint);
            float itemPrimary = horizontal ? measured.Width : measured.Height;
            float itemCross = horizontal ? measured.Height : measured.Width;

            if (lineItemCount > 0 && hasLimit && linePrimary + _itemSpacing + itemPrimary > primaryLimit + WrapEpsilon)
            {
                if (linePrimary > maxPrimary)
                    maxPrimary = linePrimary;
                if (lineCount > 0)
                    totalCross += _lineSpacing;
                totalCross += lineCross;
                lineCount++;

                linePrimary = itemPrimary;
                lineCross = itemCross;
                lineItemCount = 1;
            }
            else
            {
                if (lineItemCount > 0)
                    linePrimary += _itemSpacing;
                linePrimary += itemPrimary;
                if (itemCross > lineCross)
                    lineCross = itemCross;
                lineItemCount++;
            }
        }

        if (lineItemCount > 0)
        {
            if (linePrimary > maxPrimary)
                maxPrimary = linePrimary;
            if (lineCount > 0)
                totalCross += _lineSpacing;
            totalCross += lineCross;
        }

        return horizontal
            ? new MacSize(maxPrimary + Padding.Horizontal, totalCross + Padding.Vertical)
            : new MacSize(totalCross + Padding.Horizontal, maxPrimary + Padding.Vertical);
    }

    protected override void ArrangeOverride(MacRect bounds)
    {
        MacRect inner = bounds.Deflate(Padding);
        bool horizontal = _orientation == MacOrientation.Horizontal;
        float primaryLimit = horizontal ? inner.Width : inner.Height;

        var lineItems = new List<MacElement>();
        float linePrimary = 0f;
        float lineCross = 0f;
        float crossCursor = horizontal ? inner.Y : inner.X;
        int arrangedLines = 0;

        for (int i = 0; i < Children.Count; i++)
        {
            MacElement child = Children[i];
            if (!child.IsVisible)
                continue;

            float itemPrimary = horizontal ? child.DesiredSize.Width : child.DesiredSize.Height;
            float itemCross = horizontal ? child.DesiredSize.Height : child.DesiredSize.Width;

            if (lineItems.Count > 0 && linePrimary + _itemSpacing + itemPrimary > primaryLimit + WrapEpsilon)
            {
                if (arrangedLines > 0)
                    crossCursor += _lineSpacing;

                ArrangeLine(lineItems, inner, crossCursor, lineCross, horizontal);
                crossCursor += lineCross;
                arrangedLines++;

                lineItems.Clear();
                lineItems.Add(child);
                linePrimary = itemPrimary;
                lineCross = itemCross;
            }
            else
            {
                if (lineItems.Count > 0)
                    linePrimary += _itemSpacing;
                linePrimary += itemPrimary;
                if (itemCross > lineCross)
                    lineCross = itemCross;
                lineItems.Add(child);
            }
        }

        if (lineItems.Count > 0)
        {
            if (arrangedLines > 0)
                crossCursor += _lineSpacing;

            ArrangeLine(lineItems, inner, crossCursor, lineCross, horizontal);
        }
    }

    private void ArrangeLine(List<MacElement> lineItems, MacRect inner, float crossOffset, float lineCross, bool horizontal)
    {
        float primaryCursor = horizontal ? inner.X : inner.Y;

        for (int i = 0; i < lineItems.Count; i++)
        {
            MacElement child = lineItems[i];
            if (i > 0)
                primaryCursor += _itemSpacing;

            if (horizontal)
            {
                float w = child.DesiredSize.Width;
                float arrangedW = lineItems.Count == 1 ? Math.Min(w, inner.Width) : w;
                child.Arrange(new MacRect(primaryCursor, crossOffset, arrangedW, lineCross));
                primaryCursor += arrangedW;
            }
            else
            {
                float h = child.DesiredSize.Height;
                float arrangedH = lineItems.Count == 1 ? Math.Min(h, inner.Height) : h;
                child.Arrange(new MacRect(crossOffset, primaryCursor, lineCross, arrangedH));
                primaryCursor += arrangedH;
            }
        }
    }
}
