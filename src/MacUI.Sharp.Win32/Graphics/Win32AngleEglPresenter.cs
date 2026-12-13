using System.IO;
using System.Runtime.InteropServices;
using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Platform;
using MacUI.Sharp.Skia;
using SkiaSharp;

namespace MacUI.Sharp.Win32;

/// <summary>
/// Hardware-accelerated Win32 surface presenter using ANGLE (Direct3D 11 via <c>av_libGLESv2.dll</c>) and Skia GPU.
/// </summary>
public sealed class Win32AngleEglPresenter : ISurfacePresenter
{
    private const int EGL_TRUE = 1;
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

    [UnmanagedFunctionPointer(CallingConvention.Winapi)]
    private delegate void GlViewportDelegate(int x, int y, int width, int height);

    private readonly IntPtr _hwnd;
    private readonly IntPtr _hdc;
    private readonly IntPtr _angleModule;
    private readonly IntPtr _display;
    private readonly IntPtr _surface;
    private readonly IntPtr _context;
    private readonly EglMakeCurrentDelegate _eglMakeCurrent;
    private readonly EglSwapBuffersDelegate _eglSwapBuffers;
    private readonly EglDestroySurfaceDelegate _eglDestroySurface;
    private readonly EglDestroyContextDelegate _eglDestroyContext;
    private readonly EglTerminateDelegate _eglTerminate;
    private readonly GlViewportDelegate? _glViewport;
    private readonly GRGlInterface _glInterface;
    private readonly SkiaSurfaceHost _surfaceHost;

    private int _width;
    private int _height;
    private SkiaMacCanvas? _activeCanvas;
    private bool _disposed;

    private Win32AngleEglPresenter(
        IntPtr hwnd,
        IntPtr hdc,
        IntPtr angleModule,
        IntPtr display,
        IntPtr surface,
        IntPtr context,
        EglMakeCurrentDelegate eglMakeCurrent,
        EglSwapBuffersDelegate eglSwapBuffers,
        EglDestroySurfaceDelegate eglDestroySurface,
        EglDestroyContextDelegate eglDestroyContext,
        EglTerminateDelegate eglTerminate,
        GlViewportDelegate? glViewport,
        GRGlInterface glInterface,
        SkiaSurfaceHost surfaceHost,
        int width,
        int height,
        string rendererDescription)
    {
        _hwnd = hwnd;
        _hdc = hdc;
        _angleModule = angleModule;
        _display = display;
        _surface = surface;
        _context = context;
        _eglMakeCurrent = eglMakeCurrent;
        _eglSwapBuffers = eglSwapBuffers;
        _eglDestroySurface = eglDestroySurface;
        _eglDestroyContext = eglDestroyContext;
        _eglTerminate = eglTerminate;
        _glViewport = glViewport;
        _glInterface = glInterface;
        _surfaceHost = surfaceHost;
        _width = width;
        _height = height;
        RendererDescription = rendererDescription;
    }

    public RenderBackendType BackendType => RenderBackendType.AngleEgl;
    public string RendererDescription { get; }

