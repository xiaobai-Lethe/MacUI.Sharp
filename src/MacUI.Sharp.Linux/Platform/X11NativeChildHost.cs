using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Platform;
using MacUI.Sharp.Primitives;

namespace MacUI.Sharp.Linux;

/// <summary>
/// Native Linux X11 child window host implementing <see cref="IMacNativeChildHost"/> via
/// <c>XReparentWindow</c>, <c>XMoveResizeWindow</c>, <c>XMapWindow</c>, and <c>XUnmapWindow</c>.
/// </summary>
public sealed class X11NativeChildHost : IMacNativeChildHost
{
    private readonly object _sync = new();
    private readonly IntPtr _display;
    private readonly IntPtr _parentWindow;
    private readonly IntPtr _rootWindow;
    private readonly Dictionary<IntPtr, ChildHostState> _attachedChildren = new();

    public X11NativeChildHost(IntPtr display, IntPtr parentWindow, IntPtr rootWindow)
    {
        _display = display;
        _parentWindow = parentWindow;
        _rootWindow = rootWindow;
    }

    /// <summary>
    /// Gets a value indicating whether this host is bound to a live Linux X11 display and parent window.
    /// </summary>
    public bool IsConnected => PlatformInfo.IsLinux && _display != IntPtr.Zero && _parentWindow != IntPtr.Zero;

    /// <summary>
    /// Gets the number of native child X11 handles currently attached to this host.
    /// </summary>
    public int AttachedChildCount
    {
        get
        {
            lock (_sync)
                return _attachedChildren.Count;
        }
    }

    /// <inheritdoc />
    public bool AttachChildHandle(IntPtr childHandle)
    {
        if (childHandle == IntPtr.Zero || _display == IntPtr.Zero || _parentWindow == IntPtr.Zero)
            return false;

        lock (_sync)
        {
            if (PlatformInfo.IsLinux)
            {
                try
                {
                    X11Native.XReparentWindow(_display, childHandle, _parentWindow, 0, 0);
                    X11Native.XFlush(_display);
                }
                catch
                {
                    return false;
                }
            }

            _attachedChildren[childHandle] = new ChildHostState(MacRect.Empty, visible: false);
            return true;
        }
    }

    /// <inheritdoc />
    public void UpdateChildBounds(IntPtr childHandle, MacRect physicalPixelBounds, bool visible)
    {
        if (childHandle == IntPtr.Zero || _display == IntPtr.Zero || _parentWindow == IntPtr.Zero)
            return;

        int x = ToSafeInt(physicalPixelBounds.X);
        int y = ToSafeInt(physicalPixelBounds.Y);
        int width = Math.Max(1, ToSafeInt(physicalPixelBounds.Width));
        int height = Math.Max(1, ToSafeInt(physicalPixelBounds.Height));

        lock (_sync)
        {
            _attachedChildren[childHandle] = new ChildHostState(new MacRect(x, y, width, height), visible);

            if (!PlatformInfo.IsLinux)
                return;

            try
            {
                X11Native.XMoveResizeWindow(_display, childHandle, x, y, (uint)width, (uint)height);
                if (visible)
                    X11Native.XMapWindow(_display, childHandle);
                else
                    X11Native.XUnmapWindow(_display, childHandle);

                X11Native.XFlush(_display);
            }
            catch
            {
                // Ignore X11 BadWindow errors if the external child window was already destroyed.
            }
        }
    }

    /// <inheritdoc />
    public void DetachChildHandle(IntPtr childHandle)
    {
        if (childHandle == IntPtr.Zero)
            return;

        lock (_sync)
        {
            _attachedChildren.Remove(childHandle);

            if (!PlatformInfo.IsLinux || _display == IntPtr.Zero)
                return;

            try
            {
                X11Native.XUnmapWindow(_display, childHandle);
                if (_rootWindow != IntPtr.Zero)
                    X11Native.XReparentWindow(_display, childHandle, _rootWindow, 0, 0);
                X11Native.XFlush(_display);
            }
            catch
            {
                // Ignore teardown errors if the external child window is no longer valid.
            }
        }
    }

    /// <summary>
    /// Detaches all currently tracked native child windows back to the X11 root window.
    /// </summary>
    public void DetachAll()
    {
        IntPtr[] handles;
        lock (_sync)
        {
            if (_attachedChildren.Count == 0)
                return;

            handles = new IntPtr[_attachedChildren.Count];
            int idx = 0;
            foreach (IntPtr key in _attachedChildren.Keys)
                handles[idx++] = key;
        }

        for (int i = 0; i < handles.Length; i++)
            DetachChildHandle(handles[i]);
    }

    /// <summary>
    /// Attempts to inspect the last recorded bounds and visibility for an attached child handle.
    /// </summary>
    public bool TryGetChildState(IntPtr childHandle, out MacRect bounds, out bool visible)
    {
        lock (_sync)
        {
            if (_attachedChildren.TryGetValue(childHandle, out ChildHostState state))
            {
                bounds = state.Bounds;
                visible = state.Visible;
                return true;
            }
        }

        bounds = MacRect.Empty;
        visible = false;
        return false;
    }

    private static int ToSafeInt(float value)
    {
        if (float.IsNaN(value) || float.IsInfinity(value))
            return 0;

        double rounded = Math.Round(value);
        if (rounded > int.MaxValue) return int.MaxValue;
        if (rounded < int.MinValue) return int.MinValue;
        return (int)rounded;
    }

    private readonly struct ChildHostState
    {
        public ChildHostState(MacRect bounds, bool visible)
        {
            Bounds = bounds;
            Visible = visible;
        }

        public MacRect Bounds { get; }
        public bool Visible { get; }
    }
}
