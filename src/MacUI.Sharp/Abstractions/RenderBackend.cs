using MacUI.Sharp.Primitives;
using MacUI.Sharp.Theme;

namespace MacUI.Sharp.Abstractions;

/// <summary>
/// Supported GPU and CPU rendering backends.
/// </summary>
public enum RenderBackendType
{
    Auto = 0,
    AngleEgl = 1,
    Wgl = 2,
    Glx = 3,
    Egl = 4,
    Vulkan = 5,
    Software = 6,
    WaylandEgl = 7,
    WaylandShm = 8
}

public enum MacWindowState
{
    Normal = 0,
    Minimized = 1,
    Maximized = 2,
    Fullscreen = 3
}

public enum MacHitTestResult
{
    Client = 0,
    Caption = 1,
    ResizeLeft = 2,
    ResizeRight = 3,
    ResizeTop = 4,
    ResizeBottom = 5,
    ResizeTopLeft = 6,
    ResizeTopRight = 7,
    ResizeBottomLeft = 8,
    ResizeBottomRight = 9,
    /// <summary>
    /// Window maximize / zoom button (<c>HTMAXBUTTON</c> on Windows 11 enabling native Snap Layouts flyout).
    /// </summary>
    MaximizeButton = 10
}

public sealed class MacWindowOptions
{
    public string Title { get; set; } = "MacUI.Sharp";
    public int Width { get; set; } = 1120;
    public int Height { get; set; } = 740;
    public int MinWidth { get; set; } = 640;
    public int MinHeight { get; set; } = 420;

    /// <summary>
    /// Optional maximum logical window width in DIP (<c>0</c> = unconstrained).
    /// </summary>
    public int MaxWidth { get; set; }

    /// <summary>
    /// Optional maximum logical window height in DIP (<c>0</c> = unconstrained).
    /// </summary>
    public int MaxHeight { get; set; }
    public bool BorderlessCustomChrome { get; set; } = true;
    public bool Resizable { get; set; } = true;
    public bool StartCentered { get; set; } = true;
    public int TitleBarHeight { get; set; } = 52;

    /// <summary>
    /// Configures animated window minimize/restore transition effects (Genie / Scale) and mesh quality.
    /// </summary>
    public MacWindowTransitionOptions TransitionOptions { get; set; } = new();

    /// <summary>
    /// Optional window icon displayed in the OS taskbar, window switcher, and native title bar.
    /// </summary>
    public MacImageSource? Icon { get; set; }

    /// <summary>
    /// Optional OS-level translucent window backdrop material (e.g. Windows 11 Mica/Acrylic or Linux blur).
    /// </summary>
    public MacWindowBackdropType Backdrop { get; set; } = MacWindowBackdropType.None;

    /// <summary>
    /// Optional native handle (<c>HWND</c> on Windows, X11 <c>Window</c> on Linux) of the owner window.
    /// When set, the OS keeps this window ordered above its owner.
    /// </summary>
    public IntPtr OwnerHandle { get; set; }

    /// <summary>
    /// When <see langword="true"/> and <see cref="OwnerHandle"/> is specified, disables native input on the
    /// owner window (Win32 <c>EnableWindow</c> / X11 <c>_NET_WM_STATE_MODAL</c>) until this window closes.
    /// </summary>
    public bool IsModal { get; set; }

    /// <summary>Keeps this window above normal non-topmost desktop windows.</summary>
    public bool TopMost { get; set; }

    /// <summary>Controls whether the window displays an entry in the OS taskbar / panel (default <see langword="true"/>).</summary>
    public bool ShowInTaskbar { get; set; } = true;

    /// <summary>Allows minimizing this window (default <see langword="true"/>).</summary>
    public bool CanMinimize { get; set; } = true;

    /// <summary>Allows maximizing this window (default <see langword="true"/>).</summary>
    public bool CanMaximize { get; set; } = true;

