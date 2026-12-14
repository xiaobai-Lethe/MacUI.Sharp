using System.IO;
using System.Runtime.InteropServices;
using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Core;
using MacUI.Sharp.Platform;
using MacUI.Sharp.Skia;
using SkiaSharp;

namespace MacUI.Sharp.Win32;

/// <summary>
/// Hardware-accelerated Win32 surface presenter using ANGLE (Direct3D 11 via <c>av_libGLESv2.dll</c>) and Skia GPU.
/// </summary>
public sealed class Win32AngleEglPresenter : ISurfacePresenter, IRetainedSurfaceCapability
{
    private const int EGL_TRUE = 1;
    private const int EGL_SUCCESS = 0x3000;
    private const int EGL_BAD_CONTEXT = 0x3006;
    private const int EGL_BAD_NATIVE_WINDOW = 0x300B;
    private const int EGL_BAD_SURFACE = 0x300D;
    private const int EGL_CONTEXT_LOST = 0x300E;
    private const int EGL_NONE = 0x3038;
    private const int EGL_RED_SIZE = 0x3024;
    private const int EGL_GREEN_SIZE = 0x3023;
    private const int EGL_BLUE_SIZE = 0x3022;
    private const int EGL_ALPHA_SIZE = 0x3021;
    private const int EGL_DEPTH_SIZE = 0x3025;
    private const int EGL_STENCIL_SIZE = 0x3026;
    private const int EGL_SURFACE_TYPE = 0x3033;
    private const int EGL_WINDOW_BIT = 0x0004;
    private const int EGL_RENDERABLE_TYPE = 0x3040;
    private const int EGL_OPENGL_ES2_BIT = 0x0004;
    private const int EGL_OPENGL_ES3_BIT = 0x0040;
    private const int EGL_OPENGL_ES_API = 0x30A0;
    private const int EGL_CONTEXT_CLIENT_VERSION = 0x3098;
    private const int EGL_PLATFORM_ANGLE_ANGLE = 0x3202;
    private const int EGL_PLATFORM_ANGLE_TYPE_ANGLE = 0x3203;
    private const int EGL_PLATFORM_ANGLE_TYPE_D3D11_ANGLE = 0x3208;
    private const int EGL_PLATFORM_ANGLE_TYPE_D3D9_ANGLE = 0x3207;
    private const int EGL_DIRECT_COMPOSITION_ANGLE = 0x33A5;

    [UnmanagedFunctionPointer(CallingConvention.Winapi, CharSet = CharSet.Ansi)]
    private delegate IntPtr EglGetProcAddressDelegate(string procName);

    [UnmanagedFunctionPointer(CallingConvention.Winapi)]
    private delegate IntPtr EglGetPlatformDisplayExtDelegate(int platform, IntPtr nativeDisplay, int[]? attribList);

    [UnmanagedFunctionPointer(CallingConvention.Winapi)]
    private delegate IntPtr EglGetDisplayDelegate(IntPtr nativeDisplay);

    [UnmanagedFunctionPointer(CallingConvention.Winapi)]
    private delegate int EglInitializeDelegate(IntPtr display, out int major, out int minor);

    [UnmanagedFunctionPointer(CallingConvention.Winapi)]
    private delegate int EglTerminateDelegate(IntPtr display);

    [UnmanagedFunctionPointer(CallingConvention.Winapi)]
    private delegate int EglBindApiDelegate(int api);

    [UnmanagedFunctionPointer(CallingConvention.Winapi)]
    private delegate int EglChooseConfigDelegate(IntPtr display, int[] attribList, [Out] IntPtr[] configs, int configSize, out int numConfig);

    [UnmanagedFunctionPointer(CallingConvention.Winapi)]
    private delegate IntPtr EglCreateWindowSurfaceDelegate(IntPtr display, IntPtr config, IntPtr nativeWindow, int[]? attribList);

    [UnmanagedFunctionPointer(CallingConvention.Winapi)]
    private delegate IntPtr EglCreateContextDelegate(IntPtr display, IntPtr config, IntPtr shareContext, int[] attribList);

