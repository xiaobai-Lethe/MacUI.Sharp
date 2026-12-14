using System.Runtime.InteropServices;
using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Compatibility;
using MacUI.Sharp.Platform;
using MacUI.Sharp.Primitives;

namespace MacUI.Sharp.Linux;

/// <summary>
/// Tracks XInput2 smooth-scroll valuator axes (<c>XIScrollClass</c>) for Linux X11 windows,
/// establishing clean baselines across focus/enter/device-change boundaries, rejecting disconnect
/// spikes, normalizing raw valuator deltas into fractional wheel notches matching X11 Button 4/5/6/7
/// sign conventions, and flagging precision touchpad gestures.
/// Compatible with .NET Framework 4.8 and .NET 8-11 (including NativeAOT).
/// </summary>
public sealed class X11SmoothScrollTracker
{
    private const string LibXi = "libXi.so.6";
    private const string XInputExtensionName = "XInputExtension";

    private const int X11Success = 0;
    private const int XIAllDevices = 0;
    private const int XIMasterKeyboard = 2;
    private const int XISlaveKeyboard = 4;
    private const int XIScrollClass = 3;
    private const int XITouchClass = 8;
    private const int XIScrollTypeVertical = 1;
    private const int XIScrollTypeHorizontal = 2;
    private const int XIDependentTouch = 2;

    private const int MaxDiscoveredDevices = 256;
    private const int MaxClassesPerDevice = 256;
    private const double DefaultScrollIncrement = 15.0;
    private const double MinValidIncrement = 1e-9;
    private const double RawDeltaNoiseEpsilon = 1e-9;
    private const double NotchNoiseEpsilon = 1e-5;
    private const double MaxSpikeIncrementMultiplier = 50.0;
    private const float PrecisionTouchpadNotchThreshold = 0.95f;

