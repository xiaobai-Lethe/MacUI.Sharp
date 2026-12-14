#if NET8_0_OR_GREATER
using System.Runtime.CompilerServices;
#endif
using System.Runtime.InteropServices;
using System.Text;
using MacUI.Sharp.Platform;

namespace MacUI.Sharp.Linux;

/// <summary>
/// Implements the Wayland <c>xdg-foreign-unstable-v2</c> (<c>zxdg_exporter_v2</c> / <c>zxdg_exported_v2</c>)
/// protocol to export a native <c>wl_surface</c> toplevel handle for XDG Desktop Portal modal parenting
/// (<c>wayland:&lt;handle&gt;</c>), together with a process-wide thread-safe surface-handle registry.
/// Compatible with .NET Framework 4.8 and .NET 8-11 (including NativeAOT).
/// </summary>
public sealed class WaylandForeignExporter : IDisposable
{
    /// <summary>Wayland global interface name for the unstable v2 foreign toplevel exporter.</summary>
    public const string GlobalInterfaceName = "zxdg_exporter_v2";

    private const string WaylandPortalPrefix = "wayland:";
    private const uint SupportedExporterVersion = 1u;
    private const uint OpcodeDestroy = 0u;
    private const uint OpcodeExporterExportToplevel = 1u;

    private static readonly object s_registryLock = new();
    private static readonly Dictionary<IntPtr, string> s_exportedHandles = new();

#if !NET8_0_OR_GREATER
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate void ExportedHandleDelegate(IntPtr data, IntPtr exported, IntPtr handlePtr);
#endif

    private IntPtr _display;
    private IntPtr _exporter;
    private IntPtr _exported;
    private IntPtr _exportedSurface;
    private volatile string? _exportedHandle;
    private bool _disposed;

#if NET8_0_OR_GREATER
    private GCHandle _selfHandle;
#else
    private GCHandle _callbackHandle;
    private IntPtr _exportedListenerTable;
#endif

    /// <summary>
    /// Registers an exported <c>zxdg_exported_v2</c> handle for the specified Wayland <c>wl_surface</c>
    /// pointer in the thread-safe static registry so XDG Desktop Portal dialogs can resolve a
    /// <c>wayland:&lt;handle&gt;</c> parent window identifier.
    /// </summary>
    public static void RegisterExportedHandle(IntPtr surfaceHandle, string exportedHandle)
    {
        if (surfaceHandle == IntPtr.Zero || string.IsNullOrWhiteSpace(exportedHandle))
            return;

        string sanitized = SanitizeHandle(exportedHandle);
        if (sanitized.Length == 0)
            return;

        lock (s_registryLock)
        {
            s_exportedHandles[surfaceHandle] = sanitized;
        }
    }

    /// <summary>
    /// Unregisters any previously exported handle associated with <paramref name="surfaceHandle"/>
    /// from the thread-safe static registry.
    /// </summary>
    public static void UnregisterExportedHandle(IntPtr surfaceHandle)
    {
        if (surfaceHandle == IntPtr.Zero)
            return;

        lock (s_registryLock)
        {
            s_exportedHandles.Remove(surfaceHandle);
        }
    }

    /// <summary>
    /// Resolves the raw <c>zxdg_exported_v2</c> handle string registered for <paramref name="surfaceHandle"/>,
    /// or <see langword="null"/> if no handle is currently registered.
    /// </summary>
    public static string? TryResolveExportedHandle(IntPtr surfaceHandle)
    {
        if (surfaceHandle == IntPtr.Zero)
            return null;

        lock (s_registryLock)
        {
            return s_exportedHandles.TryGetValue(surfaceHandle, out string? handle) &&
                   !string.IsNullOrWhiteSpace(handle)
                ? handle
                : null;
        }
    }

    /// <summary>
    /// Resolves the XDG Desktop Portal <c>parent_window</c> identifier (<c>wayland:&lt;handle&gt;</c>)
    /// for <paramref name="surfaceHandle"/>, or <see langword="null"/> if no exported handle is registered.
    /// </summary>
    public static string? TryResolvePortalParentWindow(IntPtr surfaceHandle)
    {
        string? rawHandle = TryResolveExportedHandle(surfaceHandle);
        return FormatPortalParentWindow(rawHandle);
    }

