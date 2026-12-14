using System.Diagnostics;
using System.Runtime.InteropServices;
using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Core;
using MacUI.Sharp.Platform;
using MacUI.Sharp.Skia;
using SkiaSharp;

namespace MacUI.Sharp.Win32;

/// <summary>
/// Hardware-accelerated Win32 surface presenter using native OpenGL (WGL) and Skia GPU,
/// with self-healing GPU context-loss recovery (<c>glGetGraphicsResetStatusARB</c> /
/// <c>glGetGraphicsResetStatus</c>, <c>wglMakeCurrent</c>, and <c>SwapBuffers</c> monitoring).
/// </summary>
public sealed class Win32WglPresenter : ISurfacePresenter, IRetainedSurfaceCapability
{
    private const int MaxRecoveryAttemptsPerWindow = 3;
    private const double RecoveryWindowSeconds = 10.0;
    private static readonly long RecoveryWindowTicks =
        Stopwatch.Frequency > 0
            ? (long)(Stopwatch.Frequency * RecoveryWindowSeconds)
            : TimeSpan.TicksPerSecond * 10L;

#if !NET8_0_OR_GREATER
    [UnmanagedFunctionPointer(CallingConvention.Winapi)]
    private delegate int WglSwapIntervalExtDelegate(int interval);

    [UnmanagedFunctionPointer(CallingConvention.Winapi)]
    private delegate uint GlGetGraphicsResetStatusDelegate();
#endif

    private struct WglContextResources
    {
        public readonly IntPtr Hdc;
        public readonly IntPtr Hglrc;
#if NET8_0_OR_GREATER
        public readonly IntPtr WglSwapIntervalPtr;
        public readonly IntPtr GlGetGraphicsResetStatusPtr;
#else
        public readonly WglSwapIntervalExtDelegate? WglSwapInterval;
        public readonly GlGetGraphicsResetStatusDelegate? GlGetGraphicsResetStatus;
#endif
        public readonly GRGlInterface GlInterface;
        public readonly SkiaSurfaceHost SurfaceHost;
        public readonly string Description;

#if NET8_0_OR_GREATER
        public WglContextResources(
            IntPtr hdc,
            IntPtr hglrc,
            IntPtr wglSwapIntervalPtr,
            IntPtr glGetGraphicsResetStatusPtr,
            GRGlInterface glInterface,
            SkiaSurfaceHost surfaceHost,
            string description)
        {
            Hdc = hdc;
            Hglrc = hglrc;
            WglSwapIntervalPtr = wglSwapIntervalPtr;
            GlGetGraphicsResetStatusPtr = glGetGraphicsResetStatusPtr;
            GlInterface = glInterface;
            SurfaceHost = surfaceHost;
            Description = description;
        }
#else
        public WglContextResources(
            IntPtr hdc,
            IntPtr hglrc,
            WglSwapIntervalExtDelegate? wglSwapInterval,
            GlGetGraphicsResetStatusDelegate? glGetGraphicsResetStatus,
            GRGlInterface glInterface,
            SkiaSurfaceHost surfaceHost,
            string description)
        {
            Hdc = hdc;
            Hglrc = hglrc;
            WglSwapInterval = wglSwapInterval;
            GlGetGraphicsResetStatus = glGetGraphicsResetStatus;
            GlInterface = glInterface;
            SurfaceHost = surfaceHost;
            Description = description;
        }
#endif
    }

    private readonly int _ownerThreadId;
    private readonly IntPtr _hwnd;
    private readonly bool _enableDriverBlacklist;
    private readonly string[] _additionalBlacklistedRenderers;
    private readonly long[] _recoveryAttemptTimestamps = new long[MaxRecoveryAttemptsPerWindow];

    private IntPtr _hdc;
    private IntPtr _hglrc;
#if NET8_0_OR_GREATER
    private unsafe delegate* unmanaged[Stdcall]<int, int> _wglSwapInterval;
    private unsafe delegate* unmanaged[Stdcall]<uint> _glGetGraphicsResetStatus;
#else
    private WglSwapIntervalExtDelegate? _wglSwapInterval;
    private GlGetGraphicsResetStatusDelegate? _glGetGraphicsResetStatus;
#endif
    private GRGlInterface? _glInterface;
    private SkiaSurfaceHost? _surfaceHost;

    private int _recoveryAttemptCount;
    private int _width;
    private int _height;
    private volatile bool _desiredVsyncEnabled;
    private bool _appliedVsyncEnabled;
    private volatile int _desiredPerformanceMode;
    private MacPerformanceMode _appliedPerformanceMode;
    private SkiaMacCanvas? _activeCanvas;
    private volatile bool _needsSurfaceReset;
    private bool _isRecovering;
    private bool _unrecoverableEventRaised;
    private int _disposedFlag;
    private volatile bool _disposed;

    private Win32WglPresenter(
        IntPtr hwnd,
        WglContextResources resources,
        bool vsyncEnabled,
        MacPerformanceMode performanceMode,
        bool enableDriverBlacklist,
        string[] additionalBlacklistedRenderers,
        int width,
        int height)
    {
        _ownerThreadId = Environment.CurrentManagedThreadId;
        _hwnd = hwnd;
        _enableDriverBlacklist = enableDriverBlacklist;
        _additionalBlacklistedRenderers = additionalBlacklistedRenderers;
        _desiredVsyncEnabled = vsyncEnabled;
        _desiredPerformanceMode = (int)performanceMode;
        RendererDescription = resources.Description;
        ApplyContextResources(resources, width, height, performanceMode, vsyncEnabled);
    }

    public RenderBackendType BackendType => RenderBackendType.Wgl;
    public string RendererDescription { get; private set; }

    /// <summary>
    /// Gets the total number of successful in-place WGL GPU context recoveries performed by this presenter.
    /// </summary>
    public int DeviceResetCount { get; private set; }

    /// <summary>
    /// Gets a value indicating whether the WGL GPU context entered an unrecoverable lost state
    /// requiring the host window to fall back (for example, to <see cref="Win32SoftwarePresenter"/>).
    /// </summary>
    public bool IsContextLost { get; private set; }

    /// <summary>
    /// Gets the diagnostic message for the most recent graphics error or context reset observed, if any.
    /// </summary>
    public string? LastGraphicsError { get; private set; }

