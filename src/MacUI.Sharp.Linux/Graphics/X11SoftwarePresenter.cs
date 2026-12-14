using System.Runtime.InteropServices;
using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Compatibility;
using MacUI.Sharp.Platform;
using MacUI.Sharp.Primitives;
using MacUI.Sharp.Skia;
using SkiaSharp;

namespace MacUI.Sharp.Linux;

/// <summary>
/// High-performance zero-copy CPU software surface presenter for Linux X11:
/// rasterizes Skia directly into unmanaged BGRA8888 memory backing a cached <c>XImage</c>
/// (eliminating per-frame <c>ReadPixelsTo</c> copies and <c>XCreateImage</c>/<c>XFree</c> churn)
/// and presents only the damaged pixel rectangle via <c>XPutImage</c>.
/// </summary>
public sealed class X11SoftwarePresenter : ISurfacePresenter, IRetainedSurfaceCapability, IDirtyRectPresentCapability
{
    private readonly IntPtr _display;
    private readonly IntPtr _window;
    private readonly IntPtr _visual;
    private readonly uint _depth;
    private readonly IntPtr _gc;
    private readonly SkiaSurfaceHost _surfaceHost;

    private IntPtr _nativePixelBuffer;
    private int _nativeBufferCapacity;
    private IntPtr _cachedXImage;
    private bool _isDirectBuffer;
    private int _width;
    private int _height;
    private float _lastDpiScale = 1f;
    private MacRect? _pendingDirtyDipRect;
    private bool _forceFullPresent = true;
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

        if (PlatformInfo.IsLinux && _display != IntPtr.Zero && _window != IntPtr.Zero)
            _gc = X11Native.XCreateGC(_display, _window, UIntPtr.Zero, IntPtr.Zero);

        EnsureNativeBuffer(_width * _height * 4);
        SkiaSurfaceHost? directHost = SkiaSurfaceHost.TryCreateSoftwareDirect(_nativePixelBuffer, _width, _height, _width * 4);
        if (directHost != null)
        {
            _surfaceHost = directHost;
            _isDirectBuffer = true;
        }
        else
        {
            _surfaceHost = SkiaSurfaceHost.CreateSoftware(_width, _height);
            _isDirectBuffer = false;
        }

