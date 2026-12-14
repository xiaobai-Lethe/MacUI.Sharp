using System.Globalization;
#if NET8_0_OR_GREATER
using System.Runtime.CompilerServices;
#endif
using System.Runtime.InteropServices;
using MacUI.Sharp.Platform;
using MacUI.Sharp.Primitives;

namespace MacUI.Sharp.Linux;

/// <summary>
/// Immutable snapshot of a Wayland <c>wl_output</c> (v1–v4) display monitor, including
/// physical pixel dimensions, integer/fractional scale factor, logical bounds, and refresh rate.
/// </summary>
public sealed class WaylandOutputInfo : IEquatable<WaylandOutputInfo>
{
    /// <summary>
    /// Initializes a new immutable <see cref="WaylandOutputInfo"/> instance.
    /// </summary>
    public WaylandOutputInfo(
        uint globalName = 0u,
        string name = "",
        string description = "",
        int x = 0,
        int y = 0,
        int physicalWidthPx = 0,
        int physicalHeightPx = 0,
        int integerScale = 1,
        float fractionalScale = 0f,
        float refreshRateHz = 60f,
        bool isPrimary = false)
    {
        GlobalName = globalName;
        Name = name ?? string.Empty;
        Description = description ?? string.Empty;
        X = x;
        Y = y;
        PhysicalWidthPx = Math.Max(0, physicalWidthPx);
        PhysicalHeightPx = Math.Max(0, physicalHeightPx);
        IntegerScale = Math.Max(1, integerScale);
        FractionalScale = !float.IsNaN(fractionalScale) && !float.IsInfinity(fractionalScale) && fractionalScale > 0f
            ? fractionalScale
            : 0f;
        RefreshRateHz = !float.IsNaN(refreshRateHz) && !float.IsInfinity(refreshRateHz) && refreshRateHz > 0f
            ? refreshRateHz
            : 60f;
        IsPrimary = isPrimary;
    }

    /// <summary>Wayland registry global numeric name for this <c>wl_output</c>.</summary>
    public uint GlobalName { get; }

    /// <summary>Connector/output name reported by <c>wl_output::name</c> (v4), or synthetic fallback.</summary>
    public string Name { get; }

    /// <summary>Human-readable monitor description reported by <c>wl_output::description</c> (v4) or geometry make/model.</summary>
    public string Description { get; }

    /// <summary>Output X origin in global compositor coordinate space.</summary>
    public int X { get; }

    /// <summary>Output Y origin in global compositor coordinate space.</summary>
    public int Y { get; }

    /// <summary>Current mode width in physical pixels (<c>wl_output::mode</c>).</summary>
    public int PhysicalWidthPx { get; }

    /// <summary>Current mode height in physical pixels (<c>wl_output::mode</c>).</summary>
    public int PhysicalHeightPx { get; }

    /// <summary>Integer HiDPI scale factor reported by <c>wl_output::scale</c> (at least 1).</summary>
    public int IntegerScale { get; }

    /// <summary>Optional fractional HiDPI scale factor (0 when not set).</summary>
    public float FractionalScale { get; }

    /// <summary>
    /// Effective HiDPI scale factor: returns <see cref="FractionalScale"/> when greater than <c>0.01f</c>,
    /// otherwise <c>Math.Max(1, IntegerScale)</c>.
    /// </summary>
    public float EffectiveScale => FractionalScale > 0.01f ? FractionalScale : Math.Max(1, IntegerScale);

    /// <summary>Current mode vertical refresh rate in Hz (converted from millihertz).</summary>
    public float RefreshRateHz { get; }

    /// <summary>Indicates whether this output is treated as the primary display.</summary>
    public bool IsPrimary { get; }

    /// <summary>Logical desktop bounds derived from physical mode dimensions and <see cref="EffectiveScale"/>.</summary>
    public MacRect LogicalBounds
    {
        get
        {
            float scale = EffectiveScale;
            return new MacRect(X, Y, PhysicalWidthPx / scale, PhysicalHeightPx / scale);
        }
    }

    /// <summary>
    /// Returns a copy of this output info with an updated <see cref="IsPrimary"/> flag.
    /// </summary>
    internal WaylandOutputInfo WithPrimary(bool isPrimary)
    {
        if (IsPrimary == isPrimary)
            return this;

        return new WaylandOutputInfo(
            GlobalName,
            Name,
            Description,
            X,
            Y,
            PhysicalWidthPx,
            PhysicalHeightPx,
            IntegerScale,
            FractionalScale,
            RefreshRateHz,
            isPrimary);
    }

    /// <inheritdoc />
    public bool Equals(WaylandOutputInfo? other)
    {
        if (ReferenceEquals(this, other))
            return true;
        if (other is null)
            return false;

        return GlobalName == other.GlobalName &&
               string.Equals(Name, other.Name, StringComparison.Ordinal) &&
               string.Equals(Description, other.Description, StringComparison.Ordinal) &&
               X == other.X &&
               Y == other.Y &&
               PhysicalWidthPx == other.PhysicalWidthPx &&
               PhysicalHeightPx == other.PhysicalHeightPx &&
               IntegerScale == other.IntegerScale &&
               FractionalScale.Equals(other.FractionalScale) &&
               RefreshRateHz.Equals(other.RefreshRateHz) &&
               IsPrimary == other.IsPrimary;
    }

    /// <inheritdoc />
    public override bool Equals(object? obj) => Equals(obj as WaylandOutputInfo);

    /// <inheritdoc />
    public override int GetHashCode()
    {
        unchecked
        {
            int hash = 17;
            hash = (hash * 31) + GlobalName.GetHashCode();
            hash = (hash * 31) + StringComparer.Ordinal.GetHashCode(Name);
            hash = (hash * 31) + StringComparer.Ordinal.GetHashCode(Description);
            hash = (hash * 31) + X;
            hash = (hash * 31) + Y;
            hash = (hash * 31) + PhysicalWidthPx;
            hash = (hash * 31) + PhysicalHeightPx;
            hash = (hash * 31) + IntegerScale;
            hash = (hash * 31) + FractionalScale.GetHashCode();
            hash = (hash * 31) + RefreshRateHz.GetHashCode();
            hash = (hash * 31) + (IsPrimary ? 1 : 0);
            return hash;
        }
    }

