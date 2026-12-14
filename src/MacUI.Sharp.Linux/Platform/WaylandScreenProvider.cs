using System.Globalization;
using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Primitives;

namespace MacUI.Sharp.Linux;

/// <summary>
/// Multi-monitor display discovery provider for Linux native Wayland implementing
/// <see cref="IMacScreenProvider"/> backed by <see cref="WaylandOutputManager"/>.
/// Maps bound <c>wl_output</c> globals (geometry, current mode, effective DPI scale, and refresh rate)
/// to <see cref="MacScreenInfo"/> descriptors and tracks per-window <c>wl_surface::enter</c> output associations.
/// </summary>
public sealed class WaylandScreenProvider : IMacScreenProvider
{
    private const float FallbackWidthPx = 1920f;
    private const float FallbackHeightPx = 1080f;

    private readonly WaylandOutputManager _outputManager;
    private readonly object _windowOutputLock = new();
    private readonly Dictionary<IntPtr, uint> _windowOutputMap = new();

    /// <summary>
    /// Initializes a new <see cref="WaylandScreenProvider"/> backed by <paramref name="outputManager"/>,
    /// defaulting to <see cref="WaylandOutputManager.Shared"/>.
    /// </summary>
    public WaylandScreenProvider(WaylandOutputManager? outputManager = null)
    {
        _outputManager = outputManager ?? WaylandOutputManager.Shared;
    }

    /// <summary>
    /// Gets a value indicating whether at least one Wayland output (<c>wl_output</c>) is currently registered.
    /// </summary>
    public bool HasOutputs => _outputManager.GetOutputsSnapshot().Count > 0;

    /// <summary>
    /// Associates a native Wayland window handle (typically a <c>wl_surface</c> pointer)
    /// with the <c>wl_output</c> global name reported via <c>wl_surface::enter</c>.
    /// </summary>
    public void AssociateWindowOutput(IntPtr windowHandle, uint outputGlobalName)
    {
        if (windowHandle == IntPtr.Zero)
            return;

        lock (_windowOutputLock)
        {
            _windowOutputMap[windowHandle] = outputGlobalName;
        }
    }

    /// <summary>
    /// Removes any previously recorded output association for <paramref name="windowHandle"/>
    /// (for example when a window closes or leaves all tracked outputs).
    /// </summary>
    public void DisassociateWindow(IntPtr windowHandle)
    {
        if (windowHandle == IntPtr.Zero)
            return;

        lock (_windowOutputLock)
        {
            _windowOutputMap.Remove(windowHandle);
        }
    }

    /// <inheritdoc />
    public IReadOnlyList<MacScreenInfo> GetAllScreens()
    {
        IReadOnlyList<WaylandOutputInfo> outputs = _outputManager.GetOutputsSnapshot();
        if (outputs.Count == 0)
            return Array.Empty<MacScreenInfo>();

        int primaryIndex = ResolvePrimaryIndex(outputs);
        return BuildScreenArray(outputs, primaryIndex);
    }

    /// <summary>
    /// Returns the primary Wayland display output mapped to <see cref="MacScreenInfo"/>,
    /// or <see langword="null"/> when no Wayland outputs are currently known.
    /// </summary>
    public MacScreenInfo? GetPrimaryScreen()
    {
        if (_outputManager.GetPrimaryOutput() is WaylandOutputInfo primary)
            return ToScreenInfo(primary, isPrimary: true);

        IReadOnlyList<WaylandOutputInfo> outputs = _outputManager.GetOutputsSnapshot();
        if (outputs.Count == 0)
            return null;

        int primaryIndex = ResolvePrimaryIndex(outputs);
        return ToScreenInfo(outputs[primaryIndex], isPrimary: true);
    }

    /// <inheritdoc />
    public MacScreenInfo? GetScreenFromWindow(IntPtr nativeHandle)
    {
        IReadOnlyList<WaylandOutputInfo> outputs = _outputManager.GetOutputsSnapshot();
        if (outputs.Count == 0)
            return null;

        int primaryIndex = ResolvePrimaryIndex(outputs);

        if (nativeHandle != IntPtr.Zero)
        {
            bool hasAssociation;
            uint associatedGlobalName;
            lock (_windowOutputLock)
            {
                hasAssociation = _windowOutputMap.TryGetValue(nativeHandle, out associatedGlobalName);
            }

            if (hasAssociation)
            {
                for (int i = 0; i < outputs.Count; i++)
                {
                    if (outputs[i].GlobalName == associatedGlobalName)
                        return ToScreenInfo(outputs[i], isPrimary: i == primaryIndex);
                }
            }
        }

        return ToScreenInfo(outputs[primaryIndex], isPrimary: true);
    }

    /// <inheritdoc />
    public MacScreenInfo? GetScreenFromPoint(MacPoint screenPoint)
    {
        IReadOnlyList<WaylandOutputInfo> outputs = _outputManager.GetOutputsSnapshot();
        if (outputs.Count == 0)
            return null;

        int primaryIndex = ResolvePrimaryIndex(outputs);
        MacScreenInfo[] screens = BuildScreenArray(outputs, primaryIndex);

        if (float.IsNaN(screenPoint.X) || float.IsInfinity(screenPoint.X) ||
            float.IsNaN(screenPoint.Y) || float.IsInfinity(screenPoint.Y))
        {
            return screens[primaryIndex];
        }

        return FindScreenForPoint(screens, screenPoint, primaryIndex);
    }

