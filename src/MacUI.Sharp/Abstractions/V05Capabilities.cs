using MacUI.Sharp.Primitives;
using MacUI.Sharp.Theme;

namespace MacUI.Sharp.Abstractions;

/// <summary>
/// Well-known format identifiers used by <see cref="MacDataObject"/> for rich clipboard
/// and in-app / cross-process drag-and-drop operations.
/// </summary>
public static class MacDataFormats
{
    public const string Text = "text/plain";
    public const string Html = "text/html";
    public const string Rtf = "text/rtf";
    public const string ImagePng = "image/png";
    public const string Files = "application/x-macui-files";
}

/// <summary>
/// Allowed or resulting effects for in-app and OS drag-and-drop operations.
/// </summary>
[Flags]
public enum MacDragDropEffects
{
    None = 0,
    Copy = 1 << 0,
    Move = 1 << 1,
    Link = 1 << 2,
    All = Copy | Move | Link
}

/// <summary>
/// Multi-format payload container shared across rich clipboard operations, in-app drag-and-drop,
/// and cross-process OS drag-and-drop (Win32 OLE / Linux Xdnd).
/// </summary>
public sealed class MacDataObject
{
    private readonly Dictionary<string, object> _formats = new(StringComparer.OrdinalIgnoreCase);

    public string? Text
    {
        get => GetData(MacDataFormats.Text) as string;
        set
        {
            if (value == null)
                _formats.Remove(MacDataFormats.Text);
            else
                _formats[MacDataFormats.Text] = value;
        }
    }

    public string? Html
    {
        get => GetData(MacDataFormats.Html) as string;
        set
        {
            if (value == null)
                _formats.Remove(MacDataFormats.Html);
            else
                _formats[MacDataFormats.Html] = value;
        }
    }

    public string? Rtf
    {
        get => GetData(MacDataFormats.Rtf) as string;
        set
        {
            if (value == null)
                _formats.Remove(MacDataFormats.Rtf);
            else
                _formats[MacDataFormats.Rtf] = value;
        }
    }

    public MacImageSource? Image
    {
        get => GetData(MacDataFormats.ImagePng) as MacImageSource;
        set
        {
            if (value == null)
                _formats.Remove(MacDataFormats.ImagePng);
            else
                _formats[MacDataFormats.ImagePng] = value;
        }
    }

    public IReadOnlyList<string>? Files
    {
        get => GetData(MacDataFormats.Files) as IReadOnlyList<string>;
        set
        {
            if (value == null || value.Count == 0)
            {
                _formats.Remove(MacDataFormats.Files);
            }
            else
            {
                var copy = new List<string>(value.Count);
                for (int i = 0; i < value.Count; i++)
                {
                    if (!string.IsNullOrWhiteSpace(value[i]))
                        copy.Add(value[i]);
                }

                if (copy.Count == 0)
                    _formats.Remove(MacDataFormats.Files);
                else
                    _formats[MacDataFormats.Files] = copy;
            }
        }
    }

    public bool IsEmpty => _formats.Count == 0;

    public IReadOnlyCollection<string> Formats => _formats.Keys;

    public void SetData(string format, object? value)
    {
        if (string.IsNullOrWhiteSpace(format))
            throw new ArgumentException("Format cannot be null or whitespace.", nameof(format));

        if (value == null)
            _formats.Remove(format);
        else
            _formats[format] = value;
    }

    public object? GetData(string format)
    {
        if (string.IsNullOrWhiteSpace(format))
            return null;

        return _formats.TryGetValue(format, out object? value) ? value : null;
    }

    public T? GetData<T>(string format)
    {
        object? raw = GetData(format);
        return raw is T typed ? typed : default;
    }

    public bool ContainsFormat(string format) =>
        !string.IsNullOrWhiteSpace(format) && _formats.ContainsKey(format);

    public MacDataObject Clone()
    {
        var clone = new MacDataObject();
        foreach (KeyValuePair<string, object> kvp in _formats)
        {
            if (kvp.Value is byte[] bytes)
            {
                var copy = new byte[bytes.Length];
                Buffer.BlockCopy(bytes, 0, copy, 0, bytes.Length);
                clone._formats[kvp.Key] = copy;
            }
            else if (kvp.Value is IReadOnlyList<string> list &&
                     string.Equals(kvp.Key, MacDataFormats.Files, StringComparison.OrdinalIgnoreCase))
            {
                clone.Files = list;
            }
            else
            {
                clone._formats[kvp.Key] = kvp.Value;
            }
        }

        return clone;
    }

    public static MacDataObject FromText(string text) => new() { Text = text ?? string.Empty };