    /// <inheritdoc />
    public override string ToString()
    {
        return string.Format(
            CultureInfo.InvariantCulture,
            "WaylandOutputInfo(Global={0}, Name='{1}', {2}x{3}@{4:0.##}Hz, Scale={5:0.###}, Pos=({6},{7}), Primary={8})",
            GlobalName,
            Name,
            PhysicalWidthPx,
            PhysicalHeightPx,
            RefreshRateHz,
            EffectiveScale,
            X,
            Y,
            IsPrimary);
    }
}

/// <summary>
/// Manages native Linux Wayland <c>wl_output</c> (v1–v4) monitor globals,
/// <c>wp_fractional_scale_manager_v1</c> / <c>wp_fractional_scale_v1</c> fractional DPI scaling,
/// and <c>wp_viewporter</c> / <c>wp_viewport</c> logical surface destination viewports,
/// plus headless simulated output registration for cross-platform testing.
/// </summary>
public sealed class WaylandOutputManager : IDisposable
{
    private const uint WlOutputModeCurrent = 1u;
    private const uint MaxWlOutputVersion = 4u;
    private const uint MaxFractionalScaleManagerVersion = 1u;
    private const uint MaxViewporterVersion = 1u;

    private static readonly WaylandOutputManager s_shared = new();

    /// <summary>
    /// Gets the process-wide thread-safe <see cref="WaylandOutputManager"/> instance.
    /// </summary>
    public static WaylandOutputManager Shared => s_shared;

#if !NET8_0_OR_GREATER
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate void OutputGeometryDelegate(
        IntPtr data,
        IntPtr wlOutput,
        int x,
        int y,
        int physicalWidthMm,
        int physicalHeightMm,
        int subpixel,
        IntPtr makePtr,
        IntPtr modelPtr,
        int transform);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate void OutputModeDelegate(
        IntPtr data,
        IntPtr wlOutput,
        uint flags,
        int width,
        int height,
        int refreshMilliHz);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate void OutputDoneDelegate(IntPtr data, IntPtr wlOutput);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate void OutputScaleDelegate(IntPtr data, IntPtr wlOutput, int factor);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate void OutputNameDelegate(IntPtr data, IntPtr wlOutput, IntPtr namePtr);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate void OutputDescriptionDelegate(IntPtr data, IntPtr wlOutput, IntPtr descriptionPtr);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate void FractionalPreferredScaleDelegate(IntPtr data, IntPtr fractionalScale, uint scale120);
#endif

    private sealed class LiveOutputState
    {
        public LiveOutputState(
            WaylandOutputManager owner,
            uint globalName,
            IntPtr registry,
            IntPtr proxy,
            uint boundVersion)
        {
            Owner = owner;
            GlobalName = globalName;
            Registry = registry;
            Proxy = proxy;
            BoundVersion = boundVersion;
        }

        public WaylandOutputManager Owner { get; }
        public uint GlobalName { get; }
        public IntPtr Registry { get; }
        public IntPtr Proxy;
        public uint BoundVersion { get; }
        public volatile bool Destroyed;

        public int PendingX;
        public int PendingY;
        public int PendingPhysicalWidthPx;
        public int PendingPhysicalHeightPx;
        public int PendingIntegerScale = 1;
        public float PendingRefreshRateHz = 60f;
        public string PendingName = string.Empty;
        public string PendingDescription = string.Empty;
        public string PendingMake = string.Empty;
        public string PendingModel = string.Empty;

#if NET8_0_OR_GREATER
        public GCHandle StateHandle;
#else
        public IntPtr ListenerTable;
        public OutputGeometryDelegate? GeometryDelegate;
        public OutputModeDelegate? ModeDelegate;
        public OutputDoneDelegate? DoneDelegate;
        public OutputScaleDelegate? ScaleDelegate;
        public OutputNameDelegate? NameDelegate;
        public OutputDescriptionDelegate? DescriptionDelegate;
#endif
    }

    private sealed class FractionalScaleBinding
    {
        public FractionalScaleBinding(IntPtr proxy, Action<float> callback)
        {
            Proxy = proxy;
            Callback = callback;
        }

        public IntPtr Proxy;
        public Action<float>? Callback;
        public volatile bool Destroyed;

#if NET8_0_OR_GREATER
        public GCHandle BindingHandle;
#else
        public IntPtr ListenerTable;
        public FractionalPreferredScaleDelegate? PreferredScaleDelegate;
#endif
    }

    private readonly object _sync = new();
    private readonly Dictionary<uint, LiveOutputState> _liveOutputs = new();
    private readonly Dictionary<uint, WaylandOutputInfo> _outputs = new();
    private readonly Dictionary<IntPtr, FractionalScaleBinding> _fractionalScales = new();
    private readonly HashSet<IntPtr> _activeViewports = new();

    private IntPtr _fractionalScaleManager;
    private IntPtr _fractionalScaleManagerRegistry;
    private uint _fractionalScaleManagerGlobalName;

    private IntPtr _viewporter;
    private IntPtr _viewporterRegistry;
    private uint _viewporterGlobalName;

    private bool _disposed;

    /// <summary>
    /// Raised whenever the committed set of Wayland outputs changes (on <c>wl_output::done</c>,
    /// global removal, simulated registration, or output clearing).
    /// </summary>
    public event Action? OutputsChanged;

    /// <summary>
    /// Gets a value indicating whether <c>wp_fractional_scale_manager_v1</c> is currently bound.
    /// </summary>
    public bool HasFractionalScaleManager
    {
        get
        {
            lock (_sync)
                return !_disposed && _fractionalScaleManager != IntPtr.Zero;
        }
    }

    /// <summary>
    /// Gets a value indicating whether <c>wp_viewporter</c> is currently bound.
    /// </summary>
    public bool HasViewporter
    {
        get
        {
            lock (_sync)
                return !_disposed && _viewporter != IntPtr.Zero;
        }
    }

    // -------------------------------------------------------------------------
    // Live Wayland Protocol Global Binding
    // -------------------------------------------------------------------------

