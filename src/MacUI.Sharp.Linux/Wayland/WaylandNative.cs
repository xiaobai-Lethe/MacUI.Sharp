using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Compatibility;
using MacUI.Sharp.Platform;

namespace MacUI.Sharp.Linux;

/// <summary>
/// Dynamic P/Invoke bindings, C-ABI Wayland wire protocol descriptors (<c>wl_registry</c>, <c>wl_compositor</c>,
/// <c>wl_surface</c>, <c>wl_shm</c>, <c>wl_shm_pool</c>, <c>wl_buffer</c>, <c>xdg_wm_base</c>, <c>xdg_surface</c>,
/// <c>xdg_toplevel</c>, <c>wl_seat</c>, <c>wl_pointer</c>, <c>wl_keyboard</c>), shared-memory helpers,
/// and Linux evdev keycode translation for native Linux Wayland (<c>libwayland-client.so.0</c> and <c>libwayland-egl.so.1</c>).
/// Compatible with .NET Framework 4.8 and .NET 8-11 (including NativeAOT).
/// </summary>
public static class WaylandNative
{
    public const string LibWaylandClient = "libwayland-client.so.0";
    public const string LibWaylandEgl = "libwayland-egl.so.1";
    public const string LibXkbCommon = "libxkbcommon.so.0";

    /// <summary>32-bit premultiplied ARGB8888 shared-memory pixel format (<c>WL_SHM_FORMAT_ARGB8888</c>).</summary>
    public const uint WL_SHM_FORMAT_ARGB8888 = 0u;

    /// <summary>32-bit opaque XRGB8888 shared-memory pixel format (<c>WL_SHM_FORMAT_XRGB8888</c>).</summary>
    public const uint WL_SHM_FORMAT_XRGB8888 = 1u;

    /// <summary><c>EGL_PLATFORM_WAYLAND_KHR</c> platform enum value.</summary>
    public const int EGL_PLATFORM_WAYLAND_KHR = 0x31D8;

    // wl_seat capability flags
    public const uint WL_SEAT_CAPABILITY_POINTER = 1u;
    public const uint WL_SEAT_CAPABILITY_KEYBOARD = 2u;
    public const uint WL_SEAT_CAPABILITY_TOUCH = 4u;

    // wl_pointer button & axis constants
    public const uint WL_POINTER_BUTTON_STATE_RELEASED = 0u;
    public const uint WL_POINTER_BUTTON_STATE_PRESSED = 1u;
    public const uint WL_POINTER_AXIS_VERTICAL_SCROLL = 0u;
    public const uint WL_POINTER_AXIS_HORIZONTAL_SCROLL = 1u;
    public const uint BTN_LEFT = 0x110u;
    public const uint BTN_RIGHT = 0x111u;
    public const uint BTN_MIDDLE = 0x112u;

    // wl_keyboard constants
    public const uint WL_KEYBOARD_KEYMAP_FORMAT_NO_KEYMAP = 0u;
    public const uint WL_KEYBOARD_KEYMAP_FORMAT_XKB_V1 = 1u;
    public const uint WL_KEYBOARD_KEY_STATE_RELEASED = 0u;
    public const uint WL_KEYBOARD_KEY_STATE_PRESSED = 1u;

    // xdg_toplevel state enum values
    public const uint XDG_TOPLEVEL_STATE_MAXIMIZED = 1u;
    public const uint XDG_TOPLEVEL_STATE_FULLSCREEN = 2u;
    public const uint XDG_TOPLEVEL_STATE_RESIZING = 3u;
    public const uint XDG_TOPLEVEL_STATE_ACTIVATED = 4u;

    // xdg_toplevel resize edges
    public const uint XDG_TOPLEVEL_RESIZE_EDGE_NONE = 0u;
    public const uint XDG_TOPLEVEL_RESIZE_EDGE_TOP = 1u;
    public const uint XDG_TOPLEVEL_RESIZE_EDGE_BOTTOM = 2u;
    public const uint XDG_TOPLEVEL_RESIZE_EDGE_LEFT = 4u;
    public const uint XDG_TOPLEVEL_RESIZE_EDGE_TOP_LEFT = 5u;
    public const uint XDG_TOPLEVEL_RESIZE_EDGE_BOTTOM_LEFT = 6u;
    public const uint XDG_TOPLEVEL_RESIZE_EDGE_RIGHT = 8u;
    public const uint XDG_TOPLEVEL_RESIZE_EDGE_TOP_RIGHT = 9u;
    public const uint XDG_TOPLEVEL_RESIZE_EDGE_BOTTOM_RIGHT = 10u;

    /// <summary>
    /// Indicates whether native Wayland interactive compositor surface presentation
    /// (<c>wl_compositor</c> / <c>wl_surface</c> / <c>xdg_wm_base</c> / <c>wl_shm</c> / <c>wl_seat</c>)
    /// is bound in this build.
    /// </summary>
    public static bool SupportsInteractiveSurfaceProtocol => true;

    private const string LibC = "libc";
    private const string LibRt = "librt.so.1";
    private const short POLLHUP = 0x0010;
    private const short POLLERR = 0x0008;
    private const uint MFD_CLOEXEC = 0x0001u;
    private const int O_RDWR = 2;
    private const int O_CREAT = 0x40;
    private const int O_EXCL = 0x80;
    private const uint SHM_MODE_0600 = 0x180u;
    private const int PROT_READ = 1;
    private const int PROT_WRITE = 2;
    private const int MAP_SHARED = 1;
    private const int MAP_PRIVATE = 2;
    private const int EINTR = 4;
    private static readonly IntPtr MapFailed = new(-1);

    private static volatile bool s_pollUnavailable;
    private static volatile bool s_ftruncate64Unavailable;
    private static volatile bool s_mmap64Unavailable;
    private static long s_shmCounter;
    private static readonly object s_interfacesLock = new();
    private static WaylandProtocolInterfaces? s_interfaces;

