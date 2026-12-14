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
/// all 6 macOS-inspired window minimize/restore effects (<see cref="MacWindowMinimizeEffect.None"/>,
/// <see cref="MacWindowMinimizeEffect.Genie"/>, <see cref="MacWindowMinimizeEffect.Scale"/>,
/// <see cref="MacWindowMinimizeEffect.FadeSlide"/>, <see cref="MacWindowMinimizeEffect.Suck"/>,
/// <see cref="MacWindowMinimizeEffect.FlipCollapse"/>) and smooth dual-snapshot maximize/fullscreen/restore
/// transitions (<see cref="MacWindowMaximizeEffect"/>) via <c>XCreateImage</c>/<c>XPutImage</c>.
/// Safely degrades to a no-op when a 32-bit ARGB visual or X11 compositor is unavailable.
/// </summary>
public static class X11GenieAnimator
{
    private const ulong CWOverrideRedirect = 1UL << 9;
    private const int MaxOverlayDimension = 16384;
    private const int DefaultDurationMs = 360;
    private const int DefaultMaximizeDurationMs = 280;
    private const int MinDurationMs = 60;
    private const int MaxDurationMs = 3000;
    private const float DefaultDockSlotWidthDip = 56f;
    private const float DefaultDockSlotHeightDip = 36f;
    private const float DefaultDockBarHeightDip = 48f;
    private const float DefaultEdgeMarginDip = 8f;
    private const float DefaultOverlayPaddingPx = 24f;
    private const float DefaultMaximizeOverlayPaddingPx = 28f;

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
    /// Resolves an EWMH <c>_NET_WM_ICON_GEOMETRY</c> quadruple (<c>[x, y, width, height]</c>) published by
    /// Linux panels/docks (GNOME Dash-to-Dock, KDE Plasma, Plank, XFCE, Cinnamon) into a normalized
    /// dock target rectangle and inferred screen <see cref="MacDockEdge"/>.
    /// </summary>
    public static bool TryResolveIconGeometryTarget(
        int[]? iconGeometry,
        int screenWidth,
        int screenHeight,
        out MacDockEdge edge,
        out MacRect targetRect)
    {
        edge = MacDockEdge.Bottom;
        targetRect = MacRect.Empty;

        if (iconGeometry == null || iconGeometry.Length < 4)
            return false;

        int x = iconGeometry[0];
        int y = iconGeometry[1];
        int w = iconGeometry[2];
        int h = iconGeometry[3];

        if (w <= 0 || h <= 0 || w > 1024 || h > 512)
            return false;

        float safeScreenW = screenWidth > 0 ? screenWidth : 1920f;
        float safeScreenH = screenHeight > 0 ? screenHeight : 1080f;

        float cx = x + w * 0.5f;
        float cy = y + h * 0.5f;
        float distLeft = Math.Max(0f, cx);
        float distRight = Math.Max(0f, safeScreenW - cx);
        float distTop = Math.Max(0f, cy);
        float distBottom = Math.Max(0f, safeScreenH - cy);

        float minDist = distBottom;
        edge = MacDockEdge.Bottom;
        if (distTop < minDist)
        {
            minDist = distTop;
            edge = MacDockEdge.Top;
        }
        if (distLeft < minDist)
        {
            minDist = distLeft;
            edge = MacDockEdge.Left;
        }
        if (distRight < minDist)
        {
            edge = MacDockEdge.Right;
        }

        targetRect = new MacRect(x, y, w, h);
        return true;
    }