    public static MacDataObject FromFiles(IEnumerable<string> paths)
    {
        var list = new List<string>();
        if (paths != null)
        {
            foreach (string p in paths)
            {
                if (!string.IsNullOrWhiteSpace(p))
                    list.Add(p);
            }
        }

        return new MacDataObject { Files = list };
    }

    public static MacDataObject FromImage(MacImageSource image) => new() { Image = image };
}

/// <summary>
/// Event arguments passed to <c>MacElement.OnDragEnter</c>, <c>OnDragOver</c>, <c>OnDragLeave</c>, and <c>OnDrop</c>.
/// </summary>
public sealed class MacDragEventArgs
{
    public MacDragEventArgs(
        MacPoint position,
        MacDataObject data,
        MacDragDropEffects allowedEffects = MacDragDropEffects.All,
        MacKeyModifiers modifiers = MacKeyModifiers.None,
        object? sourceElement = null,
        bool isExternalOsDrag = false)
    {
        Position = position;
        Data = data ?? throw new ArgumentNullException(nameof(data));
        AllowedEffects = allowedEffects;
        Modifiers = modifiers;
        SourceElement = sourceElement;
        IsExternalOsDrag = isExternalOsDrag;
        Effects = MacDragDropEffects.None;
    }

    public MacPoint Position { get; }
    public MacDataObject Data { get; }
    public MacDragDropEffects AllowedEffects { get; }
    public MacDragDropEffects Effects { get; set; }
    public MacKeyModifiers Modifiers { get; }
    public object? SourceElement { get; }
    public bool IsExternalOsDrag { get; }
    public bool Handled { get; set; }
}

/// <summary>
/// Extended clipboard capability supporting rich multi-format payloads (images, HTML, file lists, custom MIME bytes)
/// while preserving full backward compatibility with <see cref="IMacClipboard"/>.
/// </summary>
public interface IRichClipboard : IMacClipboard
{
    MacDataObject? GetDataObject();
    void SetDataObject(MacDataObject data);
    MacImageSource? GetImage();
    void SetImage(MacImageSource image);
    IReadOnlyList<string>? GetFiles();
    void SetFiles(IEnumerable<string> paths);
    string? GetHtml();
    void SetHtml(string html, string? plainTextFallback = null);
    bool ContainsImage();
    bool ContainsFiles();
    bool ContainsHtml();
}

/// <summary>
/// Optional platform window capability supporting live OS drag-over feedback (OLE <c>IDropTarget</c> / X11 Xdnd)
/// and outbound OS drag initiation (<c>DoDragDrop</c> / Xdnd source).
/// </summary>
public interface IOsDragDropCapability
{
    event Action<MacDragEventArgs>? OsDragEntered;
    event Action<MacDragEventArgs>? OsDragOver;
    event Action? OsDragLeft;
    event Action<MacDragEventArgs>? OsDropped;

    MacDragDropEffects StartOsDrag(MacDataObject data, MacDragDropEffects allowedEffects);
}

/// <summary>
/// Optional platform window capability for syncing native dark titlebar hints without reflection (NativeAOT-safe).
/// </summary>
public interface IWindowTitleBarThemeCapability
{
    void SetDarkTitleBarHint(bool isDark);
}

/// <summary>
/// Optional platform window capability allowing <c>MacWindowRoot</c> to refresh native IME composition window
/// visibility immediately when focus moves between inline and non-inline controls within the same HWND.
/// </summary>
public interface IImeCompositionRefreshCapability
{
    void RefreshImeCompositionMode();
}

/// <summary>
/// Optional platform window capability exposing full window geometry, fullscreen, topmost, taskbar visibility,
/// opacity, click-through, window chrome button constraints, and startup OS theme detection.
/// </summary>
public interface IAdvancedWindowCapability
{
    MacPoint Position { get; set; }
    void Resize(double logicalWidth, double logicalHeight);
    void Hide();
    void Activate();
    void Restore();

    bool IsFullscreen { get; }
    void SetFullscreen(bool fullscreen);

    bool TopMost { get; set; }
    bool ShowInTaskbar { get; set; }
    float WindowOpacity { get; set; }
    bool ClickThrough { get; set; }
    bool CanMinimize { get; set; }
    bool CanMaximize { get; set; }

    MacThemeMode QueryCurrentSystemThemeMode();
}

/// <summary>
/// Controls how a top-level desktop window flashes in the taskbar or title bar to request user attention.
/// </summary>
public enum MacWindowFlashMode
{
    Stop = 0,
    Caption = 1,
    Tray = 2,
    All = 3,
    UntilForeground = 4
}