    [StructLayout(LayoutKind.Sequential)]
    public struct wl_message
    {
        public IntPtr name;
        public IntPtr signature;
        public IntPtr types;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct wl_interface
    {
        public IntPtr name;
        public int version;
        public int method_count;
        public IntPtr methods;
        public int event_count;
        public IntPtr events;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct wl_array
    {
        public UIntPtr size;
        public UIntPtr alloc;
        public IntPtr data;
    }

    [StructLayout(LayoutKind.Explicit)]
    public struct wl_argument
    {
        [FieldOffset(0)] public int i;
        [FieldOffset(0)] public uint u;
        [FieldOffset(0)] public int f;
        [FieldOffset(0)] public IntPtr s;
        [FieldOffset(0)] public IntPtr o;
        [FieldOffset(0)] public uint n;
        [FieldOffset(0)] public IntPtr a;
        [FieldOffset(0)] public int h;
    }

    [DllImport(LibC, EntryPoint = "poll", SetLastError = true)]
    private static unsafe extern int PollNative(X11Native.PollFd* fds, UIntPtr nfds, int timeout);

    [DllImport(LibC, CharSet = CharSet.Ansi, EntryPoint = "memfd_create", SetLastError = true)]
    private static extern int MemfdCreateNative(string name, uint flags);

    [DllImport(LibC, CharSet = CharSet.Ansi, EntryPoint = "shm_open", SetLastError = true)]
    private static extern int LibcShmOpenNative(string name, int oflag, uint mode);

    [DllImport(LibC, CharSet = CharSet.Ansi, EntryPoint = "shm_unlink", SetLastError = true)]
    private static extern int LibcShmUnlinkNative(string name);

    [DllImport(LibRt, CharSet = CharSet.Ansi, EntryPoint = "shm_open", SetLastError = true)]
    private static extern int LibrtShmOpenNative(string name, int oflag, uint mode);

    [DllImport(LibRt, CharSet = CharSet.Ansi, EntryPoint = "shm_unlink", SetLastError = true)]
    private static extern int LibrtShmUnlinkNative(string name);

    [DllImport(LibC, EntryPoint = "ftruncate", SetLastError = true)]
    private static extern int FtruncateNative(int fd, IntPtr length);

    [DllImport(LibC, EntryPoint = "ftruncate64", SetLastError = true)]
    private static extern int Ftruncate64Native(int fd, long length);

    [DllImport(LibC, EntryPoint = "mmap", SetLastError = true)]
    private static extern IntPtr MmapNative(IntPtr addr, UIntPtr length, int prot, int flags, int fd, IntPtr offset);

    [DllImport(LibC, EntryPoint = "mmap64", SetLastError = true)]
    private static extern IntPtr Mmap64Native(IntPtr addr, UIntPtr length, int prot, int flags, int fd, long offset);

    [DllImport(LibC, EntryPoint = "munmap", SetLastError = true)]
    private static extern int MunmapNative(IntPtr addr, UIntPtr length);

    [DllImport(LibC, EntryPoint = "close", SetLastError = true)]
    private static extern int CloseNative(int fd);

    // libwayland-client.so.0
    [DllImport(LibWaylandClient, CharSet = CharSet.Ansi, EntryPoint = "wl_display_connect")]
    public static extern IntPtr wl_display_connect(string? name);

    [DllImport(LibWaylandClient, EntryPoint = "wl_display_disconnect")]
    public static extern void wl_display_disconnect(IntPtr display);

    [DllImport(LibWaylandClient, EntryPoint = "wl_display_dispatch")]
    public static extern int wl_display_dispatch(IntPtr display);

    [DllImport(LibWaylandClient, EntryPoint = "wl_display_dispatch_pending")]
    public static extern int wl_display_dispatch_pending(IntPtr display);

    [DllImport(LibWaylandClient, EntryPoint = "wl_display_flush")]
    public static extern int wl_display_flush(IntPtr display);

    [DllImport(LibWaylandClient, EntryPoint = "wl_display_get_fd")]
    public static extern int wl_display_get_fd(IntPtr display);

    [DllImport(LibWaylandClient, EntryPoint = "wl_display_roundtrip")]
    public static extern int wl_display_roundtrip(IntPtr display);

    [DllImport(LibWaylandClient, EntryPoint = "wl_display_prepare_read")]
    public static extern int wl_display_prepare_read(IntPtr display);

    [DllImport(LibWaylandClient, EntryPoint = "wl_display_read_events")]
    public static extern int wl_display_read_events(IntPtr display);

    [DllImport(LibWaylandClient, EntryPoint = "wl_display_cancel_read")]
    public static extern void wl_display_cancel_read(IntPtr display);

    [DllImport(LibWaylandClient, EntryPoint = "wl_display_get_error")]
    public static extern int wl_display_get_error(IntPtr display);

    [DllImport(LibWaylandClient, EntryPoint = "wl_proxy_destroy")]
    public static extern void wl_proxy_destroy(IntPtr proxy);

    [DllImport(LibWaylandClient, EntryPoint = "wl_proxy_get_id")]
    public static extern uint wl_proxy_get_id(IntPtr proxy);

    [DllImport(LibWaylandClient, EntryPoint = "wl_proxy_get_version")]
    public static extern uint wl_proxy_get_version(IntPtr proxy);

    [DllImport(LibWaylandClient, EntryPoint = "wl_proxy_add_listener")]
    public static extern int wl_proxy_add_listener(IntPtr proxy, IntPtr implementation, IntPtr data);

    [DllImport(LibWaylandClient, EntryPoint = "wl_proxy_marshal_array")]
    public static unsafe extern void wl_proxy_marshal_array(IntPtr proxy, uint opcode, wl_argument* args);

    [DllImport(LibWaylandClient, EntryPoint = "wl_proxy_marshal_array_constructor")]
    public static unsafe extern IntPtr wl_proxy_marshal_array_constructor(
        IntPtr proxy,
        uint opcode,
        wl_argument* args,
        IntPtr iface);

    [DllImport(LibWaylandClient, EntryPoint = "wl_proxy_marshal_array_constructor_versioned")]
    public static unsafe extern IntPtr wl_proxy_marshal_array_constructor_versioned(
        IntPtr proxy,
        uint opcode,
        wl_argument* args,
        IntPtr iface,
        uint version);

    // Variadic C-ABI overloads (exposed for direct protocol interop)
    [DllImport(LibWaylandClient, EntryPoint = "wl_proxy_marshal", CallingConvention = CallingConvention.Cdecl)]
    public static extern void wl_proxy_marshal(IntPtr proxy, uint opcode);

    [DllImport(LibWaylandClient, EntryPoint = "wl_proxy_marshal", CallingConvention = CallingConvention.Cdecl)]
    public static extern void wl_proxy_marshal(IntPtr proxy, uint opcode, uint arg0);

    [DllImport(LibWaylandClient, EntryPoint = "wl_proxy_marshal", CallingConvention = CallingConvention.Cdecl)]
    public static extern void wl_proxy_marshal(IntPtr proxy, uint opcode, IntPtr arg0);

    [DllImport(LibWaylandClient, EntryPoint = "wl_proxy_marshal", CallingConvention = CallingConvention.Cdecl)]
    public static extern void wl_proxy_marshal(IntPtr proxy, uint opcode, IntPtr arg0, int arg1, int arg2);

    [DllImport(LibWaylandClient, EntryPoint = "wl_proxy_marshal", CallingConvention = CallingConvention.Cdecl)]
    public static extern void wl_proxy_marshal(IntPtr proxy, uint opcode, int arg0, int arg1, int arg2, int arg3);

    [DllImport(LibWaylandClient, EntryPoint = "wl_proxy_marshal_constructor", CallingConvention = CallingConvention.Cdecl)]
    public static extern IntPtr wl_proxy_marshal_constructor(IntPtr proxy, uint opcode, IntPtr iface, IntPtr arg0);

    [DllImport(LibWaylandClient, EntryPoint = "wl_proxy_marshal_constructor", CallingConvention = CallingConvention.Cdecl)]
    public static extern IntPtr wl_proxy_marshal_constructor(IntPtr proxy, uint opcode, IntPtr iface, IntPtr arg0, IntPtr arg1);

    [DllImport(LibWaylandClient, EntryPoint = "wl_proxy_marshal_constructor_versioned", CallingConvention = CallingConvention.Cdecl)]
    public static extern IntPtr wl_proxy_marshal_constructor_versioned(
        IntPtr proxy,
        uint opcode,
        IntPtr iface,
        uint version,
        uint name,
        IntPtr interfaceName,
        uint bindVersion,
        IntPtr newIdPlaceholder);

    // libwayland-egl.so.1
    [DllImport(LibWaylandEgl, EntryPoint = "wl_egl_window_create")]
    public static extern IntPtr wl_egl_window_create(IntPtr surface, int width, int height);

    [DllImport(LibWaylandEgl, EntryPoint = "wl_egl_window_destroy")]
    public static extern void wl_egl_window_destroy(IntPtr eglWindow);

    [DllImport(LibWaylandEgl, EntryPoint = "wl_egl_window_resize")]
    public static extern void wl_egl_window_resize(IntPtr eglWindow, int width, int height, int dx, int dy);

    /// <summary>
    /// Gets the lazily-initialized unmanaged <c>wl_interface</c> descriptor table for core Wayland and
    /// <c>xdg-shell</c> protocols.
    /// </summary>
    internal static WaylandProtocolInterfaces ProtocolInterfaces
    {
        get
        {
            WaylandProtocolInterfaces? current = s_interfaces;
            if (current != null)
                return current;

            lock (s_interfacesLock)
            {
                s_interfaces ??= WaylandProtocolInterfaces.Create();
                return s_interfaces;
            }
        }
    }

    /// <summary>
    /// Checks whether a native Linux Wayland compositor session is active (<c>WAYLAND_DISPLAY</c> set)
    /// and <c>libwayland-client.so.0</c> is dynamically loadable with <c>wl_display_connect</c>.
    /// Never throws on non-Linux or headless systems.
    /// </summary>
    public static bool IsWaylandSessionAvailable()
    {
        if (!PlatformInfo.IsLinux)
            return false;

        string? waylandDisplay = Environment.GetEnvironmentVariable("WAYLAND_DISPLAY");
        if (string.IsNullOrWhiteSpace(waylandDisplay))
            return false;

        return CanLoadLibrarySymbol(LibWaylandClient, "wl_display_connect");
    }

    /// <summary>
    /// Checks whether interactive native Wayland windowing is available on the current host:
    /// Linux OS, <c>WAYLAND_DISPLAY</c> set, and <c>libwayland-client.so.0</c> exporting the
    /// proxy marshaling and listener registration entry points.
    /// </summary>
    public static bool IsInteractiveWaylandAvailable()
    {
        if (!SupportsInteractiveSurfaceProtocol || !IsWaylandSessionAvailable())
            return false;

        return CanLoadLibrarySymbols(
            LibWaylandClient,
            "wl_display_connect",
            "wl_proxy_add_listener",
            "wl_proxy_marshal_array",
            "wl_proxy_marshal_array_constructor",
            "wl_proxy_marshal_array_constructor_versioned");
    }

    /// <summary>
    /// Checks whether Wayland EGL integration (<c>libwayland-egl.so.1</c> + <c>libEGL.so.1</c>) is loadable
    /// in the active Wayland session.
    /// </summary>
    public static bool IsWaylandEglAvailable()
    {
        if (!IsWaylandSessionAvailable())
            return false;

        return CanLoadLibrarySymbol(LibWaylandEgl, "wl_egl_window_create") &&
               CanLoadLibrarySymbol(X11Native.LibEgl, "eglGetDisplay");
    }

    /// <summary>
    /// Probes connecting to the active Wayland compositor via <c>wl_display_connect</c> and <c>wl_display_roundtrip</c>,
    /// returning diagnostic details and disconnecting cleanly.
    /// </summary>
    public static (bool Connected, string Diagnostics) ProbeDisplayConnection()
    {
        if (!PlatformInfo.IsLinux)
            return (false, "Wayland is only supported on Linux.");

        string? waylandDisplay = Environment.GetEnvironmentVariable("WAYLAND_DISPLAY");
        if (string.IsNullOrWhiteSpace(waylandDisplay))
            return (false, "WAYLAND_DISPLAY environment variable is not set.");

        if (!CanLoadLibrarySymbol(LibWaylandClient, "wl_display_connect"))
            return (false, $"{LibWaylandClient} could not be loaded.");

        IntPtr display = IntPtr.Zero;
        try
        {
            display = wl_display_connect(null);
            if (display == IntPtr.Zero)
                return (false, $"wl_display_connect failed for WAYLAND_DISPLAY='{waylandDisplay}'.");

            int roundtrip = wl_display_roundtrip(display);
            if (roundtrip < 0)
                return (false, $"wl_display_roundtrip failed (err={wl_display_get_error(display)}).");

            return (true, $"Connected to Wayland compositor '{waylandDisplay}' (fd={wl_display_get_fd(display)}).");
        }
        catch (Exception ex)
        {
            return (false, $"Wayland display probe failed: {ex.Message}");
        }
        finally
        {
            if (display != IntPtr.Zero)
            {
                try { wl_display_disconnect(display); } catch { }
            }
        }
    }

    /// <summary>
    /// Waits up to <paramref name="timeoutMs"/> milliseconds for the Wayland display socket to become readable
    /// using <c>wl_display_get_fd</c> and POSIX <c>poll(2)</c>.
    /// </summary>
    public static bool TryWaitForDisplayEvent(IntPtr display, int timeoutMs)
    {
        return TryWaitForDisplayEvent(display, wakeReadFd: -1, timeoutMs, out _);
    }

    /// <summary>
    /// Waits up to <paramref name="timeoutMs"/> milliseconds in a single POSIX <c>poll(2)</c> call
    /// for either the Wayland display socket (<paramref name="display"/>) or a non-blocking wakeup pipe
    /// read descriptor (<paramref name="wakeReadFd"/>) to become readable.
    /// Returns <see langword="true"/> when <c>poll(2)</c> executed (including on timeout) or when Wayland
    /// already had pending events ready to dispatch, so callers must not perform a second fallback sleep.
    /// </summary>
    public static bool TryWaitForDisplayEvent(IntPtr display, int wakeReadFd, int timeoutMs, out bool wakeSignaled)
    {
        wakeSignaled = false;
        if (s_pollUnavailable || !PlatformInfo.IsLinux || timeoutMs <= 0)
            return false;

        int displayFd = -1;
        bool preparedRead = false;

        try
        {
            if (display != IntPtr.Zero)
            {
                displayFd = wl_display_get_fd(display);
                if (displayFd >= 0)
                {
                    try { wl_display_flush(display); } catch { }

                    try
                    {
                        if (wl_display_prepare_read(display) == 0)
                        {
                            preparedRead = true;
                        }
                        else
                        {
                            // Wayland already has queued events ready for wl_display_dispatch_pending;
                            // return immediately without sleeping.
                            return true;
                        }
                    }
                    catch (EntryPointNotFoundException)
                    {
                        // Older libwayland without wl_display_prepare_read; fall through to raw fd poll.
                    }
                }
            }

            if (displayFd < 0 && wakeReadFd < 0)
                return false;

            unsafe
            {
                X11Native.PollFd* fds = stackalloc X11Native.PollFd[2];
                int count = 0;
                int displayIdx = -1;
                int wakeIdx = -1;

                if (displayFd >= 0)
                {
                    displayIdx = count;
                    fds[count].fd = displayFd;
                    fds[count].events = X11Native.POLLIN;
                    fds[count].revents = 0;
                    count++;
                }

                if (wakeReadFd >= 0)
                {
                    wakeIdx = count;
                    fds[count].fd = wakeReadFd;
                    fds[count].events = X11Native.POLLIN;
                    fds[count].revents = 0;
                    count++;
                }

                int pollResult = PollNative(fds, new UIntPtr((uint)count), timeoutMs);

                if (preparedRead)
                {
                    preparedRead = false;
                    if (pollResult > 0 && displayIdx >= 0 && (fds[displayIdx].revents & X11Native.POLLIN) != 0)
                    {
                        try { wl_display_read_events(display); } catch { }
                    }
                    else
                    {
                        try { wl_display_cancel_read(display); } catch { }
                    }
                }

                if (pollResult > 0 && wakeIdx >= 0 && (fds[wakeIdx].revents & (X11Native.POLLIN | POLLHUP | POLLERR)) != 0)
                    wakeSignaled = true;
            }

            return true;
        }
        catch (DllNotFoundException)
        {
            if (preparedRead)
            {
                try { wl_display_cancel_read(display); } catch { }
            }

            s_pollUnavailable = true;
            return false;
        }
        catch (EntryPointNotFoundException)
        {
            if (preparedRead)
            {
                try { wl_display_cancel_read(display); } catch { }
            }

            s_pollUnavailable = true;
            return false;
        }
        catch
        {
            if (preparedRead)
            {
                try { wl_display_cancel_read(display); } catch { }
            }

            return false;
        }
    }

    /// <summary>
    /// Queries the Wayland DPI scale factor from desktop scaling environment variables
    /// (<c>WAYLAND_SCALE_FACTOR</c>, <c>GDK_SCALE</c>, <c>QT_SCALE_FACTOR</c>), defaulting to <c>1.0</c>.
    /// </summary>
    public static float QueryWaylandDpiScale()
    {
        string?[] envVars =
        {
            Environment.GetEnvironmentVariable("WAYLAND_SCALE_FACTOR"),
            Environment.GetEnvironmentVariable("GDK_SCALE"),
            Environment.GetEnvironmentVariable("QT_SCALE_FACTOR")
        };

        for (int i = 0; i < envVars.Length; i++)
        {
            string? raw = envVars[i];
            if (!string.IsNullOrWhiteSpace(raw) &&
                float.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out float parsed) &&
                !float.IsNaN(parsed) &&
                !float.IsInfinity(parsed) &&
                parsed >= 0.5f &&
                parsed <= 4.0f)
            {
                return MathHelper.Clamp(parsed, 0.5f, 4.0f);
            }
        }

        return 1f;
    }