    /// <summary>
    /// Raised after a lost WGL GPU context and its <see cref="SkiaSurfaceHost"/> are rebuilt in place.
    /// </summary>
    public event Action<string>? DeviceLossRecovered;

    /// <summary>
    /// Raised when the WGL GPU context cannot be rebuilt within the bounded recovery budget so the
    /// host window can fall back to <see cref="Win32SoftwarePresenter"/>.
    /// </summary>
    public event Action<string>? UnrecoverableDeviceLoss;

    public bool NeedsSurfaceReset =>
        _needsSurfaceReset ||
        IsContextLost ||
        (!_disposed && (_surfaceHost == null || _surfaceHost.IsGpuContextLost));

    public bool SupportsPreservedBackBuffer =>
        !_disposed && !NeedsSurfaceReset && _surfaceHost != null && _surfaceHost.SupportsPreservedBackBuffer;

    public bool IsRetainedGpuLayerActive =>
        !_disposed && !NeedsSurfaceReset && _surfaceHost != null && _surfaceHost.IsRetainedGpuLayerActive;

    public long GpuResourceCacheBytes =>
        _disposed || NeedsSurfaceReset || _surfaceHost == null ? 0L : _surfaceHost.GpuResourceCacheBytes;

    /// <summary>
    /// Evaluates whether a <c>glGetGraphicsResetStatusARB</c> / <c>glGetGraphicsResetStatus</c>
    /// status code indicates a GPU context reset (<see cref="Win32Native.GL_GUILTY_CONTEXT_RESET_ARB"/>,
    /// <see cref="Win32Native.GL_INNOCENT_CONTEXT_RESET_ARB"/>, or
    /// <see cref="Win32Native.GL_UNKNOWN_CONTEXT_RESET_ARB"/>).
    /// </summary>
    public static bool IsGraphicsResetStatus(uint glResetStatus) =>
        glResetStatus == Win32Native.GL_GUILTY_CONTEXT_RESET_ARB ||
        glResetStatus == Win32Native.GL_INNOCENT_CONTEXT_RESET_ARB ||
        glResetStatus == Win32Native.GL_UNKNOWN_CONTEXT_RESET_ARB;

    public static (Win32WglPresenter? Presenter, string Description, string? FailureReason) TryCreate(
        IntPtr hwnd,
        int width,
        int height,
        MacPlatformOptions options)
    {
        options ??= new MacPlatformOptions();

        if (!PlatformInfo.IsWindows)
            return (null, string.Empty, "WGL is only supported on Windows.");

        if (hwnd == IntPtr.Zero)
            return (null, string.Empty, "Window handle is null.");

        int safeW = Math.Max(1, width);
        int safeH = Math.Max(1, height);

        int normalizedFps = MacPerformancePolicy.NormalizeTargetFps(options.TargetFps);
        MacFrameRateLimitMode initialFpsMode =
            options.FrameRateMode == MacFrameRateLimitMode.AutoVSync && normalizedFps > 0
                ? MacFrameRateLimitMode.FixedCap
                : options.FrameRateMode;
        bool initialVsync = MacPerformancePolicy.ShouldEnableVSync(
            options.PerformanceMode,
            initialFpsMode,
            normalizedFps,
            Win32Native.QueryMonitorRefreshRate(hwnd));

        string[] additionalBlacklisted = SnapshotAdditionalBlacklistedRenderers(options.AdditionalBlacklistedRenderers);

        var (resources, failureReason) = TryInitializeWglContext(
            hwnd,
            safeW,
            safeH,
            options.EnableDriverBlacklist,
            additionalBlacklisted,
            options.PerformanceMode,
            initialVsync,
            isRebuild: false);

        if (!resources.HasValue)
            return (null, string.Empty, failureReason);

        WglContextResources initialized = resources.Value;
        var presenter = new Win32WglPresenter(
            hwnd,
            initialized,
            initialVsync,
            options.PerformanceMode,
            options.EnableDriverBlacklist,
            additionalBlacklisted,
            safeW,
            safeH);

        return (presenter, initialized.Description, null);
    }

