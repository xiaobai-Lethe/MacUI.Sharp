using System.Collections;
using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Compatibility;
using MacUI.Sharp.Core;
using MacUI.Sharp.Primitives;

namespace MacUI.Sharp.Diagnostics;

/// <summary>
/// Identifies the active inspector tab displayed inside the in-app DevTools panel.
/// </summary>
public enum MacDevToolsTab
{
    /// <summary>
    /// Displays the live hierarchical visual tree with selection and element inspection.
    /// </summary>
    VisualTree = 0,

    /// <summary>
    /// Displays categorized layout, styling, and state properties for the selected element.
    /// </summary>
    Properties = 1,

    /// <summary>
    /// Displays the real-time ring-buffered input and routed event log.
    /// </summary>
    Events = 2,

    /// <summary>
    /// Displays the live accessibility tree metadata, roles, and patterns for inspection.
    /// </summary>
    Accessibility = 3,

    /// <summary>
    /// Displays real-time frame time, FPS, P95 latency, dirty-rect, and managed memory telemetry.
    /// </summary>
    Performance = 4
}

/// <summary>
/// Controls where the in-app DevTools inspector panel is docked within the host window.
/// </summary>
public enum MacDevToolsDockPosition
{
    /// <summary>
    /// Docks the inspector panel along the right edge of the host window.
    /// </summary>
    Right = 0,

    /// <summary>
    /// Docks the inspector panel along the bottom edge of the host window.
    /// </summary>
    Bottom = 1
}

/// <summary>
/// Configuration options controlling keyboard activation, overlay visualizations, docking layout,
/// and telemetry buffer capacities for the in-app DevTools host.
/// </summary>
public sealed class MacDevToolsOptions
{
    /// <summary>
    /// Gets or sets the keyboard key used to toggle the DevTools inspector overlay. Defaults to <see cref="MacKey.F12"/>.
    /// </summary>
    public MacKey ToggleKey { get; set; } = MacKey.F12;

    /// <summary>
    /// Gets or sets the required keyboard modifier combination for <see cref="ToggleKey"/>.
    /// Defaults to <see cref="MacKeyModifiers.None"/>.
    /// </summary>
    public MacKeyModifiers ToggleModifiers { get; set; } = MacKeyModifiers.None;

    /// <summary>
    /// Gets or sets whether the lightweight floating performance HUD overlay is visible.
    /// </summary>
    public bool ShowPerformanceHud { get; set; }

    /// <summary>
    /// Gets or sets whether element layout bounds outlines are rendered over the live visual tree.
    /// </summary>
    public bool ShowLayoutBounds { get; set; }

    /// <summary>
    /// Gets or sets whether the decaying dirty-rect repaint heatmap overlay is rendered.
    /// </summary>
    public bool ShowDirtyRectHeatmap { get; set; }

    /// <summary>
    /// Gets or sets the edge of the window where the inspector panel is docked.
    /// Defaults to <see cref="MacDevToolsDockPosition.Right"/>.
    /// </summary>
    public MacDevToolsDockPosition DockPosition { get; set; } = MacDevToolsDockPosition.Right;

    /// <summary>
    /// Gets or sets the preferred inspector panel width (or height when docked at the bottom) in DIPs.
    /// Defaults to <c>360</c>.
    /// </summary>
    public float PanelWidth { get; set; } = 360f;

    /// <summary>
    /// Gets or sets the maximum number of event entries retained in the telemetry event ring buffer.
    /// Defaults to <c>200</c>.
    /// </summary>
    public int MaxEventLogEntries { get; set; } = 200;

    /// <summary>
    /// Gets or sets the maximum number of frame samples retained in the telemetry frame ring buffer.
    /// Defaults to <c>120</c>.
    /// </summary>
    public int MaxFrameSamples { get; set; } = 120;
}

/// <summary>
/// Represents a single recorded input, focus, or routed event captured by <see cref="MacDevToolsTelemetry"/>.
/// </summary>
public sealed class MacDevToolsEventEntry
{
    /// <summary>
    /// Initializes a new empty <see cref="MacDevToolsEventEntry"/> instance.
    /// </summary>
    public MacDevToolsEventEntry()
    {
    }