    // -------------------------------------------------------------------------
    // High-Level Non-Variadic Wayland Protocol Request Helpers (x86_64 & ARM64 safe)
    // -------------------------------------------------------------------------

    internal static unsafe IntPtr DisplayGetRegistry(IntPtr display)
    {
        if (display == IntPtr.Zero)
            return IntPtr.Zero;

        wl_argument* args = stackalloc wl_argument[1];
        args[0] = default;
        return wl_proxy_marshal_array_constructor(display, 1u, args, ProtocolInterfaces.WlRegistry);
    }

    internal static unsafe IntPtr RegistryBind(IntPtr registry, uint name, IntPtr targetInterface, uint version)
    {
        if (registry == IntPtr.Zero || targetInterface == IntPtr.Zero)
            return IntPtr.Zero;

        wl_interface iface = *(wl_interface*)targetInterface;
        wl_argument* args = stackalloc wl_argument[4];
        args[0].u = name;
        args[1].s = iface.name;
        args[2].u = version;
        args[3].n = 0u;
        return wl_proxy_marshal_array_constructor_versioned(registry, 0u, args, targetInterface, version);
    }

    internal static unsafe IntPtr CompositorCreateSurface(IntPtr compositor)
    {
        if (compositor == IntPtr.Zero)
            return IntPtr.Zero;

        wl_argument* args = stackalloc wl_argument[1];
        args[0] = default;
        return wl_proxy_marshal_array_constructor(compositor, 0u, args, ProtocolInterfaces.WlSurface);
    }

    internal static unsafe IntPtr CompositorCreateRegion(IntPtr compositor)
    {
        if (compositor == IntPtr.Zero)
            return IntPtr.Zero;

        wl_argument* args = stackalloc wl_argument[1];
        args[0] = default;
        return wl_proxy_marshal_array_constructor(compositor, 1u, args, ProtocolInterfaces.WlRegion);
    }

    internal static unsafe void RegionDestroy(IntPtr region)
    {
        if (region == IntPtr.Zero)
            return;

        wl_proxy_marshal_array(region, 0u, null);
        wl_proxy_destroy(region);
    }

    internal static unsafe void SurfaceDestroy(IntPtr surface)
    {
        if (surface == IntPtr.Zero)
            return;

        wl_proxy_marshal_array(surface, 0u, null);
        wl_proxy_destroy(surface);
    }

    internal static unsafe void SurfaceAttach(IntPtr surface, IntPtr buffer, int x, int y)
    {
        if (surface == IntPtr.Zero)
            return;

        wl_argument* args = stackalloc wl_argument[3];
        args[0].o = buffer;
        args[1].i = x;
        args[2].i = y;
        wl_proxy_marshal_array(surface, 1u, args);
    }