    public IMacCanvas? BeginFrame(int pixelWidth, int pixelHeight, float dpiScale)
    {
        if (_disposed || IsContextLost || _needsSurfaceReset)
            return null;

        if (Environment.CurrentManagedThreadId != _ownerThreadId)
            return null;

        int safeW = Math.Max(1, pixelWidth);
        int safeH = Math.Max(1, pixelHeight);
        bool recoveredThisFrame = false;

        if (_surfaceHost == null || _surfaceHost.IsGpuContextLost)
        {
            if (!IsWindowAlive())
                return null;

            if (!TryRecoverFromContextLoss("Skia GPU context was abandoned before BeginFrame.", safeW, safeH))
                return null;

            recoveredThisFrame = true;
        }
        else if (_hdc == IntPtr.Zero || _hglrc == IntPtr.Zero || !Win32Native.wglMakeCurrent(_hdc, _hglrc))
        {
            int win32Err = (_hdc != IntPtr.Zero && _hglrc != IntPtr.Zero) ? Marshal.GetLastWin32Error() : 0;
            if (!IsWindowAlive())
                return null;

            string reason = (_hdc == IntPtr.Zero || _hglrc == IntPtr.Zero)
                ? "WGL context handle was null during BeginFrame."
                : $"wglMakeCurrent failed during BeginFrame (Win32 error 0x{win32Err:X8}).";

            if (!TryRecoverFromContextLoss(reason, safeW, safeH))
                return null;

            recoveredThisFrame = true;
        }
        else
        {
            uint resetStatus = QueryGraphicsResetStatus();
            if (IsGraphicsResetStatus(resetStatus))
            {
                if (!IsWindowAlive())
                    return null;

                if (!TryRecoverFromContextLoss(
                        $"Graphics reset detected during BeginFrame: {FormatGraphicsResetStatus(resetStatus)}.",
                        safeW,
                        safeH))
                {
                    return null;
                }

                recoveredThisFrame = true;
            }
        }

        if (_disposed || IsContextLost || _needsSurfaceReset || _surfaceHost == null)
            return null;

        if (recoveredThisFrame &&
            (_hdc == IntPtr.Zero || _hglrc == IntPtr.Zero || !Win32Native.wglMakeCurrent(_hdc, _hglrc)))
        {
            return null;
        }

        ApplyPendingContextStateOnCurrentThread();

        if (safeW != _width || safeH != _height)
        {
            _width = safeW;
            _height = safeH;
            try
            {
                _surfaceHost.Resize(safeW, safeH, 0);
            }
            catch (Exception ex)
            {
                if (!IsWindowAlive())
                    return null;

                if (!TryRecoverFromContextLoss($"Skia surface resize failed during BeginFrame: {ex.Message}", safeW, safeH))
                    return null;

                if (_disposed || IsContextLost || _needsSurfaceReset || _surfaceHost == null)
                    return null;

                if (_hdc == IntPtr.Zero || _hglrc == IntPtr.Zero || !Win32Native.wglMakeCurrent(_hdc, _hglrc))
                    return null;
            }
        }

        if (_surfaceHost.IsGpuContextLost)
        {
            if (!IsWindowAlive())
                return null;

            if (!TryRecoverFromContextLoss("Skia reported GPU context loss during BeginFrame.", safeW, safeH))
                return null;

            if (_disposed || IsContextLost || _needsSurfaceReset || _surfaceHost == null)
                return null;

            if (_hdc == IntPtr.Zero || _hglrc == IntPtr.Zero || !Win32Native.wglMakeCurrent(_hdc, _hglrc))
                return null;
        }

        try
        {
            _activeCanvas = _surfaceHost.BorrowCanvas();
        }
        catch (Exception ex)
        {
            if (!IsWindowAlive())
                return null;

            if (!TryRecoverFromContextLoss($"Skia BorrowCanvas failed during BeginFrame: {ex.Message}", safeW, safeH))
                return null;

            if (_disposed || IsContextLost || _needsSurfaceReset || _surfaceHost == null)
                return null;

            if (_hdc == IntPtr.Zero || _hglrc == IntPtr.Zero || !Win32Native.wglMakeCurrent(_hdc, _hglrc))
                return null;

            try
            {
                _activeCanvas = _surfaceHost.BorrowCanvas();
            }
            catch (Exception retryEx)
            {
                string retryFailure = $"Skia BorrowCanvas failed immediately after WGL recovery: {retryEx.Message}";
                MarkUnrecoverableState(retryFailure);
                RaiseUnrecoverableDeviceLoss(retryFailure);
                return null;
            }
        }

        SKCanvas nativeCanvas = _activeCanvas.NativeCanvas;
        if (nativeCanvas.SaveCount > 1)
            nativeCanvas.RestoreToCount(1);
        nativeCanvas.ResetMatrix();
        _activeCanvas.Save();
        if (dpiScale > 0f && Math.Abs(dpiScale - 1f) > 0.001f)
            _activeCanvas.Scale(dpiScale, dpiScale);

        return _activeCanvas;
    }

    public void EndFrame()
    {
        if (_disposed)
            return;

        if (_activeCanvas != null)
        {
            try
            {
                _activeCanvas.Restore();
            }
            catch
            {
                // Ignore canvas restore errors if the GPU surface was lost mid-frame.
            }

            _activeCanvas = null;
        }

        if (IsContextLost || _needsSurfaceReset || Environment.CurrentManagedThreadId != _ownerThreadId)
            return;

        if (_hdc == IntPtr.Zero || _hglrc == IntPtr.Zero || !Win32Native.wglMakeCurrent(_hdc, _hglrc))
        {
            int win32Err = (_hdc != IntPtr.Zero && _hglrc != IntPtr.Zero) ? Marshal.GetLastWin32Error() : 0;
            if (IsWindowAlive())
            {
                string reason = (_hdc == IntPtr.Zero || _hglrc == IntPtr.Zero)
                    ? "WGL context handle was null during EndFrame."
                    : $"wglMakeCurrent failed during EndFrame (Win32 error 0x{win32Err:X8}).";
                TryRecoverFromContextLoss(reason, _width, _height);
            }
            return;
        }

        uint preFlushResetStatus = QueryGraphicsResetStatus();
        if (IsGraphicsResetStatus(preFlushResetStatus))
        {
            if (IsWindowAlive())
            {
                TryRecoverFromContextLoss(
                    $"Graphics reset detected before EndFrame flush: {FormatGraphicsResetStatus(preFlushResetStatus)}.",
                    _width,
                    _height);
            }
            return;
        }

        if (_surfaceHost == null || _surfaceHost.IsGpuContextLost)
        {
            if (IsWindowAlive())
                TryRecoverFromContextLoss("Skia GPU context lost before EndFrame flush.", _width, _height);
            return;
        }

        try
        {
            _surfaceHost.Flush();
        }
        catch (Exception ex)
        {
            if (IsWindowAlive())
                TryRecoverFromContextLoss($"Skia Flush failed during EndFrame: {ex.Message}", _width, _height);
            return;
        }

        if (_surfaceHost.IsGpuContextLost)
        {
            if (IsWindowAlive())
                TryRecoverFromContextLoss("Skia reported GPU context loss after Flush.", _width, _height);
            return;
        }

        if (!Win32Native.SwapBuffers(_hdc))
        {
            int win32Err = Marshal.GetLastWin32Error();
            if (IsWindowAlive())
            {
                uint postFailResetStatus = QueryGraphicsResetStatus();
                string reason = IsGraphicsResetStatus(postFailResetStatus)
                    ? $"SwapBuffers failed during EndFrame (Win32 error 0x{win32Err:X8}, {FormatGraphicsResetStatus(postFailResetStatus)})."
                    : $"SwapBuffers failed during EndFrame (Win32 error 0x{win32Err:X8}).";
                TryRecoverFromContextLoss(reason, _width, _height);
            }
            return;
        }

        uint postPresentResetStatus = QueryGraphicsResetStatus();
        if (IsGraphicsResetStatus(postPresentResetStatus))
        {
            if (IsWindowAlive())
            {
                TryRecoverFromContextLoss(
                    $"Graphics reset detected after SwapBuffers: {FormatGraphicsResetStatus(postPresentResetStatus)}.",
                    _width,
                    _height);
            }
        }
    }

