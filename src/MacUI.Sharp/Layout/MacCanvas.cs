using System.Runtime.CompilerServices;
using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Core;
using MacUI.Sharp.Primitives;

namespace MacUI.Sharp.Layout;

/// <summary>
/// Absolute-coordinate layout panel that positions child elements using attached
/// <c>Left</c>, <c>Top</c>, <c>Right</c>, <c>Bottom</c> offsets and orders rendering
/// and hit-testing by attached <c>ZIndex</c>.
/// </summary>
public class MacCanvas : MacElement
{
    private const int InsertionSortThreshold = 32;

    private static readonly ConditionalWeakTable<MacElement, CanvasSlot> Slots = new();
    private static readonly ConditionalWeakTable<MacElement, CanvasSlot>.CreateValueCallback CreateSlotCallback =
        static _ => new CanvasSlot();

    private sealed class CanvasSlot
    {
        public float Left = float.NaN;
        public float Top = float.NaN;
        public float Right = float.NaN;
        public float Bottom = float.NaN;
        public int ZIndex;
        public bool HasZIndex;
    }

    private readonly struct ZOrderEntry
    {
        public readonly MacElement Element;
        public readonly int ZIndex;

        public ZOrderEntry(MacElement element, int zIndex)
        {
            Element = element;
            ZIndex = zIndex;
        }
    }

    /// <summary>
    /// Initializes a new empty <see cref="MacCanvas"/> layout container.
    /// </summary>
    public MacCanvas()
    {
    }

    /// <summary>
    /// Sets the distance (in DIPs) between the left edge of <paramref name="element"/> and the left edge of its parent <see cref="MacCanvas"/>.
    /// Pass <see cref="float.NaN"/> to clear the attached left offset.
    /// </summary>
    /// <param name="element">The child element whose attached left offset to update.</param>
    /// <param name="value">The distance in DIPs from the canvas left edge, or <see cref="float.NaN"/> to clear it.</param>
    public static void SetLeft(MacElement element, float value)
    {
        if (element == null)
            throw new ArgumentNullException(nameof(element));

        if (!Slots.TryGetValue(element, out CanvasSlot? slot) || slot == null)
        {
            if (float.IsNaN(value))
                return;

            slot = Slots.GetValue(element, CreateSlotCallback);
        }

        if (CoordinatesEqual(slot.Left, value))
            return;

        slot.Left = value;
        NotifyLayoutChanged(element);
    }

    /// <summary>
    /// Gets the attached left offset (in DIPs) for <paramref name="element"/>, or <see cref="float.NaN"/> if unset.
    /// </summary>
    /// <param name="element">The child element whose attached left offset to query.</param>
    /// <returns>The attached left offset in DIPs, or <see cref="float.NaN"/> if unset.</returns>
    public static float GetLeft(MacElement element)
    {
        if (element == null)
            throw new ArgumentNullException(nameof(element));

        return Slots.TryGetValue(element, out CanvasSlot? slot) && slot != null
            ? slot.Left
            : float.NaN;
    }

    /// <summary>
    /// Sets the distance (in DIPs) between the top edge of <paramref name="element"/> and the top edge of its parent <see cref="MacCanvas"/>.
    /// Pass <see cref="float.NaN"/> to clear the attached top offset.
    /// </summary>
    /// <param name="element">The child element whose attached top offset to update.</param>
    /// <param name="value">The distance in DIPs from the canvas top edge, or <see cref="float.NaN"/> to clear it.</param>
    public static void SetTop(MacElement element, float value)
    {
        if (element == null)
            throw new ArgumentNullException(nameof(element));

        if (!Slots.TryGetValue(element, out CanvasSlot? slot) || slot == null)
        {
            if (float.IsNaN(value))
                return;

            slot = Slots.GetValue(element, CreateSlotCallback);
        }

        if (CoordinatesEqual(slot.Top, value))
            return;

        slot.Top = value;
        NotifyLayoutChanged(element);
    }

