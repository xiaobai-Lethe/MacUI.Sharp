using System.Globalization;
using MacUI.Sharp.Compatibility;
using MacUI.Sharp.Platform;
using MacUI.Sharp.Primitives;

namespace MacUI.Sharp.Linux;

/// <summary>
/// Manages native Wayland pointer cursor shapes using the <c>wp_cursor_shape_manager_v1</c> /
/// <c>wp_cursor_shape_device_v1</c> protocol with automatic lazy fallback to <c>libwayland-cursor.so.0</c>
/// (<c>wl_cursor_theme</c> + dedicated cursor <c>wl_surface</c> + <c>wl_pointer::set_cursor</c>).
/// Compatible with .NET Framework 4.8 and .NET 8-11 (including NativeAOT).
/// </summary>
public sealed class WaylandCursorManager : IDisposable
{
    /// <summary>Wayland global interface name for the cursor shape manager protocol.</summary>
    public const string GlobalInterfaceName = "wp_cursor_shape_manager_v1";

    private const string BackendNone = "none";
    private const string BackendWpCursorShape = "wp-cursor-shape-v1";
    private const string BackendWaylandCursor = "wayland-cursor";

    private const int DefaultBaseCursorSize = 24;
    private const int MinBaseCursorSize = 8;
    private const int MaxBaseCursorSize = 128;
    private const int MaxScaledCursorSize = 512;

    private const uint SupportedCursorShapeVersion = 1u;
    private const uint WpCursorShapeManagerOpcodeDestroy = 0u;
    private const uint WpCursorShapeManagerOpcodeGetPointer = 1u;
    private const uint WpCursorShapeDeviceOpcodeDestroy = 0u;
    private const uint WpCursorShapeDeviceOpcodeSetShape = 1u;
    private const uint WlPointerOpcodeSetCursor = 0u;

    private IntPtr _cursorShapeManager;
    private IntPtr _cursorShapeDevice;
    private IntPtr _wlPointer;
    private IntPtr _wlCompositor;
    private IntPtr _wlShm;
    private IntPtr _cursorSurface;
    private bool _cursorSurfaceSupportsBufferScale;
    private IntPtr _cursorTheme;
    private int _loadedThemeScale;
    private int _loadedThemeBaseSize;
    private string? _loadedThemeName;
    private bool _waylandCursorUnavailable;
    private bool _disposed;

    /// <summary>
    /// Gets the most recently requested <see cref="MacCursorType"/> for this pointer.
    /// </summary>
    public MacCursorType CurrentCursor { get; private set; } = MacCursorType.Arrow;

    /// <summary>
    /// Gets the active Wayland cursor backend identifier:
    /// <c>"wp-cursor-shape-v1"</c>, <c>"wayland-cursor"</c>, or <c>"none"</c>.
    /// </summary>
    public string ActiveBackendName { get; private set; } = BackendNone;

    /// <summary>
    /// Binds the compositor's <c>wp_cursor_shape_manager_v1</c> (v1) global from <c>wl_registry</c>.
    /// Safe no-op when already bound, disposed, or not running on Linux.
    /// </summary>
    /// <param name="registry">Native <c>wl_registry</c> proxy pointer.</param>
    /// <param name="globalName">Wayland registry global numeric name.</param>
    /// <param name="version">Advertised compositor version for <c>wp_cursor_shape_manager_v1</c>.</param>
    public void BindCursorShapeManager(IntPtr registry, uint globalName, uint version)
    {
        if (_disposed || !PlatformInfo.IsLinux || registry == IntPtr.Zero || _cursorShapeManager != IntPtr.Zero)
            return;

        uint bindVersion = version == 0u ? SupportedCursorShapeVersion : Math.Min(version, SupportedCursorShapeVersion);
        IntPtr managerInterface = WaylandNative.ProtocolInterfaces.WpCursorShapeManagerV1;
        if (managerInterface == IntPtr.Zero)
            return;

        try
        {
            _cursorShapeManager = WaylandNative.RegistryBind(registry, globalName, managerInterface, bindVersion);
            if (_cursorShapeManager != IntPtr.Zero && _wlPointer != IntPtr.Zero && _cursorShapeDevice == IntPtr.Zero)
            {
                if (TryCreateCursorShapeDevice())
                    DestroyFallbackCursorResources();
            }
        }
        catch
        {
            _cursorShapeManager = IntPtr.Zero;
        }
    }