    internal static unsafe void SurfaceDamage(IntPtr surface, int x, int y, int width, int height)
    {
        if (surface == IntPtr.Zero)
            return;

        wl_argument* args = stackalloc wl_argument[4];
        args[0].i = x;
        args[1].i = y;
        args[2].i = width;
        args[3].i = height;
        wl_proxy_marshal_array(surface, 2u, args);
    }

    internal static unsafe void SurfaceSetInputRegion(IntPtr surface, IntPtr region)
    {
        if (surface == IntPtr.Zero)
            return;

        wl_argument* args = stackalloc wl_argument[1];
        args[0].o = region;
        wl_proxy_marshal_array(surface, 5u, args);
    }

    internal static unsafe void SurfaceCommit(IntPtr surface)
    {
        if (surface == IntPtr.Zero)
            return;

        wl_proxy_marshal_array(surface, 6u, null);
    }

    internal static unsafe void SurfaceSetBufferScale(IntPtr surface, int scale)
    {
        if (surface == IntPtr.Zero || scale < 1)
            return;

        wl_argument* args = stackalloc wl_argument[1];
        args[0].i = scale;
        wl_proxy_marshal_array(surface, 8u, args);
    }

    internal static unsafe void SurfaceDamageBuffer(IntPtr surface, int x, int y, int width, int height)
    {
        if (surface == IntPtr.Zero)
            return;

        wl_argument* args = stackalloc wl_argument[4];
        args[0].i = x;
        args[1].i = y;
        args[2].i = width;
        args[3].i = height;
        wl_proxy_marshal_array(surface, 9u, args);
    }

    internal static unsafe IntPtr ShmCreatePool(IntPtr shm, int fd, int size)
    {
        if (shm == IntPtr.Zero || fd < 0 || size <= 0)
            return IntPtr.Zero;

        wl_argument* args = stackalloc wl_argument[3];
        args[0].n = 0u;
        args[1].h = fd;
        args[2].i = size;
        return wl_proxy_marshal_array_constructor(shm, 0u, args, ProtocolInterfaces.WlShmPool);
    }

    internal static unsafe IntPtr ShmPoolCreateBuffer(
        IntPtr pool,
        int offset,
        int width,
        int height,
        int stride,
        uint format)
    {
        if (pool == IntPtr.Zero || width <= 0 || height <= 0 || stride <= 0)
            return IntPtr.Zero;

        wl_argument* args = stackalloc wl_argument[6];
        args[0].n = 0u;
        args[1].i = offset;
        args[2].i = width;
        args[3].i = height;
        args[4].i = stride;
        args[5].u = format;
        return wl_proxy_marshal_array_constructor(pool, 0u, args, ProtocolInterfaces.WlBuffer);
    }

    internal static unsafe void ShmPoolDestroy(IntPtr pool)
    {
        if (pool == IntPtr.Zero)
            return;

        wl_proxy_marshal_array(pool, 1u, null);
        wl_proxy_destroy(pool);
    }

    internal static unsafe void BufferDestroy(IntPtr buffer)
    {
        if (buffer == IntPtr.Zero)
            return;

        wl_proxy_marshal_array(buffer, 0u, null);
        wl_proxy_destroy(buffer);
    }

    internal static unsafe void XdgWmBaseDestroy(IntPtr wmBase)
    {
        if (wmBase == IntPtr.Zero)
            return;

        wl_proxy_marshal_array(wmBase, 0u, null);
        wl_proxy_destroy(wmBase);
    }

    internal static unsafe IntPtr XdgWmBaseGetXdgSurface(IntPtr wmBase, IntPtr surface)
    {
        if (wmBase == IntPtr.Zero || surface == IntPtr.Zero)
            return IntPtr.Zero;

        wl_argument* args = stackalloc wl_argument[2];
        args[0].n = 0u;
        args[1].o = surface;
        return wl_proxy_marshal_array_constructor(wmBase, 2u, args, ProtocolInterfaces.XdgSurface);
    }

    internal static unsafe void XdgWmBasePong(IntPtr wmBase, uint serial)
    {
        if (wmBase == IntPtr.Zero)
            return;

        wl_argument* args = stackalloc wl_argument[1];
        args[0].u = serial;
        wl_proxy_marshal_array(wmBase, 3u, args);
    }

    internal static unsafe void XdgSurfaceDestroy(IntPtr xdgSurface)
    {
        if (xdgSurface == IntPtr.Zero)
            return;

        wl_proxy_marshal_array(xdgSurface, 0u, null);
        wl_proxy_destroy(xdgSurface);
    }

    internal static unsafe IntPtr XdgSurfaceGetToplevel(IntPtr xdgSurface)
    {
        if (xdgSurface == IntPtr.Zero)
            return IntPtr.Zero;

        wl_argument* args = stackalloc wl_argument[1];
        args[0].n = 0u;
        return wl_proxy_marshal_array_constructor(xdgSurface, 1u, args, ProtocolInterfaces.XdgToplevel);
    }

    internal static unsafe void XdgSurfaceSetWindowGeometry(IntPtr xdgSurface, int x, int y, int width, int height)
    {
        if (xdgSurface == IntPtr.Zero || width <= 0 || height <= 0)
            return;

        wl_argument* args = stackalloc wl_argument[4];
        args[0].i = x;
        args[1].i = y;
        args[2].i = width;
        args[3].i = height;
        wl_proxy_marshal_array(xdgSurface, 3u, args);
    }

    internal static unsafe void XdgSurfaceAckConfigure(IntPtr xdgSurface, uint serial)
    {
        if (xdgSurface == IntPtr.Zero)
            return;

        wl_argument* args = stackalloc wl_argument[1];
        args[0].u = serial;
        wl_proxy_marshal_array(xdgSurface, 4u, args);
    }

    internal static unsafe void XdgToplevelDestroy(IntPtr toplevel)
    {
        if (toplevel == IntPtr.Zero)
            return;

        wl_proxy_marshal_array(toplevel, 0u, null);
        wl_proxy_destroy(toplevel);
    }

    internal static unsafe void XdgToplevelSetTitle(IntPtr toplevel, string title)
    {
        if (toplevel == IntPtr.Zero)
            return;

        IntPtr utf8 = AllocUtf8String(title ?? string.Empty);
        try
        {
            wl_argument* args = stackalloc wl_argument[1];
            args[0].s = utf8;
            wl_proxy_marshal_array(toplevel, 2u, args);
        }
        finally
        {
            Marshal.FreeHGlobal(utf8);
        }
    }

    internal static unsafe void XdgToplevelSetAppId(IntPtr toplevel, string appId)
    {
        if (toplevel == IntPtr.Zero)
            return;

        IntPtr utf8 = AllocUtf8String(appId ?? string.Empty);
        try
        {
            wl_argument* args = stackalloc wl_argument[1];
            args[0].s = utf8;
            wl_proxy_marshal_array(toplevel, 3u, args);
        }
        finally
        {
            Marshal.FreeHGlobal(utf8);
        }
    }

    internal static unsafe void XdgToplevelMove(IntPtr toplevel, IntPtr seat, uint serial)
    {
        if (toplevel == IntPtr.Zero || seat == IntPtr.Zero)
            return;

        wl_argument* args = stackalloc wl_argument[2];
        args[0].o = seat;
        args[1].u = serial;
        wl_proxy_marshal_array(toplevel, 5u, args);
    }

    internal static unsafe void XdgToplevelResize(IntPtr toplevel, IntPtr seat, uint serial, uint edges)
    {
        if (toplevel == IntPtr.Zero || seat == IntPtr.Zero || edges == XDG_TOPLEVEL_RESIZE_EDGE_NONE)
            return;

        wl_argument* args = stackalloc wl_argument[3];
        args[0].o = seat;
        args[1].u = serial;
        args[2].u = edges;
        wl_proxy_marshal_array(toplevel, 6u, args);
    }

    internal static unsafe void XdgToplevelSetMaxSize(IntPtr toplevel, int width, int height)
    {
        if (toplevel == IntPtr.Zero)
            return;

        wl_argument* args = stackalloc wl_argument[2];
        args[0].i = Math.Max(0, width);
        args[1].i = Math.Max(0, height);
        wl_proxy_marshal_array(toplevel, 7u, args);
    }

    internal static unsafe void XdgToplevelSetMinSize(IntPtr toplevel, int width, int height)
    {
        if (toplevel == IntPtr.Zero)
            return;

        wl_argument* args = stackalloc wl_argument[2];
        args[0].i = Math.Max(0, width);
        args[1].i = Math.Max(0, height);
        wl_proxy_marshal_array(toplevel, 8u, args);
    }

    internal static unsafe void XdgToplevelSetMaximized(IntPtr toplevel)
    {
        if (toplevel == IntPtr.Zero)
            return;

        wl_proxy_marshal_array(toplevel, 9u, null);
    }