    /// <summary>
    /// Binds a <c>wl_output</c> global (up to version 4) on the specified <c>wl_registry</c> and
    /// attaches a listener for <c>geometry</c>, <c>mode</c>, <c>done</c>, <c>scale</c>, <c>name</c>,
    /// and <c>description</c> events.
    /// </summary>
    public void BindOutputGlobal(IntPtr registry, uint globalName, uint version)
    {
        if (!PlatformInfo.IsLinux || registry == IntPtr.Zero)
            return;

        lock (_sync)
        {
            if (_disposed)
                return;

            if (_liveOutputs.TryGetValue(globalName, out LiveOutputState? existing) &&
                existing.Registry == registry &&
                existing.Proxy != IntPtr.Zero)
            {
                return;
            }
        }

        IntPtr outputInterface = WaylandNative.ProtocolInterfaces.WlOutput;
        if (outputInterface == IntPtr.Zero)
            return;

        uint bindVersion = version == 0u ? 1u : Math.Min(version, MaxWlOutputVersion);
        IntPtr proxy;
        try
        {
            proxy = WaylandNative.RegistryBind(registry, globalName, outputInterface, bindVersion);
        }
        catch
        {
            return;
        }

        if (proxy == IntPtr.Zero)
            return;

        var state = new LiveOutputState(this, globalName, registry, proxy, bindVersion);
        try
        {
            if (AttachOutputListener(state) < 0)
            {
                DestroyOutputState(state);
                return;
            }
        }
        catch
        {
            DestroyOutputState(state);
            return;
        }

        LiveOutputState? staleToDestroy = null;
        lock (_sync)
        {
            if (_disposed)
            {
                state.Destroyed = true;
                staleToDestroy = state;
            }
            else
            {
                if (_liveOutputs.TryGetValue(globalName, out LiveOutputState? replaced))
                {
                    replaced.Destroyed = true;
                    staleToDestroy = replaced;
                }

                _liveOutputs[globalName] = state;
            }
        }

        if (staleToDestroy != null)
            DestroyOutputState(staleToDestroy);
    }

    /// <summary>
    /// Removes an output by its registry <paramref name="globalName"/>, destroying the owned
    /// <c>wl_output</c> proxy if present and raising <see cref="OutputsChanged"/> if committed state changed.
    /// </summary>
    public void RemoveOutputGlobal(uint globalName)
    {
        LiveOutputState? liveState = null;
        bool removedCommitted;

        lock (_sync)
        {
            if (_liveOutputs.TryGetValue(globalName, out liveState))
            {
                _liveOutputs.Remove(globalName);
                liveState.Destroyed = true;
            }

            bool wasPrimary = _outputs.TryGetValue(globalName, out WaylandOutputInfo? previous) && previous.IsPrimary;
            removedCommitted = _outputs.Remove(globalName);

            if (removedCommitted && wasPrimary)
                EnsureLivePrimaryLocked();
        }

        if (liveState != null)
            DestroyOutputState(liveState);

        if (removedCommitted)
            RaiseOutputsChanged();
    }

    /// <summary>
    /// Binds the <c>wp_fractional_scale_manager_v1</c> global (version 1) on the specified <c>wl_registry</c>.
    /// </summary>
    public void BindFractionalScaleManager(IntPtr registry, uint globalName, uint version)
    {
        if (!PlatformInfo.IsLinux || registry == IntPtr.Zero)
            return;

        lock (_sync)
        {
            if (_disposed)
                return;

            if (_fractionalScaleManager != IntPtr.Zero &&
                _fractionalScaleManagerRegistry == registry &&
                _fractionalScaleManagerGlobalName == globalName)
            {
                return;
            }
        }

        IntPtr iface = WaylandNative.ProtocolInterfaces.WpFractionalScaleManagerV1;
        if (iface == IntPtr.Zero)
            return;

        uint bindVersion = version == 0u ? 1u : Math.Min(version, MaxFractionalScaleManagerVersion);
        IntPtr proxy;
        try
        {
            proxy = WaylandNative.RegistryBind(registry, globalName, iface, bindVersion);
        }
        catch
        {
            return;
        }

        if (proxy == IntPtr.Zero)
            return;

        IntPtr oldProxy;
        lock (_sync)
        {
            if (_disposed)
            {
                oldProxy = proxy;
            }
            else
            {
                oldProxy = _fractionalScaleManager;
                _fractionalScaleManager = proxy;
                _fractionalScaleManagerRegistry = registry;
                _fractionalScaleManagerGlobalName = globalName;
            }
        }

        if (oldProxy != IntPtr.Zero)
            DestroyProxyWithOpcode0(oldProxy);
    }

    /// <summary>
    /// Binds the <c>wp_viewporter</c> global (version 1) on the specified <c>wl_registry</c>.
    /// </summary>
    public void BindViewporter(IntPtr registry, uint globalName, uint version)
    {
        if (!PlatformInfo.IsLinux || registry == IntPtr.Zero)
            return;

        lock (_sync)
        {
            if (_disposed)
                return;

            if (_viewporter != IntPtr.Zero &&
                _viewporterRegistry == registry &&
                _viewporterGlobalName == globalName)
            {
                return;
            }
        }

        IntPtr iface = WaylandNative.ProtocolInterfaces.WpViewporter;
        if (iface == IntPtr.Zero)
            return;

        uint bindVersion = version == 0u ? 1u : Math.Min(version, MaxViewporterVersion);
        IntPtr proxy;
        try
        {
            proxy = WaylandNative.RegistryBind(registry, globalName, iface, bindVersion);
        }
        catch
        {
            return;
        }

        if (proxy == IntPtr.Zero)
            return;

        IntPtr oldProxy;
        lock (_sync)
        {
            if (_disposed)
            {
                oldProxy = proxy;
            }
            else
            {
                oldProxy = _viewporter;
                _viewporter = proxy;
                _viewporterRegistry = registry;
                _viewporterGlobalName = globalName;
            }
        }

        if (oldProxy != IntPtr.Zero)
            DestroyProxyWithOpcode0(oldProxy);
    }

    // -------------------------------------------------------------------------
    // Per-Surface Fractional Scale & Viewporter Helpers
    // -------------------------------------------------------------------------

