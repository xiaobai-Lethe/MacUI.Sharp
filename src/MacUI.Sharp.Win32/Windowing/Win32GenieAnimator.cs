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

    /// <summary>
    /// Infers the <see cref="MacDockEdge"/> from a taskbar strip's position inside <paramref name="monitorRect"/>.
    /// </summary>
    public static MacDockEdge InferDockEdgeFromTaskbarRect(
        MacRect taskbarRect,
        MacRect monitorRect,
        MacDockEdge fallbackEdge = MacDockEdge.Bottom)
    {
        if (!IsFinite(taskbarRect.X) || !IsFinite(taskbarRect.Y) ||
            taskbarRect.Width <= 0f || taskbarRect.Height <= 0f ||
            !IsFinite(monitorRect.X) || !IsFinite(monitorRect.Y) ||
            monitorRect.Width <= 0f || monitorRect.Height <= 0f)
        {
            return fallbackEdge;
        }

        bool horizontal = taskbarRect.Width >= taskbarRect.Height;
        if (horizontal)
        {
            float distTop = Math.Abs(taskbarRect.Top - monitorRect.Top);
            float distBottom = Math.Abs(monitorRect.Bottom - taskbarRect.Bottom);
            return distTop < distBottom ? MacDockEdge.Top : MacDockEdge.Bottom;
        }
        else
        {
            float distLeft = Math.Abs(taskbarRect.Left - monitorRect.Left);
            float distRight = Math.Abs(monitorRect.Right - taskbarRect.Right);
            return distLeft < distRight ? MacDockEdge.Left : MacDockEdge.Right;
        }
    }

    /// <summary>
    /// Normalizes a located Windows taskbar button rectangle into a crisp dock target slot centered on
    /// the application's actual taskbar icon and clamped cleanly within <paramref name="taskbarRect"/>.
    /// </summary>
    public static MacRect NormalizeTaskbarButtonTargetRect(
        MacRect buttonRect,
        MacRect taskbarRect,
        MacDockEdge edge,
        float dpiScale)
    {
        float scale = IsFinite(dpiScale) && dpiScale > 0f ? dpiScale : 1f;
        float btnW = Math.Max(12f, Math.Abs(buttonRect.Width));
        float btnH = Math.Max(12f, Math.Abs(buttonRect.Height));
        float cx = buttonRect.CenterX;
        float cy = buttonRect.CenterY;

        float slotW;
        float slotH;
        if (edge == MacDockEdge.Left || edge == MacDockEdge.Right)
        {
            slotW = MathHelper.Clamp(btnW * 0.85f, 24f * scale, DefaultDockSlotThicknessDip * scale * 1.35f);
            slotH = MathHelper.Clamp(btnH * 0.90f, 28f * scale, DefaultDockSlotLengthDip * scale * 1.6f);
        }
        else
        {
            slotW = MathHelper.Clamp(btnW * 0.90f, 28f * scale, DefaultDockSlotLengthDip * scale * 1.6f);
            slotH = MathHelper.Clamp(btnH * 0.85f, 24f * scale, DefaultDockSlotThicknessDip * scale * 1.35f);
        }

        float x = cx - slotW * 0.5f;
        float y = cy - slotH * 0.5f;

        if (IsFinite(taskbarRect.X) && IsFinite(taskbarRect.Y) &&
            taskbarRect.Width > 0f && taskbarRect.Height > 0f)
        {
            slotW = Math.Min(slotW, taskbarRect.Width);
            slotH = Math.Min(slotH, taskbarRect.Height);
            x = MathHelper.Clamp(cx - slotW * 0.5f, taskbarRect.Left, Math.Max(taskbarRect.Left, taskbarRect.Right - slotW));
            y = MathHelper.Clamp(cy - slotH * 0.5f, taskbarRect.Top, Math.Max(taskbarRect.Top, taskbarRect.Bottom - slotH));
        }

        return new MacRect(x, y, slotW, slotH);
    }

    /// <summary>
    /// When the live cursor lies inside <paramref name="taskbarRect"/> (e.g. clicking an application icon
    /// on a taskbar or third-party dock to minimize/restore), anchors a dock slot directly around the cursor.
    /// </summary>
    public static bool TryComputeCursorTaskbarTargetRect(
        MacPoint cursorScreenPos,
        MacRect taskbarRect,
        MacDockEdge edge,
        float dpiScale,
        out MacRect targetRect)
    {
        targetRect = MacRect.Empty;
        if (!IsFinite(cursorScreenPos.X) || !IsFinite(cursorScreenPos.Y) ||
            !IsFinite(taskbarRect.X) || !IsFinite(taskbarRect.Y) ||
            taskbarRect.Width <= 0f || taskbarRect.Height <= 0f)
        {
            return false;
        }

        float scale = IsFinite(dpiScale) && dpiScale > 0f ? dpiScale : 1f;
        float tolerance = 8f * scale;

        if (cursorScreenPos.X < taskbarRect.Left - tolerance ||
            cursorScreenPos.X > taskbarRect.Right + tolerance ||
            cursorScreenPos.Y < taskbarRect.Top - tolerance ||
            cursorScreenPos.Y > taskbarRect.Bottom + tolerance)
        {
            return false;
        }

        var cursorAnchor = new MacRect(cursorScreenPos.X - 1f, cursorScreenPos.Y - 1f, 2f, 2f);
        targetRect = ComputeTaskbarTargetRect(cursorAnchor, taskbarRect, edge, scale);
        return true;
    }

    /// <summary>
    /// Computes effect-aware overlay margin padding in pixels so radial swirls (<see cref="MacWindowMinimizeEffect.Suck"/>),
    /// 3D perspective tilt (<see cref="MacWindowMinimizeEffect.FlipCollapse"/>), and glides
    /// (<see cref="MacWindowMinimizeEffect.FadeSlide"/>) are never clipped at the layered window boundary.
    /// </summary>
    public static float ResolveOverlayPadding(MacWindowMinimizeEffect effect, MacRect windowScreenRect)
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

    private static bool IsFinite(float value) => !float.IsNaN(value) && !float.IsInfinity(value);
}

