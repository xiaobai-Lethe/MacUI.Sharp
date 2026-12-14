using MacUI.Sharp.Primitives;

namespace MacUI.Sharp.Core;

/// <summary>
/// Zero-allocation stack-resident scope restoring thread-local render culling state on disposal.
/// </summary>
internal readonly struct MacRenderCullScope : IDisposable
{
    private readonly bool _isActive;
    private readonly bool _hasPreviousClip;
    private readonly MacRect _previousClip;
    private readonly bool _wasSuspended;
    private readonly bool _wasFrameActive;
    private readonly bool _wasPartialDirtyClip;
    private readonly bool _restoreCulledCount;
    private readonly int _previousCulledCount;

    internal MacRenderCullScope(
        bool isActive,
        bool hasPreviousClip,
        MacRect previousClip,
        bool wasSuspended,
        bool wasFrameActive,
        bool wasPartialDirtyClip = false,
        bool restoreCulledCount = false,
        int previousCulledCount = 0)
    {
        _isActive = isActive;
        _hasPreviousClip = hasPreviousClip;
        _previousClip = previousClip;
        _wasSuspended = wasSuspended;
        _wasFrameActive = wasFrameActive;
        _wasPartialDirtyClip = wasPartialDirtyClip;
        _restoreCulledCount = restoreCulledCount;
        _previousCulledCount = previousCulledCount;
    }

    public void Dispose()
    {
        if (_isActive)
        {
            MacRenderCullContext.Restore(
                _hasPreviousClip,
                _previousClip,
                _wasSuspended,
                _wasFrameActive,
                _wasPartialDirtyClip,
                _restoreCulledCount,
                _previousCulledCount);
        }
    }
}

/// <summary>
/// Zero-allocation thread-local render culling context tracking the active window/viewport clip
/// rectangle and skipping offscreen visual subtrees during <see cref="MacElement.Render"/>.
/// Supports nested clip scopes and unbounded/suspended scopes for <see cref="MacElement.RenderTransform"/>
/// and coordinate-transforming containers (such as <c>MacViewbox</c>).
/// </summary>
internal static class MacRenderCullContext
{
    [ThreadStatic] private static bool _isFrameActive;
    [ThreadStatic] private static bool _hasActiveClip;
    [ThreadStatic] private static MacRect _activeClipRect;
    [ThreadStatic] private static bool _isSuspended;
    [ThreadStatic] private static bool _isPartialDirtyClip;
    [ThreadStatic] private static int _culledCount;

    /// <summary>
    /// Gets the active window-space cull clip rectangle, or <see langword="null"/> when no clip is active
    /// or culling is currently suspended inside a transformed subtree.
    /// </summary>
    internal static MacRect? ActiveClipRect => (!_isSuspended && _hasActiveClip) ? _activeClipRect : (MacRect?)null;

    internal static bool IsSuspended => _isSuspended;

    internal static bool IsPartialDirtyClip => _isPartialDirtyClip;

    internal static int CulledCount => _culledCount;

    internal static MacRenderCullScope BeginFrame(MacRect initialClip, bool isPartialDirtyClip = false)
    {
        var scope = new MacRenderCullScope(
            isActive: true,
            hasPreviousClip: _hasActiveClip,
            previousClip: _activeClipRect,
            wasSuspended: _isSuspended,
            wasFrameActive: _isFrameActive,
            wasPartialDirtyClip: _isPartialDirtyClip,
            restoreCulledCount: true,
            previousCulledCount: _culledCount);

        _culledCount = 0;
        _isSuspended = false;
        _isPartialDirtyClip = isPartialDirtyClip;
        if (!initialClip.IsEmpty && IsFiniteRect(initialClip))
        {
            _activeClipRect = initialClip;
            _hasActiveClip = true;
            _isFrameActive = true;
        }
        else
        {
            _activeClipRect = MacRect.Empty;
            _hasActiveClip = false;
            _isFrameActive = false;
        }

        return scope;
    }

