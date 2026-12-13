using System.Runtime.InteropServices;
using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Platform;
using MacUI.Sharp.Skia;

namespace MacUI.Sharp.Win32;

/// <summary>
/// Zero-flicker CPU software surface presenter that renders with Skia raster and presents
/// 32-bit BGRA top-down DIB pixels directly via Win32 <c>StretchDIBits</c>.
/// </summary>
public sealed class Win32SoftwarePresenter : ISurfacePresenter
{
    private readonly IntPtr _hwnd;
    private readonly SkiaSurfaceHost _surfaceHost;
    private byte[] _pixelBuffer;
    private int _width;
    private int _height;
    private SkiaMacCanvas? _activeCanvas;
    private bool _disposed;

    public Win32SoftwarePresenter(IntPtr hwnd, int width, int height)
    {
        _hwnd = hwnd;
        _width = Math.Max(1, width);
        _height = Math.Max(1, height);
        _surfaceHost = SkiaSurfaceHost.CreateSoftware(_width, _height);
        _pixelBuffer = new byte[_width * _height * 4];
    }

    public RenderBackendType BackendType => RenderBackendType.Software;
    public string RendererDescription => "Skia Software Raster (Win32 GDI StretchDIBits)";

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

        if (_hwnd == IntPtr.Zero || !PlatformInfo.IsWindows)
            return;

        int rowBytes = _width * 4;
        int requiredLength = rowBytes * _height;
        if (_pixelBuffer.Length < requiredLength)
            _pixelBuffer = new byte[requiredLength];

        GCHandle handle = GCHandle.Alloc(_pixelBuffer, GCHandleType.Pinned);
        IntPtr hdc = IntPtr.Zero;
        try
        {
            IntPtr bufferPtr = handle.AddrOfPinnedObject();
            _surfaceHost.ReadPixelsTo(bufferPtr, rowBytes);

            hdc = Win32Native.GetDC(_hwnd);
            if (hdc == IntPtr.Zero)
                return;

            var bmi = new Win32Native.BITMAPINFO
            {
                bmiHeader = new Win32Native.BITMAPINFOHEADER
                {
                    biSize = (uint)Marshal.SizeOf(typeof(Win32Native.BITMAPINFOHEADER)),
                    biWidth = _width,
                    biHeight = -_height, // Negative height = top-down DIB matching Skia row order
                    biPlanes = 1,
                    biBitCount = 32,
                    biCompression = Win32Native.BI_RGB,
                    biSizeImage = (uint)requiredLength
                }
            };

            Win32Native.StretchDIBits(
                hdc,
                0,
                0,
                _width,
                _height,
                0,
                0,
                _width,
                _height,
                bufferPtr,
                ref bmi,
                Win32Native.DIB_RGB_COLORS,
                Win32Native.SRCCOPY);
        }
        finally
        {
            if (hdc != IntPtr.Zero)
                Win32Native.ReleaseDC(_hwnd, hdc);
            handle.Free();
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

        int required = safeW * safeH * 4;
        if (_pixelBuffer.Length < required)
            _pixelBuffer = new byte[required];
    }

    public void Dispose()
    {
        if (_disposed)
            return;

        _disposed = true;
        _activeCanvas?.Dispose();
        _activeCanvas = null;
        _surfaceHost.Dispose();
    }
}