    /// <summary>
    /// Creates a <c>wp_fractional_scale_v1</c> object for <paramref name="wlSurface"/> via
    /// <c>wp_fractional_scale_manager_v1::get_fractional_scale</c> (opcode 1) and attaches a
    /// <c>preferred_scale</c> listener converting <c>scale120</c> through
    /// <see cref="WaylandProtocolExtensions.FractionalScaleToFloat(uint)"/>.
    /// Destroy the returned handle deterministically via <see cref="DestroyFractionalScale(IntPtr)"/>.
    /// </summary>
    public IntPtr CreateFractionalScaleForSurface(IntPtr wlSurface, Action<float> onPreferredScaleChanged)
    {
        if (!PlatformInfo.IsLinux || wlSurface == IntPtr.Zero || onPreferredScaleChanged == null)
            return IntPtr.Zero;

        IntPtr manager;
        lock (_sync)
        {
            if (_disposed || _fractionalScaleManager == IntPtr.Zero)
                return IntPtr.Zero;

            manager = _fractionalScaleManager;
        }

        IntPtr scaleIface = WaylandNative.ProtocolInterfaces.WpFractionalScaleV1;
        if (scaleIface == IntPtr.Zero)
            return IntPtr.Zero;

        IntPtr proxy;
        try
        {
            unsafe
            {
                WaylandNative.wl_argument* args = stackalloc WaylandNative.wl_argument[2];
                args[0].n = 0u;
                args[1].o = wlSurface;
                proxy = WaylandNative.wl_proxy_marshal_array_constructor(manager, 1u, args, scaleIface);
            }
        }
        catch
        {
            return IntPtr.Zero;
        }

        if (proxy == IntPtr.Zero)
            return IntPtr.Zero;

        var binding = new FractionalScaleBinding(proxy, onPreferredScaleChanged);
        try
        {
            if (AttachFractionalScaleListener(binding) < 0)
            {
                DestroyFractionalScaleBinding(binding);
                return IntPtr.Zero;
            }
        }
        catch
        {
            DestroyFractionalScaleBinding(binding);
            return IntPtr.Zero;
        }

        bool disposedDuringCreate;
        lock (_sync)
        {
            disposedDuringCreate = _disposed;
            if (!disposedDuringCreate)
                _fractionalScales[proxy] = binding;
            else
                binding.Destroyed = true;
        }

        if (disposedDuringCreate)
        {
            DestroyFractionalScaleBinding(binding);
            return IntPtr.Zero;
        }

        return proxy;
    }

    /// <summary>
    /// Deterministically destroys a <c>wp_fractional_scale_v1</c> handle previously returned by
    /// <see cref="CreateFractionalScaleForSurface(IntPtr, Action{float})"/>, sending <c>destroy</c>
    /// (opcode 0), calling <c>wl_proxy_destroy</c>, and releasing its native listener state.
    /// </summary>
    public void DestroyFractionalScale(IntPtr fractionalScale)
    {
        if (fractionalScale == IntPtr.Zero)
            return;

        FractionalScaleBinding? binding;
        lock (_sync)
        {
            if (_fractionalScales.TryGetValue(fractionalScale, out binding))
            {
                _fractionalScales.Remove(fractionalScale);
                binding.Destroyed = true;
            }
        }

        if (binding != null)
            DestroyFractionalScaleBinding(binding);
    }

    /// <summary>
    /// Creates a <c>wp_viewport</c> object for <paramref name="wlSurface"/> via
    /// <c>wp_viewporter::get_viewport</c> (opcode 1).
    /// Destroy the returned handle deterministically via <see cref="DestroyViewport(IntPtr)"/>.
    /// </summary>
    public IntPtr CreateViewportForSurface(IntPtr wlSurface)
    {
        if (!PlatformInfo.IsLinux || wlSurface == IntPtr.Zero)
            return IntPtr.Zero;

        IntPtr viewporter;
        lock (_sync)
        {
            if (_disposed || _viewporter == IntPtr.Zero)
                return IntPtr.Zero;

            viewporter = _viewporter;
        }

        IntPtr viewportIface = WaylandNative.ProtocolInterfaces.WpViewport;
        if (viewportIface == IntPtr.Zero)
            return IntPtr.Zero;

        IntPtr viewport;
        try
        {
            unsafe
            {
                WaylandNative.wl_argument* args = stackalloc WaylandNative.wl_argument[2];
                args[0].n = 0u;
                args[1].o = wlSurface;
                viewport = WaylandNative.wl_proxy_marshal_array_constructor(viewporter, 1u, args, viewportIface);
            }
        }
        catch
        {
            return IntPtr.Zero;
        }

        if (viewport == IntPtr.Zero)
            return IntPtr.Zero;

        bool disposedDuringCreate;
        lock (_sync)
        {
            disposedDuringCreate = _disposed;
            if (!disposedDuringCreate)
                _activeViewports.Add(viewport);
        }

        if (disposedDuringCreate)
        {
            DestroyProxyWithOpcode0(viewport);
            return IntPtr.Zero;
        }

        return viewport;
    }

    /// <summary>
    /// Sets the logical surface destination dimensions via <c>wp_viewport::set_destination</c> (opcode 2).
    /// Positive dimensions or <c>(-1, -1)</c> (unset per protocol specification) are forwarded.
    /// </summary>
    public void SetViewportDestination(IntPtr viewport, int logicalWidth, int logicalHeight)
    {
        if (!PlatformInfo.IsLinux || viewport == IntPtr.Zero)
            return;

        bool isUnset = logicalWidth == -1 && logicalHeight == -1;
        if (!isUnset && (logicalWidth <= 0 || logicalHeight <= 0))
            return;

        try
        {
            unsafe
            {
                WaylandNative.wl_argument* args = stackalloc WaylandNative.wl_argument[2];
                args[0].i = logicalWidth;
                args[1].i = logicalHeight;
                WaylandNative.wl_proxy_marshal_array(viewport, 2u, args);
            }
        }
        catch
        {
        }
    }

    /// <summary>
    /// Destroys a <c>wp_viewport</c> proxy via <c>wp_viewport::destroy</c> (opcode 0) and
    /// <c>wl_proxy_destroy</c>.
    /// </summary>
    public void DestroyViewport(IntPtr viewport)
    {
        if (viewport == IntPtr.Zero)
            return;

        bool tracked;
        lock (_sync)
            tracked = _activeViewports.Remove(viewport);

        if (tracked && PlatformInfo.IsLinux)
            DestroyProxyWithOpcode0(viewport);
    }

    // -------------------------------------------------------------------------
    // Headless / Test Output Registration
    // -------------------------------------------------------------------------

