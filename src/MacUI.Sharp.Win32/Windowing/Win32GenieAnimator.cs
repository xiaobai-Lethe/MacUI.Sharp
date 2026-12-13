using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;
using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Compatibility;
using MacUI.Sharp.Platform;
using MacUI.Sharp.Primitives;
using MacUI.Sharp.Skia;
using SkiaSharp;

namespace MacUI.Sharp.Win32;

/// <summary>
/// Pure geometry and taskbar-placement helpers for Win32 Genie/Scale window minimize and restore animations.
/// Safe to invoke on any operating system and inside headless unit tests.
/// </summary>
public static class Win32GenieMathHelper
{
    public const float DefaultDockSlotLengthDip = 56f;
    public const float DefaultDockSlotThicknessDip = 36f;
    public const float DefaultTaskbarThicknessDip = 48f;
    public const float DefaultEdgeMarginDip = 8f;
    public const float DefaultOverlayPaddingPx = 24f;

    /// <summary>
    /// Maps a Win32 <c>APPBARDATA.uEdge</c> constant (<c>ABE_*</c>) to a <see cref="MacDockEdge"/>.
    /// </summary>
    public static MacDockEdge MapAppBarEdge(uint appBarEdge) => appBarEdge switch
    {
        Win32Native.ABE_LEFT => MacDockEdge.Left,
        Win32Native.ABE_TOP => MacDockEdge.Top,
        Win32Native.ABE_RIGHT => MacDockEdge.Right,
        _ => MacDockEdge.Bottom
    };

    /// <summary>
    /// Computes a realistic 56x36 DIP-scaled target dock slot aligned along <paramref name="taskbarRect"/>
    /// near the window's center and clamped cleanly inside the taskbar bounds.
    /// </summary>
    public static MacRect ComputeTaskbarTargetRect(
        MacRect windowScreenRect,
        MacRect taskbarRect,
        MacDockEdge edge,
        float dpiScale)
    {
        float scale = IsFinite(dpiScale) && dpiScale > 0f ? dpiScale : 1f;

        float tbLeft = IsFinite(taskbarRect.Left) ? Math.Min(taskbarRect.Left, taskbarRect.Right) : 0f;
        float tbRight = IsFinite(taskbarRect.Right) ? Math.Max(taskbarRect.Left, taskbarRect.Right) : tbLeft;
        float tbTop = IsFinite(taskbarRect.Top) ? Math.Min(taskbarRect.Top, taskbarRect.Bottom) : 0f;
        float tbBottom = IsFinite(taskbarRect.Bottom) ? Math.Max(taskbarRect.Top, taskbarRect.Bottom) : tbTop;
        float tbW = Math.Max(0f, tbRight - tbLeft);
        float tbH = Math.Max(0f, tbBottom - tbTop);

        bool hasValidWindowX = IsFinite(windowScreenRect.X) &&
                               IsFinite(windowScreenRect.Width) &&
                               windowScreenRect.Width > 0f;
        bool hasValidWindowY = IsFinite(windowScreenRect.Y) &&
                               IsFinite(windowScreenRect.Height) &&
                               windowScreenRect.Height > 0f;

        if (edge == MacDockEdge.Left || edge == MacDockEdge.Right)
        {
            float desiredW = DefaultDockSlotThicknessDip * scale;
            float desiredH = DefaultDockSlotLengthDip * scale;

            float slotW = tbW >= 8f ? Math.Min(desiredW, tbW) : desiredW;
            float slotH = tbH >= 8f ? Math.Min(desiredH, tbH) : desiredH;

            float margin = Math.Min(DefaultEdgeMarginDip * scale, Math.Max(0f, (tbH - slotH) * 0.5f));
            float preferredY = hasValidWindowY
                ? windowScreenRect.CenterY - slotH * 0.5f
                : tbTop + (tbH - slotH) * 0.5f;

            float minY = tbTop + margin;
            float maxY = tbBottom - margin - slotH;
            float targetY = maxY >= minY
                ? MathHelper.Clamp(preferredY, minY, maxY)
                : tbTop + (tbH - slotH) * 0.5f;

            float targetX;
            if (tbW >= slotW)
            {
                targetX = tbLeft + (tbW - slotW) * 0.5f;
            }
            else if (edge == MacDockEdge.Right)
            {
                targetX = tbRight - slotW;
            }
            else
            {
                targetX = tbLeft;
            }

            return new MacRect(targetX, targetY, slotW, slotH);
        }
        else
        {
            float desiredW = DefaultDockSlotLengthDip * scale;
            float desiredH = DefaultDockSlotThicknessDip * scale;

            float slotW = tbW >= 8f ? Math.Min(desiredW, tbW) : desiredW;
            float slotH = tbH >= 8f ? Math.Min(desiredH, tbH) : desiredH;

            float margin = Math.Min(DefaultEdgeMarginDip * scale, Math.Max(0f, (tbW - slotW) * 0.5f));
            float preferredX = hasValidWindowX
                ? windowScreenRect.CenterX - slotW * 0.5f
                : tbLeft + (tbW - slotW) * 0.5f;

            float minX = tbLeft + margin;
            float maxX = tbRight - margin - slotW;
            float targetX = maxX >= minX
                ? MathHelper.Clamp(preferredX, minX, maxX)
                : tbLeft + (tbW - slotW) * 0.5f;

            float targetY;
            if (tbH >= slotH)
            {
                targetY = tbTop + (tbH - slotH) * 0.5f;
            }
            else if (edge == MacDockEdge.Bottom)
            {
                targetY = tbBottom - slotH;
            }
            else
            {
                targetY = tbTop;
            }

            return new MacRect(targetX, targetY, slotW, slotH);
        }
    }