    /// <summary>
    /// Initializes a new <see cref="MacDevToolsEventEntry"/> instance with explicit event metadata.
    /// </summary>
    /// <param name="timestampUtc">The UTC timestamp when the event was recorded.</param>
    /// <param name="eventType">The event category or name (for example, <c>PointerDown</c> or <c>KeyDown</c>).</param>
    /// <param name="sourceType">The runtime type name of the originating visual element.</param>
    /// <param name="sourceName">The element name or display identifier of the originating visual element.</param>
    /// <param name="detail">Additional human-readable event payload summary.</param>
    /// <param name="handled">Whether the event was marked as handled during routing.</param>
    public MacDevToolsEventEntry(
        DateTime timestampUtc,
        string eventType,
        string sourceType,
        string sourceName,
        string detail,
        bool handled)
    {
        TimestampUtc = timestampUtc;
        EventType = eventType ?? string.Empty;
        SourceType = sourceType ?? string.Empty;
        SourceName = sourceName ?? string.Empty;
        Detail = detail ?? string.Empty;
        Handled = handled;
    }

    /// <summary>
    /// Gets the UTC timestamp when this event was recorded.
    /// </summary>
    public DateTime TimestampUtc { get; init; }

    /// <summary>
    /// Gets the event type or routed event name.
    /// </summary>
    public string EventType { get; init; } = string.Empty;

    /// <summary>
    /// Gets the type name of the element that originated or received the event.
    /// </summary>
    public string SourceType { get; init; } = string.Empty;

    /// <summary>
    /// Gets the optional identifier or display name of the event source element.
    /// </summary>
    public string SourceName { get; init; } = string.Empty;

    /// <summary>
    /// Gets the formatted event payload details (coordinates, key name, button, modifiers, etc.).
    /// </summary>
    public string Detail { get; init; } = string.Empty;

    /// <summary>
    /// Gets a value indicating whether the event was marked as handled.
    /// </summary>
    public bool Handled { get; init; }
}

/// <summary>
/// Represents a single frame timing, invalidation, draw-volume, and managed-memory telemetry sample.
/// </summary>
public sealed class MacDevToolsFrameSample
{
    /// <summary>
    /// Initializes a new empty <see cref="MacDevToolsFrameSample"/> instance.
    /// </summary>
    public MacDevToolsFrameSample()
    {
    }

    /// <summary>
    /// Initializes a new <see cref="MacDevToolsFrameSample"/> instance with measured frame metrics.
    /// </summary>
    /// <param name="frameTimeMs">Measured frame duration in milliseconds.</param>
    /// <param name="fps">Instantaneous frames per second derived from <paramref name="frameTimeMs"/>.</param>
    /// <param name="dirtyRectCount">Number of dirty rectangles rasterized in this frame.</param>
    /// <param name="drawCommandCount">Number of recorded draw commands executed in this frame.</param>
    /// <param name="managedMemoryBytes">Approximate managed heap occupancy in bytes when sampled.</param>
    public MacDevToolsFrameSample(
        double frameTimeMs,
        double fps,
        int dirtyRectCount,
        int drawCommandCount,
        long managedMemoryBytes)
    {
        FrameTimeMs = frameTimeMs;
        Fps = fps;
        DirtyRectCount = Math.Max(0, dirtyRectCount);
        DrawCommandCount = Math.Max(0, drawCommandCount);
        ManagedMemoryBytes = Math.Max(0L, managedMemoryBytes);
    }

    /// <summary>
    /// Gets the measured frame duration in milliseconds.
    /// </summary>
    public double FrameTimeMs { get; init; }

    /// <summary>
    /// Gets the instantaneous frame rate in frames per second for this sample.
    /// </summary>
    public double Fps { get; init; }

    /// <summary>
    /// Gets the number of dirty rectangles processed during this frame.
    /// </summary>
    public int DirtyRectCount { get; init; }

    /// <summary>
    /// Gets the number of draw commands recorded during this frame.
    /// </summary>
    public int DrawCommandCount { get; init; }

    /// <summary>
    /// Gets the approximate managed heap size in bytes when this frame sample was captured.
    /// </summary>
    public long ManagedMemoryBytes { get; init; }
}

