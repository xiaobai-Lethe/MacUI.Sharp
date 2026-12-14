using System.Runtime.InteropServices;
using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Compatibility;
using MacUI.Sharp.Platform;
using MacUI.Sharp.Primitives;
using MacUI.Sharp.Skia;
using SkiaSharp;

namespace MacUI.Sharp.Win32;

/// <summary>
/// High-performance zero-copy CPU software surface presenter inspired by Avalonia's Win32
/// <c>FramebufferManager</c> and AntdUI's partial-invalidation blit pipeline:
/// rasterizes Skia directly into a persistent top-down Win32 <c>CreateDIBSection</c> (zero
/// <c>ReadPixelsTo</c> memcpy and zero managed pinning) and presents only the damaged pixel
/// rectangle via <c>BitBlt</c> without blocking <c>DwmFlush</c> VBlank stalls.
/// </summary>
public sealed class Win32SoftwarePresenter : ISurfacePresenter, IRetainedSurfaceCapability, IDirtyRectPresentCapability
{
    private readonly IntPtr _hwnd;
    private SkiaSurfaceHost _surfaceHost;

    // Zero-copy Win32 DIB section backing store (preferred on Windows)
    private IntPtr _memDc;
    private IntPtr _hBitmap;
    private IntPtr _prevBitmap;
    private IntPtr _dibBits;
    private bool _isDirectDib;

    // Fallback managed buffer if CreateDIBSection is unavailable (e.g. non-Windows unit tests)
    private byte[]? _fallbackPixelBuffer;

    private int _width;
    private int _height;
    private float _lastDpiScale = 1f;
    private MacRect? _pendingDirtyDipRect;
    private bool _forceFullPresent = true;
    private MacPerformanceMode _performanceMode = MacPerformanceMode.Balanced;
    private SkiaMacCanvas? _activeCanvas;
    private bool _disposed;

    public Win32SoftwarePresenter(IntPtr hwnd, int width, int height)
    {
        _hwnd = hwnd;
        _width = Math.Max(1, width);
        _height = Math.Max(1, height);

        if (TryAllocateDirectDib(_width, _height, out SkiaSurfaceHost? directHost))
        {
            _surfaceHost = directHost!;
            _isDirectDib = true;
        }
        else
        {
            _surfaceHost = SkiaSurfaceHost.CreateSoftware(_width, _height);
            _fallbackPixelBuffer = new byte[_width * _height * 4];
            _isDirectDib = false;
        }
    }

    public RenderBackendType BackendType => RenderBackendType.Software;

    public string RendererDescription => _isDirectDib
        ? "Skia Software Raster (Win32 Zero-Copy DIB BitBlt)"
        : "Skia Software Raster (Win32 GDI StretchDIBits)";

    public bool SupportsPreservedBackBuffer => !_disposed;
    public bool IsRetainedGpuLayerActive => false;
    public long GpuResourceCacheBytes => 0L;

    /// <summary>
    /// Gets whether Skia is rasterizing directly into a zero-copy Win32 <c>CreateDIBSection</c>.
    /// </summary>
    public bool IsZeroCopyDirectDibActive => !_disposed && _isDirectDib;

    public void SetFrameDirtyRect(MacRect? dirtyDipRect)
    {
        if (!dirtyDipRect.HasValue || dirtyDipRect.Value.IsEmpty)
        {
            _pendingDirtyDipRect = null;
            _forceFullPresent = true;
            return;
        }

        _pendingDirtyDipRect = dirtyDipRect;
    }

    internal void MarkFullPresentRequired()
    {
        _forceFullPresent = true;
        _pendingDirtyDipRect = null;
    }