    private int ResolvePrimaryIndex(IReadOnlyList<WaylandOutputInfo> outputs)
    {
        for (int i = 0; i < outputs.Count; i++)
        {
            if (outputs[i].IsPrimary)
                return i;
        }

        if (_outputManager.GetPrimaryOutput() is WaylandOutputInfo primaryOutput)
        {
            for (int i = 0; i < outputs.Count; i++)
            {
                if (outputs[i].GlobalName == primaryOutput.GlobalName)
                    return i;
            }
        }

        return 0;
    }

    private static MacScreenInfo[] BuildScreenArray(IReadOnlyList<WaylandOutputInfo> outputs, int primaryIndex)
    {
        var screens = new MacScreenInfo[outputs.Count];
        for (int i = 0; i < outputs.Count; i++)
        {
            screens[i] = ToScreenInfo(outputs[i], isPrimary: i == primaryIndex);
        }

        return screens;
    }

    private static MacScreenInfo ToScreenInfo(WaylandOutputInfo output, bool isPrimary)
    {
        string deviceName = ResolveDeviceName(output);

        double rawScale = output.EffectiveScale;
        float dpiScale = !double.IsNaN(rawScale) && !double.IsInfinity(rawScale) && rawScale > 0.0
            ? (float)rawScale
            : 1f;

        double rawRefreshHz = output.RefreshRateHz;
        int refreshHz = !double.IsNaN(rawRefreshHz) && !double.IsInfinity(rawRefreshHz) &&
                        rawRefreshHz > 0.5 && rawRefreshHz <= 10000.0
            ? (int)Math.Round(rawRefreshHz)
            : 60;

        // Match X11ScreenProvider & Win32ScreenProvider units: Bounds and WorkingArea are expressed
        // in physical virtual desktop pixels so MacScreenInfo.LogicalSize (Bounds / DpiScale) stays exact.
        // Wayland compositors do not expose panel/dock insets to regular xdg_toplevel clients, so
        // WorkingArea equals full monitor Bounds.
        MacRect bounds = ResolvePhysicalBounds(output, dpiScale);
        MacRect workArea = bounds;

        return new MacScreenInfo(
            deviceName,
            bounds,
            workArea,
            dpiScale,
            refreshHz,
            isPrimary);
    }

    private static MacRect ResolvePhysicalBounds(WaylandOutputInfo output, float dpiScale)
    {
        float x = output.X;
        float y = output.Y;
        float widthPx = output.PhysicalWidthPx;
        float heightPx = output.PhysicalHeightPx;

        if (widthPx <= 0f || heightPx <= 0f)
        {
            MacRect logical = output.LogicalBounds;
            if (!logical.IsEmpty)
            {
                if (x == 0f && y == 0f && (logical.X != 0f || logical.Y != 0f))
                {
                    x = logical.X;
                    y = logical.Y;
                }

                if (widthPx <= 0f)
                    widthPx = logical.Width * dpiScale;
                if (heightPx <= 0f)
                    heightPx = logical.Height * dpiScale;
            }
            else
            {
                if (widthPx <= 0f)
                    widthPx = FallbackWidthPx;
                if (heightPx <= 0f)
                    heightPx = FallbackHeightPx;
            }
        }

        return new MacRect(x, y, Math.Max(1f, widthPx), Math.Max(1f, heightPx));
    }

    private static string ResolveDeviceName(WaylandOutputInfo output)
    {
        string? name = output.Name;
        if (!string.IsNullOrWhiteSpace(name))
            return name!.Trim();

        string? description = output.Description;
        if (!string.IsNullOrWhiteSpace(description))
            return description!.Trim();

        return "WL-Output-" + output.GlobalName.ToString(CultureInfo.InvariantCulture);
    }

    private static MacScreenInfo FindScreenForPoint(MacScreenInfo[] screens, MacPoint point, int primaryIndex)
    {
        for (int i = 0; i < screens.Length; i++)
        {
            MacRect b = screens[i].Bounds;
            if (point.X >= b.Left && point.X < b.Right && point.Y >= b.Top && point.Y < b.Bottom)
                return screens[i];
        }

        int closestIndex = primaryIndex;
        double closestEdgeDistSq = double.MaxValue;
        double closestCenterDistSq = double.MaxValue;

        for (int i = 0; i < screens.Length; i++)
        {
            MacRect b = screens[i].Bounds;
            double clampedX = Math.Max(b.Left, Math.Min(point.X, b.Right));
            double clampedY = Math.Max(b.Top, Math.Min(point.Y, b.Bottom));
            double edgeDx = point.X - clampedX;
            double edgeDy = point.Y - clampedY;
            double edgeDistSq = (edgeDx * edgeDx) + (edgeDy * edgeDy);

            double centerDx = point.X - b.CenterX;
            double centerDy = point.Y - b.CenterY;
            double centerDistSq = (centerDx * centerDx) + (centerDy * centerDy);

            if (edgeDistSq < closestEdgeDistSq ||
                (Math.Abs(edgeDistSq - closestEdgeDistSq) <= 1e-6 && centerDistSq < closestCenterDistSq))
            {
                closestEdgeDistSq = edgeDistSq;
                closestCenterDistSq = centerDistSq;
                closestIndex = i;
            }
        }

        return screens[closestIndex];
    }
}