    public void ApplyPerformanceMode(MacPerformanceMode mode)
    {
        if (_disposed)
            return;

        _desiredPerformanceMode = (int)mode;
        if (Environment.CurrentManagedThreadId != _ownerThreadId ||
            IsContextLost ||
            _needsSurfaceReset ||
            _surfaceHost == null ||
            _hdc == IntPtr.Zero ||
            _hglrc == IntPtr.Zero)
        {
            return;
        }

        if (_appliedPerformanceMode == mode)
            return;

        if (!Win32Native.wglMakeCurrent(_hdc, _hglrc))
            return;

        _surfaceHost.ApplyPerformanceMode(mode);
        _appliedPerformanceMode = mode;
    }

    public void SetVSyncEnabled(bool enabled)
    {
        if (_disposed)
            return;

        _desiredVsyncEnabled = enabled;
        if (Environment.CurrentManagedThreadId != _ownerThreadId ||
            IsContextLost ||
            _needsSurfaceReset ||
            _hdc == IntPtr.Zero ||
            _hglrc == IntPtr.Zero)
        {
            return;
        }

        if (_appliedVsyncEnabled == enabled)
            return;

        if (!HasSwapInterval)
        {
            _appliedVsyncEnabled = enabled;
            return;
        }

        if (Win32Native.wglMakeCurrent(_hdc, _hglrc))
        {
            ApplySwapInterval(enabled);
            _appliedVsyncEnabled = enabled;
        }
    }

    public void PurgeIdleResources()
    {
        if (_disposed ||
            IsContextLost ||
            _needsSurfaceReset ||
            Environment.CurrentManagedThreadId != _ownerThreadId ||
            _surfaceHost == null ||
            _hdc == IntPtr.Zero ||
            _hglrc == IntPtr.Zero)
        {
            return;
        }

        if (Win32Native.wglMakeCurrent(_hdc, _hglrc))
            _surfaceHost.PurgeIdleResources();
    }

    private void ApplyPendingContextStateOnCurrentThread()
    {
        if (_surfaceHost == null)
            return;

        var desiredMode = (MacPerformanceMode)_desiredPerformanceMode;
        if (_appliedPerformanceMode != desiredMode)
        {
            _surfaceHost.ApplyPerformanceMode(desiredMode);
            _appliedPerformanceMode = desiredMode;
        }

        bool desiredVsync = _desiredVsyncEnabled;
        if (_appliedVsyncEnabled != desiredVsync)
        {
            ApplySwapInterval(desiredVsync);
            _appliedVsyncEnabled = desiredVsync;
        }
    }

    public void Resize(int pixelWidth, int pixelHeight)
    {
        if (_disposed ||
            IsContextLost ||
            _needsSurfaceReset ||
            Environment.CurrentManagedThreadId != _ownerThreadId)
        {
            return;
        }

        int safeW = Math.Max(1, pixelWidth);
        int safeH = Math.Max(1, pixelHeight);
        if (safeW == _width && safeH == _height)
            return;

        if (_surfaceHost == null || _hdc == IntPtr.Zero || _hglrc == IntPtr.Zero)
        {
            if (IsWindowAlive())
                TryRecoverFromContextLoss("WGL surface or context was null during Resize.", safeW, safeH);
            return;
        }

        if (Win32Native.wglMakeCurrent(_hdc, _hglrc))
        {
            uint resetStatus = QueryGraphicsResetStatus();
            if (IsGraphicsResetStatus(resetStatus))
            {
                if (IsWindowAlive())
                {
                    TryRecoverFromContextLoss(
                        $"Graphics reset detected during Resize: {FormatGraphicsResetStatus(resetStatus)}.",
                        safeW,
                        safeH);
                }
                return;
            }

            try
            {
                _surfaceHost.Resize(safeW, safeH, 0);
                _width = safeW;
                _height = safeH;
            }
            catch (Exception ex)
            {
                if (IsWindowAlive())
                    TryRecoverFromContextLoss($"Skia Resize failed: {ex.Message}", safeW, safeH);
            }
        }
        else
        {
            int win32Err = Marshal.GetLastWin32Error();
            if (IsWindowAlive())
                TryRecoverFromContextLoss($"wglMakeCurrent failed during Resize (Win32 error 0x{win32Err:X8}).", safeW, safeH);
        }
    }