    public IMacCanvas? BeginFrame(int pixelWidth, int pixelHeight, float dpiScale)
    {
        if (_disposed)
            return null;

        int safeW = Math.Max(1, pixelWidth);
        int safeH = Math.Max(1, pixelHeight);
        if (safeW != _width || safeH != _height)
            Resize(safeW, safeH);

        _lastDpiScale = dpiScale > 0f && !float.IsNaN(dpiScale) && !float.IsInfinity(dpiScale) ? dpiScale : 1f;
        _pendingDirtyDipRect = null;

        _activeCanvas = _surfaceHost.BorrowCanvas();
        _activeCanvas.PerformanceMode = _performanceMode;
        SKCanvas nativeCanvas = _activeCanvas.NativeCanvas;
        if (nativeCanvas.SaveCount > 1)
            nativeCanvas.RestoreToCount(1);
        nativeCanvas.ResetMatrix();
        _activeCanvas.Save();
        if (Math.Abs(_lastDpiScale - 1f) > 0.001f)
            _activeCanvas.Scale(_lastDpiScale, _lastDpiScale);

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

        _surfaceHost.Flush();

        if (_hwnd == IntPtr.Zero || !PlatformInfo.IsWindows)
            return;

        ResolvePresentPixelRect(out int px, out int py, out int pw, out int ph);
        _forceFullPresent = false;
        _pendingDirtyDipRect = null;

        IntPtr hdc = Win32Native.GetDC(_hwnd);
        if (hdc == IntPtr.Zero)
            return;

        try
        {
            if (_isDirectDib && _memDc != IntPtr.Zero)
            {
                // Zero-copy partial/full BitBlt straight from the Skia-backed DIB section!
                Win32Native.BitBlt(
                    hdc,
                    px,
                    py,
                    pw,
                    ph,
                    _memDc,
                    px,
                    py,
                    Win32Native.SRCCOPY);
            }
            else
            {
                PresentFallbackStretchDiBits(hdc);
            }
        }
        finally
        {
            Win32Native.ReleaseDC(_hwnd, hdc);
        }
    }

    public void ApplyPerformanceMode(MacPerformanceMode mode)
    {
        _performanceMode = mode;
        if (!_disposed)
            _surfaceHost.ApplyPerformanceMode(mode);
    }

    public void SetVSyncEnabled(bool enabled)
    {
        // Software presentation uses non-blocking BitBlt paced accurately by Win32PlatformHost
        // (matching Avalonia's FramebufferManager) to avoid DwmFlush VBlank double-wait FPS halving.
    }

    public void PurgeIdleResources()
    {
        // Software rasterizer does not allocate GPU GRContext caches.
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
        _forceFullPresent = true;
        _pendingDirtyDipRect = null;

        if (_isDirectDib && TryResizeDirectDib(safeW, safeH))
            return;

        // Replace/dispose the old direct SKSurface BEFORE releasing the DIB section so Skia
        // never accesses unmapped _dibBits memory during surface teardown.
        _isDirectDib = false;
        try
        {
            _surfaceHost.Resize(safeW, safeH, 0);
        }
        finally
        {
            ReleaseDirectDib();
        }

        int required = safeW * safeH * 4;
        if (_fallbackPixelBuffer == null || _fallbackPixelBuffer.Length < required)
            _fallbackPixelBuffer = new byte[required];
    }

    public void Dispose()
    {
        if (_disposed)
            return;

        _disposed = true;
        _activeCanvas = null;
        _surfaceHost.Dispose();
        ReleaseDirectDib();
    }

    private void ResolvePresentPixelRect(out int x, out int y, out int width, out int height)
    {
        if (_forceFullPresent || !_pendingDirtyDipRect.HasValue || _pendingDirtyDipRect.Value.IsEmpty)
        {
            x = 0;
            y = 0;
            width = _width;
            height = _height;
            return;
        }

        MacRect dip = _pendingDirtyDipRect.Value;
        float scale = _lastDpiScale;
        const int padPx = 2;

        int left = MathHelper.Clamp((int)Math.Floor(dip.Left * scale) - padPx, 0, _width);
        int top = MathHelper.Clamp((int)Math.Floor(dip.Top * scale) - padPx, 0, _height);
        int right = MathHelper.Clamp((int)Math.Ceiling(dip.Right * scale) + padPx, 0, _width);
        int bottom = MathHelper.Clamp((int)Math.Ceiling(dip.Bottom * scale) + padPx, 0, _height);

        if (right <= left || bottom <= top)
        {
            x = 0;
            y = 0;
            width = _width;
            height = _height;
            return;
        }

        x = left;
        y = top;
        width = right - left;
        height = bottom - top;
    }