/// <summary>
/// High-precision per-pixel transparent Win32 layered-window animator (<c>WS_EX_LAYERED</c> +
/// <c>UpdateLayeredWindow</c>) that plays authentic macOS 6-style minimize/restore animations
/// (<see cref="MacWindowMinimizeEffect"/>) and smooth dual-snapshot maximize/fullscreen/restore
/// transitions (<see cref="MacWindowMaximizeEffect"/>) with zero flicker or handle leaks.
/// </summary>
public static class Win32GenieAnimator
{
    private const int MaxOverlayDimension = 16384;
    private const int DefaultDurationMs = 360;
    private const int DefaultMaximizeDurationMs = 280;
    private const int MinDurationMs = 60;
    private const int MaxDurationMs = 3000;
    private const float MaximizeOverlayPaddingPx = 28f;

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
        int meshRows = 32,
        IntPtr sourceHwnd = default)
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
            sourceHwnd,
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
        int meshRows = 32,
        IntPtr sourceHwnd = default)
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
            sourceHwnd,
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
        int meshRows = 32,
        IntPtr sourceHwnd = default)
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
            sourceHwnd,
            onFirstFrameShown,
            onCompleted);
    }

    /// <summary>
    /// Plays a smooth dual-snapshot maximize, fullscreen, or restore transition (<c>progress: 0 -&gt; 1</c>)
    /// morphing <paramref name="fromSnapshot"/> into <paramref name="toSnapshot"/> between
    /// <paramref name="fromScreenRect"/> and <paramref name="toScreenRect"/> at the monitor refresh rate (60–120 fps).
    /// Invokes <paramref name="onFirstFrameShown"/> immediately after frame 0 is presented and invokes
    /// <paramref name="onCompleted"/> immediately after the final <c>progress = 1.0f</c> frame BEFORE
    /// destroying the layered overlay so the real window renders seamlessly underneath with zero flash.
    /// </summary>
    public static void PlayMaximizeTransition(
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
        IntPtr sourceHwnd = default)
    {
        if (fromSnapshot == null ||
            effect == MacWindowMaximizeEffect.None ||
            !PlatformInfo.IsWindows)
        {
            onCompleted?.Invoke();
            return;
        }

        RunMaximizeLayeredAnimation(
            fromSnapshot,
            toSnapshot,
            fromScreenRect,
            toScreenRect,
            effect,
            durationMs,
            isMaximizing,
            normalCornerRadius,
            playReturnPhase: false,
            pauseBetweenPhasesMs: 0,
            sourceHwnd,
            onFirstFrameShown,
            onCompleted);
    }

    /// <summary>
    /// Plays a seamless round-trip maximize preview on the live desktop using a single layered overlay:
    /// expands (<c>0 -&gt; 1</c>, <c>isMaximizing: true</c>), pauses briefly (<paramref name="pauseMs"/>),
    /// then restores back (<c>0 -&gt; 1</c> from <paramref name="workAreaScreenRect"/> to
    /// <paramref name="normalScreenRect"/>, <c>isMaximizing: false</c>, swapping
    /// <paramref name="maximizedSnapshot"/> back into <paramref name="normalSnapshot"/>) without leaving
    /// the real window altered.
    /// </summary>
    public static void PlayMaximizePreview(
        SKImage normalSnapshot,
        SKImage? maximizedSnapshot,
        MacRect normalScreenRect,
        MacRect workAreaScreenRect,
        MacWindowMaximizeEffect effect,
        int durationMs,
        float normalCornerRadius = 12f,
        Action? onFirstFrameShown = null,
        Action? onCompleted = null,
        int pauseMs = 180,
        IntPtr sourceHwnd = default)
    {
        if (normalSnapshot == null ||
            effect == MacWindowMaximizeEffect.None ||
            !PlatformInfo.IsWindows)
        {
            return;
        }

        RunMaximizeLayeredAnimation(
            normalSnapshot,
            maximizedSnapshot,
            normalScreenRect,
            workAreaScreenRect,
            effect,
            durationMs,
            isMaximizing: true,
            normalCornerRadius,
            playReturnPhase: true,
            pauseBetweenPhasesMs: MathHelper.Clamp(pauseMs, 0, 2000),
            sourceHwnd,
            onFirstFrameShown,
            onCompleted);
    }

    internal static void PlayMaximizeRoundTripPreview(
        SKImage fromSnapshot,
        SKImage? toSnapshot,
        MacRect fromScreenRect,
        MacRect toScreenRect,
        MacWindowMaximizeEffect effect,
        int durationMs,
        bool firstPhaseIsMaximizing,
        float normalCornerRadius = 12f,
        Action? onFirstFrameShown = null,
        Action? onCompleted = null,
        int pauseMs = 180,
        IntPtr sourceHwnd = default)
    {
        if (fromSnapshot == null ||
            effect == MacWindowMaximizeEffect.None ||
            !PlatformInfo.IsWindows)
        {
            return;
        }

        RunMaximizeLayeredAnimation(
            fromSnapshot,
            toSnapshot,
            fromScreenRect,
            toScreenRect,
            effect,
            durationMs,
            isMaximizing: firstPhaseIsMaximizing,
            normalCornerRadius,
            playReturnPhase: true,
            pauseBetweenPhasesMs: MathHelper.Clamp(pauseMs, 0, 2000),
            sourceHwnd,
            onFirstFrameShown,
            onCompleted);
    }

    private static void RunMaximizeLayeredAnimation(
        SKImage fromSnapshot,
        SKImage? toSnapshot,
        MacRect fromScreenRect,
        MacRect toScreenRect,
        MacWindowMaximizeEffect effect,
        int durationMs,
        bool isMaximizing,
        float normalCornerRadius,
        bool playReturnPhase,
        int pauseBetweenPhasesMs,
        IntPtr sourceHwnd,
        Action? onFirstFrameShown,
        Action? onCompleted)
    {
        MacWindowMaximizeGeometry geometry = ComputeAlignedMaximizeGeometry(
            fromScreenRect,
            toScreenRect,
            MaximizeOverlayPaddingPx);

        int overlayX = (int)Math.Round(geometry.OverlayBounds.X);
        int overlayY = (int)Math.Round(geometry.OverlayBounds.Y);
        int overlayW = (int)Math.Round(geometry.OverlayBounds.Width);
        int overlayH = (int)Math.Round(geometry.OverlayBounds.Height);

        if (overlayW <= 0 || overlayH <= 0 || overlayW > MaxOverlayDimension || overlayH > MaxOverlayDimension)
        {
            if (!playReturnPhase)
            {
                onCompleted?.Invoke();
            }
            return;
        }

        int clampedDurationMs = MathHelper.Clamp(
            durationMs <= 0 ? DefaultMaximizeDurationMs : durationMs,
            MinDurationMs,
            MaxDurationMs);
        float safeCornerRadius = !float.IsNaN(normalCornerRadius) && !float.IsInfinity(normalCornerRadius)
            ? Math.Max(0f, normalCornerRadius)
            : 12f;

        int refreshHz = Win32Native.QueryMonitorRefreshRate(sourceHwnd);
        int targetFps = MathHelper.Clamp(refreshHz, 60, 240);
        double frameIntervalMs = 1000.0 / targetFps;

        IntPtr hInstance = Win32Native.GetModuleHandleW(null);
        string className = $"MacUISharpMaximizeOverlay_{Guid.NewGuid():N}";
        Win32Native.WndProcDelegate overlayWndProc = OverlayWndProc;

        bool classRegistered = false;
        bool highResTimerActive = false;
        IntPtr prevDpiContext = IntPtr.Zero;
        IntPtr overlayHwnd = IntPtr.Zero;
        IntPtr screenDc = IntPtr.Zero;
        IntPtr memDc = IntPtr.Zero;
        IntPtr hBitmap = IntPtr.Zero;
        IntPtr oldBitmap = IntPtr.Zero;
        SKSurface? dibSurface = null;
        SKImage? fromBlurred = null;
        SKImage? toBlurred = null;

        bool firstFrameNotified = false;
        bool completedNotified = false;

        try
        {
            prevDpiContext = TryEnterMatchingDpiContext(sourceHwnd);
            highResTimerActive = Win32Native.TryBeginHighResolutionTimer(1);

            if (effect == MacWindowMaximizeEffect.GlassBlur)
            {
                fromBlurred = MacWindowMaximizeRenderer.CreatePreBlurredSnapshot(fromSnapshot);
                if (toSnapshot != null)
                    toBlurred = MacWindowMaximizeRenderer.CreatePreBlurredSnapshot(toSnapshot);
            }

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

            int rowBytes = checked(overlayW * 4);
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
                    biSizeImage = unchecked((uint)(rowBytes * overlayH))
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

            // Zero-copy direct-to-DIB surface: Skia draws straight into the Win32 DIB pixels with no Buffer.MemoryCopy.
            var surfaceInfo = new SKImageInfo(overlayW, overlayH, SKColorType.Bgra8888, SKAlphaType.Premul);
            dibSurface = SKSurface.Create(surfaceInfo, dibBits, rowBytes);
            if (dibSurface == null)
            {
                return;
            }

            dibSurface.Canvas.Clear(SKColors.Transparent);
            SKRect? prevDirtyRect = null;

            // Upload frame 0 BEFORE revealing the layered overlay so hiding the real HWND has zero 1-frame gap.
            prevDirtyRect = RenderAndPresentMaximizeFrameDirect(
                overlayHwnd,
                screenDc,
                memDc,
                dibSurface,
                prevDirtyRect,
                fromSnapshot,
                toSnapshot,
                fromBlurred,
                toBlurred,
                geometry,
                effect,
                progress: 0f,
                isMaximizing,
                safeCornerRadius,
                overlayX,
                overlayY,
                overlayW,
                overlayH);

            Win32Native.ShowWindow(overlayHwnd, Win32Native.SW_SHOWNOACTIVATE);
            PumpOverlayMessages(overlayHwnd);

            firstFrameNotified = true;
            onFirstFrameShown?.Invoke();

            prevDirtyRect = RunMaximizeProgressSweep(
                overlayHwnd,
                screenDc,
                memDc,
                dibSurface,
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
                overlayX,
                overlayY,
                overlayW,
                overlayH);

            if (playReturnPhase)
            {
                if (pauseBetweenPhasesMs > 0)
                {
                    WaitWithOverlayPump(overlayHwnd, pauseBetweenPhasesMs);
                }

                var returnGeometry = new MacWindowMaximizeGeometry(
                    geometry.OverlayBounds,
                    geometry.ToRectLocal,
                    geometry.FromRectLocal);
                SKImage returnFromSnapshot = toSnapshot ?? fromSnapshot;
                SKImage? returnToSnapshot = toSnapshot != null ? fromSnapshot : null;
                SKImage? returnFromBlurred = toBlurred ?? fromBlurred;
                SKImage? returnToBlurred = toBlurred != null ? fromBlurred : null;

                RunMaximizeProgressSweep(
                    overlayHwnd,
                    screenDc,
                    memDc,
                    dibSurface,
                    prevDirtyRect,
                    returnFromSnapshot,
                    returnToSnapshot,
                    returnFromBlurred,
                    returnToBlurred,
                    returnGeometry,
                    effect,
                    !isMaximizing,
                    safeCornerRadius,
                    clampedDurationMs,
                    frameIntervalMs,
                    overlayX,
                    overlayY,
                    overlayW,
                    overlayH);
            }

            // Invoke completion callback immediately after presenting progress = 1.0f while the overlay
            // still covers the screen so the real HWND resizes and paints cleanly underneath before teardown.
            completedNotified = true;
            onCompleted?.Invoke();
        }
        finally
        {
            toBlurred?.Dispose();
            fromBlurred?.Dispose();
            dibSurface?.Dispose();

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

            if (highResTimerActive)
                Win32Native.TryEndHighResolutionTimer(1);

            RestoreDpiContext(prevDpiContext);

            GC.KeepAlive(overlayWndProc);

            if (!completedNotified && (!playReturnPhase || firstFrameNotified))
                onCompleted?.Invoke();
        }
    }

    private static MacWindowMaximizeGeometry ComputeAlignedMaximizeGeometry(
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

        float dx = raw.OverlayBounds.X - alignedX;
        float dy = raw.OverlayBounds.Y - alignedY;

        return new MacWindowMaximizeGeometry(
            new MacRect(alignedX, alignedY, alignedW, alignedH),
            new MacRect(raw.FromRectLocal.X + dx, raw.FromRectLocal.Y + dy, raw.FromRectLocal.Width, raw.FromRectLocal.Height),
            new MacRect(raw.ToRectLocal.X + dx, raw.ToRectLocal.Y + dy, raw.ToRectLocal.Width, raw.ToRectLocal.Height));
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
        IntPtr sourceHwnd,
        Action? onFirstFrameShown,
        Action? onCompleted)
    {
        float overlayPadding = Win32GenieMathHelper.ResolveOverlayPadding(effect, windowScreenRect);
        MacGenieGeometry geometry = Win32GenieMathHelper.ComputeAlignedOverlayGeometry(
            windowScreenRect,
            dockTargetRect,
            edge,
            overlayPadding);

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

        int refreshHz = Win32Native.QueryMonitorRefreshRate(sourceHwnd);
        int targetFps = MathHelper.Clamp(refreshHz, 60, 240);
        double frameIntervalMs = 1000.0 / targetFps;

        IntPtr hInstance = Win32Native.GetModuleHandleW(null);
        string className = $"MacUISharpGenieOverlay_{Guid.NewGuid():N}";
        Win32Native.WndProcDelegate overlayWndProc = OverlayWndProc;

        bool classRegistered = false;
        bool highResTimerActive = false;
        IntPtr prevDpiContext = IntPtr.Zero;
        IntPtr overlayHwnd = IntPtr.Zero;
        IntPtr screenDc = IntPtr.Zero;
        IntPtr memDc = IntPtr.Zero;
        IntPtr hBitmap = IntPtr.Zero;
        IntPtr oldBitmap = IntPtr.Zero;
        SKSurface? dibSurface = null;

        bool firstFrameNotified = false;
        bool completedNotified = false;

        try
        {
            prevDpiContext = TryEnterMatchingDpiContext(sourceHwnd);
            highResTimerActive = Win32Native.TryBeginHighResolutionTimer(1);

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

            int rowBytes = checked(overlayW * 4);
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
                    biSizeImage = unchecked((uint)(rowBytes * overlayH))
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

            var surfaceInfo = new SKImageInfo(overlayW, overlayH, SKColorType.Bgra8888, SKAlphaType.Premul);
            dibSurface = SKSurface.Create(surfaceInfo, dibBits, rowBytes);
            if (dibSurface == null)
            {
                return;
            }

            // Upload initial frame BEFORE showing the layered window to guarantee zero flash.
            float initialProgress = playMinimizePhase ? 0f : 1f;
            RenderAndPresentFrameDirect(
                overlayHwnd,
                screenDc,
                memDc,
                dibSurface,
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
                    dibSurface,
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
                    dibSurface,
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
            dibSurface?.Dispose();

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

            if (highResTimerActive)
                Win32Native.TryEndHighResolutionTimer(1);

            RestoreDpiContext(prevDpiContext);

            GC.KeepAlive(overlayWndProc);

            bool isPreview = playMinimizePhase && playRestorePhase;
            if (!firstFrameNotified && !isPreview)
                onFirstFrameShown?.Invoke();

            if (!completedNotified && (!isPreview || firstFrameNotified))
                onCompleted?.Invoke();
        }
    }

    private static IntPtr TryEnterMatchingDpiContext(IntPtr sourceHwnd)
    {
        if (sourceHwnd == IntPtr.Zero)
            return IntPtr.Zero;

        try
        {
            IntPtr winCtx = Win32Native.GetWindowDpiAwarenessContext(sourceHwnd);
            if (winCtx != IntPtr.Zero)
                return Win32Native.SetThreadDpiAwarenessContext(winCtx);
        }
        catch
        {
            // Older Windows builds without per-window DPI awareness context APIs.
        }

        return IntPtr.Zero;
    }

    private static void RestoreDpiContext(IntPtr prevContext)
    {
        if (prevContext == IntPtr.Zero)
            return;

        try
        {
            Win32Native.SetThreadDpiAwarenessContext(prevContext);
        }
        catch
        {
            // Ignore restore failures on legacy builds.
        }
    }

    private static void RunProgressSweep(
        IntPtr overlayHwnd,
        IntPtr screenDc,
        IntPtr memDc,
        SKSurface dibSurface,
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

            RenderAndPresentFrameDirect(
                overlayHwnd,
                screenDc,
                memDc,
                dibSurface,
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

            WaitForNextVSyncOrInterval(overlayHwnd, sw, ref nextFrameMs, frameIntervalMs);
        }
    }

    private static SKRect? RunMaximizeProgressSweep(
        IntPtr overlayHwnd,
        IntPtr screenDc,
        IntPtr memDc,
        SKSurface dibSurface,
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
        int overlayX,
        int overlayY,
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

            dirty = RenderAndPresentMaximizeFrameDirect(
                overlayHwnd,
                screenDc,
                memDc,
                dibSurface,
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
                overlayX,
                overlayY,
                overlayW,
                overlayH);

            PumpOverlayMessages(overlayHwnd);

            if (progress >= 1f)
            {
                break;
            }

            WaitForNextVSyncOrInterval(overlayHwnd, sw, ref nextFrameMs, frameIntervalMs);
        }

        return dirty;
    }

    private static void WaitForNextVSyncOrInterval(
        IntPtr overlayHwnd,
        Stopwatch sw,
        ref double nextFrameMs,
        double frameIntervalMs)
    {
        double beforeMs = sw.Elapsed.TotalMilliseconds;
        bool dwmFlushed = Win32Native.TryDwmFlush();
        double afterMs = sw.Elapsed.TotalMilliseconds;
        if (dwmFlushed && (afterMs - beforeMs) >= 1.5)
        {
            PumpOverlayMessages(overlayHwnd);
            nextFrameMs = afterMs + frameIntervalMs;
            return;
        }

        while (true)
        {
            double remainingMs = nextFrameMs - sw.Elapsed.TotalMilliseconds;
            if (remainingMs <= 0.25)
                break;

            if (remainingMs > 1.5)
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

    private static SKRect RenderAndPresentMaximizeFrameDirect(
        IntPtr overlayHwnd,
        IntPtr screenDc,
        IntPtr memDc,
        SKSurface dibSurface,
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
        int overlayX,
        int overlayY,
        int overlayW,
        int overlayH)
    {
        SKCanvas canvas = dibSurface.Canvas;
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

        dibSurface.Flush();
        PresentLayeredDirect(overlayHwnd, screenDc, memDc, overlayX, overlayY, overlayW, overlayH);
        return nextDirty;
    }

    private static void RenderAndPresentFrameDirect(
        IntPtr overlayHwnd,
        IntPtr screenDc,
        IntPtr memDc,
        SKSurface dibSurface,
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
        SKCanvas canvas = dibSurface.Canvas;
        canvas.Clear(SKColors.Transparent);
        MacGenieEffectRenderer.RenderFrameToCanvas(
            canvas,
            snapshot,
            geometry,
            effect,
            progress,
            meshCols,
            meshRows,
            drawShadow: true);
        dibSurface.Flush();

        PresentLayeredDirect(overlayHwnd, screenDc, memDc, overlayX, overlayY, overlayW, overlayH);
    }

    private static void PresentLayeredDirect(
        IntPtr overlayHwnd,
        IntPtr screenDc,
        IntPtr memDc,
        int overlayX,
        int overlayY,
        int overlayW,
        int overlayH)
    {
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

        // Pump the full thread message queue (hWnd == IntPtr.Zero) rather than filtering solely to
        // overlayHwnd so sibling windows, tray icons, timers, and dispatched callbacks remain alive
        // during transitions. Re-post WM_QUIT if seen so outer loops exit cleanly.
        const int maxMessagesPerPump = 64;
        bool sawQuit = false;
        int quitExitCode = 0;

        for (int i = 0; i < maxMessagesPerPump; i++)
        {
            if (!Win32Native.PeekMessageW(out Win32Native.MSG msg, IntPtr.Zero, 0, 0, Win32Native.PM_REMOVE))
                break;

            if (msg.message == Win32Native.WM_QUIT)
            {
                sawQuit = true;
                quitExitCode = unchecked((int)msg.wParam.ToInt64());
                break;
            }

            Win32Native.TranslateMessage(ref msg);
            Win32Native.DispatchMessageW(ref msg);
        }

        if (sawQuit)
        {
            Win32Native.PostQuitMessage(quitExitCode);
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