    /// <summary>
    /// Synthesizes a fallback 48-DIP taskbar strip along <paramref name="edge"/> of <paramref name="screenBounds"/>
    /// when native taskbar metrics are unavailable.
    /// </summary>
    public static MacRect ComputeFallbackTaskbarRect(MacRect screenBounds, MacDockEdge edge, float dpiScale)
    {
        float scale = IsFinite(dpiScale) && dpiScale > 0f ? dpiScale : 1f;
        float left = IsFinite(screenBounds.Left) ? screenBounds.Left : 0f;
        float top = IsFinite(screenBounds.Top) ? screenBounds.Top : 0f;
        float width = IsFinite(screenBounds.Width) && screenBounds.Width > 0f ? screenBounds.Width : 1920f;
        float height = IsFinite(screenBounds.Height) && screenBounds.Height > 0f ? screenBounds.Height : 1080f;
        float thickness = DefaultTaskbarThicknessDip * scale;

        return edge switch
        {
            MacDockEdge.Top => new MacRect(left, top, width, Math.Min(thickness, height)),
            MacDockEdge.Left => new MacRect(left, top, Math.Min(thickness, width), height),
            MacDockEdge.Right => new MacRect(left + Math.Max(0f, width - thickness), top, Math.Min(thickness, width), height),
            _ => new MacRect(left, top + Math.Max(0f, height - thickness), width, Math.Min(thickness, height))
        };
    }

    /// <summary>
    /// Attempts to infer a taskbar strip on a specific monitor by comparing <paramref name="monitorRect"/>
    /// and its <paramref name="workRect"/> along <paramref name="edge"/>.
    /// </summary>
    public static bool TryInferMonitorTaskbarStrip(
        MacRect monitorRect,
        MacRect workRect,
        MacDockEdge edge,
        out MacRect taskbarStrip)
    {
        const float minInsetPx = 8f;
        taskbarStrip = MacRect.Empty;

        if (monitorRect.Width <= 0f || monitorRect.Height <= 0f || workRect.Width <= 0f || workRect.Height <= 0f)
            return false;

        switch (edge)
        {
            case MacDockEdge.Top:
            {
                float inset = workRect.Top - monitorRect.Top;
                if (inset >= minInsetPx)
                {
                    taskbarStrip = new MacRect(monitorRect.Left, monitorRect.Top, monitorRect.Width, inset);
                    return true;
                }
                break;
            }

            case MacDockEdge.Left:
            {
                float inset = workRect.Left - monitorRect.Left;
                if (inset >= minInsetPx)
                {
                    taskbarStrip = new MacRect(monitorRect.Left, monitorRect.Top, inset, monitorRect.Height);
                    return true;
                }
                break;
            }

            case MacDockEdge.Right:
            {
                float inset = monitorRect.Right - workRect.Right;
                if (inset >= minInsetPx)
                {
                    taskbarStrip = new MacRect(workRect.Right, monitorRect.Top, inset, monitorRect.Height);
                    return true;
                }
                break;
            }

            case MacDockEdge.Bottom:
            default:
            {
                float inset = monitorRect.Bottom - workRect.Bottom;
                if (inset >= minInsetPx)
                {
                    taskbarStrip = new MacRect(monitorRect.Left, workRect.Bottom, monitorRect.Width, inset);
                    return true;
                }
                break;
            }
        }

        return false;
    }