    /// <summary>
    /// Gets the attached top offset (in DIPs) for <paramref name="element"/>, or <see cref="float.NaN"/> if unset.
    /// </summary>
    /// <param name="element">The child element whose attached top offset to query.</param>
    /// <returns>The attached top offset in DIPs, or <see cref="float.NaN"/> if unset.</returns>
    public static float GetTop(MacElement element)
    {
        if (element == null)
            throw new ArgumentNullException(nameof(element));

        return Slots.TryGetValue(element, out CanvasSlot? slot) && slot != null
            ? slot.Top
            : float.NaN;
    }

    /// <summary>
    /// Sets the distance (in DIPs) between the right edge of <paramref name="element"/> and the right edge of its parent <see cref="MacCanvas"/>.
    /// When both <c>Left</c> and <c>Right</c> are set, the child stretches horizontally between both insets.
    /// Pass <see cref="float.NaN"/> to clear the attached right offset.
    /// </summary>
    /// <param name="element">The child element whose attached right offset to update.</param>
    /// <param name="value">The distance in DIPs from the canvas right edge, or <see cref="float.NaN"/> to clear it.</param>
    public static void SetRight(MacElement element, float value)
    {
        if (element == null)
            throw new ArgumentNullException(nameof(element));

        if (!Slots.TryGetValue(element, out CanvasSlot? slot) || slot == null)
        {
            if (float.IsNaN(value))
                return;

            slot = Slots.GetValue(element, CreateSlotCallback);
        }

        if (CoordinatesEqual(slot.Right, value))
            return;

        slot.Right = value;
        NotifyLayoutChanged(element);
    }

    /// <summary>
    /// Gets the attached right offset (in DIPs) for <paramref name="element"/>, or <see cref="float.NaN"/> if unset.
    /// </summary>
    /// <param name="element">The child element whose attached right offset to query.</param>
    /// <returns>The attached right offset in DIPs, or <see cref="float.NaN"/> if unset.</returns>
    public static float GetRight(MacElement element)
    {
        if (element == null)
            throw new ArgumentNullException(nameof(element));

        return Slots.TryGetValue(element, out CanvasSlot? slot) && slot != null
            ? slot.Right
            : float.NaN;
    }

    /// <summary>
    /// Sets the distance (in DIPs) between the bottom edge of <paramref name="element"/> and the bottom edge of its parent <see cref="MacCanvas"/>.
    /// When both <c>Top</c> and <c>Bottom</c> are set, the child stretches vertically between both insets.
    /// Pass <see cref="float.NaN"/> to clear the attached bottom offset.
    /// </summary>
    /// <param name="element">The child element whose attached bottom offset to update.</param>
    /// <param name="value">The distance in DIPs from the canvas bottom edge, or <see cref="float.NaN"/> to clear it.</param>
    public static void SetBottom(MacElement element, float value)
    {
        if (element == null)
            throw new ArgumentNullException(nameof(element));

        if (!Slots.TryGetValue(element, out CanvasSlot? slot) || slot == null)
        {
            if (float.IsNaN(value))
                return;

            slot = Slots.GetValue(element, CreateSlotCallback);
        }

        if (CoordinatesEqual(slot.Bottom, value))
            return;

        slot.Bottom = value;
        NotifyLayoutChanged(element);
    }

    /// <summary>
    /// Gets the attached bottom offset (in DIPs) for <paramref name="element"/>, or <see cref="float.NaN"/> if unset.
    /// </summary>
    /// <param name="element">The child element whose attached bottom offset to query.</param>
    /// <returns>The attached bottom offset in DIPs, or <see cref="float.NaN"/> if unset.</returns>
    public static float GetBottom(MacElement element)
    {
        if (element == null)
            throw new ArgumentNullException(nameof(element));

        return Slots.TryGetValue(element, out CanvasSlot? slot) && slot != null
            ? slot.Bottom
            : float.NaN;
    }

