using MacUI.Sharp.Compatibility;
using MacUI.Sharp.Primitives;

namespace MacUI.Sharp.Core;

/// <summary>
/// Classifies the evaluated dirty state of a <see cref="MacDirtyRectTracker"/> against a target viewport.
/// </summary>
public enum MacDirtyRectStatus
{
    /// <summary>
    /// No partial or full-viewport invalidation was queued.
    /// </summary>
    None = 0,

    /// <summary>
    /// One or more partial dirty rectangles intersect the viewport below the full-repaint promotion threshold.
    /// </summary>
    Partial = 1,

    /// <summary>
    /// Partial dirty rectangles were queued (without full invalidation), but all fell completely outside the viewport.
    /// </summary>
    ClippedOutsideViewport = 2,

    /// <summary>
    /// A full-viewport repaint is required (explicitly requested or promoted because the damaged ratio exceeded threshold).
    /// </summary>
    FullRepaint = 3
}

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
    /// Non-destructively evaluates the pending dirty state against <paramref name="viewportRect"/>,
    /// distinguishing between no pending invalidation (<see cref="MacDirtyRectStatus.None"/>),
    /// offscreen-clipped partial invalidation (<see cref="MacDirtyRectStatus.ClippedOutsideViewport"/>),
    /// a viewport-clamped partial dirty region (<see cref="MacDirtyRectStatus.Partial"/>),
    /// and a required full repaint (<see cref="MacDirtyRectStatus.FullRepaint"/>).
    /// </summary>
    public MacDirtyRectStatus PeekDirtyState(
        MacRect viewportRect,
        out MacRect dirtyRect,
        float fullRepaintThreshold = 0.65f) =>
        EvaluateDirtyState(
            _isFullDirty,
            _hasPartialDirty,
            _dirtyBounds,
            viewportRect,
            fullRepaintThreshold,
            out dirtyRect);

    /// <summary>
    /// Consumes and resets the accumulated dirty state for the current frame, returning the exact
    /// <see cref="MacDirtyRectStatus"/> classification and resolved <paramref name="dirtyRect"/>.
    /// </summary>
    public MacDirtyRectStatus ConsumeDirtyState(
        MacRect viewportRect,
        out MacRect dirtyRect,
        float fullRepaintThreshold = 0.65f)
    {
        bool wasFullDirty = _isFullDirty;
        bool hadPartial = _hasPartialDirty;
        MacRect accumulated = _dirtyBounds;

        Clear();

        return EvaluateDirtyState(
            wasFullDirty,
            hadPartial,
            accumulated,
            viewportRect,
            fullRepaintThreshold,
            out dirtyRect);
    }

    /// <summary>
    /// Non-destructively resolves the pending dirty rectangle against <paramref name="viewportRect"/>:
    /// returns <see langword="null"/> when a full repaint is required (because <see cref="IsFullDirty"/> is
    /// <see langword="true"/> or the damaged area ratio meets or exceeds <paramref name="fullRepaintThreshold"/>),
    /// returns <see cref="MacRect.Empty"/> when no dirty region is pending or when all submitted partial rects
    /// clipped completely outside <paramref name="viewportRect"/> (without falsely forcing a full repaint),
    /// or returns the non-empty viewport-clamped partial dirty <see cref="MacRect"/>.
    /// </summary>
    public MacRect? GetPendingDirtyRect(MacRect viewportRect, float fullRepaintThreshold = 0.65f)
    {
        MacDirtyRectStatus status = PeekDirtyState(viewportRect, out MacRect rect, fullRepaintThreshold);
        return status switch
        {
            MacDirtyRectStatus.FullRepaint => null,
            MacDirtyRectStatus.Partial => rect,
            _ => MacRect.Empty
        };
    }

    /// <summary>
    /// Consumes and resets the accumulated dirty state for the current frame.
    /// Returns a non-empty viewport-clamped <see cref="MacRect"/> when a partial repaint should be performed,
    /// returns <see cref="MacRect.Empty"/> when partial dirty rectangles were queued (without
    /// <see cref="IsFullDirty"/>) but all clipped completely outside the viewport,
    /// or returns <see langword="null"/> when a full repaint is required (because <see cref="IsFullDirty"/> was set,
    /// no partial region was pending, the viewport is invalid, or the damaged area ratio meets or exceeds
    /// <paramref name="fullRepaintThreshold"/>).
    /// </summary>
    public MacRect? ConsumeDirtyRect(MacSize viewportSize, float fullRepaintThreshold = 0.65f)
    {
        if (viewportSize.IsEmpty || !IsFinite(viewportSize.Width) || !IsFinite(viewportSize.Height))
        {
            Clear();
            return null;
        }

        return ConsumeDirtyRect(new MacRect(0f, 0f, viewportSize.Width, viewportSize.Height), fullRepaintThreshold);
    }

    /// <summary>
    /// Consumes and resets the accumulated dirty state against an explicit <paramref name="viewportRect"/>.
    /// Returns a non-empty viewport-clamped <see cref="MacRect"/> for partial repaint,
    /// <see cref="MacRect.Empty"/> when partial dirty rectangles fell completely outside <paramref name="viewportRect"/>,
    /// or <see langword="null"/> when a full repaint is required or no dirty region was pending.
    /// </summary>
    public MacRect? ConsumeDirtyRect(MacRect viewportRect, float fullRepaintThreshold = 0.65f)
    {
        bool wasFullDirty = _isFullDirty;
        bool hadPartial = _hasPartialDirty;
        MacRect accumulated = _dirtyBounds;

        Clear();

        if (wasFullDirty || !hadPartial || accumulated.IsEmpty || viewportRect.IsEmpty || !IsFiniteRect(viewportRect))
            return null;

        MacDirtyRectStatus status = EvaluateDirtyState(
            isFullDirty: false,
            hasPartialDirty: true,
            accumulatedBounds: accumulated,
            viewportRect: viewportRect,
            fullRepaintThreshold: fullRepaintThreshold,
            out MacRect rect);

        return status switch
        {
            MacDirtyRectStatus.Partial => rect,
            MacDirtyRectStatus.ClippedOutsideViewport => MacRect.Empty,
            _ => null
        };
    }

    private static MacDirtyRectStatus EvaluateDirtyState(
        bool isFullDirty,
        bool hasPartialDirty,
        MacRect accumulatedBounds,
        MacRect viewportRect,
        float fullRepaintThreshold,
        out MacRect dirtyRect)
    {
        if (isFullDirty)
        {
            dirtyRect = viewportRect;
            return MacDirtyRectStatus.FullRepaint;
        }

        if (!hasPartialDirty || accumulatedBounds.IsEmpty)
        {
            dirtyRect = MacRect.Empty;
            return MacDirtyRectStatus.None;
        }

        if (viewportRect.IsEmpty || !IsFiniteRect(viewportRect))
        {
            dirtyRect = MacRect.Empty;
            return MacDirtyRectStatus.ClippedOutsideViewport;
        }

        MacRect clamped = accumulatedBounds.Intersect(viewportRect);
        if (clamped.IsEmpty)
        {
            dirtyRect = MacRect.Empty;
            return MacDirtyRectStatus.ClippedOutsideViewport;
        }

        float threshold = MathHelper.Clamp(fullRepaintThreshold, 0.01f, 1f);
        float viewportArea = viewportRect.Width * viewportRect.Height;
        float dirtyArea = clamped.Width * clamped.Height;

        if (viewportArea <= 0f || (dirtyArea / viewportArea) >= threshold)
        {
            dirtyRect = viewportRect;
            return MacDirtyRectStatus.FullRepaint;
        }

        dirtyRect = clamped;
        return MacDirtyRectStatus.Partial;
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