    /// <summary>
    /// Attaches a live <c>wl_pointer</c> (and optional <c>wl_compositor</c>/<c>wl_shm</c> globals for fallback
    /// cursor themes) to this cursor manager. When <c>wp_cursor_shape_manager_v1</c> is bound, creates a
    /// <c>wp_cursor_shape_device_v1</c> immediately via <c>get_pointer</c> (opcode 1) and activates the
    /// <c>"wp-cursor-shape-v1"</c> backend; otherwise defers <c>libwayland-cursor.so.0</c> theme loading until
    /// <see cref="ApplyCursor"/> is invoked.
    /// </summary>
    /// <param name="wlPointer">Native <c>wl_pointer</c> proxy pointer.</param>
    /// <param name="wlCompositor">Native <c>wl_compositor</c> proxy pointer used to create the fallback cursor surface.</param>
    /// <param name="wlShm">Native <c>wl_shm</c> proxy pointer used to load the fallback <c>wl_cursor_theme</c>.</param>
    public void AttachPointer(IntPtr wlPointer, IntPtr wlCompositor, IntPtr wlShm)
    {
        if (_disposed)
            return;

        if (wlPointer == IntPtr.Zero)
        {
            DetachPointer();
            _wlCompositor = wlCompositor;
            _wlShm = wlShm;
            return;
        }

        if (wlPointer == _wlPointer)
        {
            if (_wlCompositor != wlCompositor || _wlShm != wlShm)
            {
                DestroyFallbackCursorResources();
                if (_cursorShapeDevice == IntPtr.Zero)
                    ActiveBackendName = BackendNone;
            }

            _wlCompositor = wlCompositor;
            _wlShm = wlShm;

            if (_cursorShapeManager != IntPtr.Zero && _cursorShapeDevice == IntPtr.Zero && PlatformInfo.IsLinux)
            {
                if (TryCreateCursorShapeDevice())
                    DestroyFallbackCursorResources();
            }

            return;
        }

        if (_wlPointer != IntPtr.Zero)
            DetachPointerInternal();

        _wlPointer = wlPointer;
        _wlCompositor = wlCompositor;
        _wlShm = wlShm;

        if (_cursorShapeManager != IntPtr.Zero && PlatformInfo.IsLinux)
        {
            TryCreateCursorShapeDevice();
        }
    }

    /// <summary>
    /// Updates <see cref="CurrentCursor"/> and applies the requested cursor shape to the attached
    /// <c>wl_pointer</c> using the latest <c>wl_pointer::enter</c> serial and DPI scale.
    /// Returns <see langword="false"/> cleanly without throwing when no pointer is attached, the serial is zero,
    /// or no cursor backend is available.
    /// </summary>
    /// <param name="cursor">Desired cursor shape.</param>
    /// <param name="pointerEnterSerial">Serial received from the most recent <c>wl_pointer::enter</c> event.</param>
    /// <param name="dpiScale">Window DPI scale factor used to compute the integer cursor theme scale.</param>
    /// <returns><see langword="true"/> when the cursor request was marshaled to the Wayland compositor; otherwise <see langword="false"/>.</returns>
    public bool ApplyCursor(MacCursorType cursor, uint pointerEnterSerial, float dpiScale)
    {
        if (_disposed)
            return false;

        CurrentCursor = cursor;

        if (pointerEnterSerial == 0u || _wlPointer == IntPtr.Zero)
            return false;

        if (!PlatformInfo.IsLinux)
            return false;

        // Path 1: wp_cursor_shape_device_v1 (preferred modern Wayland cursor shape protocol).
        if (_cursorShapeDevice == IntPtr.Zero && _cursorShapeManager != IntPtr.Zero)
            TryCreateCursorShapeDevice();

        if (_cursorShapeDevice != IntPtr.Zero)
            return ApplyWpCursorShape(cursor, pointerEnterSerial);

        // Path 2: libwayland-cursor.so.0 fallback with wl_cursor_theme + cursor wl_surface.
        return ApplyWaylandCursorFallback(cursor, pointerEnterSerial, dpiScale);
    }

    /// <summary>
    /// Detaches the active <c>wl_pointer</c> and destroys pointer-scoped resources
    /// (<c>wp_cursor_shape_device_v1</c>, fallback cursor <c>wl_surface</c>, and <c>wl_cursor_theme</c>),
    /// while preserving a bound <c>wp_cursor_shape_manager_v1</c> global for subsequent pointer re-attachment.
    /// </summary>
    public void DetachPointer()
    {
        if (_disposed)
            return;

        DetachPointerInternal();
    }

