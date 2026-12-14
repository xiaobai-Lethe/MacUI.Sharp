using MacUI.Sharp.Primitives;

namespace MacUI.Sharp.Abstractions;

/// <summary>
/// Controls the global GPU/CPU performance-vs-fidelity profile across Skia rendering,
/// Liquid Glass backdrop blur, drop shadows, low-frequency animation pacing, and GPU memory caches.
/// </summary>
public enum MacPerformanceMode
{
    /// <summary>
    /// Full-resolution Liquid Glass Gaussian backdrop blur, full-quality shadows, 60 FPS low-frequency
    /// indicators, and a generous 96 MB GPU resource cache budget (with zero-quality-loss retained GPU partial repaint).
    /// </summary>
    HighQuality = 0,

    /// <summary>
    /// Smart default balancing high Liquid Glass visual fidelity with minimal GPU/CPU load:
    /// half-resolution cached backdrop blur, AntdUI-style cached shadow textures, full native refresh rate
    /// for interactive transitions/scrolling, 30 FPS low-frequency indicators, 0% idle CPU/GPU,
    /// and a 48 MB GPU resource cache with automatic idle/minimized memory purging.
    /// </summary>
    Balanced = 1,

    /// <summary>
    /// Ultra-low GPU/CPU power profile ideal for integrated GPUs, laptops on battery, and remote desktops:
    /// lightweight translucent vibrancy frost (skipping multi-pass Gaussian backdrop blur), fast dual-layer
    /// shadows, 20 FPS low-frequency indicators, 60 Hz default auto cap, and a 24 MB GPU cache.
    /// </summary>
    PowerSaver = 2
}

/// <summary>
/// Controls how active animation frames are paced by platform window loops and GPU swap chains.
/// Note that idle windows with no active animations always sleep at 0 FPS regardless of this setting.
/// </summary>
public enum MacFrameRateLimitMode
{
    /// <summary>
    /// Automatically synchronizes to the host display's native refresh rate (VSync enabled).
    /// </summary>
    AutoVSync = 0,

    /// <summary>
    /// Caps active animations to an explicit developer- or user-configured frame rate
    /// (<c>TargetFps</c>, supporting arbitrary values such as 30, 60, 120, 144, 240, 360, or 1000+ FPS).
    /// </summary>
    FixedCap = 1,

    /// <summary>
    /// Completely unlocks active animation frame rate with VSync disabled (<c>SwapInterval(0)</c>)
    /// and no artificial frame pacing delay while animations or transitions are running.
    /// Idle windows still drop to 0 FPS immediately when all animations settle.
    /// </summary>
    Unlimited = 2
}

/// <summary>
/// Optional capability interface implemented by <see cref="ISurfacePresenter"/> backends that support
/// Avalonia-style persistent GPU offscreen backing layers, dynamic VSync toggling, and GPU cache governance.
/// Implemented as an optional extension interface to preserve strict backward compatibility across .NET 4.8–.NET 11.
/// </summary>
public interface IRetainedSurfaceCapability
{
    /// <summary>
    /// Returns <see langword="true"/> when the presenter maintains a single persistent backing surface
    /// across frames (either a CPU software DIB/XImage or a persistent GPU offscreen layer blitted to the swap chain),
    /// enabling flicker-free dirty-rect partial repainting.
    /// </summary>
    bool SupportsPreservedBackBuffer { get; }

    /// <summary>
    /// Returns <see langword="true"/> when an Avalonia-style persistent GPU offscreen backing layer is actively used.
    /// </summary>
    bool IsRetainedGpuLayerActive { get; }

    /// <summary>
    /// Gets the current GPU resource cache occupancy reported by Skia's <c>GRContext</c>, in bytes (0 for CPU software).
    /// </summary>
    long GpuResourceCacheBytes { get; }

    /// <summary>
    /// Applies the active <see cref="MacPerformanceMode"/> to the underlying surface host and GPU resource cache limits.
    /// </summary>
    void ApplyPerformanceMode(MacPerformanceMode mode);

    /// <summary>
    /// Dynamically toggles GPU presentation VSync (<c>eglSwapInterval</c> / <c>wglSwapIntervalEXT</c> / <c>glXSwapIntervalEXT</c>).
    /// </summary>
    void SetVSyncEnabled(bool enabled);

    /// <summary>
    /// Releases unlocked GPU scratch and texture resources when the window is minimized or idle.
    /// </summary>
    void PurgeIdleResources();
}

/// <summary>
/// Optional performance and event-driven scheduling capability implemented by native platform windows
/// (<c>Win32Window</c>, <c>X11Window</c>, <c>WaylandWindow</c>).
/// </summary>
public interface IPerformanceWindowCapability
{
    /// <summary>
    /// Returns <see langword="true"/> when the active window presenter preserves back-buffer pixels across frames.
    /// </summary>
    bool SupportsPreservedBackBuffer { get; }

    /// <summary>
    /// Returns <see langword="true"/> when the active GPU presenter is using a persistent GPU offscreen backing layer.
    /// </summary>
    bool IsRetainedGpuLayerActive { get; }

    /// <summary>
    /// Gets the current GPU resource cache usage in bytes (0 when using CPU software rasterization).
    /// </summary>
    long GpuResourceCacheBytes { get; }

    /// <summary>
    /// Optional delegate invoked by the platform event loop to determine when the next animation or timed wake
    /// is due: <c>0.0</c> = immediate continuous frame, <c>&gt; 0.0</c> = sleep up to this many seconds before waking,
    /// <c>null</c> = completely idle (sleep indefinitely until input/OS message).
    /// </summary>
    Func<double?>? NextWakeDelayProvider { get; set; }

    /// <summary>
    /// Applies the global <see cref="MacPerformanceMode"/> to this window's presenter and render loop.
    /// </summary>
    void ApplyPerformanceMode(MacPerformanceMode mode);

    /// <summary>
    /// Applies the active animation frame-rate limit mode and optional custom FPS cap (0 = auto display refresh).
    /// </summary>
    void ApplyFrameRatePolicy(MacFrameRateLimitMode mode, int targetFps);

    /// <summary>
    /// Purges unlocked GPU resources to reduce idle/minimized VRAM consumption.
    /// </summary>
    void PurgeIdleResources();
}

/// <summary>
/// Optional capability implemented by CPU software presenters and native windows so
/// <see cref="Controls.MacWindowRoot"/> can communicate the exact dirty DIP rectangle rasterized in
/// the current frame, enabling zero-copy partial presentation (<c>BitBlt</c> / <c>XPutImage</c>)
/// instead of copying the entire window framebuffer on every frame.
/// </summary>
public interface IDirtyRectPresentCapability
{
    /// <summary>
    /// Sets the logical DIP dirty rectangle to present on the next <c>EndFrame()</c>.
    /// Passing <see langword="null"/> requests a full-window presentation.
    /// </summary>
    void SetFrameDirtyRect(MacRect? dirtyDipRect);
}