        RebuildCachedXImage();
    }

    public RenderBackendType BackendType => RenderBackendType.Software;
    public string RendererDescription => _isDirectBuffer
        ? "Skia Software Raster (Linux X11 Zero-Copy XPutImage)"
        : "Skia Software Raster (Linux X11 XPutImage)";

    /// <inheritdoc />
    public bool SupportsPreservedBackBuffer => true;

    /// <inheritdoc />
    public bool IsRetainedGpuLayerActive => false;

    /// <inheritdoc />
    public long GpuResourceCacheBytes => 0L;

    /// <inheritdoc />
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

        if (!PlatformInfo.IsLinux || _display == IntPtr.Zero || _window == IntPtr.Zero || _gc == IntPtr.Zero)
            return;

        int rowBytes = _width * 4;
        int requiredBytes = rowBytes * _height;
        EnsureNativeBuffer(requiredBytes);

        if (!_isDirectBuffer)
            _surfaceHost.ReadPixelsTo(_nativePixelBuffer, rowBytes);

        if (_cachedXImage == IntPtr.Zero)
            RebuildCachedXImage();

        if (_cachedXImage == IntPtr.Zero)
            return;

        ResolvePresentPixelRect(out int px, out int py, out int pw, out int ph);
        _forceFullPresent = false;
        _pendingDirtyDipRect = null;

        X11Native.XPutImage(
            _display,
            _window,
            _gc,
            _cachedXImage,
            px,
            py,
            px,
            py,
            (uint)pw,
            (uint)ph);
        X11Native.XFlush(_display);
    }

    public void Resize(int pixelWidth, int pixelHeight)
    {
        if (_disposed)
            return;

        int safeW = Math.Max(1, pixelWidth);
        int safeH = Math.Max(1, pixelHeight);
        if (safeW == _width && safeH == _height)
            return;

        int rowBytes = checked(safeW * 4);
        int requiredBytes = checked(rowBytes * safeH);

        IntPtr oldBuffer = _nativePixelBuffer;
        bool needNewBuffer = requiredBytes > _nativeBufferCapacity || oldBuffer == IntPtr.Zero;
        // Allocate the replacement pixel buffer BEFORE rebinding or disposing the previous SKSurface
        // so the old direct-mapped SKSurface never references freed unmanaged memory.
        IntPtr targetBuffer = needNewBuffer ? Marshal.AllocHGlobal(requiredBytes) : oldBuffer;
        bool adoptedNewBuffer = false;

        try
        {
            ReleaseCachedXImage();

            if (_isDirectBuffer && _surfaceHost.RebindSoftwareDirect(targetBuffer, safeW, safeH, rowBytes))
            {
                if (needNewBuffer)
                {
                    _nativePixelBuffer = targetBuffer;
                    _nativeBufferCapacity = requiredBytes;
                    adoptedNewBuffer = true;
                }
            }
            else
            {
                _isDirectBuffer = false;
                _surfaceHost.Resize(safeW, safeH, 0);
                if (needNewBuffer)
                {
                    _nativePixelBuffer = targetBuffer;
                    _nativeBufferCapacity = requiredBytes;
                    adoptedNewBuffer = true;
                }
            }

            _width = safeW;
            _height = safeH;
            _forceFullPresent = true;
            _pendingDirtyDipRect = null;
        }
        catch
        {
            if (needNewBuffer && !adoptedNewBuffer && targetBuffer != IntPtr.Zero)
                Marshal.FreeHGlobal(targetBuffer);
            throw;
        }
        finally
        {
            if (needNewBuffer && adoptedNewBuffer && oldBuffer != IntPtr.Zero)
                Marshal.FreeHGlobal(oldBuffer);
        }

        RebuildCachedXImage();
    }

    /// <inheritdoc />
    public void ApplyPerformanceMode(MacPerformanceMode mode)
    {
        if (!_disposed)
            _surfaceHost.ApplyPerformanceMode(mode);
    }

    /// <inheritdoc />
    public void SetVSyncEnabled(bool enabled)
    {
        // CPU XPutImage software presenter does not control a GPU swap chain.
    }

    /// <inheritdoc />
    public void PurgeIdleResources()
    {
        // CPU software raster host holds no GPU resource cache to purge.
    }

    public void Dispose()
    {
        if (_disposed)
            return;

        _disposed = true;
        _activeCanvas = null;
        ReleaseCachedXImage();
        _surfaceHost.Dispose();

        if (_gc != IntPtr.Zero && PlatformInfo.IsLinux && _display != IntPtr.Zero)
            X11Native.XFreeGC(_display, _gc);

        if (_nativePixelBuffer != IntPtr.Zero)
        {
            Marshal.FreeHGlobal(_nativePixelBuffer);
            _nativePixelBuffer = IntPtr.Zero;
            _nativeBufferCapacity = 0;
        }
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

    private void RebuildCachedXImage()
    {
        ReleaseCachedXImage();
        if (!PlatformInfo.IsLinux || _display == IntPtr.Zero || _nativePixelBuffer == IntPtr.Zero)
            return;

        IntPtr visual = _visual != IntPtr.Zero
            ? _visual
            : X11Native.XDefaultVisual(_display, X11Native.XDefaultScreen(_display));

        _cachedXImage = X11Native.XCreateImage(
            _display,
            visual,
            _depth,
            X11Native.ZPixmap,
            0,
            _nativePixelBuffer,
            (uint)_width,
            (uint)_height,
            32,
            _width * 4);
    }

    private void ReleaseCachedXImage()
    {
        if (_cachedXImage != IntPtr.Zero)
        {
            // Free only the XImage header struct; _nativePixelBuffer remains owned by this presenter.
            X11Native.XFree(_cachedXImage);
            _cachedXImage = IntPtr.Zero;
        }
    }

    private void EnsureNativeBuffer(int requiredBytes)
    {
        if (requiredBytes <= _nativeBufferCapacity && _nativePixelBuffer != IntPtr.Zero)
            return;

        IntPtr newBuffer = Marshal.AllocHGlobal(requiredBytes);
        IntPtr oldBuffer = _nativePixelBuffer;

        ReleaseCachedXImage();
        _nativePixelBuffer = newBuffer;
        _nativeBufferCapacity = requiredBytes;

        if (oldBuffer != IntPtr.Zero)
            Marshal.FreeHGlobal(oldBuffer);
    }
}