    /// <summary>
    /// Cleanly destroys all Wayland cursor protocol objects (<c>wp_cursor_shape_device_v1</c>,
    /// <c>wp_cursor_shape_manager_v1</c>, fallback cursor <c>wl_surface</c>, and <c>wl_cursor_theme</c>).
    /// Safe to invoke multiple times.
    /// </summary>
    public void Dispose()
    {
        if (_disposed)
            return;

        _disposed = true;
        DetachPointerInternal();
        DestroyCursorShapeManager();
        ActiveBackendName = BackendNone;
    }

    private bool TryCreateCursorShapeDevice()
    {
        if (_cursorShapeManager == IntPtr.Zero || _wlPointer == IntPtr.Zero || !PlatformInfo.IsLinux)
            return false;

        IntPtr deviceInterface = WaylandNative.ProtocolInterfaces.WpCursorShapeDeviceV1;
        if (deviceInterface == IntPtr.Zero)
            return false;

        try
        {
            unsafe
            {
                WaylandNative.wl_argument* args = stackalloc WaylandNative.wl_argument[2];
                args[0].n = 0u;
                args[1].o = _wlPointer;
                _cursorShapeDevice = WaylandNative.wl_proxy_marshal_array_constructor(
                    _cursorShapeManager,
                    WpCursorShapeManagerOpcodeGetPointer,
                    args,
                    deviceInterface);
            }

            if (_cursorShapeDevice != IntPtr.Zero)
            {
                ActiveBackendName = BackendWpCursorShape;
                return true;
            }
        }
        catch
        {
            _cursorShapeDevice = IntPtr.Zero;
        }

        return false;
    }

    private bool ApplyWpCursorShape(MacCursorType cursor, uint pointerEnterSerial)
    {
        try
        {
            uint shape = WaylandProtocolExtensions.MapCursorToWpCursorShape(cursor);
            unsafe
            {
                WaylandNative.wl_argument* args = stackalloc WaylandNative.wl_argument[2];
                args[0].u = pointerEnterSerial;
                args[1].u = shape;
                WaylandNative.wl_proxy_marshal_array(
                    _cursorShapeDevice,
                    WpCursorShapeDeviceOpcodeSetShape,
                    args);
            }

            ActiveBackendName = BackendWpCursorShape;
            return true;
        }
        catch
        {
            return false;
        }
    }