    /// <summary>Initial overall window opacity in <c>[0.0..1.0]</c> (default <c>1.0</c>).</summary>
    public float WindowOpacity { get; set; } = 1f;

    /// <summary>When <see langword="true"/>, pointer events pass through this window to underlying windows.</summary>
    public bool ClickThrough { get; set; }

    /// <summary>Launches the window directly in borderless monitor fullscreen mode.</summary>
    public bool StartFullscreen { get; set; }

    /// <summary>Optional initial virtual screen coordinates in logical DIPs (overrides <see cref="StartCentered"/> when set).</summary>
    public MacPoint? InitialPosition { get; set; }
}

public sealed class MacPlatformOptions
{
    /// <summary>
    /// Ordered list of rendering backends to try. When empty, platform defaults apply
    /// (Windows: AngleEgl -> Wgl -> Software; Linux: Egl -> Glx -> Software).
    /// </summary>
    public IReadOnlyList<RenderBackendType> PreferredBackends { get; set; } = Array.Empty<RenderBackendType>();

    /// <summary>
    /// Enables probing Vulkan before falling back to Software when listed or auto-selected.
    /// </summary>
    public bool EnableVulkan { get; set; }

    /// <summary>
    /// Rejects known-buggy software/VM OpenGL renderers (such as llvmpipe and SVGA3D) and safely falls back to Software.
    /// </summary>
    public bool EnableDriverBlacklist { get; set; } = true;

    public IReadOnlyList<string> AdditionalBlacklistedRenderers { get; set; } = Array.Empty<string>();

    /// <summary>
    /// Target animation refresh rate when <see cref="FrameRateMode"/> is <see cref="MacFrameRateLimitMode.FixedCap"/>
    /// (or fallback display refresh when <c>0</c>/auto cannot be queried). Supports arbitrary values up to 10,000 FPS.
    /// Defaults to <c>0</c> (automatically track the host monitor's native refresh rate).
    /// </summary>
    public int TargetFps { get; set; }

    /// <summary>
    /// Controls whether active animations sync to monitor VSync, cap at <see cref="TargetFps"/>,
    /// or run completely unlocked (<see cref="MacFrameRateLimitMode.Unlimited"/>).
    /// </summary>
    public MacFrameRateLimitMode FrameRateMode { get; set; } = MacFrameRateLimitMode.AutoVSync;

    /// <summary>
    /// Initial GPU/CPU performance profile for windows created with these platform options (default <see cref="MacPerformanceMode.Balanced"/>).
    /// </summary>
    public MacPerformanceMode PerformanceMode { get; set; } = MacPerformanceMode.Balanced;

    /// <summary>
    /// Enables retained on-demand rendering so idle windows with no invalidations or active animations
    /// sleep instead of continuously repainting at <see cref="TargetFps"/>.
    /// </summary>
    public bool RenderOnDemand { get; set; } = true;

    public bool EnablePerMonitorDpi { get; set; } = true;

    /// <summary>
    /// When running on a Linux Wayland session (<c>WAYLAND_DISPLAY</c> set), attempts native Wayland
    /// presentation before falling back to X11/XWayland.
    /// </summary>
    public bool PreferWayland { get; set; }
}

/// <summary>
/// Built-in GPU renderer blacklist inspired by Avalonia X11/Win32 stability guards.
/// </summary>
public static class GpuDriverBlacklist
{
    public static IReadOnlyList<string> DefaultBlacklistedTokens { get; } = new[]
    {
        "llvmpipe",
        "SVGA3D",
        "softpipe",
        "Microsoft Basic Render Driver"
    };

    public static bool IsBlacklisted(string? rendererName, IEnumerable<string>? additionalTokens = null)
    {
        if (string.IsNullOrWhiteSpace(rendererName))
            return false;

        foreach (string token in DefaultBlacklistedTokens)
        {
            if (rendererName!.IndexOf(token, StringComparison.OrdinalIgnoreCase) >= 0)
                return true;
        }

        if (additionalTokens != null)
        {
            foreach (string token in additionalTokens)
            {
                if (!string.IsNullOrWhiteSpace(token) &&
                    rendererName!.IndexOf(token, StringComparison.OrdinalIgnoreCase) >= 0)
                    return true;
            }
        }

        return false;
    }
}

