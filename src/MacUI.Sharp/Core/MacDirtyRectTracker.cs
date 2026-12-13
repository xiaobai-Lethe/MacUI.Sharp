using MacUI.Sharp.Compatibility;
using MacUI.Sharp.Primitives;

namespace MacUI.Sharp.Core;

/// <summary>
/// Tracks damaged rectangular regions within a window viewport to enable retained dirty-rect
/// partial repainting. Coalesces multiple invalidations into a bounding union rectangle and
/// automatically promotes large damaged areas to a full-viewport repaint.
/// </summary>
public sealed class MacDirtyRectTracker
{
    private bool _isFullDirty;
    private bool _hasPartialDirty;
    private MacRect _dirtyBounds = MacRect.Empty;

    /// <summary>
    /// Gets a value indicating whether any partial or full-window region is currently dirty.
    /// </summary>
    public bool HasDirtyRegion => _isFullDirty || (_hasPartialDirty && !_dirtyBounds.IsEmpty);

    /// <summary>
    /// Gets a value indicating whether a full-viewport repaint has been requested.
    /// </summary>
    public bool IsFullDirty => _isFullDirty;

    /// <summary>
    /// Gets the current accumulated partial dirty bounding rectangle, or <see cref="MacRect.Empty"/>
    /// when no partial region is queued or when <see cref="IsFullDirty"/> is <see langword="true"/>.
    /// </summary>
    public MacRect DirtyBounds => _isFullDirty ? MacRect.Empty : _dirtyBounds;

    /// <summary>
    /// Marks the specified DIP rectangle as dirty, uniting it with any previously queued partial dirty region.
    /// Empty or non-finite rectangles are ignored safely.
    /// </summary>
    public void MarkDirty(MacRect rect)
    {
        if (_isFullDirty)
            return;

        if (rect.IsEmpty || !IsFiniteRect(rect))
            return;

        if (!_hasPartialDirty || _dirtyBounds.IsEmpty)
        {
            _dirtyBounds = rect;
            _hasPartialDirty = true;
            return;
        }

        _dirtyBounds = Union(_dirtyBounds, rect);
    }

    /// <summary>
    /// Marks the entire viewport as dirty, discarding any accumulated partial bounds.
    /// </summary>
    public void MarkFullDirty()
    {
        _isFullDirty = true;
        _hasPartialDirty = false;
        _dirtyBounds = MacRect.Empty;
    }

    /// <summary>
    /// Clears all pending dirty state without returning a region.
    /// </summary>
    public void Clear()
    {
        _isFullDirty = false;
        _hasPartialDirty = false;
        _dirtyBounds = MacRect.Empty;
    }

    /// <summary>
    /// Consumes and resets the accumulated dirty state for the current frame.
    /// Returns a viewport-clamped <see cref="MacRect"/> when a partial repaint should be performed,
    /// or <see langword="null"/> when a full repaint is required (because <see cref="IsFullDirty"/> was set,
    /// no partial region was valid, or the damaged area ratio meets or exceeds <paramref name="fullRepaintThreshold"/>).
    /// </summary>
    public MacRect? ConsumeDirtyRect(MacSize viewportSize, float fullRepaintThreshold = 0.65f)
    {
        bool wasFullDirty = _isFullDirty;
        bool hadPartial = _hasPartialDirty;
        MacRect accumulated = _dirtyBounds;

        Clear();

        if (wasFullDirty || !hadPartial || accumulated.IsEmpty || viewportSize.IsEmpty)
            return null;

        if (!IsFinite(viewportSize.Width) || !IsFinite(viewportSize.Height))
            return null;

        MacRect viewportRect = new(0f, 0f, viewportSize.Width, viewportSize.Height);
        MacRect clamped = accumulated.Intersect(viewportRect);
        if (clamped.IsEmpty)
            return null;

        float threshold = MathHelper.Clamp(fullRepaintThreshold, 0.01f, 1f);
        float viewportArea = viewportSize.Width * viewportSize.Height;
        float dirtyArea = clamped.Width * clamped.Height;

        if (viewportArea <= 0f || (dirtyArea / viewportArea) >= threshold)
            return null;

        return clamped;
    }

    private static MacRect Union(MacRect a, MacRect b)
    {
        float left = Math.Min(a.Left, b.Left);
        float top = Math.Min(a.Top, b.Top);
        float right = Math.Max(a.Right, b.Right);
        float bottom = Math.Max(a.Bottom, b.Bottom);
        return new MacRect(left, top, Math.Max(0f, right - left), Math.Max(0f, bottom - top));
    }

    private static bool IsFiniteRect(MacRect rect) =>
        IsFinite(rect.X) && IsFinite(rect.Y) && IsFinite(rect.Width) && IsFinite(rect.Height);

    private static bool IsFinite(float value) =>
        !float.IsNaN(value) && !float.IsInfinity(value);
}