    /// <summary>
    /// Gets a value indicating whether the compositor's <c>zxdg_exporter_v2</c> global has been bound
    /// and this exporter has not been disposed.
    /// </summary>
    public bool IsBound => !_disposed && _exporter != IntPtr.Zero;

    /// <summary>
    /// Gets the raw foreign surface handle string emitted by <c>zxdg_exported_v2::handle</c>,
    /// or <see langword="null"/> if the toplevel has not been exported yet.
    /// </summary>
    public string? ExportedHandle
    {
        get => _exportedHandle;
        private set => _exportedHandle = value;
    }

    /// <summary>
    /// Gets the XDG Desktop Portal <c>parent_window</c> string (<c>wayland:&lt;handle&gt;</c>)
    /// formatted from <see cref="ExportedHandle"/>, or <see langword="null"/> when unavailable.
    /// </summary>
    public string? PortalParentWindow => FormatPortalParentWindow(_exportedHandle);

    /// <summary>
    /// Binds the compositor's <c>zxdg_exporter_v2</c> global (version 1) from <c>wl_registry</c>.
    /// Safe no-op on non-Linux hosts, when already bound, or if the registry handle is zero.
    /// </summary>
    public void BindExporter(IntPtr registry, uint globalName, uint version)
    {
        if (_disposed || !PlatformInfo.IsLinux || registry == IntPtr.Zero || _exporter != IntPtr.Zero)
            return;

        try
        {
            IntPtr exporterIface = WaylandNative.ProtocolInterfaces.ZxdgExporterV2;
            if (exporterIface == IntPtr.Zero)
                return;

            uint bindVersion = version == 0u
                ? SupportedExporterVersion
                : Math.Min(version, SupportedExporterVersion);

            _exporter = WaylandNative.RegistryBind(registry, globalName, exporterIface, bindVersion);
        }
        catch
        {
            _exporter = IntPtr.Zero;
        }
    }

    /// <summary>
    /// Exports <paramref name="wlSurface"/> via <c>zxdg_exporter_v2::export_toplevel</c> (opcode 1),
    /// attaches the <c>zxdg_exported_v2::handle</c> listener, executes up to <paramref name="maxRoundtrips"/>
    /// <c>wl_display_roundtrip</c> iterations until the handle event arrives, and registers
    /// <c>(wlSurface, ExportedHandle)</c> in the static surface-handle registry.
    /// Never throws if the exporter global is unavailable.
    /// </summary>
    public bool TryExportToplevel(IntPtr wlDisplay, IntPtr wlSurface, int maxRoundtrips = 2)
    {
        if (_disposed || !PlatformInfo.IsLinux || _exporter == IntPtr.Zero || wlDisplay == IntPtr.Zero || wlSurface == IntPtr.Zero)
            return false;

        string? existingHandle = _exportedHandle;
        if (_exported != IntPtr.Zero && _exportedSurface == wlSurface && !string.IsNullOrWhiteSpace(existingHandle))
        {
            RegisterExportedHandle(wlSurface, existingHandle!);
            return true;
        }

        try
        {
            if (_exported != IntPtr.Zero)
                DestroyExportedProxyOnly();

            IntPtr exportedIface = WaylandNative.ProtocolInterfaces.ZxdgExportedV2;
            if (exportedIface == IntPtr.Zero)
                return false;

            IntPtr exported;
            unsafe
            {
                WaylandNative.wl_argument* args = stackalloc WaylandNative.wl_argument[2];
                args[0].n = 0u;
                args[1].o = wlSurface;
                exported = WaylandNative.wl_proxy_marshal_array_constructor(
                    _exporter,
                    OpcodeExporterExportToplevel,
                    args,
                    exportedIface);
            }

            if (exported == IntPtr.Zero)
                return false;

            _display = wlDisplay;
            _exported = exported;
            _exportedSurface = wlSurface;
            ExportedHandle = null;

            if (!TryAttachExportedListener(exported))
            {
                DestroyExportedProxyOnly();
                return false;
            }

            int roundtripLimit = Math.Max(0, maxRoundtrips);
            if (roundtripLimit == 0)
            {
                try { WaylandNative.wl_display_flush(wlDisplay); } catch { }
            }
            else
            {
                for (int i = 0; i < roundtripLimit && string.IsNullOrWhiteSpace(_exportedHandle); i++)
                {
                    if (WaylandNative.wl_display_roundtrip(wlDisplay) < 0)
                        break;
                }
            }

            string? resolved = _exportedHandle;
            if (!string.IsNullOrWhiteSpace(resolved))
            {
                RegisterExportedHandle(wlSurface, resolved!);
                return true;
            }

            return false;
        }
        catch
        {
            return false;
        }
    }