public sealed record BackendAttemptRecord(
    RenderBackendType Backend,
    bool Succeeded,
    string Reason);

public sealed class BackendSelectionResult
{
    public BackendSelectionResult(
        RenderBackendType selectedBackend,
        string rendererDescription,
        IReadOnlyList<BackendAttemptRecord> attempts)
    {
        SelectedBackend = selectedBackend;
        RendererDescription = rendererDescription;
        Attempts = attempts;
    }

    public RenderBackendType SelectedBackend { get; }
    public string RendererDescription { get; }
    public IReadOnlyList<BackendAttemptRecord> Attempts { get; }
}

/// <summary>
/// Evaluates ordered rendering backends with safe fallback and structured diagnostics.
/// </summary>
public static class BackendFallbackSelector
{
    public static (T? Presenter, BackendSelectionResult Result) Select<T>(
        IEnumerable<RenderBackendType> candidates,
        Func<RenderBackendType, (T? Presenter, string Description, string? FailureReason)> factory)
        where T : class
    {
        var attempts = new List<BackendAttemptRecord>();
        foreach (RenderBackendType candidate in candidates)
        {
            try
            {
                var (presenter, description, failure) = factory(candidate);
                if (presenter != null)
                {
                    attempts.Add(new BackendAttemptRecord(candidate, true, description));
                    return (presenter, new BackendSelectionResult(candidate, description, attempts));
                }

                attempts.Add(new BackendAttemptRecord(candidate, false, failure ?? "Unavailable"));
            }
            catch (Exception ex)
            {
                attempts.Add(new BackendAttemptRecord(candidate, false, ex.Message));
            }
        }

        return (null, new BackendSelectionResult(RenderBackendType.Software, "Unavailable", attempts));
    }
}

/// <summary>
/// Frame presenter bound to a platform window surface (GPU or CPU fallback).
/// </summary>
public interface ISurfacePresenter : IDisposable
{
    RenderBackendType BackendType { get; }
    string RendererDescription { get; }

    IMacCanvas? BeginFrame(int pixelWidth, int pixelHeight, float dpiScale);
    void EndFrame();
    void Resize(int pixelWidth, int pixelHeight);
}

/// <summary>
/// Native desktop window abstraction implemented by Win32 and Linux X11 backends.
/// </summary>
public interface IPlatformWindow : IDisposable
{
    IntPtr NativeHandle { get; }
    MacSize ClientSize { get; }
    float DpiScale { get; }
    MacWindowState WindowState { get; }
    bool IsActive { get; }
    /// <summary>
    /// Indicates whether the native window surface supports per-pixel alpha transparency against
    /// the desktop (e.g. Linux X11 32-bit ARGB). Opaque surfaces (such as standard Win32 DWM windows)
    /// return <see langword="false"/> so <c>MacWindowRoot</c> fills its full frame without black corner gaps.
    /// </summary>
    bool SupportsPerPixelTransparency { get; }
    string Title { get; set; }
    RenderBackendType ActiveBackend { get; }
    string RendererDescription { get; }
    BackendSelectionResult BackendDiagnostics { get; }
    IMacClipboard Clipboard { get; }

    Func<MacPoint, MacHitTestResult>? HitTestCallback { get; set; }

    /// <summary>
    /// Optional predicate queried by the platform message loop to determine whether retained visual
    /// invalidations or active animations require another frame.
    /// </summary>
    Func<bool>? HasPendingRenderCallback { get; set; }

    /// <summary>
    /// Gets or sets the animated transition effect applied when minimizing or restoring this window.
    /// </summary>
    MacWindowMinimizeEffect MinimizeEffect { get; set; }

