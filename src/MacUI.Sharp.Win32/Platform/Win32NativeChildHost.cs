using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Platform;
using MacUI.Sharp.Primitives;

namespace MacUI.Sharp.Win32;

/// <summary>
/// Win32 child <c>HWND</c> embedding host allowing external native controls (such as WebView2,
/// media players, or legacy Win32 child windows) to be reparented and positioned inside a <see cref="Win32Window"/>.
/// </summary>
public sealed class Win32NativeChildHost : IMacNativeChildHost
{
    private readonly IntPtr _parentHwnd;

    public Win32NativeChildHost(IntPtr parentHwnd)
    {
        _parentHwnd = parentHwnd;
    }

    /// <summary>
    /// Gets the hosting Win32 parent window handle.
    /// </summary>
    public IntPtr ParentHandle => _parentHwnd;

    /// <summary>
    /// Computes the sanitized <c>GWL_STYLE</c> bitmask required for embedding a Win32 handle as a child window
    /// (adds <c>WS_CHILD | WS_CLIPSIBLINGS</c> and removes conflicting top-level chrome styles).
    /// </summary>
    public static long ComputeAttachedChildStyle(long currentStyle)
    {
        const long topLevelMask =
            Win32Native.WS_POPUP |
            Win32Native.WS_CAPTION |
            Win32Native.WS_THICKFRAME |
            Win32Native.WS_MINIMIZEBOX |
            Win32Native.WS_MAXIMIZEBOX |
            Win32Native.WS_SYSMENU;

        long cleared = currentStyle & ~topLevelMask;
        return cleared | Win32Native.WS_CHILD | Win32Native.WS_CLIPSIBLINGS;
    }

    /// <summary>
    /// Computes the <c>GWL_STYLE</c> bitmask when detaching a previously embedded child handle.
    /// </summary>
    public static long ComputeDetachedChildStyle(long currentStyle) =>
        currentStyle & ~(long)Win32Native.WS_CHILD;

    /// <inheritdoc />
    public bool AttachChildHandle(IntPtr childHandle)
    {
        if (!PlatformInfo.IsWindows || _parentHwnd == IntPtr.Zero || childHandle == IntPtr.Zero)
            return false;

        try
        {
            if (!Win32Native.IsWindow(_parentHwnd) || !Win32Native.IsWindow(childHandle))
                return false;

            long currentStyle = Win32Native.GetWindowLongPtr(childHandle, Win32Native.GWL_STYLE).ToInt64();
            long nextStyle = ComputeAttachedChildStyle(currentStyle);
            IntPtr stylePtr = IntPtr.Size == 8 ? new IntPtr(nextStyle) : new IntPtr(unchecked((int)nextStyle));
            Win32Native.SetWindowLongPtr(childHandle, Win32Native.GWL_STYLE, stylePtr);

            Win32Native.SetParent(childHandle, _parentHwnd);

            Win32Native.SetWindowPos(
                childHandle,
                IntPtr.Zero,
                0,
                0,
                0,
                0,
                Win32Native.SWP_NOMOVE | Win32Native.SWP_NOSIZE |
                Win32Native.SWP_NOZORDER | Win32Native.SWP_NOACTIVATE |
                Win32Native.SWP_FRAMECHANGED);

            return Win32Native.GetParent(childHandle) == _parentHwnd;
        }
        catch
        {
            return false;
        }
    }

    /// <inheritdoc />
    public void UpdateChildBounds(IntPtr childHandle, MacRect physicalPixelBounds, bool visible)
    {
        if (!PlatformInfo.IsWindows || childHandle == IntPtr.Zero)
            return;

        try
        {
            if (!Win32Native.IsWindow(childHandle))
                return;

            int x = SafeRoundToInt(physicalPixelBounds.X);
            int y = SafeRoundToInt(physicalPixelBounds.Y);
            int width = Math.Max(0, SafeRoundToInt(physicalPixelBounds.Width));
            int height = Math.Max(0, SafeRoundToInt(physicalPixelBounds.Height));

            Win32Native.SetWindowPos(
                childHandle,
                IntPtr.Zero,
                x,
                y,
                width,
                height,
                Win32Native.SWP_NOZORDER | Win32Native.SWP_NOACTIVATE);

            Win32Native.ShowWindow(
                childHandle,
                visible && width > 0 && height > 0
                    ? Win32Native.SW_SHOWNOACTIVATE
                    : Win32Native.SW_HIDE);
        }
        catch
        {
            // Ignore child positioning failures if child HWND was destroyed concurrently.
        }
    }

    /// <inheritdoc />
    public void DetachChildHandle(IntPtr childHandle)
    {
        if (!PlatformInfo.IsWindows || childHandle == IntPtr.Zero)
            return;

        try
        {
            if (!Win32Native.IsWindow(childHandle))
                return;

            Win32Native.ShowWindow(childHandle, Win32Native.SW_HIDE);
            Win32Native.SetParent(childHandle, IntPtr.Zero);

            long currentStyle = Win32Native.GetWindowLongPtr(childHandle, Win32Native.GWL_STYLE).ToInt64();
            long detachedStyle = ComputeDetachedChildStyle(currentStyle);
            IntPtr stylePtr = IntPtr.Size == 8 ? new IntPtr(detachedStyle) : new IntPtr(unchecked((int)detachedStyle));
            Win32Native.SetWindowLongPtr(childHandle, Win32Native.GWL_STYLE, stylePtr);

            Win32Native.SetWindowPos(
                childHandle,
                IntPtr.Zero,
                0,
                0,
                0,
                0,
                Win32Native.SWP_NOMOVE | Win32Native.SWP_NOSIZE |
                Win32Native.SWP_NOZORDER | Win32Native.SWP_NOACTIVATE |
                Win32Native.SWP_FRAMECHANGED);
        }
        catch
        {
            // Ignore teardown failures if handle is already gone.
        }
    }

    private static int SafeRoundToInt(float value)
    {
        if (float.IsNaN(value) || float.IsInfinity(value))
            return 0;

        return (int)Math.Round(value);
    }
}