    private bool TryAllocateDirectDib(int width, int height, out SkiaSurfaceHost? host)
    {
        host = null;
        if (!PlatformInfo.IsWindows)
            return false;

        IntPtr memDc = Win32Native.CreateCompatibleDC(IntPtr.Zero);
        if (memDc == IntPtr.Zero)
            return false;

        if (!TryCreateTopDownDibBitmap(memDc, width, height, out IntPtr hBitmap, out IntPtr bits))
        {
            Win32Native.DeleteDC(memDc);
            return false;
        }

        IntPtr prevBitmap = Win32Native.SelectObject(memDc, hBitmap);
        int rowBytes = checked(width * 4);
        host = SkiaSurfaceHost.TryCreateSoftwareDirect(bits, width, height, rowBytes);
        if (host == null)
        {
            if (prevBitmap != IntPtr.Zero)
                Win32Native.SelectObject(memDc, prevBitmap);
            Win32Native.DeleteObject(hBitmap);
            Win32Native.DeleteDC(memDc);
            return false;
        }

        _memDc = memDc;
        _hBitmap = hBitmap;
        _prevBitmap = prevBitmap;
        _dibBits = bits;
        return true;
    }

    private bool TryResizeDirectDib(int width, int height)
    {
        if (!PlatformInfo.IsWindows || _memDc == IntPtr.Zero)
            return false;

        if (!TryCreateTopDownDibBitmap(_memDc, width, height, out IntPtr newBitmap, out IntPtr newBits))
            return false;

        int rowBytes = checked(width * 4);
        if (!_surfaceHost.RebindSoftwareDirect(newBits, width, height, rowBytes))
        {
            Win32Native.DeleteObject(newBitmap);
            return false;
        }

        IntPtr oldBitmap = Win32Native.SelectObject(_memDc, newBitmap);
        if (oldBitmap != IntPtr.Zero && oldBitmap != _prevBitmap)
            Win32Native.DeleteObject(oldBitmap);

        _hBitmap = newBitmap;
        _dibBits = newBits;
        return true;
    }

    private static bool TryCreateTopDownDibBitmap(IntPtr hdc, int width, int height, out IntPtr hBitmap, out IntPtr bits)
    {
        bits = IntPtr.Zero;
        var bmi = new Win32Native.BITMAPINFO
        {
            bmiHeader = new Win32Native.BITMAPINFOHEADER
            {
                biSize = (uint)Marshal.SizeOf(typeof(Win32Native.BITMAPINFOHEADER)),
                biWidth = width,
                biHeight = -height, // Negative height = top-down DIB matching Skia row order
                biPlanes = 1,
                biBitCount = 32,
                biCompression = Win32Native.BI_RGB,
                biSizeImage = (uint)(width * height * 4)
            }
        };

        hBitmap = Win32Native.CreateDIBSection(hdc, ref bmi, Win32Native.DIB_RGB_COLORS, out bits, IntPtr.Zero, 0);
        if (hBitmap == IntPtr.Zero || bits == IntPtr.Zero)
        {
            if (hBitmap != IntPtr.Zero)
                Win32Native.DeleteObject(hBitmap);
            hBitmap = IntPtr.Zero;
            bits = IntPtr.Zero;
            return false;
        }

        return true;
    }

    private void ReleaseDirectDib()
    {
        if (_memDc != IntPtr.Zero)
        {
            if (_prevBitmap != IntPtr.Zero)
                Win32Native.SelectObject(_memDc, _prevBitmap);
            if (_hBitmap != IntPtr.Zero)
                Win32Native.DeleteObject(_hBitmap);
            Win32Native.DeleteDC(_memDc);
        }
        else if (_hBitmap != IntPtr.Zero)
        {
            Win32Native.DeleteObject(_hBitmap);
        }

        _memDc = IntPtr.Zero;
        _hBitmap = IntPtr.Zero;
        _prevBitmap = IntPtr.Zero;
        _dibBits = IntPtr.Zero;
    }

    private void PresentFallbackStretchDiBits(IntPtr hdc)
    {
        int rowBytes = _width * 4;
        int requiredLength = rowBytes * _height;
        if (_fallbackPixelBuffer == null || _fallbackPixelBuffer.Length < requiredLength)
            _fallbackPixelBuffer = new byte[requiredLength];

        GCHandle handle = GCHandle.Alloc(_fallbackPixelBuffer, GCHandleType.Pinned);
        try
        {
            IntPtr bufferPtr = handle.AddrOfPinnedObject();
            _surfaceHost.ReadPixelsTo(bufferPtr, rowBytes);

            var bmi = new Win32Native.BITMAPINFO
            {
                bmiHeader = new Win32Native.BITMAPINFOHEADER
                {
                    biSize = (uint)Marshal.SizeOf(typeof(Win32Native.BITMAPINFOHEADER)),
                    biWidth = _width,
                    biHeight = -_height,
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
            handle.Free();
        }
    }
}