/// <summary>
/// Represents a single categorized key-value property entry displayed in the DevTools Properties inspector.
/// </summary>
public sealed class MacDevToolsPropertyRow
{
    /// <summary>
    /// Initializes a new empty <see cref="MacDevToolsPropertyRow"/> instance.
    /// </summary>
    public MacDevToolsPropertyRow()
    {
    }

    /// <summary>
    /// Initializes a new <see cref="MacDevToolsPropertyRow"/> instance.
    /// </summary>
    /// <param name="category">Logical section heading (for example, <c>Layout</c>, <c>Appearance</c>, or <c>Accessibility</c>).</param>
    /// <param name="name">Property display name.</param>
    /// <param name="value">Formatted string representation of the current property value.</param>
    public MacDevToolsPropertyRow(string category, string name, string value)
    {
        Category = category ?? string.Empty;
        Name = name ?? string.Empty;
        Value = value ?? string.Empty;
    }

    /// <summary>
    /// Gets the logical category heading grouping this property.
    /// </summary>
    public string Category { get; init; } = string.Empty;

    /// <summary>
    /// Gets the property name.
    /// </summary>
    public string Name { get; init; } = string.Empty;

    /// <summary>
    /// Gets the formatted property value string.
    /// </summary>
    public string Value { get; init; } = string.Empty;
}

/// <summary>
/// Represents a flattened visual-tree snapshot row referencing a live <see cref="MacElement"/> for inspection.
/// </summary>
public sealed class MacDevToolsVisualNode
{
    /// <summary>
    /// Initializes a new empty <see cref="MacDevToolsVisualNode"/> instance for object-initializer usage.
    /// </summary>
    public MacDevToolsVisualNode()
    {
        Element = null!;
    }

    /// <summary>
    /// Initializes a new <see cref="MacDevToolsVisualNode"/> instance describing <paramref name="element"/>.
    /// </summary>
    /// <param name="element">The live visual element represented by this node.</param>
    /// <param name="typeName">The concise type name of the element.</param>
    /// <param name="displayName">The human-readable display label (name, title, or accessibility label).</param>
    /// <param name="windowBounds">The element bounds in window DIP coordinates.</param>
    /// <param name="depth">Zero-based tree depth relative to the inspected root.</param>
    /// <param name="isVisible">Whether the element is currently visible.</param>
    /// <param name="isFocused">Whether the element currently owns keyboard focus.</param>
    /// <param name="childCount">Number of direct visual children belonging to the element.</param>
    public MacDevToolsVisualNode(
        MacElement element,
        string typeName,
        string displayName,
        MacRect windowBounds,
        int depth,
        bool isVisible,
        bool isFocused,
        int childCount)
    {
        Element = element ?? throw new ArgumentNullException(nameof(element));
        TypeName = typeName ?? string.Empty;
        DisplayName = displayName ?? string.Empty;
        WindowBounds = windowBounds;
        Depth = Math.Max(0, depth);
        IsVisible = isVisible;
        IsFocused = isFocused;
        ChildCount = Math.Max(0, childCount);
    }

    /// <summary>
    /// Gets the live <see cref="MacElement"/> referenced by this visual tree entry.
    /// </summary>
    public MacElement Element { get; init; }

    /// <summary>
    /// Gets the concise element type name.
    /// </summary>
    public string TypeName { get; init; } = string.Empty;

    /// <summary>
    /// Gets the human-readable element display name or identifier.
    /// </summary>
    public string DisplayName { get; init; } = string.Empty;

    /// <summary>
    /// Gets the arranged bounds of the element in window DIP coordinates.
    /// </summary>
    public MacRect WindowBounds { get; init; }

    /// <summary>
    /// Gets the zero-based indentation depth in the visual tree.
    /// </summary>
    public int Depth { get; init; }

    /// <summary>
    /// Gets a value indicating whether the element is currently visible.
    /// </summary>
    public bool IsVisible { get; init; }

    /// <summary>
    /// Gets a value indicating whether the element currently holds keyboard focus.
    /// </summary>
    public bool IsFocused { get; init; }

    /// <summary>
    /// Gets the number of direct child elements under this node.
    /// </summary>
    public int ChildCount { get; init; }
}

/// <summary>
/// Represents an active dirty-rectangle region tracked for the DevTools repaint heatmap overlay.
/// </summary>
public sealed class MacDevToolsDirtyRectEntry
{
    private float _intensity = 1f;
    private int _hitCount = 1;

