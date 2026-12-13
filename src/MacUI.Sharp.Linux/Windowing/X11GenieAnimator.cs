using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;
using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Compatibility;
using MacUI.Sharp.Platform;
using MacUI.Sharp.Primitives;
using MacUI.Sharp.Skia;
using SkiaSharp;

namespace MacUI.Sharp.Linux;

/// <summary>
/// Lightweight Linux X11 <c>override_redirect</c> 32-bit ARGB TrueColor overlay animator that plays
/// macOS Genie Effect and Scale Effect window minimize, restore, and preview transitions via
/// <c>XCreateImage</c>/<c>XPutImage</c>. Safely degrades to a no-op when a 32-bit ARGB visual
/// or X11 compositor is unavailable.
/// </summary>
public static class X11GenieAnimator
{
    private const ulong CWOverrideRedirect = 1UL << 9;
    private const int MaxOverlayDimension = 16384;
    private const int DefaultDurationMs = 360;
    private const int MinDurationMs = 60;
    private const int MaxDurationMs = 3000;
    private const float DefaultDockSlotWidthDip = 56f;
    private const float DefaultDockSlotHeightDip = 36f;
    private const float DefaultDockBarHeightDip = 48f;
    private const float DefaultEdgeMarginDip = 8f;
    private const float DefaultOverlayPaddingPx = 24f;

    [DllImport(X11Native.LibX11)]
    internal static extern int XMapRaised(IntPtr display, IntPtr window);