    private bool ApplyWaylandCursorFallback(MacCursorType cursor, uint pointerEnterSerial, float dpiScale)
    {
        if (_waylandCursorUnavailable || _wlCompositor == IntPtr.Zero || _wlShm == IntPtr.Zero)
            return false;

        IntPtr oldThemeToDestroy = IntPtr.Zero;
        bool committedNewBuffer = false;

        try
        {
            if (_cursorSurface == IntPtr.Zero)
            {
                _cursorSurface = WaylandNative.CompositorCreateSurface(_wlCompositor);
                if (_cursorSurface == IntPtr.Zero)
                    return false;

                _cursorSurfaceSupportsBufferScale = QuerySupportsBufferScale(_cursorSurface);
            }

            int requestedScale = ComputeIntegerScale(dpiScale);
            int effectiveScale = _cursorSurfaceSupportsBufferScale ? requestedScale : 1;
            int baseSize = ResolveBaseCursorSize();
            string? themeName = ResolveCursorThemeName();

            if (_cursorTheme == IntPtr.Zero ||
                _loadedThemeScale != effectiveScale ||
                _loadedThemeBaseSize != baseSize ||
                !string.Equals(_loadedThemeName, themeName, StringComparison.Ordinal))
            {
                IntPtr newTheme = TryLoadCursorTheme(themeName, baseSize * effectiveScale, _wlShm);
                if (newTheme == IntPtr.Zero)
                {
                    if (_waylandCursorUnavailable || _cursorTheme == IntPtr.Zero)
                        return false;

                    // Keep using the previously loaded cursor theme if reloading at the new scale failed.
                    effectiveScale = Math.Max(1, _loadedThemeScale);
                }
                else
                {
                    oldThemeToDestroy = _cursorTheme;
                    _cursorTheme = newTheme;
                    _loadedThemeScale = effectiveScale;
                    _loadedThemeBaseSize = baseSize;
                    _loadedThemeName = themeName;
                    ActiveBackendName = BackendWaylandCursor;
                }
            }

            IReadOnlyList<string> candidateNames = WaylandProtocolExtensions.MapCursorToXCursorNames(cursor);
            IntPtr wlCursorPtr = TryResolveCursor(_cursorTheme, candidateNames);
            if (wlCursorPtr == IntPtr.Zero)
                return false;

            unsafe
            {
                WaylandNative.wl_cursor cursorData = *(WaylandNative.wl_cursor*)wlCursorPtr;
                if (cursorData.image_count == 0 || cursorData.images == IntPtr.Zero)
                    return false;

                IntPtr imagePtr = *(IntPtr*)cursorData.images;
                if (imagePtr == IntPtr.Zero)
                    return false;

                IntPtr buffer;
                try
                {
                    buffer = WaylandNative.wl_cursor_image_get_buffer(imagePtr);
                }
                catch (DllNotFoundException)
                {
                    _waylandCursorUnavailable = true;
                    return false;
                }
                catch (EntryPointNotFoundException)
                {
                    _waylandCursorUnavailable = true;
                    return false;
                }

                if (buffer == IntPtr.Zero)
                    return false;

                WaylandNative.wl_cursor_image image = *(WaylandNative.wl_cursor_image*)imagePtr;
                int scale = Math.Max(1, effectiveScale);
                int bufferWidth = Math.Max(1, (int)image.width);
                int bufferHeight = Math.Max(1, (int)image.height);
                int damageWidth = Math.Max(1, (bufferWidth + scale - 1) / scale);
                int damageHeight = Math.Max(1, (bufferHeight + scale - 1) / scale);
                int hotspotX = Math.Max(0, (int)image.hotspot_x) / scale;
                int hotspotY = Math.Max(0, (int)image.hotspot_y) / scale;

                WaylandNative.SurfaceAttach(_cursorSurface, buffer, 0, 0);
                if (_cursorSurfaceSupportsBufferScale)
                    WaylandNative.SurfaceSetBufferScale(_cursorSurface, scale);
                WaylandNative.SurfaceDamage(_cursorSurface, 0, 0, damageWidth, damageHeight);
                WaylandNative.SurfaceCommit(_cursorSurface);
                committedNewBuffer = true;

                PointerSetCursor(_wlPointer, pointerEnterSerial, _cursorSurface, hotspotX, hotspotY);
                ActiveBackendName = BackendWaylandCursor;
                return true;
            }
        }
        catch (DllNotFoundException)
        {
            _waylandCursorUnavailable = true;
            return false;
        }
        catch (EntryPointNotFoundException)
        {
            _waylandCursorUnavailable = true;
            return false;
        }
        catch
        {
            return false;
        }
        finally
        {
            if (oldThemeToDestroy != IntPtr.Zero)
            {
                if (!committedNewBuffer && _cursorSurface != IntPtr.Zero)
                {
                    // Detach any buffer belonging to oldThemeToDestroy before freeing its underlying SHM pool.
                    try
                    {
                        WaylandNative.SurfaceAttach(_cursorSurface, IntPtr.Zero, 0, 0);
                        WaylandNative.SurfaceCommit(_cursorSurface);
                    }
                    catch
                    {
                    }
                }

                try { WaylandNative.wl_cursor_theme_destroy(oldThemeToDestroy); } catch { }
            }
        }
    }

    private IntPtr TryLoadCursorTheme(string? themeName, int pixelSize, IntPtr wlShm)
    {
        int safeSize = MathHelper.Clamp(pixelSize, MinBaseCursorSize, MaxScaledCursorSize);
        try
        {
            IntPtr theme = WaylandNative.wl_cursor_theme_load(themeName, safeSize, wlShm);
            if (theme == IntPtr.Zero && themeName != null)
            {
                // Retry with the system default cursor theme if XCURSOR_THEME points to a missing theme.
                theme = WaylandNative.wl_cursor_theme_load(null, safeSize, wlShm);
            }

            return theme;
        }
        catch (DllNotFoundException)
        {
            _waylandCursorUnavailable = true;
            return IntPtr.Zero;
        }
        catch (EntryPointNotFoundException)
        {
            _waylandCursorUnavailable = true;
            return IntPtr.Zero;
        }
        catch (BadImageFormatException)
        {
            _waylandCursorUnavailable = true;
            return IntPtr.Zero;
        }
        catch
        {
            return IntPtr.Zero;
        }
    }

    private IntPtr TryResolveCursor(IntPtr theme, IReadOnlyList<string>? candidateNames)
    {
        try
        {
            if (candidateNames != null)
            {
                for (int i = 0; i < candidateNames.Count; i++)
                {
                    string name = candidateNames[i];
                    if (name == null || name.Length == 0)
                        continue;

                    IntPtr found = WaylandNative.wl_cursor_theme_get_cursor(theme, name);
                    if (found != IntPtr.Zero)
                        return found;
                }
            }

            IntPtr defaultCursor = WaylandNative.wl_cursor_theme_get_cursor(theme, "default");
            if (defaultCursor != IntPtr.Zero)
                return defaultCursor;

            return WaylandNative.wl_cursor_theme_get_cursor(theme, "left_ptr");
        }
        catch (DllNotFoundException)
        {
            _waylandCursorUnavailable = true;
            return IntPtr.Zero;
        }
        catch (EntryPointNotFoundException)
        {
            _waylandCursorUnavailable = true;
            return IntPtr.Zero;
        }
        catch
        {
            return IntPtr.Zero;
        }
    }