    [UnmanagedFunctionPointer(CallingConvention.Winapi)]
    private delegate int EglMakeCurrentDelegate(IntPtr display, IntPtr draw, IntPtr read, IntPtr context);

    [UnmanagedFunctionPointer(CallingConvention.Winapi)]
    private delegate int EglSwapBuffersDelegate(IntPtr display, IntPtr surface);

    [UnmanagedFunctionPointer(CallingConvention.Winapi)]
    private delegate int EglSwapIntervalDelegate(IntPtr display, int interval);

    [UnmanagedFunctionPointer(CallingConvention.Winapi)]
    private delegate int EglDestroySurfaceDelegate(IntPtr display, IntPtr surface);

    [UnmanagedFunctionPointer(CallingConvention.Winapi)]
    private delegate int EglDestroyContextDelegate(IntPtr display, IntPtr context);

    [UnmanagedFunctionPointer(CallingConvention.Winapi)]
    private delegate int EglGetErrorDelegate();

    [UnmanagedFunctionPointer(CallingConvention.Winapi)]
    private delegate IntPtr GlGetStringDelegate(uint name);

    private static readonly object s_displayRefLock = new();
    private static readonly Dictionary<IntPtr, int> s_displayRefCounts = new();

    private readonly int _ownerThreadId;
    private readonly IntPtr _hwnd;
    private readonly IntPtr _hdc;
    private readonly IntPtr _angleModule;
    private readonly IntPtr _display;
    private readonly IntPtr _surface;
    private readonly IntPtr _context;
    private readonly EglMakeCurrentDelegate _eglMakeCurrent;
    private readonly EglSwapBuffersDelegate _eglSwapBuffers;
    private readonly EglSwapIntervalDelegate? _eglSwapInterval;
    private readonly EglGetErrorDelegate? _eglGetError;
    private readonly EglDestroySurfaceDelegate _eglDestroySurface;
    private readonly EglDestroyContextDelegate _eglDestroyContext;
    private readonly EglTerminateDelegate _eglTerminate;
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

    private Win32AngleEglPresenter(
        IntPtr hwnd,
        IntPtr hdc,
        IntPtr angleModule,
        IntPtr display,
        IntPtr surface,
        IntPtr context,
        EglMakeCurrentDelegate eglMakeCurrent,
        EglSwapBuffersDelegate eglSwapBuffers,
        EglSwapIntervalDelegate? eglSwapInterval,
        EglGetErrorDelegate? eglGetError,
        bool isDirectCompositionActive,
        bool vsyncEnabled,
        MacPerformanceMode performanceMode,
        EglDestroySurfaceDelegate eglDestroySurface,
        EglDestroyContextDelegate eglDestroyContext,
        EglTerminateDelegate eglTerminate,
        GRGlInterface glInterface,
        SkiaSurfaceHost surfaceHost,
        int width,
        int height,
        string rendererDescription)
    {
        _ownerThreadId = Environment.CurrentManagedThreadId;
        _hwnd = hwnd;
        _hdc = hdc;
        _angleModule = angleModule;
        _display = display;
        _surface = surface;
        _context = context;
        _eglMakeCurrent = eglMakeCurrent;
        _eglSwapBuffers = eglSwapBuffers;
        _eglSwapInterval = eglSwapInterval;
        _eglGetError = eglGetError;
        IsDirectCompositionActive = isDirectCompositionActive;
        _desiredVsyncEnabled = vsyncEnabled;
        _appliedVsyncEnabled = vsyncEnabled;
        _desiredPerformanceMode = (int)performanceMode;
        _appliedPerformanceMode = performanceMode;
        _eglDestroySurface = eglDestroySurface;
        _eglDestroyContext = eglDestroyContext;
        _eglTerminate = eglTerminate;
        _glInterface = glInterface;
        _surfaceHost = surfaceHost;
        _width = width;
        _height = height;
        RendererDescription = rendererDescription;
    }