    /// <summary>
    /// Sets the attached Z-order stacking index for <paramref name="element"/> within a <see cref="MacCanvas"/>.
    /// Higher values render on top and receive hit tests first; ties preserve visual tree insertion order.
    /// </summary>
    /// <param name="element">The child element whose attached Z-index to update.</param>
    /// <param name="value">The Z-order stacking index; higher values render in front of lower values.</param>
    public static void SetZIndex(MacElement element, int value)
    {
        if (element == null)
            throw new ArgumentNullException(nameof(element));

        if (!Slots.TryGetValue(element, out CanvasSlot? slot) || slot == null)
        {
            if (value == 0 && element.ZIndex == 0)
                return;

            slot = Slots.GetValue(element, CreateSlotCallback);
        }

        int previous = slot.HasZIndex ? slot.ZIndex : element.ZIndex;
        if (slot.HasZIndex && previous == value)
            return;

        slot.ZIndex = value;
        slot.HasZIndex = true;

        if (previous != value)
        {
            NotifyZIndexChanged(element);
        }
    }

    /// <summary>
    /// Gets the attached Z-order stacking index for <paramref name="element"/> (default <c>0</c>, falling back to <see cref="MacElement.ZIndex"/> when unset).
    /// </summary>
    /// <param name="element">The child element whose attached Z-index to query.</param>
    /// <returns>The attached Z-order index, or <see cref="MacElement.ZIndex"/> when no canvas-specific Z-index is set.</returns>
    public static int GetZIndex(MacElement element)
    {
        if (element == null)
            throw new ArgumentNullException(nameof(element));

        if (Slots.TryGetValue(element, out CanvasSlot? slot) && slot != null && slot.HasZIndex)
            return slot.ZIndex;

        return element.ZIndex;
    }

    /// <summary>
    /// Adds a child element to this canvas positioned at (<paramref name="left"/>, <paramref name="top"/>) with optional <paramref name="zIndex"/>.
    /// </summary>
    /// <param name="child">The child element to add to this canvas.</param>
    /// <param name="left">The attached left offset in DIPs, or <see cref="float.NaN"/> to leave unset.</param>
    /// <param name="top">The attached top offset in DIPs, or <see cref="float.NaN"/> to leave unset.</param>
    /// <param name="zIndex">Optional Z-order stacking index (default <c>0</c>).</param>
    /// <returns>This <see cref="MacCanvas"/> instance for fluent chaining.</returns>
    public MacCanvas AddChild(MacElement child, float left, float top, int zIndex = 0)
    {
        if (child == null)
            throw new ArgumentNullException(nameof(child));

        for (MacElement? p = this; p != null; p = p.Parent)
        {
            if (ReferenceEquals(p, child))
                throw new InvalidOperationException("Cannot add an ancestor or self as a child element (visual tree cycle detected).");
        }

        CanvasSlot slot = Slots.GetValue(child, CreateSlotCallback);
        slot.Left = left;
        slot.Top = top;
        slot.ZIndex = zIndex;
        slot.HasZIndex = true;

        base.AddChild(child);
        return this;
    }

    /// <summary>
    /// Adds a child element fluently using its existing attached coordinates.
    /// </summary>
    /// <param name="child">The child element to add to this canvas.</param>
    /// <returns>This <see cref="MacCanvas"/> instance for fluent chaining.</returns>
    public MacCanvas Add(MacElement child)
    {
        if (child == null)
            throw new ArgumentNullException(nameof(child));

        base.AddChild(child);
        return this;
    }

    /// <summary>
    /// Adds a child element fluently at (<paramref name="left"/>, <paramref name="top"/>) with optional <paramref name="zIndex"/>.
    /// </summary>
    /// <param name="child">The child element to add to this canvas.</param>
    /// <param name="left">The attached left offset in DIPs, or <see cref="float.NaN"/> to leave unset.</param>
    /// <param name="top">The attached top offset in DIPs, or <see cref="float.NaN"/> to leave unset.</param>
    /// <param name="zIndex">Optional Z-order stacking index (default <c>0</c>).</param>
    /// <returns>This <see cref="MacCanvas"/> instance for fluent chaining.</returns>
    public MacCanvas Add(MacElement child, float left, float top, int zIndex = 0) =>
        AddChild(child, left, top, zIndex);