    internal static unsafe void XdgToplevelUnsetMaximized(IntPtr toplevel)
    {
        if (toplevel == IntPtr.Zero)
            return;

        wl_proxy_marshal_array(toplevel, 10u, null);
    }

    internal static unsafe void XdgToplevelSetFullscreen(IntPtr toplevel, IntPtr output)
    {
        if (toplevel == IntPtr.Zero)
            return;

        wl_argument* args = stackalloc wl_argument[1];
        args[0].o = output;
        wl_proxy_marshal_array(toplevel, 11u, args);
    }

    internal static unsafe void XdgToplevelUnsetFullscreen(IntPtr toplevel)
    {
        if (toplevel == IntPtr.Zero)
            return;

        wl_proxy_marshal_array(toplevel, 12u, null);
    }

    internal static unsafe void XdgToplevelSetMinimized(IntPtr toplevel)
    {
        if (toplevel == IntPtr.Zero)
            return;

        wl_proxy_marshal_array(toplevel, 13u, null);
    }

    internal static unsafe IntPtr SeatGetPointer(IntPtr seat)
    {
        if (seat == IntPtr.Zero)
            return IntPtr.Zero;

        wl_argument* args = stackalloc wl_argument[1];
        args[0].n = 0u;
        return wl_proxy_marshal_array_constructor(seat, 0u, args, ProtocolInterfaces.WlPointer);
    }

    internal static unsafe IntPtr SeatGetKeyboard(IntPtr seat)
    {
        if (seat == IntPtr.Zero)
            return IntPtr.Zero;

        wl_argument* args = stackalloc wl_argument[1];
        args[0].n = 0u;
        return wl_proxy_marshal_array_constructor(seat, 1u, args, ProtocolInterfaces.WlKeyboard);
    }

    internal static unsafe void SeatRelease(IntPtr seat, uint boundVersion)
    {
        if (seat == IntPtr.Zero)
            return;

        if (boundVersion >= 5u)
            wl_proxy_marshal_array(seat, 3u, null);
        wl_proxy_destroy(seat);
    }

    internal static unsafe void PointerRelease(IntPtr pointer, uint seatVersion)
    {
        if (pointer == IntPtr.Zero)
            return;

        if (seatVersion >= 3u)
            wl_proxy_marshal_array(pointer, 1u, null);
        wl_proxy_destroy(pointer);
    }

    internal static unsafe void KeyboardRelease(IntPtr keyboard, uint seatVersion)
    {
        if (keyboard == IntPtr.Zero)
            return;

        if (seatVersion >= 3u)
            wl_proxy_marshal_array(keyboard, 0u, null);
        wl_proxy_destroy(keyboard);
    }

    // -------------------------------------------------------------------------
    // Shared Memory (memfd_create / shm_open + ftruncate + mmap) Helpers
    // -------------------------------------------------------------------------

    internal static bool TryCreateShmBufferMemory(int byteLength, out int fd, out IntPtr mappedPtr)
    {
        fd = -1;
        mappedPtr = IntPtr.Zero;

        if (!PlatformInfo.IsLinux || byteLength <= 0)
            return false;

        int createdFd = -1;
        try
        {
            createdFd = MemfdCreateNative("macui-wl-shm", MFD_CLOEXEC);
        }
        catch
        {
            createdFd = -1;
        }

        if (createdFd < 0)
        {
            createdFd = TryCreatePosixShmFd();
            if (createdFd < 0)
                return false;
        }

        try
        {
            if (!TryFtruncate(createdFd, byteLength))
            {
                CloseFd(createdFd);
                return false;
            }

            IntPtr ptr = InvokeMmap(
                IntPtr.Zero,
                new UIntPtr((uint)byteLength),
                PROT_READ | PROT_WRITE,
                MAP_SHARED,
                createdFd,
                0L);

            if (ptr == IntPtr.Zero || ptr == MapFailed)
            {
                CloseFd(createdFd);
                return false;
            }

            fd = createdFd;
            mappedPtr = ptr;
            return true;
        }
        catch
        {
            CloseFd(createdFd);
            return false;
        }
    }

    internal static void ReleaseShmBufferMemory(int fd, IntPtr mappedPtr, int byteLength)
    {
        if (mappedPtr != IntPtr.Zero && mappedPtr != MapFailed && byteLength > 0)
        {
            try { MunmapNative(mappedPtr, new UIntPtr((uint)byteLength)); } catch { }
        }

        if (fd >= 0)
            CloseFd(fd);
    }

    internal static bool TryMapReadOnlyFd(int fd, uint byteLength, out IntPtr mappedPtr)
    {
        mappedPtr = IntPtr.Zero;
        if (!PlatformInfo.IsLinux || fd < 0 || byteLength == 0u)
            return false;

        try
        {
            IntPtr ptr = InvokeMmap(
                IntPtr.Zero,
                new UIntPtr(byteLength),
                PROT_READ,
                MAP_PRIVATE,
                fd,
                0L);

            if (ptr == IntPtr.Zero || ptr == MapFailed)
                return false;

            mappedPtr = ptr;
            return true;
        }
        catch
        {
            return false;
        }
    }

    internal static void UnmapMemory(IntPtr mappedPtr, uint byteLength)
    {
        if (mappedPtr != IntPtr.Zero && mappedPtr != MapFailed && byteLength > 0u)
        {
            try { MunmapNative(mappedPtr, new UIntPtr(byteLength)); } catch { }
        }
    }

    private static bool TryFtruncate(int fd, long length)
    {
        if (fd < 0 || length < 0L)
            return false;

        for (int attempt = 0; attempt < 8; attempt++)
        {
            int result;
            if (IntPtr.Size == 4 && !s_ftruncate64Unavailable)
            {
                try
                {
                    result = Ftruncate64Native(fd, length);
                }
                catch (EntryPointNotFoundException)
                {
                    s_ftruncate64Unavailable = true;
                    if (length > int.MaxValue)
                        return false;

                    result = FtruncateNative(fd, new IntPtr((int)length));
                }
            }
            else if (IntPtr.Size == 4)
            {
                if (length > int.MaxValue)
                    return false;

                result = FtruncateNative(fd, new IntPtr((int)length));
            }
            else
            {
                result = FtruncateNative(fd, new IntPtr(length));
            }

            if (result == 0)
                return true;

            if (Marshal.GetLastWin32Error() != EINTR)
                return false;
        }

        return false;
    }

    private static IntPtr InvokeMmap(IntPtr addr, UIntPtr length, int prot, int flags, int fd, long offset)
    {
        if (IntPtr.Size == 4 && !s_mmap64Unavailable)
        {
            try
            {
                return Mmap64Native(addr, length, prot, flags, fd, offset);
            }
            catch (EntryPointNotFoundException)
            {
                s_mmap64Unavailable = true;
            }
        }

        if (IntPtr.Size == 4)
        {
            if (offset < int.MinValue || offset > int.MaxValue)
                return MapFailed;

            return MmapNative(addr, length, prot, flags, fd, new IntPtr((int)offset));
        }

        return MmapNative(addr, length, prot, flags, fd, new IntPtr(offset));
    }

    internal static void CloseFd(int fd)
    {
        if (fd >= 0)
        {
            try { CloseNative(fd); } catch { }
        }
    }

    private static int TryCreatePosixShmFd()
    {
        for (int attempt = 0; attempt < 8; attempt++)
        {
            long id = Interlocked.Increment(ref s_shmCounter);
            string name = $"/macui-wl-shm-{id}-{Environment.TickCount & 0xFFFF:X4}";

            try
            {
                int fd = LibcShmOpenNative(name, O_RDWR | O_CREAT | O_EXCL, SHM_MODE_0600);
                if (fd >= 0)
                {
                    try { LibcShmUnlinkNative(name); } catch { }
                    return fd;
                }
            }
            catch
            {
                try
                {
                    int fd = LibrtShmOpenNative(name, O_RDWR | O_CREAT | O_EXCL, SHM_MODE_0600);
                    if (fd >= 0)
                    {
                        try { LibrtShmUnlinkNative(name); } catch { }
                        return fd;
                    }
                }
                catch
                {
                    return -1;
                }
            }
        }

        return -1;
    }

    // -------------------------------------------------------------------------
    // Linux Evdev Keycode & Hit-Test Mapping Helpers
    // -------------------------------------------------------------------------

    /// <summary>
    /// Maps a <see cref="MacHitTestResult"/> resize border hit result to the Wayland
    /// <c>xdg_toplevel_resize_edge</c> bitmask value.
    /// </summary>
    public static uint MapHitTestToXdgResizeEdge(MacHitTestResult hit) => hit switch
    {
        MacHitTestResult.ResizeTop => XDG_TOPLEVEL_RESIZE_EDGE_TOP,
        MacHitTestResult.ResizeBottom => XDG_TOPLEVEL_RESIZE_EDGE_BOTTOM,
        MacHitTestResult.ResizeLeft => XDG_TOPLEVEL_RESIZE_EDGE_LEFT,
        MacHitTestResult.ResizeRight => XDG_TOPLEVEL_RESIZE_EDGE_RIGHT,
        MacHitTestResult.ResizeTopLeft => XDG_TOPLEVEL_RESIZE_EDGE_TOP_LEFT,
        MacHitTestResult.ResizeTopRight => XDG_TOPLEVEL_RESIZE_EDGE_TOP_RIGHT,
        MacHitTestResult.ResizeBottomLeft => XDG_TOPLEVEL_RESIZE_EDGE_BOTTOM_LEFT,
        MacHitTestResult.ResizeBottomRight => XDG_TOPLEVEL_RESIZE_EDGE_BOTTOM_RIGHT,
        _ => XDG_TOPLEVEL_RESIZE_EDGE_NONE
    };

