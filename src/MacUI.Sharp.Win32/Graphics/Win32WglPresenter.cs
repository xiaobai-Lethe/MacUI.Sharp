using System.Runtime.InteropServices;
using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Core;
using MacUI.Sharp.Platform;
using MacUI.Sharp.Skia;
using SkiaSharp;

namespace MacUI.Sharp.Win32;

/// <summary>
/// Hardware-accelerated Win32 surface presenter using native OpenGL (WGL) and Skia GPU.
/// </summary>
public sealed class Win32WglPresenter : ISurfacePresenter, IRetainedSurfaceCapability
{
#if !NET8_0_OR_GREATER
    [UnmanagedFunctionPointer(CallingConvention.Winapi)]
    private delegate int WglSwapIntervalExtDelegate(int interval);
#endif

    private readonly int _ownerThreadId;
    private readonly IntPtr _hwnd;
    private readonly IntPtr _hdc;
    private readonly IntPtr _hglrc;
#if NET8_0_OR_GREATER
    private readonly unsafe delegate* unmanaged[Stdcall]<int, int> _wglSwapInterval;
#else
    private readonly WglSwapIntervalExtDelegate? _wglSwapInterval;
#endif
    private readonly GRGlInterface _glInterface;
    private readonly SkiaSurfaceHost _surfaceHost;

    private int _width;
    private int _height;
    private volatile bool _desiredVsyncEnabled;
    private bool _appliedVsyncEnabled;
    private volatile int _desiredPerformanceMode;
    private MacPerformanceMode _appliedPerformanceMode;
    private SkiaMacCanvas? _activeCanvas;
    private volatile bool _needsSurfaceReset;
    private int _disposedFlag;
    private volatile bool _disposed;

#if NET8_0_OR_GREATER
    private Win32WglPresenter(
        IntPtr hwnd,
        IntPtr hdc,
        IntPtr hglrc,
        IntPtr wglSwapIntervalPtr,
        bool vsyncEnabled,
        MacPerformanceMode performanceMode,
        GRGlInterface glInterface,
        SkiaSurfaceHost surfaceHost,
        int width,
        int height,
        string rendererDescription)
    {
        _ownerThreadId = Environment.CurrentManagedThreadId;
        _hwnd = hwnd;
        _hdc = hdc;
        _hglrc = hglrc;
        unsafe
        {
            _wglSwapInterval = (delegate* unmanaged[Stdcall]<int, int>)wglSwapIntervalPtr;
        }
        _desiredVsyncEnabled = vsyncEnabled;
        _appliedVsyncEnabled = vsyncEnabled;
        _desiredPerformanceMode = (int)performanceMode;
        _appliedPerformanceMode = performanceMode;
        _glInterface = glInterface;
        _surfaceHost = surfaceHost;
        _width = width;
        _height = height;
        RendererDescription = rendererDescription;
    }
#else
    private Win32WglPresenter(
        IntPtr hwnd,
        IntPtr hdc,
        IntPtr hglrc,
        WglSwapIntervalExtDelegate? wglSwapInterval,
        bool vsyncEnabled,
        MacPerformanceMode performanceMode,
        GRGlInterface glInterface,
        SkiaSurfaceHost surfaceHost,
        int width,
        int height,
        string rendererDescription)
    {
        _ownerThreadId = Environment.CurrentManagedThreadId;
        _hwnd = hwnd;
        _hdc = hdc;
        _hglrc = hglrc;
        _wglSwapInterval = wglSwapInterval;
        _desiredVsyncEnabled = vsyncEnabled;
        _appliedVsyncEnabled = vsyncEnabled;
        _desiredPerformanceMode = (int)performanceMode;
        _appliedPerformanceMode = performanceMode;
        _glInterface = glInterface;
        _surfaceHost = surfaceHost;
        _width = width;
        _height = height;
        RendererDescription = rendererDescription;
    }
#endif

    public RenderBackendType BackendType => RenderBackendType.Wgl;
    public string RendererDescription { get; }
    public bool NeedsSurfaceReset => _needsSurfaceReset || (!_disposed && _surfaceHost.IsGpuContextLost);
    public bool IsContextLost => NeedsSurfaceReset;
    public bool SupportsPreservedBackBuffer => !_disposed && !NeedsSurfaceReset && _surfaceHost.SupportsPreservedBackBuffer;
    public bool IsRetainedGpuLayerActive => !_disposed && !NeedsSurfaceReset && _surfaceHost.IsRetainedGpuLayerActive;
    public long GpuResourceCacheBytes => _disposed || NeedsSurfaceReset ? 0L : _surfaceHost.GpuResourceCacheBytes;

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

        IntPtr hdc = IntPtr.Zero;
        IntPtr hglrc = IntPtr.Zero;
        bool contextMadeCurrent = false;
        GRGlInterface? glInterface = null;
        SkiaSurfaceHost? surfaceHost = null;