    /// <inheritdoc />
    protected override bool CanCullSubtreeByBounds => ClipToBounds;

    /// <summary>
    /// Measures every visible child with <see cref="MacSize.Infinity"/> and returns the finite
    /// available size, or the bounding extent of positioned children along any unconstrained axis.
    /// </summary>
    /// <param name="availableSize">The available size allocated by the parent layout container.</param>
    /// <returns>The desired size of this canvas in DIPs.</returns>
    protected override MacSize MeasureOverride(MacSize availableSize)
    {
        float maxExtentW = 0f;
        float maxExtentH = 0f;
        int count = Children.Count;

        for (int i = 0; i < count; i++)
        {
            MacElement child = Children[i];
            if (!child.IsVisible)
                continue;

            MacSize desired = child.Measure(MacSize.Infinity);
            CanvasSlot? slot = Slots.TryGetValue(child, out CanvasSlot? found) ? found : null;

            float left = slot != null ? slot.Left : float.NaN;
            float top = slot != null ? slot.Top : float.NaN;
            float right = slot != null ? slot.Right : float.NaN;
            float bottom = slot != null ? slot.Bottom : float.NaN;

            float childExtentW = IsCoordinateSet(desired.Width) ? Math.Max(0f, desired.Width) : 0f;
            if (IsCoordinateSet(left))
                childExtentW += left;
            if (IsCoordinateSet(right))
                childExtentW += right;
            if (childExtentW > maxExtentW)
                maxExtentW = childExtentW;

            float childExtentH = IsCoordinateSet(desired.Height) ? Math.Max(0f, desired.Height) : 0f;
            if (IsCoordinateSet(top))
                childExtentH += top;
            if (IsCoordinateSet(bottom))
                childExtentH += bottom;
            if (childExtentH > maxExtentH)
                maxExtentH = childExtentH;
        }

        bool finiteW = IsCoordinateSet(availableSize.Width);
        bool finiteH = IsCoordinateSet(availableSize.Height);

        float desiredW = finiteW
            ? Math.Max(0f, availableSize.Width)
            : maxExtentW + Padding.Horizontal;
        float desiredH = finiteH
            ? Math.Max(0f, availableSize.Height)
            : maxExtentH + Padding.Vertical;

        return new MacSize(desiredW, desiredH);
    }

    /// <summary>
    /// Arranges each visible child inside <paramref name="finalRect"/> using its attached
    /// <c>Left</c>/<c>Right</c> and <c>Top</c>/<c>Bottom</c> offsets.
    /// </summary>
    /// <param name="finalRect">The final bounds allocated to this canvas in DIPs.</param>
    protected override void ArrangeOverride(MacRect finalRect)
    {
        MacRect inner = finalRect.Deflate(Padding);
        int count = Children.Count;

        for (int i = 0; i < count; i++)
        {
            MacElement child = Children[i];
            if (!child.IsVisible)
                continue;

            if (child.IsMeasureDirty)
            {
                child.Measure(MacSize.Infinity);
            }

            CanvasSlot? slot = Slots.TryGetValue(child, out CanvasSlot? found) ? found : null;

            float left = slot != null ? slot.Left : float.NaN;
            float top = slot != null ? slot.Top : float.NaN;
            float right = slot != null ? slot.Right : float.NaN;
            float bottom = slot != null ? slot.Bottom : float.NaN;

            bool hasLeft = IsCoordinateSet(left);
            bool hasTop = IsCoordinateSet(top);
            bool hasRight = IsCoordinateSet(right);
            bool hasBottom = IsCoordinateSet(bottom);

            float desiredW = IsCoordinateSet(child.DesiredSize.Width) ? Math.Max(0f, child.DesiredSize.Width) : 0f;
            float desiredH = IsCoordinateSet(child.DesiredSize.Height) ? Math.Max(0f, child.DesiredSize.Height) : 0f;

            float x;
            float w;
            if (hasLeft && hasRight)
            {
                x = inner.X + left;
                w = Math.Max(0f, inner.Width - left - right);
            }
            else if (hasLeft)
            {
                x = inner.X + left;
                w = desiredW;
            }
            else if (hasRight)
            {
                w = desiredW;
                x = inner.X + inner.Width - right - w;
            }
            else
            {
                x = inner.X;
                w = desiredW;
            }

            float y;
            float h;
            if (hasTop && hasBottom)
            {
                y = inner.Y + top;
                h = Math.Max(0f, inner.Height - top - bottom);
            }
            else if (hasTop)
            {
                y = inner.Y + top;
                h = desiredH;
            }
            else if (hasBottom)
            {
                h = desiredH;
                y = inner.Y + inner.Height - bottom - h;
            }
            else
            {
                y = inner.Y;
                h = desiredH;
            }

            child.Arrange(new MacRect(x, y, w, h));
        }
    }

