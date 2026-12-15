using System.Text;
using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Core;
using MacUI.Sharp.Primitives;

namespace MacUI.Sharp.Win32;

/// <summary>
/// Selects and initializes the best available Win32 rendering backend with automatic GPU-to-CPU fallback,
/// runtime self-healing Software DIB recovery, and lightweight fallback telemetry.
/// </summary>
public static class Win32PresenterFactory
{
    private const string DefaultRuntimeFallbackReason = "GPU device lost / runtime software fallback";

    private static long s_totalFallbackTransitions;
    private static volatile string? s_lastFallbackReason;

    /// <summary>
    /// Gets the cumulative count of fallback transitions recorded by <see cref="Win32PresenterFactory"/>,
    /// including startup backend fallbacks in <see cref="CreatePresenter"/> and runtime self-healing
    /// GPU-to-Software transitions via <see cref="CreateSoftwareFallback"/> or <see cref="RecoverPresenter"/>.
    /// </summary>
    public static long TotalFallbackTransitions => Interlocked.Read(ref s_totalFallbackTransitions);

    /// <summary>
    /// Gets the diagnostic reason recorded for the most recent fallback transition,
    /// or <see langword="null"/> if no fallback transition has occurred.
    /// </summary>
    public static string? LastFallbackReason => s_lastFallbackReason;