    /// <inheritdoc />
    public void Dispose()
    {
        if (_disposed)
            return;

        _disposed = true;

        // 1. Unregister exported handle from the static registry and destroy zxdg_exported_v2 (opcode 0 + wl_proxy_destroy).
        DestroyExportedProxyOnly();

        // 2. Destroy zxdg_exporter_v2 (opcode 0 + wl_proxy_destroy).
        if (_exporter != IntPtr.Zero)
        {
            IntPtr exporter = _exporter;
            _exporter = IntPtr.Zero;
            if (PlatformInfo.IsLinux)
                DestroyProxyWithOpcode0(exporter);
        }

        // 3. Flush queued destroy requests to the compositor if a display connection was seen.
        if (_display != IntPtr.Zero)
        {
            IntPtr display = _display;
            _display = IntPtr.Zero;
            if (PlatformInfo.IsLinux)
            {
                try { WaylandNative.wl_display_flush(display); } catch { }
            }
        }

#if NET8_0_OR_GREATER
        // 4. Release self GCHandle strictly after all proxies referencing it have been destroyed.
        if (_selfHandle.IsAllocated)
        {
            _selfHandle.Free();
            _selfHandle = default;
        }
#endif
    }

    private bool TryAttachExportedListener(IntPtr exported)
    {
        if (exported == IntPtr.Zero)
            return false;

#if NET8_0_OR_GREATER
        if (!_selfHandle.IsAllocated)
            _selfHandle = GCHandle.Alloc(this, GCHandleType.Normal);

        return WaylandNative.wl_proxy_add_listener(
            exported,
            NativeListenerTable.Instance.ZxdgExportedV2,
            GCHandle.ToIntPtr(_selfHandle)) == 0;
#else
        var callback = new ExportedHandleDelegate(OnExportedHandleCallback);
        GCHandle callbackHandle = GCHandle.Alloc(callback, GCHandleType.Normal);
        IntPtr table = IntPtr.Zero;

        try
        {
            IntPtr fnPtr = Marshal.GetFunctionPointerForDelegate<ExportedHandleDelegate>(callback);
            table = Marshal.AllocHGlobal(IntPtr.Size);
            Marshal.WriteIntPtr(table, 0, fnPtr);

            if (WaylandNative.wl_proxy_add_listener(exported, table, IntPtr.Zero) != 0)
            {
                Marshal.FreeHGlobal(table);
                callbackHandle.Free();
                return false;
            }

            _callbackHandle = callbackHandle;
            _exportedListenerTable = table;
            return true;
        }
        catch
        {
            if (table != IntPtr.Zero)
                Marshal.FreeHGlobal(table);
            if (callbackHandle.IsAllocated)
                callbackHandle.Free();
            return false;
        }
#endif
    }

    private void DestroyExportedProxyOnly()
    {
        if (_exportedSurface != IntPtr.Zero)
        {
            UnregisterExportedHandle(_exportedSurface);
            _exportedSurface = IntPtr.Zero;
        }

        ExportedHandle = null;

        if (_exported != IntPtr.Zero)
        {
            IntPtr exported = _exported;
            _exported = IntPtr.Zero;
            if (PlatformInfo.IsLinux)
                DestroyProxyWithOpcode0(exported);
        }

#if !NET8_0_OR_GREATER
        if (_exportedListenerTable != IntPtr.Zero)
        {
            Marshal.FreeHGlobal(_exportedListenerTable);
            _exportedListenerTable = IntPtr.Zero;
        }

        if (_callbackHandle.IsAllocated)
        {
            _callbackHandle.Free();
            _callbackHandle = default;
        }
#endif
    }