    /// <summary>
    /// Registers or replaces a simulated <see cref="WaylandOutputInfo"/> for headless Linux
    /// and cross-platform unit testing without a live Wayland compositor, then raises
    /// <see cref="OutputsChanged"/>.
    /// </summary>
    public void RegisterSimulatedOutput(WaylandOutputInfo output)
    {
        if (output == null)
            throw new ArgumentNullException(nameof(output));

        lock (_sync)
        {
            if (_disposed)
                return;

            _outputs[output.GlobalName] = output;
        }

        RaiseOutputsChanged();
    }

    /// <summary>
    /// Clears all tracked outputs (destroying any owned live <c>wl_output</c> proxies) and
    /// raises <see cref="OutputsChanged"/> if any outputs were removed.
    /// </summary>
    public void ClearOutputs()
    {
        List<LiveOutputState>? liveToDestroy = null;
        bool hadAny;

        lock (_sync)
        {
            hadAny = _outputs.Count > 0 || _liveOutputs.Count > 0;
            if (_liveOutputs.Count > 0)
            {
                liveToDestroy = new List<LiveOutputState>(_liveOutputs.Count);
                foreach (LiveOutputState state in _liveOutputs.Values)
                {
                    state.Destroyed = true;
                    liveToDestroy.Add(state);
                }

                _liveOutputs.Clear();
            }

            _outputs.Clear();
        }

        if (liveToDestroy != null)
        {
            for (int i = 0; i < liveToDestroy.Count; i++)
                DestroyOutputState(liveToDestroy[i]);
        }

        if (hadAny)
            RaiseOutputsChanged();
    }

    // -------------------------------------------------------------------------
    // Thread-Safe Output Queries
    // -------------------------------------------------------------------------

    /// <summary>
    /// Returns an immutable, deterministically ordered snapshot of all committed outputs.
    /// </summary>
    public IReadOnlyList<WaylandOutputInfo> GetOutputsSnapshot()
    {
        lock (_sync)
        {
            if (_outputs.Count == 0)
                return Array.Empty<WaylandOutputInfo>();

            var snapshot = new WaylandOutputInfo[_outputs.Count];
            int index = 0;
            foreach (WaylandOutputInfo output in _outputs.Values)
                snapshot[index++] = output;

            Array.Sort(snapshot, static (a, b) => a.GlobalName.CompareTo(b.GlobalName));
            return snapshot;
        }
    }

    /// <summary>
    /// Returns the primary <see cref="WaylandOutputInfo"/>, falling back to the lowest-numbered
    /// output when none is flagged primary, or <see langword="null"/> when no outputs exist.
    /// </summary>
    public WaylandOutputInfo? GetPrimaryOutput()
    {
        lock (_sync)
        {
            if (_outputs.Count == 0)
                return null;

            WaylandOutputInfo? primary = null;
            WaylandOutputInfo? fallback = null;

            foreach (WaylandOutputInfo output in _outputs.Values)
            {
                if (fallback == null || output.GlobalName < fallback.GlobalName)
                    fallback = output;

                if (output.IsPrimary && (primary == null || output.GlobalName < primary.GlobalName))
                    primary = output;
            }

            return primary ?? fallback;
        }
    }

    /// <summary>
    /// Returns the highest vertical refresh rate in Hz across all committed outputs,
    /// defaulting to <c>60f</c> when no outputs are registered.
    /// </summary>
    public float GetHighestRefreshRateHz()
    {
        lock (_sync)
        {
            if (_outputs.Count == 0)
                return 60f;

            float highest = 0f;
            foreach (WaylandOutputInfo output in _outputs.Values)
            {
                float hz = output.RefreshRateHz;
                if (!float.IsNaN(hz) && !float.IsInfinity(hz) && hz > highest)
                    highest = hz;
            }

            return highest > 0f ? highest : 60f;
        }
    }

    /// <summary>
    /// Returns the maximum <see cref="WaylandOutputInfo.EffectiveScale"/> across all committed
    /// outputs, defaulting to <c>1f</c> when no outputs are registered.
    /// </summary>
    public float GetMaxEffectiveScale()
    {
        lock (_sync)
        {
            if (_outputs.Count == 0)
                return 1f;

            float maxScale = 0f;
            foreach (WaylandOutputInfo output in _outputs.Values)
            {
                float scale = output.EffectiveScale;
                if (!float.IsNaN(scale) && !float.IsInfinity(scale) && scale > maxScale)
                    maxScale = scale;
            }

            return maxScale > 0.01f ? maxScale : 1f;
        }
    }

    // -------------------------------------------------------------------------
    // Disposal
    // -------------------------------------------------------------------------

    /// <inheritdoc />
    public void Dispose()
    {
        List<FractionalScaleBinding>? fractionalScalesToDestroy = null;
        List<IntPtr>? viewportsToDestroy = null;
        List<LiveOutputState>? outputsToDestroy = null;
        IntPtr fractionalScaleManager;
        IntPtr viewporter;

        lock (_sync)
        {
            if (_disposed)
                return;

            _disposed = true;

            if (_fractionalScales.Count > 0)
            {
                fractionalScalesToDestroy = new List<FractionalScaleBinding>(_fractionalScales.Count);
                foreach (FractionalScaleBinding binding in _fractionalScales.Values)
                {
                    binding.Destroyed = true;
                    fractionalScalesToDestroy.Add(binding);
                }

                _fractionalScales.Clear();
            }

            if (_activeViewports.Count > 0)
            {
                viewportsToDestroy = new List<IntPtr>(_activeViewports);
                _activeViewports.Clear();
            }

            if (_liveOutputs.Count > 0)
            {
                outputsToDestroy = new List<LiveOutputState>(_liveOutputs.Count);
                foreach (LiveOutputState state in _liveOutputs.Values)
                {
                    state.Destroyed = true;
                    outputsToDestroy.Add(state);
                }

                _liveOutputs.Clear();
            }

            _outputs.Clear();

            fractionalScaleManager = _fractionalScaleManager;
            _fractionalScaleManager = IntPtr.Zero;
            _fractionalScaleManagerRegistry = IntPtr.Zero;
            _fractionalScaleManagerGlobalName = 0u;

            viewporter = _viewporter;
            _viewporter = IntPtr.Zero;
            _viewporterRegistry = IntPtr.Zero;
            _viewporterGlobalName = 0u;
        }

        // Destroy per-surface extension proxies before their parent managers and globals.
        if (fractionalScalesToDestroy != null)
        {
            for (int i = 0; i < fractionalScalesToDestroy.Count; i++)
                DestroyFractionalScaleBinding(fractionalScalesToDestroy[i]);
        }

        if (viewportsToDestroy != null && PlatformInfo.IsLinux)
        {
            for (int i = 0; i < viewportsToDestroy.Count; i++)
                DestroyProxyWithOpcode0(viewportsToDestroy[i]);
        }

        if (outputsToDestroy != null)
        {
            for (int i = 0; i < outputsToDestroy.Count; i++)
                DestroyOutputState(outputsToDestroy[i]);
        }

        if (fractionalScaleManager != IntPtr.Zero && PlatformInfo.IsLinux)
            DestroyProxyWithOpcode0(fractionalScaleManager);

        if (viewporter != IntPtr.Zero && PlatformInfo.IsLinux)
            DestroyProxyWithOpcode0(viewporter);
    }

