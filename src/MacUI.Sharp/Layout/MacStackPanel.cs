using MacUI.Sharp.Core;
using MacUI.Sharp.Primitives;

namespace MacUI.Sharp.Layout;

/// <summary>
/// Specifies the primary layout axis along which child elements are arranged.
/// </summary>
public enum MacOrientation
{
    /// <summary>
    /// Stacks child elements vertically from top to bottom.
    /// </summary>
    Vertical = 0,

    /// <summary>
    /// Stacks child elements horizontally from left to right.
    /// </summary>
    Horizontal = 1
}

/// <summary>
/// Specifies horizontal alignment of child elements across the cross-axis of a container such as <see cref="MacStackPanel"/>.
/// </summary>
public enum MacHorizontalAlignment
{
    /// <summary>
    /// Stretches child elements to fill the available horizontal width.
    /// </summary>
    Stretch = 0,

    /// <summary>
    /// Aligns child elements to the leading (left) edge.
    /// </summary>
    Start = 1,

    /// <summary>
    /// Centers child elements horizontally within the available width.
    /// </summary>
    Center = 2,

    /// <summary>
    /// Aligns child elements to the trailing (right) edge.
    /// </summary>
    End = 3,

    /// <summary>
    /// Alias for <see cref="Start"/>; aligns child elements to the left edge.
    /// </summary>
    Left = Start,

    /// <summary>
    /// Alias for <see cref="End"/>; aligns child elements to the right edge.
    /// </summary>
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

    /// <summary>
    /// Initializes a new <see cref="MacStackPanel"/> with the specified stacking orientation and inter-child spacing.
    /// </summary>
    /// <param name="orientation">The primary axis along which child elements are stacked (default <see cref="MacOrientation.Vertical"/>).</param>
    /// <param name="spacing">Uniform gap in DIPs between adjacent visible children (default <c>8</c>; negative or non-finite values clamp to <c>0</c>).</param>
    public MacStackPanel(MacOrientation orientation = MacOrientation.Vertical, float spacing = 8f)
    {
        _orientation = orientation;
        _spacing = SanitizeSpacing(spacing);
    }

    /// <summary>
    /// Gets or sets the stacking axis (<see cref="MacOrientation.Vertical"/> or <see cref="MacOrientation.Horizontal"/>).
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
    /// Gets or sets the uniform gap in DIPs inserted between adjacent visible children (clamped to <c>&gt;= 0</c>; non-finite values clamp to <c>0</c>).
    /// </summary>
    public float Spacing
    {
        get => _spacing;
        set
        {
            float clamped = SanitizeSpacing(value);
            if (Math.Abs(_spacing - clamped) < 0.001f) return;
            _spacing = clamped;
            InvalidateMeasure();
            InvalidateVisual();
        }
    }

    /// <summary>
    /// Gets or sets the horizontal cross-axis alignment for children when <see cref="Orientation"/> is <see cref="MacOrientation.Vertical"/>.
    /// </summary>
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
    /// Gets or sets the optional vertical alignment for children when <see cref="Orientation"/> is <see cref="MacOrientation.Horizontal"/>.
    /// When <see langword="null"/>, children stretch to the panel's inner height.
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

    /// <summary>
    /// Appends a single child element to this stack panel.
    /// </summary>
    /// <param name="child">The child element to add.</param>
    /// <returns>This <see cref="MacStackPanel"/> instance for fluent chaining.</returns>
    public MacStackPanel Add(MacElement child)
    {
        if (child == null)
            throw new ArgumentNullException(nameof(child));

        AddChild(child);
        return this;
    }

    /// <summary>
    /// Appends an array of child elements to this stack panel in order.
    /// </summary>
    /// <param name="children">The child elements to add.</param>
    /// <returns>This <see cref="MacStackPanel"/> instance for fluent chaining.</returns>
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

    /// <summary>
    /// Appends a sequence of child elements to this stack panel in iteration order.
    /// </summary>
    /// <param name="children">The sequence of child elements to add.</param>
    /// <returns>This <see cref="MacStackPanel"/> instance for fluent chaining.</returns>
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

    /// <summary>
    /// Measures all visible child elements along the active <see cref="Orientation"/> axis, summing primary lengths and spacing.
    /// </summary>
    /// <param name="availableSize">The available size allocated by the parent layout container.</param>
    /// <returns>The total desired size of this stack panel including padding.</returns>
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

    /// <summary>
    /// Arranges all visible child elements sequentially along <see cref="Orientation"/> with cross-axis alignment inside <paramref name="bounds"/>.
    /// </summary>
    /// <param name="bounds">The final bounds allocated to this stack panel in DIPs.</param>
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

    private static float SanitizeSpacing(float value) =>
        (float.IsNaN(value) || float.IsInfinity(value)) ? 0f : Math.Max(0f, value);
}
