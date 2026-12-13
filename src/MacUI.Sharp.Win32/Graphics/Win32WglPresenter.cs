using System.Runtime.InteropServices;
using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Platform;
using MacUI.Sharp.Skia;
using SkiaSharp;

namespace MacUI.Sharp.Win32;

/// <summary>
/// Hardware-accelerated Win32 surface presenter using native OpenGL (WGL) and Skia GPU.
/// </summary>
public sealed class Win32WglPresenter : ISurfacePresenter
{
    [UnmanagedFunctionPointer(CallingConvention.Winapi)]
    private delegate int WglSwapIntervalExtDelegate(int interval);

    private readonly IntPtr _hwnd;
    private readonly IntPtr _hdc;
    private readonly IntPtr _hglrc;
    private readonly GRGlInterface _glInterface;
    private readonly SkiaSurfaceHost _surfaceHost;

    private int _width;
    private int _height;
    private SkiaMacCanvas? _activeCanvas;
    private bool _disposed;

    private Win32WglPresenter(
        IntPtr hwnd,
        IntPtr hdc,
        IntPtr hglrc,
        GRGlInterface glInterface,
        SkiaSurfaceHost surfaceHost,
        int width,
        int height,
        string rendererDescription)
    {
        _hwnd = hwnd;
        _hdc = hdc;
        _hglrc = hglrc;
        _glInterface = glInterface;
        _surfaceHost = surfaceHost;
        _width = width;
        _height = height;
        RendererDescription = rendererDescription;
    }

    public RenderBackendType BackendType => RenderBackendType.Wgl;
    public string RendererDescription { get; }

    public static (Win32WglPresenter? Presenter, string Description, string? FailureReason) TryCreate(
        IntPtr hwnd,
        int width,
        int height,
        MacPlatformOptions options)
    {
        if (!PlatformInfo.IsWindows)
            return (null, string.Empty, "WGL is only supported on Windows.");

        if (hwnd == IntPtr.Zero)
            return (null, string.Empty, "Window handle is null.");

        int safeW = Math.Max(1, width);
        int safeH = Math.Max(1, height);

        IntPtr hdc = IntPtr.Zero;
        IntPtr hglrc = IntPtr.Zero;
        GRGlInterface? glInterface = null;
        SkiaSurfaceHost? surfaceHost = null;

        try
        {
            hdc = Win32Native.GetDC(hwnd);
            if (hdc == IntPtr.Zero)
                return Cleanup("GetDC failed for WGL window.");

            var pfd = new Win32Native.PIXELFORMATDESCRIPTOR
            {
                nSize = (ushort)Marshal.SizeOf(typeof(Win32Native.PIXELFORMATDESCRIPTOR)),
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

            surfaceHost = SkiaSurfaceHost.TryCreateGl(glInterface, 0, safeW, safeH);
            if (surfaceHost == null)
                return Cleanup("SkiaSurfaceHost.TryCreateGl failed for WGL context.");

            TryEnableVSync();

            IntPtr versionPtr = Win32Native.glGetString(Win32Native.GL_VERSION);
            string version = versionPtr != IntPtr.Zero ? (Marshal.PtrToStringAnsi(versionPtr) ?? string.Empty) : string.Empty;
            string description = string.IsNullOrEmpty(version) ? $"WGL ({renderer})" : $"WGL {version} ({renderer})";

            var presenter = new Win32WglPresenter(
                hwnd,
                hdc,
                hglrc,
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
            surfaceHost?.Dispose();
            glInterface?.Dispose();

            if (hglrc != IntPtr.Zero)
            {
                Win32Native.wglMakeCurrent(IntPtr.Zero, IntPtr.Zero);
                Win32Native.wglDeleteContext(hglrc);
            }

            if (hdc != IntPtr.Zero)
                Win32Native.ReleaseDC(hwnd, hdc);

            return (null, string.Empty, reason);
        }
    }

    public IMacCanvas? BeginFrame(int pixelWidth, int pixelHeight, float dpiScale)
    {
        if (_disposed)
            return null;

        int safeW = Math.Max(1, pixelWidth);
        int safeH = Math.Max(1, pixelHeight);

        if (!Win32Native.wglMakeCurrent(_hdc, _hglrc))
            return null;

        if (safeW != _width || safeH != _height)
        {
            _width = safeW;
            _height = safeH;
            _surfaceHost.Resize(safeW, safeH, 0);
        }

        Win32Native.glViewport(0, 0, safeW, safeH);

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
        Win32Native.glFlush();
        Win32Native.SwapBuffers(_hdc);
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
        if (Win32Native.wglMakeCurrent(_hdc, _hglrc))
            _surfaceHost.Resize(safeW, safeH, 0);
    }

    internal SKImage? TryCaptureGpuRasterSnapshot(int pixelWidth, int pixelHeight, Action<IMacCanvas> renderAction)
    {
        if (_disposed || renderAction == null || pixelWidth <= 0 || pixelHeight <= 0)
            return null;

        GRContext? grContext = _surfaceHost.GrContext;
        if (grContext == null || !Win32Native.wglMakeCurrent(_hdc, _hglrc))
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
        Win32Native.wglMakeCurrent(_hdc, _hglrc);
        _surfaceHost.Dispose();
        _glInterface.Dispose();
        Win32Native.wglMakeCurrent(IntPtr.Zero, IntPtr.Zero);
        Win32Native.wglDeleteContext(_hglrc);
        if (_hdc != IntPtr.Zero)
            Win32Native.ReleaseDC(_hwnd, _hdc);
    }

    private static void TryEnableVSync()
    {
        try
        {
            IntPtr procPtr = Win32Native.wglGetProcAddress("wglSwapIntervalEXT");
            long addr = procPtr.ToInt64();
            // wglGetProcAddress returns 0, 1, 2, 3, or -1 on failure.
            if (addr > 3L || addr < -1L)
            {
                var swapInterval = Marshal.GetDelegateForFunctionPointer<WglSwapIntervalExtDelegate>(procPtr);
                swapInterval(1);
            }
        }
        catch
        {
            // Ignore drivers that do not expose WGL_EXT_swap_control.
        }
    }
}