    /// <summary>
    /// Renders visible children stably sorted by <see cref="GetZIndex(MacElement)"/> ascending,
    /// using a zero-allocation fast path when all visible children have Z-index <c>0</c>.
    /// </summary>
    /// <param name="canvas">The drawing surface to render child elements onto.</param>
    protected override void RenderChildren(IMacCanvas canvas)
    {
        if (canvas == null)
            return;

        int count = Children.Count;
        if (count == 0)
            return;

        if (!NeedsZOrderSorting())
        {
            for (int i = 0; i < count; i++)
            {
                MacElement child = Children[i];
                if (child.IsVisible)
                    child.Render(canvas);
            }
            return;
        }

        ZOrderEntry[] ordered = GetVisibleZOrderedChildrenSnapshot();
        for (int i = 0; i < ordered.Length; i++)
        {
            ordered[i].Element.Render(canvas);
        }
    }

    /// <summary>
    /// Hit-tests visible children in reverse <see cref="GetZIndex(MacElement)"/> order
    /// (highest Z-index on top wins first) before falling back to this canvas itself.
    /// </summary>
    /// <param name="localPoint">The test point in this canvas's local coordinate space.</param>
    /// <returns>The topmost hit descendant element, this canvas if hit directly, or <see langword="null"/> if outside.</returns>
    protected override MacElement? HitTestCore(MacPoint localPoint)
    {
        if (ClipToBounds && (Bounds.IsEmpty || !Bounds.Contains(localPoint)))
            return null;

        int count = Children.Count;
        if (count > 0)
        {
            bool hasChildTransform = HasChildCoordinateTransform;
            if (!NeedsZOrderSorting())
            {
                for (int i = count - 1; i >= 0; i--)
                {
                    MacElement child = Children[i];
                    if (!child.IsVisible)
                        continue;

                    MacPoint childPoint = hasChildTransform
                        ? TransformPointToChild(child, localPoint)
                        : localPoint;
                    MacElement? hit = child.HitTest(childPoint);
                    if (hit != null)
                        return hit;
                }
            }
            else
            {
                ZOrderEntry[] ordered = GetVisibleZOrderedChildrenSnapshot();
                for (int i = ordered.Length - 1; i >= 0; i--)
                {
                    MacElement child = ordered[i].Element;
                    MacPoint childPoint = hasChildTransform
                        ? TransformPointToChild(child, localPoint)
                        : localPoint;
                    MacElement? hit = child.HitTest(childPoint);
                    if (hit != null)
                        return hit;
                }
            }
        }

        return !Bounds.IsEmpty && Bounds.Contains(localPoint) && HitTestSelf(localPoint) ? this : null;
    }

