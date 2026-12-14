using System.Runtime.InteropServices;
using System.Text;
using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Core;
using MacUI.Sharp.Platform;
using MacUI.Sharp.Primitives;

namespace MacUI.Sharp.Linux;

/// <summary>
/// Selects and initializes the best available Linux X11 rendering backend with automatic GPU-to-CPU fallback,
/// runtime self-healing Software XPutImage recovery, and lightweight fallback telemetry.
/// </summary>
public static class X11PresenterFactory
{
    private const string DefaultRuntimeFallbackReason = "GPU context lost / runtime software fallback";

    private static long s_totalFallbackTransitions;
    private static volatile string? s_lastFallbackReason;

    /// <summary>
    /// Gets the cumulative count of fallback transitions recorded by <see cref="X11PresenterFactory"/>,
    /// including both startup backend fallbacks in <see cref="CreatePresenter"/> and runtime self-healing
    /// GPU-to-Software transitions via <see cref="CreateSoftwareFallback(IntPtr, IntPtr, IntPtr, int, int, int, string)"/>.
    /// </summary>
    public static long TotalFallbackTransitions => Interlocked.Read(ref s_totalFallbackTransitions);

    /// <summary>
    /// Gets the diagnostic reason recorded for the most recent fallback transition,
    /// or <see langword="null"/> if no fallback transition has occurred.
    /// </summary>
    public static string? LastFallbackReason => s_lastFallbackReason;

    /// <summary>
    /// Returns <see langword="true"/> when <paramref name="backend"/> represents a hardware-accelerated GPU
    /// rendering backend rather than CPU software rasterization or <see cref="RenderBackendType.Auto"/>.
    /// </summary>
    public static bool IsGpuBackend(RenderBackendType backend) => backend switch
    {
        RenderBackendType.AngleEgl => true,
        RenderBackendType.Wgl => true,
        RenderBackendType.Glx => true,
        RenderBackendType.Egl => true,
        RenderBackendType.Vulkan => true,
        RenderBackendType.WaylandEgl => true,
        _ => false
    };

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

