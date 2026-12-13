using MacUI.Sharp.Compatibility;

namespace MacUI.Sharp.Data;

/// <summary>
/// Describes the materialized inclusive index range <c>[StartIndex .. EndIndex]</c>, its vertical
/// content-space starting offset <see cref="OffsetY"/>, and the full scrollable <see cref="TotalHeight"/>.
/// When empty, <see cref="EndIndex"/> is <c>-1</c> and <see cref="Count"/> is <c>0</c>.
/// </summary>
public readonly record struct MacVisibleRange(int StartIndex, int EndIndex, float OffsetY, float TotalHeight)
{
    /// <summary>
    /// Empty visible range with zero materialized rows.
    /// </summary>
    public static MacVisibleRange Empty => new(0, -1, 0f, 0f);

    /// <summary>
    /// Number of items in the visible range (including overscan).
    /// </summary>
    public int Count => EndIndex >= StartIndex ? EndIndex - StartIndex + 1 : 0;

    /// <summary>
    /// Returns <see langword="true"/> when no items fall within the range.
    /// </summary>
    public bool IsEmpty => EndIndex < StartIndex;
}

/// <summary>
/// High-performance viewport virtualization engine computing visible row slices for
/// fixed-height datasets in O(1) time (scaling to 1,000,000+ rows) and variable-height datasets.
/// </summary>
public static class MacVirtualizingViewport
{
    /// <summary>
    /// Computes the visible row range for a uniform-height item collection in strict O(1) constant time.
    /// </summary>
    /// <param name="totalCount">Total number of items in the dataset.</param>
    /// <param name="itemHeight">Height of each row in DIP (must be positive).</param>
    /// <param name="scrollOffsetY">Current vertical scroll offset in DIP.</param>
    /// <param name="viewportHeight">Visible viewport height in DIP.</param>
    /// <param name="overscan">Additional rows to materialize above and below the viewport for smooth scrolling.</param>
    public static MacVisibleRange ComputeFixedHeightRange(
        int totalCount,
        float itemHeight,
        float scrollOffsetY,
        float viewportHeight,
        int overscan = 2)
    {
        if (totalCount <= 0 || float.IsNaN(itemHeight) || float.IsInfinity(itemHeight) || itemHeight <= 0f)
            return MacVisibleRange.Empty;

        double rowH = itemHeight;
        double totalHeightD = totalCount * rowH;

        if (float.IsNaN(viewportHeight) || float.IsInfinity(viewportHeight) || viewportHeight <= 0f)
            return new MacVisibleRange(0, -1, 0f, (float)totalHeightD);

        double safeScroll = float.IsNaN(scrollOffsetY) || float.IsInfinity(scrollOffsetY) ? 0d : scrollOffsetY;
        double maxScroll = Math.Max(0d, totalHeightD - viewportHeight);
        double clampedScroll = MathHelper.Clamp(safeScroll, 0d, maxScroll);
        double visibleBottom = clampedScroll + viewportHeight;

        int firstVisible = (int)Math.Floor(clampedScroll / rowH);
        firstVisible = MathHelper.Clamp(firstVisible, 0, totalCount - 1);

        int lastVisible = (int)Math.Ceiling(visibleBottom / rowH) - 1;
        lastVisible = MathHelper.Clamp(lastVisible, firstVisible, totalCount - 1);

        int safeOverscan = Math.Max(0, overscan);
        int startIndex = Math.Max(0, firstVisible - safeOverscan);
        int endIndex = Math.Min(totalCount - 1, lastVisible + safeOverscan);

        float offsetY = (float)(startIndex * rowH);
        return new MacVisibleRange(startIndex, endIndex, offsetY, (float)totalHeightD);
    }

    /// <summary>
    /// Computes the visible row range for a variable-height item collection with zero heap allocations.
    /// </summary>
    /// <param name="heights">Per-row heights in DIP.</param>
    /// <param name="scrollOffsetY">Current vertical scroll offset in DIP.</param>
    /// <param name="viewportHeight">Visible viewport height in DIP.</param>
    /// <param name="overscan">Additional rows to materialize above and below the viewport.</param>
    public static MacVisibleRange ComputeVariableHeightRange(
        IReadOnlyList<float> heights,
        float scrollOffsetY,
        float viewportHeight,
        int overscan = 2)
    {
        if (heights == null)
            throw new ArgumentNullException(nameof(heights));

        int count = heights.Count;
        if (count == 0)
            return MacVisibleRange.Empty;

        double totalHeightD = 0d;
        for (int i = 0; i < count; i++)
        {
            totalHeightD += SanitizeHeight(heights[i]);
        }

        if (totalHeightD <= 0d || float.IsNaN(viewportHeight) || float.IsInfinity(viewportHeight) || viewportHeight <= 0f)
            return new MacVisibleRange(0, -1, 0f, (float)totalHeightD);

        double safeScroll = float.IsNaN(scrollOffsetY) || float.IsInfinity(scrollOffsetY) ? 0d : scrollOffsetY;
        double maxScroll = Math.Max(0d, totalHeightD - viewportHeight);
        double clampedScroll = MathHelper.Clamp(safeScroll, 0d, maxScroll);
        double visibleBottom = clampedScroll + viewportHeight;

        int firstVisible = -1;
        int lastVisible = count - 1;
        double y = 0d;

        for (int i = 0; i < count; i++)
        {
            double h = SanitizeHeight(heights[i]);
            double nextY = y + h;

            if (firstVisible < 0 && nextY > clampedScroll)
            {
                firstVisible = i;
            }

            if (firstVisible >= 0 && nextY >= visibleBottom)
            {
                lastVisible = i;
                break;
            }

            y = nextY;
        }

        if (firstVisible < 0)
        {
            firstVisible = count - 1;
            lastVisible = count - 1;
        }

        int safeOverscan = Math.Max(0, overscan);
        int startIndex = Math.Max(0, firstVisible - safeOverscan);
        int endIndex = Math.Min(count - 1, lastVisible + safeOverscan);

        double offsetY = 0d;
        for (int i = 0; i < startIndex; i++)
        {
            offsetY += SanitizeHeight(heights[i]);
        }

        return new MacVisibleRange(startIndex, endIndex, (float)offsetY, (float)totalHeightD);
    }