    // -------------------------------------------------------------------------
    // wl_output Event Handlers
    // -------------------------------------------------------------------------

    private void OnOutputGeometry(
        LiveOutputState state,
        int x,
        int y,
        IntPtr makePtr,
        IntPtr modelPtr)
    {
        string make = DecodeUtf8(makePtr);
        string model = DecodeUtf8(modelPtr);

        lock (_sync)
        {
            if (_disposed || state.Destroyed)
                return;

            state.PendingX = x;
            state.PendingY = y;
            state.PendingMake = make;
            state.PendingModel = model;
        }
    }

    private void OnOutputMode(
        LiveOutputState state,
        uint flags,
        int width,
        int height,
        int refreshMilliHz)
    {
        if ((flags & WlOutputModeCurrent) == 0u)
            return;

        bool committedV1 = false;
        lock (_sync)
        {
            if (_disposed || state.Destroyed)
                return;

            state.PendingPhysicalWidthPx = Math.Max(0, width);
            state.PendingPhysicalHeightPx = Math.Max(0, height);
            state.PendingRefreshRateHz = refreshMilliHz > 0 ? refreshMilliHz / 1000f : 60f;

            // wl_output v1 does not emit the done event; commit immediately on current mode.
            if (state.BoundVersion < 2u)
            {
                CommitOutputLocked(state);
                committedV1 = true;
            }
        }

        if (committedV1)
            RaiseOutputsChanged();
    }

    private void OnOutputScale(LiveOutputState state, int factor)
    {
        lock (_sync)
        {
            if (_disposed || state.Destroyed)
                return;

            state.PendingIntegerScale = Math.Max(1, factor);
        }
    }

    private void OnOutputName(LiveOutputState state, IntPtr namePtr)
    {
        string name = DecodeUtf8(namePtr);
        lock (_sync)
        {
            if (_disposed || state.Destroyed)
                return;

            state.PendingName = name;
        }
    }

    private void OnOutputDescription(LiveOutputState state, IntPtr descriptionPtr)
    {
        string description = DecodeUtf8(descriptionPtr);
        lock (_sync)
        {
            if (_disposed || state.Destroyed)
                return;

            state.PendingDescription = description;
        }
    }

    private void OnOutputDone(LiveOutputState state)
    {
        lock (_sync)
        {
            if (_disposed || state.Destroyed)
                return;

            CommitOutputLocked(state);
        }

        RaiseOutputsChanged();
    }

    private void CommitOutputLocked(LiveOutputState state)
    {
        string name = !string.IsNullOrEmpty(state.PendingName)
            ? state.PendingName
            : string.Format(CultureInfo.InvariantCulture, "wl_output-{0}", state.GlobalName);

        string description = !string.IsNullOrEmpty(state.PendingDescription)
            ? state.PendingDescription
            : CombineMakeModel(state.PendingMake, state.PendingModel);

        bool isPrimary = ResolveLivePrimaryLocked(state.GlobalName, state.PendingX, state.PendingY);

        _outputs[state.GlobalName] = new WaylandOutputInfo(
            globalName: state.GlobalName,
            name: name,
            description: description,
            x: state.PendingX,
            y: state.PendingY,
            physicalWidthPx: state.PendingPhysicalWidthPx,
            physicalHeightPx: state.PendingPhysicalHeightPx,
            integerScale: state.PendingIntegerScale,
            fractionalScale: 0f,
            refreshRateHz: state.PendingRefreshRateHz,
            isPrimary: isPrimary);
    }

    private bool ResolveLivePrimaryLocked(uint globalName, int x, int y)
    {
        if (_outputs.TryGetValue(globalName, out WaylandOutputInfo? existing) && existing.IsPrimary)
            return true;

        WaylandOutputInfo? currentPrimary = null;
        foreach (WaylandOutputInfo output in _outputs.Values)
        {
            if (output.IsPrimary)
            {
                currentPrimary = output;
                break;
            }
        }

        if (currentPrimary == null)
            return true;

        // If a live output at desktop origin (0, 0) arrives while another live output not at (0, 0)
        // was temporarily marked primary, promote the origin output without altering simulated outputs.
        if (x == 0 &&
            y == 0 &&
            (currentPrimary.X != 0 || currentPrimary.Y != 0) &&
            _liveOutputs.ContainsKey(currentPrimary.GlobalName))
        {
            _outputs[currentPrimary.GlobalName] = currentPrimary.WithPrimary(false);
            return true;
        }

        return false;
    }

    private void EnsureLivePrimaryLocked()
    {
        if (_outputs.Count == 0)
            return;

        foreach (WaylandOutputInfo output in _outputs.Values)
        {
            if (output.IsPrimary)
                return;
        }

        WaylandOutputInfo? originCandidate = null;
        WaylandOutputInfo? lowestCandidate = null;
        foreach (WaylandOutputInfo output in _outputs.Values)
        {
            if (!_liveOutputs.ContainsKey(output.GlobalName))
                continue;

            if (lowestCandidate == null || output.GlobalName < lowestCandidate.GlobalName)
                lowestCandidate = output;

            if (output.X == 0 && output.Y == 0 &&
                (originCandidate == null || output.GlobalName < originCandidate.GlobalName))
            {
                originCandidate = output;
            }
        }

        WaylandOutputInfo? promoted = originCandidate ?? lowestCandidate;
        if (promoted != null)
            _outputs[promoted.GlobalName] = promoted.WithPrimary(true);
    }

