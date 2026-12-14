using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Core;

namespace MacUI.Sharp.Win32;

/// <summary>
/// Selects and initializes the best available Win32 rendering backend with automatic GPU-to-CPU fallback.
/// </summary>
public static class Win32PresenterFactory
{
    /// <summary>
    /// Computes the ordered backend evaluation sequence for Windows.
    /// Defaults to ANGLE (D3D11) -&gt; WGL -&gt; Software, inserting Vulkan probe when <see cref="MacPlatformOptions.EnableVulkan"/> is enabled.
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
            AddUnique(RenderBackendType.AngleEgl);
            AddUnique(RenderBackendType.Wgl);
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
    /// by falling back to <see cref="Win32SoftwarePresenter"/> when GPU contexts are unavailable or blacklisted.
    /// </summary>
    public static (ISurfacePresenter Presenter, BackendSelectionResult Diagnostics) CreatePresenter(
        IntPtr hwnd,
        int width,
        int height,
        MacPlatformOptions options,
        bool preferDirectComposition = false)
    {
        options ??= new MacPlatformOptions();
        IReadOnlyList<RenderBackendType> candidates = GetDefaultOrder(options);

        var (presenter, diagnostics) = BackendFallbackSelector.Select<ISurfacePresenter>(
            candidates,
            backend => backend switch
            {
                RenderBackendType.AngleEgl => TryCreateAngle(hwnd, width, height, options, preferDirectComposition),
                RenderBackendType.Wgl => TryCreateWgl(hwnd, width, height, options),
                RenderBackendType.Vulkan => TryCreateVulkan(hwnd, width, height, options),
                RenderBackendType.Software => CreateSoftware(hwnd, width, height),
                _ => (null, string.Empty, $"Backend '{backend}' is not supported on Windows.")
            });

        if (presenter != null)
        {
            ApplyInitialSurfacePolicy(presenter, options);
            return (presenter, diagnostics);
        }

        // Ultimate safety net: always return a functioning software presenter.
        var fallback = new Win32SoftwarePresenter(hwnd, width, height);
        ApplyInitialSurfacePolicy(fallback, options);
        var attempts = new List<BackendAttemptRecord>(diagnostics.Attempts)
        {
            new BackendAttemptRecord(RenderBackendType.Software, true, fallback.RendererDescription)
        };
        return (fallback, new BackendSelectionResult(RenderBackendType.Software, fallback.RendererDescription, attempts));
    }

    private static void ApplyInitialSurfacePolicy(ISurfacePresenter presenter, MacPlatformOptions options)
    {
        if (presenter is not IRetainedSurfaceCapability retained)
            return;

        retained.ApplyPerformanceMode(options.PerformanceMode);
        int normalizedFps = MacPerformancePolicy.NormalizeTargetFps(options.TargetFps);
        MacFrameRateLimitMode effectiveMode =
            options.FrameRateMode == MacFrameRateLimitMode.AutoVSync && normalizedFps > 0
                ? MacFrameRateLimitMode.FixedCap
                : options.FrameRateMode;
        bool shouldVSync = MacPerformancePolicy.ShouldEnableVSync(
            options.PerformanceMode,
            effectiveMode,
            normalizedFps,
            Win32Native.QueryPrimaryMonitorRefreshRate());
        retained.SetVSyncEnabled(shouldVSync);
    }

    private static (ISurfacePresenter? Presenter, string Description, string? FailureReason) TryCreateAngle(
        IntPtr hwnd,
        int width,
        int height,
        MacPlatformOptions options,
        bool preferDirectComposition)
    {
        var (presenter, description, failure) = Win32AngleEglPresenter.TryCreate(
            hwnd,
            width,
            height,
            options,
            preferDirectComposition);
        return (presenter, description, failure);
    }

    private static (ISurfacePresenter? Presenter, string Description, string? FailureReason) TryCreateWgl(
        IntPtr hwnd,
        int width,
        int height,
        MacPlatformOptions options)
    {
        var (presenter, description, failure) = Win32WglPresenter.TryCreate(hwnd, width, height, options);
        return (presenter, description, failure);
    }

    private static (ISurfacePresenter? Presenter, string Description, string? FailureReason) TryCreateVulkan(
        IntPtr hwnd,
        int width,
        int height,
        MacPlatformOptions options)
    {
        var (presenter, description, failure) = Win32VulkanPresenter.TryCreate(hwnd, width, height, options);
        return (presenter, description, failure);
    }

    private static (ISurfacePresenter? Presenter, string Description, string? FailureReason) CreateSoftware(
        IntPtr hwnd,
        int width,
        int height)
    {
        var sw = new Win32SoftwarePresenter(hwnd, width, height);
        return (sw, sw.RendererDescription, null);
    }
}