    internal SKImage? TryCaptureGpuRasterSnapshot(int pixelWidth, int pixelHeight, Action<IMacCanvas> renderAction)
    {
        if (_disposed ||
            NeedsSurfaceReset ||
            _surfaceHost == null ||
            renderAction == null ||
            pixelWidth <= 0 ||
            pixelHeight <= 0 ||
            _hdc == IntPtr.Zero ||
            _hglrc == IntPtr.Zero)
        {
            return null;
        }

        GRContext? grContext = _surfaceHost.GrContext;
        if (grContext == null || !Win32Native.wglMakeCurrent(_hdc, _hglrc))
            return null;

        if (IsGraphicsResetStatus(QueryGraphicsResetStatus()))
            return null;

        try
        {
            var info = new SKImageInfo(pixelWidth, pixelHeight, SKColorType.Rgba8888, SKAlphaType.Premul);
            using var surfaceProps = new SKSurfaceProperties(SKPixelGeometry.Unknown);
            using SKSurface? gpuSurface = SKSurface.Create(
                (GRRecordingContext)grContext,
                budgeted: true,
                info,
                sampleCount: 0,
                origin: GRSurfaceOrigin.TopLeft,
                props: surfaceProps,
                shouldCreateWithMips: false);
            if (gpuSurface == null)
                return null;

            gpuSurface.Canvas.Clear(SKColors.Transparent);
            using (SkiaFontCache.SuppressLcdSubpixel())
            using (var canvas = new SkiaMacCanvas(gpuSurface.Canvas, null, null, null, grContext) { PerformanceMode = _surfaceHost.PerformanceMode })
            {
                renderAction(canvas);
            }

            gpuSurface.Flush();
            grContext.Flush();

            var rasterInfo = new SKImageInfo(pixelWidth, pixelHeight, SKColorType.Bgra8888, SKAlphaType.Premul);
            using var rasterBitmap = new SKBitmap(rasterInfo);
            if (!gpuSurface.ReadPixels(rasterInfo, rasterBitmap.GetPixels(), rasterBitmap.RowBytes, 0, 0))
                return null;

            return SKImage.FromBitmap(rasterBitmap);
        }
        catch
        {
            return null;
        }
    }

    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposedFlag, 1) != 0)
            return;

        _disposed = true;
        _activeCanvas = null;

        if (Environment.CurrentManagedThreadId != _ownerThreadId)
        {
            // Never issue cross-thread WGL/GL calls from off the owning thread.
            // Mark abandoned and dispose Skia wrappers cleanly without touching native GL driver state.
            _needsSurfaceReset = true;
            ClearProbedFunctions();
            _surfaceHost?.AbandonGpuContext();
            _surfaceHost?.Dispose();
            _surfaceHost = null;
            _glInterface?.Dispose();
            _glInterface = null;
            return;
        }

        DestroyActiveResources(abandonSkiaContext: _needsSurfaceReset || IsContextLost);
    }

    private bool IsWindowAlive() => _hwnd != IntPtr.Zero && Win32Native.IsWindow(_hwnd);

    private void ApplyContextResources(
        WglContextResources resources,
        int width,
        int height,
        MacPerformanceMode performanceMode,
        bool vsyncEnabled)
    {
        _hdc = resources.Hdc;
        _hglrc = resources.Hglrc;
#if NET8_0_OR_GREATER
        unsafe
        {
            _wglSwapInterval = (delegate* unmanaged[Stdcall]<int, int>)resources.WglSwapIntervalPtr;
            _glGetGraphicsResetStatus = (delegate* unmanaged[Stdcall]<uint>)resources.GlGetGraphicsResetStatusPtr;
        }
#else
        _wglSwapInterval = resources.WglSwapInterval;
        _glGetGraphicsResetStatus = resources.GlGetGraphicsResetStatus;
#endif
        _glInterface = resources.GlInterface;
        _surfaceHost = resources.SurfaceHost;
        _width = width;
        _height = height;
        _appliedPerformanceMode = performanceMode;
        _appliedVsyncEnabled = vsyncEnabled;
        RendererDescription = resources.Description;
    }

    private void ClearProbedFunctions()
    {
#if NET8_0_OR_GREATER
        unsafe
        {
            _wglSwapInterval = null;
            _glGetGraphicsResetStatus = null;
        }
#else
        _wglSwapInterval = null;
        _glGetGraphicsResetStatus = null;
#endif
    }

    private void DestroyActiveResources(bool abandonSkiaContext)
    {
        _activeCanvas = null;

        bool windowAlive = IsWindowAlive();
        SkiaSurfaceHost? surfaceHost = _surfaceHost;
        GRGlInterface? glInterface = _glInterface;
        IntPtr hglrc = _hglrc;
        IntPtr hdc = _hdc;

        _surfaceHost = null;
        _glInterface = null;
        _hglrc = IntPtr.Zero;
        _hdc = IntPtr.Zero;
        ClearProbedFunctions();

        bool madeCurrent = false;
        if (surfaceHost != null)
        {
            if (abandonSkiaContext)
            {
                // Abandon Skia's GPU context before disposing so Skia never issues GL delete commands
                // against a reset/dead context or another open window's active WGL context.
                surfaceHost.AbandonGpuContext();
            }
            else
            {
                madeCurrent = windowAlive &&
                              hdc != IntPtr.Zero &&
                              hglrc != IntPtr.Zero &&
                              Win32Native.wglMakeCurrent(hdc, hglrc);
                if (!madeCurrent)
                    surfaceHost.AbandonGpuContext();
            }

            try
            {
                surfaceHost.Dispose();
            }
            catch
            {
                // Ignore Skia cleanup errors during GPU teardown or context loss.
            }
        }

        if (glInterface != null)
        {
            try
            {
                glInterface.Dispose();
            }
            catch
            {
                // Ignore GL interface teardown errors.
            }
        }

        if (hglrc != IntPtr.Zero)
        {
            if (madeCurrent || abandonSkiaContext)
            {
                try
                {
                    Win32Native.wglMakeCurrent(IntPtr.Zero, IntPtr.Zero);
                }
                catch
                {
                    // Ignore unbind errors on a lost/reset WGL context.
                }
            }

            try
            {
                Win32Native.wglDeleteContext(hglrc);
            }
            catch
            {
                // Ignore delete errors on a lost/reset WGL context.
            }
        }

        if (hdc != IntPtr.Zero && windowAlive)
        {
            try
            {
                Win32Native.ReleaseDC(_hwnd, hdc);
            }
            catch
            {
                // Ignore ReleaseDC errors during teardown.
            }
        }
    }

    private bool TryRecoverFromContextLoss(string triggerReason, int targetWidth, int targetHeight)
    {
        if (_disposed || _isRecovering || IsContextLost || _needsSurfaceReset)
            return false;

        if (Environment.CurrentManagedThreadId != _ownerThreadId)
            return false;

        _isRecovering = true;
        string? recoveredMessage = null;
        string? unrecoverableMessage = null;

        try
        {
            LastGraphicsError = triggerReason;

            // Abandon Skia GPU state and tear down the dead WGL context/surface before rebuilding.
            DestroyActiveResources(abandonSkiaContext: true);

            if (!IsWindowAlive())
            {
                unrecoverableMessage = $"WGL context lost ({triggerReason}); target window is no longer valid.";
                MarkUnrecoverableState(unrecoverableMessage);
                return false;
            }

            int safeW = Math.Max(1, targetWidth);
            int safeH = Math.Max(1, targetHeight);
            var desiredMode = (MacPerformanceMode)_desiredPerformanceMode;
            bool desiredVsync = _desiredVsyncEnabled;

            int attemptsThisCycle = 0;
            string? lastRebuildFailure = null;

            while (TryRecordRecoveryAttempt(Stopwatch.GetTimestamp()))
            {
                attemptsThisCycle++;

                if (!IsWindowAlive())
                {
                    lastRebuildFailure = "Target window was destroyed during WGL recovery.";
                    break;
                }

                var (resources, failureReason) = TryInitializeWglContext(
                    _hwnd,
                    safeW,
                    safeH,
                    _enableDriverBlacklist,
                    _additionalBlacklistedRenderers,
                    desiredMode,
                    desiredVsync,
                    isRebuild: true);

                if (resources.HasValue)
                {
                    WglContextResources rebuilt = resources.Value;
                    ApplyContextResources(rebuilt, safeW, safeH, desiredMode, desiredVsync);
                    DeviceResetCount++;
                    _needsSurfaceReset = false;
                    IsContextLost = false;
                    recoveredMessage =
                        $"WGL context recovered (reset #{DeviceResetCount}, attempt {attemptsThisCycle}/{MaxRecoveryAttemptsPerWindow} in {RecoveryWindowSeconds:0}s window; trigger: {triggerReason}; renderer: {rebuilt.Description}).";
                    return true;
                }

                lastRebuildFailure = failureReason;
            }

            if (attemptsThisCycle == 0)
            {
                unrecoverableMessage =
                    $"WGL context lost ({triggerReason}); recovery budget exhausted ({MaxRecoveryAttemptsPerWindow} attempts within {RecoveryWindowSeconds:0}s window).";
            }
            else
            {
                string detail = string.IsNullOrEmpty(lastRebuildFailure) ? "unknown error" : lastRebuildFailure!;
                unrecoverableMessage =
                    $"WGL context lost ({triggerReason}); self-healing rebuild failed after {attemptsThisCycle} attempt(s) ({_recoveryAttemptCount}/{MaxRecoveryAttemptsPerWindow} in {RecoveryWindowSeconds:0}s window): {detail}";
            }

            MarkUnrecoverableState(unrecoverableMessage);
            return false;
        }
        catch (Exception ex)
        {
            unrecoverableMessage = $"WGL context lost ({triggerReason}); unexpected recovery exception: {ex.Message}";
            MarkUnrecoverableState(unrecoverableMessage);
            return false;
        }
        finally
        {
            _isRecovering = false;

            if (recoveredMessage != null)
                RaiseDeviceLossRecovered(recoveredMessage);
            else if (unrecoverableMessage != null)
                RaiseUnrecoverableDeviceLoss(unrecoverableMessage);
        }
    }

    private void PruneExpiredRecoveryAttempts(long nowTicks)
    {
        int kept = 0;
        for (int i = 0; i < _recoveryAttemptCount; i++)
        {
            long recordedTicks = _recoveryAttemptTimestamps[i];
            long elapsedTicks = nowTicks - recordedTicks;
            if (elapsedTicks >= 0L && elapsedTicks < RecoveryWindowTicks)
                _recoveryAttemptTimestamps[kept++] = recordedTicks;
        }

        for (int i = kept; i < _recoveryAttemptCount; i++)
            _recoveryAttemptTimestamps[i] = 0L;

        _recoveryAttemptCount = kept;
    }

    private bool TryRecordRecoveryAttempt(long nowTicks)
    {
        PruneExpiredRecoveryAttempts(nowTicks);
        if (_recoveryAttemptCount >= MaxRecoveryAttemptsPerWindow)
            return false;

        _recoveryAttemptTimestamps[_recoveryAttemptCount++] = nowTicks;
        return true;
    }

    private void MarkUnrecoverableState(string reason)
    {
        LastGraphicsError = reason;
        _needsSurfaceReset = true;
        IsContextLost = true;
        if (!_disposed)
            _surfaceHost?.AbandonGpuContext();
    }

    private void RaiseDeviceLossRecovered(string message)
    {
        if (_disposed)
            return;

        Action<string>? handler = DeviceLossRecovered;
        if (handler == null)
            return;

        try
        {
            handler(message);
        }
        catch
        {
            // Isolate listener errors from the GPU recovery path.
        }
    }

    private void RaiseUnrecoverableDeviceLoss(string reason)
    {
        if (_unrecoverableEventRaised || _disposed)
            return;

        _unrecoverableEventRaised = true;
        Action<string>? handler = UnrecoverableDeviceLoss;
        if (handler == null)
            return;

        try
        {
            handler(reason);
        }
        catch
        {
            // Isolate listener errors from the GPU fallback path.
        }
    }

    private static (WglContextResources? Resources, string? FailureReason) TryInitializeWglContext(
        IntPtr hwnd,
        int width,
        int height,
        bool enableDriverBlacklist,
        IReadOnlyList<string> additionalBlacklistedRenderers,
        MacPerformanceMode performanceMode,
        bool vsyncEnabled,
        bool isRebuild)
    {
        IntPtr hdc = IntPtr.Zero;
        IntPtr hglrc = IntPtr.Zero;
        bool contextMadeCurrent = false;
        GRGlInterface? glInterface = null;
        SkiaSurfaceHost? surfaceHost = null;

        try
        {
            hdc = Win32Native.GetDC(hwnd);
            if (hdc == IntPtr.Zero)
                return Cleanup($"GetDC failed for WGL window (Win32 error 0x{Marshal.GetLastWin32Error():X8}).");

            var pfd = new Win32Native.PIXELFORMATDESCRIPTOR
            {
#if NET8_0_OR_GREATER
                nSize = GetPixelFormatDescriptorSize(),
#else
                nSize = (ushort)Marshal.SizeOf<Win32Native.PIXELFORMATDESCRIPTOR>(),
#endif
                nVersion = 1,
                dwFlags = Win32Native.PFD_DRAW_TO_WINDOW | Win32Native.PFD_SUPPORT_OPENGL | Win32Native.PFD_DOUBLEBUFFER,
                iPixelType = Win32Native.PFD_TYPE_RGBA,
                cColorBits = 32,
                cAlphaBits = 8,
                cDepthBits = 24,
                cStencilBits = 8,
                iLayerType = Win32Native.PFD_MAIN_PLANE
            };

            if (isRebuild)
            {
                // Win32 permits SetPixelFormat only once per HWND; reuse the active pixel format first.
                hglrc = Win32Native.wglCreateContext(hdc);
                if (hglrc == IntPtr.Zero)
                {
                    int pixelFormat = Win32Native.ChoosePixelFormat(hdc, ref pfd);
                    if (pixelFormat != 0)
                        Win32Native.SetPixelFormat(hdc, pixelFormat, ref pfd);

                    hglrc = Win32Native.wglCreateContext(hdc);
                    if (hglrc == IntPtr.Zero)
                        return Cleanup($"wglCreateContext failed during rebuild (Win32 error 0x{Marshal.GetLastWin32Error():X8}).");
                }
            }
            else
            {
                int pixelFormat = Win32Native.ChoosePixelFormat(hdc, ref pfd);
                if (pixelFormat == 0)
                    return Cleanup("ChoosePixelFormat failed.");

                bool setPixelFormatOk = Win32Native.SetPixelFormat(hdc, pixelFormat, ref pfd);
                int setPixelFormatErr = setPixelFormatOk ? 0 : Marshal.GetLastWin32Error();

                hglrc = Win32Native.wglCreateContext(hdc);
                if (hglrc == IntPtr.Zero)
                {
                    if (!setPixelFormatOk)
                        return Cleanup($"SetPixelFormat failed (Win32 error 0x{setPixelFormatErr:X8}).");

                    return Cleanup($"wglCreateContext failed (Win32 error 0x{Marshal.GetLastWin32Error():X8}).");
                }
            }

            if (!Win32Native.wglMakeCurrent(hdc, hglrc))
                return Cleanup($"wglMakeCurrent failed (Win32 error 0x{Marshal.GetLastWin32Error():X8}).");
            contextMadeCurrent = true;

#if NET8_0_OR_GREATER
            IntPtr resetStatusPtr = TryResolveGraphicsResetStatusPtr();
            uint initialResetStatus = TryInvokeGraphicsResetStatus(resetStatusPtr);
#else
            GlGetGraphicsResetStatusDelegate? resetStatusDelegate = TryResolveGraphicsResetStatus();
            uint initialResetStatus = TryInvokeGraphicsResetStatus(resetStatusDelegate);
#endif
            if (IsGraphicsResetStatus(initialResetStatus))
                return Cleanup($"WGL context reported immediate graphics reset ({FormatGraphicsResetStatus(initialResetStatus)}).");

            IntPtr rendererPtr = Win32Native.glGetString(Win32Native.GL_RENDERER);
            string renderer = rendererPtr != IntPtr.Zero ? (Marshal.PtrToStringAnsi(rendererPtr) ?? "OpenGL") : "OpenGL";

            if (renderer.IndexOf("GDI Generic", StringComparison.OrdinalIgnoreCase) >= 0)
                return Cleanup("WGL resolved Microsoft GDI Generic software OpenGL 1.1; skipping to Software presenter.");

            if (enableDriverBlacklist &&
                GpuDriverBlacklist.IsBlacklisted(renderer, additionalBlacklistedRenderers))
            {
                return Cleanup($"WGL renderer '{renderer}' is blacklisted.");
            }

            glInterface = GRGlInterface.Create();
            if (glInterface == null || !glInterface.Validate())
                return Cleanup("Skia GRGlInterface.Create() failed or did not validate for WGL.");

            surfaceHost = SkiaSurfaceHost.TryCreateGl(
                glInterface,
                0,
                width,
                height,
                samples: 0,
                stencilBits: 8,
                enableRetainedLayer: true,
                requiresPerPixelAlpha: false);
            if (surfaceHost == null)
                return Cleanup("SkiaSurfaceHost.TryCreateGl failed for WGL context.");

            surfaceHost.ApplyPerformanceMode(performanceMode);

#if NET8_0_OR_GREATER
            IntPtr wglSwapIntervalPtr = TryResolveSwapIntervalPtr();
            TryApplySwapInterval(wglSwapIntervalPtr, vsyncEnabled);
#else
            WglSwapIntervalExtDelegate? wglSwapInterval = TryResolveSwapInterval();
            TryApplySwapInterval(wglSwapInterval, vsyncEnabled);
#endif

            IntPtr versionPtr = Win32Native.glGetString(Win32Native.GL_VERSION);
            string version = versionPtr != IntPtr.Zero ? (Marshal.PtrToStringAnsi(versionPtr) ?? string.Empty) : string.Empty;
            string description = string.IsNullOrEmpty(version) ? $"WGL ({renderer})" : $"WGL {version} ({renderer})";

            var resources = new WglContextResources(
                hdc,
                hglrc,
#if NET8_0_OR_GREATER
                wglSwapIntervalPtr,
                resetStatusPtr,
#else
                wglSwapInterval,
                resetStatusDelegate,
#endif
                glInterface,
                surfaceHost,
                description);

            return (resources, null);
        }
        catch (Exception ex)
        {
            return Cleanup($"WGL initialization exception: {ex.Message}");
        }

        (WglContextResources?, string?) Cleanup(string reason)
        {
            bool windowAlive = hwnd != IntPtr.Zero && Win32Native.IsWindow(hwnd);
            bool madeCurrent = false;
            if (surfaceHost != null)
            {
                madeCurrent = windowAlive &&
                              hdc != IntPtr.Zero &&
                              hglrc != IntPtr.Zero &&
                              Win32Native.wglMakeCurrent(hdc, hglrc);
                if (!madeCurrent)
                    surfaceHost.AbandonGpuContext();
                try
                {
                    surfaceHost.Dispose();
                }
                catch
                {
                    // Ignore Skia cleanup errors during failed initialization.
                }
            }

            try
            {
                glInterface?.Dispose();
            }
            catch
            {
                // Ignore GL interface cleanup errors.
            }

            if (hglrc != IntPtr.Zero)
            {
                if (madeCurrent || (surfaceHost == null && contextMadeCurrent))
                {
                    try
                    {
                        Win32Native.wglMakeCurrent(IntPtr.Zero, IntPtr.Zero);
                    }
                    catch
                    {
                        // Ignore unbind errors during cleanup.
                    }
                }

                try
                {
                    Win32Native.wglDeleteContext(hglrc);
                }
                catch
                {
                    // Ignore context deletion errors during cleanup.
                }
            }

            if (hdc != IntPtr.Zero && windowAlive)
            {
                try
                {
                    Win32Native.ReleaseDC(hwnd, hdc);
                }
                catch
                {
                    // Ignore ReleaseDC errors during cleanup.
                }
            }

            return (null, reason);
        }
    }

    private static string[] SnapshotAdditionalBlacklistedRenderers(IReadOnlyList<string>? renderers)
    {
        if (renderers == null || renderers.Count == 0)
            return Array.Empty<string>();

        string[] copy = new string[renderers.Count];
        for (int i = 0; i < renderers.Count; i++)
            copy[i] = renderers[i];
        return copy;
    }

    private static string FormatGraphicsResetStatus(uint glResetStatus)
    {
        if (glResetStatus == Win32Native.GL_NO_ERROR)
            return "GL_NO_ERROR (0x0000)";
        if (glResetStatus == Win32Native.GL_GUILTY_CONTEXT_RESET_ARB)
            return "GL_GUILTY_CONTEXT_RESET_ARB (0x8253)";
        if (glResetStatus == Win32Native.GL_INNOCENT_CONTEXT_RESET_ARB)
            return "GL_INNOCENT_CONTEXT_RESET_ARB (0x8254)";
        if (glResetStatus == Win32Native.GL_UNKNOWN_CONTEXT_RESET_ARB)
            return "GL_UNKNOWN_CONTEXT_RESET_ARB (0x8255)";
        return $"GL reset status 0x{glResetStatus:X4}";
    }

    private static bool IsValidWglProcAddress(IntPtr procPtr)
    {
        long addr = procPtr.ToInt64();
        // wglGetProcAddress returns 0, 1, 2, 3, or -1 on failure.
        return addr > 3L || addr < -1L;
    }

    private bool HasSwapInterval
    {
        get
        {
#if NET8_0_OR_GREATER
            unsafe { return _wglSwapInterval != null; }
#else
            return _wglSwapInterval != null;
#endif
        }
    }

    private void ApplySwapInterval(bool enabled)
    {
#if NET8_0_OR_GREATER
        unsafe { TryApplySwapInterval((IntPtr)_wglSwapInterval, enabled); }
#else
        TryApplySwapInterval(_wglSwapInterval, enabled);
#endif
    }

    private uint QueryGraphicsResetStatus()
    {
#if NET8_0_OR_GREATER
        unsafe { return TryInvokeGraphicsResetStatus((IntPtr)_glGetGraphicsResetStatus); }
#else
        return TryInvokeGraphicsResetStatus(_glGetGraphicsResetStatus);
#endif
    }