    private void DetachPointerInternal()
    {
        DestroyCursorShapeDevice();
        DestroyFallbackCursorResources();

        _wlPointer = IntPtr.Zero;
        _wlCompositor = IntPtr.Zero;
        _wlShm = IntPtr.Zero;
        ActiveBackendName = BackendNone;
    }

    private void DestroyCursorShapeDevice()
    {
        IntPtr device = _cursorShapeDevice;
        _cursorShapeDevice = IntPtr.Zero;

        if (device != IntPtr.Zero && PlatformInfo.IsLinux)
        {
            try
            {
                unsafe
                {
                    WaylandNative.wl_proxy_marshal_array(device, WpCursorShapeDeviceOpcodeDestroy, null);
                }

                WaylandNative.wl_proxy_destroy(device);
            }
            catch
            {
            }
        }
    }

    private void DestroyCursorShapeManager()
    {
        IntPtr manager = _cursorShapeManager;
        _cursorShapeManager = IntPtr.Zero;

        if (manager != IntPtr.Zero && PlatformInfo.IsLinux)
        {
            try
            {
                unsafe
                {
                    WaylandNative.wl_proxy_marshal_array(manager, WpCursorShapeManagerOpcodeDestroy, null);
                }

                WaylandNative.wl_proxy_destroy(manager);
            }
            catch
            {
            }
        }
    }

    private void DestroyFallbackCursorResources()
    {
        // Destroy cursor wl_surface before wl_cursor_theme so no surface references a freed cursor wl_buffer.
        IntPtr surface = _cursorSurface;
        _cursorSurface = IntPtr.Zero;
        _cursorSurfaceSupportsBufferScale = false;

        if (surface != IntPtr.Zero && PlatformInfo.IsLinux)
        {
            try { WaylandNative.SurfaceDestroy(surface); } catch { }
        }

        IntPtr theme = _cursorTheme;
        _cursorTheme = IntPtr.Zero;
        _loadedThemeScale = 0;
        _loadedThemeBaseSize = 0;
        _loadedThemeName = null;

        if (theme != IntPtr.Zero && PlatformInfo.IsLinux)
        {
            try { WaylandNative.wl_cursor_theme_destroy(theme); } catch { }
        }
    }

    private static unsafe void PointerSetCursor(IntPtr pointer, uint serial, IntPtr surface, int hotspotX, int hotspotY)
    {
        if (pointer == IntPtr.Zero)
            return;

        WaylandNative.wl_argument* args = stackalloc WaylandNative.wl_argument[4];
        args[0].u = serial;
        args[1].o = surface;
        args[2].i = hotspotX;
        args[3].i = hotspotY;
        WaylandNative.wl_proxy_marshal_array(pointer, WlPointerOpcodeSetCursor, args);
    }

    private static bool QuerySupportsBufferScale(IntPtr surface)
    {
        if (surface == IntPtr.Zero || !PlatformInfo.IsLinux)
            return false;

        try
        {
            return WaylandNative.wl_proxy_get_version(surface) >= 3u;
        }
        catch
        {
            return false;
        }
    }

    private static int ComputeIntegerScale(float dpiScale)
    {
        if (float.IsNaN(dpiScale) || float.IsInfinity(dpiScale) || dpiScale <= 1f)
            return 1;

        return MathHelper.Clamp((int)Math.Ceiling(dpiScale - 0.001f), 1, 4);
    }

    private static int ResolveBaseCursorSize()
    {
        string? rawSize = Environment.GetEnvironmentVariable("XCURSOR_SIZE");
        if (rawSize != null &&
            int.TryParse(rawSize.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out int parsed) &&
            parsed > 0)
        {
            return MathHelper.Clamp(parsed, MinBaseCursorSize, MaxBaseCursorSize);
        }

        return DefaultBaseCursorSize;
    }

    private static string? ResolveCursorThemeName()
    {
        string? themeName = Environment.GetEnvironmentVariable("XCURSOR_THEME");
        if (themeName == null || string.IsNullOrWhiteSpace(themeName))
            return null;

        return themeName.Trim();
    }
}
