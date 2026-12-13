using MacUI.Sharp.Core;
using MacUI.Sharp.Primitives;

namespace MacUI.Sharp.Layout;

public enum MacOrientation
{
    Vertical = 0,
    Horizontal = 1
}

public enum MacHorizontalAlignment
{
    Stretch = 0,
    Start = 1,
    Center = 2,
    End = 3,
    Left = Start,
    Right = End
}

/// <summary>
/// Stacks child elements vertically or horizontally with uniform spacing and cross-axis alignment.
/// </summary>
public class MacStackPanel : MacElement
{
    private MacOrientation _orientation = MacOrientation.Vertical;
    private float _spacing = 8f;
    private MacHorizontalAlignment _horizontalChildAlignment = MacHorizontalAlignment.Stretch;
    private MacVerticalAlignment? _verticalChildAlignment;

    public MacStackPanel(MacOrientation orientation = MacOrientation.Vertical, float spacing = 8f)
    {
        _orientation = orientation;
        _spacing = Math.Max(0f, spacing);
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

    public MacHorizontalAlignment HorizontalChildAlignment
    {
        get => _horizontalChildAlignment;
        set
        {
            if (_horizontalChildAlignment == value) return;
            _horizontalChildAlignment = value;
            InvalidateMeasure();
            InvalidateVisual();
        }
    }

    /// <summary>
    /// Optional vertical alignment for children when <see cref="Orientation"/> is <see cref="MacOrientation.Horizontal"/>.
    /// Null stretches children to the panel's inner height.
    /// </summary>
    public MacVerticalAlignment? VerticalChildAlignment
    {
        get => _verticalChildAlignment;
        set
        {
            if (_verticalChildAlignment == value) return;
            _verticalChildAlignment = value;
            InvalidateMeasure();
            InvalidateVisual();
        }
    }

    public MacStackPanel Add(MacElement child)
    {
        AddChild(child);
        return this;
    }

    public MacStackPanel AddRange(params MacElement[] children)
    {
        if (children == null)
            throw new ArgumentNullException(nameof(children));

        for (int i = 0; i < children.Length; i++)
        {
            AddChild(children[i]);
        }

        return this;
    }

    public MacStackPanel AddRange(IEnumerable<MacElement> children)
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
        float totalPrimary = 0f;
        float maxCross = 0f;
        int visibleCount = 0;

        MacSize childConstraint = Orientation == MacOrientation.Vertical
            ? new MacSize(inner.Width, float.PositiveInfinity)
            : new MacSize(float.PositiveInfinity, inner.Height);

        for (int i = 0; i < Children.Count; i++)
        {
            MacElement child = Children[i];
            if (!child.IsVisible)
                continue;

            MacSize measured = child.Measure(childConstraint);
            if (visibleCount > 0)
                totalPrimary += Spacing;

            if (Orientation == MacOrientation.Vertical)
            {
                totalPrimary += measured.Height;
                if (measured.Width > maxCross)
                    maxCross = measured.Width;
            }
            else
            {
                totalPrimary += measured.Width;
                if (measured.Height > maxCross)
                    maxCross = measured.Height;
            }

            visibleCount++;
        }

        return Orientation == MacOrientation.Vertical
            ? new MacSize(maxCross + Padding.Horizontal, totalPrimary + Padding.Vertical)
            : new MacSize(totalPrimary + Padding.Horizontal, maxCross + Padding.Vertical);
    }

    protected override void ArrangeOverride(MacRect bounds)
    {
        MacRect inner = bounds.Deflate(Padding);
        float cursor = Orientation == MacOrientation.Vertical ? inner.Y : inner.X;
        int visibleCount = 0;

        for (int i = 0; i < Children.Count; i++)
        {
            MacElement child = Children[i];
            if (!child.IsVisible)
                continue;

            if (visibleCount > 0)
                cursor += Spacing;

            if (Orientation == MacOrientation.Vertical)
            {
                float childH = child.DesiredSize.Height;
                float childW = HorizontalChildAlignment == MacHorizontalAlignment.Stretch
                    ? inner.Width
                    : Math.Min(inner.Width, child.DesiredSize.Width);

                float childX = HorizontalChildAlignment switch
                {
                    MacHorizontalAlignment.Center => inner.X + (inner.Width - childW) * 0.5f,
                    MacHorizontalAlignment.End => inner.Right - childW,
                    _ => inner.X
                };

                child.Arrange(new MacRect(childX, cursor, childW, childH));
                cursor += childH;
            }
            else
            {
                float childW = child.DesiredSize.Width;
                float childH = VerticalChildAlignment.HasValue
                    ? Math.Min(inner.Height, child.DesiredSize.Height)
                    : inner.Height;

                float childY = VerticalChildAlignment switch
                {
                    MacVerticalAlignment.Top => inner.Y,
                    MacVerticalAlignment.Center => inner.Y + (inner.Height - childH) * 0.5f,
                    MacVerticalAlignment.Bottom => inner.Bottom - childH,
                    _ => inner.Y
                };

                child.Arrange(new MacRect(cursor, childY, childW, childH));
                cursor += childW;
            }

            visibleCount++;
        }
    }
}