    /// <summary>
    /// Maps a Linux kernel <c>evdev</c> keycode (as delivered by <c>wl_keyboard::key</c>) to <see cref="MacKey"/>.
    /// </summary>
    public static MacKey MapEvdevKeyCode(uint evdevKeyCode) => evdevKeyCode switch
    {
        1 => MacKey.Escape,
        2 => MacKey.D1,
        3 => MacKey.D2,
        4 => MacKey.D3,
        5 => MacKey.D4,
        6 => MacKey.D5,
        7 => MacKey.D6,
        8 => MacKey.D7,
        9 => MacKey.D8,
        10 => MacKey.D9,
        11 => MacKey.D0,
        12 => MacKey.Minus,
        13 => MacKey.Equal,
        14 => MacKey.Backspace,
        15 => MacKey.Tab,
        16 => MacKey.Q,
        17 => MacKey.W,
        18 => MacKey.E,
        19 => MacKey.R,
        20 => MacKey.T,
        21 => MacKey.Y,
        22 => MacKey.U,
        23 => MacKey.I,
        24 => MacKey.O,
        25 => MacKey.P,
        26 => MacKey.LeftBracket,
        27 => MacKey.RightBracket,
        28 => MacKey.Enter,
        30 => MacKey.A,
        31 => MacKey.S,
        32 => MacKey.D,
        33 => MacKey.F,
        34 => MacKey.G,
        35 => MacKey.H,
        36 => MacKey.J,
        37 => MacKey.K,
        38 => MacKey.L,
        39 => MacKey.Semicolon,
        40 => MacKey.Quote,
        41 => MacKey.Grave,
        43 => MacKey.Backslash,
        44 => MacKey.Z,
        45 => MacKey.X,
        46 => MacKey.C,
        47 => MacKey.V,
        48 => MacKey.B,
        49 => MacKey.N,
        50 => MacKey.M,
        51 => MacKey.Comma,
        52 => MacKey.Period,
        53 => MacKey.Slash,
        57 => MacKey.Space,
        59 => MacKey.F1,
        60 => MacKey.F2,
        61 => MacKey.F3,
        62 => MacKey.F4,
        63 => MacKey.F5,
        64 => MacKey.F6,
        65 => MacKey.F7,
        66 => MacKey.F8,
        67 => MacKey.F9,
        68 => MacKey.F10,
        87 => MacKey.F11,
        88 => MacKey.F12,
        96 => MacKey.Enter, // KEY_KPENTER
        102 => MacKey.Home,
        103 => MacKey.Up,
        104 => MacKey.PageUp,
        105 => MacKey.Left,
        106 => MacKey.Right,
        107 => MacKey.End,
        108 => MacKey.Down,
        109 => MacKey.PageDown,
        111 => MacKey.Delete,
        _ => MacKey.Unknown
    };

    /// <summary>
    /// Provides a basic US-QWERTY character fallback for a Linux <c>evdev</c> keycode when
    /// <c>libxkbcommon.so.0</c> is unavailable on the host system.
    /// </summary>
    public static string? MapEvdevKeyToFallbackText(uint evdevKeyCode, MacKeyModifiers modifiers)
    {
        if ((modifiers & (MacKeyModifiers.Control | MacKeyModifiers.Alt | MacKeyModifiers.Meta)) != 0)
            return null;

        bool shift = (modifiers & MacKeyModifiers.Shift) != 0;
        char ch = evdevKeyCode switch
        {
            2 => shift ? '!' : '1',
            3 => shift ? '@' : '2',
            4 => shift ? '#' : '3',
            5 => shift ? '$' : '4',
            6 => shift ? '%' : '5',
            7 => shift ? '^' : '6',
            8 => shift ? '&' : '7',
            9 => shift ? '*' : '8',
            10 => shift ? '(' : '9',
            11 => shift ? ')' : '0',
            12 => shift ? '_' : '-',
            13 => shift ? '+' : '=',
            16 => shift ? 'Q' : 'q',
            17 => shift ? 'W' : 'w',
            18 => shift ? 'E' : 'e',
            19 => shift ? 'R' : 'r',
            20 => shift ? 'T' : 't',
            21 => shift ? 'Y' : 'y',
            22 => shift ? 'U' : 'u',
            23 => shift ? 'I' : 'i',
            24 => shift ? 'O' : 'o',
            25 => shift ? 'P' : 'p',
            26 => shift ? '{' : '[',
            27 => shift ? '}' : ']',
            30 => shift ? 'A' : 'a',
            31 => shift ? 'S' : 's',
            32 => shift ? 'D' : 'd',
            33 => shift ? 'F' : 'f',
            34 => shift ? 'G' : 'g',
            35 => shift ? 'H' : 'h',
            36 => shift ? 'J' : 'j',
            37 => shift ? 'K' : 'k',
            38 => shift ? 'L' : 'l',
            39 => shift ? ':' : ';',
            40 => shift ? '"' : '\'',
            41 => shift ? '~' : '`',
            43 => shift ? '|' : '\\',
            44 => shift ? 'Z' : 'z',
            45 => shift ? 'X' : 'x',
            46 => shift ? 'C' : 'c',
            47 => shift ? 'V' : 'v',
            48 => shift ? 'B' : 'b',
            49 => shift ? 'N' : 'n',
            50 => shift ? 'M' : 'm',
            51 => shift ? '<' : ',',
            52 => shift ? '>' : '.',
            53 => shift ? '?' : '/',
            57 => ' ',
            _ => '\0'
        };

        return ch == '\0' ? null : ch.ToString();
    }

    internal static unsafe string PtrToStringUtf8(IntPtr ptr)
    {
        if (ptr == IntPtr.Zero)
            return string.Empty;

        byte* p = (byte*)ptr;
        int len = 0;
        while (p[len] != 0)
            len++;

        if (len == 0)
            return string.Empty;

        byte[] bytes = new byte[len];
        Marshal.Copy(ptr, bytes, 0, len);
        return Encoding.UTF8.GetString(bytes);
    }

    internal static IntPtr AllocUtf8String(string value)
    {
        byte[] utf8 = Encoding.UTF8.GetBytes(value ?? string.Empty);
        IntPtr mem = Marshal.AllocHGlobal(utf8.Length + 1);
        if (utf8.Length > 0)
            Marshal.Copy(utf8, 0, mem, utf8.Length);
        Marshal.WriteByte(mem, utf8.Length, 0);
        return mem;
    }

    private static bool CanLoadLibrarySymbol(string libraryName, string symbolName)
    {
        if (!PlatformInfo.IsLinux)
            return false;

        IntPtr handle = IntPtr.Zero;
        try
        {
            handle = X11Native.dlopen(libraryName, X11Native.RTLD_LAZY | X11Native.RTLD_LOCAL);
            if (handle == IntPtr.Zero)
                return false;

            return X11Native.dlsym(handle, symbolName) != IntPtr.Zero;
        }
        catch
        {
            return false;
        }
        finally
        {
            if (handle != IntPtr.Zero)
            {
                try { X11Native.dlclose(handle); } catch { }
            }
        }
    }

    private static bool CanLoadLibrarySymbols(string libraryName, params string[] symbolNames)
    {
        if (!PlatformInfo.IsLinux)
            return false;

        IntPtr handle = IntPtr.Zero;
        try
        {
            handle = X11Native.dlopen(libraryName, X11Native.RTLD_LAZY | X11Native.RTLD_LOCAL);
            if (handle == IntPtr.Zero)
                return false;

            for (int i = 0; i < symbolNames.Length; i++)
            {
                if (X11Native.dlsym(handle, symbolNames[i]) == IntPtr.Zero)
                    return false;
            }

            return true;
        }
        catch
        {
            return false;
        }
        finally
        {
            if (handle != IntPtr.Zero)
            {
                try { X11Native.dlclose(handle); } catch { }
            }
        }
    }

    // -------------------------------------------------------------------------
    // Unmanaged Wayland Protocol Interface Descriptor Builder
    // -------------------------------------------------------------------------

    internal sealed class WaylandProtocolInterfaces
    {
        // Keep libwayland-client handle open for process lifetime if core symbols were resolved via dlsym.
        private readonly IntPtr _waylandLibHandle;
        private readonly List<IntPtr> _ownedAllocations = new();