    /// <summary>
    /// Initializes a new <see cref="MacDevToolsDirtyRectEntry"/> instance with default heat intensity (<c>1.0</c>).
    /// </summary>
    public MacDevToolsDirtyRectEntry()
    {
    }

    /// <summary>
    /// Initializes a new <see cref="MacDevToolsDirtyRectEntry"/> instance.
    /// </summary>
    /// <param name="bounds">The invalidated rectangle in window DIP coordinates.</param>
    /// <param name="intensity">Initial heat intensity clamped to <c>[0..1]</c>.</param>
    /// <param name="hitCount">Accumulated invalidation hit count for this region.</param>
    public MacDevToolsDirtyRectEntry(MacRect bounds, float intensity = 1f, int hitCount = 1)
    {
        Bounds = bounds;
        Intensity = intensity;
        HitCount = hitCount;
    }

    /// <summary>
    /// Gets or sets the invalidated rectangle in window DIP coordinates.
    /// </summary>
    public MacRect Bounds { get; set; }

    /// <summary>
    /// Gets or sets the normalized heatmap intensity in the closed range <c>[0..1]</c>.
    /// </summary>
    public float Intensity
    {
        get => _intensity;
        set => _intensity = float.IsNaN(value)
            ? 0f
            : MathHelper.Clamp(value, 0f, 1f);
    }

    /// <summary>
    /// Gets or sets the accumulated number of overlapping invalidations coalesced into this entry.
    /// </summary>
    public int HitCount
    {
        get => _hitCount;
        set => _hitCount = Math.Max(0, value);
    }
}

/// <summary>
/// Maintains bounded ring buffers for frame timing telemetry, input/routed event history,
/// and coalesced decaying dirty-rect heatmap entries without per-frame heap churn.
/// </summary>
public sealed class MacDevToolsTelemetry
{
    private const double DirtyRectDecayDurationSeconds = 0.9;
    private const float DirtyRectPruneThreshold = 0.02f;
    private const double MaxReportedFps = 10000.0;

    private readonly RingBuffer<MacDevToolsEventEntry> _eventLog;
    private readonly RingBuffer<MacDevToolsFrameSample> _frameSamples;
    private readonly List<MacDevToolsDirtyRectEntry> _dirtyRects;
    private readonly IReadOnlyList<MacDevToolsDirtyRectEntry> _dirtyRectsView;
    private readonly double[] _sortScratch;
    private readonly int _maxDirtyRects;

    private bool _frameStatsDirty;
    private double _cachedAverageFps;
    private double _cachedAverageFrameTimeMs;
    private double _cachedP95FrameTimeMs;

    /// <summary>
    /// Initializes a new <see cref="MacDevToolsTelemetry"/> instance with bounded buffer capacities.
    /// </summary>
    /// <param name="maxEventEntries">Maximum number of event entries retained in <see cref="EventLog"/> (clamped to at least 1).</param>
    /// <param name="maxFrameSamples">Maximum number of frame samples retained in <see cref="FrameSamples"/> (clamped to at least 1).</param>
    /// <param name="maxDirtyRects">Maximum number of concurrent heatmap entries retained in <see cref="DirtyRects"/> (clamped to at least 1).</param>
    public MacDevToolsTelemetry(int maxEventEntries = 200, int maxFrameSamples = 120, int maxDirtyRects = 48)
    {
        int safeEventCap = Math.Max(1, maxEventEntries);
        int safeFrameCap = Math.Max(1, maxFrameSamples);
        _maxDirtyRects = Math.Max(1, maxDirtyRects);

        _eventLog = new RingBuffer<MacDevToolsEventEntry>(safeEventCap);
        _frameSamples = new RingBuffer<MacDevToolsFrameSample>(safeFrameCap);
        _dirtyRects = new List<MacDevToolsDirtyRectEntry>(_maxDirtyRects);
        _dirtyRectsView = _dirtyRects.AsReadOnly();
        _sortScratch = new double[safeFrameCap];
    }

    /// <summary>
    /// Gets the ring-buffered frame samples ordered chronologically from oldest to newest.
    /// </summary>
    public IReadOnlyList<MacDevToolsFrameSample> FrameSamples => _frameSamples;