/// <summary>
/// Optional platform window capability exposing taskbar overlay badges and user-attention flashing
/// (for example Windows <c>ITaskbarList3::SetOverlayIcon</c> and <c>FlashWindowEx</c>).
/// </summary>
public interface IWindowAttentionCapability
{
    void FlashWindow(MacWindowFlashMode mode = MacWindowFlashMode.UntilForeground, int count = 3);
    void SetTaskbarOverlayIcon(MacImageSource? badgeIcon, string? description = null);
}

/// <summary>
/// Optional platform window capability exposing dynamic runtime maximum window size constraints in logical DIPs.
/// A value of <c>0</c> indicates no upper constraint along that axis.
/// </summary>
public interface IWindowSizeConstraintsCapability
{
    int MaxWidth { get; set; }
    int MaxHeight { get; set; }
}

/// <summary>
/// Immutable descriptor of a physical desktop display monitor.
/// </summary>
public sealed class MacScreenInfo
{
    public MacScreenInfo(
        string deviceName,
        MacRect bounds,
        MacRect workingArea,
        float dpiScale = 1f,
        int refreshRateHz = 60,
        bool isPrimary = false)
    {
        DeviceName = deviceName ?? string.Empty;
        Bounds = bounds;
        WorkingArea = workingArea;
        DpiScale = dpiScale > 0f && !float.IsNaN(dpiScale) && !float.IsInfinity(dpiScale) ? dpiScale : 1f;
        RefreshRateHz = refreshRateHz > 0 ? refreshRateHz : 60;
        IsPrimary = isPrimary;
    }

    public string DeviceName { get; }
    /// <summary>Full monitor bounds in virtual desktop pixels.</summary>
    public MacRect Bounds { get; }
    /// <summary>Usable monitor work area (excluding taskbar/dock) in virtual desktop pixels.</summary>
    public MacRect WorkingArea { get; }
    public float DpiScale { get; }
    public int RefreshRateHz { get; }
    public bool IsPrimary { get; }

    /// <summary>Logical DIP size computed from <see cref="Bounds"/> divided by <see cref="DpiScale"/>.</summary>
    public MacSize LogicalSize => new(Bounds.Width / DpiScale, Bounds.Height / DpiScale);
}

/// <summary>
/// Platform-native multi-monitor discovery provider implemented by Win32 and Linux backends.
/// </summary>
public interface IMacScreenProvider
{
    IReadOnlyList<MacScreenInfo> GetAllScreens();
    MacScreenInfo? GetScreenFromWindow(IntPtr nativeHandle);
    MacScreenInfo? GetScreenFromPoint(MacPoint screenPoint);
}

/// <summary>
/// Cross-platform multi-monitor discovery API (<see cref="AllScreens"/>, <see cref="PrimaryScreen"/>,
/// <see cref="FromWindow"/>, <see cref="FromPoint"/>).
/// </summary>
public static class MacScreen
{
    private static readonly object Sync = new();
    private static IMacScreenProvider? _provider;

    public static void RegisterProvider(IMacScreenProvider? provider)
    {
        lock (Sync)
            _provider = provider;
    }

    public static IReadOnlyList<MacScreenInfo> AllScreens
    {
        get
        {
            IMacScreenProvider? provider;
            lock (Sync)
                provider = _provider;

            if (provider != null)
            {
                try
                {
                    IReadOnlyList<MacScreenInfo> screens = provider.GetAllScreens();
                    if (screens != null && screens.Count > 0)
                        return screens;
                }
                catch
                {
                    // Fall through to safe headless default.
                }
            }

            return new[]
            {
                new MacScreenInfo("Primary", new MacRect(0f, 0f, 1920f, 1080f), new MacRect(0f, 0f, 1920f, 1040f), 1f, 60, true)
            };
        }
    }

    public static MacScreenInfo PrimaryScreen
    {
        get
        {
            IReadOnlyList<MacScreenInfo> screens = AllScreens;
            for (int i = 0; i < screens.Count; i++)
            {
                if (screens[i].IsPrimary)
                    return screens[i];
            }

            return screens[0];
        }
    }

    public static MacScreenInfo FromWindow(IPlatformWindow? window) =>
        window != null ? FromHandle(window.NativeHandle) : PrimaryScreen;

    public static MacScreenInfo FromHandle(IntPtr nativeHandle)
    {
        IMacScreenProvider? provider;
        lock (Sync)
            provider = _provider;

        if (provider != null && nativeHandle != IntPtr.Zero)
        {
            try
            {
                MacScreenInfo? screen = provider.GetScreenFromWindow(nativeHandle);
                if (screen != null)
                    return screen;
            }
            catch
            {
                // Fall back to primary screen.
            }
        }

        return PrimaryScreen;
    }