#if NET8_0_OR_GREATER
    private static unsafe ushort GetPixelFormatDescriptorSize()
        => (ushort)sizeof(Win32Native.PIXELFORMATDESCRIPTOR);

    private static IntPtr TryResolveSwapIntervalPtr()
    {
        try
        {
            IntPtr procPtr = Win32Native.wglGetProcAddress("wglSwapIntervalEXT");
            if (IsValidWglProcAddress(procPtr))
                return procPtr;
        }
        catch
        {
            // Ignore drivers that do not expose WGL_EXT_swap_control.
        }

        return IntPtr.Zero;
    }

    private static IntPtr TryResolveGraphicsResetStatusPtr()
    {
        try
        {
            IntPtr procPtr = Win32Native.wglGetProcAddress("glGetGraphicsResetStatusARB");
            if (IsValidWglProcAddress(procPtr))
                return procPtr;

            procPtr = Win32Native.wglGetProcAddress("glGetGraphicsResetStatus");
            if (IsValidWglProcAddress(procPtr))
                return procPtr;
        }
        catch
        {
            // Ignore drivers that do not expose ARB_robustness or OpenGL 4.5 core reset status.
        }

        return IntPtr.Zero;
    }

    private static unsafe void TryApplySwapInterval(IntPtr swapIntervalPtr, bool enabled)
    {
        if (swapIntervalPtr == IntPtr.Zero)
            return;

        try
        {
            ((delegate* unmanaged[Stdcall]<int, int>)swapIntervalPtr)(enabled ? 1 : 0);
        }
        catch
        {
            // Ignore driver errors when changing WGL swap interval dynamically.
        }
    }

    private static unsafe uint TryInvokeGraphicsResetStatus(IntPtr resetStatusPtr)
    {
        if (resetStatusPtr == IntPtr.Zero)
            return Win32Native.GL_NO_ERROR;

        try
        {
            return ((delegate* unmanaged[Stdcall]<uint>)resetStatusPtr)();
        }
        catch
        {
            return Win32Native.GL_NO_ERROR;
        }
    }