    private bool NeedsZOrderSorting()
    {
        int visibleCount = 0;
        bool hasNonZeroZ = false;
        int count = Children.Count;

        for (int i = 0; i < count; i++)
        {
            MacElement child = Children[i];
            if (!child.IsVisible)
                continue;

            visibleCount++;
            if (GetZIndex(child) != 0)
                hasNonZeroZ = true;

            if (visibleCount > 1 && hasNonZeroZ)
                return true;
        }

        return false;
    }

    private ZOrderEntry[] GetVisibleZOrderedChildrenSnapshot()
    {
        int total = Children.Count;
        int visibleCount = 0;
        for (int i = 0; i < total; i++)
        {
            if (Children[i].IsVisible)
                visibleCount++;
        }

        if (visibleCount == 0)
            return Array.Empty<ZOrderEntry>();

        var ordered = new ZOrderEntry[visibleCount];
        int index = 0;
        for (int i = 0; i < total; i++)
        {
            MacElement child = Children[i];
            if (!child.IsVisible)
                continue;

            ordered[index++] = new ZOrderEntry(child, GetZIndex(child));
        }

        StableSortByZIndex(ordered);
        return ordered;
    }

    private static void StableSortByZIndex(ZOrderEntry[] entries)
    {
        int count = entries.Length;
        if (count <= 1)
            return;

        if (count <= InsertionSortThreshold)
        {
            InsertionSort(entries, 0, count);
            return;
        }

        for (int start = 0; start < count; start += InsertionSortThreshold)
        {
            int end = Math.Min(start + InsertionSortThreshold, count);
            InsertionSort(entries, start, end);
        }

        var scratch = new ZOrderEntry[count];
        ZOrderEntry[] src = entries;
        ZOrderEntry[] dst = scratch;

        for (int width = InsertionSortThreshold; width < count; width <<= 1)
        {
            int step = width << 1;
            for (int left = 0; left < count; left += step)
            {
                int mid = Math.Min(left + width, count);
                int right = Math.Min(left + step, count);
                MergeRuns(src, dst, left, mid, right);
            }

            ZOrderEntry[] temp = src;
            src = dst;
            dst = temp;
        }

        if (!ReferenceEquals(src, entries))
        {
            Array.Copy(src, 0, entries, 0, count);
        }
    }

    private static void InsertionSort(ZOrderEntry[] entries, int start, int endExclusive)
    {
        for (int i = start + 1; i < endExclusive; i++)
        {
            ZOrderEntry key = entries[i];
            int keyZ = key.ZIndex;
            int j = i - 1;
            while (j >= start && entries[j].ZIndex > keyZ)
            {
                entries[j + 1] = entries[j];
                j--;
            }

            entries[j + 1] = key;
        }
    }

    private static void MergeRuns(ZOrderEntry[] src, ZOrderEntry[] dst, int left, int mid, int right)
    {
        int i = left;
        int j = mid;
        int k = left;

        while (i < mid && j < right)
        {
            if (src[i].ZIndex <= src[j].ZIndex)
            {
                dst[k++] = src[i++];
            }
            else
            {
                dst[k++] = src[j++];
            }
        }

        while (i < mid)
        {
            dst[k++] = src[i++];
        }

        while (j < right)
        {
            dst[k++] = src[j++];
        }
    }

    private static bool IsCoordinateSet(float value) =>
        !float.IsNaN(value) && !float.IsInfinity(value);

    private static bool CoordinatesEqual(float a, float b) =>
        (float.IsNaN(a) && float.IsNaN(b)) || a == b;

    private static void NotifyLayoutChanged(MacElement element)
    {
        MacElement? parent = element.Parent;
        if (parent != null)
        {
            parent.InvalidateMeasure();
            parent.InvalidateArrange();
            parent.InvalidateVisual();
        }

        element.InvalidateVisual();
    }

    private static void NotifyZIndexChanged(MacElement element)
    {
        element.Parent?.InvalidateVisual();
        element.InvalidateVisual();
    }
}