    private static string CombineMakeModel(string make, string model)
    {
        bool hasMake = !string.IsNullOrWhiteSpace(make);
        bool hasModel = !string.IsNullOrWhiteSpace(model);

        if (hasMake && hasModel)
            return string.Concat(make.Trim(), " ", model.Trim());
        if (hasMake)
            return make.Trim();
        if (hasModel)
            return model.Trim();
        return string.Empty;
    }

    private void RaiseOutputsChanged()
    {
        OutputsChanged?.Invoke();
    }

    private static void DispatchPreferredScale(FractionalScaleBinding binding, uint scale120)
    {
        if (binding.Destroyed)
            return;

        Action<float>? callback = binding.Callback;
        if (callback == null)
            return;

        float scale = WaylandProtocolExtensions.FractionalScaleToFloat(scale120);
        callback(scale);
    }

    private static void DestroyOutputState(LiveOutputState state)
    {
        state.Destroyed = true;

        IntPtr proxy = state.Proxy;
        state.Proxy = IntPtr.Zero;
        if (proxy != IntPtr.Zero && PlatformInfo.IsLinux)
        {
            try
            {
                unsafe
                {
                    // wl_output::release (opcode 0) was introduced in version 3.
                    if (state.BoundVersion >= 3u)
                        WaylandNative.wl_proxy_marshal_array(proxy, 0u, null);
                }

                WaylandNative.wl_proxy_destroy(proxy);
            }
            catch
            {
            }
        }

        // Release GCHandle / listener tables ONLY after wl_proxy_destroy guarantees no further callbacks.
#if NET8_0_OR_GREATER
        if (state.StateHandle.IsAllocated)
        {
            state.StateHandle.Free();
            state.StateHandle = default;
        }
#else
        if (state.ListenerTable != IntPtr.Zero)
        {
            Marshal.FreeHGlobal(state.ListenerTable);
            state.ListenerTable = IntPtr.Zero;
        }

        state.GeometryDelegate = null;
        state.ModeDelegate = null;
        state.DoneDelegate = null;
        state.ScaleDelegate = null;
        state.NameDelegate = null;
        state.DescriptionDelegate = null;
#endif
    }

    private static void DestroyFractionalScaleBinding(FractionalScaleBinding binding)
    {
        binding.Destroyed = true;
        binding.Callback = null;

        IntPtr proxy = binding.Proxy;
        binding.Proxy = IntPtr.Zero;
        if (proxy != IntPtr.Zero && PlatformInfo.IsLinux)
            DestroyProxyWithOpcode0(proxy);

        // Release GCHandle / listener tables ONLY after wl_proxy_destroy guarantees no further callbacks.
#if NET8_0_OR_GREATER
        if (binding.BindingHandle.IsAllocated)
        {
            binding.BindingHandle.Free();
            binding.BindingHandle = default;
        }
#else
        if (binding.ListenerTable != IntPtr.Zero)
        {
            Marshal.FreeHGlobal(binding.ListenerTable);
            binding.ListenerTable = IntPtr.Zero;
        }

        binding.PreferredScaleDelegate = null;
#endif
    }

    private static void DestroyProxyWithOpcode0(IntPtr proxy)
    {
        if (proxy == IntPtr.Zero)
            return;

        try
        {
            unsafe
            {
                WaylandNative.wl_proxy_marshal_array(proxy, 0u, null);
            }

            WaylandNative.wl_proxy_destroy(proxy);
        }
        catch
        {
        }
    }

    private static string DecodeUtf8(IntPtr ptr)
    {
        if (ptr == IntPtr.Zero)
            return string.Empty;

#if NET8_0_OR_GREATER
        return Marshal.PtrToStringUTF8(ptr) ?? string.Empty;
#else
        return WaylandNative.PtrToStringUtf8(ptr);
#endif
    }

    // -------------------------------------------------------------------------
    // Native Listener Wiring (.NET 8+ UnmanagedCallersOnly / .NET 4.8 Pinned Delegates)
    // -------------------------------------------------------------------------

#if NET8_0_OR_GREATER
    private static int AttachOutputListener(LiveOutputState state)
    {
        state.StateHandle = GCHandle.Alloc(state, GCHandleType.Normal);
        return WaylandNative.wl_proxy_add_listener(
            state.Proxy,
            NativeListenerTables.Instance.Output,
            GCHandle.ToIntPtr(state.StateHandle));
    }

    private static int AttachFractionalScaleListener(FractionalScaleBinding binding)
    {
        binding.BindingHandle = GCHandle.Alloc(binding, GCHandleType.Normal);
        return WaylandNative.wl_proxy_add_listener(
            binding.Proxy,
            NativeListenerTables.Instance.FractionalScale,
            GCHandle.ToIntPtr(binding.BindingHandle));
    }

    private static LiveOutputState? TryGetOutputStateFromData(IntPtr data)
    {
        if (data == IntPtr.Zero)
            return null;

        GCHandle handle = GCHandle.FromIntPtr(data);
        return handle.IsAllocated ? handle.Target as LiveOutputState : null;
    }