    /// <summary>
    /// Gets the ring-buffered event entries ordered chronologically from oldest to newest.
    /// </summary>
    public IReadOnlyList<MacDevToolsEventEntry> EventLog => _eventLog;

    /// <summary>
    /// Gets the active coalesced dirty-rect heatmap entries.
    /// </summary>
    public IReadOnlyList<MacDevToolsDirtyRectEntry> DirtyRects => _dirtyRectsView;

    /// <summary>
    /// Gets the maximum number of event entries retained in <see cref="EventLog"/>.
    /// </summary>
    public int MaxEventEntries => _eventLog.Capacity;

    /// <summary>
    /// Gets the maximum number of frame samples retained in <see cref="FrameSamples"/>.
    /// </summary>
    public int MaxFrameSamples => _frameSamples.Capacity;

    /// <summary>
    /// Gets the maximum number of active dirty-rect entries retained in <see cref="DirtyRects"/>.
    /// </summary>
    public int MaxDirtyRects => _maxDirtyRects;

    /// <summary>
    /// Gets the cumulative total number of frames recorded since this telemetry instance was created.
    /// </summary>
    public long TotalFramesRecorded { get; private set; }

    /// <summary>
    /// Gets the cumulative total number of events recorded since this telemetry instance was created.
    /// </summary>
    public long TotalEventsRecorded { get; private set; }

    /// <summary>
    /// Gets the rolling effective average FPS across the currently buffered <see cref="FrameSamples"/>.
    /// </summary>
    public double AverageFps
    {
        get
        {
            EnsureFrameStats();
            return _cachedAverageFps;
        }
    }

    /// <summary>
    /// Gets the arithmetic mean frame duration in milliseconds across the currently buffered <see cref="FrameSamples"/>.
    /// </summary>
    public double AverageFrameTimeMs
    {
        get
        {
            EnsureFrameStats();
            return _cachedAverageFrameTimeMs;
        }
    }

    /// <summary>
    /// Gets the 95th-percentile (P95) frame duration in milliseconds across the currently buffered <see cref="FrameSamples"/>.
    /// </summary>
    public double P95FrameTimeMs
    {
        get
        {
            EnsureFrameStats();
            return _cachedP95FrameTimeMs;
        }
    }

    /// <summary>
    /// Gets a value indicating whether any dirty-rect heatmap entry currently holds active intensity above the prune threshold.
    /// </summary>
    public bool HasActiveDirtyHeat
    {
        get
        {
            for (int i = 0; i < _dirtyRects.Count; i++)
            {
                if (_dirtyRects[i].Intensity > DirtyRectPruneThreshold)
                    return true;
            }

            return false;
        }
    }

    /// <summary>
    /// Records a rendered frame sample into the frame ring buffer and updates cumulative frame statistics.
    /// </summary>
    /// <param name="frameTimeMs">Measured frame duration in milliseconds (negative or non-finite values are clamped to <c>0</c>).</param>
    /// <param name="dirtyRectCount">Number of dirty rectangles processed in this frame.</param>
    /// <param name="drawCommandCount">Optional number of draw commands recorded during this frame.</param>
    public void RecordFrame(double frameTimeMs, int dirtyRectCount, int drawCommandCount = 0)
    {
        double sanitizedMs = double.IsNaN(frameTimeMs) || double.IsInfinity(frameTimeMs) || frameTimeMs < 0.0
            ? 0.0
            : frameTimeMs;
        double fps = sanitizedMs > 0.0
            ? Math.Min(MaxReportedFps, 1000.0 / sanitizedMs)
            : 0.0;
        long managedMemoryBytes = GC.GetTotalMemory(forceFullCollection: false);

        _frameSamples.Add(new MacDevToolsFrameSample(
            sanitizedMs,
            fps,
            dirtyRectCount,
            drawCommandCount,
            managedMemoryBytes));

        TotalFramesRecorded++;
        _frameStatsDirty = true;
    }

