using System.Globalization;
using System.Runtime.InteropServices;
using MacUI.Sharp.Compatibility;
using MacUI.Sharp.Platform;

namespace MacUI.Sharp.Linux;

/// <summary>
/// Dynamic P/Invoke bindings and session availability probes for native Linux Wayland
/// (<c>libwayland-client.so.0</c> and <c>libwayland-egl.so.1</c>).
/// Compatible with .NET Framework 4.8 and .NET 8-11.
/// </summary>
public static class WaylandNative
{
    public const string LibWaylandClient = "libwayland-client.so.0";
    public const string LibWaylandEgl = "libwayland-egl.so.1";

    /// <summary>32-bit premultiplied ARGB8888 shared-memory pixel format (<c>WL_SHM_FORMAT_ARGB8888</c>).</summary>
    public const uint WL_SHM_FORMAT_ARGB8888 = 0u;

    /// <summary>32-bit opaque XRGB8888 shared-memory pixel format (<c>WL_SHM_FORMAT_XRGB8888</c>).</summary>
    public const uint WL_SHM_FORMAT_XRGB8888 = 1u;

    /// <summary><c>EGL_PLATFORM_WAYLAND_KHR</c> platform enum value.</summary>
    public const int EGL_PLATFORM_WAYLAND_KHR = 0x31D8;

    private static volatile bool s_pollUnavailable;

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

    // libwayland-egl.so.1
    [DllImport(LibWaylandEgl, EntryPoint = "wl_egl_window_create")]
    public static extern IntPtr wl_egl_window_create(IntPtr surface, int width, int height);

    [DllImport(LibWaylandEgl, EntryPoint = "wl_egl_window_destroy")]
    public static extern void wl_egl_window_destroy(IntPtr eglWindow);

    [DllImport(LibWaylandEgl, EntryPoint = "wl_egl_window_resize")]
    public static extern void wl_egl_window_resize(IntPtr eglWindow, int width, int height, int dx, int dy);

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
        if (s_pollUnavailable || !PlatformInfo.IsLinux || display == IntPtr.Zero || timeoutMs <= 0)
            return false;

        try
        {
            int fd = wl_display_get_fd(display);
            if (fd < 0)
                return false;

            var pfd = new X11Native.PollFd
            {
                fd = fd,
                events = X11Native.POLLIN,
                revents = 0
            };

            X11Native.poll(ref pfd, new UIntPtr(1u), timeoutMs);
            return true;
        }
        catch
        {
            s_pollUnavailable = true;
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
}