        ExtractVisualInfo(visualInfo, out IntPtr visualPtr, out IntPtr visualId, out int depth);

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
                RenderBackendType.Software => CreateSoftware(display, window, visualPtr, depth, width, height),
                _ => (null, string.Empty, $"Backend '{backend}' is not supported on Linux X11.")
            });

        if (presenter != null)
        {
            ApplyInitialSurfacePolicy(presenter, options, detectedDisplayHz);
            RecordStartupFallbackIfNeeded(diagnostics);
            return (presenter, diagnostics);
        }

        // Ultimate safety net: always return a functioning zero-copy X11 software presenter.
        string safetyNetReason = BuildFallbackReasonSummary(
            diagnostics.Attempts,
            RenderBackendType.Software,
            "All candidate Linux X11 backends failed; forced Software XPutImage fallback.");
        ISurfacePresenter fallback = CreateSoftwareFallback(
            display,
            window,
            visualPtr,
            depth,
            width,
            height,
            safetyNetReason);
        ApplyInitialSurfacePolicy(fallback, options, detectedDisplayHz);
        var attempts = new List<BackendAttemptRecord>(diagnostics.Attempts)
        {
            new BackendAttemptRecord(RenderBackendType.Software, true, fallback.RendererDescription)
        };
        return (fallback, new BackendSelectionResult(RenderBackendType.Software, fallback.RendererDescription, attempts));
    }

    /// <summary>
    /// Creates a zero-copy Linux X11 Software <see cref="ISurfacePresenter"/> for self-healing runtime recovery
    /// when a GPU backend (such as <see cref="X11GlxEglPresenter"/> via EGL or GLX) reports unrecoverable
    /// context or surface loss, annotating <see cref="ISurfacePresenter.RendererDescription"/> with
    /// <paramref name="fallbackReason"/> and updating fallback telemetry.
    /// </summary>
    /// <param name="display">Target X11 display connection (or <see cref="IntPtr.Zero"/> for headless testing).</param>
    /// <param name="window">Target X11 window handle (or <see cref="IntPtr.Zero"/> for headless testing).</param>
    /// <param name="visual">Target X11 <c>Visual*</c> pointer (or <see cref="IntPtr.Zero"/> for default/headless).</param>
    /// <param name="depth">Color bit depth (e.g. 24 or 32; non-positive values default to 24).</param>
    /// <param name="pixelWidth">Surface width in physical pixels (clamped to at least 1).</param>
    /// <param name="pixelHeight">Surface height in physical pixels (clamped to at least 1).</param>
    /// <param name="fallbackReason">Diagnostic reason describing why the GPU backend transitioned to Software.</param>
    /// <returns>An active <see cref="ISurfacePresenter"/> backed by <see cref="X11SoftwarePresenter"/>.</returns>
    public static ISurfacePresenter CreateSoftwareFallback(
        IntPtr display,
        IntPtr window,
        IntPtr visual,
        int depth,
        int pixelWidth,
        int pixelHeight,
        string? fallbackReason = null)
    {
        int safeDepth = depth > 0 ? depth : 24;
        int safeWidth = Math.Max(1, pixelWidth);
        int safeHeight = Math.Max(1, pixelHeight);
        string normalizedReason = NormalizeFallbackReason(fallbackReason, DefaultRuntimeFallbackReason);

        var softwarePresenter = new X11SoftwarePresenter(display, window, visual, safeDepth, safeWidth, safeHeight);
        var fallbackPresenter = new FallbackSoftwareSurfacePresenter(softwarePresenter, normalizedReason);
        RecordFallbackTransition(normalizedReason);
        return fallbackPresenter;
    }

    /// <summary>
    /// Creates a zero-copy Linux X11 Software <see cref="ISurfacePresenter"/> for self-healing runtime recovery
    /// using an unsigned X11 color bit depth, annotating <see cref="ISurfacePresenter.RendererDescription"/>
    /// with <paramref name="fallbackReason"/> and updating fallback telemetry.
    /// </summary>
    /// <param name="display">Target X11 display connection (or <see cref="IntPtr.Zero"/> for headless testing).</param>
    /// <param name="window">Target X11 window handle (or <see cref="IntPtr.Zero"/> for headless testing).</param>
    /// <param name="visual">Target X11 <c>Visual*</c> pointer (or <see cref="IntPtr.Zero"/> for default/headless).</param>
    /// <param name="depth">Unsigned color bit depth (e.g. 24u or 32u; 0 defaults to 24).</param>
    /// <param name="pixelWidth">Surface width in physical pixels (clamped to at least 1).</param>
    /// <param name="pixelHeight">Surface height in physical pixels (clamped to at least 1).</param>
    /// <param name="fallbackReason">Diagnostic reason describing why the GPU backend transitioned to Software.</param>
    /// <returns>An active <see cref="ISurfacePresenter"/> backed by <see cref="X11SoftwarePresenter"/>.</returns>
    public static ISurfacePresenter CreateSoftwareFallback(
        IntPtr display,
        IntPtr window,
        IntPtr visual,
        uint depth,
        int pixelWidth,
        int pixelHeight,
        string? fallbackReason = null)
    {
        int safeDepth = depth > 0u && depth <= int.MaxValue ? (int)depth : 24;
        return CreateSoftwareFallback(display, window, visual, safeDepth, pixelWidth, pixelHeight, fallbackReason);
    }

    /// <summary>
    /// Creates a zero-copy Linux X11 Software fallback presenter alongside structured <see cref="BackendSelectionResult"/>
    /// diagnostics and optional <see cref="MacPlatformOptions"/> surface policy application.
    /// </summary>
    /// <param name="display">Target X11 display connection (or <see cref="IntPtr.Zero"/> for headless testing).</param>
    /// <param name="window">Target X11 window handle (or <see cref="IntPtr.Zero"/> for headless testing).</param>
    /// <param name="visual">Target X11 <c>Visual*</c> pointer (or <see cref="IntPtr.Zero"/> for default/headless).</param>
    /// <param name="depth">Color bit depth (e.g. 24 or 32; non-positive values default to 24).</param>
    /// <param name="pixelWidth">Surface width in physical pixels (clamped to at least 1).</param>
    /// <param name="pixelHeight">Surface height in physical pixels (clamped to at least 1).</param>
    /// <param name="fallbackReason">Diagnostic reason describing why the GPU backend transitioned to Software.</param>
    /// <param name="failedBackend">Optional GPU backend that suffered unrecoverable context/surface loss.</param>
    /// <param name="options">Optional platform options used to apply initial performance mode and VSync policy.</param>
    /// <returns>The created fallback software presenter paired with diagnostic selection metadata.</returns>
    public static (ISurfacePresenter Presenter, BackendSelectionResult Diagnostics) CreateSoftwareFallbackWithDiagnostics(
        IntPtr display,
        IntPtr window,
        IntPtr visual,
        int depth,
        int pixelWidth,
        int pixelHeight,
        string? fallbackReason = null,
        RenderBackendType? failedBackend = null,
        MacPlatformOptions? options = null)
    {
        string normalizedReason = NormalizeFallbackReason(fallbackReason, DefaultRuntimeFallbackReason);
        ISurfacePresenter presenter = CreateSoftwareFallback(
            display,
            window,
            visual,
            depth,
            pixelWidth,
            pixelHeight,
            normalizedReason);

        if (options != null)
        {
            int detectedDisplayHz = PlatformInfo.IsLinux && display != IntPtr.Zero
                ? X11Native.QueryDisplayRefreshRate(display)
                : 60;
            ApplyInitialSurfacePolicy(presenter, options, detectedDisplayHz);
        }

        var attempts = new List<BackendAttemptRecord>(2);
        if (failedBackend.HasValue && IsGpuBackend(failedBackend.Value))
            attempts.Add(new BackendAttemptRecord(failedBackend.Value, false, normalizedReason));

        attempts.Add(new BackendAttemptRecord(RenderBackendType.Software, true, presenter.RendererDescription));
        var diagnostics = new BackendSelectionResult(
            RenderBackendType.Software,
            presenter.RendererDescription,
            attempts);
        return (presenter, diagnostics);
    }

    /// <summary>
    /// Creates a zero-copy Linux X11 Software fallback presenter alongside structured <see cref="BackendSelectionResult"/>
    /// diagnostics using an unsigned X11 color bit depth.
    /// </summary>
    /// <param name="display">Target X11 display connection (or <see cref="IntPtr.Zero"/> for headless testing).</param>
    /// <param name="window">Target X11 window handle (or <see cref="IntPtr.Zero"/> for headless testing).</param>
    /// <param name="visual">Target X11 <c>Visual*</c> pointer (or <see cref="IntPtr.Zero"/> for default/headless).</param>
    /// <param name="depth">Unsigned color bit depth (e.g. 24u or 32u; 0 defaults to 24).</param>
    /// <param name="pixelWidth">Surface width in physical pixels (clamped to at least 1).</param>
    /// <param name="pixelHeight">Surface height in physical pixels (clamped to at least 1).</param>
    /// <param name="fallbackReason">Diagnostic reason describing why the GPU backend transitioned to Software.</param>
    /// <param name="failedBackend">Optional GPU backend that suffered unrecoverable context/surface loss.</param>
    /// <param name="options">Optional platform options used to apply initial performance mode and VSync policy.</param>
    /// <returns>The created fallback software presenter paired with diagnostic selection metadata.</returns>
    public static (ISurfacePresenter Presenter, BackendSelectionResult Diagnostics) CreateSoftwareFallbackWithDiagnostics(
        IntPtr display,
        IntPtr window,
        IntPtr visual,
        uint depth,
        int pixelWidth,
        int pixelHeight,
        string? fallbackReason = null,
        RenderBackendType? failedBackend = null,
        MacPlatformOptions? options = null)
    {
        int safeDepth = depth > 0u && depth <= int.MaxValue ? (int)depth : 24;
        return CreateSoftwareFallbackWithDiagnostics(
            display,
            window,
            visual,
            safeDepth,
            pixelWidth,
            pixelHeight,
            fallbackReason,
            failedBackend,
            options);
    }

    /// <summary>
    /// Orchestrates unified self-healing presenter recovery following Linux X11 GPU context or surface loss.
    /// When <paramref name="forceSoftwareFallback"/> is <see langword="true"/>, transitions directly to
    /// zero-copy Software XPutImage via
    /// <see cref="CreateSoftwareFallbackWithDiagnostics(IntPtr, IntPtr, IntPtr, int, int, int, string, RenderBackendType?, MacPlatformOptions)"/>;
    /// otherwise re-evaluates configured backends via <see cref="CreatePresenter"/> while preserving fallback telemetry.
    /// </summary>
    /// <param name="display">Target X11 display connection.</param>
    /// <param name="window">Target X11 window handle.</param>
    /// <param name="visualInfo">Pointer to <see cref="X11Native.XVisualInfo"/> (or <see cref="IntPtr.Zero"/> for headless testing).</param>
    /// <param name="pixelWidth">Surface width in physical pixels.</param>
    /// <param name="pixelHeight">Surface height in physical pixels.</param>
    /// <param name="options">Platform backend and performance options.</param>
    /// <param name="forceSoftwareFallback">When <see langword="true"/>, bypasses GPU retries and transitions directly to Software XPutImage.</param>
    /// <param name="lossReason">Optional diagnostic reason describing the triggering context/surface loss.</param>
    /// <param name="lostBackend">Optional previously active GPU backend that reported context loss.</param>
    /// <returns>The recovered presenter and its corresponding <see cref="BackendSelectionResult"/> diagnostics.</returns>
    public static (ISurfacePresenter Presenter, BackendSelectionResult Diagnostics) RecoverPresenter(
        IntPtr display,
        IntPtr window,
        IntPtr visualInfo,
        int pixelWidth,
        int pixelHeight,
        MacPlatformOptions? options,
        bool forceSoftwareFallback,
        string? lossReason = null,
        RenderBackendType? lostBackend = null)
    {
        MacPlatformOptions effectiveOptions = options ?? new MacPlatformOptions();
        if (forceSoftwareFallback)
        {
            ExtractVisualInfo(visualInfo, out IntPtr visualPtr, out _, out int depth);
            return CreateSoftwareFallbackWithDiagnostics(
                display,
                window,
                visualPtr,
                depth,
                pixelWidth,
                pixelHeight,
                lossReason,
                lostBackend,
                effectiveOptions);
        }

        var (presenter, diagnostics) = CreatePresenter(
            display,
            window,
            visualInfo,
            pixelWidth,
            pixelHeight,
            effectiveOptions);

        if (lostBackend.HasValue &&
            IsGpuBackend(lostBackend.Value) &&
            !IsGpuBackend(diagnostics.SelectedBackend) &&
            !HasFailedAttempts(diagnostics.Attempts))
        {
            string reason = NormalizeFallbackReason(
                lossReason,
                $"{lostBackend.Value} context lost; transitioned to {diagnostics.SelectedBackend}");
            RecordFallbackTransition(reason);
        }

        return (presenter, diagnostics);
    }

    private static void ExtractVisualInfo(
        IntPtr visualInfo,
        out IntPtr visualPtr,
        out IntPtr visualId,
        out int depth)
    {
        visualPtr = IntPtr.Zero;
        visualId = IntPtr.Zero;
        depth = 24;

        if (visualInfo != IntPtr.Zero)
        {
            var vi = Marshal.PtrToStructure<X11Native.XVisualInfo>(visualInfo);
            visualPtr = vi.visual;
            visualId = vi.visualid;
            depth = vi.depth > 0 ? vi.depth : 24;
        }
    }

    private static void RecordFallbackTransition(string reason)
    {
        s_lastFallbackReason = reason;
        Interlocked.Increment(ref s_totalFallbackTransitions);
    }

    private static void RecordStartupFallbackIfNeeded(BackendSelectionResult diagnostics)
    {
        if (!HasFailedAttempts(diagnostics.Attempts))
            return;

        string summary = BuildFallbackReasonSummary(
            diagnostics.Attempts,
            diagnostics.SelectedBackend,
            $"Fallback to {diagnostics.SelectedBackend}");
        RecordFallbackTransition(summary);
    }

    private static bool HasFailedAttempts(IReadOnlyList<BackendAttemptRecord>? attempts)
    {
        if (attempts == null || attempts.Count == 0)
            return false;

        for (int i = 0; i < attempts.Count; i++)
        {
            if (!attempts[i].Succeeded)
                return true;
        }

        return false;
    }

    private static string BuildFallbackReasonSummary(
        IReadOnlyList<BackendAttemptRecord>? attempts,
        RenderBackendType selectedBackend,
        string defaultReason)
    {
        if (attempts == null || attempts.Count == 0)
            return defaultReason;

        StringBuilder? sb = null;
        for (int i = 0; i < attempts.Count; i++)
        {
            BackendAttemptRecord attempt = attempts[i];
            if (attempt.Succeeded)
                continue;

            if (sb == null)
            {
                sb = new StringBuilder(128);
                sb.Append("Fallback to ").Append(selectedBackend).Append(" after ");
            }
            else
            {
                sb.Append("; ");
            }

            sb.Append(attempt.Backend);
            string detail = NormalizeFallbackReason(attempt.Reason, string.Empty);
            if (detail.Length > 0)
                sb.Append(" (").Append(detail).Append(')');
        }

        return sb != null ? sb.ToString() : defaultReason;
    }

    private static string NormalizeFallbackReason(string? reason, string defaultReason)
    {
        if (reason == null)
            return defaultReason;

        string trimmed = reason.Trim();
        return trimmed.Length > 0 ? trimmed : defaultReason;
    }

    private static void ApplyInitialSurfacePolicy(
        ISurfacePresenter presenter,
        MacPlatformOptions options,
        int detectedDisplayHz)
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
            detectedDisplayHz);
        retained.SetVSyncEnabled(shouldVSync);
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
        int height)
    {
        var sw = new X11SoftwarePresenter(display, window, visual, depth, width, height);
        return (sw, sw.RendererDescription, null);
    }

    /// <summary>
    /// Zero-copy X11 software presenter decorator used for runtime GPU-to-Software fallback transitions,
    /// preserving full <see cref="IRetainedSurfaceCapability"/> and <see cref="IDirtyRectPresentCapability"/>
    /// behavior while surfacing the diagnostic fallback reason in <see cref="RendererDescription"/>.
    /// </summary>
    private sealed class FallbackSoftwareSurfacePresenter : ISurfacePresenter, IRetainedSurfaceCapability, IDirtyRectPresentCapability
    {
        private readonly X11SoftwarePresenter _inner;
        private readonly string _fallbackReason;
        private readonly string _initialBaseDescription;
        private readonly string _initialFullDescription;

        public FallbackSoftwareSurfacePresenter(X11SoftwarePresenter inner, string fallbackReason)
        {
            _inner = inner;
            _fallbackReason = fallbackReason;
            _initialBaseDescription = inner.RendererDescription;
            _initialFullDescription = $"{_initialBaseDescription} [Fallback: {_fallbackReason}]";
        }

        public RenderBackendType BackendType => _inner.BackendType;

        public string RendererDescription
        {
            get
            {
                string currentBase = _inner.RendererDescription;
                return ReferenceEquals(currentBase, _initialBaseDescription)
                    ? _initialFullDescription
                    : $"{currentBase} [Fallback: {_fallbackReason}]";
            }
        }

        public bool SupportsPreservedBackBuffer => _inner.SupportsPreservedBackBuffer;

        public bool IsRetainedGpuLayerActive => _inner.IsRetainedGpuLayerActive;

        public long GpuResourceCacheBytes => _inner.GpuResourceCacheBytes;

        public IMacCanvas? BeginFrame(int pixelWidth, int pixelHeight, float dpiScale)
            => _inner.BeginFrame(pixelWidth, pixelHeight, dpiScale);

        public void EndFrame()
            => _inner.EndFrame();

        public void Resize(int pixelWidth, int pixelHeight)
            => _inner.Resize(pixelWidth, pixelHeight);

        public void ApplyPerformanceMode(MacPerformanceMode mode)
            => _inner.ApplyPerformanceMode(mode);

        public void SetVSyncEnabled(bool enabled)
            => _inner.SetVSyncEnabled(enabled);

        public void PurgeIdleResources()
            => _inner.PurgeIdleResources();

        public void SetFrameDirtyRect(MacRect? dirtyDipRect)
            => _inner.SetFrameDirtyRect(dirtyDipRect);

        public void Dispose()
            => _inner.Dispose();
    }
}