        try
        {
            hdc = Win32Native.GetDC(hwnd);
            if (hdc == IntPtr.Zero)
                return Cleanup("GetDC failed for WGL window.");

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

            int pixelFormat = Win32Native.ChoosePixelFormat(hdc, ref pfd);
            if (pixelFormat == 0)
                return Cleanup("ChoosePixelFormat failed.");

            if (!Win32Native.SetPixelFormat(hdc, pixelFormat, ref pfd))
                return Cleanup("SetPixelFormat failed.");

            hglrc = Win32Native.wglCreateContext(hdc);
            if (hglrc == IntPtr.Zero)
                return Cleanup("wglCreateContext failed.");

            if (!Win32Native.wglMakeCurrent(hdc, hglrc))
                return Cleanup("wglMakeCurrent failed.");
            contextMadeCurrent = true;

            IntPtr rendererPtr = Win32Native.glGetString(Win32Native.GL_RENDERER);
            string renderer = rendererPtr != IntPtr.Zero ? (Marshal.PtrToStringAnsi(rendererPtr) ?? "OpenGL") : "OpenGL";

            if (renderer.IndexOf("GDI Generic", StringComparison.OrdinalIgnoreCase) >= 0)
                return Cleanup("WGL resolved Microsoft GDI Generic software OpenGL 1.1; skipping to Software presenter.");

            if (options.EnableDriverBlacklist &&
                GpuDriverBlacklist.IsBlacklisted(renderer, options.AdditionalBlacklistedRenderers))
            {
                return Cleanup($"WGL renderer '{renderer}' is blacklisted.");
            }

            glInterface = GRGlInterface.Create();
            if (glInterface == null || !glInterface.Validate())
                return Cleanup("Skia GRGlInterface.Create() failed or did not validate for WGL.");

            surfaceHost = SkiaSurfaceHost.TryCreateGl(
                glInterface,
                0,
                safeW,
                safeH,
                samples: 0,
                stencilBits: 8,
                enableRetainedLayer: true,
                requiresPerPixelAlpha: false);
            if (surfaceHost == null)
                return Cleanup("SkiaSurfaceHost.TryCreateGl failed for WGL context.");

            surfaceHost.ApplyPerformanceMode(options.PerformanceMode);

#if NET8_0_OR_GREATER
            IntPtr wglSwapIntervalPtr = TryResolveSwapIntervalPtr();
#else
            WglSwapIntervalExtDelegate? wglSwapInterval = TryResolveSwapInterval();
#endif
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
#if NET8_0_OR_GREATER
            TryApplySwapInterval(wglSwapIntervalPtr, initialVsync);
#else
            TryApplySwapInterval(wglSwapInterval, initialVsync);
#endif

            IntPtr versionPtr = Win32Native.glGetString(Win32Native.GL_VERSION);
            string version = versionPtr != IntPtr.Zero ? (Marshal.PtrToStringAnsi(versionPtr) ?? string.Empty) : string.Empty;
            string description = string.IsNullOrEmpty(version) ? $"WGL ({renderer})" : $"WGL {version} ({renderer})";

            var presenter = new Win32WglPresenter(
                hwnd,
                hdc,
                hglrc,
#if NET8_0_OR_GREATER
                wglSwapIntervalPtr,
#else
                wglSwapInterval,
#endif
                initialVsync,
                options.PerformanceMode,
                glInterface,
                surfaceHost,
                safeW,
                safeH,
                description);

            return (presenter, description, null);
        }
        catch (Exception ex)
        {
            return Cleanup($"WGL initialization exception: {ex.Message}");
        }