    /// <summary>
    /// Computes pixel-aligned overlay geometry whose <see cref="MacGenieGeometry.OverlayBounds"/> has
    /// integer pixel origin and dimensions while keeping <see cref="MacGenieGeometry.SourceRectLocal"/>
    /// and <see cref="MacGenieGeometry.TargetRectLocal"/> aligned 1:1 with screen pixels.
    /// </summary>
    public static MacGenieGeometry ComputeAlignedOverlayGeometry(
        MacRect windowScreenRect,
        MacRect dockTargetScreenRect,
        MacDockEdge edge,
        float padding = DefaultOverlayPaddingPx)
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

/// <summary>
/// High-precision per-pixel transparent Win32 layered-window animator (<c>WS_EX_LAYERED</c> +
/// <c>UpdateLayeredWindow</c>) that plays authentic macOS Genie Effect and Scale Effect window
/// minimize, restore, and live desktop preview transitions with zero flicker or handle leaks.
/// </summary>
public static class Win32GenieAnimator
{
    private const int MaxOverlayDimension = 16384;
    private const int DefaultDurationMs = 360;
    private const int MinDurationMs = 60;
    private const int MaxDurationMs = 3000;

    /// <summary>
    /// Plays a minimize transition (<c>progress: 0 -&gt; 1</c>) pulling <paramref name="snapshot"/>
    /// from <paramref name="windowScreenRect"/> into <paramref name="dockTargetRect"/>.
    /// Invokes <paramref name="onFirstFrameShown"/> immediately after the initial <c>p = 0</c> layered
    /// frame is visible so the caller can hide/minimize the real window with zero flicker.
    /// </summary>
    public static void PlayMinimize(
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
        if (snapshot == null ||
            effect == MacWindowMinimizeEffect.None ||
            !PlatformInfo.IsWindows)
        {
            onFirstFrameShown?.Invoke();
            return;
        }

        RunLayeredAnimation(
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
    /// Plays a restore transition (<c>progress: 1 -&gt; 0</c>) unfolding <paramref name="snapshot"/>
    /// up out of <paramref name="dockTargetRect"/> back into <paramref name="windowScreenRect"/>.
    /// Invokes <paramref name="onCompleted"/> right after the final <c>p = 0</c> frame while the overlay
    /// is still on screen so the caller can restore and paint the real window with zero flicker.
    /// </summary>
    public static void PlayRestore(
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
        if (snapshot == null ||
            effect == MacWindowMinimizeEffect.None ||
            !PlatformInfo.IsWindows)
        {
            onCompleted?.Invoke();
            return;
        }

        RunLayeredAnimation(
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
    /// Plays a seamless full round-trip preview on the live desktop: minimizes down (<c>0 -&gt; 1</c>),
    /// pauses briefly (~120 ms), then restores back up (<c>1 -&gt; 0</c>) using a single layered overlay.
    /// </summary>
    public static void PlayPreview(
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
        if (snapshot == null ||
            effect == MacWindowMinimizeEffect.None ||
            !PlatformInfo.IsWindows)
        {
            return;
        }

        RunLayeredAnimation(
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

    private static void RunLayeredAnimation(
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
        MacGenieGeometry geometry = Win32GenieMathHelper.ComputeAlignedOverlayGeometry(
            windowScreenRect,
            dockTargetRect,
            edge,
            Win32GenieMathHelper.DefaultOverlayPaddingPx);

        int overlayX = (int)Math.Round(geometry.OverlayBounds.X);
        int overlayY = (int)Math.Round(geometry.OverlayBounds.Y);
        int overlayW = (int)Math.Round(geometry.OverlayBounds.Width);
        int overlayH = (int)Math.Round(geometry.OverlayBounds.Height);

        if (overlayW <= 0 || overlayH <= 0 || overlayW > MaxOverlayDimension || overlayH > MaxOverlayDimension)
        {
            if (!(playMinimizePhase && playRestorePhase))
            {
                onFirstFrameShown?.Invoke();
                onCompleted?.Invoke();
            }
            return;
        }

        int clampedDurationMs = MathHelper.Clamp(durationMs <= 0 ? DefaultDurationMs : durationMs, MinDurationMs, MaxDurationMs);
        int safeCols = MathHelper.Clamp(meshCols, 4, 128);
        int safeRows = MathHelper.Clamp(meshRows, 4, 128);

        int refreshHz = Win32Native.QueryPrimaryMonitorRefreshRate();
        int targetFps = MathHelper.Clamp(refreshHz, 60, 120);
        double frameIntervalMs = 1000.0 / targetFps;

        IntPtr hInstance = Win32Native.GetModuleHandleW(null);
        string className = $"MacUISharpGenieOverlay_{Guid.NewGuid():N}";
        Win32Native.WndProcDelegate overlayWndProc = OverlayWndProc;

        bool classRegistered = false;
        IntPtr overlayHwnd = IntPtr.Zero;
        IntPtr screenDc = IntPtr.Zero;
        IntPtr memDc = IntPtr.Zero;
        IntPtr hBitmap = IntPtr.Zero;
        IntPtr oldBitmap = IntPtr.Zero;
        SKBitmap? frameBitmap = null;

        bool firstFrameNotified = false;
        bool completedNotified = false;

        try
        {
            var wc = new Win32Native.WNDCLASSEXW
            {
                cbSize = (uint)Marshal.SizeOf(typeof(Win32Native.WNDCLASSEXW)),
                style = 0,
                lpfnWndProc = Marshal.GetFunctionPointerForDelegate(overlayWndProc),
                hInstance = hInstance,
                hCursor = IntPtr.Zero,
                hbrBackground = IntPtr.Zero,
                lpszClassName = className
            };

            if (Win32Native.RegisterClassExW(ref wc) == 0)
            {
                return;
            }

            classRegistered = true;

            const uint exStyle =
                Win32Native.WS_EX_LAYERED |
                Win32Native.WS_EX_TRANSPARENT |
                Win32Native.WS_EX_TOOLWINDOW |
                Win32Native.WS_EX_TOPMOST |
                Win32Native.WS_EX_NOACTIVATE;

            overlayHwnd = Win32Native.CreateWindowExW(
                exStyle,
                className,
                string.Empty,
                Win32Native.WS_POPUP,
                overlayX,
                overlayY,
                overlayW,
                overlayH,
                IntPtr.Zero,
                IntPtr.Zero,
                hInstance,
                IntPtr.Zero);

            if (overlayHwnd == IntPtr.Zero)
            {
                return;
            }

            screenDc = Win32Native.GetDC(IntPtr.Zero);
            if (screenDc == IntPtr.Zero)
            {
                return;
            }

            memDc = Win32Native.CreateCompatibleDC(screenDc);
            if (memDc == IntPtr.Zero)
            {
                return;
            }

            var bmi = new Win32Native.BITMAPINFO
            {
                bmiHeader = new Win32Native.BITMAPINFOHEADER
                {
                    biSize = (uint)Marshal.SizeOf(typeof(Win32Native.BITMAPINFOHEADER)),
                    biWidth = overlayW,
                    biHeight = -overlayH, // Negative height = top-down premultiplied BGRA32 DIB
                    biPlanes = 1,
                    biBitCount = 32,
                    biCompression = Win32Native.BI_RGB,
                    biSizeImage = unchecked((uint)(overlayW * overlayH * 4))
                }
            };

            hBitmap = Win32Native.CreateDIBSection(
                screenDc,
                ref bmi,
                Win32Native.DIB_RGB_COLORS,
                out IntPtr dibBits,
                IntPtr.Zero,
                0);

            if (hBitmap == IntPtr.Zero || dibBits == IntPtr.Zero)
            {
                return;
            }

            oldBitmap = Win32Native.SelectObject(memDc, hBitmap);
            if (oldBitmap == IntPtr.Zero)
            {
                return;
            }

            frameBitmap = new SKBitmap(new SKImageInfo(overlayW, overlayH, SKColorType.Bgra8888, SKAlphaType.Premul));

            // Upload initial frame BEFORE showing the layered window to guarantee zero flash.
            float initialProgress = playMinimizePhase ? 0f : 1f;
            RenderAndPresentFrame(
                overlayHwnd,
                screenDc,
                memDc,
                dibBits,
                frameBitmap,
                snapshot,
                geometry,
                effect,
                initialProgress,
                safeCols,
                safeRows,
                overlayX,
                overlayY,
                overlayW,
                overlayH);

            Win32Native.ShowWindow(overlayHwnd, Win32Native.SW_SHOWNOACTIVATE);
            PumpOverlayMessages(overlayHwnd);

            firstFrameNotified = true;
            onFirstFrameShown?.Invoke();

            if (playMinimizePhase)
            {
                RunProgressSweep(
                    overlayHwnd,
                    screenDc,
                    memDc,
                    dibBits,
                    frameBitmap,
                    snapshot,
                    geometry,
                    effect,
                    reverse: false,
                    clampedDurationMs,
                    frameIntervalMs,
                    safeCols,
                    safeRows,
                    overlayX,
                    overlayY,
                    overlayW,
                    overlayH);
            }

            if (playMinimizePhase && playRestorePhase && pauseBetweenPhasesMs > 0)
            {
                WaitWithOverlayPump(overlayHwnd, pauseBetweenPhasesMs);
            }

            if (playRestorePhase)
            {
                RunProgressSweep(
                    overlayHwnd,
                    screenDc,
                    memDc,
                    dibBits,
                    frameBitmap,
                    snapshot,
                    geometry,
                    effect,
                    reverse: true,
                    clampedDurationMs,
                    frameIntervalMs,
                    safeCols,
                    safeRows,
                    overlayX,
                    overlayY,
                    overlayW,
                    overlayH);
            }

            // Invoke completion callback while the final p = 0 overlay frame is still covering the desktop
            // so restoring/showing the real window underneath has zero flicker.
            completedNotified = true;
            onCompleted?.Invoke();
        }
        finally
        {
            frameBitmap?.Dispose();

            if (memDc != IntPtr.Zero && oldBitmap != IntPtr.Zero)
                Win32Native.SelectObject(memDc, oldBitmap);

            if (hBitmap != IntPtr.Zero)
                Win32Native.DeleteObject(hBitmap);

            if (memDc != IntPtr.Zero)
                Win32Native.DeleteDC(memDc);

            if (screenDc != IntPtr.Zero)
                Win32Native.ReleaseDC(IntPtr.Zero, screenDc);

            if (overlayHwnd != IntPtr.Zero)
                Win32Native.DestroyWindow(overlayHwnd);

            if (classRegistered)
                Win32Native.UnregisterClassW(className, hInstance);

            GC.KeepAlive(overlayWndProc);

            bool isPreview = playMinimizePhase && playRestorePhase;
            if (!firstFrameNotified && !isPreview)
                onFirstFrameShown?.Invoke();

            if (!completedNotified && (!isPreview || firstFrameNotified))
                onCompleted?.Invoke();
        }
    }

    private static void RunProgressSweep(
        IntPtr overlayHwnd,
        IntPtr screenDc,
        IntPtr memDc,
        IntPtr dibBits,
        SKBitmap frameBitmap,
        SKImage snapshot,
        MacGenieGeometry geometry,
        MacWindowMinimizeEffect effect,
        bool reverse,
        int durationMs,
        double frameIntervalMs,
        int meshCols,
        int meshRows,
        int overlayX,
        int overlayY,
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

            RenderAndPresentFrame(
                overlayHwnd,
                screenDc,
                memDc,
                dibBits,
                frameBitmap,
                snapshot,
                geometry,
                effect,
                progress,
                meshCols,
                meshRows,
                overlayX,
                overlayY,
                overlayW,
                overlayH);

            PumpOverlayMessages(overlayHwnd);

            if (t >= 1f)
            {
                break;
            }

            while (true)
            {
                double remainingMs = nextFrameMs - sw.Elapsed.TotalMilliseconds;
                if (remainingMs <= 0.25)
                    break;

                if (remainingMs > 2.0)
                    Thread.Sleep(1);
                else
                    Thread.Yield();

                PumpOverlayMessages(overlayHwnd);
            }

            nextFrameMs += frameIntervalMs;
            double nowMs = sw.Elapsed.TotalMilliseconds;
            if (nextFrameMs <= nowMs)
                nextFrameMs = nowMs + frameIntervalMs;
        }
    }

    private static void RenderAndPresentFrame(
        IntPtr overlayHwnd,
        IntPtr screenDc,
        IntPtr memDc,
        IntPtr dibBits,
        SKBitmap frameBitmap,
        SKImage snapshot,
        MacGenieGeometry geometry,
        MacWindowMinimizeEffect effect,
        float progress,
        int meshCols,
        int meshRows,
        int overlayX,
        int overlayY,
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

        CopyBitmapToDib(frameBitmap, dibBits, overlayW, overlayH);

        var dstPoint = new Win32Native.POINT { X = overlayX, Y = overlayY };
        var dstSize = new Win32Native.SIZE { cx = overlayW, cy = overlayH };
        var srcPoint = new Win32Native.POINT { X = 0, Y = 0 };
        var blend = new Win32Native.BLENDFUNCTION
        {
            BlendOp = Win32Native.AC_SRC_OVER,
            BlendFlags = 0,
            SourceConstantAlpha = 255,
            AlphaFormat = Win32Native.AC_SRC_ALPHA
        };

        Win32Native.UpdateLayeredWindow(
            overlayHwnd,
            screenDc,
            ref dstPoint,
            ref dstSize,
            memDc,
            ref srcPoint,
            0,
            ref blend,
            Win32Native.ULW_ALPHA);
    }

    private static unsafe void CopyBitmapToDib(SKBitmap bitmap, IntPtr dibBits, int width, int height)
    {
        IntPtr srcPixels = bitmap.GetPixels();
        if (srcPixels == IntPtr.Zero || dibBits == IntPtr.Zero || width <= 0 || height <= 0)
            return;

        int dstRowBytes = checked(width * 4);
        int srcRowBytes = bitmap.RowBytes;

        if (srcRowBytes == dstRowBytes)
        {
            long totalBytes = (long)dstRowBytes * height;
            Buffer.MemoryCopy(srcPixels.ToPointer(), dibBits.ToPointer(), totalBytes, totalBytes);
            return;
        }

        byte* srcPtr = (byte*)srcPixels.ToPointer();
        byte* dstPtr = (byte*)dibBits.ToPointer();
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

    private static void WaitWithOverlayPump(IntPtr overlayHwnd, int pauseMs)
    {
        var sw = Stopwatch.StartNew();
        while (sw.Elapsed.TotalMilliseconds < pauseMs)
        {
            PumpOverlayMessages(overlayHwnd);
            double remaining = pauseMs - sw.Elapsed.TotalMilliseconds;
            if (remaining > 2.0)
                Thread.Sleep(Math.Min(8, (int)Math.Floor(remaining)));
            else
                Thread.Yield();
        }
    }

    private static void PumpOverlayMessages(IntPtr overlayHwnd)
    {
        if (overlayHwnd == IntPtr.Zero)
            return;

        while (Win32Native.PeekMessageW(out Win32Native.MSG msg, overlayHwnd, 0, 0, Win32Native.PM_REMOVE))
        {
            Win32Native.TranslateMessage(ref msg);
            Win32Native.DispatchMessageW(ref msg);
        }
    }

    private static IntPtr OverlayWndProc(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam)
    {
        if (msg == Win32Native.WM_NCHITTEST)
            return new IntPtr(Win32Native.HTTRANSPARENT);

        if (msg == Win32Native.WM_ERASEBKGND)
            return new IntPtr(1);

        return Win32Native.DefWindowProcW(hWnd, msg, wParam, lParam);
    }
}