#else
    private static WglSwapIntervalExtDelegate? TryResolveSwapInterval()
    {
        try
        {
            IntPtr procPtr = Win32Native.wglGetProcAddress("wglSwapIntervalEXT");
            if (IsValidWglProcAddress(procPtr))
                return Marshal.GetDelegateForFunctionPointer<WglSwapIntervalExtDelegate>(procPtr);
        }
        catch
        {
            // Ignore drivers that do not expose WGL_EXT_swap_control.
        }

        return null;
    }

    private static GlGetGraphicsResetStatusDelegate? TryResolveGraphicsResetStatus()
    {
        try
        {
            IntPtr procPtr = Win32Native.wglGetProcAddress("glGetGraphicsResetStatusARB");
            if (!IsValidWglProcAddress(procPtr))
                procPtr = Win32Native.wglGetProcAddress("glGetGraphicsResetStatus");

            if (IsValidWglProcAddress(procPtr))
                return Marshal.GetDelegateForFunctionPointer<GlGetGraphicsResetStatusDelegate>(procPtr);
        }
        catch
        {
            // Ignore drivers that do not expose ARB_robustness or OpenGL 4.5 core reset status.
        }

        return null;
    }

    private static void TryApplySwapInterval(WglSwapIntervalExtDelegate? swapInterval, bool enabled)
    {
        if (swapInterval == null)
            return;

        try
        {
            swapInterval(enabled ? 1 : 0);
        }
        catch
        {
            // Ignore driver errors when changing WGL swap interval dynamically.
        }
    }

    private static uint TryInvokeGraphicsResetStatus(GlGetGraphicsResetStatusDelegate? resetStatus)
    {
        if (resetStatus == null)
            return Win32Native.GL_NO_ERROR;

        try
        {
            return resetStatus();
        }
        catch
        {
            return Win32Native.GL_NO_ERROR;
        }
    }
#endif
}