    public static MacScreenInfo FromPoint(MacPoint screenPoint)
    {
        IMacScreenProvider? provider;
        lock (Sync)
            provider = _provider;

        if (provider != null)
        {
            try
            {
                MacScreenInfo? screen = provider.GetScreenFromPoint(screenPoint);
                if (screen != null)
                    return screen;
            }
            catch
            {
                // Fall back to bounds lookup below.
            }
        }

        IReadOnlyList<MacScreenInfo> screens = AllScreens;
        for (int i = 0; i < screens.Count; i++)
        {
            if (screens[i].Bounds.Contains(screenPoint))
                return screens[i];
        }

        return PrimaryScreen;
    }
}

/// <summary>
/// Borderless OS-level floating popup window capable of rendering context menus, dropdowns, and tooltips
/// outside the owner window's client bounds without clipping.
/// </summary>
public interface IOsPopupWindow : IDisposable
{
    MacRect BoundsRelativeToOwner { get; }
    bool IsVisible { get; }
    void UpdateBounds(MacRect dipBoundsRelativeToOwner);
    void Show();
    void Hide();
    void Invalidate();

    event Action<IMacCanvas, MacSize, float>? RenderFrame;
    event Action<MacPointerEventArgs>? PointerMoved;
    event Action<MacPointerEventArgs>? PointerPressed;
    event Action<MacPointerEventArgs>? PointerReleased;
    event Action<MacScrollEventArgs>? ScrollWheel;
    event Action? PointerExited;
    event Action? DismissRequested;
}

/// <summary>
/// Optional platform window capability for creating OS top-level popup windows owned by a desktop window.
/// </summary>
public interface IOsPopupHostCapability
{
    bool SupportsOsTopLevelPopups { get; }
    IOsPopupWindow? CreateOsPopup(MacRect dipBoundsRelativeToOwner);
}

/// <summary>
/// Horizontal alignment within an element's arranged layout slot.
/// </summary>
public enum MacLayoutHorizontalAlignment
{
    Stretch = 0,
    Left = 1,
    Center = 2,
    Right = 3
}

/// <summary>
/// Vertical alignment within an element's arranged layout slot.
/// </summary>
public enum MacLayoutVerticalAlignment
{
    Stretch = 0,
    Top = 1,
    Center = 2,
    Bottom = 3
}