    public RenderBackendType BackendType => RenderBackendType.AngleEgl;
    public string RendererDescription { get; }
    public bool IsDirectCompositionActive { get; }
    public bool NeedsSurfaceReset => _needsSurfaceReset || (!_disposed && _surfaceHost.IsGpuContextLost);
    public bool IsContextLost => NeedsSurfaceReset;
    public bool SupportsPreservedBackBuffer => !_disposed && !NeedsSurfaceReset && _surfaceHost.SupportsPreservedBackBuffer;
    public bool IsRetainedGpuLayerActive => !_disposed && !NeedsSurfaceReset && _surfaceHost.IsRetainedGpuLayerActive;
    public long GpuResourceCacheBytes => _disposed || NeedsSurfaceReset ? 0L : _surfaceHost.GpuResourceCacheBytes;

    public static (Win32AngleEglPresenter? Presenter, string Description, string? FailureReason) TryCreate(
        IntPtr hwnd,
        int width,
        int height,
        MacPlatformOptions options,
        bool preferDirectComposition = false)
    {
        options ??= new MacPlatformOptions();

        if (!PlatformInfo.IsWindows)
            return (null, string.Empty, "ANGLE EGL is only supported on Windows.");

        if (hwnd == IntPtr.Zero)
            return (null, string.Empty, "Window handle is null.");

        int safeW = Math.Max(1, width);
        int safeH = Math.Max(1, height);

        IntPtr module = TryLoadAngleModule();
        if (module == IntPtr.Zero)
            return (null, string.Empty, "av_libGLESv2.dll could not be loaded.");

        IntPtr hdc = IntPtr.Zero;
        IntPtr display = IntPtr.Zero;
        bool displayRefAcquired = false;
        IntPtr surface = IntPtr.Zero;
        IntPtr context = IntPtr.Zero;
        bool contextMadeCurrent = false;
        GRGlInterface? glInterface = null;
        SkiaSurfaceHost? surfaceHost = null;

        EglDestroySurfaceDelegate? eglDestroySurface = null;
        EglDestroyContextDelegate? eglDestroyContext = null;
        EglMakeCurrentDelegate? eglMakeCurrent = null;
        EglTerminateDelegate? eglTerminate = null;

        try
        {
            IntPtr getProcPtr = Win32Native.GetProcAddress(module, "EGL_GetProcAddress");
            if (getProcPtr == IntPtr.Zero)
                getProcPtr = Win32Native.GetProcAddress(module, "eglGetProcAddress");

            if (getProcPtr == IntPtr.Zero)
                return Cleanup("av_libGLESv2.dll does not export EGL_GetProcAddress.");

            var getProc = Marshal.GetDelegateForFunctionPointer<EglGetProcAddressDelegate>(getProcPtr);

            IntPtr ResolveProc(string name)
            {
                IntPtr ptr = getProc(name);
                if (ptr == IntPtr.Zero)
                    ptr = Win32Native.GetProcAddress(module, name);
                return ptr;
            }

            T? ResolveDelegate<T>(string name) where T : Delegate
            {
                IntPtr ptr = ResolveProc(name);
                return ptr != IntPtr.Zero ? Marshal.GetDelegateForFunctionPointer<T>(ptr) : null;
            }

            var eglGetPlatformDisplayExt = ResolveDelegate<EglGetPlatformDisplayExtDelegate>("eglGetPlatformDisplayEXT");
            var eglGetDisplay = ResolveDelegate<EglGetDisplayDelegate>("eglGetDisplay");
            var eglInitialize = ResolveDelegate<EglInitializeDelegate>("eglInitialize");
            eglTerminate = ResolveDelegate<EglTerminateDelegate>("eglTerminate");
            var eglBindApi = ResolveDelegate<EglBindApiDelegate>("eglBindAPI");
            var eglChooseConfig = ResolveDelegate<EglChooseConfigDelegate>("eglChooseConfig");
            var eglCreateWindowSurface = ResolveDelegate<EglCreateWindowSurfaceDelegate>("eglCreateWindowSurface");
            var eglCreateContext = ResolveDelegate<EglCreateContextDelegate>("eglCreateContext");
            eglMakeCurrent = ResolveDelegate<EglMakeCurrentDelegate>("eglMakeCurrent");
            var eglSwapBuffers = ResolveDelegate<EglSwapBuffersDelegate>("eglSwapBuffers");
            var eglSwapInterval = ResolveDelegate<EglSwapIntervalDelegate>("eglSwapInterval");
            eglDestroySurface = ResolveDelegate<EglDestroySurfaceDelegate>("eglDestroySurface");
            eglDestroyContext = ResolveDelegate<EglDestroyContextDelegate>("eglDestroyContext");
            var eglGetError = ResolveDelegate<EglGetErrorDelegate>("eglGetError");
            var glGetString = ResolveDelegate<GlGetStringDelegate>("glGetString");

            if (eglInitialize == null || eglTerminate == null || eglBindApi == null ||
                eglChooseConfig == null || eglCreateWindowSurface == null || eglCreateContext == null ||
                eglMakeCurrent == null || eglSwapBuffers == null || eglDestroySurface == null ||
                eglDestroyContext == null)
            {
                return Cleanup("Required ANGLE EGL entry points were missing.");
            }

            hdc = Win32Native.GetDC(hwnd);
            if (hdc == IntPtr.Zero)
                return Cleanup("GetDC failed for target HWND.");

            string angleBackendName = "D3D11";
            if (eglGetPlatformDisplayExt != null)
            {
                int[] d3d11Attrs =
                {
                    EGL_PLATFORM_ANGLE_TYPE_ANGLE, EGL_PLATFORM_ANGLE_TYPE_D3D11_ANGLE,
                    EGL_NONE
                };
                display = eglGetPlatformDisplayExt(EGL_PLATFORM_ANGLE_ANGLE, hdc, d3d11Attrs);
                if (display == IntPtr.Zero)
                {
                    angleBackendName = "D3D9";
                    int[] d3d9Attrs =
                    {
                        EGL_PLATFORM_ANGLE_TYPE_ANGLE, EGL_PLATFORM_ANGLE_TYPE_D3D9_ANGLE,
                        EGL_NONE
                    };
                    display = eglGetPlatformDisplayExt(EGL_PLATFORM_ANGLE_ANGLE, hdc, d3d9Attrs);
                }
            }

            if (display == IntPtr.Zero && eglGetDisplay != null)
            {
                angleBackendName = "Default";
                display = eglGetDisplay(hdc);
            }

            if (display == IntPtr.Zero)
                return Cleanup("Failed to acquire ANGLE EGLDisplay.");

            int major;
            int minor;
            bool displayInitialized;
            lock (s_displayRefLock)
            {
                displayInitialized = eglInitialize(display, out major, out minor) != 0;
                if (displayInitialized)
                {
                    s_displayRefCounts.TryGetValue(display, out int existingRefs);
                    s_displayRefCounts[display] = existingRefs + 1;
                    displayRefAcquired = true;
                }
            }

            if (!displayInitialized)
            {
                int err = eglGetError != null ? eglGetError() : 0;
                return Cleanup($"eglInitialize failed (0x{err:X}).");
            }

            eglBindApi(EGL_OPENGL_ES_API);

            IntPtr[] configs = new IntPtr[1];
            int[] es3ConfigAttribs =
            {
                EGL_SURFACE_TYPE, EGL_WINDOW_BIT,
                EGL_RENDERABLE_TYPE, EGL_OPENGL_ES3_BIT,
                EGL_RED_SIZE, 8,
                EGL_GREEN_SIZE, 8,
                EGL_BLUE_SIZE, 8,
                EGL_ALPHA_SIZE, 8,
                EGL_DEPTH_SIZE, 0,
                EGL_STENCIL_SIZE, 8,
                EGL_NONE
            };

            bool es3Supported = eglChooseConfig(display, es3ConfigAttribs, configs, 1, out int numConfigs) != 0 && numConfigs > 0;
            if (!es3Supported)
            {
                int[] es2ConfigAttribs =
                {
                    EGL_SURFACE_TYPE, EGL_WINDOW_BIT,
                    EGL_RENDERABLE_TYPE, EGL_OPENGL_ES2_BIT,
                    EGL_RED_SIZE, 8,
                    EGL_GREEN_SIZE, 8,
                    EGL_BLUE_SIZE, 8,
                    EGL_ALPHA_SIZE, 8,
                    EGL_DEPTH_SIZE, 0,
                    EGL_STENCIL_SIZE, 8,
                    EGL_NONE
                };
                if (eglChooseConfig(display, es2ConfigAttribs, configs, 1, out numConfigs) == 0 || numConfigs <= 0)
                    return Cleanup("eglChooseConfig failed to locate an RGBA8888 stencil-8 config.");
            }

            IntPtr config = configs[0];
            bool usingDirectComposition = false;
            if (preferDirectComposition)
            {
                int[] directCompositionAttribs =
                {
                    EGL_DIRECT_COMPOSITION_ANGLE, EGL_TRUE,
                    EGL_NONE
                };
                surface = eglCreateWindowSurface(display, config, hwnd, directCompositionAttribs);
                usingDirectComposition = surface != IntPtr.Zero;
            }

            if (surface == IntPtr.Zero)
                surface = eglCreateWindowSurface(display, config, hwnd, null);

            if (surface == IntPtr.Zero)
            {
                int err = eglGetError != null ? eglGetError() : 0;
                return Cleanup($"eglCreateWindowSurface failed (0x{err:X}).");
            }

            if (es3Supported)
            {
                context = eglCreateContext(display, config, IntPtr.Zero, new[] { EGL_CONTEXT_CLIENT_VERSION, 3, EGL_NONE });
            }

            if (context == IntPtr.Zero)
            {
                context = eglCreateContext(display, config, IntPtr.Zero, new[] { EGL_CONTEXT_CLIENT_VERSION, 2, EGL_NONE });
            }

            if (context == IntPtr.Zero)
            {
                int err = eglGetError != null ? eglGetError() : 0;
                return Cleanup($"eglCreateContext failed (0x{err:X}).");
            }

            if (eglMakeCurrent(display, surface, surface, context) == 0)
            {
                int err = eglGetError != null ? eglGetError() : 0;
                return Cleanup($"eglMakeCurrent failed (0x{err:X}).");
            }
            contextMadeCurrent = true;

            string renderer = ReadGlString(glGetString, Win32Native.GL_RENDERER) ?? "ANGLE OpenGL ES";
            if (options.EnableDriverBlacklist &&
                GpuDriverBlacklist.IsBlacklisted(renderer, options.AdditionalBlacklistedRenderers))
            {
                return Cleanup($"ANGLE GPU renderer '{renderer}' is blacklisted.");
            }

            glInterface = GRGlInterface.CreateAngle(ResolveProc) ?? GRGlInterface.CreateGles(ResolveProc);
            if (glInterface == null || !glInterface.Validate())
                return Cleanup("Skia GRGlInterface could not be created or validated for ANGLE.");

            surfaceHost = SkiaSurfaceHost.TryCreateGl(
                glInterface,
                0,
                safeW,
                safeH,
                samples: 0,
                stencilBits: 8,
                enableRetainedLayer: true,
                requiresPerPixelAlpha: preferDirectComposition);
            if (surfaceHost == null)
                return Cleanup("SkiaSurfaceHost.TryCreateGl failed on ANGLE context.");

            surfaceHost.ApplyPerformanceMode(options.PerformanceMode);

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
            eglSwapInterval?.Invoke(display, initialVsync ? 1 : 0);

            string dcompTag = usingDirectComposition ? " DirectComposition" : string.Empty;
            string description = $"ANGLE {angleBackendName}{dcompTag} EGL {major}.{minor} ({renderer})";
            var presenter = new Win32AngleEglPresenter(
                hwnd,
                hdc,
                module,
                display,
                surface,
                context,
                eglMakeCurrent,
                eglSwapBuffers,
                eglSwapInterval,
                eglGetError,
                usingDirectComposition,
                initialVsync,
                options.PerformanceMode,
                eglDestroySurface,
                eglDestroyContext,
                eglTerminate,
                glInterface,
                surfaceHost,
                safeW,
                safeH,
                description);

            return (presenter, description, null);
        }
        catch (Exception ex)
        {
            return Cleanup($"ANGLE initialization exception: {ex.Message}");
        }

        (Win32AngleEglPresenter?, string, string?) Cleanup(string reason)
        {
            bool windowAlive = hwnd != IntPtr.Zero && Win32Native.IsWindow(hwnd);
            bool madeCurrent = false;
            if (surfaceHost != null)
            {
                madeCurrent = windowAlive &&
                              display != IntPtr.Zero &&
                              surface != IntPtr.Zero &&
                              context != IntPtr.Zero &&
                              eglMakeCurrent != null &&
                              eglMakeCurrent(display, surface, surface, context) != 0;
                if (!madeCurrent)
                    surfaceHost.AbandonGpuContext();
                surfaceHost.Dispose();
            }

            glInterface?.Dispose();

            if (display != IntPtr.Zero)
            {
                if (madeCurrent || (surfaceHost == null && contextMadeCurrent))
                    eglMakeCurrent?.Invoke(display, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero);
                if (context != IntPtr.Zero)
                    eglDestroyContext?.Invoke(display, context);
                if (surface != IntPtr.Zero)
                    eglDestroySurface?.Invoke(display, surface);
                if (displayRefAcquired)
                {
                    displayRefAcquired = false;
                    ReleaseDisplayAndTerminateIfLast(display, eglTerminate);
                }
            }

            if (hdc != IntPtr.Zero && windowAlive)
                Win32Native.ReleaseDC(hwnd, hdc);

            if (module != IntPtr.Zero)
                Win32Native.FreeLibrary(module);

            return (null, string.Empty, reason);
        }
    }