    /// <summary>
    /// Computes the visible row range in O(log n) time given precomputed cumulative row bottom offsets
    /// (where <c>cumulativeBottoms[i]</c> equals the sum of heights for items <c>0..i</c>).
    /// </summary>
    public static MacVisibleRange ComputeVariableHeightRangeFromPrefixSums(
        IReadOnlyList<float> cumulativeBottoms,
        float scrollOffsetY,
        float viewportHeight,
        int overscan = 2)
    {
        if (cumulativeBottoms == null)
            throw new ArgumentNullException(nameof(cumulativeBottoms));

        int count = cumulativeBottoms.Count;
        if (count == 0)
            return MacVisibleRange.Empty;

        double totalHeightD = SanitizeHeight(cumulativeBottoms[count - 1]);
        if (totalHeightD <= 0d || float.IsNaN(viewportHeight) || float.IsInfinity(viewportHeight) || viewportHeight <= 0f)
            return new MacVisibleRange(0, -1, 0f, (float)totalHeightD);

        double safeScroll = float.IsNaN(scrollOffsetY) || float.IsInfinity(scrollOffsetY) ? 0d : scrollOffsetY;
        double maxScroll = Math.Max(0d, totalHeightD - viewportHeight);
        double clampedScroll = MathHelper.Clamp(safeScroll, 0d, maxScroll);
        double visibleBottom = clampedScroll + viewportHeight;

        int firstVisible = BinarySearchFirstGreater(cumulativeBottoms, clampedScroll);
        int lastVisible = BinarySearchFirstGreaterOrEqual(cumulativeBottoms, visibleBottom);
        if (lastVisible < firstVisible)
            lastVisible = firstVisible;

        int safeOverscan = Math.Max(0, overscan);
        int startIndex = Math.Max(0, firstVisible - safeOverscan);
        int endIndex = Math.Min(count - 1, lastVisible + safeOverscan);

        float offsetY = startIndex > 0 ? (float)SanitizeHeight(cumulativeBottoms[startIndex - 1]) : 0f;
        return new MacVisibleRange(startIndex, endIndex, offsetY, (float)totalHeightD);
    }

    /// <summary>
    /// Computes the content-space Y offset for <paramref name="index"/> in a fixed-height dataset.
    /// </summary>
    public static float ComputeOffsetForIndex(int index, float itemHeight)
    {
        if (index <= 0 || itemHeight <= 0f || float.IsNaN(itemHeight) || float.IsInfinity(itemHeight))
            return 0f;

        return (float)(index * (double)itemHeight);
    }

    /// <summary>
    /// Resolves the item index at content-space Y coordinate <paramref name="offsetY"/> in a fixed-height dataset,
    /// returning <c>-1</c> if outside <c>[0, totalCount * itemHeight)</c>.
    /// </summary>
    public static int ComputeIndexAtOffset(int totalCount, float itemHeight, float offsetY)
    {
        if (totalCount <= 0 || itemHeight <= 0f || offsetY < 0f ||
            float.IsNaN(itemHeight) || float.IsInfinity(itemHeight) ||
            float.IsNaN(offsetY) || float.IsInfinity(offsetY))
        {
            return -1;
        }

        int index = (int)Math.Floor(offsetY / (double)itemHeight);
        return index >= 0 && index < totalCount ? index : -1;
    }

    private static double SanitizeHeight(float value)
    {
        if (float.IsNaN(value) || float.IsInfinity(value) || value <= 0f)
            return 0d;

        return value;
    }

    private static int BinarySearchFirstGreater(IReadOnlyList<float> cumulativeBottoms, double target)
    {
        int lo = 0;
        int hi = cumulativeBottoms.Count - 1;
        int result = hi;

        while (lo <= hi)
        {
            int mid = lo + ((hi - lo) >> 1);
            if (SanitizeHeight(cumulativeBottoms[mid]) > target)
            {
                result = mid;
                hi = mid - 1;
            }
            else
            {
                lo = mid + 1;
            }
        }

        return result;
    }

    private static int BinarySearchFirstGreaterOrEqual(IReadOnlyList<float> cumulativeBottoms, double target)
    {
        int lo = 0;
        int hi = cumulativeBottoms.Count - 1;
        int result = hi;

        while (lo <= hi)
        {
            int mid = lo + ((hi - lo) >> 1);
            if (SanitizeHeight(cumulativeBottoms[mid]) >= target)
            {
                result = mid;
                hi = mid - 1;
            }
            else
            {
                lo = mid + 1;
            }
        }

        return result;
    }
}