    /// <summary>
    /// Records an input or routed event entry into the event log ring buffer.
    /// </summary>
    /// <param name="eventType">The event category or routed event name.</param>
    /// <param name="sourceType">The type name of the originating element.</param>
    /// <param name="sourceName">The optional name or display label of the originating element.</param>
    /// <param name="detail">Formatted detail summary describing the event payload.</param>
    /// <param name="handled">Whether the event was marked as handled.</param>
    public void RecordEvent(string eventType, string sourceType, string sourceName, string detail, bool handled)
    {
        _eventLog.Add(new MacDevToolsEventEntry(
            DateTime.UtcNow,
            eventType,
            sourceType,
            sourceName,
            detail,
            handled));

        TotalEventsRecorded++;
    }

    /// <summary>
    /// Records a dirty rectangle in window DIP coordinates for heatmap visualization.
    /// Overlapping or identical rectangles are coalesced into their bounding union with boosted
    /// <see cref="MacDevToolsDirtyRectEntry.HitCount"/> and reset <see cref="MacDevToolsDirtyRectEntry.Intensity"/> (<c>1.0</c>),
    /// keeping the collection bounded at <see cref="MaxDirtyRects"/>.
    /// </summary>
    /// <param name="rect">The invalidated rectangle in window DIP coordinates.</param>
    public void RecordDirtyRect(MacRect rect)
    {
        if (rect.IsEmpty || !IsFiniteRect(rect))
            return;

        int firstMatchIndex = -1;
        MacRect mergedBounds = rect;
        int mergedHitCount = 1;

        for (int i = 0; i < _dirtyRects.Count; i++)
        {
            MacDevToolsDirtyRectEntry existing = _dirtyRects[i];
            if (existing.Bounds.IntersectsWith(mergedBounds))
            {
                mergedBounds = Union(existing.Bounds, mergedBounds);
                mergedHitCount = SaturatingAdd(mergedHitCount, Math.Max(1, existing.HitCount));
                firstMatchIndex = i;
                break;
            }
        }

        if (firstMatchIndex >= 0)
        {
            bool expanded;
            do
            {
                expanded = false;
                for (int i = _dirtyRects.Count - 1; i >= 0; i--)
                {
                    if (i == firstMatchIndex)
                        continue;

                    MacDevToolsDirtyRectEntry candidate = _dirtyRects[i];
                    if (candidate.Bounds.IntersectsWith(mergedBounds))
                    {
                        mergedBounds = Union(candidate.Bounds, mergedBounds);
                        mergedHitCount = SaturatingAdd(mergedHitCount, Math.Max(1, candidate.HitCount));
                        _dirtyRects.RemoveAt(i);
                        if (i < firstMatchIndex)
                            firstMatchIndex--;
                        expanded = true;
                    }
                }
            }
            while (expanded);

            MacDevToolsDirtyRectEntry target = _dirtyRects[firstMatchIndex];
            target.Bounds = mergedBounds;
            target.Intensity = 1f;
            target.HitCount = mergedHitCount;
            return;
        }

        if (_dirtyRects.Count >= _maxDirtyRects)
        {
            int evictIndex = 0;
            float lowestIntensity = _dirtyRects[0].Intensity;
            for (int i = 1; i < _dirtyRects.Count; i++)
            {
                float candidateIntensity = _dirtyRects[i].Intensity;
                if (candidateIntensity < lowestIntensity)
                {
                    lowestIntensity = candidateIntensity;
                    evictIndex = i;
                }
            }

            _dirtyRects.RemoveAt(evictIndex);
        }

        _dirtyRects.Add(new MacDevToolsDirtyRectEntry(rect, 1f, 1));
    }

    /// <summary>
    /// Advances dirty-rect heatmap decay smoothly over approximately <c>0.9</c> seconds,
    /// pruning entries whose intensity reaches or drops below <c>0.02</c>.
    /// </summary>
    /// <param name="deltaSeconds">Elapsed time since the previous step in seconds.</param>
    /// <returns><see langword="true"/> if any active dirty-rect heat decayed or was pruned; otherwise <see langword="false"/>.</returns>
    public bool StepDecay(double deltaSeconds)
    {
        if (double.IsNaN(deltaSeconds) || double.IsInfinity(deltaSeconds) || deltaSeconds <= 0.0)
            return false;

        if (_dirtyRects.Count == 0)
            return false;

        float decay = (float)(deltaSeconds / DirtyRectDecayDurationSeconds);
        if (decay <= 0f)
            return false;

        bool changed = false;
        for (int i = _dirtyRects.Count - 1; i >= 0; i--)
        {
            MacDevToolsDirtyRectEntry entry = _dirtyRects[i];
            float nextIntensity = entry.Intensity - decay;
            if (nextIntensity <= DirtyRectPruneThreshold)
            {
                _dirtyRects.RemoveAt(i);
                changed = true;
            }
            else if (nextIntensity < entry.Intensity)
            {
                entry.Intensity = nextIntensity;
                changed = true;
            }
        }

        return changed;
    }