    /// <summary>
    /// Plays a minimize transition (<c>progress: 0 -&gt; 1</c>) across all 6 <see cref="MacWindowMinimizeEffect"/>
    /// styles on a 32-bit ARGB X11 overlay window.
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
        int meshRows = 32,
        int displayHz = 60)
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
            displayHz,
            onFirstFrameShown,
            onCompleted: null);
    }

    /// <summary>
    /// Plays a restore transition (<c>progress: 1 -&gt; 0</c>) across all 6 <see cref="MacWindowMinimizeEffect"/>
    /// styles on a 32-bit ARGB X11 overlay window.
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
        int meshRows = 32,
        int displayHz = 60)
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
            displayHz,
            onFirstFrameShown: null,
            onCompleted);
    }

    /// <summary>
    /// Plays a seamless minimize-down + pause + restore-up preview across all 6
    /// <see cref="MacWindowMinimizeEffect"/> styles on a 32-bit ARGB X11 overlay window.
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
        int meshRows = 32,
        int displayHz = 60)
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
            displayHz,
            onFirstFrameShown,
            onCompleted);
    }

    /// <summary>
    /// Plays a smooth dual-snapshot maximize, fullscreen, or restore transition (<c>progress: 0 -&gt; 1</c>)
    /// blending <paramref name="fromSnapshot"/> into <paramref name="toSnapshot"/> across all
    /// <see cref="MacWindowMaximizeEffect"/> styles on a 32-bit ARGB X11 <c>override_redirect</c> overlay window.
    /// Gracefully invokes callbacks and returns as a no-op when not running on Linux or when a 32-bit ARGB
    /// TrueColor visual or X11 compositor is unavailable.
    /// </summary>
    public static void PlayMaximizeTransition(
        IntPtr display,
        int screen,
        IntPtr rootWindow,
        SKImage fromSnapshot,
        SKImage? toSnapshot,
        MacRect fromScreenRect,
        MacRect toScreenRect,
        MacWindowMaximizeEffect effect,
        int durationMs,
        bool isMaximizing,
        float normalCornerRadius = 12f,
        Action? onFirstFrameShown = null,
        Action? onCompleted = null,
        int displayHz = 60)
    {
        if (!PlatformInfo.IsLinux ||
            display == IntPtr.Zero ||
            rootWindow == IntPtr.Zero ||
            fromSnapshot == null ||
            effect == MacWindowMaximizeEffect.None)
        {
            onFirstFrameShown?.Invoke();
            onCompleted?.Invoke();
            return;
        }

        RunMaximizeOverlayAnimation(
            display,
            screen,
            rootWindow,
            fromSnapshot,
            toSnapshot,
            fromScreenRect,
            toScreenRect,
            effect,
            durationMs,
            isMaximizing,
            normalCornerRadius,
            playRoundTripPreview: false,
            pauseBetweenPhasesMs: 0,
            displayHz,
            onFirstFrameShown,
            onCompleted);
    }

    /// <summary>
    /// Plays a seamless round-trip maximize/expand + brief pause + restore-back live desktop preview
    /// across all <see cref="MacWindowMaximizeEffect"/> styles on a 32-bit ARGB X11 <c>override_redirect</c>
    /// overlay window. Gracefully invokes callbacks and returns as a no-op when not running on Linux or when
    /// a 32-bit ARGB TrueColor visual or X11 compositor is unavailable.
    /// </summary>
    public static void PlayMaximizePreview(
        IntPtr display,
        int screen,
        IntPtr rootWindow,
        SKImage fromSnapshot,
        SKImage? toSnapshot,
        MacRect fromScreenRect,
        MacRect toScreenRect,
        MacWindowMaximizeEffect effect,
        int durationMs,
        bool isMaximizing = true,
        float normalCornerRadius = 12f,
        Action? onFirstFrameShown = null,
        Action? onCompleted = null,
        int pauseMs = 140,
        int displayHz = 60)
    {
        if (!PlatformInfo.IsLinux ||
            display == IntPtr.Zero ||
            rootWindow == IntPtr.Zero ||
            fromSnapshot == null ||
            effect == MacWindowMaximizeEffect.None)
        {
            onCompleted?.Invoke();
            return;
        }

        RunMaximizeOverlayAnimation(
            display,
            screen,
            rootWindow,
            fromSnapshot,
            toSnapshot,
            fromScreenRect,
            toScreenRect,
            effect,
            durationMs,
            isMaximizing,
            normalCornerRadius,
            playRoundTripPreview: true,
            pauseBetweenPhasesMs: MathHelper.Clamp(pauseMs, 0, 1000),
            displayHz,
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
        int displayHz,
        Action? onFirstFrameShown,
        Action? onCompleted)
    {
        bool isPreview = playMinimizePhase && playRestorePhase;
        bool firstFrameNotified = false;
        bool completedNotified = false;

        // Require an active EWMH compositor (_NET_WM_CM_S{screen}) and a true 32-bit ARGB TrueColor visual;
        // degrade cleanly to a no-op on non-composited WMs (e.g. i3/Openbox) so we never flash a black box.
        if (!X11Native.IsCompositorRunning(display, screen) ||
            X11Native.XMatchVisualInfo(display, screen, 32, X11Native.TrueColor, out X11Native.XVisualInfo visualInfo) == 0 ||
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
            ResolveMinimizeOverlayPadding(effect, windowScreenRect));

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
        int safeDisplayHz = MathHelper.Clamp(displayHz > 0 ? displayHz : 60, 24, 1000);
        double frameIntervalMs = 1000.0 / safeDisplayHz;

        IntPtr colormap = IntPtr.Zero;
        IntPtr overlayWindow = IntPtr.Zero;
        IntPtr bgPixmap = IntPtr.Zero;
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

            // Make the transient overlay window completely click-through (empty ShapeInput region).
            X11Native.TrySetClickThroughInputShape(display, overlayWindow);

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

            // Render frame 0 into a 32-bit background Pixmap BEFORE XMapRaised so the very first composited
            // frame already contains frame 0 with zero uninitialized 1-frame flash.
            float initialProgress = playMinimizePhase ? 0f : 1f;
            MacGenieEffectRenderer.RenderFrameToBitmap(
                frameBitmap,
                snapshot,
                geometry,
                effect,
                initialProgress,
                safeCols,
                safeRows,
                drawShadow: true);
            CopyBitmapToBuffer(frameBitmap, nativePixelBuffer, overlayW, overlayH);

            bgPixmap = X11Native.XCreatePixmap(display, overlayWindow, (uint)overlayW, (uint)overlayH, 32);
            if (bgPixmap != IntPtr.Zero)
            {
                X11Native.XPutImage(display, bgPixmap, gc, xImage, 0, 0, 0, 0, (uint)overlayW, (uint)overlayH);
                X11Native.XSetWindowBackgroundPixmap(display, overlayWindow, bgPixmap);
            }

            XMapRaised(display, overlayWindow);
            X11Native.XPutImage(display, overlayWindow, gc, xImage, 0, 0, 0, 0, (uint)overlayW, (uint)overlayH);
            X11Native.XFlush(display);

            if (bgPixmap != IntPtr.Zero)
            {
                X11Native.XSetWindowBackgroundPixmap(display, overlayWindow, IntPtr.Zero);
                X11Native.XFreePixmap(display, bgPixmap);
                bgPixmap = IntPtr.Zero;
            }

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

            if (bgPixmap != IntPtr.Zero)
                X11Native.XFreePixmap(display, bgPixmap);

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
                Thread.Sleep(MathHelper.Clamp((int)Math.Floor(remainingMs - 0.5), 1, 33));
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

    private static void RunMaximizeOverlayAnimation(
        IntPtr display,
        int screen,
        IntPtr rootWindow,
        SKImage fromSnapshot,
        SKImage? toSnapshot,
        MacRect fromScreenRect,
        MacRect toScreenRect,
        MacWindowMaximizeEffect effect,
        int durationMs,
        bool isMaximizing,
        float normalCornerRadius,
        bool playRoundTripPreview,
        int pauseBetweenPhasesMs,
        int displayHz,
        Action? onFirstFrameShown,
        Action? onCompleted)
    {
        bool firstFrameNotified = false;
        bool completedNotified = false;

        if (!IsFiniteRect(fromScreenRect) || !IsFiniteRect(toScreenRect))
        {
            if (!playRoundTripPreview)
                onFirstFrameShown?.Invoke();
            onCompleted?.Invoke();
            return;
        }

        // Require an active EWMH compositor (_NET_WM_CM_S{screen}) and a true 32-bit ARGB TrueColor visual;
        // degrade cleanly to a no-op on non-composited WMs so we never flash a black box.
        if (!X11Native.IsCompositorRunning(display, screen) ||
            X11Native.XMatchVisualInfo(display, screen, 32, X11Native.TrueColor, out X11Native.XVisualInfo visualInfo) == 0 ||
            visualInfo.visual == IntPtr.Zero)
        {
            if (!playRoundTripPreview)
                onFirstFrameShown?.Invoke();
            onCompleted?.Invoke();
            return;
        }

        MacWindowMaximizeGeometry geometry = ComputeAlignedMaximizeOverlayGeometry(
            fromScreenRect,
            toScreenRect,
            DefaultMaximizeOverlayPaddingPx);

        int overlayX = (int)Math.Round(geometry.OverlayBounds.X);
        int overlayY = (int)Math.Round(geometry.OverlayBounds.Y);
        int overlayW = (int)Math.Round(geometry.OverlayBounds.Width);
        int overlayH = (int)Math.Round(geometry.OverlayBounds.Height);

        if (overlayW <= 0 || overlayH <= 0 || overlayW > MaxOverlayDimension || overlayH > MaxOverlayDimension)
        {
            if (!playRoundTripPreview)
                onFirstFrameShown?.Invoke();
            onCompleted?.Invoke();
            return;
        }

        int clampedDurationMs = MathHelper.Clamp(
            durationMs <= 0 ? DefaultMaximizeDurationMs : durationMs,
            MinDurationMs,
            MaxDurationMs);
        float safeCornerRadius = IsFinite(normalCornerRadius) ? Math.Max(0f, normalCornerRadius) : 12f;
        int safeDisplayHz = MathHelper.Clamp(displayHz > 0 ? displayHz : 60, 24, 1000);
        double frameIntervalMs = 1000.0 / safeDisplayHz;

        IntPtr colormap = IntPtr.Zero;
        IntPtr overlayWindow = IntPtr.Zero;
        IntPtr bgPixmap = IntPtr.Zero;
        IntPtr gc = IntPtr.Zero;
        IntPtr nativePixelBuffer = IntPtr.Zero;
        IntPtr xImage = IntPtr.Zero;
        SKSurface? directSurface = null;
        SKImage? fromBlurred = null;
        SKImage? toBlurred = null;

        try
        {
            if (effect == MacWindowMaximizeEffect.GlassBlur)
            {
                fromBlurred = MacWindowMaximizeRenderer.CreatePreBlurredSnapshot(fromSnapshot);
                if (toSnapshot != null)
                    toBlurred = MacWindowMaximizeRenderer.CreatePreBlurredSnapshot(toSnapshot);
            }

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

            // Make the transient overlay window completely click-through (empty ShapeInput region).
            X11Native.TrySetClickThroughInputShape(display, overlayWindow);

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

            // Zero-copy direct-to-XImage buffer surface (eliminates full-screen SKBitmap + Buffer.MemoryCopy per frame).
            var surfaceInfo = new SKImageInfo(overlayW, overlayH, SKColorType.Bgra8888, SKAlphaType.Premul);
            directSurface = SKSurface.Create(surfaceInfo, nativePixelBuffer, rowBytes);
            if (directSurface == null)
                return;

            // Render frame 0 into nativePixelBuffer and upload onto a 32-bit background Pixmap BEFORE
            // XMapRaised so the overlay maps with frame 0 already painted (zero 1-frame flash).
            directSurface.Canvas.Clear(SKColors.Transparent);
            SKRect? prevDirtyRect = MacWindowMaximizeRenderer.RenderFrameToCanvas(
                directSurface.Canvas,
                fromSnapshot,
                toSnapshot,
                geometry,
                effect,
                progress: 0f,
                isMaximizing,
                safeCornerRadius,
                drawShadow: true,
                fromBlurredSnapshot: fromBlurred,
                toBlurredSnapshot: toBlurred);
            directSurface.Flush();

            bgPixmap = X11Native.XCreatePixmap(display, overlayWindow, (uint)overlayW, (uint)overlayH, 32);
            if (bgPixmap != IntPtr.Zero)
            {
                X11Native.XPutImage(display, bgPixmap, gc, xImage, 0, 0, 0, 0, (uint)overlayW, (uint)overlayH);
                X11Native.XSetWindowBackgroundPixmap(display, overlayWindow, bgPixmap);
            }

            XMapRaised(display, overlayWindow);
            X11Native.XPutImage(display, overlayWindow, gc, xImage, 0, 0, 0, 0, (uint)overlayW, (uint)overlayH);
            X11Native.XFlush(display);

            if (bgPixmap != IntPtr.Zero)
            {
                X11Native.XSetWindowBackgroundPixmap(display, overlayWindow, IntPtr.Zero);
                X11Native.XFreePixmap(display, bgPixmap);
                bgPixmap = IntPtr.Zero;
            }

            firstFrameNotified = true;
            onFirstFrameShown?.Invoke();

            prevDirtyRect = RunMaximizeProgressSweep(
                display,
                overlayWindow,
                gc,
                xImage,
                directSurface,
                prevDirtyRect,
                fromSnapshot,
                toSnapshot,
                fromBlurred,
                toBlurred,
                geometry,
                effect,
                isMaximizing,
                safeCornerRadius,
                clampedDurationMs,
                frameIntervalMs,
                overlayW,
                overlayH);

            if (playRoundTripPreview)
            {
                if (pauseBetweenPhasesMs > 0)
                    Thread.Sleep(pauseBetweenPhasesMs);

                var reversedGeometry = new MacWindowMaximizeGeometry(
                    geometry.OverlayBounds,
                    geometry.ToRectLocal,
                    geometry.FromRectLocal);

                SKImage returnFrom = toSnapshot ?? fromSnapshot;
                SKImage? returnTo = toSnapshot != null ? fromSnapshot : null;
                SKImage? returnFromBlurred = toBlurred ?? fromBlurred;
                SKImage? returnToBlurred = toBlurred != null ? fromBlurred : null;

                RunMaximizeProgressSweep(
                    display,
                    overlayWindow,
                    gc,
                    xImage,
                    directSurface,
                    prevDirtyRect,
                    returnFrom,
                    returnTo,
                    returnFromBlurred,
                    returnToBlurred,
                    reversedGeometry,
                    effect,
                    !isMaximizing,
                    safeCornerRadius,
                    clampedDurationMs,
                    frameIntervalMs,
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
            toBlurred?.Dispose();
            fromBlurred?.Dispose();
            directSurface?.Dispose();

            if (xImage != IntPtr.Zero)
            {
                // Free only the XImage header struct; nativePixelBuffer is freed below.
                X11Native.XFree(xImage);
            }

            if (nativePixelBuffer != IntPtr.Zero)
                Marshal.FreeHGlobal(nativePixelBuffer);

            if (bgPixmap != IntPtr.Zero)
                X11Native.XFreePixmap(display, bgPixmap);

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

            if (!firstFrameNotified && !playRoundTripPreview)
                onFirstFrameShown?.Invoke();

            if (!completedNotified)
                onCompleted?.Invoke();
        }
    }

    private static SKRect? RunMaximizeProgressSweep(
        IntPtr display,
        IntPtr overlayWindow,
        IntPtr gc,
        IntPtr xImage,
        SKSurface directSurface,
        SKRect? prevDirtyRect,
        SKImage fromSnapshot,
        SKImage? toSnapshot,
        SKImage? fromBlurred,
        SKImage? toBlurred,
        MacWindowMaximizeGeometry geometry,
        MacWindowMaximizeEffect effect,
        bool isMaximizing,
        float normalCornerRadius,
        int durationMs,
        double frameIntervalMs,
        int overlayW,
        int overlayH)
    {
        var sw = Stopwatch.StartNew();
        double nextFrameMs = frameIntervalMs;
        SKRect? dirty = prevDirtyRect;

        while (true)
        {
            double elapsedMs = sw.Elapsed.TotalMilliseconds;
            float progress = (float)MathHelper.Clamp(elapsedMs / durationMs, 0.0, 1.0);

            dirty = RenderAndPresentMaximizeX11FrameDirect(
                display,
                overlayWindow,
                gc,
                xImage,
                directSurface,
                dirty,
                fromSnapshot,
                toSnapshot,
                fromBlurred,
                toBlurred,
                geometry,
                effect,
                progress,
                isMaximizing,
                normalCornerRadius,
                overlayW,
                overlayH);

            if (progress >= 1f)
                break;

            double remainingMs = nextFrameMs - sw.Elapsed.TotalMilliseconds;
            if (remainingMs > 1.5)
                Thread.Sleep(MathHelper.Clamp((int)Math.Floor(remainingMs - 0.5), 1, 33));
            else if (remainingMs > 0.25)
                Thread.Yield();

            nextFrameMs += frameIntervalMs;
            double nowMs = sw.Elapsed.TotalMilliseconds;
            if (nextFrameMs <= nowMs)
                nextFrameMs = nowMs + frameIntervalMs;
        }

        return dirty;
    }

    private static SKRect RenderAndPresentMaximizeX11FrameDirect(
        IntPtr display,
        IntPtr overlayWindow,
        IntPtr gc,
        IntPtr xImage,
        SKSurface directSurface,
        SKRect? prevDirtyRect,
        SKImage fromSnapshot,
        SKImage? toSnapshot,
        SKImage? fromBlurred,
        SKImage? toBlurred,
        MacWindowMaximizeGeometry geometry,
        MacWindowMaximizeEffect effect,
        float progress,
        bool isMaximizing,
        float normalCornerRadius,
        int overlayW,
        int overlayH)
    {
        SKCanvas canvas = directSurface.Canvas;
        if (prevDirtyRect.HasValue)
        {
            SKRect clearRect = prevDirtyRect.Value;
            clearRect.Inflate(2f, 2f);
            canvas.Save();
            canvas.ClipRect(clearRect, SKClipOperation.Intersect, antialias: false);
            canvas.Clear(SKColors.Transparent);
            canvas.Restore();
        }
        else
        {
            canvas.Clear(SKColors.Transparent);
        }

        SKRect nextDirty = MacWindowMaximizeRenderer.RenderFrameToCanvas(
            canvas,
            fromSnapshot,
            toSnapshot,
            geometry,
            effect,
            progress,
            isMaximizing,
            normalCornerRadius,
            drawShadow: true,
            fromBlurredSnapshot: fromBlurred,
            toBlurredSnapshot: toBlurred);

        directSurface.Flush();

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
        return nextDirty;
    }

    private static MacWindowMaximizeGeometry ComputeAlignedMaximizeOverlayGeometry(
        MacRect fromScreenRect,
        MacRect toScreenRect,
        float padding)
    {
        MacWindowMaximizeGeometry raw = MacWindowMaximizeCalculator.ComputeOverlayGeometry(
            fromScreenRect,
            toScreenRect,
            padding);

        float alignedX = (float)Math.Floor(raw.OverlayBounds.X);
        float alignedY = (float)Math.Floor(raw.OverlayBounds.Y);
        float alignedRight = (float)Math.Ceiling(raw.OverlayBounds.Right);
        float alignedBottom = (float)Math.Ceiling(raw.OverlayBounds.Bottom);
        float alignedW = Math.Max(1f, alignedRight - alignedX);
        float alignedH = Math.Max(1f, alignedBottom - alignedY);

        float fLeft = Math.Min(fromScreenRect.Left, fromScreenRect.Right);
        float fTop = Math.Min(fromScreenRect.Top, fromScreenRect.Bottom);
        float fW = Math.Max(1f, Math.Abs(fromScreenRect.Right - fromScreenRect.Left));
        float fH = Math.Max(1f, Math.Abs(fromScreenRect.Bottom - fromScreenRect.Top));

        float tLeft = Math.Min(toScreenRect.Left, toScreenRect.Right);
        float tTop = Math.Min(toScreenRect.Top, toScreenRect.Bottom);
        float tW = Math.Max(1f, Math.Abs(toScreenRect.Right - toScreenRect.Left));
        float tH = Math.Max(1f, Math.Abs(toScreenRect.Bottom - toScreenRect.Top));

        return new MacWindowMaximizeGeometry(
            new MacRect(alignedX, alignedY, alignedW, alignedH),
            new MacRect(fLeft - alignedX, fTop - alignedY, fW, fH),
            new MacRect(tLeft - alignedX, tTop - alignedY, tW, tH));
    }

    private static float ResolveMinimizeOverlayPadding(MacWindowMinimizeEffect effect, MacRect windowScreenRect)
    {
        switch (effect)
        {
            case MacWindowMinimizeEffect.Suck:
            {
                float span = IsFinite(windowScreenRect.Width) && IsFinite(windowScreenRect.Height)
                    ? Math.Max(Math.Abs(windowScreenRect.Width), Math.Abs(windowScreenRect.Height))
                    : 0f;
                return Math.Max(DefaultOverlayPaddingPx, Math.Min(120f, span * 0.14f));
            }

            case MacWindowMinimizeEffect.FlipCollapse:
            {
                float height = IsFinite(windowScreenRect.Height) ? Math.Abs(windowScreenRect.Height) : 0f;
                return Math.Max(DefaultOverlayPaddingPx, Math.Min(96f, height * 0.12f));
            }

            case MacWindowMinimizeEffect.FadeSlide:
                return Math.Max(DefaultOverlayPaddingPx, 64f);

            default:
                return DefaultOverlayPaddingPx;
        }
    }

    private static bool IsFiniteRect(MacRect rect) =>
        IsFinite(rect.X) &&
        IsFinite(rect.Y) &&
        IsFinite(rect.Width) &&
        IsFinite(rect.Height);

    private static bool IsFinite(float value) => !float.IsNaN(value) && !float.IsInfinity(value);
}