        (Win32WglPresenter?, string, string?) Cleanup(string reason)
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
                surfaceHost.Dispose();
            }

            glInterface?.Dispose();

            if (hglrc != IntPtr.Zero)
            {
                if (madeCurrent || (surfaceHost == null && contextMadeCurrent))
                    Win32Native.wglMakeCurrent(IntPtr.Zero, IntPtr.Zero);
                Win32Native.wglDeleteContext(hglrc);
            }

            if (hdc != IntPtr.Zero && windowAlive)
                Win32Native.ReleaseDC(hwnd, hdc);

            return (null, string.Empty, reason);
        }
    }

    public IMacCanvas? BeginFrame(int pixelWidth, int pixelHeight, float dpiScale)
    {
        if (_disposed || NeedsSurfaceReset)
            return null;

        int safeW = Math.Max(1, pixelWidth);
        int safeH = Math.Max(1, pixelHeight);

        if (!Win32Native.wglMakeCurrent(_hdc, _hglrc))
        {
            if (_hwnd != IntPtr.Zero && Win32Native.IsWindow(_hwnd))
                MarkContextLost();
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
            catch
            {
                MarkContextLost();
                return null;
            }
        }

        if (_surfaceHost.IsGpuContextLost)
        {
            MarkContextLost();
            return null;
        }

        _activeCanvas = _surfaceHost.BorrowCanvas();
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
            _activeCanvas.Restore();
            _activeCanvas = null;
        }

        if (NeedsSurfaceReset)
            return;

        if (!Win32Native.wglMakeCurrent(_hdc, _hglrc))
        {
            if (_hwnd != IntPtr.Zero && Win32Native.IsWindow(_hwnd))
                MarkContextLost();
            return;
        }

        _surfaceHost.Flush();
        if (!Win32Native.SwapBuffers(_hdc))
        {
            if (_hwnd != IntPtr.Zero && Win32Native.IsWindow(_hwnd))
                MarkContextLost();
        }
    }

    public void ApplyPerformanceMode(MacPerformanceMode mode)
    {
        if (_disposed)
            return;

        _desiredPerformanceMode = (int)mode;
        if (Environment.CurrentManagedThreadId != _ownerThreadId || NeedsSurfaceReset)
            return;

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
        if (Environment.CurrentManagedThreadId != _ownerThreadId || NeedsSurfaceReset)
            return;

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
        if (_disposed || NeedsSurfaceReset || Environment.CurrentManagedThreadId != _ownerThreadId)
            return;

        if (Win32Native.wglMakeCurrent(_hdc, _hglrc))
            _surfaceHost.PurgeIdleResources();
    }

    private void ApplyPendingContextStateOnCurrentThread()
    {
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
        if (_disposed || NeedsSurfaceReset)
            return;

        int safeW = Math.Max(1, pixelWidth);
        int safeH = Math.Max(1, pixelHeight);
        if (safeW == _width && safeH == _height)
            return;

        if (Win32Native.wglMakeCurrent(_hdc, _hglrc))
        {
            try
            {
                _surfaceHost.Resize(safeW, safeH, 0);
                _width = safeW;
                _height = safeH;
            }
            catch
            {
                MarkContextLost();
            }
        }
    }

    private void MarkContextLost()
    {
        if (_needsSurfaceReset)
            return;

        _needsSurfaceReset = true;
        if (!_disposed)
            _surfaceHost.AbandonGpuContext();
    }

    internal SKImage? TryCaptureGpuRasterSnapshot(int pixelWidth, int pixelHeight, Action<IMacCanvas> renderAction)
    {
        if (_disposed || NeedsSurfaceReset || renderAction == null || pixelWidth <= 0 || pixelHeight <= 0)
            return null;

        GRContext? grContext = _surfaceHost.GrContext;
        if (grContext == null || !Win32Native.wglMakeCurrent(_hdc, _hglrc))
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
            _surfaceHost.AbandonGpuContext();
            _surfaceHost.Dispose();
            _glInterface.Dispose();
            return;
        }

        bool windowAlive = _hwnd != IntPtr.Zero && Win32Native.IsWindow(_hwnd);
        bool madeCurrent = windowAlive &&
                           !_needsSurfaceReset &&
                           _hdc != IntPtr.Zero &&
                           _hglrc != IntPtr.Zero &&
                           Win32Native.wglMakeCurrent(_hdc, _hglrc);
        if (!madeCurrent)
        {
            // Abandon Skia's GPU context before disposing so Skia never issues GL delete commands
            // against another open window's active WGL context.
            _surfaceHost.AbandonGpuContext();
        }

        _surfaceHost.Dispose();
        _glInterface.Dispose();

        if (madeCurrent)
            Win32Native.wglMakeCurrent(IntPtr.Zero, IntPtr.Zero);

        if (_hglrc != IntPtr.Zero)
            Win32Native.wglDeleteContext(_hglrc);

        if (_hdc != IntPtr.Zero && windowAlive)
            Win32Native.ReleaseDC(_hwnd, _hdc);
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

#if NET8_0_OR_GREATER
    private static unsafe ushort GetPixelFormatDescriptorSize()
        => (ushort)sizeof(Win32Native.PIXELFORMATDESCRIPTOR);

    private static IntPtr TryResolveSwapIntervalPtr()
    {
        try
        {
            IntPtr procPtr = Win32Native.wglGetProcAddress("wglSwapIntervalEXT");
            long addr = procPtr.ToInt64();
            // wglGetProcAddress returns 0, 1, 2, 3, or -1 on failure.
            if (addr > 3L || addr < -1L)
                return procPtr;
        }
        catch
        {
            // Ignore drivers that do not expose WGL_EXT_swap_control.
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
#else
    private static WglSwapIntervalExtDelegate? TryResolveSwapInterval()
    {
        try
        {
            IntPtr procPtr = Win32Native.wglGetProcAddress("wglSwapIntervalEXT");
            long addr = procPtr.ToInt64();
            // wglGetProcAddress returns 0, 1, 2, 3, or -1 on failure.
            if (addr > 3L || addr < -1L)
                return Marshal.GetDelegateForFunctionPointer<WglSwapIntervalExtDelegate>(procPtr);
        }
        catch
        {
            // Ignore drivers that do not expose WGL_EXT_swap_control.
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
#endif
}
