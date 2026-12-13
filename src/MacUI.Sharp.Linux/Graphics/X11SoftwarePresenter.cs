using System.Runtime.InteropServices;
using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Platform;
using MacUI.Sharp.Skia;

namespace MacUI.Sharp.Linux;

/// <summary>
/// CPU software surface presenter for Linux X11 using Skia raster rendering
/// and <c>XCreateImage</c>/<c>XPutImage</c> 32-bit pixel presentation.
/// </summary>
public sealed class X11SoftwarePresenter : ISurfacePresenter
{
    private readonly IntPtr _display;
    private readonly IntPtr _window;
    private readonly IntPtr _visual;
    private readonly uint _depth;
    private readonly IntPtr _gc;
    private readonly SkiaSurfaceHost _surfaceHost;

    private IntPtr _nativePixelBuffer;
    private int _nativeBufferCapacity;
    private int _width;
    private int _height;
    private SkiaMacCanvas? _activeCanvas;
    private bool _disposed;

    public X11SoftwarePresenter(IntPtr display, IntPtr window, IntPtr visual, int depth, int width, int height)
    {
        _display = display;
        _window = window;
        _visual = visual;
        _depth = (uint)(depth > 0 ? depth : 24);
        _width = Math.Max(1, width);
        _height = Math.Max(1, height);
        _surfaceHost = SkiaSurfaceHost.CreateSoftware(_width, _height);

        if (PlatformInfo.IsLinux && _display != IntPtr.Zero && _window != IntPtr.Zero)
            _gc = X11Native.XCreateGC(_display, _window, UIntPtr.Zero, IntPtr.Zero);

        EnsureNativeBuffer(_width * _height * 4);
    }

    public RenderBackendType BackendType => RenderBackendType.Software;
    public string RendererDescription => "Skia Software Raster (Linux X11 XPutImage)";

    public IMacCanvas? BeginFrame(int pixelWidth, int pixelHeight, float dpiScale)
    {
        if (_disposed)
            return null;

        int safeW = Math.Max(1, pixelWidth);
        int safeH = Math.Max(1, pixelHeight);
        if (safeW != _width || safeH != _height)
            Resize(safeW, safeH);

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

        if (!PlatformInfo.IsLinux || _display == IntPtr.Zero || _window == IntPtr.Zero || _gc == IntPtr.Zero)
            return;

        int rowBytes = _width * 4;
        int requiredBytes = rowBytes * _height;
        EnsureNativeBuffer(requiredBytes);

        _surfaceHost.ReadPixelsTo(_nativePixelBuffer, rowBytes);

        IntPtr visual = _visual != IntPtr.Zero
            ? _visual
            : X11Native.XDefaultVisual(_display, X11Native.XDefaultScreen(_display));

        IntPtr xImage = X11Native.XCreateImage(
            _display,
            visual,
            _depth,
            X11Native.ZPixmap,
            0,
            _nativePixelBuffer,
            (uint)_width,
            (uint)_height,
            32,
            rowBytes);

        if (xImage == IntPtr.Zero)
            return;

        try
        {
            X11Native.XPutImage(
                _display,
                _window,
                _gc,
                xImage,
                0,
                0,
                0,
                0,
                (uint)_width,
                (uint)_height);
            X11Native.XFlush(_display);
        }
        finally
        {
            // Free only the XImage header struct; _nativePixelBuffer remains owned by this presenter.
            X11Native.XFree(xImage);
        }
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
        _surfaceHost.Resize(safeW, safeH, 0);
        EnsureNativeBuffer(safeW * safeH * 4);
    }

    public void Dispose()
    {
        if (_disposed)
            return;

        _disposed = true;
        _activeCanvas?.Dispose();
        _activeCanvas = null;
        _surfaceHost.Dispose();

        if (PlatformInfo.IsLinux && _display != IntPtr.Zero && _gc != IntPtr.Zero)
            X11Native.XFreeGC(_display, _gc);

        if (_nativePixelBuffer != IntPtr.Zero)
        {
            Marshal.FreeHGlobal(_nativePixelBuffer);
            _nativePixelBuffer = IntPtr.Zero;
            _nativeBufferCapacity = 0;
        }
    }

    private void EnsureNativeBuffer(int requiredBytes)
    {
        if (requiredBytes <= _nativeBufferCapacity && _nativePixelBuffer != IntPtr.Zero)
            return;

        if (_nativePixelBuffer != IntPtr.Zero)
            Marshal.FreeHGlobal(_nativePixelBuffer);

        _nativePixelBuffer = Marshal.AllocHGlobal(Math.Max(4, requiredBytes));
        _nativeBufferCapacity = Math.Max(4, requiredBytes);
    }
}