    /// <summary>
    /// Determines whether <paramref name="backend"/> represents a hardware-accelerated GPU
    /// rendering backend rather than CPU software rasterization or <see cref="RenderBackendType.Auto"/>.
    /// </summary>
    /// <param name="backend">The rendering backend identifier to inspect.</param>
    /// <returns>
    /// <see langword="true"/> if <paramref name="backend"/> is a hardware-accelerated GPU backend
    /// (<see cref="RenderBackendType.AngleEgl"/>, <see cref="RenderBackendType.Wgl"/>,
    /// <see cref="RenderBackendType.Glx"/>, <see cref="RenderBackendType.Egl"/>,
    /// <see cref="RenderBackendType.Vulkan"/>, or <see cref="RenderBackendType.WaylandEgl"/>);
    /// otherwise, <see langword="false"/>.
    /// </returns>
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
    /// Computes the ordered rendering backend evaluation sequence for Windows.
    /// Defaults to ANGLE (D3D11) -&gt; WGL -&gt; Software, inserting a Vulkan probe when
    /// <see cref="MacPlatformOptions.EnableVulkan"/> is enabled, and always appending
    /// <see cref="RenderBackendType.Software"/> as the guaranteed final fallback.
    /// </summary>
    /// <param name="options">
    /// Platform configuration supplying <see cref="MacPlatformOptions.PreferredBackends"/> and
    /// <see cref="MacPlatformOptions.EnableVulkan"/>; when <see langword="null"/>, default options are used.
    /// </param>
    /// <returns>A deduplicated, priority-ordered list of <see cref="RenderBackendType"/> candidates to evaluate.</returns>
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
    /// Evaluates each candidate Win32 backend in priority order and guarantees a working
    /// <see cref="ISurfacePresenter"/> by falling back to <see cref="Win32SoftwarePresenter"/>
    /// whenever GPU contexts are unavailable, unsupported, or blacklisted.
    /// </summary>
    /// <param name="hwnd">Target Win32 window handle (or <see cref="IntPtr.Zero"/> for headless testing).</param>
    /// <param name="width">Initial surface width in physical pixels.</param>
    /// <param name="height">Initial surface height in physical pixels.</param>
    /// <param name="options">
    /// Platform backend preferences, performance mode, and frame-rate policy;
    /// when <see langword="null"/>, default <see cref="MacPlatformOptions"/> are applied.
    /// </param>
    /// <param name="preferDirectComposition">
    /// When <see langword="true"/>, prefers ANGLE DirectComposition surfaces for per-pixel alpha transparency.
    /// </param>
    /// <returns>
    /// A tuple containing the initialized <see cref="ISurfacePresenter"/> and the structured
    /// <see cref="BackendSelectionResult"/> diagnostics recording every candidate attempt.
    /// </returns>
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
            RecordStartupFallbackIfNeeded(diagnostics);
            return (presenter, diagnostics);
        }

        // Ultimate safety net: always return a functioning zero-copy software DIB presenter.
        string safetyNetReason = BuildFallbackReasonSummary(
            diagnostics.Attempts,
            RenderBackendType.Software,
            "All candidate Win32 backends failed; forced Software DIB fallback.");
        ISurfacePresenter fallback = CreateSoftwareFallback(hwnd, width, height, safetyNetReason);
        ApplyInitialSurfacePolicy(fallback, options);
        var attempts = new List<BackendAttemptRecord>(diagnostics.Attempts)
        {
            new BackendAttemptRecord(RenderBackendType.Software, true, fallback.RendererDescription)
        };
        return (fallback, new BackendSelectionResult(RenderBackendType.Software, fallback.RendererDescription, attempts));
    }

    /// <summary>
    /// Creates a zero-copy Win32 Software DIB <see cref="ISurfacePresenter"/> for self-healing runtime recovery
    /// when a GPU backend (such as <see cref="Win32AngleEglPresenter"/> or <see cref="Win32WglPresenter"/>)
    /// reports unrecoverable device or context loss, annotating <see cref="ISurfacePresenter.RendererDescription"/>
    /// with <paramref name="fallbackReason"/> and updating fallback telemetry.
    /// </summary>
    /// <param name="hwnd">Target Win32 window handle (or <see cref="IntPtr.Zero"/> for headless testing).</param>
    /// <param name="pixelWidth">Surface width in physical pixels (clamped to at least 1).</param>
    /// <param name="pixelHeight">Surface height in physical pixels (clamped to at least 1).</param>
    /// <param name="fallbackReason">Diagnostic reason describing why the GPU backend transitioned to Software.</param>
    /// <returns>An active <see cref="ISurfacePresenter"/> backed by <see cref="Win32SoftwarePresenter"/>.</returns>
    public static ISurfacePresenter CreateSoftwareFallback(
        IntPtr hwnd,
        int pixelWidth,
        int pixelHeight,
        string? fallbackReason = null)
    {
        int safeWidth = Math.Max(1, pixelWidth);
        int safeHeight = Math.Max(1, pixelHeight);
        string normalizedReason = NormalizeFallbackReason(fallbackReason, DefaultRuntimeFallbackReason);

        var softwarePresenter = new Win32SoftwarePresenter(hwnd, safeWidth, safeHeight);
        var fallbackPresenter = new FallbackSoftwareSurfacePresenter(softwarePresenter, normalizedReason);
        RecordFallbackTransition(normalizedReason);
        return fallbackPresenter;
    }

    /// <summary>
    /// Creates a zero-copy Win32 Software DIB fallback presenter alongside structured <see cref="BackendSelectionResult"/>
    /// diagnostics and optional <see cref="MacPlatformOptions"/> surface policy application.
    /// </summary>
    /// <param name="hwnd">Target Win32 window handle (or <see cref="IntPtr.Zero"/> for headless testing).</param>
    /// <param name="pixelWidth">Surface width in physical pixels (clamped to at least 1).</param>
    /// <param name="pixelHeight">Surface height in physical pixels (clamped to at least 1).</param>
    /// <param name="fallbackReason">Diagnostic reason describing why the GPU backend transitioned to Software.</param>
    /// <param name="failedBackend">Optional GPU backend that suffered unrecoverable context/device loss.</param>
    /// <param name="options">Optional platform options used to apply initial performance mode and VSync policy.</param>
    /// <returns>The created fallback software presenter paired with diagnostic selection metadata.</returns>
    public static (ISurfacePresenter Presenter, BackendSelectionResult Diagnostics) CreateSoftwareFallbackWithDiagnostics(
        IntPtr hwnd,
        int pixelWidth,
        int pixelHeight,
        string? fallbackReason = null,
        RenderBackendType? failedBackend = null,
        MacPlatformOptions? options = null)
    {
        string normalizedReason = NormalizeFallbackReason(fallbackReason, DefaultRuntimeFallbackReason);
        ISurfacePresenter presenter = CreateSoftwareFallback(hwnd, pixelWidth, pixelHeight, normalizedReason);

        if (options != null)
            ApplyInitialSurfacePolicy(presenter, options);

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
    /// Orchestrates unified self-healing presenter recovery following GPU context or surface loss.
    /// When <paramref name="forceSoftwareFallback"/> is <see langword="true"/>, transitions directly to
    /// zero-copy Software DIB via <see cref="CreateSoftwareFallbackWithDiagnostics"/>; otherwise re-evaluates
    /// configured backends via <see cref="CreatePresenter"/> while preserving fallback telemetry.
    /// </summary>
    /// <param name="hwnd">Target Win32 window handle.</param>
    /// <param name="pixelWidth">Surface width in physical pixels.</param>
    /// <param name="pixelHeight">Surface height in physical pixels.</param>
    /// <param name="options">Platform backend and performance options.</param>
    /// <param name="preferDirectComposition">Whether to prefer ANGLE DirectComposition for per-pixel transparency.</param>
    /// <param name="forceSoftwareFallback">When <see langword="true"/>, bypasses GPU retries and transitions directly to Software DIB.</param>
    /// <param name="lossReason">Optional diagnostic reason describing the triggering context/device loss.</param>
    /// <param name="lostBackend">Optional previously active GPU backend that reported context loss.</param>
    /// <returns>The recovered presenter and its corresponding <see cref="BackendSelectionResult"/> diagnostics.</returns>
    public static (ISurfacePresenter Presenter, BackendSelectionResult Diagnostics) RecoverPresenter(
        IntPtr hwnd,
        int pixelWidth,
        int pixelHeight,
        MacPlatformOptions? options,
        bool preferDirectComposition,
        bool forceSoftwareFallback,
        string? lossReason = null,
        RenderBackendType? lostBackend = null)
    {
        MacPlatformOptions effectiveOptions = options ?? new MacPlatformOptions();
        if (forceSoftwareFallback)
        {
            return CreateSoftwareFallbackWithDiagnostics(
                hwnd,
                pixelWidth,
                pixelHeight,
                lossReason,
                lostBackend,
                effectiveOptions);
        }

        var (presenter, diagnostics) = CreatePresenter(
            hwnd,
            pixelWidth,
            pixelHeight,
            effectiveOptions,
            preferDirectComposition);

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

    /// <summary>
    /// Zero-copy software DIB presenter decorator used for runtime GPU-to-Software fallback transitions,
    /// preserving full <see cref="IRetainedSurfaceCapability"/> and <see cref="IDirtyRectPresentCapability"/>
    /// behavior while surfacing the diagnostic fallback reason in <see cref="RendererDescription"/>.
    /// </summary>
    private sealed class FallbackSoftwareSurfacePresenter : ISurfacePresenter, IRetainedSurfaceCapability, IDirtyRectPresentCapability
    {
        private readonly Win32SoftwarePresenter _inner;
        private readonly string _fallbackReason;
        private readonly string _initialBaseDescription;
        private readonly string _initialFullDescription;

        public FallbackSoftwareSurfacePresenter(Win32SoftwarePresenter inner, string fallbackReason)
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