    public static (Win32AngleEglPresenter? Presenter, string Description, string? FailureReason) TryCreate(
        IntPtr hwnd,
        int width,
        int height,
        MacPlatformOptions options,
        bool preferDirectComposition = false)
    {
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
        IntPtr surface = IntPtr.Zero;
        IntPtr context = IntPtr.Zero;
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
            var glViewport = ResolveDelegate<GlViewportDelegate>("glViewport");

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

            if (eglInitialize(display, out int major, out int minor) == 0)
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

            string renderer = ReadGlString(glGetString, Win32Native.GL_RENDERER) ?? "ANGLE OpenGL ES";
            if (options.EnableDriverBlacklist &&
                GpuDriverBlacklist.IsBlacklisted(renderer, options.AdditionalBlacklistedRenderers))
            {
                return Cleanup($"ANGLE GPU renderer '{renderer}' is blacklisted.");
            }

            glInterface = GRGlInterface.CreateAngle(ResolveProc) ?? GRGlInterface.CreateGles(ResolveProc);
            if (glInterface == null || !glInterface.Validate())
                return Cleanup("Skia GRGlInterface could not be created or validated for ANGLE.");

            surfaceHost = SkiaSurfaceHost.TryCreateGl(glInterface, 0, safeW, safeH);
            if (surfaceHost == null)
                return Cleanup("SkiaSurfaceHost.TryCreateGl failed on ANGLE context.");

            eglSwapInterval?.Invoke(display, 1);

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
                eglDestroySurface,
                eglDestroyContext,
                eglTerminate,
                glViewport,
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
            surfaceHost?.Dispose();
            glInterface?.Dispose();

            if (display != IntPtr.Zero)
            {
                eglMakeCurrent?.Invoke(display, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero);
                if (context != IntPtr.Zero)
                    eglDestroyContext?.Invoke(display, context);
                if (surface != IntPtr.Zero)
                    eglDestroySurface?.Invoke(display, surface);
                eglTerminate?.Invoke(display);
            }

            if (hdc != IntPtr.Zero)
                Win32Native.ReleaseDC(hwnd, hdc);

            if (module != IntPtr.Zero)
                Win32Native.FreeLibrary(module);

            return (null, string.Empty, reason);
        }
    }

    public IMacCanvas? BeginFrame(int pixelWidth, int pixelHeight, float dpiScale)
    {
        if (_disposed)
            return null;

        int safeW = Math.Max(1, pixelWidth);
        int safeH = Math.Max(1, pixelHeight);

        if (_eglMakeCurrent(_display, _surface, _surface, _context) == 0)
            return null;

        if (safeW != _width || safeH != _height)
        {
            _width = safeW;
            _height = safeH;
            _surfaceHost.Resize(safeW, safeH, 0);
        }

        _glViewport?.Invoke(0, 0, safeW, safeH);

        _activeCanvas?.Dispose();
        _activeCanvas = _surfaceHost.CreateCanvas();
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
            _activeCanvas.Dispose();
            _activeCanvas = null;
        }

        _surfaceHost.Flush();
        _eglSwapBuffers(_display, _surface);
    }

    public void Resize(int pixelWidth, int pixelHeight)
    {
        if (_disposed)
            return;

        int safeW = Math.Max(1, pixelWidth);
        int safeH = Math.Max(1, pixelHeight);
        if (safeW == _width && safeH == _height)
            return;

        _width = safeW;
        _height = safeH;
        if (_eglMakeCurrent(_display, _surface, _surface, _context) != 0)
            _surfaceHost.Resize(safeW, safeH, 0);
    }

    /// <summary>
    /// Renders an offscreen snapshot on the active ANGLE GPU context (running Liquid Glass blurs on GPU
    /// in ~2–4 ms instead of ~200 ms on CPU) and returns a detached CPU raster <see cref="SKImage"/>
    /// suitable for layered-window maximize/minimize animation overlays.
    /// </summary>
    internal SKImage? TryCaptureGpuRasterSnapshot(int pixelWidth, int pixelHeight, Action<IMacCanvas> renderAction)
    {
        if (_disposed || renderAction == null || pixelWidth <= 0 || pixelHeight <= 0)
            return null;

        GRContext? grContext = _surfaceHost.GrContext;
        if (grContext == null || _eglMakeCurrent(_display, _surface, _surface, _context) == 0)
            return null;

        try
        {
            var info = new SKImageInfo(pixelWidth, pixelHeight, SKColorType.Rgba8888, SKAlphaType.Premul);
            using var surfaceProps = new SKSurfaceProperties(SKPixelGeometry.RgbHorizontal);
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
            using (var canvas = new SkiaMacCanvas(gpuSurface.Canvas, null, null, null, grContext))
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
        if (_disposed)
            return;

        _disposed = true;
        _activeCanvas?.Dispose();
        _activeCanvas = null;
        _eglMakeCurrent(_display, _surface, _surface, _context);
        _surfaceHost.Dispose();
        _glInterface.Dispose();
        _eglMakeCurrent(_display, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero);
        _eglDestroyContext(_display, _context);
        _eglDestroySurface(_display, _surface);
        _eglTerminate(_display);
        if (_hdc != IntPtr.Zero)
            Win32Native.ReleaseDC(_hwnd, _hdc);
        if (_angleModule != IntPtr.Zero)
            Win32Native.FreeLibrary(_angleModule);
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
        string baseDir = AppDomain.CurrentDomain.BaseDirectory ?? string.Empty;
        IReadOnlyList<string> candidates = GetCandidateAngleLibraryPaths(baseDir, RuntimeInformation.ProcessArchitecture);
        for (int i = 0; i < candidates.Count; i++)
        {
            string candidate = candidates[i];
            if (Path.IsPathRooted(candidate) && !File.Exists(candidate))
                continue;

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