        public IntPtr WlCallback { get; private set; }
        public IntPtr WlOutput { get; private set; }
        public IntPtr WlRegion { get; private set; }
        public IntPtr WlTouch { get; private set; }
        public IntPtr WlRegistry { get; private set; }
        public IntPtr WlCompositor { get; private set; }
        public IntPtr WlSurface { get; private set; }
        public IntPtr WlShm { get; private set; }
        public IntPtr WlShmPool { get; private set; }
        public IntPtr WlBuffer { get; private set; }
        public IntPtr WlSeat { get; private set; }
        public IntPtr WlPointer { get; private set; }
        public IntPtr WlKeyboard { get; private set; }

        public IntPtr XdgPositioner { get; private set; }
        public IntPtr XdgPopup { get; private set; }
        public IntPtr XdgWmBase { get; private set; }
        public IntPtr XdgSurface { get; private set; }
        public IntPtr XdgToplevel { get; private set; }

        private WaylandProtocolInterfaces(IntPtr waylandLibHandle)
        {
            _waylandLibHandle = waylandLibHandle;
        }

        public static WaylandProtocolInterfaces Create()
        {
            IntPtr libHandle = IntPtr.Zero;
            if (PlatformInfo.IsLinux)
            {
                try { libHandle = X11Native.dlopen(LibWaylandClient, X11Native.RTLD_LAZY | X11Native.RTLD_LOCAL); }
                catch { libHandle = IntPtr.Zero; }
            }

            var table = new WaylandProtocolInterfaces(libHandle);
            table.Build();
            return table;
        }

        private unsafe void Build()
        {
            // Resolve native libwayland-client core symbols first; allocate local unmanaged descriptors as fallback.
            bool ownedCallback, ownedOutput, ownedRegion, ownedTouch;
            bool ownedRegistry, ownedCompositor, ownedSurface, ownedShm, ownedShmPool, ownedBuffer;
            bool ownedSeat, ownedPointer, ownedKeyboard;

            WlCallback = ResolveOrAllocInterface("wl_callback_interface", out ownedCallback);
            WlOutput = ResolveOrAllocInterface("wl_output_interface", out ownedOutput);
            WlRegion = ResolveOrAllocInterface("wl_region_interface", out ownedRegion);
            WlTouch = ResolveOrAllocInterface("wl_touch_interface", out ownedTouch);
            WlRegistry = ResolveOrAllocInterface("wl_registry_interface", out ownedRegistry);
            WlCompositor = ResolveOrAllocInterface("wl_compositor_interface", out ownedCompositor);
            WlSurface = ResolveOrAllocInterface("wl_surface_interface", out ownedSurface);
            WlShm = ResolveOrAllocInterface("wl_shm_interface", out ownedShm);
            WlShmPool = ResolveOrAllocInterface("wl_shm_pool_interface", out ownedShmPool);
            WlBuffer = ResolveOrAllocInterface("wl_buffer_interface", out ownedBuffer);
            WlSeat = ResolveOrAllocInterface("wl_seat_interface", out ownedSeat);
            WlPointer = ResolveOrAllocInterface("wl_pointer_interface", out ownedPointer);
            WlKeyboard = ResolveOrAllocInterface("wl_keyboard_interface", out ownedKeyboard);

            // xdg-shell extension interfaces are never exported by libwayland-client.so.0; always build descriptors.
            XdgPositioner = AllocInterfaceStruct();
            XdgPopup = AllocInterfaceStruct();
            XdgWmBase = AllocInterfaceStruct();
            XdgSurface = AllocInterfaceStruct();
            XdgToplevel = AllocInterfaceStruct();

            if (ownedCallback)
            {
                PopulateInterface(
                    WlCallback,
                    "wl_callback",
                    1,
                    Array.Empty<MessageSpec>(),
                    new[] { new MessageSpec("done", "u", new[] { IntPtr.Zero }) });
            }

            if (ownedOutput)
            {
                PopulateInterface(
                    WlOutput,
                    "wl_output",
                    2,
                    Array.Empty<MessageSpec>(),
                    new[]
                    {
                        new MessageSpec("geometry", "iiiiissi", new IntPtr[8]),
                        new MessageSpec("mode", "uiii", new IntPtr[4]),
                        new MessageSpec("done", "2", Array.Empty<IntPtr>()),
                        new MessageSpec("scale", "2i", new IntPtr[1])
                    });
            }

            if (ownedRegion)
            {
                PopulateInterface(
                    WlRegion,
                    "wl_region",
                    1,
                    new[]
                    {
                        new MessageSpec("destroy", "", Array.Empty<IntPtr>()),
                        new MessageSpec("add", "iiii", new IntPtr[4]),
                        new MessageSpec("subtract", "iiii", new IntPtr[4])
                    },
                    Array.Empty<MessageSpec>());
            }

            if (ownedTouch)
            {
                PopulateInterface(
                    WlTouch,
                    "wl_touch",
                    5,
                    new[] { new MessageSpec("release", "3", Array.Empty<IntPtr>()) },
                    new[]
                    {
                        new MessageSpec("down", "uuoiff", new[] { IntPtr.Zero, IntPtr.Zero, WlSurface, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero }),
                        new MessageSpec("up", "uuu", new IntPtr[3]),
                        new MessageSpec("motion", "uiff", new IntPtr[4]),
                        new MessageSpec("frame", "", Array.Empty<IntPtr>()),
                        new MessageSpec("cancel", "", Array.Empty<IntPtr>())
                    });
            }

            if (ownedRegistry)
            {
                PopulateInterface(
                    WlRegistry,
                    "wl_registry",
                    1,
                    new[] { new MessageSpec("bind", "usun", new IntPtr[4]) },
                    new[]
                    {
                        new MessageSpec("global", "usu", new IntPtr[3]),
                        new MessageSpec("global_remove", "u", new IntPtr[1])
                    });
            }

            if (ownedCompositor)
            {
                PopulateInterface(
                    WlCompositor,
                    "wl_compositor",
                    4,
                    new[]
                    {
                        new MessageSpec("create_surface", "n", new[] { WlSurface }),
                        new MessageSpec("create_region", "n", new[] { WlRegion })
                    },
                    Array.Empty<MessageSpec>());
            }

            if (ownedSurface)
            {
                PopulateInterface(
                    WlSurface,
                    "wl_surface",
                    4,
                    new[]
                    {
                        new MessageSpec("destroy", "", Array.Empty<IntPtr>()),
                        new MessageSpec("attach", "?oii", new[] { WlBuffer, IntPtr.Zero, IntPtr.Zero }),
                        new MessageSpec("damage", "iiii", new IntPtr[4]),
                        new MessageSpec("frame", "n", new[] { WlCallback }),
                        new MessageSpec("set_opaque_region", "?o", new[] { WlRegion }),
                        new MessageSpec("set_input_region", "?o", new[] { WlRegion }),
                        new MessageSpec("commit", "", Array.Empty<IntPtr>()),
                        new MessageSpec("set_buffer_transform", "2i", new IntPtr[1]),
                        new MessageSpec("set_buffer_scale", "3i", new IntPtr[1]),
                        new MessageSpec("damage_buffer", "4iiii", new IntPtr[4])
                    },
                    new[]
                    {
                        new MessageSpec("enter", "o", new[] { WlOutput }),
                        new MessageSpec("leave", "o", new[] { WlOutput })
                    });
            }

            if (ownedShm)
            {
                PopulateInterface(
                    WlShm,
                    "wl_shm",
                    1,
                    new[] { new MessageSpec("create_pool", "nhi", new[] { WlShmPool, IntPtr.Zero, IntPtr.Zero }) },
                    new[] { new MessageSpec("format", "u", new IntPtr[1]) });
            }

            if (ownedShmPool)
            {
                PopulateInterface(
                    WlShmPool,
                    "wl_shm_pool",
                    1,
                    new[]
                    {
                        new MessageSpec("create_buffer", "niiiiu", new[] { WlBuffer, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero }),
                        new MessageSpec("destroy", "", Array.Empty<IntPtr>()),
                        new MessageSpec("resize", "i", new IntPtr[1])
                    },
                    Array.Empty<MessageSpec>());
            }

            if (ownedBuffer)
            {
                PopulateInterface(
                    WlBuffer,
                    "wl_buffer",
                    1,
                    new[] { new MessageSpec("destroy", "", Array.Empty<IntPtr>()) },
                    new[] { new MessageSpec("release", "", Array.Empty<IntPtr>()) });
            }

            if (ownedSeat)
            {
                PopulateInterface(
                    WlSeat,
                    "wl_seat",
                    5,
                    new[]
                    {
                        new MessageSpec("get_pointer", "n", new[] { WlPointer }),
                        new MessageSpec("get_keyboard", "n", new[] { WlKeyboard }),
                        new MessageSpec("get_touch", "n", new[] { WlTouch }),
                        new MessageSpec("release", "5", Array.Empty<IntPtr>())
                    },
                    new[]
                    {
                        new MessageSpec("capabilities", "u", new IntPtr[1]),
                        new MessageSpec("name", "2s", new IntPtr[1])
                    });
            }

            if (ownedPointer)
            {
                PopulateInterface(
                    WlPointer,
                    "wl_pointer",
                    5,
                    new[]
                    {
                        new MessageSpec("set_cursor", "u?oii", new[] { IntPtr.Zero, WlSurface, IntPtr.Zero, IntPtr.Zero }),
                        new MessageSpec("release", "3", Array.Empty<IntPtr>())
                    },
                    new[]
                    {
                        new MessageSpec("enter", "uoff", new[] { IntPtr.Zero, WlSurface, IntPtr.Zero, IntPtr.Zero }),
                        new MessageSpec("leave", "uo", new[] { IntPtr.Zero, WlSurface }),
                        new MessageSpec("motion", "uff", new IntPtr[3]),
                        new MessageSpec("button", "uuuu", new IntPtr[4]),
                        new MessageSpec("axis", "uuf", new IntPtr[3]),
                        new MessageSpec("frame", "5", Array.Empty<IntPtr>()),
                        new MessageSpec("axis_source", "5u", new IntPtr[1]),
                        new MessageSpec("axis_stop", "5uu", new IntPtr[2]),
                        new MessageSpec("axis_discrete", "5ui", new IntPtr[2])
                    });
            }

            if (ownedKeyboard)
            {
                PopulateInterface(
                    WlKeyboard,
                    "wl_keyboard",
                    5,
                    new[] { new MessageSpec("release", "3", Array.Empty<IntPtr>()) },
                    new[]
                    {
                        new MessageSpec("keymap", "uhu", new IntPtr[3]),
                        new MessageSpec("enter", "uoa", new[] { IntPtr.Zero, WlSurface, IntPtr.Zero }),
                        new MessageSpec("leave", "uo", new[] { IntPtr.Zero, WlSurface }),
                        new MessageSpec("key", "uuuu", new IntPtr[4]),
                        new MessageSpec("modifiers", "uuuuu", new IntPtr[5]),
                        new MessageSpec("repeat_info", "4ii", new IntPtr[2])
                    });
            }

            // xdg_positioner (v2)
            PopulateInterface(
                XdgPositioner,
                "xdg_positioner",
                2,
                new[]
                {
                    new MessageSpec("destroy", "", Array.Empty<IntPtr>()),
                    new MessageSpec("set_size", "ii", new IntPtr[2]),
                    new MessageSpec("set_anchor_rect", "iiii", new IntPtr[4]),
                    new MessageSpec("set_anchor", "u", new IntPtr[1]),
                    new MessageSpec("set_gravity", "u", new IntPtr[1]),
                    new MessageSpec("set_constraint_adjustment", "u", new IntPtr[1]),
                    new MessageSpec("set_offset", "ii", new IntPtr[2])
                },
                Array.Empty<MessageSpec>());

            // xdg_popup (v2)
            PopulateInterface(
                XdgPopup,
                "xdg_popup",
                2,
                new[]
                {
                    new MessageSpec("destroy", "", Array.Empty<IntPtr>()),
                    new MessageSpec("grab", "ou", new[] { WlSeat, IntPtr.Zero })
                },
                new[]
                {
                    new MessageSpec("configure", "iiii", new IntPtr[4]),
                    new MessageSpec("popup_done", "", Array.Empty<IntPtr>())
                });

            // xdg_wm_base (v2)
            PopulateInterface(
                XdgWmBase,
                "xdg_wm_base",
                2,
                new[]
                {
                    new MessageSpec("destroy", "", Array.Empty<IntPtr>()),
                    new MessageSpec("create_positioner", "n", new[] { XdgPositioner }),
                    new MessageSpec("get_xdg_surface", "no", new[] { XdgSurface, WlSurface }),
                    new MessageSpec("pong", "u", new IntPtr[1])
                },
                new[]
                {
                    new MessageSpec("ping", "u", new IntPtr[1])
                });

            // xdg_surface (v2)
            PopulateInterface(
                XdgSurface,
                "xdg_surface",
                2,
                new[]
                {
                    new MessageSpec("destroy", "", Array.Empty<IntPtr>()),
                    new MessageSpec("get_toplevel", "n", new[] { XdgToplevel }),
                    new MessageSpec("get_popup", "n?oo", new[] { XdgPopup, XdgSurface, XdgPositioner }),
                    new MessageSpec("set_window_geometry", "iiii", new IntPtr[4]),
                    new MessageSpec("ack_configure", "u", new IntPtr[1])
                },
                new[]
                {
                    new MessageSpec("configure", "u", new IntPtr[1])
                });

            // xdg_toplevel (v2)
            PopulateInterface(
                XdgToplevel,
                "xdg_toplevel",
                2,
                new[]
                {
                    new MessageSpec("destroy", "", Array.Empty<IntPtr>()),
                    new MessageSpec("set_parent", "?o", new[] { XdgToplevel }),
                    new MessageSpec("set_title", "s", new IntPtr[1]),
                    new MessageSpec("set_app_id", "s", new IntPtr[1]),
                    new MessageSpec("show_window_menu", "ouii", new[] { WlSeat, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero }),
                    new MessageSpec("move", "ou", new[] { WlSeat, IntPtr.Zero }),
                    new MessageSpec("resize", "ouu", new[] { WlSeat, IntPtr.Zero, IntPtr.Zero }),
                    new MessageSpec("set_max_size", "ii", new IntPtr[2]),
                    new MessageSpec("set_min_size", "ii", new IntPtr[2]),
                    new MessageSpec("set_maximized", "", Array.Empty<IntPtr>()),
                    new MessageSpec("unset_maximized", "", Array.Empty<IntPtr>()),
                    new MessageSpec("set_fullscreen", "?o", new[] { WlOutput }),
                    new MessageSpec("unset_fullscreen", "", Array.Empty<IntPtr>()),
                    new MessageSpec("set_minimized", "", Array.Empty<IntPtr>())
                },
                new[]
                {
                    new MessageSpec("configure", "iia", new IntPtr[3]),
                    new MessageSpec("close", "", Array.Empty<IntPtr>())
                });
        }