    [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvCdecl) })]
    private static void NativeOnOutputGeometry(
        IntPtr data,
        IntPtr wlOutput,
        int x,
        int y,
        int physicalWidthMm,
        int physicalHeightMm,
        int subpixel,
        IntPtr makePtr,
        IntPtr modelPtr,
        int transform)
    {
        try
        {
            LiveOutputState? state = TryGetOutputStateFromData(data);
            state?.Owner.OnOutputGeometry(state, x, y, makePtr, modelPtr);
        }
        catch
        {
        }
    }

    [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvCdecl) })]
    private static void NativeOnOutputMode(
        IntPtr data,
        IntPtr wlOutput,
        uint flags,
        int width,
        int height,
        int refreshMilliHz)
    {
        try
        {
            LiveOutputState? state = TryGetOutputStateFromData(data);
            state?.Owner.OnOutputMode(state, flags, width, height, refreshMilliHz);
        }
        catch
        {
        }
    }

    [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvCdecl) })]
    private static void NativeOnOutputDone(IntPtr data, IntPtr wlOutput)
    {
        try
        {
            LiveOutputState? state = TryGetOutputStateFromData(data);
            state?.Owner.OnOutputDone(state);
        }
        catch
        {
        }
    }

    [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvCdecl) })]
    private static void NativeOnOutputScale(IntPtr data, IntPtr wlOutput, int factor)
    {
        try
        {
            LiveOutputState? state = TryGetOutputStateFromData(data);
            state?.Owner.OnOutputScale(state, factor);
        }
        catch
        {
        }
    }

    [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvCdecl) })]
    private static void NativeOnOutputName(IntPtr data, IntPtr wlOutput, IntPtr namePtr)
    {
        try
        {
            LiveOutputState? state = TryGetOutputStateFromData(data);
            state?.Owner.OnOutputName(state, namePtr);
        }
        catch
        {
        }
    }

    [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvCdecl) })]
    private static void NativeOnOutputDescription(IntPtr data, IntPtr wlOutput, IntPtr descriptionPtr)
    {
        try
        {
            LiveOutputState? state = TryGetOutputStateFromData(data);
            state?.Owner.OnOutputDescription(state, descriptionPtr);
        }
        catch
        {
        }
    }

    [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvCdecl) })]
    private static void NativeOnPreferredScale(IntPtr data, IntPtr fractionalScale, uint scale120)
    {
        try
        {
            if (data == IntPtr.Zero)
                return;

            GCHandle handle = GCHandle.FromIntPtr(data);
            if (!handle.IsAllocated || handle.Target is not FractionalScaleBinding binding)
                return;

            DispatchPreferredScale(binding, scale120);
        }
        catch
        {
        }
    }

    private sealed class NativeListenerTables
    {
        private static readonly object s_lock = new();
        private static NativeListenerTables? s_instance;

        public readonly IntPtr Output;
        public readonly IntPtr FractionalScale;

        public static NativeListenerTables Instance
        {
            get
            {
                NativeListenerTables? current = s_instance;
                if (current != null)
                    return current;

                lock (s_lock)
                {
                    s_instance ??= new NativeListenerTables();
                    return s_instance;
                }
            }
        }

        private unsafe NativeListenerTables()
        {
            Output = AllocTable(
                (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, IntPtr, int, int, int, int, int, IntPtr, IntPtr, int, void>)&NativeOnOutputGeometry,
                (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, IntPtr, uint, int, int, int, void>)&NativeOnOutputMode,
                (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, IntPtr, void>)&NativeOnOutputDone,
                (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, IntPtr, int, void>)&NativeOnOutputScale,
                (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, IntPtr, IntPtr, void>)&NativeOnOutputName,
                (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, IntPtr, IntPtr, void>)&NativeOnOutputDescription);

            FractionalScale = AllocTable(
                (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, IntPtr, uint, void>)&NativeOnPreferredScale);
        }

        private static IntPtr AllocTable(params IntPtr[] entries)
        {
            IntPtr table = Marshal.AllocHGlobal(IntPtr.Size * entries.Length);
            for (int i = 0; i < entries.Length; i++)
                Marshal.WriteIntPtr(table, i * IntPtr.Size, entries[i]);
            return table;
        }
    }
#else
    private static int AttachOutputListener(LiveOutputState state)
    {
        OutputGeometryDelegate onGeometry = (_, _, x, y, _, _, _, makePtr, modelPtr, _) =>
        {
            try { state.Owner.OnOutputGeometry(state, x, y, makePtr, modelPtr); } catch { }
        };
        OutputModeDelegate onMode = (_, _, flags, width, height, refreshMilliHz) =>
        {
            try { state.Owner.OnOutputMode(state, flags, width, height, refreshMilliHz); } catch { }
        };
        OutputDoneDelegate onDone = (_, _) =>
        {
            try { state.Owner.OnOutputDone(state); } catch { }
        };
        OutputScaleDelegate onScale = (_, _, factor) =>
        {
            try { state.Owner.OnOutputScale(state, factor); } catch { }
        };
        OutputNameDelegate onName = (_, _, namePtr) =>
        {
            try { state.Owner.OnOutputName(state, namePtr); } catch { }
        };
        OutputDescriptionDelegate onDescription = (_, _, descriptionPtr) =>
        {
            try { state.Owner.OnOutputDescription(state, descriptionPtr); } catch { }
        };

        state.GeometryDelegate = onGeometry;
        state.ModeDelegate = onMode;
        state.DoneDelegate = onDone;
        state.ScaleDelegate = onScale;
        state.NameDelegate = onName;
        state.DescriptionDelegate = onDescription;

        IntPtr table = Marshal.AllocHGlobal(IntPtr.Size * 6);
        Marshal.WriteIntPtr(table, 0 * IntPtr.Size, Marshal.GetFunctionPointerForDelegate<OutputGeometryDelegate>(onGeometry));
        Marshal.WriteIntPtr(table, 1 * IntPtr.Size, Marshal.GetFunctionPointerForDelegate<OutputModeDelegate>(onMode));
        Marshal.WriteIntPtr(table, 2 * IntPtr.Size, Marshal.GetFunctionPointerForDelegate<OutputDoneDelegate>(onDone));
        Marshal.WriteIntPtr(table, 3 * IntPtr.Size, Marshal.GetFunctionPointerForDelegate<OutputScaleDelegate>(onScale));
        Marshal.WriteIntPtr(table, 4 * IntPtr.Size, Marshal.GetFunctionPointerForDelegate<OutputNameDelegate>(onName));
        Marshal.WriteIntPtr(table, 5 * IntPtr.Size, Marshal.GetFunctionPointerForDelegate<OutputDescriptionDelegate>(onDescription));
        state.ListenerTable = table;

        return WaylandNative.wl_proxy_add_listener(state.Proxy, table, IntPtr.Zero);
    }

    private static int AttachFractionalScaleListener(FractionalScaleBinding binding)
    {
        FractionalPreferredScaleDelegate onPreferredScale = (_, _, scale120) =>
        {
            try { DispatchPreferredScale(binding, scale120); } catch { }
        };

        binding.PreferredScaleDelegate = onPreferredScale;
        IntPtr table = Marshal.AllocHGlobal(IntPtr.Size);
        Marshal.WriteIntPtr(table, 0, Marshal.GetFunctionPointerForDelegate<FractionalPreferredScaleDelegate>(onPreferredScale));
        binding.ListenerTable = table;

        return WaylandNative.wl_proxy_add_listener(binding.Proxy, table, IntPtr.Zero);
    }
#endif
}