/// <summary>
/// Lightweight 2D affine render transform applied around an element's <c>RenderTransformOrigin</c>
/// with exact inverse point mapping for pointer hit-testing.
/// </summary>
public readonly struct MacTransform2D : IEquatable<MacTransform2D>
{
    public static MacTransform2D Identity => new(0f, 0f, 1f, 1f, 0f);

    public MacTransform2D(
        float translateX = 0f,
        float translateY = 0f,
        float scaleX = 1f,
        float scaleY = 1f,
        float rotationDegrees = 0f)
    {
        TranslateX = float.IsNaN(translateX) || float.IsInfinity(translateX) ? 0f : translateX;
        TranslateY = float.IsNaN(translateY) || float.IsInfinity(translateY) ? 0f : translateY;
        ScaleX = float.IsNaN(scaleX) || float.IsInfinity(scaleX) ? 1f : scaleX;
        ScaleY = float.IsNaN(scaleY) || float.IsInfinity(scaleY) ? 1f : scaleY;
        RotationDegrees = float.IsNaN(rotationDegrees) || float.IsInfinity(rotationDegrees) ? 0f : rotationDegrees;
    }

    public float TranslateX { get; }
    public float TranslateY { get; }
    public float ScaleX { get; }
    public float ScaleY { get; }
    public float RotationDegrees { get; }

    public bool IsIdentity =>
        Math.Abs(TranslateX) < 0.0001f &&
        Math.Abs(TranslateY) < 0.0001f &&
        Math.Abs(ScaleX - 1f) < 0.0001f &&
        Math.Abs(ScaleY - 1f) < 0.0001f &&
        Math.Abs(RotationDegrees) < 0.0001f;

    public static MacTransform2D FromTranslation(float dx, float dy) => new(dx, dy, 1f, 1f, 0f);
    public static MacTransform2D FromScale(float sx, float sy) => new(0f, 0f, sx, sy, 0f);
    public static MacTransform2D FromScale(float uniformScale) => new(0f, 0f, uniformScale, uniformScale, 0f);
    public static MacTransform2D FromRotation(float degrees) => new(0f, 0f, 1f, 1f, degrees);

    /// <summary>
    /// Applies this transform onto <paramref name="canvas"/> around the specified <paramref name="origin"/>
    /// in window coordinates (<c>T(origin + translate) * R(deg) * S(sx, sy) * T(-origin)</c>).
    /// </summary>
    public void ApplyToCanvas(IMacCanvas canvas, MacPoint origin)
    {
        if (canvas == null || IsIdentity)
            return;

        canvas.Translate(origin.X + TranslateX, origin.Y + TranslateY);
        if (Math.Abs(RotationDegrees) >= 0.0001f)
            canvas.Rotate(RotationDegrees);
        if (Math.Abs(ScaleX - 1f) >= 0.0001f || Math.Abs(ScaleY - 1f) >= 0.0001f)
            canvas.Scale(ScaleX, ScaleY);
        canvas.Translate(-origin.X, -origin.Y);
    }

    public MacPoint TransformPoint(MacPoint point, MacPoint origin)
    {
        if (IsIdentity)
            return point;

        double lx = (point.X - origin.X) * ScaleX;
        double ly = (point.Y - origin.Y) * ScaleY;
        double rad = RotationDegrees * (Math.PI / 180.0);
        double cos = Math.Cos(rad);
        double sin = Math.Sin(rad);
        double rx = lx * cos - ly * sin;
        double ry = lx * sin + ly * cos;
        return new MacPoint((float)(rx + origin.X + TranslateX), (float)(ry + origin.Y + TranslateY));
    }

    public bool TryInverseTransformPoint(MacPoint point, MacPoint origin, out MacPoint result)
    {
        if (IsIdentity)
        {
            result = point;
            return true;
        }

        if (Math.Abs(ScaleX) < 1e-6f || Math.Abs(ScaleY) < 1e-6f)
        {
            result = point;
            return false;
        }

        double dx = point.X - origin.X - TranslateX;
        double dy = point.Y - origin.Y - TranslateY;
        double rad = -RotationDegrees * (Math.PI / 180.0);
        double cos = Math.Cos(rad);
        double sin = Math.Sin(rad);
        double ux = (dx * cos - dy * sin) / ScaleX;
        double uy = (dx * sin + dy * cos) / ScaleY;
        result = new MacPoint((float)(ux + origin.X), (float)(uy + origin.Y));
        return true;
    }

    public bool Equals(MacTransform2D other) =>
        TranslateX.Equals(other.TranslateX) &&
        TranslateY.Equals(other.TranslateY) &&
        ScaleX.Equals(other.ScaleX) &&
        ScaleY.Equals(other.ScaleY) &&
        RotationDegrees.Equals(other.RotationDegrees);

    public override bool Equals(object? obj) => obj is MacTransform2D other && Equals(other);

    public override int GetHashCode()
    {
        unchecked
        {
            int hash = 17;
            hash = (hash * 31) + TranslateX.GetHashCode();
            hash = (hash * 31) + TranslateY.GetHashCode();
            hash = (hash * 31) + ScaleX.GetHashCode();
            hash = (hash * 31) + ScaleY.GetHashCode();
            hash = (hash * 31) + RotationDegrees.GetHashCode();
            return hash;
        }
    }

    public static bool operator ==(MacTransform2D left, MacTransform2D right) => left.Equals(right);
    public static bool operator !=(MacTransform2D left, MacTransform2D right) => !left.Equals(right);
}

/// <summary>
/// Reflection-free, NativeAOT-safe registry for platform windowing host factories
/// populated via <c>[ModuleInitializer]</c> (on .NET 8+) or explicit <c>UseWin32()</c> / <c>UseLinux()</c> calls.
/// </summary>
public static class MacPlatformRegistry
{
    private static readonly object Sync = new();
    private static Func<IPlatformHost>? _win32Factory;
    private static Func<IPlatformHost>? _linuxFactory;

    public static void RegisterWin32HostFactory(Func<IPlatformHost> factory)
    {
        if (factory == null) throw new ArgumentNullException(nameof(factory));
        lock (Sync)
            _win32Factory = factory;
    }

    public static void RegisterLinuxHostFactory(Func<IPlatformHost> factory)
    {
        if (factory == null) throw new ArgumentNullException(nameof(factory));
        lock (Sync)
            _linuxFactory = factory;
    }

    public static IPlatformHost? TryCreateWin32Host()
    {
        Func<IPlatformHost>? factory;
        lock (Sync)
            factory = _win32Factory;
        return factory?.Invoke();
    }

    public static IPlatformHost? TryCreateLinuxHost()
    {
        Func<IPlatformHost>? factory;
        lock (Sync)
            factory = _linuxFactory;
        return factory?.Invoke();
    }
}