        private IntPtr ResolveOrAllocInterface(string symbolName, out bool allocatedLocally)
        {
            if (_waylandLibHandle != IntPtr.Zero)
            {
                try
                {
                    IntPtr sym = X11Native.dlsym(_waylandLibHandle, symbolName);
                    if (sym != IntPtr.Zero)
                    {
                        allocatedLocally = false;
                        return sym;
                    }
                }
                catch
                {
                }
            }

            allocatedLocally = true;
            return AllocInterfaceStruct();
        }

        private unsafe IntPtr AllocInterfaceStruct()
        {
            int size = sizeof(wl_interface);
            IntPtr mem = Marshal.AllocHGlobal(size);
            _ownedAllocations.Add(mem);
            *(wl_interface*)mem = default;
            return mem;
        }

        private IntPtr AllocPermanentString(string text)
        {
            IntPtr ptr = AllocUtf8String(text);
            _ownedAllocations.Add(ptr);
            return ptr;
        }

        private unsafe IntPtr AllocMessageArray(MessageSpec[] specs)
        {
            if (specs.Length == 0)
                return IntPtr.Zero;

            int msgSize = sizeof(wl_message);
            IntPtr arrayMem = Marshal.AllocHGlobal(msgSize * specs.Length);
            _ownedAllocations.Add(arrayMem);

            wl_message* dst = (wl_message*)arrayMem;
            for (int i = 0; i < specs.Length; i++)
            {
                MessageSpec spec = specs[i];
                IntPtr typesPtr = IntPtr.Zero;
                if (spec.Types.Length > 0)
                {
                    typesPtr = Marshal.AllocHGlobal(IntPtr.Size * spec.Types.Length);
                    _ownedAllocations.Add(typesPtr);
                    Marshal.Copy(spec.Types, 0, typesPtr, spec.Types.Length);
                }

                dst[i] = new wl_message
                {
                    name = AllocPermanentString(spec.Name),
                    signature = AllocPermanentString(spec.Signature),
                    types = typesPtr
                };
            }

            return arrayMem;
        }

        private unsafe void PopulateInterface(
            IntPtr interfacePtr,
            string name,
            int version,
            MessageSpec[] methods,
            MessageSpec[] events)
        {
            wl_interface* iface = (wl_interface*)interfacePtr;
            iface->name = AllocPermanentString(name);
            iface->version = version;
            iface->method_count = methods.Length;
            iface->methods = AllocMessageArray(methods);
            iface->event_count = events.Length;
            iface->events = AllocMessageArray(events);
        }

        private readonly struct MessageSpec
        {
            public MessageSpec(string name, string signature, IntPtr[] types)
            {
                Name = name;
                Signature = signature;
                Types = types;
            }

            public string Name { get; }
            public string Signature { get; }
            public IntPtr[] Types { get; }
        }
    }
}
