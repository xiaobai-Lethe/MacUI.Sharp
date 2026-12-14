using System.Runtime.InteropServices;
using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Platform;

namespace MacUI.Sharp.Linux;

/// <summary>
/// Selects and initializes the best available Linux X11 rendering backend with automatic GPU-to-CPU fallback.
/// </summary>
public static class X11PresenterFactory
{
    /// <summary>
    /// Computes the ordered backend evaluation sequence for Linux X11.
    /// Defaults to EGL -&gt; GLX -&gt; Software, inserting Vulkan probe when <see cref="MacPlatformOptions.EnableVulkan"/> is enabled.
    /// </summary>
    public static IReadOnlyList<RenderBackendType> GetDefaultOrder(MacPlatformOptions options)
    {
        options ??= new MacPlatformOptions();

        var ordered = new List<RenderBackendType>();

        void AddUnique(RenderBackendType backend)
        {
            if (!ordered.Contains(backend))
                ordered.Add(backend);
        }

        void AddPlatformDefaults()
        {
            AddUnique(RenderBackendType.Egl);
            AddUnique(RenderBackendType.Glx);
            if (options.EnableVulkan)
                AddUnique(RenderBackendType.Vulkan);
            AddUnique(RenderBackendType.Software);
        }

        if (options.PreferredBackends == null || options.PreferredBackends.Count == 0)
        {
            AddPlatformDefaults();
            return ordered;
        }

        foreach (RenderBackendType requested in options.PreferredBackends)
        {
            if (requested == RenderBackendType.Auto)
                AddPlatformDefaults();
            else
                AddUnique(requested);
        }

        if (options.EnableVulkan && !ordered.Contains(RenderBackendType.Vulkan))
        {
            int softwareIdx = ordered.IndexOf(RenderBackendType.Software);
            if (softwareIdx >= 0)
                ordered.Insert(softwareIdx, RenderBackendType.Vulkan);
            else
                ordered.Add(RenderBackendType.Vulkan);
        }

        AddUnique(RenderBackendType.Software);
        return ordered;
    }

    /// <summary>
    /// Attempts each candidate backend in priority order and guarantees a working presenter
    /// by falling back to <see cref="X11SoftwarePresenter"/> when GPU contexts are unavailable or blacklisted.
    /// </summary>
    public static (ISurfacePresenter Presenter, BackendSelectionResult Diagnostics) CreatePresenter(
        IntPtr display,
        IntPtr window,
        IntPtr visualInfo,
        int width,
        int height,
        MacPlatformOptions options)
    {
        options ??= new MacPlatformOptions();
        IReadOnlyList<RenderBackendType> candidates = GetDefaultOrder(options);

        IntPtr visualPtr = IntPtr.Zero;
        IntPtr visualId = IntPtr.Zero;
        int depth = 24;
        if (visualInfo != IntPtr.Zero)
        {
            var vi = Marshal.PtrToStructure<X11Native.XVisualInfo>(visualInfo);
            visualPtr = vi.visual;
            visualId = vi.visualid;
            depth = vi.depth > 0 ? vi.depth : 24;
        }

        if (visualId == IntPtr.Zero && visualPtr != IntPtr.Zero && PlatformInfo.IsLinux)
        {
            try
            {
                visualId = X11Native.XVisualIDFromVisual(visualPtr);
            }
            catch
            {
                visualId = IntPtr.Zero;
            }
        }

        int detectedDisplayHz = PlatformInfo.IsLinux && display != IntPtr.Zero
            ? X11Native.QueryDisplayRefreshRate(display)
            : 60;
        bool requiresPerPixelAlpha = depth == 32;

        var (presenter, diagnostics) = BackendFallbackSelector.Select<ISurfacePresenter>(
            candidates,
            backend => backend switch
            {
                RenderBackendType.Egl => TryCreateEgl(
                    display,
                    window,
                    width,
                    height,
                    options,
                    visualId,
                    detectedDisplayHz,
                    requiresPerPixelAlpha),
                RenderBackendType.Glx => TryCreateGlx(
                    display,
                    window,
                    visualInfo,
                    width,
                    height,
                    options,
                    detectedDisplayHz,
                    requiresPerPixelAlpha),
                RenderBackendType.Vulkan => ProbeVulkan(),
                RenderBackendType.Software => CreateSoftware(display, window, visualPtr, depth, width, height, options),
                _ => (null, string.Empty, $"Backend '{backend}' is not supported on Linux X11.")
            });

        if (presenter != null)
            return (presenter, diagnostics);

        var fallback = new X11SoftwarePresenter(display, window, visualPtr, depth, width, height);
        fallback.ApplyPerformanceMode(options.PerformanceMode);
        var attempts = new List<BackendAttemptRecord>(diagnostics.Attempts)
        {
            new BackendAttemptRecord(RenderBackendType.Software, true, fallback.RendererDescription)
        };
        return (fallback, new BackendSelectionResult(RenderBackendType.Software, fallback.RendererDescription, attempts));
    }

    private static (ISurfacePresenter? Presenter, string Description, string? FailureReason) TryCreateEgl(
        IntPtr display,
        IntPtr window,
        int width,
        int height,
        MacPlatformOptions options,
        IntPtr visualId,
        int detectedDisplayHz,
        bool requiresPerPixelAlpha)
    {
        var (presenter, description, failure) = X11GlxEglPresenter.TryCreateEgl(
            display,
            window,
            width,
            height,
            options,
            visualId: visualId,
            detectedDisplayHz: detectedDisplayHz,
            requiresPerPixelAlpha: requiresPerPixelAlpha);
        return (presenter, description, failure);
    }

    private static (ISurfacePresenter? Presenter, string Description, string? FailureReason) TryCreateGlx(
        IntPtr display,
        IntPtr window,
        IntPtr visualInfo,
        int width,
        int height,
        MacPlatformOptions options,
        int detectedDisplayHz,
        bool requiresPerPixelAlpha)
    {
        var (presenter, description, failure) = X11GlxEglPresenter.TryCreateGlx(
            display,
            window,
            visualInfo,
            width,
            height,
            options,
            detectedDisplayHz: detectedDisplayHz,
            requiresPerPixelAlpha: requiresPerPixelAlpha);
        return (presenter, description, failure);
    }

    private static (ISurfacePresenter? Presenter, string Description, string? FailureReason) ProbeVulkan()
    {
        LinuxVulkanDiagnostics diag = X11VulkanProbe.ProbeDetailed();
        string reason = diag.LoaderAvailable
            ? $"{diag.Description}; Skia Vulkan swapchain bridge not enabled in this build, continuing fallback."
            : diag.Description;
        return (null, string.Empty, reason);
    }

    private static (ISurfacePresenter? Presenter, string Description, string? FailureReason) CreateSoftware(
        IntPtr display,
        IntPtr window,
        IntPtr visual,
        int depth,
        int width,
        int height,
        MacPlatformOptions options)
    {
        var sw = new X11SoftwarePresenter(display, window, visual, depth, width, height);
        sw.ApplyPerformanceMode(options.PerformanceMode);
        return (sw, sw.RendererDescription, null);
    }
}