    /// <summary>
    /// Clears all buffered event entries from <see cref="EventLog"/> without resetting <see cref="TotalEventsRecorded"/>.
    /// </summary>
    public void ClearEvents() => _eventLog.Clear();

    /// <summary>
    /// Clears all buffered frame samples from <see cref="FrameSamples"/> and resets rolling statistics
    /// without resetting <see cref="TotalFramesRecorded"/>.
    /// </summary>
    public void ClearFrameSamples()
    {
        _frameSamples.Clear();
        _cachedAverageFps = 0.0;
        _cachedAverageFrameTimeMs = 0.0;
        _cachedP95FrameTimeMs = 0.0;
        _frameStatsDirty = false;
    }

    /// <summary>
    /// Clears all active dirty-rect heatmap entries from <see cref="DirtyRects"/>.
    /// </summary>
    public void ClearDirtyRects() => _dirtyRects.Clear();

    private void EnsureFrameStats()
    {
        if (!_frameStatsDirty)
            return;

        int count = _frameSamples.Count;
        if (count == 0)
        {
            _cachedAverageFrameTimeMs = 0.0;
            _cachedAverageFps = 0.0;
            _cachedP95FrameTimeMs = 0.0;
            _frameStatsDirty = false;
            return;
        }

        double totalMs = 0.0;
        for (int i = 0; i < count; i++)
        {
            double ms = _frameSamples[i].FrameTimeMs;
            totalMs += ms;
            _sortScratch[i] = ms;
        }

        double avgMs = totalMs / count;
        _cachedAverageFrameTimeMs = avgMs;
        _cachedAverageFps = avgMs > 0.0
            ? Math.Min(MaxReportedFps, 1000.0 / avgMs)
            : 0.0;

        Array.Sort(_sortScratch, 0, count);
        int p95Index = MathHelper.Clamp((int)Math.Ceiling(count * 0.95) - 1, 0, count - 1);
        _cachedP95FrameTimeMs = _sortScratch[p95Index];
        _frameStatsDirty = false;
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

    private static int SaturatingAdd(int a, int b)
    {
        long sum = (long)a + b;
        return sum >= int.MaxValue ? int.MaxValue : (int)sum;
    }

    private sealed class RingBuffer<T> : IReadOnlyList<T>
    {
        private readonly T[] _items;
        private int _start;
        private int _count;

        public RingBuffer(int capacity)
        {
            _items = new T[Math.Max(1, capacity)];
        }

        public int Capacity => _items.Length;

        public int Count => _count;

        public T this[int index]
        {
            get
            {
                if ((uint)index >= (uint)_count)
                    throw new ArgumentOutOfRangeException(nameof(index));

                return _items[(_start + index) % _items.Length];
            }
        }

        public void Add(T item)
        {
            if (_count < _items.Length)
            {
                _items[(_start + _count) % _items.Length] = item;
                _count++;
                return;
            }

            _items[_start] = item;
            _start = (_start + 1) % _items.Length;
        }

        public void Clear()
        {
            if (_count > 0)
            {
                Array.Clear(_items, 0, _items.Length);
                _start = 0;
                _count = 0;
            }
        }

        public IEnumerator<T> GetEnumerator() => new Enumerator(this);

        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

        private struct Enumerator : IEnumerator<T>
        {
            private readonly RingBuffer<T> _buffer;
            private int _index;

            public Enumerator(RingBuffer<T> buffer)
            {
                _buffer = buffer;
                _index = -1;
            }

            public T Current => _buffer[_index];

            object? IEnumerator.Current => Current;

            public bool MoveNext()
            {
                int next = _index + 1;
                if (next < _buffer._count)
                {
                    _index = next;
                    return true;
                }

                return false;
            }

            public void Reset() => _index = -1;

            public void Dispose()
            {
            }
        }
    }
}