    internal static int ResetAndBeginFrame(MacRect initialClip, bool isPartialDirtyClip = false)
    {
        _culledCount = 0;
        _isSuspended = false;
        _isPartialDirtyClip = isPartialDirtyClip;
        if (!initialClip.IsEmpty && IsFiniteRect(initialClip))
        {
            _activeClipRect = initialClip;
            _hasActiveClip = true;
            _isFrameActive = true;
        }
        else
        {
            _activeClipRect = MacRect.Empty;
            _hasActiveClip = false;
            _isFrameActive = false;
        }

        return 0;
    }

    internal static int EndFrame()
    {
        int count = _culledCount;
        _culledCount = 0;
        _isFrameActive = false;
        _hasActiveClip = false;
        _activeClipRect = MacRect.Empty;
        _isSuspended = false;
        _isPartialDirtyClip = false;
        return count;
    }

    /// <summary>
    /// Narrows the active culling clip rectangle by intersecting it with <paramref name="clipRect"/>.
    /// Safely becomes a no-op while culling is suspended inside a transformed subtree so untransformed
    /// ancestor bounds never intersect with transformed local coordinates.
    /// </summary>
    internal static MacRenderCullScope PushClipRect(MacRect clipRect)
    {
        if (_isSuspended || !IsFiniteRect(clipRect))
            return default;

        var scope = new MacRenderCullScope(
            isActive: true,
            hasPreviousClip: _hasActiveClip,
            previousClip: _activeClipRect,
            wasSuspended: _isSuspended,
            wasFrameActive: _isFrameActive,
            wasPartialDirtyClip: _isPartialDirtyClip);

        _activeClipRect = _hasActiveClip ? _activeClipRect.Intersect(clipRect) : clipRect;
        _hasActiveClip = true;
        _isFrameActive = true;
        return scope;
    }

    /// <summary>
    /// Enters an unbounded culling scope (alias for <see cref="SuspendCulling"/>) so descendants inside a
    /// <see cref="MacElement.RenderTransform"/> or coordinate-transforming container (such as <c>MacViewbox</c>)
    /// are never falsely culled against untransformed ancestor clip rectangles.
    /// </summary>
    internal static MacRenderCullScope PushUnboundedScope() => SuspendCulling();

    /// <summary>
    /// Suspends subtree render culling until the returned scope is disposed.
    /// Nested calls while already suspended return a no-op scope so inner disposal preserves outer suspension.
    /// </summary>
    internal static MacRenderCullScope SuspendCulling()
    {
        if (_isSuspended)
            return default;

        var scope = new MacRenderCullScope(
            isActive: true,
            hasPreviousClip: _hasActiveClip,
            previousClip: _activeClipRect,
            wasSuspended: _isSuspended,
            wasFrameActive: _isFrameActive,
            wasPartialDirtyClip: _isPartialDirtyClip);

        _isSuspended = true;
        return scope;
    }

    internal static bool ShouldCull(MacRect bounds, float safetyMargin)
    {
        if (!_isFrameActive || _isSuspended || !_hasActiveClip)
            return false;

        if (!IsFiniteRect(bounds))
            return false;

        if (_activeClipRect.IsEmpty)
        {
            _culledCount++;
            return true;
        }

        float safeMargin = (!float.IsNaN(safetyMargin) && !float.IsInfinity(safetyMargin) && safetyMargin > 0f)
            ? safetyMargin
            : 0f;

        MacRect padded = bounds.Inflate(safeMargin, safeMargin);
        if (!padded.IntersectsWith(_activeClipRect))
        {
            _culledCount++;
            return true;
        }

        return false;
    }

    internal static void Restore(
        bool hasPreviousClip,
        MacRect previousClip,
        bool wasSuspended,
        bool wasFrameActive,
        bool wasPartialDirtyClip,
        bool restoreCulledCount,
        int previousCulledCount)
    {
        _hasActiveClip = hasPreviousClip;
        _activeClipRect = previousClip;
        _isSuspended = wasSuspended;
        _isFrameActive = wasFrameActive;
        _isPartialDirtyClip = wasPartialDirtyClip;
        if (restoreCulledCount)
            _culledCount = previousCulledCount;
    }

    private static bool IsFiniteRect(MacRect rect) =>
        IsFinite(rect.X) && IsFinite(rect.Y) && IsFinite(rect.Width) && IsFinite(rect.Height);

    private static bool IsFinite(float value) =>
        !float.IsNaN(value) && !float.IsInfinity(value);
}