    /// <summary>
    /// Gets or sets the minimize/restore transition duration in milliseconds.
    /// </summary>
    int MinimizeEffectDurationMs { get; set; }

    /// <summary>
    /// Gets or sets the animated transition effect applied when maximizing (fullscreen work-area)
    /// or restoring this window back to normal bounds.
    /// </summary>
    MacWindowMaximizeEffect MaximizeEffect { get; set; }

    /// <summary>
    /// Gets or sets the maximize/restore transition duration in milliseconds.
    /// </summary>
    int MaximizeEffectDurationMs { get; set; }

    void Show();
    void Close();
    void Minimize();
    void ToggleMaximize();
    void BeginWindowDrag();
    void SetCursor(MacCursorType cursor);
    void Invalidate();

    /// <summary>
    /// Plays a live minimize-down, brief pause, and restore-up transition preview directly on the desktop
    /// without leaving the window minimized.
    /// </summary>
    void PlayMinimizeEffectPreview();

    /// <summary>
    /// Plays a live maximize/fullscreen expand, brief pause, and restore-back transition preview
    /// directly on the desktop without leaving the window's maximized state altered.
    /// </summary>
    void PlayMaximizeEffectPreview();

    /// <summary>
    /// Updates the native IME candidate/composition anchor rectangle in window DIP coordinates.
    /// </summary>
    void SetImeCaretRect(MacRect dipRect);

    /// <summary>
    /// Applies a native OS window icon for taskbar and Alt+Tab presentation.
    /// </summary>
    void SetWindowIcon(MacImageSource? icon);

    /// <summary>
    /// Applies an OS-level translucent backdrop (Windows 11 Mica/Acrylic, macOS vibrancy) when supported.
    /// </summary>
    void SetBackdrop(MacWindowBackdropType backdrop);

    /// <summary>
    /// Updates the OS taskbar / dock progress bar state and normalized progress value (<c>0.0..1.0</c>).
    /// </summary>
    void SetTaskbarProgress(MacTaskbarProgressState state, double progress = 0.0);

    /// <summary>
    /// Optional host interface allowing native child handles (HWND / X11 Window / NSView) to be embedded.
    /// </summary>
    IMacNativeChildHost? NativeChildHost { get; }

    /// <summary>
    /// Optional accessibility tree provider bridged to Windows UI Automation / Linux AT-SPI2 / macOS VoiceOver.
    /// </summary>
    IMacAccessibilityProvider? AccessibilityProvider { get; set; }

    event Action<IMacCanvas, MacSize, float>? RenderFrame;
    event Action<MacSize>? Resized;
    event Action<float>? DpiChanged;
    event Action<MacPointerEventArgs>? PointerMoved;
    event Action<MacPointerEventArgs>? PointerPressed;
    event Action<MacPointerEventArgs>? PointerReleased;
    event Action? PointerExited;
    event Action<MacScrollEventArgs>? ScrollWheel;
    event Action<MacKeyEventArgs>? KeyDown;
    event Action<MacKeyEventArgs>? KeyUp;
    event Action<MacTextInputEventArgs>? TextInput;
    event Action<MacImeCompositionEventArgs>? ImeComposition;
    event Action<bool>? ActivationChanged;
    event Action<MacWindowClosingEventArgs>? Closing;
    event Action<MacFileDropEventArgs>? FilesDropped;
    event Action<MacThemeMode>? SystemThemeChanged;
    event Action? Closed;
}

/// <summary>
/// Cross-platform windowing and event-loop host.
/// </summary>
public interface IPlatformHost : IDisposable
{
    string PlatformName { get; }
    IPlatformWindow CreateWindow(MacWindowOptions windowOptions, MacPlatformOptions? platformOptions = null);
    void Run(IPlatformWindow mainWindow);
    void RequestExit();
    void PostToUiThread(Action action);
}