    private static unsafe void DestroyProxyWithOpcode0(IntPtr proxy)
    {
        if (proxy == IntPtr.Zero)
            return;

        try
        {
            WaylandNative.wl_proxy_marshal_array(proxy, OpcodeDestroy, null);
        }
        catch
        {
        }

        try
        {
            WaylandNative.wl_proxy_destroy(proxy);
        }
        catch
        {
        }
    }

    private void OnExportedHandle(IntPtr exported, IntPtr handlePtr)
    {
        try
        {
            if (_disposed || exported == IntPtr.Zero || exported != _exported || handlePtr == IntPtr.Zero)
                return;

            string decoded = DecodeUtf8(handlePtr);
            string sanitized = SanitizeHandle(decoded);
            if (sanitized.Length == 0)
                return;

            ExportedHandle = sanitized;
            if (_exportedSurface != IntPtr.Zero)
                RegisterExportedHandle(_exportedSurface, sanitized);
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

    private static string SanitizeHandle(string? handle)
    {
        if (string.IsNullOrWhiteSpace(handle))
            return string.Empty;

        string trimmed = handle!.Trim();
        if (trimmed.Length == 0)
            return string.Empty;

        bool hasControl = false;
        for (int i = 0; i < trimmed.Length; i++)
        {
            char c = trimmed[i];
            if (c == '\0' || c == '\r' || c == '\n')
            {
                hasControl = true;
                break;
            }
        }

        if (!hasControl)
            return trimmed;

        var sb = new StringBuilder(trimmed.Length);
        for (int i = 0; i < trimmed.Length; i++)
        {
            char c = trimmed[i];
            if (c != '\0' && c != '\r' && c != '\n')
                sb.Append(c);
        }

        return sb.ToString().Trim();
    }

    private static string? FormatPortalParentWindow(string? exportedHandle)
    {
        if (string.IsNullOrWhiteSpace(exportedHandle))
            return null;

        string trimmed = exportedHandle!.Trim();
        if (trimmed.StartsWith(WaylandPortalPrefix, StringComparison.Ordinal))
            return trimmed.Length > WaylandPortalPrefix.Length ? trimmed : null;

        return WaylandPortalPrefix + trimmed;
    }

#if NET8_0_OR_GREATER
    [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvCdecl) })]
    private static void NativeOnExportedHandle(IntPtr data, IntPtr exported, IntPtr handlePtr)
    {
        try
        {
            if (data == IntPtr.Zero)
                return;

            GCHandle handle = GCHandle.FromIntPtr(data);
            if (handle.IsAllocated && handle.Target is WaylandForeignExporter self)
                self.OnExportedHandle(exported, handlePtr);
        }
        catch
        {
        }
    }

    private sealed class NativeListenerTable
    {
        private static readonly object s_lock = new();
        private static NativeListenerTable? s_instance;

        public readonly IntPtr ZxdgExportedV2;

        public static NativeListenerTable Instance
        {
            get
            {
                NativeListenerTable? current = s_instance;
                if (current != null)
                    return current;

                lock (s_lock)
                {
                    s_instance ??= new NativeListenerTable();
                    return s_instance;
                }
            }
        }

        private unsafe NativeListenerTable()
        {
            IntPtr fnPtr = (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, IntPtr, IntPtr, void>)&NativeOnExportedHandle;
            ZxdgExportedV2 = Marshal.AllocHGlobal(IntPtr.Size);
            Marshal.WriteIntPtr(ZxdgExportedV2, 0, fnPtr);
        }
    }
#else
    private void OnExportedHandleCallback(IntPtr data, IntPtr exported, IntPtr handlePtr)
    {
        OnExportedHandle(exported, handlePtr);
    }
#endif
}