    private static volatile bool s_xi2Unavailable;

#pragma warning disable CS0649 // Populated from unmanaged libXi structs
    [StructLayout(LayoutKind.Sequential)]
    private struct XIDeviceInfoNative
    {
        public int deviceid;
        public IntPtr name;
        public int use;
        public int attachment;
        public int enabled;
        public int num_classes;
        public IntPtr classes;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct XIAnyClassInfoNative
    {
        public int type;
        public int sourceid;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct XIScrollClassInfoNative
    {
        public int type;
        public int sourceid;
        public int number;
        public int scroll_type;
        public double increment;
        public int flags;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct XITouchClassInfoNative
    {
        public int type;
        public int sourceid;
        public int mode;
        public int num_touches;
    }
#pragma warning restore CS0649

    [DllImport(X11Native.LibX11, CharSet = CharSet.Ansi, EntryPoint = "XQueryExtension")]
    private static extern int XQueryExtensionNative(
        IntPtr display,
        string name,
        out int majorOpcodeReturn,
        out int firstEventReturn,
        out int firstErrorReturn);

    [DllImport(LibXi, EntryPoint = "XIQueryVersion")]
    private static extern int XIQueryVersionNative(
        IntPtr display,
        ref int majorVersionInOut,
        ref int minorVersionInOut);

    [DllImport(LibXi, EntryPoint = "XIQueryDevice")]
    private static extern IntPtr XIQueryDeviceNative(
        IntPtr display,
        int deviceId,
        out int numDevicesReturn);

    [DllImport(LibXi, EntryPoint = "XIFreeDeviceInfo")]
    private static extern void XIFreeDeviceInfoNative(IntPtr info);

    private readonly struct ValuatorKey : IEquatable<ValuatorKey>
    {
        public readonly int DeviceId;
        public readonly int ValuatorNumber;

        public ValuatorKey(int deviceId, int valuatorNumber)
        {
            DeviceId = deviceId;
            ValuatorNumber = valuatorNumber;
        }

        public bool Equals(ValuatorKey other) =>
            DeviceId == other.DeviceId && ValuatorNumber == other.ValuatorNumber;

        public override bool Equals(object? obj) =>
            obj is ValuatorKey other && Equals(other);

        public override int GetHashCode() =>
            unchecked((DeviceId * 397) ^ ValuatorNumber);
    }

    private sealed class ScrollValuatorState
    {
        public bool IsHorizontal;
        public double Increment;
        public bool IsTouchpad;
        public bool HasLastValue;
        public double LastValue;
    }

    private readonly struct DiscoveredScrollAxis
    {
        public readonly int DeviceId;
        public readonly int ValuatorNumber;
        public readonly bool IsHorizontal;
        public readonly double Increment;
        public readonly bool IsTouchpad;

        public DiscoveredScrollAxis(
            int deviceId,
            int valuatorNumber,
            bool isHorizontal,
            double increment,
            bool isTouchpad)
        {
            DeviceId = deviceId;
            ValuatorNumber = valuatorNumber;
            IsHorizontal = isHorizontal;
            Increment = increment;
            IsTouchpad = isTouchpad;
        }
    }

    private readonly object _sync = new();
    private readonly Dictionary<ValuatorKey, ScrollValuatorState> _valuators = new();

    /// <summary>
    /// Gets the number of currently registered XInput2 scroll valuator axes.
    /// </summary>
    public int RegisteredValuatorCount
    {
        get
        {
            lock (_sync)
            {
                return _valuators.Count;
            }
        }
    }

    /// <summary>
    /// Gets a value indicating whether at least one XInput2 scroll valuator axis is registered.
    /// </summary>
    public bool HasRegisteredAxes => RegisteredValuatorCount > 0;

    /// <summary>
    /// Registers or updates an XInput2 scroll valuator axis and resets its baseline history.
    /// </summary>
    /// <param name="deviceId">XInput2 device identifier.</param>
    /// <param name="valuatorNumber">Zero-based XInput2 valuator index on the device.</param>
    /// <param name="isHorizontal"><see langword="true"/> for horizontal scroll axes; <see langword="false"/> for vertical.</param>
    /// <param name="increment">Valuator delta corresponding to one discrete scroll notch (sign preserved).</param>
    /// <param name="isTouchpad"><see langword="true"/> when the backing input device is a touchpad/trackpad.</param>
    public void RegisterScrollValuator(
        int deviceId,
        int valuatorNumber,
        bool isHorizontal,
        double increment,
        bool isTouchpad)
    {
        if (deviceId < 0 || valuatorNumber < 0)
            return;

        double safeIncrement = SanitizeIncrement(increment);
        var key = new ValuatorKey(deviceId, valuatorNumber);

        lock (_sync)
        {
            _valuators[key] = new ScrollValuatorState
            {
                IsHorizontal = isHorizontal,
                Increment = safeIncrement,
                IsTouchpad = isTouchpad,
                HasLastValue = false,
                LastValue = 0.0
            };
        }
    }

    /// <summary>
    /// Returns <see langword="true"/> when a scroll valuator axis has been registered for the given device and valuator number.
    /// </summary>
    public bool HasRegisteredValuator(int deviceId, int valuatorNumber)
    {
        if (deviceId < 0 || valuatorNumber < 0)
            return false;

        lock (_sync)
        {
            return _valuators.ContainsKey(new ValuatorKey(deviceId, valuatorNumber));
        }
    }

    /// <summary>
    /// Removes all registered scroll valuator axes and resets all tracked history.
    /// </summary>
    public void Clear()
    {
        lock (_sync)
        {
            _valuators.Clear();
        }
    }

    /// <summary>
    /// Clears cached valuator baselines across all registered scroll axes without unregistering them.
    /// Call on <c>XI_Enter</c>, <c>XI_FocusIn</c>, and <c>XI_DeviceChanged</c> so the first motion sample
    /// after switching windows establishes a fresh baseline instead of emitting a large scroll jump.
    /// </summary>
    public void ResetValuatorHistory()
    {
        lock (_sync)
        {
            foreach (ScrollValuatorState state in _valuators.Values)
            {
                state.HasLastValue = false;
                state.LastValue = 0.0;
            }
        }
    }

    /// <summary>
    /// Clears cached valuator baselines for all scroll axes belonging to <paramref name="deviceId"/>.
    /// </summary>
    public void ResetValuatorHistory(int deviceId)
    {
        if (deviceId < 0)
            return;

        lock (_sync)
        {
            foreach (KeyValuePair<ValuatorKey, ScrollValuatorState> pair in _valuators)
            {
                if (pair.Key.DeviceId == deviceId)
                {
                    pair.Value.HasLastValue = false;
                    pair.Value.LastValue = 0.0;
                }
            }
        }
    }

    /// <summary>
    /// Processes an incoming XInput2 valuator sample and converts the incremental movement into
    /// <see cref="MacScrollEventArgs"/>-compatible horizontal/vertical wheel notches.
    /// </summary>
    /// <remarks>
    /// Matches X11 Button 4/5/6/7 and Wayland scroll sign conventions:
    /// positive vertical valuator delta (scroll down) yields negative <c>DeltaY</c>;
    /// negative vertical valuator delta (scroll up) yields positive <c>DeltaY</c>;
    /// positive horizontal valuator delta (scroll right) yields negative <c>DeltaX</c>;
    /// negative horizontal valuator delta (scroll left) yields positive <c>DeltaX</c>.
    /// </remarks>
    /// <param name="deviceId">XInput2 device identifier that reported the valuator sample.</param>
    /// <param name="valuatorNumber">Zero-based XInput2 valuator index.</param>
    /// <param name="rawValue">Raw floating-point valuator value reported by XInput2.</param>
    /// <returns>
    /// A tuple containing the normalized horizontal/vertical scroll notch deltas, whether the gesture
    /// should be treated as precision touchpad smooth scrolling, and whether a valid scroll delta was produced.
    /// </returns>
    public (float DeltaX, float DeltaY, bool IsPrecisionTouchpad, bool HasDelta) ProcessValuatorSample(
        int deviceId,
        int valuatorNumber,
        double rawValue)
    {
        if (deviceId < 0 || valuatorNumber < 0 || !IsFinite(rawValue))
            return (0f, 0f, false, false);

        lock (_sync)
        {
            if (!_valuators.TryGetValue(new ValuatorKey(deviceId, valuatorNumber), out ScrollValuatorState? state))
                return (0f, 0f, false, false);

            // First sample after registration or ResetValuatorHistory establishes the baseline cleanly.
            if (!state.HasLastValue)
            {
                state.LastValue = rawValue;
                state.HasLastValue = true;
                return (0f, 0f, false, false);
            }

            double delta = rawValue - state.LastValue;
            if (!IsFinite(delta))
            {
                state.LastValue = rawValue;
                state.HasLastValue = true;
                return (0f, 0f, false, false);
            }

            // Reject absurd disconnect or missed-window-switch jumps by resetting the baseline cleanly.
            double maxReasonableDelta = Math.Abs(state.Increment) * MaxSpikeIncrementMultiplier;
            if (Math.Abs(delta) > maxReasonableDelta)
            {
                state.LastValue = rawValue;
                state.HasLastValue = true;
                return (0f, 0f, false, false);
            }

            if (Math.Abs(delta) <= RawDeltaNoiseEpsilon)
                return (0f, 0f, false, false);

            double notchesDouble = -delta / state.Increment;
            if (!IsFinite(notchesDouble) || Math.Abs(notchesDouble) < NotchNoiseEpsilon)
                return (0f, 0f, false, false);

            float notches = (float)notchesDouble;
            if (!IsFinite(notches) || notches == 0f)
                return (0f, 0f, false, false);

            state.LastValue = rawValue;
            bool isPrecisionTouchpad = state.IsTouchpad || Math.Abs(notches) < PrecisionTouchpadNotchThreshold;

            return state.IsHorizontal
                ? (notches, 0f, isPrecisionTouchpad, true)
                : (0f, notches, isPrecisionTouchpad, true);
        }
    }

    /// <summary>
    /// Queries the live X11 server via XInput 2.1+ (<c>XIQueryVersion</c> / <c>XIQueryDevice</c>) and
    /// registers all enabled pointer <c>XIScrollClass</c> valuator axes on this tracker.
    /// Safely returns <see langword="false"/> without throwing on non-Linux hosts, null displays,
    /// missing <c>libXi.so.6</c>, or servers without XInput 2.1+ scroll classes.
    /// </summary>
    /// <param name="display">Native X11 <c>Display*</c> connection handle.</param>
    /// <returns><see langword="true"/> when at least one XInput2 scroll valuator axis was discovered and registered.</returns>
    public bool TryDiscoverXInput2ScrollAxes(IntPtr display)
    {
        if (!PlatformInfo.IsLinux || display == IntPtr.Zero || s_xi2Unavailable)
            return false;

        IntPtr deviceListPtr = IntPtr.Zero;
        try
        {
            if (XQueryExtensionNative(display, XInputExtensionName, out _, out _, out _) == 0)
                return false;

            int major = 2;
            int minor = 2;
            int versionStatus = XIQueryVersionNative(display, ref major, ref minor);
            if (versionStatus != X11Success || major < 2 || (major == 2 && minor < 1))
                return false;

            deviceListPtr = XIQueryDeviceNative(display, XIAllDevices, out int numDevices);
            if (deviceListPtr == IntPtr.Zero || numDevices <= 0)
                return false;

            int safeDeviceCount = Math.Min(numDevices, MaxDiscoveredDevices);
            var touchpadDeviceIds = new HashSet<int>();
            var discoveredAxes = new List<DiscoveredScrollAxis>(8);

            unsafe
            {
                XIDeviceInfoNative* devices = (XIDeviceInfoNative*)deviceListPtr;

                // Pass 1: Identify touchpad devices by name heuristics or dependent multi-touch class.
                for (int i = 0; i < safeDeviceCount; i++)
                {
                    XIDeviceInfoNative dev = devices[i];
                    if (dev.enabled == 0 || dev.use == XIMasterKeyboard || dev.use == XISlaveKeyboard)
                        continue;

                    bool isTouchpad = false;
                    if (dev.name != IntPtr.Zero)
                    {
                        string? devName = Marshal.PtrToStringAnsi(dev.name);
                        if (IsTouchpadDeviceName(devName))
                            isTouchpad = true;
                    }

                    if (!isTouchpad && dev.classes != IntPtr.Zero && dev.num_classes > 0)
                    {
                        IntPtr* classPtrs = (IntPtr*)dev.classes;
                        int classCount = Math.Min(dev.num_classes, MaxClassesPerDevice);
                        for (int c = 0; c < classCount; c++)
                        {
                            IntPtr classPtr = classPtrs[c];
                            if (classPtr == IntPtr.Zero)
                                continue;

                            XIAnyClassInfoNative anyClass = *(XIAnyClassInfoNative*)classPtr;
                            if (anyClass.type == XITouchClass)
                            {
                                XITouchClassInfoNative touchClass = *(XITouchClassInfoNative*)classPtr;
                                if (touchClass.mode == XIDependentTouch)
                                {
                                    isTouchpad = true;
                                    break;
                                }
                            }
                        }
                    }

                    if (isTouchpad)
                        touchpadDeviceIds.Add(dev.deviceid);
                }

                // Pass 2: Extract vertical and horizontal XIScrollClass valuators from enabled pointer devices.
                for (int i = 0; i < safeDeviceCount; i++)
                {
                    XIDeviceInfoNative dev = devices[i];
                    if (dev.enabled == 0 ||
                        dev.use == XIMasterKeyboard ||
                        dev.use == XISlaveKeyboard ||
                        dev.classes == IntPtr.Zero ||
                        dev.num_classes <= 0)
                    {
                        continue;
                    }

                    IntPtr* classPtrs = (IntPtr*)dev.classes;
                    int classCount = Math.Min(dev.num_classes, MaxClassesPerDevice);
                    for (int c = 0; c < classCount; c++)
                    {
                        IntPtr classPtr = classPtrs[c];
                        if (classPtr == IntPtr.Zero)
                            continue;

                        XIAnyClassInfoNative anyClass = *(XIAnyClassInfoNative*)classPtr;
                        if (anyClass.type != XIScrollClass)
                            continue;

                        XIScrollClassInfoNative scrollClass = *(XIScrollClassInfoNative*)classPtr;
                        if (scrollClass.number < 0)
                            continue;

                        bool isHorizontal;
                        if (scrollClass.scroll_type == XIScrollTypeVertical)
                            isHorizontal = false;
                        else if (scrollClass.scroll_type == XIScrollTypeHorizontal)
                            isHorizontal = true;
                        else
                            continue;

                        bool isTouchpad =
                            touchpadDeviceIds.Contains(dev.deviceid) ||
                            touchpadDeviceIds.Contains(scrollClass.sourceid);

                        discoveredAxes.Add(new DiscoveredScrollAxis(
                            dev.deviceid,
                            scrollClass.number,
                            isHorizontal,
                            SanitizeIncrement(scrollClass.increment),
                            isTouchpad));
                    }
                }
            }

            lock (_sync)
            {
                _valuators.Clear();
                for (int i = 0; i < discoveredAxes.Count; i++)
                {
                    DiscoveredScrollAxis axis = discoveredAxes[i];
                    _valuators[new ValuatorKey(axis.DeviceId, axis.ValuatorNumber)] = new ScrollValuatorState
                    {
                        IsHorizontal = axis.IsHorizontal,
                        Increment = axis.Increment,
                        IsTouchpad = axis.IsTouchpad,
                        HasLastValue = false,
                        LastValue = 0.0
                    };
                }
            }

            return discoveredAxes.Count > 0;
        }
        catch (DllNotFoundException)
        {
            s_xi2Unavailable = true;
            return false;
        }
        catch (EntryPointNotFoundException)
        {
            s_xi2Unavailable = true;
            return false;
        }
        catch (BadImageFormatException)
        {
            s_xi2Unavailable = true;
            return false;
        }
        catch
        {
            return false;
        }
        finally
        {
            if (deviceListPtr != IntPtr.Zero)
            {
                try { XIFreeDeviceInfoNative(deviceListPtr); } catch { }
            }
        }
    }

    private static double SanitizeIncrement(double increment) =>
        IsFinite(increment) && Math.Abs(increment) >= MinValidIncrement
            ? increment
            : DefaultScrollIncrement;

    private static bool IsFinite(double value) => !double.IsNaN(value) && !double.IsInfinity(value);

    private static bool IsFinite(float value) => !float.IsNaN(value) && !float.IsInfinity(value);

    private static bool IsTouchpadDeviceName(string? name)
    {
        if (name is null || name.Length == 0)
            return false;

        return name.IndexOf("touchpad", StringComparison.OrdinalIgnoreCase) >= 0 ||
               name.IndexOf("trackpad", StringComparison.OrdinalIgnoreCase) >= 0 ||
               name.IndexOf("synaptics", StringComparison.OrdinalIgnoreCase) >= 0 ||
               name.IndexOf("elan", StringComparison.OrdinalIgnoreCase) >= 0 ||
               name.IndexOf("bcm5974", StringComparison.OrdinalIgnoreCase) >= 0;
    }
}

/// <summary>
/// Provides DPI-aware Xcursor pixel size computation, freedesktop/Xcursor fallback theme name chains,
/// and HiDPI cursor loading via <c>libXcursor.so.1</c> with automatic fallback to core X11 font cursors.
/// Compatible with .NET Framework 4.8 and .NET 8-11 (including NativeAOT).
/// </summary>
public static class X11CursorThemeHelper
{
    private const string LibXcursor = "libXcursor.so.1";
    private const int DefaultBaseCursorSize = 24;
    private const int MinCursorPixelSize = 16;
    private const int MaxCursorPixelSize = 96;
    private const float MinDpiScale = 0.5f;
    private const float MaxDpiScale = 4.0f;

    private static volatile bool s_xcursorUnavailable;

    [DllImport(LibXcursor, EntryPoint = "XcursorSetDefaultSize")]
    private static extern int XcursorSetDefaultSizeNative(IntPtr display, int size);

    [DllImport(LibXcursor, EntryPoint = "XcursorGetDefaultSize")]
    private static extern int XcursorGetDefaultSizeNative(IntPtr display);

    [DllImport(LibXcursor, CharSet = CharSet.Ansi, EntryPoint = "XcursorLibraryLoadCursor")]
    private static extern IntPtr XcursorLibraryLoadCursorNative(IntPtr display, string file);

    /// <summary>
    /// Computes the HiDPI Xcursor pixel size for the specified <paramref name="dpiScale"/> and
    /// <paramref name="baseSize"/>, clamped cleanly to <c>[16..96]</c> pixels.
    /// </summary>
    /// <param name="dpiScale">Window DPI scale factor (non-finite or non-positive values default to <c>1.0</c>).</param>
    /// <param name="baseSize">Logical base cursor size in pixels at 1.0x scale (default <c>24</c>).</param>
    /// <returns>The clamped physical cursor pixel size in the range <c>[16..96]</c>.</returns>
    public static int ComputeCursorPixelSize(float dpiScale, int baseSize = DefaultBaseCursorSize)
    {
        int safeBaseSize = baseSize > 0 ? baseSize : DefaultBaseCursorSize;
        float clampedScale = float.IsNaN(dpiScale) || float.IsInfinity(dpiScale) || dpiScale <= 0f
            ? 1f
            : MathHelper.Clamp(dpiScale, MinDpiScale, MaxDpiScale);

        double scaled = Math.Round((double)safeBaseSize * clampedScale, MidpointRounding.AwayFromZero);
        if (scaled >= MaxCursorPixelSize)
            return MaxCursorPixelSize;

        return MathHelper.Clamp((int)scaled, MinCursorPixelSize, MaxCursorPixelSize);
    }

    /// <summary>
    /// Returns the ordered freedesktop / Xcursor theme name fallback chain for <paramref name="cursor"/>.
    /// </summary>
    public static IReadOnlyList<string> GetCursorThemeNames(MacCursorType cursor) =>
        WaylandProtocolExtensions.MapCursorToXCursorNames(cursor);

    /// <summary>
    /// Attempts to load a DPI-scaled themed X11 cursor via <c>libXcursor.so.1</c>
    /// (<c>XcursorSetDefaultSize</c> + <c>XcursorLibraryLoadCursor</c>) across the standard fallback
    /// theme name chain, transparently falling back to <see cref="X11Native.XCreateFontCursor"/>
    /// when <c>libXcursor.so.1</c> is unavailable or the theme lacks matching cursor assets.
    /// </summary>
    /// <param name="display">Native X11 <c>Display*</c> handle.</param>
    /// <param name="cursor">Logical <see cref="MacCursorType"/> to load.</param>
    /// <param name="dpiScale">Target display DPI scale factor.</param>
    /// <returns>A native X11 <c>Cursor</c> handle, or <see cref="IntPtr.Zero"/> when unavailable.</returns>
    public static IntPtr TryLoadHiDpiCursor(IntPtr display, MacCursorType cursor, float dpiScale)
    {
        if (!PlatformInfo.IsLinux || display == IntPtr.Zero)
            return IntPtr.Zero;

        int targetPixelSize = ComputeCursorPixelSize(dpiScale);

        if (!s_xcursorUnavailable)
        {
            try
            {
                if (XcursorGetDefaultSizeNative(display) != targetPixelSize)
                    XcursorSetDefaultSizeNative(display, targetPixelSize);

                IReadOnlyList<string> themeNames = GetCursorThemeNames(cursor);
                for (int i = 0; i < themeNames.Count; i++)
                {
                    string name = themeNames[i];
                    if (string.IsNullOrEmpty(name))
                        continue;

                    IntPtr themedCursor = XcursorLibraryLoadCursorNative(display, name);
                    if (themedCursor != IntPtr.Zero)
                        return themedCursor;
                }
            }
            catch (DllNotFoundException)
            {
                s_xcursorUnavailable = true;
            }
            catch (EntryPointNotFoundException)
            {
                s_xcursorUnavailable = true;
            }
            catch (BadImageFormatException)
            {
                s_xcursorUnavailable = true;
            }
            catch
            {
                // Fall through cleanly to XCreateFontCursor below.
            }
        }

        try
        {
            return X11Native.XCreateFontCursor(display, X11Native.MapCursorShape(cursor));
        }
        catch
        {
            return IntPtr.Zero;
        }
    }
}

/// <summary>
/// Resolves Group-0 Latin shortcut keysyms and standard Linux evdev/X11 hardware keycodes so
/// keyboard shortcuts (<c>Ctrl+C</c>, <c>Ctrl+V</c>, <c>Ctrl+X</c>, <c>Ctrl+Z</c>, <c>Ctrl+A</c>,
/// <c>Ctrl+S</c>, <c>Ctrl+F</c>, etc.) operate reliably across Cyrillic, Arabic, Greek, Hebrew,
/// and CJK keyboard layouts while preserving active Latin layouts (QWERTY, AZERTY, QWERTZ, Dvorak).
/// Compatible with .NET Framework 4.8 and .NET 8-11 (including NativeAOT).
/// </summary>
public static class X11KeyboardLayoutHelper
{
    [DllImport(X11Native.LibX11, EntryPoint = "XkbKeycodeToKeysym")]
    private static extern UIntPtr XkbKeycodeToKeysymNative(IntPtr display, byte keycode, int group, int level);

    /// <summary>
    /// Resolves the effective <see cref="MacKey"/> for an X11 key event. When <paramref name="modifiers"/>
    /// includes <see cref="MacKeyModifiers.Control"/> or <see cref="MacKeyModifiers.Meta"/> and
    /// <paramref name="activeKeysym"/> does not map to an ASCII Latin letter or digit (<c>A-Z</c>, <c>0-9</c>),
    /// falls back to <paramref name="group0Keysym"/> and finally to the standard Linux evdev/X11 US QWERTY
    /// hardware keycode mapping (<see cref="MapHardwareKeycodeToLatinKeysym"/>).
    /// </summary>
    /// <param name="hardwareKeycode">X11 hardware keycode (<c>evdev + 8</c>).</param>
    /// <param name="activeKeysym">Keysym resolved in the active keyboard layout group.</param>
    /// <param name="group0Keysym">Keysym resolved in XKB Group 0 (base Latin group), or <c>0</c> if unavailable.</param>
    /// <param name="modifiers">Active keyboard modifier flags.</param>
    /// <returns>The resolved <see cref="MacKey"/>.</returns>
    public static MacKey ResolveShortcutKey(
        uint hardwareKeycode,
        ulong activeKeysym,
        ulong group0Keysym,
        MacKeyModifiers modifiers)
    {
        bool isShortcutChord = (modifiers & (MacKeyModifiers.Control | MacKeyModifiers.Meta)) != 0;
        if (!isShortcutChord)
            return X11Native.MapKeySym(activeKeysym);

        // 1. Preserve active ASCII Latin letters/digits (respects QWERTY, AZERTY, QWERTZ, Dvorak, Colemak).
        if (IsAsciiLatinAlphaNumeric(activeKeysym))
            return X11Native.MapKeySym(activeKeysym);

        // 2. Prefer XKB Group-0 Latin letter/digit when active group is non-Latin (Cyrillic/Arabic/Greek/Hebrew/CJK).
        if (IsAsciiLatinAlphaNumeric(group0Keysym))
            return X11Native.MapKeySym(group0Keysym);

        // 3. Preserve non-alphanumeric functional/navigation/punctuation keys mapped by the active layout
        //    (e.g., Ctrl+Enter, Ctrl+Left, Ctrl+-, Dvorak Ctrl+.).
        MacKey activeKey = X11Native.MapKeySym(activeKeysym);
        if (activeKey != MacKey.Unknown)
            return activeKey;

        // 4. Fall back to Group-0 non-alphanumeric keysyms (e.g., Ctrl+[ on Cyrillic layouts where '[' maps to 'х').
        if (group0Keysym != 0UL)
        {
            MacKey group0Key = X11Native.MapKeySym(group0Keysym);
            if (group0Key != MacKey.Unknown)
                return group0Key;
        }

        // 5. Final fallback to standard Linux evdev/X11 hardware keycode US QWERTY Latin keysym
        //    (handles single-group Cyrillic/Arabic/Greek/Hebrew/CJK layouts where Group 0 itself is non-Latin).
        ulong hardwareLatinKeysym = MapHardwareKeycodeToLatinKeysym(hardwareKeycode);
        return hardwareLatinKeysym != 0UL
            ? X11Native.MapKeySym(hardwareLatinKeysym)
            : MacKey.Unknown;
    }

    /// <summary>
    /// Maps a standard Linux evdev/X11 hardware keycode (<c>evdev + 8</c>) to its corresponding
    /// unshifted US QWERTY Latin X11 keysym, covering digits (<c>10..19</c> for <c>1..0</c>),
    /// letters (<c>24..33</c> for <c>q..p</c>, <c>38..46</c> for <c>a..l</c>, <c>52..58</c> for <c>z..m</c>),
    /// and standard US punctuation keysyms. Returns <c>0</c> (<c>NoSymbol</c>) for unmapped keycodes.
    /// </summary>
    /// <param name="x11Keycode">X11 hardware keycode (<c>evdev + 8</c>).</param>
    /// <returns>The lowercase ASCII / X11 Latin keysym, or <c>0</c> when unmapped.</returns>
    public static ulong MapHardwareKeycodeToLatinKeysym(uint x11Keycode) => x11Keycode switch
    {
        // Number row: 1..0 (evdev KEY_1=2 .. KEY_0=11 -> X11 10..19)
        10u => '1',
        11u => '2',
        12u => '3',
        13u => '4',
        14u => '5',
        15u => '6',
        16u => '7',
        17u => '8',
        18u => '9',
        19u => '0',
        20u => X11Native.XK_minus,
        21u => X11Native.XK_equal,

        // Top alpha row: Q..P (evdev KEY_Q=16 .. KEY_P=25 -> X11 24..33)
        24u => 'q',
        25u => 'w',
        26u => 'e',
        27u => 'r',
        28u => 't',
        29u => 'y',
        30u => 'u',
        31u => 'i',
        32u => 'o',
        33u => 'p',
        34u => X11Native.XK_bracketleft,
        35u => X11Native.XK_bracketright,

        // Home alpha row: A..L (evdev KEY_A=30 .. KEY_L=38 -> X11 38..46)
        38u => 'a',
        39u => 's',
        40u => 'd',
        41u => 'f',
        42u => 'g',
        43u => 'h',
        44u => 'j',
        45u => 'k',
        46u => 'l',
        47u => X11Native.XK_semicolon,
        48u => X11Native.XK_apostrophe,
        49u => X11Native.XK_grave,
        51u => X11Native.XK_backslash,

        // Bottom alpha row: Z..M (evdev KEY_Z=44 .. KEY_M=50 -> X11 52..58)
        52u => 'z',
        53u => 'x',
        54u => 'c',
        55u => 'v',
        56u => 'b',
        57u => 'n',
        58u => 'm',
        59u => X11Native.XK_comma,
        60u => X11Native.XK_period,
        61u => X11Native.XK_slash,

        _ => 0UL
    };

    /// <summary>
    /// Safely queries the XKB Group-0 level-0 keysym for <paramref name="hardwareKeycode"/> via
    /// <c>XkbKeycodeToKeysym</c> on live Linux X11 connections. Returns <c>0</c> on non-Linux hosts,
    /// null displays, out-of-range keycodes, or XKB lookup failures.
    /// </summary>
    public static ulong TryQueryGroup0Keysym(IntPtr display, uint hardwareKeycode)
    {
        if (!PlatformInfo.IsLinux || display == IntPtr.Zero || hardwareKeycode == 0u || hardwareKeycode > byte.MaxValue)
            return 0UL;

        try
        {
            return XkbKeycodeToKeysymNative(display, (byte)hardwareKeycode, group: 0, level: 0).ToUInt64();
        }
        catch
        {
            return 0UL;
        }
    }

    private static bool IsAsciiLatinAlphaNumeric(ulong keySym) =>
        (keySym >= 'a' && keySym <= 'z') ||
        (keySym >= 'A' && keySym <= 'Z') ||
        (keySym >= '0' && keySym <= '9');
}