    [DllImport(X11Native.LibX11)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool XTranslateCoordinates(
        IntPtr display,
        IntPtr srcWindow,
        IntPtr destWindow,
        int srcX,
        int srcY,
        out int destX,
        out int destY,
        out IntPtr childReturn);

    /// <summary>
    /// Computes a realistic bottom-edge 56x36 DIP-scaled dock target rectangle aligned near
    /// <paramref name="windowScreenRect"/> and clamped cleanly within the X11 display bounds.
    /// </summary>
    public static MacRect ComputeDefaultDockTarget(
        MacRect windowScreenRect,
        int screenWidth,
        int screenHeight,
        float dpiScale,
        out MacDockEdge edge)
    {
        edge = MacDockEdge.Bottom;

        float scale = IsFinite(dpiScale) && dpiScale > 0f ? dpiScale : 1f;
        float safeScreenW = screenWidth > 0 ? screenWidth : 1920f;
        float safeScreenH = screenHeight > 0 ? screenHeight : 1080f;

        float dockBarH = Math.Min(DefaultDockBarHeightDip * scale, safeScreenH);
        float slotW = Math.Min(DefaultDockSlotWidthDip * scale, safeScreenW);
        float slotH = Math.Min(DefaultDockSlotHeightDip * scale, dockBarH);
        float margin = Math.Min(DefaultEdgeMarginDip * scale, Math.Max(0f, (safeScreenW - slotW) * 0.5f));

        bool hasValidWindowX = IsFinite(windowScreenRect.X) &&
                               IsFinite(windowScreenRect.Width) &&
                               windowScreenRect.Width > 0f;

        float preferredX = hasValidWindowX
            ? windowScreenRect.CenterX - slotW * 0.5f
            : (safeScreenW - slotW) * 0.5f;

        float minX = margin;
        float maxX = safeScreenW - margin - slotW;
        float targetX = maxX >= minX
            ? MathHelper.Clamp(preferredX, minX, maxX)
            : (safeScreenW - slotW) * 0.5f;

        float dockTop = safeScreenH - dockBarH;
        float targetY = dockTop + (dockBarH - slotH) * 0.5f;

        return new MacRect(targetX, targetY, slotW, slotH);
    }

    /// <summary>
    /// Plays a minimize transition (<c>progress: 0 -&gt; 1</c>) on a 32-bit ARGB X11 overlay window.
    /// </summary>
    public static void PlayMinimize(
        IntPtr display,
        int screen,
        IntPtr rootWindow,
        SKImage snapshot,
        MacRect windowScreenRect,
        MacRect dockTargetRect,
        MacDockEdge edge,
        MacWindowMinimizeEffect effect,
        int durationMs,
        Action? onFirstFrameShown = null,
        int meshCols = 24,
        int meshRows = 32)
    {
        if (!PlatformInfo.IsLinux ||
            display == IntPtr.Zero ||
            rootWindow == IntPtr.Zero ||
            snapshot == null ||
            effect == MacWindowMinimizeEffect.None)
        {
            onFirstFrameShown?.Invoke();
            return;
        }

        RunOverlayAnimation(
            display,
            screen,
            rootWindow,
            snapshot,
            windowScreenRect,
            dockTargetRect,
            edge,
            effect,
            durationMs,
            playMinimizePhase: true,
            playRestorePhase: false,
            pauseBetweenPhasesMs: 0,
            meshCols,
            meshRows,
            onFirstFrameShown,
            onCompleted: null);
    }

    /// <summary>
    /// Plays a restore transition (<c>progress: 1 -&gt; 0</c>) on a 32-bit ARGB X11 overlay window.
    /// </summary>
    public static void PlayRestore(
        IntPtr display,
        int screen,
        IntPtr rootWindow,
        SKImage snapshot,
        MacRect windowScreenRect,
        MacRect dockTargetRect,
        MacDockEdge edge,
        MacWindowMinimizeEffect effect,
        int durationMs,
        Action? onCompleted = null,
        int meshCols = 24,
        int meshRows = 32)
    {
        if (!PlatformInfo.IsLinux ||
            display == IntPtr.Zero ||
            rootWindow == IntPtr.Zero ||
            snapshot == null ||
            effect == MacWindowMinimizeEffect.None)
        {
            onCompleted?.Invoke();
            return;
        }

        RunOverlayAnimation(
            display,
            screen,
            rootWindow,
            snapshot,
            windowScreenRect,
            dockTargetRect,
            edge,
            effect,
            durationMs,
            playMinimizePhase: false,
            playRestorePhase: true,
            pauseBetweenPhasesMs: 0,
            meshCols,
            meshRows,
            onFirstFrameShown: null,
            onCompleted);
    }

    /// <summary>
    /// Plays a seamless minimize-down + pause + restore-up preview on a 32-bit ARGB X11 overlay window.
    /// </summary>
    public static void PlayPreview(
        IntPtr display,
        int screen,
        IntPtr rootWindow,
        SKImage snapshot,
        MacRect windowScreenRect,
        MacRect dockTargetRect,
        MacDockEdge edge,
        MacWindowMinimizeEffect effect,
        int durationMs,
        Action? onFirstFrameShown = null,
        Action? onCompleted = null,
        int pauseMs = 120,
        int meshCols = 24,
        int meshRows = 32)
    {
        if (!PlatformInfo.IsLinux ||
            display == IntPtr.Zero ||
            rootWindow == IntPtr.Zero ||
            snapshot == null ||
            effect == MacWindowMinimizeEffect.None)
        {
            return;
        }

        RunOverlayAnimation(
            display,
            screen,
            rootWindow,
            snapshot,
            windowScreenRect,
            dockTargetRect,
            edge,
            effect,
            durationMs,
            playMinimizePhase: true,
            playRestorePhase: true,
            pauseBetweenPhasesMs: MathHelper.Clamp(pauseMs, 0, 1000),
            meshCols,
            meshRows,
            onFirstFrameShown,
            onCompleted);
    }

    private static void RunOverlayAnimation(
        IntPtr display,
        int screen,
        IntPtr rootWindow,
        SKImage snapshot,
        MacRect windowScreenRect,
        MacRect dockTargetRect,
        MacDockEdge edge,
        MacWindowMinimizeEffect effect,
        int durationMs,
        bool playMinimizePhase,
        bool playRestorePhase,
        int pauseBetweenPhasesMs,
        int meshCols,
        int meshRows,
        Action? onFirstFrameShown,
        Action? onCompleted)
    {
        bool isPreview = playMinimizePhase && playRestorePhase;
        bool firstFrameNotified = false;
        bool completedNotified = false;

        // Require a true 32-bit ARGB TrueColor visual; degrade cleanly to no-op if unavailable.
        if (X11Native.XMatchVisualInfo(display, screen, 32, X11Native.TrueColor, out X11Native.XVisualInfo visualInfo) == 0 ||
            visualInfo.visual == IntPtr.Zero)
        {
            if (!isPreview)
            {
                onFirstFrameShown?.Invoke();
                onCompleted?.Invoke();
            }
            return;
        }

        MacGenieGeometry geometry = ComputeAlignedOverlayGeometry(
            windowScreenRect,
            dockTargetRect,
            edge,
            DefaultOverlayPaddingPx);

        int overlayX = (int)Math.Round(geometry.OverlayBounds.X);
        int overlayY = (int)Math.Round(geometry.OverlayBounds.Y);
        int overlayW = (int)Math.Round(geometry.OverlayBounds.Width);
        int overlayH = (int)Math.Round(geometry.OverlayBounds.Height);

        if (overlayW <= 0 || overlayH <= 0 || overlayW > MaxOverlayDimension || overlayH > MaxOverlayDimension)
        {
            if (!isPreview)
            {
                onFirstFrameShown?.Invoke();
                onCompleted?.Invoke();
            }
            return;
        }

        int clampedDurationMs = MathHelper.Clamp(durationMs <= 0 ? DefaultDurationMs : durationMs, MinDurationMs, MaxDurationMs);
        int safeCols = MathHelper.Clamp(meshCols, 4, 128);
        int safeRows = MathHelper.Clamp(meshRows, 4, 128);
        const double frameIntervalMs = 1000.0 / 60.0;

        IntPtr colormap = IntPtr.Zero;
        IntPtr overlayWindow = IntPtr.Zero;
        IntPtr gc = IntPtr.Zero;
        IntPtr nativePixelBuffer = IntPtr.Zero;
        IntPtr xImage = IntPtr.Zero;
        SKBitmap? frameBitmap = null;

        try
        {
            colormap = X11Native.XCreateColormap(display, rootWindow, visualInfo.visual, X11Native.AllocNone);
            if (colormap == IntPtr.Zero)
                return;

            var attrs = new X11Native.XSetWindowAttributes
            {
                colormap = colormap,
                background_pixel = IntPtr.Zero,
                border_pixel = IntPtr.Zero,
                override_redirect = 1
            };

            ulong valueMask =
                X11Native.CWColormap |
                X11Native.CWBackPixel |
                X11Native.CWBorderPixel |
                CWOverrideRedirect;

            overlayWindow = X11Native.XCreateWindow(
                display,
                rootWindow,
                overlayX,
                overlayY,
                (uint)overlayW,
                (uint)overlayH,
                0,
                32,
                (uint)X11Native.InputOutput,
                visualInfo.visual,
                new UIntPtr(valueMask),
                ref attrs);

            if (overlayWindow == IntPtr.Zero)
                return;

            gc = X11Native.XCreateGC(display, overlayWindow, UIntPtr.Zero, IntPtr.Zero);
            if (gc == IntPtr.Zero)
                return;

            int rowBytes = checked(overlayW * 4);
            int totalBytes = checked(rowBytes * overlayH);
            nativePixelBuffer = Marshal.AllocHGlobal(Math.Max(4, totalBytes));

            xImage = X11Native.XCreateImage(
                display,
                visualInfo.visual,
                32,
                X11Native.ZPixmap,
                0,
                nativePixelBuffer,
                (uint)overlayW,
                (uint)overlayH,
                32,
                rowBytes);

            if (xImage == IntPtr.Zero)
                return;

            frameBitmap = new SKBitmap(new SKImageInfo(overlayW, overlayH, SKColorType.Bgra8888, SKAlphaType.Premul));

            XMapRaised(display, overlayWindow);

            float initialProgress = playMinimizePhase ? 0f : 1f;
            RenderAndPresentX11Frame(
                display,
                overlayWindow,
                gc,
                xImage,
                nativePixelBuffer,
                frameBitmap,
                snapshot,
                geometry,
                effect,
                initialProgress,
                safeCols,
                safeRows,
                overlayW,
                overlayH);

            firstFrameNotified = true;
            onFirstFrameShown?.Invoke();

            if (playMinimizePhase)
            {
                RunProgressSweep(
                    display,
                    overlayWindow,
                    gc,
                    xImage,
                    nativePixelBuffer,
                    frameBitmap,
                    snapshot,
                    geometry,
                    effect,
                    reverse: false,
                    clampedDurationMs,
                    frameIntervalMs,
                    safeCols,
                    safeRows,
                    overlayW,
                    overlayH);
            }

            if (playMinimizePhase && playRestorePhase && pauseBetweenPhasesMs > 0)
            {
                Thread.Sleep(pauseBetweenPhasesMs);
            }

            if (playRestorePhase)
            {
                RunProgressSweep(
                    display,
                    overlayWindow,
                    gc,
                    xImage,
                    nativePixelBuffer,
                    frameBitmap,
                    snapshot,
                    geometry,
                    effect,
                    reverse: true,
                    clampedDurationMs,
                    frameIntervalMs,
                    safeCols,
                    safeRows,
                    overlayW,
                    overlayH);
            }

            completedNotified = true;
            onCompleted?.Invoke();
        }
        catch
        {
            // Degrade safely on headless/uncomposited X11 servers.
        }
        finally
        {
            frameBitmap?.Dispose();

            if (xImage != IntPtr.Zero)
            {
                // Free only the XImage header struct; nativePixelBuffer is freed below.
                X11Native.XFree(xImage);
            }

            if (nativePixelBuffer != IntPtr.Zero)
                Marshal.FreeHGlobal(nativePixelBuffer);

            if (gc != IntPtr.Zero)
                X11Native.XFreeGC(display, gc);

            if (overlayWindow != IntPtr.Zero)
            {
                X11Native.XUnmapWindow(display, overlayWindow);
                X11Native.XDestroyWindow(display, overlayWindow);
            }

            if (colormap != IntPtr.Zero)
                X11Native.XFreeColormap(display, colormap);

            X11Native.XFlush(display);

            if (!firstFrameNotified && !isPreview)
                onFirstFrameShown?.Invoke();

            if (!completedNotified && (!isPreview || firstFrameNotified))
                onCompleted?.Invoke();
        }
    }

    private static void RunProgressSweep(
        IntPtr display,
        IntPtr overlayWindow,
        IntPtr gc,
        IntPtr xImage,
        IntPtr nativePixelBuffer,
        SKBitmap frameBitmap,
        SKImage snapshot,
        MacGenieGeometry geometry,
        MacWindowMinimizeEffect effect,
        bool reverse,
        int durationMs,
        double frameIntervalMs,
        int meshCols,
        int meshRows,
        int overlayW,
        int overlayH)
    {
        var sw = Stopwatch.StartNew();
        double nextFrameMs = frameIntervalMs;

        while (true)
        {
            double elapsedMs = sw.Elapsed.TotalMilliseconds;
            float t = (float)MathHelper.Clamp(elapsedMs / durationMs, 0.0, 1.0);
            float progress = reverse ? (1f - t) : t;

            RenderAndPresentX11Frame(
                display,
                overlayWindow,
                gc,
                xImage,
                nativePixelBuffer,
                frameBitmap,
                snapshot,
                geometry,
                effect,
                progress,
                meshCols,
                meshRows,
                overlayW,
                overlayH);

            if (t >= 1f)
                break;

            double remainingMs = nextFrameMs - sw.Elapsed.TotalMilliseconds;
            if (remainingMs > 1.5)
                Thread.Sleep((int)Math.Min(16, Math.Floor(remainingMs)));
            else if (remainingMs > 0.25)
                Thread.Yield();

            nextFrameMs += frameIntervalMs;
            double nowMs = sw.Elapsed.TotalMilliseconds;
            if (nextFrameMs <= nowMs)
                nextFrameMs = nowMs + frameIntervalMs;
        }
    }

    private static void RenderAndPresentX11Frame(
        IntPtr display,
        IntPtr overlayWindow,
        IntPtr gc,
        IntPtr xImage,
        IntPtr nativePixelBuffer,
        SKBitmap frameBitmap,
        SKImage snapshot,
        MacGenieGeometry geometry,
        MacWindowMinimizeEffect effect,
        float progress,
        int meshCols,
        int meshRows,
        int overlayW,
        int overlayH)
    {
        MacGenieEffectRenderer.RenderFrameToBitmap(
            frameBitmap,
            snapshot,
            geometry,
            effect,
            progress,
            meshCols,
            meshRows,
            drawShadow: true);

        CopyBitmapToBuffer(frameBitmap, nativePixelBuffer, overlayW, overlayH);

        X11Native.XPutImage(
            display,
            overlayWindow,
            gc,
            xImage,
            0,
            0,
            0,
            0,
            (uint)overlayW,
            (uint)overlayH);
        X11Native.XFlush(display);
    }

    private static unsafe void CopyBitmapToBuffer(SKBitmap bitmap, IntPtr destBuffer, int width, int height)
    {
        IntPtr srcPixels = bitmap.GetPixels();
        if (srcPixels == IntPtr.Zero || destBuffer == IntPtr.Zero || width <= 0 || height <= 0)
            return;

        int dstRowBytes = checked(width * 4);
        int srcRowBytes = bitmap.RowBytes;

        if (srcRowBytes == dstRowBytes)
        {
            long totalBytes = (long)dstRowBytes * height;
            Buffer.MemoryCopy(srcPixels.ToPointer(), destBuffer.ToPointer(), totalBytes, totalBytes);
            return;
        }

        byte* srcPtr = (byte*)srcPixels.ToPointer();
        byte* dstPtr = (byte*)destBuffer.ToPointer();
        int copyBytes = Math.Min(srcRowBytes, dstRowBytes);
        for (int row = 0; row < height; row++)
        {
            Buffer.MemoryCopy(
                srcPtr + (long)row * srcRowBytes,
                dstPtr + (long)row * dstRowBytes,
                dstRowBytes,
                copyBytes);
        }
    }

    private static MacGenieGeometry ComputeAlignedOverlayGeometry(
        MacRect windowScreenRect,
        MacRect dockTargetScreenRect,
        MacDockEdge edge,
        float padding)
    {
        MacGenieGeometry raw = MacGenieMeshCalculator.ComputeOverlayGeometry(
            windowScreenRect,
            dockTargetScreenRect,
            edge,
            padding);

        float alignedX = (float)Math.Floor(raw.OverlayBounds.X);
        float alignedY = (float)Math.Floor(raw.OverlayBounds.Y);
        float alignedRight = (float)Math.Ceiling(raw.OverlayBounds.Right);
        float alignedBottom = (float)Math.Ceiling(raw.OverlayBounds.Bottom);
        float alignedW = Math.Max(1f, alignedRight - alignedX);
        float alignedH = Math.Max(1f, alignedBottom - alignedY);

        float winLeft = Math.Min(windowScreenRect.Left, windowScreenRect.Right);
        float winTop = Math.Min(windowScreenRect.Top, windowScreenRect.Bottom);
        float winW = Math.Abs(windowScreenRect.Right - windowScreenRect.Left);
        float winH = Math.Abs(windowScreenRect.Bottom - windowScreenRect.Top);

        float dstLeft = Math.Min(dockTargetScreenRect.Left, dockTargetScreenRect.Right);
        float dstTop = Math.Min(dockTargetScreenRect.Top, dockTargetScreenRect.Bottom);
        float dstW = Math.Abs(dockTargetScreenRect.Right - dockTargetScreenRect.Left);
        float dstH = Math.Abs(dockTargetScreenRect.Bottom - dockTargetScreenRect.Top);

        return new MacGenieGeometry(
            new MacRect(alignedX, alignedY, alignedW, alignedH),
            new MacRect(winLeft - alignedX, winTop - alignedY, winW, winH),
            new MacRect(dstLeft - alignedX, dstTop - alignedY, dstW, dstH),
            edge);
    }

    private static bool IsFinite(float value) => !float.IsNaN(value) && !float.IsInfinity(value);
}