    public IMacCanvas? BeginFrame(int pixelWidth, int pixelHeight, float dpiScale)
    {
        if (_disposed || NeedsSurfaceReset)
            return null;

        int safeW = Math.Max(1, pixelWidth);
        int safeH = Math.Max(1, pixelHeight);

        if (_eglMakeCurrent(_display, _surface, _surface, _context) == 0)
        {
            CheckEglContextLoss();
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

        if (_eglMakeCurrent(_display, _surface, _surface, _context) == 0)
        {
            CheckEglContextLoss();
            return;
        }

        _surfaceHost.Flush();
        if (_eglSwapBuffers(_display, _surface) == 0)
        {
            CheckEglContextLoss(treatUnknownErrorAsLost: true);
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

        if (_eglMakeCurrent(_display, _surface, _surface, _context) == 0)
        {
            CheckEglContextLoss();
            return;
        }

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

        if (_eglSwapInterval == null)
        {
            _appliedVsyncEnabled = enabled;
            return;
        }

        if (_eglMakeCurrent(_display, _surface, _surface, _context) != 0)
        {
            _eglSwapInterval(_display, enabled ? 1 : 0);
            _appliedVsyncEnabled = enabled;
        }
        else
        {
            CheckEglContextLoss();
        }
    }

    public void PurgeIdleResources()
    {
        if (_disposed || NeedsSurfaceReset || Environment.CurrentManagedThreadId != _ownerThreadId)
            return;

        if (_eglMakeCurrent(_display, _surface, _surface, _context) != 0)
            _surfaceHost.PurgeIdleResources();
        else
            CheckEglContextLoss();
    }

    internal void SetRequiresPerPixelAlpha(bool requiresPerPixelAlpha)
    {
        if (_disposed || NeedsSurfaceReset || Environment.CurrentManagedThreadId != _ownerThreadId)
            return;

        if (_eglMakeCurrent(_display, _surface, _surface, _context) == 0)
        {
            CheckEglContextLoss();
            return;
        }

        _surfaceHost.SetRequiresPerPixelAlpha(requiresPerPixelAlpha);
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
            _eglSwapInterval?.Invoke(_display, desiredVsync ? 1 : 0);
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

        if (_eglMakeCurrent(_display, _surface, _surface, _context) != 0)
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
        else
        {
            CheckEglContextLoss();
        }
    }

    private void CheckEglContextLoss(bool treatUnknownErrorAsLost = false)
    {
        int err = _eglGetError != null ? _eglGetError() : 0;
        if (err == EGL_CONTEXT_LOST ||
            err == EGL_BAD_SURFACE ||
            err == EGL_BAD_CONTEXT ||
            err == EGL_BAD_NATIVE_WINDOW ||
            (treatUnknownErrorAsLost && (err == 0 || err != EGL_SUCCESS)))
        {
            MarkContextLost();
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

    /// <summary>
    /// Renders an offscreen snapshot on the active ANGLE GPU context (running Liquid Glass blurs on GPU
    /// in ~2–4 ms instead of ~200 ms on CPU) and returns a detached CPU raster <see cref="SKImage"/>
    /// suitable for layered-window maximize/minimize animation overlays.
    /// </summary>
    internal SKImage? TryCaptureGpuRasterSnapshot(int pixelWidth, int pixelHeight, Action<IMacCanvas> renderAction)
    {
        if (_disposed || NeedsSurfaceReset || renderAction == null || pixelWidth <= 0 || pixelHeight <= 0)
            return null;

        GRContext? grContext = _surfaceHost.GrContext;
        if (grContext == null || _eglMakeCurrent(_display, _surface, _surface, _context) == 0)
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
            // Never issue cross-thread EGL/GL driver calls from off the owning thread.
            // Mark abandoned, dispose managed Skia wrappers without GL deletes, and release
            // our shared EGLDisplay reference count without invoking eglTerminate off-thread.
            _needsSurfaceReset = true;
            _surfaceHost.AbandonGpuContext();
            _surfaceHost.Dispose();
            _glInterface.Dispose();

            if (_display != IntPtr.Zero)
                ReleaseDisplayRef(_display);

            return;
        }

        bool windowAlive = _hwnd != IntPtr.Zero && Win32Native.IsWindow(_hwnd);
        bool madeCurrent = windowAlive &&
                           !_needsSurfaceReset &&
                           _display != IntPtr.Zero &&
                           _surface != IntPtr.Zero &&
                           _context != IntPtr.Zero &&
                           _eglMakeCurrent(_display, _surface, _surface, _context) != 0;
        if (!madeCurrent)
        {
            // Abandon Skia's GPU context before disposing so Skia never issues GL delete commands
            // against another open window's active GL context.
            _surfaceHost.AbandonGpuContext();
        }

        _surfaceHost.Dispose();
        _glInterface.Dispose();

        if (madeCurrent)
            _eglMakeCurrent(_display, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero);

        if (_display != IntPtr.Zero)
        {
            if (_context != IntPtr.Zero)
                _eglDestroyContext(_display, _context);
            if (_surface != IntPtr.Zero)
                _eglDestroySurface(_display, _surface);
            ReleaseDisplayAndTerminateIfLast(_display, _eglTerminate);
        }

        if (_hdc != IntPtr.Zero && windowAlive)
            Win32Native.ReleaseDC(_hwnd, _hdc);
        if (_angleModule != IntPtr.Zero)
            Win32Native.FreeLibrary(_angleModule);
    }

    private static void ReleaseDisplayAndTerminateIfLast(IntPtr display, EglTerminateDelegate? eglTerminate)
    {
        if (display == IntPtr.Zero)
            return;

        lock (s_displayRefLock)
        {
            if (!s_displayRefCounts.TryGetValue(display, out int count))
                return;

            if (count > 1)
            {
                s_displayRefCounts[display] = count - 1;
                return;
            }

            s_displayRefCounts.Remove(display);
            eglTerminate?.Invoke(display);
        }
    }

    private static void ReleaseDisplayRef(IntPtr display)
    {
        if (display == IntPtr.Zero)
            return;

        lock (s_displayRefLock)
        {
            if (!s_displayRefCounts.TryGetValue(display, out int count))
                return;

            if (count > 1)
                s_displayRefCounts[display] = count - 1;
            else
                s_displayRefCounts.Remove(display);
        }
    }

    /// <summary>
    /// Returns ordered architecture-matched candidate paths for <c>av_libglesv2.dll</c> so both
    /// <c>net48</c> and <c>net8+</c> prefer the architecture-specific native binary before falling
    /// back to root output or standard DLL search paths.
    /// </summary>
    public static IReadOnlyList<string> GetCandidateAngleLibraryPaths(string baseDir, Architecture processArch)
    {
        (string ridArch, string shortArch) = processArch switch
        {
            Architecture.Arm64 => ("win-arm64", "arm64"),
            Architecture.X86 => ("win-x86", "x86"),
            _ => ("win-x64", "x64")
        };

        var candidates = new List<string>(4);
        if (!string.IsNullOrWhiteSpace(baseDir))
        {
            candidates.Add(Path.Combine(baseDir, "runtimes", ridArch, "native", "av_libglesv2.dll"));
            candidates.Add(Path.Combine(baseDir, shortArch, "av_libglesv2.dll"));
            candidates.Add(Path.Combine(baseDir, "av_libglesv2.dll"));
        }

        candidates.Add("av_libGLESv2.dll");
        return candidates;
    }

    private static IntPtr TryLoadAngleModule()
    {
        Architecture arch = RuntimeInformation.ProcessArchitecture;
        string baseDir = AppContext.BaseDirectory ?? string.Empty;
        if (string.IsNullOrWhiteSpace(baseDir))
            baseDir = AppDomain.CurrentDomain.BaseDirectory ?? string.Empty;

        string secondaryDir = string.Empty;
#if NET8_0_OR_GREATER
        try
        {
            string? processPath = Environment.ProcessPath;
            if (!string.IsNullOrWhiteSpace(processPath))
                secondaryDir = Path.GetDirectoryName(processPath) ?? string.Empty;
        }
        catch
        {
            // Ignore restricted host environments.
        }
#else
        try
        {
            string location = typeof(Win32AngleEglPresenter).Assembly.Location;
            if (!string.IsNullOrWhiteSpace(location))
                secondaryDir = Path.GetDirectoryName(location) ?? string.Empty;
        }
        catch
        {
            // Ignore dynamic assembly hosts where Location may be empty.
        }
#endif

        // Probe architecture-matched subdirectories across BaseDirectory and secondary directory first,
        // before falling back to root/PATH lookup (prevents a stale root x86 DLL from shadowing x64).
        bool hasDistinctSecondaryDir = !string.IsNullOrEmpty(secondaryDir) &&
            !string.Equals(secondaryDir.TrimEnd('\\', '/'), baseDir.TrimEnd('\\', '/'), StringComparison.OrdinalIgnoreCase);

        IntPtr handle = TryLoadFromCandidateList(GetCandidateAngleLibraryPaths(baseDir, arch), skipBareName: hasDistinctSecondaryDir);
        if (handle != IntPtr.Zero)
            return handle;

        if (hasDistinctSecondaryDir)
        {
            handle = TryLoadFromCandidateList(GetCandidateAngleLibraryPaths(secondaryDir, arch), skipBareName: false);
            if (handle != IntPtr.Zero)
                return handle;
        }

        return Win32Native.LoadLibraryW("av_libGLESv2.dll");
    }

    private static IntPtr TryLoadFromCandidateList(IReadOnlyList<string> candidates, bool skipBareName)
    {
        for (int i = 0; i < candidates.Count; i++)
        {
            string candidate = candidates[i];
            if (!Path.IsPathRooted(candidate))
            {
                if (skipBareName)
                    continue;
            }
            else if (!File.Exists(candidate))
            {
                continue;
            }

            IntPtr handle = Win32Native.LoadLibraryW(candidate);
            if (handle != IntPtr.Zero)
                return handle;
        }

        return IntPtr.Zero;
    }

    private static string? ReadGlString(GlGetStringDelegate? glGetString, uint name)
    {
        if (glGetString == null)
            return null;
        IntPtr ptr = glGetString(name);
        return ptr != IntPtr.Zero ? Marshal.PtrToStringAnsi(ptr) : null;
    }
}
